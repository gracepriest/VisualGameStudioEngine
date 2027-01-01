using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualStudio.Threading;
using StreamJsonRpc;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// Manages the Node.js extension host subprocess that runs VS Code extensions.
/// Communication uses JSON-RPC over stdin/stdout via StreamJsonRpc.
/// </summary>
public partial class ExtensionHost : IDisposable
{
    private Process? _hostProcess;
    private JsonRpc? _rpc;
    private CancellationTokenSource? _cts;
    private Task? _heartbeatTask;
    private readonly IOutputService _outputService;
    private readonly string _extensionHostScriptPath;
    private readonly object _lock = new();
    private bool _disposed;


    // NOTE: a JsonSerializerOptions with CamelCase + PropertyNameCaseInsensitive used to live here,
    // referenced by nothing. It was System.Text.Json configuration sitting on what was then a
    // Newtonsoft channel, and it advertised case-INSENSITIVE binding that this wire has never had:
    // StreamJsonRpc matches named arguments to parameter names EXACTLY and case-sensitively.
    // Deleted rather than wired up, so nobody infers a tolerance that does not exist.

    /// <summary>
    /// Whether the extension host process is running and connected.
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Raised when the host process exits unexpectedly.
    /// </summary>
    public event EventHandler? HostCrashed;

    /// <summary>
    /// Raised when an extension calls <c>workspace.saveAll()</c>. The IDE owns which documents are
    /// dirty, so the host cannot answer this alone — a subscriber saves and completes
    /// <see cref="SaveAllRequestedEventArgs.Completion"/>.
    ///
    /// <para>With NO subscriber the request answers <c>false</c> rather than <c>true</c>: nothing
    /// was saved, and an extension told otherwise acts on it.</para>
    /// </summary>
    public event EventHandler<SaveAllRequestedEventArgs>? SaveAllRequested;

    /// <summary>Raised when an extension calls <c>workspace.applyEdit()</c>; the same contract as
    /// <see cref="SaveAllRequested"/>.</summary>
    public event EventHandler<ApplyEditRequestedEventArgs>? ApplyEditRequested;

    /// <summary>
    /// The folders globs resolve against, recorded from <see cref="SetWorkspaceFoldersAsync"/>. Empty
    /// when no folder is open, which makes findFiles answer empty rather than throw.
    /// </summary>
    private IReadOnlyList<string> _workspaceFolders = Array.Empty<string>();

    /// <summary>
    /// Raised when the host state changes (started/stopped).
    /// </summary>
    public event EventHandler<bool>? StateChanged;

    /// <summary>
    /// Raised when an extension registers a command in the host.
    /// </summary>
    public event EventHandler<ExtensionCommandRegisteredArgs>? CommandRegistered;

    /// <summary>
    /// Raised when an extension calls vscode.window.showInformationMessage/showErrorMessage/showWarningMessage.
    /// </summary>
    public event EventHandler<ExtensionMessageEventArgs>? MessageReceived;

    /// <summary>
    /// Raised when an extension creates an output channel.
    /// </summary>
    public event EventHandler<OutputChannelEventArgs>? OutputChannelCreated;

    /// <summary>
    /// Raised when an extension writes to an output channel.
    /// </summary>
    public event EventHandler<OutputChannelMessageArgs>? OutputChannelMessage;

    /// <summary>
    /// Raised when an extension registers a completion provider.
    /// </summary>
    public event EventHandler<CompletionProviderRegisteredArgs>? CompletionProviderRegistered;

    /// <summary>
    /// Raised when an extension registers a hover provider.
    /// </summary>
    public event EventHandler<HoverProviderRegisteredArgs>? HoverProviderRegistered;

    /// <summary>
    /// Raised when an extension publishes diagnostics.
    /// </summary>
    public event EventHandler<ExtensionDiagnosticsEventArgs>? DiagnosticsReceived;

    /// <summary>
    /// Raised when an extension registers a language provider.
    /// </summary>
    public event EventHandler<ProviderRegisteredEventArgs>? ProviderRegistered;

    public ExtensionHost(IOutputService outputService, string extensionHostScriptPath)
    {
        _outputService = outputService;
        _extensionHostScriptPath = extensionHostScriptPath;
    }

    /// <summary>
    /// Starts the Node.js extension host process.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning) return;

        _cts = new CancellationTokenSource();

        var nodePath = FindNodeExecutable();
        if (nodePath == null)
        {
            _outputService.WriteError("[ExtensionHost] Node.js not found. Install Node.js to enable extension support.", OutputCategory.General);
            return;
        }

        if (!File.Exists(_extensionHostScriptPath))
        {
            _outputService.WriteError($"[ExtensionHost] Extension host script not found: {_extensionHostScriptPath}", OutputCategory.General);
            return;
        }

        _outputService.WriteLine($"[ExtensionHost] Starting: {nodePath} \"{_extensionHostScriptPath}\"", OutputCategory.General);

        var startInfo = new ProcessStartInfo
        {
            FileName = nodePath,
            Arguments = $"\"{_extensionHostScriptPath}\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            // MUST be BOM-less: accessing Process.StandardInput sets AutoFlush=true,
            // which flushes the wrapper StreamWriter and writes the encoding preamble.
            // With Encoding.UTF8 (BOM) that injects EF BB BF into the host's stdin,
            // corrupting the first Content-Length header of the JSON-RPC channel.
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
        };
        if (StorageFolder != null) startInfo.Environment["VGS_EXTENSION_STORAGE"] = StorageFolder;

        _hostProcess = new Process { StartInfo = startInfo };
        _hostProcess.EnableRaisingEvents = true;
        _hostProcess.Exited += OnHostProcessExited;
        _hostProcess.ErrorDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                _outputService.WriteLine($"[ExtensionHost] {e.Data}", OutputCategory.General);
            }
        };

        try
        {
            _hostProcess.Start();
            _hostProcess.BeginErrorReadLine();

            // Set up JSON-RPC over stdin/stdout
            // The formatter is chosen EXPLICITLY. The no-formatter overload defaults to the
            // Newtonsoft one, which cannot materialize a System.Text.Json.JsonElement — it yields
            // default(JsonElement) silently instead of throwing. Every JsonElement parameter and
            // every JsonElement? result on this channel therefore arrived EMPTY: the diagnostics
            // payload, workspace/applyEdit, all twelve provider results and both tree-view results.
            // Nothing failed loudly; the values were simply blank.
            var handler = new HeaderDelimitedMessageHandler(
                _hostProcess.StandardInput.BaseStream,
                _hostProcess.StandardOutput.BaseStream,
                new SystemTextJsonFormatter());

            // Handlers start in the order their messages came. Without this they start together on the thread pool, and a
            // page's HTML could arrive before the page.
            _rpc = new JsonRpc(handler) { SynchronizationContext = new NonConcurrentSynchronizationContext(sticky: false) };

            // Register methods the extension host can call back into the IDE
            _rpc.AddLocalRpcMethod("registerCommand", new Action<string, string>(OnRegisterCommand));
            _rpc.AddLocalRpcMethod("window/showMessage", new Func<string, string, JsonElement, string, JsonElement, Task<string?>>(OnShowMessageAsync));
            _rpc.AddLocalRpcMethod("outputChannel/create", new Action<string, string, string, bool>(OnCreateOutputChannel));
            _rpc.AddLocalRpcMethod("outputChannel/append", new Action<string, string>(OnOutputChannelAppend));
            _rpc.AddLocalRpcMethod("statusBar/update",
                new Action<string, string, string?, string?, string?, string?, string?, int, int, string?, string?, bool>(OnSetStatusBarItem));
            _rpc.AddLocalRpcMethod("languages/registerProvider", new Action<string, long, string, JsonElement, JsonElement>(OnRegisterProvider));
            _rpc.AddLocalRpcMethod("languages/publishDiagnostics", new Action<string, JsonElement, string?>(OnPublishDiagnostics));
            _rpc.AddLocalRpcMethod("treeView/create", new Action<string, string, string?>(OnTreeViewCreate));
            _rpc.AddLocalRpcMethod("treeView/refresh", new Action<string, string?>(OnTreeViewRefresh));
            _rpc.AddLocalRpcMethod("treeView/update", new Action<string, string, string, string>(OnTreeViewUpdate));
            _rpc.AddLocalRpcMethod("treeView/dispose", new Action<string>(OnTreeViewDispose));
            _rpc.AddLocalRpcMethod("treeView/reveal", new Func<string, string[], bool, bool, bool, Task>(OnTreeViewRevealAsync));
            _rpc.AddLocalRpcMethod("statusBar/dispose", new Action<string, string>(OnStatusBarDispose));
            _rpc.AddLocalRpcMethod("outputChannel/show", new Action<string, bool>(OnOutputChannelShow));

            _rpc.AddLocalRpcMethod("webview/create", new Action<string, string, string, string, bool>(OnWebviewCreate));
            _rpc.AddLocalRpcMethod("webview/setHtml", new Action<string, string, string>(OnWebviewSetHtml));
            _rpc.AddLocalRpcMethod("webview/setTitle", new Action<string, string>(OnWebviewSetTitle));
            _rpc.AddLocalRpcMethod("webview/reveal", new Action<string, bool>(OnWebviewReveal));
            _rpc.AddLocalRpcMethod("webview/dispose", new Action<string>(OnWebviewDispose));
            _rpc.AddLocalRpcMethod("webview/postMessage", new Func<string, string, Task<bool>>(OnWebviewPostMessageAsync));

            _rpc.AddLocalRpcMethod("window/showQuickPick",
                new Func<string, JsonElement, string, bool, Task<IReadOnlyList<int>?>>(OnShowQuickPickAsync));
            _rpc.AddLocalRpcMethod("window/showInputBox",
                new Func<string, JsonElement, string, bool, Task<string?>>(OnShowInputBoxAsync));
            _rpc.AddLocalRpcMethod("window/withdrawQuestion", new Action<string>(OnWithdrawQuestion));
            _rpc.AddLocalRpcMethod("window/showOpenDialog",
                new Func<JsonElement, string, Task<IReadOnlyList<string>?>>(OnShowOpenDialogAsync));
            _rpc.AddLocalRpcMethod("window/showSaveDialog", new Func<JsonElement, string, Task<string?>>(OnShowSaveDialogAsync));
            _rpc.AddLocalRpcMethod("window/showTextDocument",
                new Func<string, JsonElement, string, Task<bool>>(OnShowTextDocumentAsync));
            _rpc.AddLocalRpcMethod("languages/getLanguages", new Func<Task<IReadOnlyList<string>>>(OnGetLanguagesAsync));
            _rpc.AddLocalRpcMethod("languages/setLanguage", new Func<string, string, Task<bool>>(OnSetLanguageAsync));
            _rpc.AddLocalRpcMethod("configuration/update", new Func<string, string?, bool, Task>(OnConfigurationUpdateAsync));
            _rpc.AddLocalRpcMethod("env/clipboardRead", new Func<Task<string>>(OnClipboardReadAsync));
            _rpc.AddLocalRpcMethod("env/clipboardWrite", new Func<string, Task>(OnClipboardWriteAsync));
            _rpc.AddLocalRpcMethod("env/openExternal", new Func<string, Task<bool>>(OnOpenExternalAsync));
            _rpc.AddLocalRpcMethod("executeCommand", new Func<string, JsonElement, Task>(OnExecuteCommandAsync));
            _rpc.AddLocalRpcMethod("getCommands", new Func<bool, Task<IReadOnlyList<string>>>(OnGetCommandsAsync));
            _rpc.AddLocalRpcMethod("secrets/get", new Func<string, string, string?>(OnSecretsGet));
            _rpc.AddLocalRpcMethod("secrets/store", new Action<string, string, string>(OnSecretsStore));
            _rpc.AddLocalRpcMethod("secrets/delete", new Action<string, string>(OnSecretsDelete));
            _rpc.AddLocalRpcMethod("debug/startDebugging",
                new Func<string?, string?, string?, bool, Task<bool>>(OnStartDebuggingAsync));
            _rpc.AddLocalRpcMethod("debug/stopDebugging", new Func<string?, Task>(OnStopDebuggingAsync));
            _rpc.AddLocalRpcMethod("tasks/executeTask", new Action<string, JsonElement>(OnExecuteTask));
            _rpc.AddLocalRpcMethod("tasks/terminate", new Action<string>(OnTerminateTask));
            _rpc.AddLocalRpcMethod("workspace/applyEdit", new Func<JsonElement, Task<bool>>(OnApplyEditAsync));

            // workspace.fs — REQUESTS, so an unregistered one is not a silent no-op like the
            // notifications above: it returns a JSON-RPC error, which rejects the promise the
            // extension is awaiting, usually inside activate(). These eight were unhandled.
            _rpc.AddLocalRpcMethod("workspace/fs/readFile", new Func<string, string>(OnFsReadFile));
            _rpc.AddLocalRpcMethod("workspace/fs/writeFile", new Action<string, string>(OnFsWriteFile));
            _rpc.AddLocalRpcMethod("workspace/fs/stat", new Func<string, ExtensionFileStat>(OnFsStat));
            _rpc.AddLocalRpcMethod("workspace/fs/readDirectory", new Func<string, List<object[]>>(OnFsReadDirectory));
            _rpc.AddLocalRpcMethod("workspace/fs/createDirectory", new Action<string>(OnFsCreateDirectory));
            _rpc.AddLocalRpcMethod("workspace/fs/delete", new Action<string, JsonElement>(OnFsDelete));
            _rpc.AddLocalRpcMethod("workspace/fs/rename", new Action<string, string, JsonElement>(OnFsRename));
            _rpc.AddLocalRpcMethod("workspace/fs/copy", new Action<string, string, JsonElement>(OnFsCopy));

            _rpc.AddLocalRpcMethod("workspace/findFiles", new Func<string, string?, int?, List<string>>(OnFindFiles));
            _rpc.AddLocalRpcMethod("workspace/openTextDocument",
                new Func<string?, string?, string?, bool, ExtensionTextDocument>(OnOpenTextDocument));
            _rpc.AddLocalRpcMethod("workspace/saveAll", new Func<bool, Task<bool>>(OnSaveAllAsync));
            _rpc.AddLocalRpcMethod("extensionActivated", new Action<string>(OnExtensionActivated));
            _rpc.AddLocalRpcMethod("log", new Action<string, string>(OnLog));
            _rpc.AddLocalRpcMethod("ready", new Action(OnReady));

            _rpc.StartListening();

            // Start heartbeat monitoring
            _heartbeatTask = RunHeartbeatAsync(_cts.Token);

            // Before any extension activates: most read workspaceFolders in activate().
            await SendWorkspaceFoldersAsync(_workspaceFolders, Array.Empty<string>());
            await SendSettingsAsync();

            IsRunning = true;
            StateChanged?.Invoke(this, true);
            _outputService.WriteLine("[ExtensionHost] Started successfully.", OutputCategory.General);
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Failed to start: {ex.Message}", OutputCategory.General);
            CleanupProcess();
        }
    }

    /// <summary>
    /// Stops the extension host process gracefully.
    /// </summary>
    public async Task StopAsync()
    {
        if (!IsRunning) return;

        IsRunning = false; // first: the process leaving now is not a crash to recover from
        _outputService.WriteLine("[ExtensionHost] Stopping...", OutputCategory.General);

        _cts?.Cancel();

        // Try graceful shutdown via RPC
        if (_rpc != null)
        {
            try
            {
                using var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _rpc.InvokeAsync("shutdown").WaitAsync(shutdownCts.Token);
            }
            catch
            {
                // Ignore errors during shutdown
            }
        }

        CleanupProcess();

        StateChanged?.Invoke(this, false);
        _outputService.WriteLine("[ExtensionHost] Stopped.", OutputCategory.General);
    }

    /// <summary>
    /// What <c>activateExtension</c> answers with (main.js:156/171/233/241). It is an OBJECT, not a
    /// boolean — deserializing it as <c>bool</c> threw
    /// "Error reading boolean. Unexpected token: StartObject" and reported every successful
    /// activation as a failure.
    ///
    /// <para>⛔ Every member carries an explicit <c>[JsonPropertyName]</c>. This channel used to run
    /// the Newtonsoft formatter, which matches property names case-INSENSITIVELY, so PascalCase
    /// members bound the host's camelCase JSON for free. System.Text.Json is case-SENSITIVE by
    /// default, so moving the formatter silently turned every property back to its default —
    /// <c>Activated</c> became false and a successful activation was reported as
    /// "JS activation failed". Naming each property explicitly makes the binding independent of
    /// whichever formatter or naming policy the channel happens to use.</para>
    ///
    /// <para>Public so a test can bind real host JSON against it; these types describe the wire
    /// contract rather than any internal state.</para>
    /// </summary>
    public sealed class ActivationResult
    {
        [JsonPropertyName("activated")] public bool Activated { get; set; }
        [JsonPropertyName("hasMain")] public bool HasMain { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }

    /// <summary>
    /// Shape of <c>deactivateExtension</c>'s reply (main.js:251/271/273). Explicitly named for the
    /// same reason as <see cref="ActivationResult"/>.
    /// </summary>
    public sealed class DeactivationResult
    {
        [JsonPropertyName("deactivated")] public bool Deactivated { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }

    /// <summary>
    /// Sends a request to activate an extension in the host.
    /// </summary>
    public async Task<bool> ActivateExtensionAsync(string extensionId, string extensionPath, string? mainEntry, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null) return false;

        try
        {
            // Named parameters, not positional: main.js reads params.extensionPath / params.extensionId.
            // mainEntry rides along for forward compatibility but the host derives `main` from the
            // extension's own package.json, so it is currently ignored on the far side.
            var result = await _rpc.InvokeWithParameterObjectAsync<ActivationResult?>(
                "activateExtension",
                new { extensionId, extensionPath, mainEntry = mainEntry ?? "" },
                cancellationToken);

            if (result?.Activated == true) return true;

            if (!string.IsNullOrEmpty(result?.Error))
            {
                _outputService.WriteError(
                    $"[ExtensionHost] {extensionId} did not activate: {result!.Error}", OutputCategory.General);
            }

            return false;
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Failed to activate {extensionId}: {ex.Message}", OutputCategory.General);
            return false;
        }
    }

    /// <summary>
    /// Sends a request to deactivate an extension in the host.
    /// </summary>
    public async Task<bool> DeactivateExtensionAsync(string extensionId, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null) return false;

        try
        {
            // ⛔ WaitAsync, not the request's own token: that one only asks the host to stop, and a host the extension keeps
            // busy never answers.
            var result = await _rpc.InvokeWithParameterObjectAsync<DeactivationResult?>(
                "deactivateExtension",
                new { extensionId }).WaitAsync(cancellationToken);

            return result?.Deactivated == true;
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Failed to deactivate {extensionId}: {ex.Message}", OutputCategory.General);
            return false;
        }
    }

    /// <summary>
    /// Executes a command registered by an extension.
    /// </summary>
    public async Task<object?> ExecuteCommandAsync(string commandId, object?[]? args = null, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null)
        {
            throw new InvalidOperationException("Extension host is not running.");
        }

        try
        {
            var result = await _rpc.InvokeWithParameterObjectAsync<object?>(
                "executeCommand",
                new { command = commandId, args = args ?? Array.Empty<object?>() },
                cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Command '{commandId}' failed: {ex.Message}", OutputCategory.General);
            throw;
        }
    }

    /// <summary>
    /// Sends an activation event to the extension host (e.g., "onLanguage:python").
    /// </summary>
    public async Task FireActivationEventAsync(string activationEvent, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null) return;

        try
        {
            await _rpc.InvokeWithParameterObjectAsync(
                "fireActivationEvent",
                new { @event = activationEvent },
                cancellationToken);
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Activation event '{activationEvent}' failed: {ex.Message}", OutputCategory.General);
        }
    }

    /// <summary>
    /// Requests completion items from extension-registered completion providers.
    /// </summary>
    public async Task<JsonElement?> RequestCompletionsAsync(string languageId, string uri, int line, int column, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null) return null;

        try
        {
            // NOTE: main.js registers no "provideCompletions" handler — the live provider path is
            // textDocument/* through RequestProviderAsync. Corrected for shape consistency, but
            // this method is currently a no-op on the far side.
            return await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(
                "provideCompletions",
                new { languageId, uri = ToDocumentUri(uri), line, column },
                cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Requests hover info from extension-registered hover providers.
    /// </summary>
    public async Task<JsonElement?> RequestHoverAsync(string languageId, string uri, int line, int column, CancellationToken cancellationToken = default)
    {
        if (!IsRunning || _rpc == null) return null;

        try
        {
            // Same as provideCompletions: no handler exists on the JS side today.
            return await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(
                "provideHover",
                new { languageId, uri = ToDocumentUri(uri), line, column },
                cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    #region Document Sync Methods

    /// <summary>
    /// Notifies the extension host that a document was opened.
    /// </summary>
    public async Task NotifyDocumentOpenedAsync(string uri, string languageId, int version, string text, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return;
        try { await _rpc.NotifyWithParameterObjectAsync("textDocument/didOpen", new { uri = ToDocumentUri(uri),languageId, version, text }); }
        catch { }
    }

    /// <summary>
    /// Notifies the extension host that a document was changed.
    /// </summary>
    public async Task NotifyDocumentChangedAsync(string uri, int version, string text, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return;
        try { await _rpc.NotifyWithParameterObjectAsync("textDocument/didChange", new { uri = ToDocumentUri(uri),version, text }); }
        catch { }
    }

    /// <summary>
    /// Notifies the extension host that a document was closed.
    /// </summary>
    public async Task NotifyDocumentClosedAsync(string uri, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return;
        try { await _rpc.NotifyWithParameterObjectAsync("textDocument/didClose", new { uri = ToDocumentUri(uri) }); }
        catch { }
    }

    /// <summary>
    /// Notifies the extension host that a document was saved.
    /// </summary>
    public async Task NotifyDocumentSavedAsync(string uri, string? text = null, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return;
        try { await _rpc.NotifyWithParameterObjectAsync("textDocument/didSave", new { uri = ToDocumentUri(uri),text }); }
        catch { }
    }

    #endregion

    #region Provider Request Methods

    /// <summary>
    /// Sends a generic provider request to the extension host.
    /// </summary>
    public async Task<JsonElement?> RequestProviderAsync(string method, object parameters, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            // `parameters` is ALREADY the parameter object — the old `new[] { parameters }` wrapped
            // it in an array, so every provider handler read undefined off it.
            return await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(method, parameters, cts.Token);
        }
        catch { return null; }
    }

    /// <summary>
    /// Normalises a document identity for the extension host, which keys documents by URI while the
    /// IDE identifies them by raw filesystem path.
    ///
    /// <para>Without this the two ends can never agree. The host stores a document under
    /// <c>Uri.parse(path).toString()</c>; for <c>C:\proj\a.js</c> the JS scheme regex is lazy, so it
    /// captures scheme <c>"C"</c>, the backslash normalisation (gated on <c>scheme === 'file'</c>)
    /// never runs, and the key becomes <c>C:%5Cproj%5Ca.js</c>. Lookup then passes the raw string
    /// verbatim. Every provider request missed, permanently and silently.</para>
    ///
    /// <para>It also decides selector matching: with a raw path the derived scheme is <c>"C"</c>, so
    /// <c>{ scheme: 'file' }</c> — the most common VS Code selector shape — scores zero.</para>
    ///
    /// <para>⚠ BEHAVIOUR CHANGE: every uri string every extension sees changes. That is a correction
    /// toward the real VS Code contract, which is <c>file:///</c> URIs rather than Windows paths.</para>
    /// </summary>
    public static string ToDocumentUri(string pathOrUri)
    {
        return ToDocumentUriCore(pathOrUri);
    }

    #region workspace.fs handlers

    // Thin adapters. The work lives in ExtensionFileSystem so it can be tested without a process;
    // these exist only to match the wire shape.
    //
    // ⛔ PARAMETER NAMES ARE THE CONTRACT. StreamJsonRpc binds the JS side's parameter object by
    // EXACT, CASE-SENSITIVE NAME and rejects unknown keys, so `uri`, `content`, `source`, `target`
    // and `options` are fixed by workspace.js:125-184 — renaming one silently unbinds the call.
    //
    // ⛔ `options` MUST have a default. workspace.js passes `options` straight through, and when the
    // extension omits it the value is `undefined` — which JSON.stringify DROPS, so the key never
    // arrives. A parameter with no default fails to bind when its key is absent, which is the exact
    // defect that killed treeView/create.

    private static string OnFsReadFile(string uri) => ExtensionFileSystem.ReadFile(uri);

    private static void OnFsWriteFile(string uri, string content) =>
        ExtensionFileSystem.WriteFile(uri, content);

    private static ExtensionFileStat OnFsStat(string uri) => ExtensionFileSystem.Stat(uri);

    private static List<object[]> OnFsReadDirectory(string uri) =>
        ExtensionFileSystem.ReadDirectory(uri);

    private static void OnFsCreateDirectory(string uri) => ExtensionFileSystem.CreateDirectory(uri);

    private static void OnFsDelete(string uri, JsonElement options = default) =>
        ExtensionFileSystem.Delete(uri, BoolOption(options, "recursive"));

    private static void OnFsRename(string source, string target, JsonElement options = default) =>
        ExtensionFileSystem.Rename(source, target, BoolOption(options, "overwrite"));

    private static void OnFsCopy(string source, string target, JsonElement options = default) =>
        ExtensionFileSystem.Copy(source, target, BoolOption(options, "overwrite"));

    /// <summary>
    /// Reads one boolean out of an optional options object, defaulting to false.
    ///
    /// <para>⛔ The <c>ValueKind</c> check comes FIRST and is not defensive padding:
    /// <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/> THROWS
    /// <see cref="InvalidOperationException"/> on a non-object — it does not return false. An omitted
    /// options key arrives as <c>Undefined</c>, and <c>options: null</c> arrives as <c>Null</c>;
    /// probing either would throw out of the handler and turn a defaulted flag into a failed
    /// request.</para>
    /// </summary>
    private static bool BoolOption(JsonElement options, string name)
    {
        if (options.ValueKind != JsonValueKind.Object) return false;
        if (!options.TryGetProperty(name, out var value)) return false;

        return value.ValueKind == JsonValueKind.True;
    }

    private List<string> OnFindFiles(string include, string? exclude = null, int? maxResults = null)
    {
        var found = new List<string>();
        foreach (var folder in _workspaceFolders)
        {
            if (maxResults is > 0 && found.Count >= maxResults) break;
            found.AddRange(ExtensionWorkspace.FindFiles(folder, include, exclude, maxResults - found.Count));
        }
        return found;
    }

    /// <summary>
    /// ⛔ ONE HANDLER, TWO WIRE SHAPES. workspace.js:216-227 sends either <c>{ uri }</c> or
    /// <c>{ content, language, isVirtual }</c> depending on what the extension asked for. Since
    /// StreamJsonRpc rejects keys it has no parameter for, a handler matching only one shape would
    /// fail the other call outright — so this takes the UNION, every part optional.
    /// </summary>
    private ExtensionTextDocument OnOpenTextDocument(
        string? uri = null,
        string? content = null,
        string? language = null,
        bool isVirtual = false) =>
        ExtensionWorkspace.OpenTextDocument(uri, content, language, isVirtual);

    /// <summary>
    /// Which documents are dirty is the IDE's knowledge, not the host's, so this asks and waits.
    ///
    /// <para>⛔ The wait is BOUNDED. A subscriber that throws before completing the source would
    /// otherwise leave the extension's promise pending forever — a hang with no error, which is
    /// harder to diagnose than a false. On timeout the answer is false: not "saved".</para>
    /// </summary>
    private async Task<bool> OnSaveAllAsync(bool includeUntitled = false)
    {
        var handler = SaveAllRequested;
        if (handler == null)
        {
            _outputService.WriteLine(
                "[ExtensionHost] workspace/saveAll: nothing is listening, reporting not-saved.",
                OutputCategory.General);
            return false;
        }

        var args = new SaveAllRequestedEventArgs { IncludeUntitled = includeUntitled };
        handler(this, args);

        var finished = await Task.WhenAny(args.Completion.Task, Task.Delay(TimeSpan.FromSeconds(30)));

        if (finished != args.Completion.Task)
        {
            _outputService.WriteError(
                "[ExtensionHost] workspace/saveAll timed out after 30s; reporting not-saved.",
                OutputCategory.General);
            return false;
        }

        return args.Completion.Task.Result;
    }

    #endregion

    private static string ToDocumentUriCore(string pathOrUri)
    {
        if (string.IsNullOrWhiteSpace(pathOrUri)) return pathOrUri;

        // Anything that already carries a scheme is left exactly as-is: untitled:, vscode-userdata:
        // and https: are all legitimate document identities, and rewriting them would break them.
        if (HasUriScheme(pathOrUri)) return pathOrUri;

        try
        {
            return new Uri(pathOrUri).AbsoluteUri;
        }
        catch
        {
            // Notifications are fire-and-forget; a malformed path must degrade to itself rather
            // than throw on a path the caller cannot observe.
            return pathOrUri;
        }
    }

    /// <summary>
    /// Whether a string already carries a URI scheme.
    ///
    /// <para>The single-character check is the important part: a Windows drive letter looks exactly
    /// like a scheme, and treating <c>C:</c> as one is precisely the bug this class of code keeps
    /// reproducing — it is what the host's own lazy regex does.</para>
    /// </summary>
    private static bool HasUriScheme(string value)
    {
        var colon = value.IndexOf(':');

        // No colon at all, or a one-letter prefix — i.e. a drive letter, not a scheme.
        if (colon <= 1) return false;
        if (!char.IsLetter(value[0])) return false;

        for (var i = 1; i < colon; i++)
        {
            var c = value[i];
            if (!char.IsLetterOrDigit(c) && c != '+' && c != '.' && c != '-') return false;
        }

        return true;
    }

    public Task<JsonElement?> RequestCompletionAsync(string uri, int line, int character, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/completion", new { uri = ToDocumentUri(uri),position = new { line, character } }, ct);

    public Task<JsonElement?> RequestHoverAsync(string uri, int line, int character, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/hover", new { uri = ToDocumentUri(uri),position = new { line, character } }, ct);

    public Task<JsonElement?> RequestDefinitionAsync(string uri, int line, int character, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/definition", new { uri = ToDocumentUri(uri),position = new { line, character } }, ct);

    public Task<JsonElement?> RequestReferencesAsync(string uri, int line, int character, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/references", new { uri = ToDocumentUri(uri),position = new { line, character } }, ct);

    public Task<JsonElement?> RequestFormattingAsync(string uri, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/formatting", new { uri = ToDocumentUri(uri) }, ct);

    public Task<JsonElement?> RequestCodeActionsAsync(string uri, int startLine, int startChar, int endLine, int endChar, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/codeAction", new { uri = ToDocumentUri(uri),range = new { start = new { line = startLine, character = startChar }, end = new { line = endLine, character = endChar } } }, ct);

    public Task<JsonElement?> RequestDocumentSymbolsAsync(string uri, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/documentSymbol", new { uri = ToDocumentUri(uri) }, ct);

    public Task<JsonElement?> RequestSignatureHelpAsync(string uri, int line, int character, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/signatureHelp", new { uri = ToDocumentUri(uri),position = new { line, character } }, ct);

    public Task<JsonElement?> RequestRenameAsync(string uri, int line, int character, string newName, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/rename", new { uri = ToDocumentUri(uri),position = new { line, character }, newName }, ct);

    public Task<JsonElement?> RequestFoldingRangesAsync(string uri, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/foldingRange", new { uri = ToDocumentUri(uri) }, ct);

    public Task<JsonElement?> RequestInlayHintsAsync(string uri, int startLine, int startChar, int endLine, int endChar, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/inlayHint", new { uri = ToDocumentUri(uri),range = new { start = new { line = startLine, character = startChar }, end = new { line = endLine, character = endChar } } }, ct);

    public Task<JsonElement?> RequestSemanticTokensAsync(string uri, CancellationToken ct = default)
        => RequestProviderAsync("textDocument/semanticTokens", new { uri = ToDocumentUri(uri) }, ct);

    #endregion

    #region Tree View Request Methods

    /// <summary>
    /// Requests children of a tree view element from the extension host.
    /// Pass null for element to get root-level children.
    /// </summary>
    public async Task<JsonElement?> RequestTreeChildrenAsync(string viewId, string? element, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            return await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(
                "treeView/getChildren",
                new { viewId, element },
                cts.Token);
        }
        catch { return null; }
    }

    /// <summary>
    /// Requests the tree item representation for a given element from the extension host.
    /// </summary>
    public async Task<JsonElement?> RequestTreeItemAsync(string viewId, string element, CancellationToken ct = default)
    {
        if (!IsRunning || _rpc == null) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            return await _rpc.InvokeWithParameterObjectAsync<JsonElement?>(
                "treeView/getTreeItem",
                new { viewId, element },
                cts.Token);
        }
        catch { return null; }
    }

    #endregion

    /// <summary>
    /// Tells the extension host which folders are open.
    /// </summary>
    public async Task SetWorkspaceFoldersAsync(IReadOnlyList<string> folders)
    {
        // ⛔ Recorded BEFORE the IsRunning guard. The IDE opens a folder before the host finishes
        // starting, so assigning this after the early return would leave workspace/findFiles with no
        // root — answering "no matches" for every glob, which is indistinguishable from a workspace
        // that genuinely contains nothing. StartAsync sends what is recorded here.
        var before = _workspaceFolders;
        _workspaceFolders = folders;

        if (IsRunning) await SendWorkspaceFoldersAsync(folders.Except(before), before.Except(folders));
    }

    private async Task SendWorkspaceFoldersAsync(IEnumerable<string> added, IEnumerable<string> removed)
    {
        if (_rpc is not { } rpc) return;

        static object[] Describe(IEnumerable<string> folders) => folders
            .Select(f => (object)new { uri = ToDocumentUri(f), name = Path.GetFileName(Path.TrimEndingDirectorySeparator(f)) })
            .ToArray();

        try
        {
            await rpc.NotifyWithParameterObjectAsync("workspace/didChangeWorkspaceFolders",
                new { added = Describe(added), removed = Describe(removed) });
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[ExtensionHost] Could not send the open folders: {ex.Message}", OutputCategory.General);
        }
    }

    #region JSON-RPC Callback Handlers (called by Extension Host)

    /// <summary>
    /// ⛔ The second parameter is <c>command</c>, matching <c>vscode-api/commands.js:27</c>. It was
    /// <c>commandId</c>, which bound nothing — so no extension command has ever registered with
    /// this IDE, and because it is a notification the failure produced no error and no log line.
    /// Not even the ABSENCE was visible: the "Command registered" line lives inside the handler.
    /// </summary>
    private void OnRegisterCommand(string extensionId, string command)
    {
        _outputService.WriteLine($"[ExtensionHost] Command registered: {command} (by {extensionId})", OutputCategory.General);
        CommandRegistered?.Invoke(this, new ExtensionCommandRegisteredArgs
        {
            ExtensionId = extensionId,
            CommandId = command
        });
    }

    /// <summary>
    /// Handles <c>vscode.window.showInformationMessage</c> and friends.
    ///
    /// <para>Parameters mirror <c>vscode-api/window.js:81-87</c> exactly —
    /// <c>{ type, message, options, items, extensionId }</c>. The old signature took four
    /// differently-named parameters, producing
    /// <c>-32602 ... parameter(s) ... 4 - 4, but the request supplies 5</c>.</para>
    ///
    /// <para>⛔ This is the one inbound mismatch that fails LOUDLY, and it is far worse than the
    /// silent ones. <c>showMessage</c> is a REQUEST, so the rejection travels back into the
    /// extension: <c>await vscode.window.showInformationMessage(...)</c> THROWS, and an unhandled
    /// rejection inside <c>activate()</c> aborts activation. Showing a message on activation is
    /// commonplace, so this presents as "that extension doesn't work" rather than as a wire bug.</para>
    ///
    /// <para><paramref name="items"/> are objects <c>{ title }</c> (window.js:78-80), not strings.
    /// <paramref name="options"/> is accepted and currently unused; it carries modal/detail hints
    /// the IDE has nowhere to show yet, and it needs a default because window.js omits the key when
    /// no options were passed.</para>
    /// </summary>
    private async Task<string?> OnShowMessageAsync(
        string type, string message, JsonElement items, string extensionId, JsonElement options = default)
    {
        _outputService.WriteLine($"[ExtensionHost] [{type}] {extensionId}: {message}", OutputCategory.General);

        var eventArgs = new ExtensionMessageEventArgs
        {
            ExtensionId = extensionId,
            Severity = type,
            Message = message,
            Actions = ExtractActionTitles(items),
            ResponseSource = new TaskCompletionSource<string?>()
        };

        MessageReceived?.Invoke(this, eventArgs);

        // Wait for the IDE to respond (e.g., user clicks a button)
        if (eventArgs.Actions.Count > 0 && eventArgs.ResponseSource != null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                cts.Token.Register(() => eventArgs.ResponseSource.TrySetResult(null));
                return await eventArgs.ResponseSource.Task;
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Projects <c>window.js</c>'s normalised items — <c>[{ title }]</c> — into the plain action
    /// titles the IDE presents. Tolerates bare strings too, since an extension may bypass the
    /// facade's normalisation.
    /// </summary>
    private static List<string> ExtractActionTitles(JsonElement items)
    {
        var titles = new List<string>();
        if (items.ValueKind != JsonValueKind.Array) return titles;

        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                titles.Add(item.GetString() ?? "");
            }
            else if (item.ValueKind == JsonValueKind.Object
                     && item.TryGetProperty("title", out var title)
                     && title.ValueKind == JsonValueKind.String)
            {
                titles.Add(title.GetString() ?? "");
            }
        }

        return titles;
    }

    /// <summary>
    /// ⛔ Declares all FOUR keys <c>window.js:98</c> sends —
    /// <c>{ channelId, name, extensionId, log }</c>. It previously took two, and StreamJsonRpc does
    /// NOT tolerate extra JSON keys: a four-key payload fails to bind a two-parameter method even
    /// when both of those names match. The signature must mirror the payload, not the subset the
    /// IDE happens to care about.
    ///
    /// <para>This one mattered more than it looks: creating an output channel is ESLint's first
    /// act, so with this dead its entire diagnostic output had nowhere to go.</para>
    ///
    /// <para><paramref name="channelId"/> — not the display name — is carried through, because that
    /// is the key <c>outputChannel/append</c> addresses.</para>
    /// </summary>
    private void OnCreateOutputChannel(string channelId, string name, string extensionId, bool log = false)
    {
        _outputService.WriteLine($"[ExtensionHost] Output channel created: {name} (by {extensionId})", OutputCategory.General);
        OutputChannelCreated?.Invoke(this, new OutputChannelEventArgs
        {
            ExtensionId = extensionId,
            ChannelName = channelId
        });
    }

    /// <summary>
    /// <c>channelId</c>, not <c>channelName</c> (window.js:104/107/120). Same arity as before and
    /// <c>text</c> already matched — a clean demonstration that arity is not enough and names are
    /// compared exactly.
    ///
    /// <para><c>appendLine</c> appends its own newline on the JS side, so nothing is added here.</para>
    /// </summary>
    private void OnOutputChannelAppend(string channelId, string text)
    {
        OutputChannelMessage?.Invoke(this, new OutputChannelMessageArgs
        {
            ChannelName = channelId,
            Text = text,
            AppendLine = false
        });
    }

    /// <summary>
    /// <c>window.js</c> sends TWO shapes through this one method: an eleven-key update (:172) and a
    /// three-key hide <c>{ id, visible:false, extensionId }</c> (:213). Declaring all eleven with
    /// defaults binds both, because missing named arguments fall back to the C# defaults.
    ///
    /// <para>⛔ These are string/int/bool and must stay so. A <c>JsonElement</c> parameter receiving
    /// a JSON null was measured to FAIL binding, and <c>color</c>, <c>backgroundColor</c> and
    /// <c>accessibilityInformation</c> are all sent as null when unset.</para>
    ///
    /// <para>⚠ Behaviour change: the IDE now receives <c>visible:false</c> hide requests it has
    /// never seen before and should honour them.</para>
    /// </summary>
    private void OnSetStatusBarItem(
        string id, string extensionId, string? text = null, string? tooltip = null,
        string? color = null, string? backgroundColor = null, string? command = null,
        int alignment = 0, int priority = 0, string? name = null,
        string? accessibilityInformation = null, bool visible = true)
    {
        if (!visible)
        {
            Ui?.RemoveStatusBarItem(id);
            return;
        }
        Ui?.UpdateStatusBarItem(new ExtensionStatusBarItem
        {
            Id = id,
            Text = text ?? "",
            Tooltip = tooltip,
            HasCommand = !string.IsNullOrEmpty(command),
            OnRight = alignment == 2,
            Priority = priority
        });
    }

    /// <summary>
    /// Handles <c>languages/registerProvider</c>. All 30 <c>registerXxxProvider</c> entry points in
    /// <c>vscode-api/languages.js</c> funnel through this one notification, so nothing an extension
    /// contributes to the language surface exists until it binds.
    ///
    /// <para>The parameter list mirrors <c>languages.js:53-59</c> EXACTLY —
    /// <c>{ type, id, extensionId, selector, metadata }</c> — because StreamJsonRpc matches named
    /// arguments to parameter names case-sensitively and by exact spelling. The previous signature
    /// took four parameters in a different order, naming two of them <c>selectorJson</c> and
    /// <c>metadataJson</c>, so it never bound: a notification that fails to bind produces no error
    /// response and no log line anywhere. ⛔ Renaming any parameter here silently unbinds the call
    /// again, with no compiler error.</para>
    ///
    /// <para><paramref name="metadata"/> MUST keep its default: <c>languages.js:58</c> sends
    /// <c>metadata || undefined</c>, which omits the key entirely, and a required parameter whose
    /// key is absent fails to bind.</para>
    ///
    /// <para>⛔ <paramref name="id"/> is NUMERIC — <c>provider-registry.js:243</c> allocates it as
    /// <c>_nextId++</c>. Declaring it <c>string</c> looks harmless and binds nothing: types are part
    /// of the match, and the failure is as silent as a name mismatch. A first attempt at this fix
    /// got all five names right and this one type wrong, and the only symptom was the IDE never
    /// logging "Provider registered" while the extension logged that registration had returned.</para>
    ///
    /// <para><c>selector</c> arrives as a JSON ARRAY of filter objects and <c>metadata</c> as an
    /// object; both are re-serialised to their raw text because
    /// <c>ExtensionService.OnProviderRegistered</c> parses them with <c>JsonDocument.Parse</c>.</para>
    /// </summary>
    private void OnRegisterProvider(
        string type, long id, string extensionId,
        JsonElement selector, JsonElement metadata = default)
    {
        _outputService.WriteLine(
            $"[ExtensionHost] Provider registered: {type} (by {extensionId})", OutputCategory.General);

        ProviderRegistered?.Invoke(this, new ProviderRegisteredEventArgs
        {
            ExtensionId = extensionId,
            Type = type,
            SelectorJson = selector.ValueKind == JsonValueKind.Undefined ? null : selector.GetRawText(),
            MetadataJson = metadata.ValueKind == JsonValueKind.Undefined ? null : metadata.GetRawText()
        });
    }

    /// <summary>
    /// Carries an extension's diagnostics to the IDE — the path that puts ESLint's findings in the
    /// Problems panel.
    ///
    /// <para>The third parameter is named <c>collection</c> because that is the key
    /// <c>vscode-api/languages.js:227</c> sends. It was named <c>collectionName</c>, which does not
    /// bind; and because it had no default, the failure was not partial — the ENTIRE invocation
    /// failed to bind, taking <c>uri</c> and <c>diagnostics</c> with it. As a notification it
    /// produced no error response and no log line, so no extension diagnostic has ever reached the
    /// IDE, from any of set/delete/clear.</para>
    ///
    /// <para>The default is required: a publish for a collection-less diagnostic omits the key, and
    /// a parameter with no default fails binding when its key is absent. Do not "tidy" this name to
    /// match the event property — <c>languages/disposeDiagnosticCollection</c> uses
    /// <c>collection</c> too, and renaming the JS would split the pair.</para>
    /// </summary>
    private void OnPublishDiagnostics(string uri, JsonElement diagnostics, string? collection = null)
    {
        DiagnosticsReceived?.Invoke(this, new ExtensionDiagnosticsEventArgs
        {
            Uri = uri,
            Diagnostics = diagnostics,
            CollectionName = collection ?? ""
        });
    }

    /// <summary>
    /// ⛔ <paramref name="title"/> needs an actual DEFAULT, not merely a nullable type.
    /// <c>window.js:258</c> sends only <c>{ viewId, extensionId }</c>; both names already matched,
    /// but two supplied arguments cannot bind a three-parameter method, so this never fired and no
    /// extension tree view was ever created — which is why the getChildren mismatch beneath it was
    /// unreachable. <c>string?</c> describes the VALUE; <c>= null</c> is what makes the PARAMETER
    /// optional, and only the latter affects binding.
    /// </summary>
    private void OnTreeViewCreate(string extensionId, string viewId, string? title = null)
    {
        _outputService.WriteLine($"[ExtensionHost] Tree view created: {viewId} (by {extensionId})", OutputCategory.General);
        Ui?.CreateTreeView(viewId, extensionId, title ?? viewId);
    }

    /// <summary>
    /// The IDE owns the open documents, so this asks and waits, as <see cref="OnSaveAllAsync"/> does. On timeout the
    /// source is completed here, so an edit still queued sees it was already refused and does not start.
    /// </summary>
    private async Task<bool> OnApplyEditAsync(JsonElement edit)
    {
        ApplyEditRequestedEventArgs args;
        try
        {
            args = new ApplyEditRequestedEventArgs { Operations = ExtensionWorkspaceEdit.Parse(edit) };
        }
        catch (Exception ex)
        {
            _outputService.WriteError(
                $"[ExtensionHost] An extension's edit was refused, nothing was changed: {ex.Message}", OutputCategory.General);
            return false;
        }

        var handler = ApplyEditRequested;
        if (handler == null)
        {
            _outputService.WriteError(
                "[ExtensionHost] workspace/applyEdit: nothing is listening, reporting not-applied.", OutputCategory.General);
            return false;
        }

        handler(this, args);

        await Task.WhenAny(args.Completion.Task, Task.Delay(TimeSpan.FromSeconds(30)));
        if (args.Completion.TrySetResult(false))
        {
            _outputService.WriteError(
                "[ExtensionHost] workspace/applyEdit timed out after 30s; reporting not-applied.", OutputCategory.General);
        }

        return await args.Completion.Task;
    }

    private void OnExtensionActivated(string extensionId)
    {
        _outputService.WriteLine($"[ExtensionHost] Extension activated: {extensionId}", OutputCategory.General);
    }

    private void OnLog(string level, string message)
    {
        _outputService.WriteLine($"[ExtensionHost] [{level}] {message}", OutputCategory.General);
    }

    private void OnReady()
    {
        _outputService.WriteLine("[ExtensionHost] Host ready.", OutputCategory.General);
    }

    #endregion

    #region Private Helpers

    private void OnHostProcessExited(object? sender, EventArgs e)
    {
        if (!IsRunning) return;

        var exitCode = _hostProcess?.ExitCode ?? -1;
        _outputService.WriteError($"[ExtensionHost] Process exited unexpectedly with code {exitCode}.", OutputCategory.General);

        IsRunning = false;
        EndWhatExtensionsStarted();
        StateChanged?.Invoke(this, false);
        HostCrashed?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunHeartbeatAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);

                if (_rpc != null && IsRunning)
                {
                    using var hbCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, hbCts.Token);
                    await _rpc.InvokeWithCancellationAsync<bool>("heartbeat", cancellationToken: linked.Token);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _outputService.WriteError($"[ExtensionHost] Heartbeat failed: {ex.Message}", OutputCategory.General);
                // Process may have crashed - the Exited event will handle it
                break;
            }
        }
    }

    /// <summary>
    /// Delegates to <see cref="BasicLang.Runtime.NodeLocator"/>, which owns the probe
    /// chain. The JavaScript backend's test tier needs the same discovery, and a second
    /// copy would let the IDE and the compiler disagree about which Node they found —
    /// CLAUDE.md's shared-resolver rule ("change it once, not per-consumer").
    /// </summary>
    private string? FindNodeExecutable() => BasicLang.Runtime.NodeLocator.Find();

    private void CleanupProcess()
    {
        EndWhatExtensionsStarted();
        _rpc?.Dispose();
        _rpc = null;

        if (_hostProcess != null)
        {
            try
            {
                if (!_hostProcess.HasExited)
                {
                    _hostProcess.Kill(entireProcessTree: true);
                    _hostProcess.WaitForExit(3000);
                }
            }
            catch { }

            _hostProcess.Dispose();
            _hostProcess = null;
        }
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cts?.Cancel();
        CleanupProcess();
        _cts?.Dispose();
    }
}

#region Extension Host Event Args

/// <summary>
/// Event args for when an extension registers a command.
/// </summary>
public class ExtensionCommandRegisteredArgs : EventArgs
{
    public string ExtensionId { get; set; } = "";
    public string CommandId { get; set; } = "";
}

/// <summary>
/// Event args for output channel creation.
/// </summary>
public class OutputChannelEventArgs : EventArgs
{
    public string ExtensionId { get; set; } = "";
    public string ChannelName { get; set; } = "";
}

/// <summary>
/// Event args for output channel messages.
/// </summary>
public class OutputChannelMessageArgs : EventArgs
{
    public string ChannelName { get; set; } = "";
    public string Text { get; set; } = "";
    public bool AppendLine { get; set; }
}

/// <summary>
/// Event args for completion provider registration.
/// </summary>
public class CompletionProviderRegisteredArgs : EventArgs
{
    public string ExtensionId { get; set; } = "";
    public string LanguageId { get; set; } = "";
    public List<string> TriggerCharacters { get; set; } = new();
}

/// <summary>
/// Event args for hover provider registration.
/// </summary>
public class HoverProviderRegisteredArgs : EventArgs
{
    public string ExtensionId { get; set; } = "";
    public string LanguageId { get; set; } = "";
}

/// <summary>
/// Event args for provider registration.
/// </summary>
public class ProviderRegisteredEventArgs : EventArgs
{
    public string ExtensionId { get; set; } = "";
    public string Type { get; set; } = "";
    public string? SelectorJson { get; set; }
    public string? MetadataJson { get; set; }
}

// SaveAllRequestedEventArgs lives in VisualGameStudio.Core.Abstractions.Services alongside the other
// extension event args, because IExtensionService forwards this event and Core cannot see this
// assembly.

#endregion
