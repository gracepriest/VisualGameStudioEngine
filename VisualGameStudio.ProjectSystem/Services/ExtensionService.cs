using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// Manages IDE extensions with VS Code extension host support.
/// Handles discovery, installation, lifecycle, and static contribution loading
/// (themes, grammars, snippets, language configs) without requiring Node.js.
/// </summary>
public class ExtensionService : IExtensionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// The exact options this service binds a VS Code <c>package.json</c> with. PUBLIC
    /// deliberately — this assembly grants no <c>InternalsVisibleTo</c> for VisualGameStudio.Tests
    /// (precedent: <see cref="IntelliSenseEmissionService"/>, <c>DapSession</c>), and a
    /// manifest-binding test MUST bind under these options rather than a hand-rolled copy: a copy
    /// drifts from production and then proves nothing about what the IDE actually accepts.
    ///
    /// <para><c>PropertyNameCaseInsensitive</c>, <c>ReadCommentHandling</c> and
    /// <c>AllowTrailingCommas</c> are all load-bearing here — real VS Code manifests rely on
    /// each — so a test that omits any of them tests a stricter parser than the one that ships.</para>
    /// </summary>
    public static JsonSerializerOptions ManifestJsonOptions => JsonOptions;

    private readonly List<Extension> _extensions = new();
    private readonly Dictionary<string, bool> _enabledState = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _extensionCommands = new();

    // Extensions whose contributions are registered with the IDE, so none is registered twice or left behind.
    private readonly HashSet<string> _loadedContributions = new(StringComparer.OrdinalIgnoreCase);
    // The snippets each extension added, for taking them out again.
    private readonly Dictionary<string, List<(string Language, string Name)>> _extensionSnippets = new(StringComparer.OrdinalIgnoreCase);
    // Activations under way. The host starts while one is, and starts the other extensions that are due.
    // ⛔ By the extension, not its id: an update has the same id, and must not take the old version's start for its own.
    private readonly ConcurrentDictionary<Extension, Task<bool>> _activations = new();
    private Task? _hostLaunch;
    private readonly object _hostLaunchLock = new();
    // The folders open in the IDE.
    private IReadOnlyList<string> _workspaceFolders = Array.Empty<string>();

    // Activation event tracking: event string -> list of extension IDs
    private readonly Dictionary<string, List<string>> _activationEventIndex = new();
    // Activation events that have happened. An extension that arrives later (discovered, installed, enabled, or back
    // after the host crashed) is due if one of its events is here.
    private readonly HashSet<string> _firedEvents = new();

    // Contributed commands from package.json (commandId -> ContributedCommand)
    private readonly Dictionary<string, ContributedCommand> _contributedCommands = new();
    // Contributed keybindings from package.json
    private readonly List<ContributedKeybinding> _contributedKeybindings = new();
    // Contributed menu items from package.json (menuId -> list of items)
    private readonly Dictionary<string, List<ContributedMenuItem>> _contributedMenuItems = new();
    // Track languages that have extension providers registered
    private readonly ConcurrentDictionary<string, byte> _extensionProviderLanguages = new();

    private readonly string _extensionsDir;
    private readonly string _stateFile;
    private readonly string _storageFolder;
    private readonly ExtensionSecretStore _secrets;
    private IReadOnlyDictionary<string, object?> _settings = new Dictionary<string, object?>();
    private readonly IOutputService _outputService;
    private readonly ITextMateService? _textMateService;
    private readonly ISnippetService? _snippetService;
    private readonly ICommandService? _commandService;
    private readonly IKeybindingService? _keybindingService;

    /// <summary>
    /// The Open VSX acquisition layer: extract, validate, copy, record. ALWAYS present — when the
    /// container supplies none, one is constructed over this service's own extensions directory, so
    /// there is exactly one implementation of "put a .vsix on disk" rather than one per caller.
    ///
    /// <para>⛔ It is acquisition ONLY. It never loads a contribution, activates, or speaks to the
    /// host — that half stays here, and keeping the two halves apart is what stops an install from
    /// registering an extension twice.</para>
    /// </summary>
    private readonly VsixInstaller _vsixInstaller;

    /// <summary>
    /// True when this service constructed the installer itself and must therefore dispose it. An
    /// INJECTED installer belongs to the container, which disposes its own singletons — disposing it
    /// here would close an HttpClient still owned by someone else.
    /// </summary>
    private readonly bool _ownsVsixInstaller;
    private TextMateRegistrar? _textMateRegistrar;
    private ExtensionHost? _extensionHost;
    private bool _disposed;

    /// <param name="extensionsRoot">
    /// Overrides the <c>~/.vgs</c> root that extensions and their enabled-state file live under.
    /// Exists so behaviour at this layer can be tested at all: the path was previously derived from
    /// the user profile unconditionally, so any test that exercised discovery read — and any test
    /// that exercised install would have WRITTEN — inside the developer's own
    /// <c>~/.vgs/extensions</c>. Production passes nothing and is unaffected.
    /// </param>
    /// <param name="vsixInstaller">
    /// The Open VSX acquisition layer (download, extract, manifest validation, copy). Optional, but
    /// NOT a feature toggle: when it is absent one is built over <paramref name="extensionsRoot"/>'s
    /// own extensions directory, so the install path is the same code either way. The parameter
    /// exists so the container can own the lifetime of the instance the IDE uses (it holds an
    /// HttpClient through OpenVsxClient), not so a second install implementation can survive.
    ///
    /// <para>The fallback is safe in tests precisely because it inherits this service's extensions
    /// directory — a self-constructed installer can only ever write where this service already
    /// writes, never into the developer's real <c>~/.vgs/extensions</c>.</para>
    /// </param>
    public ExtensionService(
        IOutputService outputService,
        ITextMateService? textMateService = null,
        ISnippetService? snippetService = null,
        ICommandService? commandService = null,
        IKeybindingService? keybindingService = null,
        string? extensionsRoot = null,
        VsixInstaller? vsixInstaller = null)
    {
        _outputService = outputService;
        _textMateService = textMateService;
        _snippetService = snippetService;
        _commandService = commandService;
        _keybindingService = keybindingService;

        if (_textMateService != null)
        {
            _textMateRegistrar = new TextMateRegistrar(_textMateService);
        }

        var root = extensionsRoot
                   ?? Path.Combine(
                       Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vgs");
        _extensionsDir = Path.Combine(root, "extensions");
        _stateFile = Path.Combine(root, "extensions-state.json");
        _storageFolder = Path.Combine(root, "extension-storage");
        _secrets = new ExtensionSecretStore(Path.Combine(_storageFolder, "secrets.json"));

        Directory.CreateDirectory(_extensionsDir);

        // Assigned only now, because the fallback needs _extensionsDir. Constructing it any earlier
        // would silently point it at the real user profile even when a test passed extensionsRoot.
        _vsixInstaller = vsixInstaller ?? new VsixInstaller(extensionsDir: _extensionsDir);
        _ownsVsixInstaller = vsixInstaller == null;

        LoadState();
    }

    public IReadOnlyList<Extension> InstalledExtensions => _extensions.ToList();

    public IReadOnlyList<Extension> EnabledExtensions => _extensions.Where(e => e.IsEnabled).ToList();

    public string ExtensionsDirectory => _extensionsDir;

    public bool IsExtensionHostRunning => _extensionHost?.IsRunning ?? false;

    public event EventHandler<ExtensionEventArgs>? ExtensionInstalled;
    public event EventHandler<ExtensionEventArgs>? ExtensionUninstalled;
    public event EventHandler<ExtensionEventArgs>? ExtensionEnabled;
    public event EventHandler<ExtensionEventArgs>? ExtensionDisabled;
    public event EventHandler<ExtensionEventArgs>? ExtensionActivated;
    public event EventHandler<ExtensionEventArgs>? ExtensionDeactivated;
    public event EventHandler<bool>? ExtensionHostStateChanged;
    public event EventHandler<ExtensionMessageEventArgs>? ExtensionMessageReceived;
    public event EventHandler<ExtensionContributionsLoadedEventArgs>? ContributionsLoaded;
    public event EventHandler<ExtensionDiagnosticsEventArgs>? ExtensionDiagnosticsReceived;
    public event EventHandler<SaveAllRequestedEventArgs>? SaveAllRequested;
    public event EventHandler<ApplyEditRequestedEventArgs>? ApplyEditRequested;

    #region Discovery

    public async Task<IReadOnlyList<Extension>> DiscoverExtensionsAsync()
    {
        // Discovery is RE-ENTRANT: it runs at startup and again after every install. Everything
        // rebuilt from the manifests below must be cleared alongside _extensions, or each pass
        // stacks another copy on the last — the keybinding and menu registrations append
        // unconditionally, and entries belonging to an extension that has since been uninstalled
        // would otherwise never be forgotten.
        //
        // Only state REBUILT from the manifests below may be cleared here. Two fields look like
        // they belong in this list and do not:
        //
        //   _extensionCommands is fed by OnCommandRegistered — commands an extension registers at
        //   RUNTIME through the host, never rebuilt by discovery. Clearing it would erase a running
        //   extension's commands every time another extension is installed. Its lifecycle is the
        //   uninstall path, which removes by id.
        //
        //   _firedEvents is what has happened in the IDE, not what the manifests say. A discovered
        //   extension is measured against it.
        var found = new List<Extension>();

        foreach (var dir in Directory.Exists(_extensionsDir) ? Directory.GetDirectories(_extensionsDir) : Array.Empty<string>())
        {
            // Check for package.json at root level or in extension/ subdirectory
            var manifestPath = Path.Combine(dir, "package.json");
            var extensionSubDir = Path.Combine(dir, "extension", "package.json");

            string? actualDir = null;
            if (File.Exists(manifestPath))
            {
                actualDir = dir;
            }
            else if (File.Exists(extensionSubDir))
            {
                actualDir = Path.Combine(dir, "extension");
            }

            if (actualDir != null)
            {
                try
                {
                    var extension = await LoadExtensionFromDirectoryAsync(actualDir);
                    if (extension != null)
                    {
                        extension.InstallPath = actualDir;

                        // Two directories can carry the same publisher.name: an update that could
                        // not delete the old version (a file in use) leaves both. The newer one is
                        // the extension; listing both would register every contribution twice.
                        var twin = found.FirstOrDefault(e => IsId(e, extension.Id));
                        if (twin != null)
                        {
                            var ignored = VsixInstaller.IsNewer(extension.Version, twin.Version) ? twin : extension;
                            _outputService.WriteLine(
                                $"[Extensions] Ignoring duplicate of {extension.Id} at {ignored.InstallPath}.",
                                OutputCategory.General);
                            if (ignored == extension) continue;
                            found.Remove(twin);
                        }

                        found.Add(extension);
                    }
                }
                catch (Exception ex)
                {
                    _outputService.WriteError($"[Extensions] Failed to load extension from {dir}: {ex.Message}", OutputCategory.General);
                }
            }
        }

        _extensions.Clear();
        _activationEventIndex.Clear();
        _contributedCommands.Clear();
        _contributedKeybindings.Clear();
        _contributedMenuItems.Clear();
        found.ForEach(AddToCatalog);

        _outputService.WriteLine($"[Extensions] Discovered {_extensions.Count} extension(s).", OutputCategory.General);
        return _extensions;
    }

    private static bool IsId(Extension extension, string id) => extension.Id.Equals(id, StringComparison.OrdinalIgnoreCase);

    private Extension? Find(string extensionId) => _extensions.FirstOrDefault(e => IsId(e, extensionId));

    private static bool HasCode(Extension extension) => !string.IsNullOrEmpty(extension.Manifest?.Main);

    /// <summary>Lists an extension, enabled or disabled as the user left it, with what its manifest offers.</summary>
    private void AddToCatalog(Extension extension)
    {
        extension.IsEnabled = _enabledState.GetValueOrDefault(extension.Id, true);
        extension.Status = extension.IsEnabled ? ExtensionStatus.Installed : ExtensionStatus.Disabled;
        _extensions.Add(extension);

        IndexActivationEvents(extension);
        ParseContributedCommands(extension);
        ParseContributedKeybindings(extension);
        ParseContributedMenus(extension);
    }

    private void RemoveFromCatalog(Extension extension)
    {
        _extensions.Remove(extension);
        _extensionCommands.Remove(extension.Id);
        foreach (var ids in _activationEventIndex.Values) ids.Remove(extension.Id);
        foreach (var id in _contributedCommands.Values.Where(c => c.ExtensionId == extension.Id).Select(c => c.CommandId).ToList())
        {
            _contributedCommands.Remove(id);
        }
        _contributedKeybindings.RemoveAll(k => k.ExtensionId == extension.Id);
        foreach (var items in _contributedMenuItems.Values) items.RemoveAll(m => m.ExtensionId == extension.Id);
    }

    #endregion

    #region Extension Host Lifecycle

    public async Task StartExtensionHostAsync(CancellationToken cancellationToken = default)
    {
        Task launch;
        var mine = false;
        lock (_hostLaunchLock)
        {
            if (_hostLaunch == null)
            {
                if (_extensionHost?.IsRunning == true) return;
                _hostLaunch = Task.Run(() => LaunchHostAsync(cancellationToken));
                mine = true;
            }
            launch = _hostLaunch;
        }

        try
        {
            await launch;
        }
        finally
        {
            if (mine) lock (_hostLaunchLock) _hostLaunch = null;
        }

        // Not waited for: the extension that asked for the host has its own start to get on with.
        if (mine && _extensionHost?.IsRunning == true) _ = ActivateDueExtensionsAsync();
    }

    private async Task LaunchHostAsync(CancellationToken cancellationToken)
    {
        // Find the extension host script
        var scriptPath = FindExtensionHostScript();
        if (scriptPath == null)
        {
            _outputService.WriteError("[Extensions] Extension host script (ExtensionHost/main.js) not found.", OutputCategory.General);
            return;
        }

        _extensionHost?.Dispose(); // one that crashed
        _extensionHost = new ExtensionHost(_outputService, scriptPath);
        _extensionHost.StateChanged += (s, running) =>
        {
            if (!running) Ui?.HostStopped();
            ExtensionHostStateChanged?.Invoke(this, running);
        };
        _extensionHost.MessageReceived += (s, args) => ExtensionMessageReceived?.Invoke(this, args);
        _extensionHost.CommandRegistered += OnCommandRegistered;
        _extensionHost.HostCrashed += OnHostCrashed;
        _extensionHost.DiagnosticsReceived += (s, e) => ExtensionDiagnosticsReceived?.Invoke(this, e);

        // ⛔ Forwarded, NOT answered here. If nothing downstream subscribes, the args' completion is
        // never set and the host's own 30s backstop reports "not saved" — which is the truth. This
        // service must not complete it itself with true just to make the call return.
        _extensionHost.SaveAllRequested += (s, e) => SaveAllRequested?.Invoke(this, e);
        _extensionHost.ApplyEditRequested += (s, e) =>
        {
            if (ApplyEditRequested is { } handler) handler(this, e);
            else e.Completion.TrySetResult(false);
        };
        _extensionHost.Ui = Ui;
        _extensionHost.Secrets = _secrets;
        _extensionHost.StorageFolder = _storageFolder;
        _extensionHost.ProviderRegistered += (s, e) =>
        {
            // Which languages this provider claims decides whether the IDE will ever ASK for it:
            // the hover and completion paths are gated on HasExtensionProviders(languageId).
            foreach (var language in ExtractSelectorLanguages(e.SelectorJson))
            {
                _extensionProviderLanguages.TryAdd(language, 0);
            }
        };

        await _extensionHost.SetSettingsAsync(_settings);
        await _extensionHost.SetWorkspaceFoldersAsync(_workspaceFolders);
        await _extensionHost.StartAsync(cancellationToken);
    }

    #region What the IDE tells extensions

    public IExtensionUi? Ui { get; set; }

    public Task SetSettingsAsync(IReadOnlyDictionary<string, object?> settings)
    {
        _settings = settings;
        return _extensionHost?.SetSettingsAsync(settings) ?? Task.CompletedTask;
    }

    public Task RunTreeItemAsync(string viewId, string element) => TellHostAsync("treeView/run", new { viewId, element });

    public Task NotifyTreeViewChangedAsync(string viewId, string kind, string? element, bool visible) =>
        TellHostAsync("treeView/didChange", new { viewId, kind, element, visible });

    public Task RunStatusBarItemAsync(string id) => TellHostAsync("statusBar/run", new { id });

    public Task NotifyWebViewMessageAsync(string webviewId, string body) =>
        TellHostAsync("webview/didReceiveMessage", new { webviewId, body });

    public Task NotifyWebViewStateAsync(string webviewId, bool active, bool visible) =>
        TellHostAsync("webview/didChangeViewState", new { webviewId, active, visible });

    public Task NotifyWebViewClosedAsync(string webviewId) => TellHostAsync("webview/didClose", new { webviewId });

    public Task NotifyActiveEditorAsync(string? uri, ExtensionSelection? selection) =>
        TellHostAsync("activeEditor/didChange", new { uri = ExtensionHost.ToDocumentUri(uri), selection = Wire(selection) });

    public Task NotifySelectionAsync(string uri, ExtensionSelection selection) =>
        TellHostAsync("activeEditor/didChangeSelection", new { uri = ExtensionHost.ToDocumentUri(uri), selection = Wire(selection) });

    public Task NotifyDebugSessionAsync(bool started, string id, string name, string type) =>
        TellHostAsync(started ? "debug/didStart" : "debug/didStop", new { session = new { id, name, type } });

    private Task TellHostAsync(string method, object parameters) =>
        _extensionHost is { IsRunning: true } host ? host.NotifyAsync(method, parameters) : Task.CompletedTask;

    private static object? Wire(ExtensionSelection? selection) => selection == null ? null : new
    {
        anchor = new { line = selection.AnchorLine, character = selection.AnchorCharacter },
        active = new { line = selection.ActiveLine, character = selection.ActiveCharacter }
    };

    #endregion

    public async Task StopExtensionHostAsync()
    {
        if (_extensionHost == null) return;

        // Deactivate all active extensions
        foreach (var ext in _extensions.Where(e => e.IsActive && HasCode(e)).ToList())
        {
            ext.IsActive = false;
            ext.Status = ExtensionStatus.Installed;
        }

        // What was still starting ends with the host.
        foreach (var starting in _activations.Keys) starting.Status = ExtensionStatus.Installed;
        _activations.Clear();

        await _extensionHost.StopAsync();
        _extensionHost.Dispose();
        _extensionHost = null;
    }

    public async Task RestartExtensionHostAsync(CancellationToken cancellationToken = default)
    {
        _outputService.WriteLine("[Extensions] Restarting extension host...", OutputCategory.General);
        await StopExtensionHostAsync();
        await StartExtensionHostAsync(cancellationToken);
    }

    #endregion

    #region Installation

    public async Task<ExtensionInstallResult> InstallFromFileAsync(string packagePath, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!File.Exists(packagePath))
            {
                return new ExtensionInstallResult { Success = false, Error = "Package file not found" };
            }

            var packageExtension = Path.GetExtension(packagePath).ToLowerInvariant();
            if (packageExtension != ".vsix" && packageExtension != ".zip")
            {
                return new ExtensionInstallResult { Success = false, Error = "Invalid package format. Use .vsix or .zip" };
            }

            // ACQUISITION — extract, validate the manifest, copy into place, record. Delegated so
            // that the extraction guard, the layout flattening and the manifest rules exist once
            // rather than once per caller. This method used to carry its own copy of all three.
            // Off the UI thread: unpacking a large extension takes seconds.
            var info = await Task.Run(() => _vsixInstaller.InstallVsixAsync(packagePath, cancellationToken));

            // RUNTIME — everything the installer deliberately does not do.
            return await RegisterInstalledExtensionAsync(info.InstallPath);
        }
        catch (Exception ex)
        {
            return new ExtensionInstallResult { Success = false, Error = ex.Message };
        }
    }

    public async Task<ExtensionInstallResult> InstallFromUrlAsync(string url, CancellationToken cancellationToken = default)
    {
        try
        {
            // The download leg is delegated too, and that is the point of doing it: the copy this
            // method used to own read the whole response into memory before writing, sent no
            // User-Agent, and inherited HttpClient's 100-second default — which silently truncates
            // a large extension on a slow link into a "corrupt zip". The installer's leg streams
            // through FileDownloader with a ten-minute deadline.
            var info = await Task.Run(() => _vsixInstaller.InstallFromUrlAsync(url, cancellationToken));

            return await RegisterInstalledExtensionAsync(info.InstallPath);
        }
        catch (Exception ex)
        {
            return new ExtensionInstallResult { Success = false, Error = ex.Message };
        }
    }

    /// <summary>
    /// The runtime half of an install: make an extension already on disk LIVE.
    ///
    /// <para>⛔ This is the ONLY place an install registers an extension, and the reason both install
    /// entry points funnel through it. A caller that follows an install with a discovery pass
    /// registers everything a second time — duplicated commands and keybindings that fire twice,
    /// with a symptom that surfaces nowhere near its cause.</para>
    /// </summary>
    private async Task<ExtensionInstallResult> RegisterInstalledExtensionAsync(string installDir)
    {
        var ext = await LoadExtensionFromDirectoryAsync(installDir);
        if (ext == null)
        {
            return new ExtensionInstallResult { Success = false, Error = "Failed to load installed extension" };
        }

        // Discovery sets this on every pass; install did not, so an extension stayed without a path
        // until the next discovery — and uninstall reads it.
        ext.InstallPath = installDir;

        // An update: the version being replaced stops, and gives its commands and keys back, first.
        if (Find(ext.Id) is { } previous)
        {
            await TakeDownAsync(previous);
            RemoveFromCatalog(previous);
            // Files the old version was using while the new one was copied in can go now.
            await Task.Run(() => _vsixInstaller.RemoveOtherVersions(ext.Id, installDir));
        }

        AddToCatalog(ext);
        SaveState();
        _outputService.WriteLine($"[Extensions] Installed: {ext.Name} ({ext.Id} v{ext.Version})", OutputCategory.General);

        if (ext.IsEnabled) await BringUpAsync(ext);
        ExtensionInstalled?.Invoke(this, new ExtensionEventArgs(ext));

        return new ExtensionInstallResult { Success = true, Extension = ext };
    }

    public async Task<bool> UninstallAsync(string extensionId)
    {
        if (Find(extensionId) is not { IsBuiltIn: false } extension) return false;

        await TakeDownAsync(extension);

        try
        {
            await Task.Run(() => _vsixInstaller.UninstallExtension(extension.Id));
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Could not uninstall {extension.Id}: {ex.Message}", OutputCategory.General);
            if (extension.IsEnabled) await BringUpAsync(extension);
            return false;
        }

        RemoveFromCatalog(extension);
        _enabledState.Remove(extension.Id);
        SaveState();

        _outputService.WriteLine($"[Extensions] Uninstalled: {extension.Name} ({extension.Id})", OutputCategory.General);
        ExtensionUninstalled?.Invoke(this, new ExtensionEventArgs(extension));
        return true;
    }

    /// <summary>Makes an enabled extension live: what it contributes, and its code if an event it waits for has
    /// already happened.</summary>
    private async Task BringUpAsync(Extension extension)
    {
        await LoadContributionsAsync(extension);

        if (!HasCode(extension))
        {
            extension.IsActive = true;
            extension.Status = ExtensionStatus.Active;
        }
        else if (await IsDueAsync(extension))
        {
            // An extension may wait for the user in activate(), to answer a question say. It goes on starting; whoever
            // installed or enabled it need not wait for that.
            await Task.WhenAny(ActivateAsync(extension.Id), Task.Delay(TimeSpan.FromSeconds(10)));
        }
    }

    /// <summary>Stops an extension's code and takes back everything it contributed.</summary>
    private async Task TakeDownAsync(Extension extension)
    {
        if (_activations.TryGetValue(extension, out var starting))
        {
            await Task.WhenAny(starting, Task.Delay(TimeSpan.FromSeconds(5)));
            _activations.TryRemove(extension, out _); // from here on that start counts for nothing, whenever it ends
        }

        if (HasCode(extension) && _extensionHost?.IsRunning == true)
        {
            // An extension's own deactivate() runs here, and may never answer.
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _extensionHost.DeactivateExtensionAsync(extension.Id, patience.Token);
        }

        UnloadContributions(extension);
        extension.IsActive = false;
        extension.Status = ExtensionStatus.Installed;
    }

    #endregion

    #region Enable / Disable

    public async Task<bool> EnableAsync(string extensionId)
    {
        if (Find(extensionId) is not { } extension) return false;
        if (extension.IsEnabled) return true;

        extension.IsEnabled = true;
        extension.Status = ExtensionStatus.Installed;
        _enabledState[extension.Id] = true;
        SaveState();

        await BringUpAsync(extension);

        ExtensionEnabled?.Invoke(this, new ExtensionEventArgs(extension));
        return true;
    }

    public async Task<bool> DisableAsync(string extensionId)
    {
        if (Find(extensionId) is not { } extension) return false;

        extension.IsEnabled = false; // first, so nothing starts it again while it stops
        _enabledState[extension.Id] = false;
        SaveState();

        await TakeDownAsync(extension);
        extension.Status = ExtensionStatus.Disabled;

        ExtensionDisabled?.Invoke(this, new ExtensionEventArgs(extension));
        return true;
    }

    #endregion

    #region Activation / Deactivation

    public Extension? GetExtension(string extensionId)
    {
        return Find(extensionId);
    }

    public ExtensionManifest? GetExtensionManifest(string extensionId)
    {
        return Find(extensionId)?.Manifest;
    }

    public async Task<bool> ActivateAsync(string extensionId)
    {
        if (Find(extensionId) is not { IsEnabled: true } extension) return false;
        if (extension.IsActive) return true;

        // Two events can want the same extension at once; its activate() must run once.
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_activations.TryAdd(extension, done.Task))
        {
            return _activations.TryGetValue(extension, out var running) ? await running : extension.IsActive;
        }

        var started = false;
        try
        {
            return started = await ActivateCoreAsync(extension,
                () => _activations.TryGetValue(extension, out var current) && current == done.Task);
        }
        finally
        {
            _activations.TryRemove(new KeyValuePair<Extension, Task<bool>>(extension, done.Task));
            done.TrySetResult(started);
        }
    }

    /// <param name="wanted">False once the extension was stopped while it was starting. Its state is then somebody
    /// else's, and is not touched.</param>
    private async Task<bool> ActivateCoreAsync(Extension extension, Func<bool> wanted)
    {
        var extensionId = extension.Id;
        extension.Status = ExtensionStatus.Activating;

        // Load declarative contributions (grammars, themes, snippets, etc.) regardless of host
        await LoadContributionsAsync(extension);

        // If the extension has a JS entry point, activate it in the extension host
        if (!string.IsNullOrEmpty(extension.Manifest?.Main))
        {
            // Start the host on demand. This is the ONLY place that does: StartExtensionHostAsync's
            // other callers are RestartExtensionHostAsync and the crash handler, and the crash
            // handler can only fire if the host was already up. Without this the check below is a
            // guard whose precondition nothing establishes — every extension with a `main` fell to
            // "static only" forever, which is exactly what 23a631c's fix ran into one layer down.
            if (_extensionHost?.IsRunning != true)
            {
                try
                {
                    await StartExtensionHostAsync();
                }
                catch (Exception ex)
                {
                    // Never fatal: the extension's declarative contributions are already loaded and
                    // stay useful even when Node is missing or the host script cannot be found.
                    _outputService.WriteError(
                        $"[Extensions] Could not start the extension host for {extensionId}: {ex.Message}",
                        OutputCategory.General);
                }
            }

            if (!wanted()) return false;

            if (_extensionHost?.IsRunning != true)
            {
                // Static contributions are already loaded, just mark as active for static-only
                extension.IsActive = true;
                extension.Status = ExtensionStatus.Active;
                ExtensionActivated?.Invoke(this, new ExtensionEventArgs(extension));
                _outputService.WriteLine($"[Extensions] Activated (static only): {extension.Name} ({extensionId})", OutputCategory.General);
                return true;
            }

            var success = await _extensionHost.ActivateExtensionAsync(
                extensionId,
                extension.InstallPath,
                extension.Manifest.Main);

            if (!wanted()) return false;

            if (!success)
            {
                // Its static contributions stay loaded, so it counts as active and is not tried again on every event.
                extension.IsActive = true;
                extension.Status = ExtensionStatus.Error;
                _outputService.WriteError($"[Extensions] JS activation failed for {extensionId}, static contributions still active.", OutputCategory.General);
                return false;
            }
        }

        extension.IsActive = true;
        extension.Status = ExtensionStatus.Active;
        ExtensionActivated?.Invoke(this, new ExtensionEventArgs(extension));
        _outputService.WriteLine($"[Extensions] Activated: {extension.Name} ({extensionId})", OutputCategory.General);
        return true;
    }

    public async Task<bool> DeactivateAsync(string extensionId)
    {
        if (Find(extensionId) is not { IsActive: true } extension) return false;

        extension.Status = ExtensionStatus.Deactivating;
        await TakeDownAsync(extension);
        ExtensionDeactivated?.Invoke(this, new ExtensionEventArgs(extension));
        _outputService.WriteLine($"[Extensions] Deactivated: {extension.Name} ({extensionId})", OutputCategory.General);
        return true;
    }

    public async Task<object?> ExecuteExtensionCommandAsync(string commandId, object?[]? args = null)
    {
        if (_extensionHost?.IsRunning != true)
        {
            throw new InvalidOperationException("Extension host is not running.");
        }

        return await _extensionHost.ExecuteCommandAsync(commandId, args);
    }

    #region Extension Provider Methods

    public bool HasExtensionProviders(string languageId) => _extensionProviderLanguages.ContainsKey(languageId);

    /// <summary>
    /// Converts an extension's diagnostics payload into the IDE's model.
    /// </summary>
    /// <remarks>
    /// ⛔ THE SEVERITY SCALES DIFFER BY ONE, and using the wrong one fails silently.
    /// LSP is Error=1/Warning=2/Information=3/Hint=4; VS Code — which is what an extension sends —
    /// is Error=0/Warning=1/Information=2/Hint=3. Reusing the LSP converter would render every
    /// extension ERROR as a warning and every warning as information: no crash, no log, just
    /// quietly wrong severities. That is why this is a separate function rather than a shared one.
    ///
    /// <para>Positions are 0-based on the wire and 1-based in the IDE, matching the LSP path.</para>
    ///
    /// <para>Every shape here degrades rather than throws: this runs on a notification, so an
    /// exception has nowhere to surface and would simply lose the batch.</para>
    /// </remarks>
    public static IEnumerable<DiagnosticItem> ConvertExtensionDiagnostics(JsonElement diagnostics, string filePath)
    {
        if (diagnostics.ValueKind != JsonValueKind.Array) yield break;

        foreach (var entry in diagnostics.EnumerateArray())
        {
            // One malformed entry must not discard the well-formed ones beside it.
            if (entry.ValueKind != JsonValueKind.Object) continue;

            var item = new DiagnosticItem
            {
                FilePath = filePath,
                Message = entry.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                    ? message.GetString() ?? ""
                    : "",
                Id = entry.TryGetProperty("code", out var code)
                    ? (code.ValueKind == JsonValueKind.String ? code.GetString() ?? "" : code.ToString())
                    : ""
            };

            // VS Code's scale, deliberately not the LSP one. A missing severity is Error, matching
            // VS Code's own default.
            item.Severity = entry.TryGetProperty("severity", out var severity)
                            && severity.ValueKind == JsonValueKind.Number
                            && severity.TryGetInt32(out var severityValue)
                ? severityValue switch
                {
                    0 => DiagnosticSeverity.Error,
                    1 => DiagnosticSeverity.Warning,
                    2 => DiagnosticSeverity.Info,
                    // VS Code's Hint is a faint suggestion. Mapped to Info rather than Hidden so it
                    // stays visible — Hidden is the IDE's "do not surface this" level, and silently
                    // dropping an extension's output is the failure mode this whole area suffers from.
                    3 => DiagnosticSeverity.Info,
                    _ => DiagnosticSeverity.Error
                }
                : DiagnosticSeverity.Error;

            if (entry.TryGetProperty("range", out var range)
                && range.ValueKind == JsonValueKind.Object
                && range.TryGetProperty("start", out var start)
                && start.ValueKind == JsonValueKind.Object)
            {
                item.Line = start.TryGetProperty("line", out var line) && line.TryGetInt32(out var lineValue)
                    ? lineValue + 1
                    : 0;
                item.Column = start.TryGetProperty("character", out var character)
                              && character.TryGetInt32(out var characterValue)
                    ? characterValue + 1
                    : 0;
            }

            yield return item;
        }
    }

    /// <summary>
    /// Turns the document identity an extension reports back into a local path the IDE recognises.
    /// </summary>
    /// <remarks>
    /// The host percent-encodes the drive colon — <c>file:///C%3A/…</c> — while the IDE identifies
    /// documents by plain Windows path. Observed directly: a diagnostic published for
    /// <c>file:///C%3A/Users/…/hover-test.js</c> could never be matched to the open document, so it
    /// never appeared in the Problems panel. This is the inverse of
    /// <see cref="ExtensionHost.ToDocumentUri"/>: canonicalising inside one process is not the same
    /// as agreeing across two.
    /// </remarks>
    public static string ToLocalDocumentPath(string uriOrPath)
    {
        if (string.IsNullOrWhiteSpace(uriOrPath)) return uriOrPath;

        if (!uriOrPath.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return uriOrPath;

        try
        {
            var path = new Uri(uriOrPath).LocalPath;

            // .NET does not see a drive in "c%3A" and answers "/c:/a.js".
            return path.Length >= 3 && path[0] == '/' && char.IsAsciiLetter(path[1]) && path[2] == ':'
                ? path[1..].Replace('/', '\\')
                : path;
        }
        catch (UriFormatException)
        {
            return uriOrPath;
        }
    }

    /// <summary>
    /// Reads the language ids out of a VS Code document selector.
    /// </summary>
    /// <remarks>
    /// ⛔ ORDER IS LOAD-BEARING: <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/>
    /// does NOT return false for a non-object — it THROWS
    /// <see cref="System.InvalidOperationException"/>. The original inline version called it on the
    /// root before checking for an array, so an array selector threw on the first line, landed in a
    /// bare <c>catch { }</c>, and the array-handling branch directly beneath it was unreachable.
    ///
    /// <para>Arrays are the ordinary case, not an edge case: <c>vscode-api/languages.js</c> puts
    /// every selector through <c>_normaliseSelector</c>, which wraps objects and bare strings alike
    /// into an array. So essentially every real selector was discarded, <c>HasExtensionProviders</c>
    /// stayed false forever, and the IDE never asked any extension for anything — while the log
    /// cheerfully reported the provider as registered.</para>
    ///
    /// <para>Public and static so this can be tested directly; it is pure, while the event handler
    /// that consumes it is reachable only through a running extension host.</para>
    /// </remarks>
    public static IEnumerable<string> ExtractSelectorLanguages(string? selectorJson)
    {
        if (string.IsNullOrWhiteSpace(selectorJson)) yield break;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(selectorJson);
        }
        catch (JsonException)
        {
            yield break;
        }

        using (doc)
        {
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                {
                    var language = LanguageOf(item);
                    if (language != null) yield return language;
                }
            }
            else
            {
                var language = LanguageOf(root);
                if (language != null) yield return language;
            }
        }

        // A selector entry is either a filter object with an optional `language`, or a bare
        // language string. Anything else — a scheme-only filter, a number — contributes nothing
        // and must not disturb its neighbours.
        static string? LanguageOf(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var bare = element.GetString();
                return string.IsNullOrEmpty(bare) ? null : bare;
            }

            if (element.ValueKind == JsonValueKind.Object
                && element.TryGetProperty("language", out var languageProperty)
                && languageProperty.ValueKind == JsonValueKind.String)
            {
                var language = languageProperty.GetString();
                return string.IsNullOrEmpty(language) ? null : language;
            }

            return null;
        }
    }

    public async Task<JsonElement?> RequestCompletionAsync(string uri, int line, int character, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestCompletionAsync(uri, line, character, ct);
    }

    public async Task<JsonElement?> RequestHoverAsync(string uri, int line, int character, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestHoverAsync(uri, line, character, ct);
    }

    public async Task<JsonElement?> RequestDefinitionAsync(string uri, int line, int character, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestDefinitionAsync(uri, line, character, ct);
    }

    public async Task<JsonElement?> RequestReferencesAsync(string uri, int line, int character, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestReferencesAsync(uri, line, character, ct);
    }

    public async Task<JsonElement?> RequestFormattingAsync(string uri, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestFormattingAsync(uri, ct);
    }

    public async Task<JsonElement?> RequestDocumentSymbolsAsync(string uri, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestDocumentSymbolsAsync(uri, ct);
    }

    public async Task<JsonElement?> RequestTreeChildrenAsync(string viewId, string? element, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestTreeChildrenAsync(viewId, element, ct);
    }

    public async Task<JsonElement?> RequestTreeItemAsync(string viewId, string element, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return null;
        return await _extensionHost.RequestTreeItemAsync(viewId, element, ct);
    }

    public async Task NotifyDocumentOpenedAsync(string uri, string languageId, int version, string text, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return;
        await _extensionHost.NotifyDocumentOpenedAsync(uri, languageId, version, text, ct);
    }

    public async Task NotifyDocumentChangedAsync(string uri, int version, string text, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return;
        await _extensionHost.NotifyDocumentChangedAsync(uri, version, text, ct);
    }

    public async Task NotifyDocumentClosedAsync(string uri, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return;
        await _extensionHost.NotifyDocumentClosedAsync(uri, ct);
    }

    public async Task NotifyDocumentSavedAsync(string uri, string? text = null, CancellationToken ct = default)
    {
        if (_extensionHost == null || !_extensionHost.IsRunning) return;
        await _extensionHost.NotifyDocumentSavedAsync(uri, text, ct);
    }

    #endregion

    public async Task TriggerActivationEventAsync(string activationEvent)
    {
        _firedEvents.Add(activationEvent);

        // Find extensions that should be activated by this event
        await StartTogetherAsync(_extensions
            .Where(e => e.IsEnabled && !e.IsActive &&
                        (e.ActivationEvents.Contains(activationEvent) || e.ActivationEvents.Contains("*")))
            .ToList());

        // Also forward to the extension host for extensions that are already active
        // but may need to respond to the event
        if (_extensionHost?.IsRunning == true)
        {
            await _extensionHost.FireActivationEventAsync(activationEvent);
        }
    }

    public async Task ActivateStaticContributionsAsync(CancellationToken cancellationToken = default)
    {
        _outputService.WriteLine("[Extensions] Loading static contributions from installed extensions...", OutputCategory.General);

        // Discover all installed extensions
        await DiscoverExtensionsAsync();

        // Activate each enabled extension's static contributions
        var activatedCount = 0;
        foreach (var ext in _extensions.Where(e => e.IsEnabled).ToList())
        {
            if (cancellationToken.IsCancellationRequested) break;

            try
            {
                // Load static contributions (themes, grammars, snippets)
                await LoadContributionsAsync(ext);

                // Mark as active if it has no JS entry point (pure static extension)
                if (string.IsNullOrEmpty(ext.Manifest?.Main))
                {
                    ext.IsActive = true;
                    ext.Status = ExtensionStatus.Active;
                }

                activatedCount++;
            }
            catch (Exception ex)
            {
                _outputService.WriteError($"[Extensions] Failed to activate {ext.Id}: {ex.Message}", OutputCategory.General);
                ext.Status = ExtensionStatus.Error;
            }
        }

        _outputService.WriteLine($"[Extensions] Loaded static contributions from {activatedCount} extension(s).", OutputCategory.General);

        // Fire onStartupFinished LAST, once every extension's declarative contributions are in
        // place. It is the only activation event many real extensions declare — ESLint's manifest
        // lists it and nothing else — so until now those could never activate however well the rest
        // of the pipeline worked. Firing it here rather than earlier means an extension it wakes can
        // rely on other extensions' grammars and themes already being registered.
        //
        // Extensions with a JS entry point will start the host from ActivateAsync; that is a
        // deliberate behaviour change, since it means opening the IDE can now spawn Node.
        if (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await TriggerActivationEventAsync("onStartupFinished");

                // A file or a folder may have been opened before the extensions were known.
                await ActivateDueExtensionsAsync();
            }
            catch (Exception ex)
            {
                _outputService.WriteError(
                    $"[Extensions] onStartupFinished activation failed: {ex.Message}", OutputCategory.General);
            }
        }
    }

    #endregion

    #region Updates

    public async Task<IReadOnlyList<ExtensionUpdate>> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var installed = _extensions.Where(e => !e.IsBuiltIn).ToList();
        var failures = new ConcurrentQueue<string>();
        using var fewAtOnce = new SemaphoreSlim(4);

        var updates = await Task.WhenAll(installed.Select(async ext =>
        {
            await fewAtOnce.WaitAsync(cancellationToken);
            try
            {
                return await _vsixInstaller.FindUpdateAsync(ext.Id, ext.Version, cancellationToken) is { } update
                    ? new ExtensionUpdate { Extension = ext, CurrentVersion = ext.Version, NewVersion = update.Version }
                    : null;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                failures.Enqueue(ex.Message);
                _outputService.WriteError($"[Extensions] Could not check {ext.Id} for an update: {ex.Message}", OutputCategory.General);
                return null;
            }
            finally
            {
                fewAtOnce.Release();
            }
        }));

        // "No updates" would be a guess if nothing could be asked.
        if (installed.Count > 0 && failures.Count == installed.Count)
        {
            throw new InvalidOperationException(failures.First());
        }

        return updates.OfType<ExtensionUpdate>().ToList();
    }

    public async Task<ExtensionInstallResult> UpdateAsync(string extensionId, CancellationToken cancellationToken = default)
    {
        if (Find(extensionId) is not { } extension)
        {
            return new ExtensionInstallResult { Success = false, Error = "It is not installed" };
        }

        try
        {
            return await _vsixInstaller.FindUpdateAsync(extension.Id, extension.Version, cancellationToken) is { } update
                ? await InstallFromUrlAsync(update.DownloadUrl, cancellationToken)
                : new ExtensionInstallResult { Success = false, Error = "No update available" };
        }
        catch (Exception ex)
        {
            return new ExtensionInstallResult { Success = false, Error = ex.Message };
        }
    }

    #endregion

    #region Private Methods

    /// <summary>Starts every enabled extension whose moment has already come.</summary>
    private async Task ActivateDueExtensionsAsync()
    {
        try
        {
            var due = new List<Extension>();
            foreach (var ext in _extensions.Where(e => e.IsEnabled && !e.IsActive && HasCode(e)).ToList())
            {
                if (!_activations.ContainsKey(ext) && await IsDueAsync(ext)) due.Add(ext);
            }
            await StartTogetherAsync(due);
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Could not start the extensions that are due: {ex.Message}", OutputCategory.General);
        }
    }

    /// <summary>Starts extensions side by side: one that waits for the user in activate(), or never comes back, holds up
    /// neither the others nor, for more than ten seconds, the caller.</summary>
    private async Task StartTogetherAsync(IReadOnlyList<Extension> extensions)
    {
        if (extensions.Count == 0) return;
        await Task.WhenAny(Task.WhenAll(extensions.Select(Start)), Task.Delay(TimeSpan.FromSeconds(10)));

        async Task Start(Extension extension)
        {
            try
            {
                await ActivateAsync(extension.Id);
            }
            catch (Exception ex)
            {
                _outputService.WriteError($"[Extensions] Failed to activate {extension.Id}: {ex.Message}", OutputCategory.General);
            }
        }
    }

    private async Task<bool> IsDueAsync(Extension extension)
    {
        var events = extension.ActivationEvents;
        if (events.Count == 0) return _extensionHost?.IsRunning == true;
        if (events.Contains("*") && _firedEvents.Count > 0 || events.Any(_firedEvents.Contains)) return true;

        const string prefix = "workspaceContains:";
        var globs = events.Where(e => e.StartsWith(prefix, StringComparison.Ordinal)).Select(e => e[prefix.Length..]).ToList();
        var folders = _workspaceFolders;
        return globs.Count > 0 && folders.Count > 0
               && await Task.Run(() => folders.Any(folder => globs.Any(glob => ExtensionWorkspace.Contains(folder, glob))));
    }

    private void OnCommandRegistered(object? sender, ExtensionCommandRegisteredArgs args)
    {
        if (!_extensionCommands.ContainsKey(args.ExtensionId))
        {
            _extensionCommands[args.ExtensionId] = new List<string>();
        }
        _extensionCommands[args.ExtensionId].Add(args.CommandId);
    }

    private int _crashRestartCount;
    private const int MaxCrashRestarts = 5;

    private async void OnHostCrashed(object? sender, EventArgs e)
    {
        // Mark everything that ran in the host as inactive
        foreach (var ext in _extensions.Where(e => e.IsActive && HasCode(e)).ToList())
        {
            ext.IsActive = false;
            ext.Status = ExtensionStatus.Installed;
        }

        if (_crashRestartCount >= MaxCrashRestarts)
        {
            _outputService.WriteError($"[Extensions] Extension host crashed {MaxCrashRestarts} times. Not restarting.", OutputCategory.General);
            return;
        }

        _crashRestartCount++;
        _outputService.WriteError($"[Extensions] Extension host crashed. Attempting restart in 5 seconds (attempt {_crashRestartCount}/{MaxCrashRestarts})...", OutputCategory.General);

        await Task.Delay(5000);

        try
        {
            await StartExtensionHostAsync();
            _crashRestartCount = 0; // Reset on successful start
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Failed to restart extension host: {ex.Message}", OutputCategory.General);
        }
    }

    /// <summary>Puts in the texts a manifest keeps in package.nls.json, where "%displayName%" stands for one.</summary>
    private static string Localize(string manifest, string directory)
    {
        var path = Path.Combine(directory, "package.nls.json");
        if (!File.Exists(path)) return manifest;

        try
        {
            using var texts = JsonDocument.Parse(File.ReadAllText(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (texts.RootElement.ValueKind != JsonValueKind.Object) return manifest;

            return System.Text.RegularExpressions.Regex.Replace(manifest, "\"%([^%\"\\\\]+)%\"", m =>
            {
                if (!texts.RootElement.TryGetProperty(m.Groups[1].Value, out var text)) return m.Value;
                if (text.ValueKind == JsonValueKind.Object && text.TryGetProperty("message", out var message)) text = message;
                return text.ValueKind == JsonValueKind.String ? text.GetRawText() : m.Value;
            });
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return manifest;
        }
    }

    private async Task<Extension?> LoadExtensionFromDirectoryAsync(string directory)
    {
        var manifestPath = Path.Combine(directory, "package.json");
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        var json = Localize(await File.ReadAllTextAsync(manifestPath), directory);
        var manifest = JsonSerializer.Deserialize<ExtensionManifest>(json, JsonOptions);

        if (manifest == null)
        {
            return null;
        }

        var extension = new Extension
        {
            Id = $"{manifest.Publisher}.{manifest.Name}",
            Name = manifest.DisplayName ?? manifest.Name,
            Description = manifest.Description,
            Version = manifest.Version,
            Publisher = manifest.Publisher,
            Categories = manifest.Categories,
            Keywords = manifest.Keywords,
            License = manifest.License,
            InstallPath = directory,
            Manifest = manifest,
            ActivationEvents = manifest.ActivationEvents,
            IsEnabled = true,
            Status = ExtensionStatus.Installed
        };

        if (!string.IsNullOrEmpty(manifest.Icon))
        {
            extension.IconPath = Path.Combine(directory, manifest.Icon);
        }

        if (manifest.Repository != null)
        {
            extension.Repository = manifest.Repository.Url;
        }

        // Load contributions from manifest
        if (manifest.Contributes != null)
        {
            extension.Contributions = manifest.Contributes;

            // Report any section the converter had to drop. Deliberately drained HERE rather than
            // in LoadContributionsAsync: that method's Output line sits inside `if (total > 0)`,
            // where total counts successfully loaded contributions. An extension whose only
            // section was the dropped one has total == 0 — exactly the case where silence is
            // worst — so a warning gated on a success counter cannot report a total failure.
            //
            // Severity follows what the section is actually worth. Commands and keybindings are
            // the only two read from this DTO, so losing them is real functional loss: an empty
            // command palette and a dead onCommand path. The rest are either re-parsed from raw
            // JSON further down or read by nothing at all, so reporting them as errors would bury
            // the two that matter.
            foreach (var error in manifest.Contributes.LoadErrors)
            {
                var message =
                    $"[Extensions] {extension.Id}: skipped contributes.{error.Section} — {error.Message}. "
                    + "Other contributions loaded normally.";

                if (error.Section is "commands" or "keybindings" or "contributes")
                {
                    _outputService.WriteError(message, OutputCategory.General);
                }
                else
                {
                    _outputService.WriteLine(message, OutputCategory.General);
                }
            }
        }

        return extension;
    }

    /// <summary>
    /// Loads an extension's declarative contributions. Async because the grammar registrar is
    /// async: this runs on the UI thread (the Extensions panel's Install command is a
    /// RelayCommand) and the registrar's awaits capture the SynchronizationContext, so blocking
    /// on it here deadlocked the IDE on the first successful install. Await, never block.
    /// </summary>
    private async Task LoadContributionsAsync(Extension extension)
    {
        if (string.IsNullOrEmpty(extension.InstallPath) || !Directory.Exists(extension.InstallPath))
            return;

        // Startup, activation and enabling all come through here; a second pass would double every keybinding.
        if (!_loadedContributions.Add(extension.Id)) return;

        var stats = new ExtensionContributionsLoadedEventArgs(extension);

        try
        {
            // Load themes
            stats.ThemesLoaded = LoadThemesFromExtension(extension, stats.ThemeContributions);

            // Load grammars and language configurations via TextMateRegistrar
            stats.GrammarsLoaded = await LoadGrammarsFromExtensionAsync(extension);

            // Load snippets
            stats.SnippetsLoaded = LoadSnippetsFromExtension(extension);

            // Register contributed commands with the IDE command service
            var commandsRegistered = RegisterContributedCommandsWithIDE(extension);

            // Register contributed keybindings with the IDE keybinding service
            var keybindingsRegistered = RegisterContributedKeybindingsWithIDE(extension);

            var total = stats.ThemesLoaded + stats.GrammarsLoaded + stats.SnippetsLoaded
                        + commandsRegistered + keybindingsRegistered;
            if (total > 0)
            {
                _outputService.WriteLine(
                    $"[Extensions] Loaded contributions from {extension.Name}: " +
                    $"{stats.ThemesLoaded} theme(s), {stats.GrammarsLoaded} grammar(s), " +
                    $"{stats.SnippetsLoaded} snippet file(s), " +
                    $"{commandsRegistered} command(s), {keybindingsRegistered} keybinding(s)",
                    OutputCategory.General);

                ContributionsLoaded?.Invoke(this, stats);
            }
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Failed to load contributions from {extension.Name}: {ex.Message}", OutputCategory.General);
        }
    }

    private void UnloadContributions(Extension extension)
    {
        if (!_loadedContributions.Remove(extension.Id)) return;

        // Unregister grammars loaded from this extension
        _textMateRegistrar?.UnregisterExtension(extension.Id);

        if (_extensionSnippets.Remove(extension.Id, out var snippets))
        {
            // The snippet store is the user's own: only what is still this extension's goes.
            foreach (var (language, name) in snippets)
            {
                if (_snippetService!.GetSnippets(language).Any(s => s.Name == name && s.Source == SnippetSource(extension)))
                {
                    _snippetService.RemoveUserSnippet(language, name);
                }
            }
        }

        // Unregister commands contributed by this extension
        if (_commandService != null)
        {
            foreach (var cmd in _contributedCommands.Values.Where(c => c.ExtensionId == extension.Id))
            {
                _commandService.UnregisterCommand(cmd.CommandId);
            }
        }

        // Remove keybindings contributed by this extension
        // (keybinding service tracks by ExtensionId so we remove matching ones)
        if (_keybindingService != null)
        {
            foreach (var kb in _contributedKeybindings.Where(k => k.ExtensionId == extension.Id))
            {
                try
                {
                    var chord = KeyChord.Parse(kb.Key);
                    _keybindingService.RemoveKeybinding(kb.CommandId, chord);
                }
                catch
                {
                    // Ignore parse errors during cleanup
                }
            }
        }
    }

    /// <summary>
    /// Registers contributed commands with the IDE command service so they can be executed.
    /// </summary>
    private int RegisterContributedCommandsWithIDE(Extension extension)
    {
        if (_commandService == null) return 0;
        if (extension.Contributions?.Commands == null) return 0;

        var count = 0;
        foreach (var cmd in extension.Contributions.Commands)
        {
            if (string.IsNullOrEmpty(cmd.Command)) continue;
            if (_commandService.IsCommandRegistered(cmd.Command)) continue;

            var commandId = cmd.Command;
            _commandService.RegisterCommand(commandId, async _ =>
            {
                await ExecuteContributedCommandAsync(commandId);
            });
            count++;
        }
        return count;
    }

    /// <summary>
    /// Registers contributed keybindings with the IDE keybinding service.
    /// </summary>
    private int RegisterContributedKeybindingsWithIDE(Extension extension)
    {
        if (_keybindingService == null) return 0;
        if (extension.Contributions?.Keybindings == null) return 0;

        var count = 0;
        foreach (var kb in extension.Contributions.Keybindings)
        {
            if (string.IsNullOrEmpty(kb.Command) || string.IsNullOrEmpty(kb.Key)) continue;

            try
            {
                var chord = KeyChord.Parse(kb.Key);
                var keybinding = new Keybinding
                {
                    CommandId = kb.Command,
                    Key = chord,
                    When = kb.When,
                    ExtensionId = extension.Id,
                    Source = KeybindingSource.Extension
                };
                _keybindingService.RegisterKeybinding(keybinding);
                count++;
            }
            catch (Exception ex)
            {
                _outputService.WriteError($"[Extensions] Failed to register keybinding '{kb.Key}' for '{kb.Command}': {ex.Message}", OutputCategory.General);
            }
        }
        return count;
    }

    /// <summary>
    /// Parses an extension's contributed themes into TextMate themes and records each theme
    /// file's absolute path in <paramref name="themeFilePaths"/>. Parsing alone does NOT make a
    /// theme selectable: the theme registry lives in the Shell, so the paths are surfaced on
    /// ContributionsLoaded for the Shell to register. Without that the loaded theme object is
    /// discarded and the count reports work attempted rather than work completed.
    /// </summary>
    private int LoadThemesFromExtension(Extension extension, List<ExtensionThemeContribution>? themeContributions = null)
    {
        if (_textMateService == null) return 0;

        var packageJsonPath = Path.Combine(extension.InstallPath, "package.json");
        if (!File.Exists(packageJsonPath)) return 0;

        try
        {
            var json = File.ReadAllText(packageJsonPath);
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            var root = doc.RootElement;
            if (!root.TryGetProperty("contributes", out var contributes)) return 0;
            if (!contributes.TryGetProperty("themes", out var themes)) return 0;

            var count = 0;
            foreach (var themeEntry in themes.EnumerateArray())
            {
                var themePath = themeEntry.TryGetProperty("path", out var pathEl) ? pathEl.GetString() : null;
                var label = themeEntry.TryGetProperty("label", out var labelEl) ? labelEl.GetString() : null;
                var uiTheme = themeEntry.TryGetProperty("uiTheme", out var uiEl) ? uiEl.GetString() : "vs-dark";

                if (string.IsNullOrEmpty(themePath)) continue;

                var fullPath = Path.Combine(extension.InstallPath, themePath.TrimStart('/'));
                if (!File.Exists(fullPath)) continue;

                // Surface the contribution even if TextMate parsing below fails — the Shell's
                // theme loader (VsCodeThemeLoader) is a different, more capable parser and may
                // well handle a file this one chokes on. The manifest label travels with the
                // path: theme files' internal names are not unique (Dracula's two variants both
                // call themselves "Dracula"), so deriving identity from the file loses one.
                themeContributions?.Add(new ExtensionThemeContribution
                {
                    Path = fullPath,
                    Label = label,
                    UiTheme = uiTheme
                });

                try
                {
                    var themeJson = File.ReadAllText(fullPath);
                    var theme = _textMateService.LoadThemeFromJson(themeJson, label ?? Path.GetFileNameWithoutExtension(fullPath));
                    if (theme != null)
                    {
                        theme.Type = uiTheme switch
                        {
                            "vs" => "light",
                            "vs-dark" => "dark",
                            "hc-black" => "hc-dark",
                            "hc-light" => "hc-light",
                            _ => "dark"
                        };
                        count++;
                    }
                }
                catch (Exception ex)
                {
                    _outputService.WriteError($"[Extensions] Failed to load theme '{label}' from {extension.Name}: {ex.Message}", OutputCategory.General);
                }
            }
            return count;
        }
        catch
        {
            return 0;
        }
    }

    private async Task<int> LoadGrammarsFromExtensionAsync(Extension extension)
    {
        if (_textMateRegistrar == null) return 0;

        try
        {
            return await _textMateRegistrar.RegisterFromExtensionAsync(extension.InstallPath, extension.Id);
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Failed to load grammars from {extension.Name}: {ex.Message}", OutputCategory.General);
            return 0;
        }
    }

    private static string SnippetSource(Extension extension) => $"extension:{extension.Id}";

    private int LoadSnippetsFromExtension(Extension extension)
    {
        if (_snippetService == null) return 0;

        var packageJsonPath = Path.Combine(extension.InstallPath, "package.json");
        if (!File.Exists(packageJsonPath)) return 0;

        try
        {
            var json = File.ReadAllText(packageJsonPath);
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            var root = doc.RootElement;
            if (!root.TryGetProperty("contributes", out var contributes)) return 0;
            if (!contributes.TryGetProperty("snippets", out var snippets)) return 0;

            var count = 0;
            foreach (var snippetEntry in snippets.EnumerateArray())
            {
                var language = snippetEntry.TryGetProperty("language", out var langEl) ? langEl.GetString() : null;
                var snippetPath = snippetEntry.TryGetProperty("path", out var pathEl) ? pathEl.GetString() : null;

                if (string.IsNullOrEmpty(snippetPath)) continue;

                var fullPath = Path.Combine(extension.InstallPath, snippetPath.TrimStart('/'));
                if (!File.Exists(fullPath)) continue;

                try
                {
                    var snippetJson = File.ReadAllText(fullPath);
                    var parsedSnippets = ParseVSCodeSnippets(snippetJson, language ?? "");
                    if (!_extensionSnippets.TryGetValue(extension.Id, out var added))
                    {
                        _extensionSnippets[extension.Id] = added = new();
                    }
                    foreach (var snippet in parsedSnippets)
                    {
                        snippet.Source = SnippetSource(extension);
                        added.Add((snippet.Scope, snippet.Name));
                        _snippetService.AddUserSnippet(snippet.Scope, snippet);
                    }
                    if (parsedSnippets.Count > 0) count++;
                }
                catch (Exception ex)
                {
                    _outputService.WriteError($"[Extensions] Failed to load snippets from {extension.Name}: {ex.Message}", OutputCategory.General);
                }
            }
            return count;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Parses VS Code format snippet JSON: { "name": { prefix, body, description } }
    /// </summary>
    private static List<Snippet> ParseVSCodeSnippets(string json, string language)
    {
        var result = new List<Snippet>();

        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var name = prop.Name;
                var entry = prop.Value;

                var prefix = "";
                if (entry.TryGetProperty("prefix", out var prefixEl))
                {
                    prefix = prefixEl.ValueKind == JsonValueKind.Array
                        ? prefixEl.EnumerateArray().FirstOrDefault().GetString() ?? ""
                        : prefixEl.GetString() ?? "";
                }

                var body = Array.Empty<string>();
                if (entry.TryGetProperty("body", out var bodyEl))
                {
                    if (bodyEl.ValueKind == JsonValueKind.Array)
                    {
                        body = bodyEl.EnumerateArray()
                            .Select(e => e.GetString() ?? "")
                            .ToArray();
                    }
                    else if (bodyEl.ValueKind == JsonValueKind.String)
                    {
                        body = (bodyEl.GetString() ?? "").Split('\n');
                    }
                }

                var description = entry.TryGetProperty("description", out var descEl)
                    ? descEl.GetString() ?? ""
                    : "";

                var scope = language;
                if (entry.TryGetProperty("scope", out var scopeEl))
                {
                    scope = scopeEl.GetString() ?? language;
                }

                result.Add(new Snippet
                {
                    Name = name,
                    Prefix = prefix,
                    Body = body,
                    Description = description,
                    Scope = scope,
                    IsBuiltIn = false,
                    Category = "Extension"
                });
            }
        }
        catch
        {
            // Skip malformed snippet files
        }

        return result;
    }

    private string? FindExtensionHostScript()
    {
        // Check alongside the application executable
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "ExtensionHost", "main.js"),
            Path.Combine(baseDir, "Services", "ExtensionHost", "main.js"),
            // Development paths
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "VisualGameStudio.ProjectSystem", "Services", "ExtensionHost", "main.js")),
            // Relative to extensions dir
            Path.Combine(Path.GetDirectoryName(_extensionsDir) ?? "", "ExtensionHost", "main.js"),
            // Legacy paths (fallback)
            Path.Combine(baseDir, "ExtensionHostMain.js"),
            Path.Combine(baseDir, "Services", "ExtensionHostMain.js"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private void LoadState()
    {
        if (File.Exists(_stateFile))
        {
            try
            {
                var json = File.ReadAllText(_stateFile);
                var state = JsonSerializer.Deserialize<Dictionary<string, bool>>(json, JsonOptions);
                if (state != null)
                {
                    foreach (var kvp in state)
                    {
                        _enabledState[kvp.Key] = kvp.Value;
                    }
                }
            }
            catch
            {
                // Ignore state load errors
            }
        }
    }

    private void SaveState()
    {
        try
        {
            var dir = Path.GetDirectoryName(_stateFile);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // Save both enabled/disabled state
            var state = new Dictionary<string, bool>();
            foreach (var ext in _extensions)
            {
                state[ext.Id] = ext.IsEnabled;
            }
            foreach (var kvp in _enabledState)
            {
                if (!state.ContainsKey(kvp.Key))
                {
                    state[kvp.Key] = kvp.Value;
                }
            }

            var json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(_stateFile, json);
        }
        catch
        {
            // Ignore state save errors
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }

    #endregion

    #region Contributed Commands, Keybindings, Menus

    public IReadOnlyList<ContributedCommand> GetContributedCommands()
    {
        return _contributedCommands.Values.Where(c => IsEnabled(c.ExtensionId)).ToList();
    }

    private bool IsEnabled(string extensionId) => Find(extensionId)?.IsEnabled == true;

    public IReadOnlyList<ContributedKeybinding> GetContributedKeybindings()
    {
        return _contributedKeybindings.Where(k => IsEnabled(k.ExtensionId)).ToList();
    }

    public IReadOnlyList<ContributedMenuItem> GetContributedMenuItems(string menuId)
    {
        if (_contributedMenuItems.TryGetValue(menuId, out var items))
        {
            return items.Where(m => IsEnabled(m.ExtensionId)).ToList();
        }
        return Array.Empty<ContributedMenuItem>();
    }

    public async Task ExecuteContributedCommandAsync(string commandId)
    {
        if (!_contributedCommands.TryGetValue(commandId, out var contributed))
        {
            _outputService.WriteError($"[Extensions] Unknown contributed command: {commandId}", OutputCategory.General);
            return;
        }

        // Ensure the owning extension is activated (onCommand activation event)
        var extension = _extensions.FirstOrDefault(e => e.Id == contributed.ExtensionId);
        if (extension != null && extension.IsEnabled && !extension.IsActive)
        {
            _outputService.WriteLine($"[Extensions] Activating {extension.Name} for command: {commandId}", OutputCategory.General);
            await ActivateAsync(extension.Id);
        }

        // If the extension has a runtime, send the command to the extension host
        if (contributed.HasRuntime)
        {
            if (_extensionHost?.IsRunning == true)
            {
                try
                {
                    await _extensionHost.ExecuteCommandAsync(commandId);
                }
                catch (Exception ex)
                {
                    _outputService.WriteError($"[Extensions] Command '{commandId}' failed: {ex.Message}", OutputCategory.General);
                }
            }
            else
            {
                _outputService.WriteError($"[Extensions] Cannot execute '{commandId}': extension host is not running.", OutputCategory.General);
            }
        }
        else
        {
            _outputService.WriteLine($"[Extensions] Command '{commandId}' is not available (extension has no runtime).", OutputCategory.General);
        }
    }

    public async Task NotifyLanguageOpenedAsync(string languageId)
    {
        if (string.IsNullOrEmpty(languageId)) return;

        var activationEvent = $"onLanguage:{languageId}";

        // Avoid redundant activations for the same language
        if (!_firedEvents.Add(activationEvent)) return;

        _outputService.WriteLine($"[Extensions] Language opened: {languageId}", OutputCategory.General);
        await TriggerActivationEventAsync(activationEvent);
    }

    public async Task SetWorkspaceFoldersAsync(IReadOnlyList<string> folders)
    {
        var open = folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (open.SequenceEqual(_workspaceFolders)) return;

        _workspaceFolders = open;
        if (_extensionHost != null) await _extensionHost.SetWorkspaceFoldersAsync(open);
        await ActivateDueExtensionsAsync();
    }

    #endregion

    #region Activation Event Indexing

    private void IndexActivationEvents(Extension extension)
    {
        foreach (var evt in extension.ActivationEvents)
        {
            if (!_activationEventIndex.TryGetValue(evt, out var extList))
            {
                extList = new List<string>();
                _activationEventIndex[evt] = extList;
            }
            if (!extList.Contains(extension.Id))
            {
                extList.Add(extension.Id);
            }
        }
    }

    private void ParseContributedCommands(Extension extension)
    {
        if (extension.Contributions?.Commands == null) return;

        var hasRuntime = !string.IsNullOrEmpty(extension.Manifest?.Main);

        foreach (var cmd in extension.Contributions.Commands)
        {
            if (string.IsNullOrEmpty(cmd.Command)) continue;

            _contributedCommands[cmd.Command] = new ContributedCommand
            {
                CommandId = cmd.Command,
                Title = cmd.Title,
                Category = cmd.Category,
                ExtensionId = extension.Id,
                HasRuntime = hasRuntime
            };
        }
    }

    private void ParseContributedKeybindings(Extension extension)
    {
        if (extension.Contributions?.Keybindings == null) return;

        foreach (var kb in extension.Contributions.Keybindings)
        {
            if (string.IsNullOrEmpty(kb.Command) || string.IsNullOrEmpty(kb.Key)) continue;

            _contributedKeybindings.Add(new ContributedKeybinding
            {
                CommandId = kb.Command,
                Key = kb.Key,
                Mac = kb.Mac,
                Linux = kb.Linux,
                When = kb.When,
                ExtensionId = extension.Id
            });
        }
    }

    private void ParseContributedMenus(Extension extension)
    {
        if (string.IsNullOrEmpty(extension.InstallPath)) return;

        var packageJsonPath = Path.Combine(extension.InstallPath, "package.json");
        if (!File.Exists(packageJsonPath)) return;

        try
        {
            var json = File.ReadAllText(packageJsonPath);
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            var root = doc.RootElement;
            if (!root.TryGetProperty("contributes", out var contributes)) return;
            if (!contributes.TryGetProperty("menus", out var menus)) return;

            // menus is { "editor/context": [...], "explorer/context": [...], ... }
            foreach (var menuProp in menus.EnumerateObject())
            {
                var menuId = menuProp.Name;
                if (menuProp.Value.ValueKind != JsonValueKind.Array) continue;

                foreach (var entry in menuProp.Value.EnumerateArray())
                {
                    var commandId = entry.TryGetProperty("command", out var cmdEl) ? cmdEl.GetString() : null;
                    if (string.IsNullOrEmpty(commandId)) continue;

                    var group = entry.TryGetProperty("group", out var groupEl) ? groupEl.GetString() : null;
                    var when = entry.TryGetProperty("when", out var whenEl) ? whenEl.GetString() : null;

                    // Resolve display title from contributed commands
                    var title = commandId;
                    string? category = null;
                    if (_contributedCommands.TryGetValue(commandId, out var contributed))
                    {
                        title = contributed.Title;
                        category = contributed.Category;
                    }

                    if (!_contributedMenuItems.TryGetValue(menuId, out var menuList))
                    {
                        menuList = new List<ContributedMenuItem>();
                        _contributedMenuItems[menuId] = menuList;
                    }

                    menuList.Add(new ContributedMenuItem
                    {
                        MenuId = menuId,
                        CommandId = commandId,
                        Group = group,
                        When = when,
                        ExtensionId = extension.Id,
                        Title = title,
                        Category = category
                    });
                }
            }
        }
        catch (Exception ex)
        {
            _outputService.WriteError($"[Extensions] Failed to parse menus from {extension.Name}: {ex.Message}", OutputCategory.General);
        }
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _extensionHost?.Dispose();

        // Only when we built it. An injected installer is a container singleton with a longer
        // lifetime than this service, and disposing it here would close an HttpClient still in use.
        if (_ownsVsixInstaller)
        {
            _vsixInstaller.Dispose();
        }
    }
}
