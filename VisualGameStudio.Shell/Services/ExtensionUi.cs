using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Utilities;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.ViewModels.Panels;
using VisualGameStudio.Shell.Views.Dialogs;

namespace VisualGameStudio.Shell.Services;

/// <summary>What only the main window can do for an extension. Called on the UI thread.</summary>
public interface IExtensionUiWindow
{
    /// <summary>Opens a file, or brings its tab to the front. Null when it could not be opened.</summary>
    Task<CodeEditorDocumentViewModel?> OpenDocumentAsync(string path);

    CodeEditorDocumentViewModel? FindOpenDocument(string path);

    /// <summary>Runs a command of the IDE by the name VS Code gives it. False when there is none.</summary>
    Task<bool> RunCommandAsync(string command);

    IReadOnlyList<string> Commands { get; }

    Task<bool> StartDebuggingAsync(string? name, JsonElement? configuration, bool noDebug);

    Task StopDebuggingAsync();

    Task<int> RunTaskAsync(ExtensionTask task, CancellationToken stop);

    /// <summary>A document was given another language than its file name says.</summary>
    void LanguageChanged(string path, string languageId);
}

/// <summary>Shows on the screen what extensions ask for, and tells them what the user does with it.</summary>
public sealed class ExtensionUi : IExtensionUi
{
    private readonly IExtensionService _extensions;
    private readonly DockFactory _dock;
    private readonly IDialogService _dialogs;
    private readonly ISettingsService _settings;
    private readonly StatusBarViewModel _statusBar;
    private readonly IExtensionUiWindow _window;

    // Touched on the UI thread only.
    private readonly Dictionary<string, WebViewDocumentViewModel> _pages = new();
    private readonly Dictionary<string, (bool Active, bool Visible)> _pageStates = new();
    private readonly Dictionary<string, TreeViewPanelViewModel> _trees = new();

    public ExtensionUi(
        IExtensionService extensions, DockFactory dock, IDialogService dialogs, ISettingsService settings,
        StatusBarViewModel statusBar, IExtensionUiWindow window)
    {
        _extensions = extensions;
        _dock = dock;
        _dialogs = dialogs;
        _settings = settings;
        _statusBar = statusBar;
        _window = window;

        _dock.DockableClosed += (_, e) =>
        {
            if (e.Dockable is WebViewDocument { ViewModel: { } page } && Forget(page)) _ = _extensions.NotifyWebViewClosedAsync(page.PanelId);
        };
        _dock.ActiveDockableChanged += (_, _) => SendPageStates();
        _dock.FocusedDockableChanged += (_, _) => SendPageStates();
        _statusBar.ExtensionItemClicked += (_, id) => _ = _extensions.RunStatusBarItemAsync(id);
    }

    /// <summary>The window dialogs belong to. A question without one is answered as if the user had closed it.</summary>
    public Func<Window?> Owner { get; set; } = () =>
        (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    /// <summary>The trees extensions have made, for the View menu.</summary>
    public ObservableCollection<TreeViewPanelViewModel> Trees { get; } = new();

    public void ShowTree(TreeViewPanelViewModel tree) => _dock.ActivateTool(DockFactory.ToolIdOf(tree));

    #region The UI thread

    // Always posted, also from the UI thread: what extensions send must take effect in the order they sent it.
    // ⛔ With a catch: nobody awaits this, and an exception out of a posted call ends the IDE.
    private void OnUi(Action work) => Dispatcher.UIThread.Post(() =>
    {
        try { work(); }
        catch (Exception ex) { ReportProblem($"[Extensions] Could not show what an extension asked for: {ex}"); }
    });

    /// <summary>Where a request that failed without anyone waiting for its answer is written down.</summary>
    public Action<string> ReportProblem { get; set; } = text => Debug.WriteLine(text);

    private static Task<T> AskUi<T>(Func<Task<T>> work)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try { answer.TrySetResult(await work()); }
            catch (Exception ex) { answer.TrySetException(ex); }
        });
        return answer.Task;
    }

    private static Task AskUi(Func<Task> work) => AskUi(async () =>
    {
        await work();
        return true;
    });

    #endregion

    #region Questions

    public Task<IReadOnlyList<int>?> PickAsync(ExtensionPick pick, CancellationToken withdrawn) =>
        AskUi(() => ShowAsync<IReadOnlyList<int>>(new ExtensionPickDialog(new ExtensionPickViewModel(pick)), withdrawn));

    public Task<string?> AskTextAsync(ExtensionInput input, Func<string, Task<string?>> validate, CancellationToken withdrawn) =>
        AskUi(() => ShowAsync<string>(new ExtensionInputDialog(new ExtensionInputViewModel(input, validate)), withdrawn));

    private async Task<T?> ShowAsync<T>(Window dialog, CancellationToken withdrawn) where T : class
    {
        if (withdrawn.IsCancellationRequested || Owner() is not { } owner) return null;
        using var _ = withdrawn.Register(() => OnUi(() => dialog.Close(null)));
        return await dialog.ShowDialog<T?>(owner);
    }

    public Task<IReadOnlyList<string>?> ChooseFilesAsync(ExtensionFileDialog dialog) => AskUi<IReadOnlyList<string>?>(async () =>
    {
        if (dialog.Folders)
        {
            var folder = await _dialogs.ShowFolderDialogAsync(new FolderDialogOptions
            {
                Title = TitleOr(dialog, "Select Folder"),
                InitialDirectory = FolderOf(dialog.DefaultPath)
            });
            return folder == null ? null : new[] { folder };
        }

        var options = FileOptions(dialog, "Open");
        if (dialog.Many) return await _dialogs.ShowOpenFilesDialogAsync(options) is { Length: > 0 } files ? files : null;
        return await _dialogs.ShowOpenFileDialogAsync(options) is { } file ? new[] { file } : null;
    });

    public Task<string?> ChooseSaveFileAsync(ExtensionFileDialog dialog) =>
        AskUi(() => _dialogs.ShowSaveFileDialogAsync(FileOptions(dialog, "Save As")));

    private static string TitleOr(ExtensionFileDialog dialog, string title) => dialog.Title.Length > 0 ? dialog.Title : title;

    private static FileDialogOptions FileOptions(ExtensionFileDialog dialog, string title) => new()
    {
        Title = TitleOr(dialog, title),
        InitialDirectory = FolderOf(dialog.DefaultPath),
        InitialFileName = dialog.DefaultPath.Length > 0 && !Directory.Exists(dialog.DefaultPath) ? Path.GetFileName(dialog.DefaultPath) : null,
        Filters = dialog.Filters.Select(f => new Core.Abstractions.Services.FileDialogFilter { Name = f.Name, Extensions = f.Extensions }).ToList()
    };

    private static string? FolderOf(string path)
    {
        if (path.Length == 0) return null;
        return Directory.Exists(path) ? path : Path.GetDirectoryName(path) is { Length: > 0 } folder && Directory.Exists(folder) ? folder : null;
    }

    #endregion

    #region Editor and settings

    public Task<bool> ShowDocumentAsync(string uri, ExtensionDocumentOptions options) => AskUi(async () =>
    {
        var path = LanguageService.UriToPath(uri);
        if (!File.Exists(path) || await _window.OpenDocumentAsync(path) is not { } document) return false;

        if (options.Selection is { } s)
        {
            document.NavigateTo(s.ActiveLine + 1, s.ActiveCharacter + 1, (s.AnchorLine + 1, s.AnchorCharacter + 1));
        }
        return true;
    });

    public Task<IReadOnlyList<string>> GetLanguagesAsync() => Task.FromResult(LanguageFileTypes.EditorLanguageIds);

    public Task<bool> SetLanguageAsync(string uri, string languageId) => AskUi(async () =>
    {
        var path = LanguageService.UriToPath(uri);
        if (LanguageFileTypes.ExtensionForEditorLanguage(languageId) is not { } extension) return false;
        if (_window.FindOpenDocument(path) is not { } document) return false;

        document.LanguageExtension = extension;
        _window.LanguageChanged(path, languageId);

        // As in VS Code, a document that changes its language closes and opens again for extensions.
        await _extensions.NotifyDocumentClosedAsync(path);
        await _extensions.NotifyDocumentOpenedAsync(path, languageId, 1, document.TextDocument.Text);
        return true;
    });

    public Task UpdateSettingAsync(string key, JsonElement? value, bool workspace) => AskUi(() =>
    {
        if (workspace && !_settings.HasWorkspace)
            throw new InvalidOperationException($"Unable to write '{key}' to the workspace settings: no folder is open.");

        var scope = workspace ? SettingsScope.Workspace : SettingsScope.User;
        if (value is { ValueKind: not JsonValueKind.Null } given) _settings.Set(key, Plain(given), scope);
        else _settings.Remove(key, scope);
        return _extensions.SetSettingsAsync(_settings.GetAll());
    });

    private static object Plain(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => value.TryGetInt32(out var whole) ? whole : value.GetDouble(),
        _ => value.Clone()
    };

    public Task<string> ReadClipboardAsync() => AskUi(async () =>
        Owner()?.Clipboard is { } clipboard ? await clipboard.GetTextAsync() ?? "" : "");

    public Task WriteClipboardAsync(string text) => AskUi(async () =>
    {
        if (Owner()?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    });

    public Task<bool> OpenExternalAsync(string uri)
    {
        // Only addresses: "open" on a file or on another program's scheme would run it.
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var target) || target.Scheme is not ("http" or "https" or "mailto"))
            return Task.FromResult(false);
        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return Task.FromResult(true);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return Task.FromResult(false);
        }
    }

    public Task ExecuteCommandAsync(string command, JsonElement arguments) => AskUi(async () =>
    {
        if (!await _window.RunCommandAsync(command)) throw new InvalidOperationException($"command '{command}' not found");
    });

    public Task<IReadOnlyList<string>> GetCommandsAsync() => Task.FromResult(_window.Commands);

    #endregion

    #region Running things

    public Task<bool> StartDebuggingAsync(string? name, JsonElement? configuration, bool noDebug) =>
        AskUi(() => _window.StartDebuggingAsync(name, configuration, noDebug));

    public Task StopDebuggingAsync() => AskUi(() => _window.StopDebuggingAsync());

    public Task<int> RunTaskAsync(ExtensionTask task, CancellationToken stop) => AskUi(() => _window.RunTaskAsync(task, stop));

    #endregion

    #region Web pages

    public void CreateWebView(string webviewId, string extensionId, string viewType, string title, bool preserveFocus) => OnUi(() =>
    {
        if (_pages.ContainsKey(webviewId)) return;

        var page = new WebViewDocumentViewModel(webviewId, viewType, extensionId, title);
        page.MessageReceived += (_, body) => _ = _extensions.NotifyWebViewMessageAsync(webviewId, body);
        page.LinkOpened += (_, address) => _ = OpenExternalAsync(address);
        _pages[webviewId] = page;
        _dock.AddWebViewDocument(page, preserveFocus);
    });

    public void SetWebViewPage(string webviewId, string html, string address) => WithPage(webviewId, p => p.SetPage(html, address));

    public void SetWebViewTitle(string webviewId, string title) => WithPage(webviewId, p => p.Title = title);

    public void RevealWebView(string webviewId, bool preserveFocus) =>
        WithPage(webviewId, p => _dock.ActivateWebViewDocument(p, preserveFocus));

    public void CloseWebView(string webviewId) => WithPage(webviewId, Close);

    public Task<bool> PostToWebViewAsync(string webviewId, string messageJson) => AskUi(() =>
        _pages.TryGetValue(webviewId, out var page) ? page.PostAsync(messageJson) : Task.FromResult(false));

    private void WithPage(string webviewId, Action<WebViewDocumentViewModel> work) => OnUi(() =>
    {
        if (_pages.TryGetValue(webviewId, out var page)) work(page);
    });

    private void Close(WebViewDocumentViewModel page)
    {
        Forget(page); // first: the extension closed it, so it needs no word of it
        _dock.CloseWebViewDocument(page);
    }

    private bool Forget(WebViewDocumentViewModel page)
    {
        if (!_pages.Remove(page.PanelId)) return false;
        _pageStates.Remove(page.PanelId);
        page.MarkClosed();
        return true;
    }

    /// <summary>Another arrangement was built, which has none of what extensions show. Puts it there again.</summary>
    public void RestoreIntoNewLayout()
    {
        foreach (var page in _pages.Values.Where(p => _dock.IsInFront(p) == null).ToList())
            _dock.AddWebViewDocument(page, preserveFocus: true);
        _dock.DockExtensionTrees();
    }

    private void SendPageStates()
    {
        var front = (_dock.ActiveGroup?.ActiveDockable as WebViewDocument)?.ViewModel?.PanelId;
        foreach (var (id, page) in _pages.ToList())
        {
            if (_dock.IsInFront(page) is not { } visible) continue; // between two docks, while the layout is rebuilt
            var state = (Active: visible && id == front, Visible: visible);
            if (_pageStates.TryGetValue(id, out var last) && last == state) continue;
            _pageStates[id] = state;
            _ = _extensions.NotifyWebViewStateAsync(id, state.Active, state.Visible);
        }
    }

    #endregion

    #region Trees, status bar and output

    private sealed class Tree : IExtensionTree
    {
        private readonly IExtensionService _extensions;
        private readonly string _viewId;

        public Tree(IExtensionService extensions, string viewId)
        {
            _extensions = extensions;
            _viewId = viewId;
        }

        public Task<JsonElement?> GetChildrenAsync(string? itemId) => _extensions.RequestTreeChildrenAsync(_viewId, itemId);

        public Task RunAsync(string itemId) => _extensions.RunTreeItemAsync(_viewId, itemId);

        public Task ChangedAsync(string kind, string? itemId, bool visible) =>
            _extensions.NotifyTreeViewChangedAsync(_viewId, kind, itemId, visible);
    }

    public void CreateTreeView(string viewId, string extensionId, string title) => OnUi(() =>
    {
        if (_trees.ContainsKey(viewId)) return;
        var tree = new TreeViewPanelViewModel(viewId, title.Length > 0 ? title : viewId, extensionId, new Tree(_extensions, viewId));
        _trees[viewId] = tree;
        Trees.Add(tree);
        _dock.AddExtensionTree(tree);
    });

    public void UpdateTreeView(string viewId, string title, string description, string message) => OnUi(() =>
    {
        if (!_trees.TryGetValue(viewId, out var tree)) return;
        if (title.Length > 0) tree.Title = title;
        tree.Description = description;
        tree.Message = message;
    });

    public void RefreshTreeView(string viewId, string? element) => OnUi(() =>
    {
        // One nobody has looked at loads when it is first shown.
        if (_trees.TryGetValue(viewId, out var tree) && tree.WasLoaded) _ = tree.RefreshElementAsync(element);
    });

    public Task RevealTreeItemAsync(string viewId, IReadOnlyList<string> path, bool select, bool focus, bool expand) => AskUi(async () =>
    {
        if (!_trees.TryGetValue(viewId, out var tree)) return;
        ShowTree(tree);
        await tree.RevealAsync(path, select, expand);
    });

    public void CloseTreeView(string viewId) => OnUi(() => RemoveTree(viewId));

    private void RemoveTree(string viewId)
    {
        if (!_trees.Remove(viewId, out var tree)) return;
        Trees.Remove(tree);
        _dock.RemoveExtensionTree(tree);
    }

    public void UpdateStatusBarItem(ExtensionStatusBarItem item) => OnUi(() => _statusBar.SetExtensionItem(item));

    public void RemoveStatusBarItem(string id) => OnUi(() => _statusBar.RemoveExtensionItem(id));

    public void ShowOutput(bool preserveFocus) => OnUi(() => _dock.ActivateTool("Output"));

    #endregion

    public void HostStopped() => OnUi(() =>
    {
        foreach (var page in _pages.Values.ToList()) Close(page);
        foreach (var viewId in _trees.Keys.ToList()) RemoveTree(viewId);
        _statusBar.ClearExtensionItems();
    });
}
