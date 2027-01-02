using System.Collections.Concurrent;
using System.Text.Json;
using StreamJsonRpc;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// What extensions ask of the IDE's own windows, and what the IDE tells them back.
/// <para>A parameter's NAME is the key the JavaScript side sends. Renaming one unbinds the call without any error for a
/// notification. Anything with a shape of its own arrives as a JSON string or as an object that is never null, because
/// a <see cref="JsonElement"/> parameter does not accept a JSON null.</para>
/// </summary>
public partial class ExtensionHost
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _openQuestions = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _runningTasks = new();

    private IReadOnlyDictionary<string, object?> _settings = new Dictionary<string, object?>();

    /// <summary>Without one, every request that needs the IDE's windows is refused.</summary>
    public IExtensionUi? Ui { get; set; }

    /// <summary>Where extensions' secrets are kept. They last only as long as this object unless another is given.</summary>
    public ExtensionSecretStore Secrets { get; set; } = new(null);

    /// <summary>The folder extensions keep their own data in, or null for a folder inside each extension.</summary>
    public string? StorageFolder { get; set; }

    /// <summary>The host is gone: nobody is left to answer its questions to, or to stop its tasks.</summary>
    private void EndWhatExtensionsStarted()
    {
        foreach (var started in _openQuestions.Values.Concat(_runningTasks.Values))
        {
            try { started.Cancel(); }
            catch (ObjectDisposedException) { } // it ended at the same moment
        }
    }

    private IExtensionUi RequireUi(string what) =>
        Ui ?? throw new InvalidOperationException($"{what}: the IDE has no window to do this in.");

    private static T Read<T>(JsonElement json) where T : new() => json.Deserialize<T>(ReadOptions) ?? new T();

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    #region Questions

    private async Task<T> AskAsync<T>(string questionId, Func<CancellationToken, Task<T>> ask)
    {
        using var withdrawn = new CancellationTokenSource();
        _openQuestions[questionId] = withdrawn;
        try { return await ask(withdrawn.Token); }
        finally { _openQuestions.TryRemove(questionId, out _); }
    }

    private void OnWithdrawQuestion(string questionId)
    {
        if (!_openQuestions.TryGetValue(questionId, out var question)) return;
        try { question.Cancel(); }
        catch (ObjectDisposedException) { } // answered at the same moment
    }

    private Task<IReadOnlyList<int>?> OnShowQuickPickAsync(
        string questionId, JsonElement options, string extensionId, bool hasValidation = false)
    {
        var ui = RequireUi("showQuickPick");
        return AskAsync(questionId, withdrawn => ui.PickAsync(Read<ExtensionPick>(options), withdrawn));
    }

    private Task<string?> OnShowInputBoxAsync(
        string questionId, JsonElement options, string extensionId, bool hasValidation = false)
    {
        var ui = RequireUi("showInputBox");
        Func<string, Task<string?>> validate = hasValidation
            ? value => ValidateInputAsync(questionId, value)
            : _ => Task.FromResult<string?>(null);
        return AskAsync(questionId, withdrawn => ui.AskTextAsync(Read<ExtensionInput>(options), validate, withdrawn));
    }

    private async Task<string?> ValidateInputAsync(string questionId, string value)
    {
        if (!IsRunning || _rpc == null) return null;
        return await _rpc.InvokeWithParameterObjectAsync<string?>("window/validateInput", new { questionId, value });
    }

    private Task<IReadOnlyList<string>?> OnShowOpenDialogAsync(JsonElement options, string extensionId) =>
        RequireUi("showOpenDialog").ChooseFilesAsync(Read<ExtensionFileDialog>(options));

    private Task<string?> OnShowSaveDialogAsync(JsonElement options, string extensionId) =>
        RequireUi("showSaveDialog").ChooseSaveFileAsync(Read<ExtensionFileDialog>(options));

    #endregion

    #region Editor, settings and commands

    private Task<bool> OnShowTextDocumentAsync(string uri, JsonElement options, string extensionId) =>
        RequireUi("showTextDocument").ShowDocumentAsync(uri, Read<ExtensionDocumentOptions>(options));

    private Task<IReadOnlyList<string>> OnGetLanguagesAsync() => RequireUi("getLanguages").GetLanguagesAsync();

    private Task<bool> OnSetLanguageAsync(string uri, string languageId) =>
        RequireUi("setTextDocumentLanguage").SetLanguageAsync(uri, languageId);

    /// <summary>Answers only after extensions have the new value: they read a setting back right after writing it.</summary>
    private async Task OnConfigurationUpdateAsync(string key, string? value = null, bool workspace = false)
    {
        await RequireUi("configuration.update").UpdateSettingAsync(key, value == null ? null : ParseJson(value), workspace);
        await SendSettingsAsync();
    }

    private Task<string> OnClipboardReadAsync() => RequireUi("clipboard.readText").ReadClipboardAsync();

    private Task OnClipboardWriteAsync(string text) => RequireUi("clipboard.writeText").WriteClipboardAsync(text);

    private Task<bool> OnOpenExternalAsync(string uri) => RequireUi("openExternal").OpenExternalAsync(uri);

    private Task OnExecuteCommandAsync(string command, JsonElement args) =>
        RequireUi("executeCommand").ExecuteCommandAsync(command, args);

    private Task<IReadOnlyList<string>> OnGetCommandsAsync(bool filterInternal = false) =>
        RequireUi("getCommands").GetCommandsAsync();

    private string? OnSecretsGet(string extensionId, string key) => Secrets.Get(extensionId, key);

    private void OnSecretsStore(string extensionId, string key, string value) => Secrets.Set(extensionId, key, value);

    private void OnSecretsDelete(string extensionId, string key) => Secrets.Remove(extensionId, key);

    #endregion

    #region Running things

    private Task<bool> OnStartDebuggingAsync(
        string? name = null, string? configuration = null, string? folder = null, bool noDebug = false) =>
        RequireUi("startDebugging").StartDebuggingAsync(name, configuration == null ? null : ParseJson(configuration), noDebug);

    private Task OnStopDebuggingAsync(string? sessionId = null) => RequireUi("stopDebugging").StopDebuggingAsync();

    /// <summary>Answers as soon as the task is running. How it ended goes to the extension later.</summary>
    private void OnExecuteTask(string executionId, JsonElement task)
    {
        var ui = RequireUi("executeTask");
        var run = Read<ExtensionTask>(task);
        var stop = new CancellationTokenSource();
        _runningTasks[executionId] = stop;
        _ = RunAsync();

        async Task RunAsync()
        {
            int? exitCode = null;
            try { exitCode = await Task.Run(() => ui.RunTaskAsync(run, stop.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _outputService.WriteError($"[ExtensionHost] The task '{run.Name}' failed: {ex.Message}", OutputCategory.General);
            }
            finally
            {
                _runningTasks.TryRemove(executionId, out _);
                stop.Dispose();
            }
            await NotifyAsync("tasks/didEnd", new { executionId, exitCode });
        }
    }

    private void OnTerminateTask(string executionId)
    {
        if (!_runningTasks.TryGetValue(executionId, out var task)) return;
        try { task.Cancel(); }
        catch (ObjectDisposedException) { } // it ended at the same moment
    }

    #endregion

    #region Web pages

    private void OnWebviewCreate(string webviewId, string viewType, string title, string extensionId, bool preserveFocus = false) =>
        Ui?.CreateWebView(webviewId, extensionId, viewType, title, preserveFocus);

    private void OnWebviewSetHtml(string webviewId, string html, string address) => Ui?.SetWebViewPage(webviewId, html, address);

    private void OnWebviewSetTitle(string webviewId, string title) => Ui?.SetWebViewTitle(webviewId, title);

    private void OnWebviewReveal(string webviewId, bool preserveFocus = false) => Ui?.RevealWebView(webviewId, preserveFocus);

    private void OnWebviewDispose(string webviewId) => Ui?.CloseWebView(webviewId);

    private Task<bool> OnWebviewPostMessageAsync(string webviewId, string message) =>
        RequireUi("webview.postMessage").PostToWebViewAsync(webviewId, message);

    #endregion

    #region Trees, status bar and output

    private void OnTreeViewUpdate(string viewId, string title, string description, string message) =>
        Ui?.UpdateTreeView(viewId, title, description, message);

    private void OnTreeViewRefresh(string viewId, string? element = null) => Ui?.RefreshTreeView(viewId, element);

    private void OnTreeViewDispose(string viewId) => Ui?.CloseTreeView(viewId);

    private Task OnTreeViewRevealAsync(string viewId, string[] path, bool select, bool focus, bool expand) =>
        RequireUi("treeView.reveal").RevealTreeItemAsync(viewId, path, select, focus, expand);

    private void OnStatusBarDispose(string id, string extensionId) => Ui?.RemoveStatusBarItem(id);

    private void OnOutputChannelShow(string channelId, bool preserveFocus = false) => Ui?.ShowOutput(preserveFocus);

    #endregion

    #region Telling extensions

    /// <summary>Sends a notification. One that cannot be delivered is dropped: the host is gone, and so is its reader.</summary>
    public async Task NotifyAsync(string method, object parameters)
    {
        if (_rpc == null) return;
        try { await _rpc.NotifyWithParameterObjectAsync(method, parameters); }
        catch (Exception ex) when (ex is ConnectionLostException or ObjectDisposedException or IOException) { }
    }

    /// <summary>The settings extensions read, by their full names. Kept for a host that starts later.</summary>
    public Task SetSettingsAsync(IReadOnlyDictionary<string, object?> settings)
    {
        _settings = settings;
        return IsRunning ? SendSettingsAsync() : Task.CompletedTask;
    }

    private Task SendSettingsAsync() => NotifyAsync("workspace/didChangeConfiguration", new { settings = _settings });

    #endregion
}
