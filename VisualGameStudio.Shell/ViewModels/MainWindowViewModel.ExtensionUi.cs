using System.Text.Json;
using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.ViewModels.Panels;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>What the main window does for extensions, and what it tells them about the editor, settings and debugging.</summary>
public partial class MainWindowViewModel : IExtensionUiWindow
{
    private ExtensionUi _extensionUi = null!;
    private DispatcherTimer? _selectionTimer;
    private bool _settingsQueued;
    private string? _toldActiveEditor;
    private string? _extensionDebugSession;
    private LaunchConfigurationEntry? _launchEntryForNextStart;

    // The documents with another language than their file name says.
    private readonly Dictionary<string, string> _documentLanguages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The trees extensions have made.</summary>
    public System.Collections.ObjectModel.ObservableCollection<TreeViewPanelViewModel> ExtensionTrees => _extensionUi.Trees;

    private void ConnectExtensionUi()
    {
        _extensionUi = new ExtensionUi(_extensionService, _dockFactory, _dialogService, _settingsService, StatusBar, this)
        {
            ReportProblem = text => _outputService.WriteError(text, OutputCategory.General)
        };
        _extensionService.Ui = _extensionUi;

        _ = _extensionService.SetSettingsAsync(_settingsService.GetAll());
        _settingsService.SettingChanged += (_, _) => OnUiThread(QueueSettings);
        _dockFactory.ActiveDockableChanged += (_, _) => SendActiveEditor();
        _dockFactory.DockableClosed += (_, _) => SendActiveEditor();
        _debugService.StateChanged += (_, e) => OnUiThread(() => SendDebugSession(e.NewState));
    }

    [RelayCommand]
    private void ShowExtensionTree(TreeViewPanelViewModel? tree)
    {
        if (tree != null) _extensionUi.ShowTree(tree);
    }

    #region Telling extensions

    /// <summary>Opening a folder changes dozens of settings in one go; extensions get them once.</summary>
    private void QueueSettings()
    {
        if (_settingsQueued) return;
        _settingsQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _settingsQueued = false;
            _ = _extensionService.SetSettingsAsync(_settingsService.GetAll());
        }, DispatcherPriority.Background);
    }

    private void SendActiveEditor(bool again = false)
    {
        var document = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        var path = document?.FilePath;
        if (!again && path == _toldActiveEditor) return;
        _toldActiveEditor = path;
        _ = _extensionService.NotifyActiveEditorAsync(path, document == null ? null : SelectionOf(document));
    }

    /// <summary>The caret moves with every key; extensions hear where it came to rest.</summary>
    private void QueueSelection()
    {
        if (!_extensionService.IsExtensionHostRunning) return;
        if (_selectionTimer == null)
        {
            _selectionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            _selectionTimer.Tick += (_, _) =>
            {
                _selectionTimer.Stop();
                if (_dockFactory.GetActiveDocument() is CodeEditorDocumentViewModel { FilePath: { } path } document)
                    _ = _extensionService.NotifySelectionAsync(path, SelectionOf(document));
            };
        }
        _selectionTimer.Stop();
        _selectionTimer.Start();
    }

    private static ExtensionSelection SelectionOf(CodeEditorDocumentViewModel document)
    {
        var (line, column) = (Math.Max(0, document.CaretLine - 1), Math.Max(0, document.CaretColumn - 1));
        var (anchorLine, anchorColumn) = (line, column);
        if (document.GetSelectionInfo?.Invoke() is { SelectedText.Length: > 0 } s)
        {
            // The caret is at one end; the selection began at the other.
            var caretAtStart = s.StartLine - 1 == line && s.StartColumn - 1 == column;
            (anchorLine, anchorColumn) = caretAtStart ? (s.EndLine - 1, s.EndColumn - 1) : (s.StartLine - 1, s.StartColumn - 1);
        }
        return new ExtensionSelection
        {
            AnchorLine = anchorLine, AnchorCharacter = anchorColumn, ActiveLine = line, ActiveCharacter = column
        };
    }

    private void SendDebugSession(DebugState state)
    {
        if (state is DebugState.Running or DebugState.Paused && _extensionDebugSession == null)
        {
            _extensionDebugSession = Guid.NewGuid().ToString("N");
            _ = _extensionService.NotifyDebugSessionAsync(true, _extensionDebugSession, _debugTargetName, "basiclang");
        }
        else if (state is DebugState.Stopped or DebugState.NotStarted && _extensionDebugSession is { } ended)
        {
            _extensionDebugSession = null;
            _ = _extensionService.NotifyDebugSessionAsync(false, ended, _debugTargetName, "basiclang");
        }
    }

    #endregion

    #region IExtensionUiWindow

    async Task<CodeEditorDocumentViewModel?> IExtensionUiWindow.OpenDocumentAsync(string path)
    {
        path = Path.GetFullPath(path);
        await OpenFileAsync(path);
        return _openDocuments.GetValueOrDefault(path);
    }

    CodeEditorDocumentViewModel? IExtensionUiWindow.FindOpenDocument(string path) => _openDocuments.GetValueOrDefault(path);

    void IExtensionUiWindow.LanguageChanged(string path, string languageId)
    {
        _documentLanguages[path] = languageId;
        if ((_dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel)?.FilePath is { } active &&
            string.Equals(active, path, StringComparison.OrdinalIgnoreCase))
        {
            StatusBar.UpdateForFile("x" + Core.Utilities.LanguageFileTypes.ExtensionForEditorLanguage(languageId));
        }
    }

    /// <summary>VS Code's names for commands this IDE has too, and the property that holds each.</summary>
    public static IReadOnlyDictionary<string, string> CommandsByVSCodeName { get; } = new Dictionary<string, string>
    {
        ["workbench.action.files.newUntitledFile"] = nameof(NewFileCommand),
        ["workbench.action.files.openFile"] = nameof(OpenFileCommand),
        ["workbench.action.files.openFolder"] = nameof(OpenFolderCommand),
        ["workbench.action.files.save"] = nameof(SaveCommand),
        ["workbench.action.files.saveAs"] = nameof(SaveAsCommand),
        ["workbench.action.files.saveAll"] = nameof(SaveAllCommand),
        ["workbench.action.closeActiveEditor"] = nameof(CloseEditorCommand),
        ["workbench.action.openSettings"] = nameof(OpenSettingsCommand),
        ["workbench.action.openGlobalKeybindings"] = nameof(ShowKeyboardShortcutsCommand),
        ["workbench.action.selectTheme"] = nameof(OpenColorThemeCommand),
        ["workbench.action.showCommands"] = nameof(OpenCommandPaletteCommand),
        ["workbench.action.quickOpen"] = nameof(OpenQuickOpenCommand),
        ["workbench.action.navigateBack"] = nameof(NavigateBackCommand),
        ["workbench.action.navigateForward"] = nameof(NavigateForwardCommand),
        ["workbench.action.splitEditorRight"] = nameof(SplitEditorRightCommand),
        ["workbench.action.splitEditorDown"] = nameof(SplitEditorDownCommand),
        ["workbench.action.toggleSidebarVisibility"] = nameof(ToggleSideBarCommand),
        ["workbench.action.togglePanel"] = nameof(TogglePanelCommand),
        ["workbench.action.toggleStatusbarVisibility"] = nameof(ToggleStatusBarCommand),
        ["workbench.action.toggleFullScreen"] = nameof(ToggleFullScreenCommand),
        ["workbench.action.toggleZenMode"] = nameof(ToggleZenModeCommand),
        ["workbench.action.zoomIn"] = nameof(ZoomInCommand),
        ["workbench.action.zoomOut"] = nameof(ZoomOutCommand),
        ["workbench.action.zoomReset"] = nameof(ZoomResetCommand),
        ["workbench.action.gotoLine"] = nameof(GoToLineCommand),
        ["workbench.action.gotoSymbol"] = nameof(GoToSymbolCommand),
        ["workbench.action.showAllSymbols"] = nameof(GoToWorkspaceSymbolCommand),
        ["workbench.action.findInFiles"] = nameof(ShowFindInFilesCommand),
        ["workbench.action.output.toggleOutput"] = nameof(ShowOutputCommand),
        ["workbench.action.terminal.new"] = nameof(CreateNewTerminalCommand),
        ["workbench.action.terminal.focus"] = nameof(FocusTerminalCommand),
        ["workbench.action.terminal.toggleTerminal"] = nameof(ShowTerminalCommand),
        ["workbench.action.tasks.runTask"] = nameof(RunTaskCommand),
        ["workbench.action.tasks.build"] = nameof(RunBuildTaskCommand),
        ["workbench.action.tasks.test"] = nameof(RunTestTaskCommand),
        ["workbench.action.debug.start"] = nameof(StartDebuggingCommand),
        ["workbench.action.debug.run"] = nameof(StartWithoutDebuggingCommand),
        ["workbench.action.debug.stop"] = nameof(StopDebuggingCommand),
        ["workbench.action.debug.restart"] = nameof(RestartDebuggingCommand),
        ["workbench.action.debug.continue"] = nameof(ContinueCommand),
        ["workbench.action.debug.pause"] = nameof(PauseCommand),
        ["workbench.action.debug.stepOver"] = nameof(StepOverCommand),
        ["workbench.action.debug.stepInto"] = nameof(StepIntoCommand),
        ["workbench.action.debug.stepOut"] = nameof(StepOutCommand),
        ["workbench.actions.view.problems"] = nameof(ShowProblemsCommand),
        ["workbench.view.explorer"] = nameof(ShowSolutionExplorerCommand),
        ["workbench.view.search"] = nameof(ShowSearchPanelCommand),
        ["workbench.view.scm"] = nameof(ShowSourceControlCommand),
        ["workbench.view.debug"] = nameof(ShowDebugPanelCommand),
        ["workbench.view.extensions"] = nameof(ShowExtensionsCommand),
        ["undo"] = nameof(UndoCommand),
        ["redo"] = nameof(RedoCommand),
        ["actions.find"] = nameof(FindCommand),
        ["editor.action.startFindReplaceAction"] = nameof(ReplaceCommand),
        ["editor.action.clipboardCutAction"] = nameof(CutCommand),
        ["editor.action.clipboardCopyAction"] = nameof(CopyCommand),
        ["editor.action.clipboardPasteAction"] = nameof(PasteCommand),
        ["editor.action.selectAll"] = nameof(SelectAllCommand),
        ["editor.action.commentLine"] = nameof(ToggleCommentCommand),
        ["editor.action.blockComment"] = nameof(ToggleBlockCommentCommand),
        ["editor.action.copyLinesUpAction"] = nameof(CopyLineUpCommand),
        ["editor.action.copyLinesDownAction"] = nameof(CopyLineDownCommand),
        ["editor.action.moveLinesUpAction"] = nameof(MoveLineUpCommand),
        ["editor.action.moveLinesDownAction"] = nameof(MoveLineDownCommand),
        ["editor.action.deleteLines"] = nameof(DeleteLineCommand),
        ["editor.action.rename"] = nameof(RenameSymbolCommand),
        ["editor.action.revealDefinition"] = nameof(GoToDefinitionCommand),
        ["editor.action.goToTypeDefinition"] = nameof(GoToTypeDefinitionCommand),
        ["editor.action.goToImplementation"] = nameof(GoToImplementationCommand),
        ["editor.action.goToReferences"] = nameof(FindReferencesCommand),
        ["editor.action.peekDefinition"] = nameof(PeekDefinitionCommand),
        ["editor.action.marker.nextInFiles"] = nameof(GoToNextErrorCommand),
        ["editor.action.marker.prevInFiles"] = nameof(GoToPreviousErrorCommand),
        ["editor.action.smartSelect.expand"] = nameof(ExpandSelectionCommand),
        ["editor.action.smartSelect.shrink"] = nameof(ShrinkSelectionCommand),
        ["editor.action.toggleWordWrap"] = nameof(ToggleWordWrapCommand),
        ["editor.action.toggleMinimap"] = nameof(ToggleMinimapCommand)
    };

    IReadOnlyList<string> IExtensionUiWindow.Commands => CommandsByVSCodeName.Keys.ToList();

    async Task<bool> IExtensionUiWindow.RunCommandAsync(string command)
    {
        if (!CommandsByVSCodeName.TryGetValue(command, out var property)) return false;

        var found = (ICommand)GetType().GetProperty(property)!.GetValue(this)!;
        if (!found.CanExecute(null)) return true;
        if (found is IAsyncRelayCommand async) await async.ExecuteAsync(null);
        else found.Execute(null);
        return true;
    }

    /// <summary>
    /// Starts one of the project's launch configurations, by name or as the extension wrote it. The IDE debugs with its own
    /// debuggers; an extension that brings one of its own is refused with a reason.
    /// </summary>
    async Task<bool> IExtensionUiWindow.StartDebuggingAsync(string? name, JsonElement? configuration, bool noDebug)
    {
        if (_projectService.CurrentProject is not { } project) throw new InvalidOperationException("No project is open.");
        if (IsDebugging) throw new InvalidOperationException("The IDE is debugging already.");

        LaunchConfigurationEntry entry;
        if (configuration is { } given)
        {
            entry = ReadLaunchEntry(given, project.ProjectDirectory);
        }
        else
        {
            var file = await _launchConfigurationService.LoadAsync(project.ProjectDirectory);
            entry = file.Configurations.FirstOrDefault(c => c.Name == name)
                    ?? throw new InvalidOperationException($"There is no launch configuration '{name}' in this project.");
        }

        if (noDebug) return await RunWithoutDebuggingAsync(entry);

        _launchEntryForNextStart = entry;
        try { await StartDebuggingAsync(); }
        finally { _launchEntryForNextStart = null; }
        return _debugService.IsDebugging;
    }

    public static LaunchConfigurationEntry ReadLaunchEntry(JsonElement json, string projectFolder)
    {
        string? Text(string key) =>
            json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        if (Text("type") is { } type && type != "basiclang")
            throw new InvalidOperationException($"The IDE has no debugger of type '{type}'. It starts only 'basiclang'.");
        if (Text("request") == "attach")
            throw new InvalidOperationException("An extension cannot attach the debugger to a running program.");

        string Folder(string text) => text.Replace("${workspaceFolder}", projectFolder);
        var entry = new LaunchConfigurationEntry { Name = Text("name") ?? "Debug", Cwd = Folder(Text("cwd") ?? "") };
        if (json.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Array)
            entry.Args = args.EnumerateArray().Select(a => Folder(a.ToString())).ToArray();
        if (json.TryGetProperty("env", out var env) && env.ValueKind == JsonValueKind.Object)
            entry.Env = env.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString());
        entry.StopOnEntry = json.TryGetProperty("stopOnEntry", out var stop) && stop.ValueKind == JsonValueKind.True;
        return entry;
    }

    Task IExtensionUiWindow.StopDebuggingAsync() => StopDebuggingAsync();

    Task<int> IExtensionUiWindow.RunTaskAsync(ExtensionTask task, CancellationToken stop)
    {
        var folder = _projectService.CurrentProject?.ProjectDirectory
                     ?? _openProjectFolder
                     ?? _workspaceService.Folders?.FirstOrDefault()?.Path
                     ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        RevealOutputIfEnabled();
        return _taskRunnerService.RunTaskAsync(new TaskDefinition
        {
            Label = task.Name,
            Type = task.IsShell ? "shell" : "process",
            Command = task.IsShell && task.Args.Count > 0 ? TaskRunnerService.QuoteArgument(task.Command, shell: true) : task.Command,
            Args = task.Args.Select(a => TaskRunnerService.QuoteArgument(a, task.IsShell)).ToArray(),
            Cwd = string.IsNullOrEmpty(task.Cwd) ? null : task.Cwd,
            Env = task.Env?.Where(e => e.Value != null).ToDictionary(e => e.Key, e => e.Value!)
        }, folder, stop);
    }

    #endregion
}
