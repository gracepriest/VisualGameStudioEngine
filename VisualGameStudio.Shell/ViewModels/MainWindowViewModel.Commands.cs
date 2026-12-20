using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dock.Model.Controls;
using Dock.Model.Core;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Abstractions.ViewModels;
using VisualGameStudio.Core.Constants;
using VisualGameStudio.Core.Events;
using VisualGameStudio.Core.Models;
using VisualGameStudio.Core.Utilities;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.ViewModels.Panels;
using FindResult = VisualGameStudio.Shell.ViewModels.Dialogs.FindResult;
using RenameDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.RenameDialogViewModel;
using ExtractMethodDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ExtractMethodDialogViewModel;
using InlineMethodDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.InlineMethodDialogViewModel;
using IntroduceVariableDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.IntroduceVariableDialogViewModel;
using ExtractConstantDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ExtractConstantDialogViewModel;
using InlineConstantDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.InlineConstantDialogViewModel;
using ChangeSignatureDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ChangeSignatureDialogViewModel;
using EncapsulateFieldDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.EncapsulateFieldDialogViewModel;
using InlineFieldDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.InlineFieldDialogViewModel;
using MoveTypeToFileDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.MoveTypeToFileDialogViewModel;
using ExtractInterfaceDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ExtractInterfaceDialogViewModel;
using GenerateConstructorDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.GenerateConstructorDialogViewModel;
using ImplementInterfaceDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ImplementInterfaceDialogViewModel;
using OverrideMethodDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.OverrideMethodDialogViewModel;
using AddParameterDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.AddParameterDialogViewModel;
using RemoveParameterDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.RemoveParameterDialogViewModel;
using ReorderParametersDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ReorderParametersDialogViewModel;
using RenameParameterDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.RenameParameterDialogViewModel;
using ChangeParameterTypeDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ChangeParameterTypeDialogViewModel;
using MakeParameterOptionalDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.MakeParameterOptionalDialogViewModel;
using MakeParameterRequiredDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.MakeParameterRequiredDialogViewModel;
using ConvertToNamedArgumentsDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ConvertToNamedArgumentsDialogViewModel;
using ConvertToPositionalArgumentsDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ConvertToPositionalArgumentsDialogViewModel;
using InlineVariableDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.InlineVariableDialogViewModel;
using SafeDeleteDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.SafeDeleteDialogViewModel;
using PullMembersUpDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.PullMembersUpDialogViewModel;
using PushMembersDownDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.PushMembersDownDialogViewModel;
using UseBaseTypeDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.UseBaseTypeDialogViewModel;
using ConvertToInterfaceDialogViewModel = VisualGameStudio.Shell.ViewModels.Dialogs.ConvertToInterfaceDialogViewModel;

namespace VisualGameStudio.Shell.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    #region Menu Commands — File

    [RelayCommand]
    private async Task NewFileAsync()
    {
        // Create a new untitled document
        var untitledIndex = 1;
        string name;
        do
        {
            name = $"Untitled-{untitledIndex}.bas";
            untitledIndex++;
        } while (_openDocuments.ContainsKey(name));

        var document = new CodeEditorDocumentViewModel(_fileService, _eventAggregator, _bookmarkService)
        {
            FilePath = name,
            // Untitled files are .bas, so this routes to BasicLang (see the OpenFileAsync seam).
            LanguageService = _languageServices.GetFor(name),
            GitService = _gitService
        };
        document.SetContent("");

        _openDocuments[name] = document;
        _dockFactory.AddDocument(document);
        StatusText = $"New file: {name}";
    }

    [RelayCommand]
    private void NewWindow()
    {
        try
        {
            var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exePath))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Failed to open new window: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        var folderPath = await _dialogService.ShowFolderDialogAsync(new Core.Abstractions.Services.FolderDialogOptions { Title = "Open Folder" });
        if (string.IsNullOrEmpty(folderPath)) return;

        // Look for a .blproj file in the folder
        var projectFiles = Directory.GetFiles(folderPath, "*.blproj", SearchOption.TopDirectoryOnly);
        if (projectFiles.Length > 0)
        {
            await OpenProjectFileAsync(projectFiles[0]);
        }
        else
        {
            // Open as a workspace folder
            _workspaceService.CreateNewWorkspace();
            _workspaceService.AddFolder(folderPath);
            SolutionExplorer.RefreshWorkspaceTree();
            Title = $"Visual Game Studio - {Path.GetFileName(folderPath)}";

            // Set workspace path for folder-level settings even without a project file
            if (_settingsService is VisualGameStudio.ProjectSystem.Services.SettingsService settingsSvc)
            {
                settingsSvc.SetWorkspacePath(folderPath);
            }
            StatusText = $"Opened folder: {folderPath}";
        }
    }

    [RelayCommand]
    private async Task AddFolderToWorkspaceAsync()
    {
        var folderPath = await _dialogService.ShowFolderDialogAsync(
            new Core.Abstractions.Services.FolderDialogOptions { Title = "Add Folder to Workspace" });
        if (string.IsNullOrEmpty(folderPath)) return;

        if (_workspaceService.CurrentWorkspace == null)
        {
            _workspaceService.CreateNewWorkspace();
        }

        _workspaceService.AddFolder(folderPath);
        SolutionExplorer.RefreshWorkspaceTree();
        Title = $"Visual Game Studio - {_workspaceService.CurrentWorkspace!.DisplayName}";
        StatusText = $"Added folder: {Path.GetFileName(folderPath)}";
    }

    [RelayCommand]
    private async Task OpenWorkspaceAsync()
    {
        var filePath = await _dialogService.ShowOpenFileDialogAsync(new FileDialogOptions
        {
            Title = "Open Workspace",
            Filters = new List<FileDialogFilter>
            {
                new("VGS Workspace", "vgs-workspace"),
                new("All Files", "*")
            }
        });

        if (string.IsNullOrEmpty(filePath)) return;

        try
        {
            SetBusy(true, "Opening workspace...");
            await _workspaceService.OpenWorkspaceAsync(filePath);
            SolutionExplorer.RefreshWorkspaceTree();
            Title = $"Visual Game Studio - {_workspaceService.CurrentWorkspace?.DisplayName ?? "Workspace"}";
            StatusText = $"Opened workspace: {Path.GetFileName(filePath)}";

            // Track in recent projects
            _recentProjectsService.AddRecentProject(
                filePath,
                _workspaceService.CurrentWorkspace?.DisplayName ?? Path.GetFileNameWithoutExtension(filePath));
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to open workspace: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task SaveWorkspaceAsAsync()
    {
        if (_workspaceService.CurrentWorkspace == null)
        {
            StatusText = "No workspace is open.";
            return;
        }

        var filePath = await _dialogService.ShowSaveFileDialogAsync(new FileDialogOptions
        {
            Title = "Save Workspace As",
            Filters = new List<FileDialogFilter>
            {
                new("VGS Workspace", "vgs-workspace"),
                new("All Files", "*")
            }
        });

        if (string.IsNullOrEmpty(filePath)) return;

        try
        {
            await _workspaceService.SaveWorkspaceAsync(filePath);
            Title = $"Visual Game Studio - {_workspaceService.CurrentWorkspace.DisplayName}";
            StatusText = $"Workspace saved: {Path.GetFileName(filePath)}";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to save workspace: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        if (activeDoc == null) return;

        await SaveDocumentAsAsync(activeDoc);
    }

    /// <summary>Asks where to save <paramref name="document"/> and saves it there. False when the user cancels.</summary>
    private async Task<bool> SaveDocumentAsAsync(CodeEditorDocumentViewModel document)
    {
        var filePath = await _dialogService.ShowSaveFileDialogAsync(new FileDialogOptions
        {
            Title = "Save As",
            InitialFileName = Path.GetFileName(document.FilePath),
            Filters = new List<FileDialogFilter>
            {
                new("BasicLang Files", "bas", "bl"),
                new("All Files", "*")
            }
        });

        if (!string.IsNullOrEmpty(filePath))
        {
            await _fileService.WriteFileAsync(filePath, document.Text);
            var oldPath = document.FilePath;
            document.FilePath = filePath;
            document.IsDirty = false;

            // KNOWN GAP (deferred past Phase 3a): the editor's folding is not re-routed after a
            // cross-language Save-As. Changing FilePath here does NOT re-derive
            // document.LanguageService, and even if it did, the control caches the service via
            // SetLanguageService (called once on DataContext bind, no property observer), so a
            // .bas -> .cpp Save-As leaves folding on the stale server. Only FOLDING is affected —
            // the VM's per-feature handlers re-route live via GetFor(document.FilePath) on every
            // call. Task 12 (which registered clangd, making this reachable) assessed the fix the
            // same way Task 7 did: the view observing LanguageService/FilePath to re-call
            // SetLanguageService is view-lifecycle plumbing that can't be verified without desktop
            // UI testing, so it stays signposted rather than half-fixed.

            // Re-register under new path
            if (oldPath != null)
            {
                _openDocuments.Remove(oldPath);
                _autoSaveService.UnregisterDocument(oldPath);
                _filesWithErrors.TryRemove(oldPath, out _);
                if (string.Equals(_lastActiveEditorFilePath, oldPath, StringComparison.OrdinalIgnoreCase))
                {
                    _lastActiveEditorFilePath = filePath;
                }
            }
            _openDocuments[filePath] = document;
            RegisterDocumentForAutoSave(document, filePath);

            StatusText = $"Saved as: {Path.GetFileName(filePath)}";
            return true;
        }

        return false;
    }

    [RelayCommand]
    private void CloseEditor()
    {
        _dockFactory.CloseActiveDocument();
    }

    /// <summary>
    /// The one way the shell opens a project. Opening one replaces the open documents and drops the current project, so
    /// unsaved work is asked about first. False when the user kept what is open; nothing has changed then.
    /// </summary>
    private async Task<bool> OpenProjectFileAsync(string projectPath)
    {
        if (!await ConfirmUnsavedAsync(UnsavedDocuments(), includeProject: true, "opening another project")) return false;

        await _projectService.OpenProjectAsync(projectPath);
        return true;
    }

    /// <summary>The documents with unsaved edits, wherever their tabs are.</summary>
    private List<CodeEditorDocumentViewModel> UnsavedDocuments() => _openDocuments.Values.Where(d => d.IsDirty).ToList();

    /// <summary>
    /// Offers to save unsaved work that <paramref name="action"/> would lose. True only when there is none, the user said
    /// no, or the user said yes and everything really is saved. Closing the question with its X answers
    /// <see cref="DialogResult.None"/>, which means "do nothing" and not "go ahead".
    /// </summary>
    private async Task<bool> ConfirmUnsavedAsync(
        IReadOnlyList<CodeEditorDocumentViewModel> unsaved, bool includeProject, string action)
    {
        bool ProjectIsUnsaved() => includeProject && _projectService.HasUnsavedChanges;
        if (unsaved.Count == 0 && !ProjectIsUnsaved()) return true;

        var answer = await _dialogService.ShowMessageAsync("Unsaved Changes",
            $"Save changes to {DescribeUnsaved(unsaved)} before {action}?",
            DialogButtons.YesNoCancel, DialogIcon.Question);
        if (answer == DialogResult.No) return true;
        if (answer != DialogResult.Yes) return false;

        var reason = "";
        try
        {
            foreach (var document in unsaved)
            {
                // An untitled document's path is a bare name: saving it plainly would write into the IDE's working folder.
                if (Path.IsPathRooted(document.FilePath)) await SaveDocumentCoreAsync(document);
                else if (!await SaveDocumentAsAsync(document)) return false;
            }

            if (ProjectIsUnsaved()) await _projectService.SaveProjectAsync();
        }
        catch (Exception ex)
        {
            reason = $" {ex.Message}";
        }

        var left = unsaved.Where(d => d.IsDirty).ToList();
        if (left.Count == 0 && !ProjectIsUnsaved()) return true;

        await _dialogService.ShowMessageAsync("Unsaved Changes",
            $"Could not save {DescribeUnsaved(left)}, so nothing was closed.{reason}",
            DialogButtons.Ok, DialogIcon.Error);
        return false;
    }

    private static string DescribeUnsaved(IReadOnlyList<CodeEditorDocumentViewModel> documents) => documents.Count switch
    {
        0 => "the project file",
        1 => Path.GetFileName(documents[0].FilePath) ?? "1 file",
        _ => $"{documents.Count} files"
    };

    [RelayCommand]
    private async Task CloseProjectAsync()
    {
        if (_projectService.CurrentProject != null)
        {
            // The open files stay open, so only the project file can be lost.
            if (!await ConfirmUnsavedAsync(Array.Empty<CodeEditorDocumentViewModel>(), includeProject: true, "closing the project")) return;

            await _projectService.CloseProjectAsync();
            Title = "Visual Game Studio";
            StatusText = "Ready";
        }
    }

    // ── Solution Commands ──────────────────────────────────────────────

    [RelayCommand]
    private async Task OpenSolutionAsync()
    {
        var filePath = await _dialogService.ShowOpenFileDialogAsync(new FileDialogOptions
        {
            Title = "Open Solution",
            Filters = new List<FileDialogFilter>
            {
                new("BasicLang Solution", "blsln"),
                new("All Files", "*")
            }
        });

        if (string.IsNullOrEmpty(filePath)) return;

        await OpenSolutionFileAsync(filePath);
    }

    /// <summary>Opens a <c>.blsln</c> by path: File ▸ Open Solution, and a solution picked from the recent list.</summary>
    private async Task OpenSolutionFileAsync(string filePath)
    {
        try
        {
            SetBusy(true, "Opening solution...");
            var solution = await _solutionService.LoadSolutionAsync(filePath);
            SolutionExplorer.LoadSolution(solution);

            // Track in recent projects
            _recentProjectsService.AddRecentProject(filePath, solution.SolutionName);

            Title = $"{solution.SolutionName} - Visual Game Studio";
            StatusText = $"Solution loaded: {solution.SolutionName}";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to open solution: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task NewSolutionAsync()
    {
        if (App.MainWindow == null) return;
        if (Services.NewProjectFlow.HasOwnDialog(StyleManager.Current))
        {
            await RunNewProjectDialogAsync(ViewModels.Dialogs.NewProjectDestination.NewSolution);
            return;
        }

        // One shared VM across the whole loop so a Back from window 2 re-shows
        // window 1 with the previously entered name/location/git choice intact.
        var nsVm = new ViewModels.Dialogs.NewSolutionViewModel();

        ProjectCreationResult? result = null;

        while (true)
        {
            var confirmed = await new Views.Dialogs.NewSolutionView(nsVm).ShowDialog<bool>(App.MainWindow);
            if (!confirmed) return; // Cancel or X-close: abandon the whole flow

            var name = nsVm.SolutionName;
            var location = nsVm.Location;
            var initGit = nsVm.InitializeGit;

            var wizardVm = new ViewModels.Dialogs.NewProjectWizardViewModel(_projectTemplateService, _cppToolchainProbe)
            {
                Mode = ViewModels.Dialogs.WizardMode.NewSolution,
                Location = Path.Combine(location, name) // locked display path for window 2
            };
            wizardVm.FinishAction = async first =>
            {
                var solOpts = ProjectSystem.Services.SolutionWizardMapper.BuildSolutionOptions(name, location, initGit, first);
                var sr = await _projectTemplateService.CreateSolutionAsync(solOpts);
                return ProjectSystem.Services.SolutionWizardMapper.ToProjectResult(sr);
            };

            var select = new Views.Dialogs.NewProjectSelectView(wizardVm);
            await select.ShowDialog(App.MainWindow);

            if (select.Outcome == Views.Dialogs.NewProjectSelectView.WizardOutcome.Back)
            {
                continue; // loop back to step (a); nsVm still holds the entered values
            }

            if (select.Outcome == Views.Dialogs.NewProjectSelectView.WizardOutcome.Cancelled)
            {
                return;
            }

            result = select.Result;
            break;
        }

        if (result == null || !result.Success || string.IsNullOrEmpty(result.SolutionPath))
        {
            if (result != null && !string.IsNullOrEmpty(result.Error))
            {
                await _dialogService.ShowMessageAsync("Error", $"Failed to create solution: {result.Error}",
                    DialogButtons.Ok, DialogIcon.Error);
            }
            return;
        }

        await LoadCreatedSolutionAsync(result);
    }

    [RelayCommand]
    private async Task CloseSolutionAsync()
    {
        if (!_solutionService.HasSolution) return;

        if (!await ConfirmUnsavedAsync(UnsavedDocuments(), includeProject: false, "closing the solution")) return;

        // Close all open documents
        _dockFactory.CloseWithoutAsking(() =>
        {
            foreach (var doc in _openDocuments.Values.ToList())
            {
                _dockFactory.CloseActiveDocument();
            }
        });
        _openDocuments.Clear();

        await _solutionService.CloseSolutionAsync();
        SolutionExplorer.Nodes.Clear();
        Title = "Visual Game Studio";
        StatusText = "Ready";
    }

    [RelayCommand]
    private async Task BuildSolutionAsync()
    {
        if (!_solutionService.HasSolution)
        {
            await _dialogService.ShowMessageAsync("Build Solution", "No solution is open.",
                DialogButtons.Ok, DialogIcon.Information);
            return;
        }

        if (_buildService.IsBuilding) return;

        await SaveBeforeBuildAsync();

        ShowBuildOutput();

        StatusBar.SetBuildStarted();
        StatusText = "Building solution...";
        Services.ScreenReaderService.Instance.Announce("Solution build started");
        ShowProgressNotification("build", "Building solution...");

        // Single combined build across every project in the solution (Task 17). This mirrors
        // the BuildAsync command's solution path: BuildService.BuildSolutionAsync aggregates all
        // projects into one BuildResult and raises exactly one BuildCompleted event
        // (BuildService.cs ~:54-174), which drives one quiet toast + one Output reveal. The
        // previous per-project BuildProjectAsync loop fired a separate BuildCompleted
        // (BuildService.cs ~:384) for every project, amplifying a single "Build Solution"
        // gesture into N toasts + N Output reveals. Per-project progress/output lines are still
        // written by the service itself, so nothing user-visible is lost.
        await _buildService.BuildSolutionAsync(_solutionService.CurrentSolution!);

        DismissNotification("build");
    }

    [RelayCommand]
    private async Task AddNewProjectToSolutionAsync()
    {
        if (!_solutionService.HasSolution) return;
        if (App.MainWindow == null) return;
        if (Services.NewProjectFlow.HasOwnDialog(StyleManager.Current))
        {
            // The dialog saves the solution itself, only once the user has chosen to add to it.
            await RunNewProjectDialogAsync(ViewModels.Dialogs.NewProjectDestination.OpenSolution);
            return;
        }

        // Flush in-memory edits (e.g. project references added since load) before the
        // template service reads the .blsln from disk to register the new project.
        await _solutionService.SaveSolutionAsync();

        var sol = _solutionService.CurrentSolution!;

        var wizardVm = new ViewModels.Dialogs.NewProjectWizardViewModel(_projectTemplateService, _cppToolchainProbe)
        {
            Mode = ViewModels.Dialogs.WizardMode.AddToSolution,
            Location = sol.SolutionDirectory // locked display path
        };
        wizardVm.FinishAction = opts =>
            _projectTemplateService.CreateProjectAsync(ProjectSystem.Services.SolutionWizardMapper.BuildAddToSolutionOptions(opts, sol));

        var select = new Views.Dialogs.NewProjectSelectView(wizardVm);
        await select.ShowDialog(App.MainWindow);

        if (select.Outcome != Views.Dialogs.NewProjectSelectView.WizardOutcome.Created) return;

        var result = select.Result;
        if (result == null || !result.Success)
        {
            if (result != null && !string.IsNullOrEmpty(result.Error))
            {
                await _dialogService.ShowMessageAsync("Error", $"Failed to add project: {result.Error}",
                    DialogButtons.Ok, DialogIcon.Error);
            }
            return;
        }

        await ReloadSolutionAfterAddAsync(result, sol.FilePath);
    }

    [RelayCommand]
    private async Task AddExistingProjectToSolutionAsync()
    {
        if (!_solutionService.HasSolution) return;

        var filePath = await _dialogService.ShowOpenFileDialogAsync(new FileDialogOptions
        {
            Title = "Add Existing Project",
            Filters = new List<FileDialogFilter>
            {
                new("BasicLang Project", "blproj"),
                new("All Files", "*")
            }
        });

        if (string.IsNullOrEmpty(filePath)) return;

        try
        {
            await _solutionService.AddExistingProjectAsync(filePath);
            await _solutionService.SaveSolutionAsync();
            SolutionExplorer.LoadSolution(_solutionService.CurrentSolution!);
            StatusText = $"Project added to solution";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to add project: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
    }

    private void OnSolutionLoaded(object? sender, EventArgs e)
    {
        HasSolutionOpen = true;
        if (_solutionService.CurrentSolution != null)
        {
            Title = $"{_solutionService.CurrentSolution.SolutionName} - Visual Game Studio";
        }
        RecomputeHasProjectOpen();
    }

    private void OnSolutionClosed(object? sender, EventArgs e)
    {
        HasSolutionOpen = false;
        if (_projectService.CurrentProject == null)
        {
            Title = "Visual Game Studio";
        }
        RecomputeHasProjectOpen();
    }

    [RelayCommand]
    private void ClearRecentProjects()
    {
        _recentProjectsService.ClearRecentProjects();
        StatusText = "Recent projects cleared";
    }

    [RelayCommand]
    private async Task OpenRecentProjectAsync(string projectPath)
    {
        if (!string.IsNullOrEmpty(projectPath) && File.Exists(projectPath))
        {
            // The recent list holds solutions too, and the project loader refuses one, after closing the open project.
            if (FileExtensions.IsSolutionFile(projectPath))
            {
                await OpenSolutionFileAsync(projectPath);
                return;
            }

            try
            {
                await OpenProjectFileAsync(projectPath);
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync("Error",
                    $"Failed to open project: {ex.Message}", DialogButtons.Ok, DialogIcon.Error);
            }
        }
        else
        {
            StatusText = "Project file not found";
        }
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        // "Open Settings (JSON)..." — open the dialog directly in its raw-JSON view. This was a
        // mislabeled duplicate of "Settings..." (it opened the normal UI view).
        await ShowSettingsDialogAsync(openJsonEditor: true);
    }

    [RelayCommand]
    private async Task OpenColorThemeAsync()
    {
        if (App.MainWindow == null) return;

        var themes = new List<string>(ThemeManager.AllThemeNames);
        themes.Add("--- Import VS Code Theme (.json) ---");

        var selected = await _dialogService.ShowListSelectionAsync("Color Theme", "Select a color theme:", themes);

        if (selected >= 0 && selected < themes.Count)
        {
            var themeName = themes[selected];

            if (themeName.StartsWith("---"))
            {
                await ImportVsCodeThemeAsync();
                return;
            }

            ThemeManager.Apply(themeName);
            // Persist through the same key the Settings dialog uses so the choice survives a restart
            // (the quick picker previously applied live but wrote nothing).
            _settingsService?.Set("workbench.colorTheme", themeName, SettingsScope.User);
            StatusText = $"Theme changed to: {themeName}";
            ShowNotification($"Theme: {themeName}", "info");
        }
    }

    /// <summary>The style in use, for the View menu's check marks.</summary>
    public string IdeStyleId => StyleManager.Current.Id;

    [RelayCommand]
    private void SetIdeStyle(string? id)
    {
        var style = IdeStyle.FromId(id);
        StyleManager.Apply(style);
        _settingsService?.Set(StyleManager.SettingKey, style.Id, SettingsScope.User);
        StatusText = $"IDE style: {style.DisplayName}";
    }

    [RelayCommand]
    private async Task OpenIdeStyleAsync()
    {
        if (App.MainWindow == null) return;
        var styles = IdeStyle.All;
        var selected = await _dialogService.ShowListSelectionAsync(
            "IDE Style", "Select a style:", styles.Select(s => s.DisplayName).ToList());
        if (selected >= 0 && selected < styles.Count) SetIdeStyle(styles[selected].Id);
    }

    private async Task ImportVsCodeThemeAsync()
    {
        try
        {
            if (App.MainWindow == null) return;

            var topLevel = Avalonia.Controls.TopLevel.GetTopLevel(App.MainWindow);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(
                new Avalonia.Platform.Storage.FilePickerOpenOptions
                {
                    Title = "Import VS Code Theme",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new Avalonia.Platform.Storage.FilePickerFileType("VS Code Theme")
                        {
                            Patterns = new[] { "*.json" }
                        }
                    }
                });

            if (files.Count == 0) return;

            var filePath = files[0].Path?.LocalPath;
            if (string.IsNullOrEmpty(filePath)) return;

            var label = await ThemeManager.LoadVsCodeThemeFileAsync(filePath);
            if (label != null)
            {
                ThemeManager.Apply(label);
                // Persist both the active theme name and the source file path so the imported theme
                // is re-registered (ReloadImportedThemesAsync) and re-applied on the next launch.
                _settingsService?.Set("workbench.colorTheme", label, SettingsScope.User);
                ThemeManager.RememberImportedThemePath(_settingsService, filePath);
                StatusText = $"Theme imported and applied: {label}";
                ShowNotification($"Theme: {label}", "info");
            }
            else
            {
                StatusText = "Failed to import theme file.";
                ShowNotification("Failed to import theme. The file may not be a valid VS Code theme.", "error");
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Theme import error: {ex.Message}";
        }
    }

    // D3: OpenFileIconThemeAsync (the "File Icon Theme..." picker) removed — it wrote nothing (no
    // file-icon-theme feature exists) and its value set didn't even match the schema. The command
    // palette entry that invoked it was removed with it.

    #endregion

    #region Menu Commands — Edit (additional)

    [RelayCommand]
    private void ToggleBlockComment()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestToggleBlockComment();
    }

    [RelayCommand]
    private void ReplaceInFiles()
    {
        _dockFactory.ActivateTool("FindInFiles");
        FindInFiles.IsReplaceMode = true;
    }

    [RelayCommand]
    private void SelectAll()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestSelectAll();
    }

    #endregion

    #region Menu Commands — Selection

    [RelayCommand]
    private void CopyLineUp()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestCopyLineUp();
    }

    [RelayCommand]
    private void CopyLineDown()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestCopyLineDown();
    }

    [RelayCommand]
    private void AddCursorAbove()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestAddCursorAbove();
    }

    [RelayCommand]
    private void AddCursorBelow()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestAddCursorBelow();
    }

    [RelayCommand]
    private void AddCursorsToLineEnds()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestAddCursorsToLineEnds();
    }

    #endregion

    #region Menu Commands — View (additional)

    [RelayCommand]
    private void ShowSearchPanel()
    {
        _dockFactory.ActivateTool("FindInFiles");
    }

    [RelayCommand]
    private void ShowSourceControl()
    {
        _dockFactory.ActivateTool("GitChanges");
    }

    [RelayCommand]
    private void ShowDebugPanel()
    {
        _dockFactory.ActivateTool("Variables");
    }

    [RelayCommand]
    private void ShowExtensions()
    {
        _dockFactory.ActivateTool("Extensions");
    }

    /// <summary>The form designer's Toolbox as a docked window (plan Task 4.3); the form then hides its own.</summary>
    [RelayCommand]
    private void ShowToolbox()
    {
        _dockFactory.ActivateTool("Toolbox");
    }

    /// <summary>The form designer's property grid as a docked window (plan Task 4.3); the form then hides its own.</summary>
    [RelayCommand]
    private void ShowProperties()
    {
        _dockFactory.ActivateTool("Properties");
    }

    [RelayCommand]
    private void ShowProblems()
    {
        _dockFactory.ActivateTool("ErrorList");
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        IsFullScreen = !IsFullScreen;
        // The view code-behind handles the actual window state change
        StatusText = IsFullScreen ? "Full screen mode" : "Windowed mode";
    }

    [RelayCommand]
    private void ToggleMenuBar()
    {
        ShowMenuBar = !ShowMenuBar;
        StatusText = ShowMenuBar ? "Menu bar visible" : "Menu bar hidden (press Alt to show)";
    }

    [RelayCommand]
    private void ToggleSideBar()
    {
        StatusText = _dockFactory.ToggleSideBar() ? "Side bar visible" : "Side bar hidden";
    }

    [RelayCommand]
    private void ToggleStatusBar()
    {
        ShowStatusBar = !ShowStatusBar;
        StatusText = ShowStatusBar ? "Status bar visible" : "Status bar hidden";
    }

    [RelayCommand]
    private void TogglePanel()
    {
        StatusText = _dockFactory.TogglePanel() ? "Panel visible" : "Panel hidden";
    }

    /// <summary>
    /// Toggles the bottom panel between maximized and normal layout.
    /// When maximized, the bottom panel fills the entire content area (sidebar and editor hidden).
    /// </summary>
    [RelayCommand]
    private void ToggleBottomPanelMaximize()
    {
        var isMaximized = _dockFactory.ToggleBottomPanelMaximize();
        IsBottomPanelMaximized = isMaximized;
        StatusText = isMaximized ? "Panel maximized" : "Panel restored";
    }

    /// <summary>
    /// Restores the bottom panel from maximized state. Called on Escape key.
    /// </summary>
    public void RestoreBottomPanel()
    {
        if (IsBottomPanelMaximized)
        {
            _dockFactory.RestoreBottomPanelIfMaximized();
            IsBottomPanelMaximized = false;
            StatusText = "Panel restored";
        }
    }

    [RelayCommand]
    private void ToggleMinimap()
    {
        ShowMinimap = !ShowMinimap;
        // Persist so the toggle survives the next settings event and restarts (VS Code parity).
        PersistMinimapToggle(_settingsService, ShowMinimap);
        foreach (var doc in _dockFactory.GetAllDocuments().OfType<CodeEditorDocumentViewModel>())
        {
            doc.RequestToggleMinimap(ShowMinimap);
        }
        StatusText = ShowMinimap ? "Minimap visible" : "Minimap hidden";
    }

    /// <summary>
    /// Mirrors editor.minimap.enabled / editor.renderWhitespace changes onto the View-menu toggle
    /// state so the menu checkmarks stay truthful when the settings change (e.g. via the Settings
    /// dialog). The editors re-read these through ApplyEditorSettings independently.
    /// </summary>
    private void OnEditorDisplaySettingChanged(object? sender, SettingChangedEventArgs e)
    {
        if (_settingsService == null) return;
        if (e.Key != "editor.minimap.enabled" && e.Key != "editor.renderWhitespace") return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (e.Key == "editor.minimap.enabled")
                ShowMinimap = _settingsService.Get("editor.minimap.enabled", true);
            else
                ShowWhitespace = _settingsService.Get("editor.renderWhitespace", "none") != "none";
        });
    }

    [RelayCommand]
    private void ToggleBreadcrumbs()
    {
        ShowBreadcrumbs = !ShowBreadcrumbs;
        foreach (var doc in _dockFactory.GetAllDocuments().OfType<CodeEditorDocumentViewModel>())
        {
            doc.RequestToggleBreadcrumbs(ShowBreadcrumbs);
        }
        StatusText = ShowBreadcrumbs ? "Breadcrumbs visible" : "Breadcrumbs hidden";
    }

    [RelayCommand]
    private void ToggleStickyScroll()
    {
        ShowStickyScroll = !ShowStickyScroll;
        foreach (var doc in _dockFactory.GetAllDocuments().OfType<CodeEditorDocumentViewModel>())
        {
            doc.RequestToggleStickyScroll(ShowStickyScroll);
        }
        StatusText = ShowStickyScroll ? "Sticky scroll enabled" : "Sticky scroll disabled";
    }

    [RelayCommand]
    private void ToggleWordWrap()
    {
        WordWrap = !WordWrap;
        foreach (var doc in _dockFactory.GetAllDocuments().OfType<CodeEditorDocumentViewModel>())
        {
            doc.RequestToggleWordWrap(WordWrap);
        }
        StatusText = WordWrap ? "Word wrap enabled" : "Word wrap disabled";
    }

    /// <summary>
    /// Split Editor shows the SAME file twice through the split the editor already has (spec §5.6). ⚠ Not VS Code's
    /// Ctrl+\, which makes a group: here a file is one document with one tab, and a tab cannot be in two groups. Pressed
    /// again the same way, it closes the split.
    /// </summary>
    [RelayCommand]
    private void SplitEditorRight() => SplitActiveEditor(SplitOrientation.Vertical, "right");

    [RelayCommand]
    private void SplitEditorDown() => SplitActiveEditor(SplitOrientation.Horizontal, "down");

    private void SplitActiveEditor(SplitOrientation orientation, string where)
    {
        if (_dockFactory.GetActiveDocument() is not CodeEditorDocumentViewModel doc)
        {
            StatusText = "Open a file to split it";
            return;
        }

        if (doc.IsSplitView && doc.SplitOrientation == orientation)
        {
            doc.CloseSplitCommand.Execute(null);
            StatusText = "Split closed";
            return;
        }

        if (orientation == SplitOrientation.Vertical) doc.SplitVerticalCommand.Execute(null);
        else doc.SplitHorizontalCommand.Execute(null);
        StatusText = $"Editor split {where}";
    }

    [RelayCommand]
    private void MoveEditorToRightGroup() => MoveActiveEditor(global::Dock.Model.Core.DockOperation.Right, "right");

    [RelayCommand]
    private void MoveEditorToBelowGroup() => MoveActiveEditor(global::Dock.Model.Core.DockOperation.Bottom, "below");

    private void MoveActiveEditor(global::Dock.Model.Core.DockOperation side, string where)
    {
        if (_dockFactory.GetActiveDocument() is not CodeEditorDocumentViewModel doc)
        {
            StatusText = "Open a file to move it";
            return;
        }

        StatusText = _dockFactory.MoveToNewGroup(doc, side)
            ? $"Moved to a new group {where}"
            : "It is the only file in its group";
    }

    [RelayCommand]
    private void SingleEditorLayout()
    {
        _dockFactory.ArrangeEditorGroups(EditorGroupLayout.Single);
        StatusText = "Single editor group";
    }

    [RelayCommand]
    private void TwoColumnsLayout()
    {
        _dockFactory.ArrangeEditorGroups(EditorGroupLayout.TwoColumns);
        StatusText = "Two columns";
    }

    [RelayCommand]
    private void GridLayout()
    {
        _dockFactory.ArrangeEditorGroups(EditorGroupLayout.Grid);
        StatusText = "Grid (2x2)";
    }

    /// <summary>Focus First/Second/Third Editor Group. The parameter is the group's number, from 1.</summary>
    [RelayCommand]
    private void FocusEditorGroup(string? number)
    {
        if (!int.TryParse(number, out var n) || !_dockFactory.FocusGroupAt(n - 1))
        {
            StatusText = $"There is no editor group {number}";
            return;
        }

        FocusPanelRequested?.Invoke(this, "Editor");
    }

    #endregion

    #region Menu Commands — Go (additional)

    // Back and Forward (plan Phase 5, Task 5.4). The history is fed by RecordNavigationPoint: a file switch, and any
    // caret move; the service keeps a move of five lines or fewer as the same place, so only a jump (Go to Definition,
    // Go to Line, a click far away) becomes a new step.
    private bool CanNavigateBack() => _navigationHistory.CanGoBack;

    private bool CanNavigateForward() => _navigationHistory.CanGoForward;

    [RelayCommand(CanExecute = nameof(CanNavigateBack))]
    private Task NavigateBackAsync() => WalkHistoryAsync(back: true);

    [RelayCommand(CanExecute = nameof(CanNavigateForward))]
    private Task NavigateForwardAsync() => WalkHistoryAsync(back: false);

    private bool _walkingHistory;

    private async Task WalkHistoryAsync(bool back)
    {
        if (_walkingHistory) return;

        // Where the user is now, first: not every arrival is recorded (closing a tab lands in another file without a
        // switch), and Back from an unrecorded place would otherwise "go back" to where they already are.
        if (_dockFactory.GetActiveDocument() is CodeEditorDocumentViewModel here) RecordNavigationPoint(here);

        _walkingHistory = true;
        try
        {
            while ((back ? _navigationHistory.GoBack() : _navigationHistory.GoForward()) is { } position)
            {
                // A step that is exactly where the user already is would make Back look like it did nothing.
                if (_dockFactory.GetActiveDocument() is CodeEditorDocumentViewModel current
                    && string.Equals(current.FilePath, position.FilePath, StringComparison.OrdinalIgnoreCase)
                    && current.CaretLine == (position.Anchor is { IsDeleted: false } a ? a.Line : position.Line))
                {
                    continue;
                }

                if (await GoToHistoryPositionAsync(position)) return;

                // Its file is gone: that step leads nowhere, so it is dropped and the walk goes on to the next one.
                _navigationHistory.DropCurrent(walkingBack: back);
            }

            StatusText = back ? "Nothing to go back to" : "Nothing to go forward to";
        }
        finally
        {
            _walkingHistory = false;
        }
    }

    private async Task<bool> GoToHistoryPositionAsync(Services.NavigationPosition position)
    {
        if (!_openDocuments.TryGetValue(position.FilePath, out var document))
        {
            // A closed file opens again, if it is still there.
            if (!File.Exists(position.FilePath)) return false;
            await OpenFileAsync(position.FilePath);
            if (!_openDocuments.TryGetValue(position.FilePath, out document)) return false;
        }
        else
        {
            _dockFactory.ActivateDocument(document);
        }

        // The anchor moved with the edits made since; a file closed since has no anchor (ForgetAnchors kept the line it
        // had reached at the close).
        var anchor = position.Anchor;
        var line = anchor is { IsDeleted: false } ? anchor.Line : position.Line;
        var column = anchor is { IsDeleted: false } ? anchor.Column : position.Column;
        var lineCount = Math.Max(1, document.TextDocument.LineCount);
        if (line > lineCount)
        {
            // The file got shorter: its last line, not a place past the end.
            line = lineCount;
            column = 1;
        }

        document.NavigateTo(Math.Max(1, line), Math.Max(1, column));
        return true;
    }

    /// <summary>Where the caret is in <paramref name="document"/>, as a step in Back/Forward history.</summary>
    private void RecordNavigationPoint(CodeEditorDocumentViewModel document)
    {
        if (_walkingHistory || _restoringLayout || string.IsNullOrEmpty(document.FilePath)) return;

        AvaloniaEdit.Document.TextAnchor? anchor = null;
        var text = document.TextDocument;
        if (document.CaretLine >= 1 && document.CaretLine <= text.LineCount)
        {
            var line = text.GetLineByNumber(document.CaretLine);
            anchor = text.CreateAnchor(line.Offset + Math.Clamp(document.CaretColumn - 1, 0, line.Length));
            // Deleting the text around it leaves it where the text was, rather than nowhere.
            anchor.SurviveDeletion = true;
        }

        _navigationHistory.RecordPosition(document.FilePath, document.CaretLine, document.CaretColumn, anchor);
    }

    private void OnNavigationHistoryChanged(object? sender, EventArgs e)
    {
        NavigateBackCommand.NotifyCanExecuteChanged();
        NavigateForwardCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task GoToDeclarationAsync()
    {
        // Declaration is typically the same as definition in BasicLang
        await GoToDefinitionAsync();
    }

    [RelayCommand]
    private void GoToBracket()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        activeDoc?.RequestGoToBracket();
        StatusText = "Go to matching bracket";
    }

    #endregion

    #region Menu Commands — Run (additional)

    [RelayCommand]
    private async Task NewConditionalBreakpointAsync()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        if (activeDoc?.FilePath == null) return;

        var condition = await _dialogService.ShowInputDialogAsync(
            "Conditional Breakpoint",
            "Enter condition expression:",
            "");

        if (string.IsNullOrEmpty(condition)) return;

        Breakpoints.AddBreakpoint(activeDoc.FilePath, activeDoc.CaretLine);
        // Update the breakpoint with the condition
        var bp = Breakpoints.GetBreakpointsForFile(activeDoc.FilePath)
            .FirstOrDefault(b => b.Line == activeDoc.CaretLine);
        if (bp != null)
        {
            Breakpoints.UpdateBreakpointCondition(bp, condition, null, null);
        }
        StatusText = $"Conditional breakpoint set at line {activeDoc.CaretLine}";
    }

    [RelayCommand]
    private async Task NewLogpointAsync()
    {
        var activeDoc = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
        if (activeDoc?.FilePath == null) return;

        var message = await _dialogService.ShowInputDialogAsync(
            "Logpoint",
            "Enter log message (use {expression} for interpolation):",
            "");

        if (string.IsNullOrEmpty(message)) return;

        Breakpoints.AddBreakpoint(activeDoc.FilePath, activeDoc.CaretLine);
        var bp = Breakpoints.GetBreakpointsForFile(activeDoc.FilePath)
            .FirstOrDefault(b => b.Line == activeDoc.CaretLine);
        if (bp != null)
        {
            Breakpoints.UpdateBreakpointCondition(bp, null, null, message);
        }
        StatusText = $"Logpoint set at line {activeDoc.CaretLine}";
    }

    #endregion

    #region Menu Commands — Terminal

    [RelayCommand]
    private void SplitTerminal()
    {
        _dockFactory.ActivateTool("Terminal");
        Terminal.SplitTerminalCommand?.Execute(null);
        StatusText = "Terminal split";
    }

    [RelayCommand]
    private async Task RunTaskAsync()
    {
        var projectDir = _projectService.CurrentProject?.ProjectDirectory;
        if (string.IsNullOrEmpty(projectDir))
        {
            ShowNotification("No project open. Open a project to run tasks.", "warning");
            return;
        }

        var tasks = _taskRunnerService.GetAvailableTasks(projectDir);
        if (tasks.Count == 0)
        {
            ShowNotification("No tasks found. Use 'Configure Tasks...' to create tasks.json.", "info");
            return;
        }

        var taskLabels = tasks.Select(t =>
            t.IsAutoDetected ? $"{t.Label} (auto-detected)" : t.Label).ToList();

        var selected = await _dialogService.ShowListSelectionAsync(
            "Run Task", "Select a task to run:", taskLabels);

        if (selected >= 0 && selected < tasks.Count)
        {
            var task = tasks[selected];
            StatusText = $"Running task: {task.Label}...";
            RevealOutputIfEnabled();

            var exitCode = await _taskRunnerService.RunTaskAsync(task, projectDir);
            StatusText = exitCode == 0
                ? $"Task '{task.Label}' completed successfully"
                : $"Task '{task.Label}' failed (exit code {exitCode})";
        }
    }

    [RelayCommand]
    private async Task RunBuildTaskAsync()
    {
        var projectDir = _projectService.CurrentProject?.ProjectDirectory;
        if (string.IsNullOrEmpty(projectDir))
        {
            await BuildAsync();
            return;
        }

        var buildTask = await _taskRunnerService.GetDefaultBuildTaskAsync(projectDir);
        if (buildTask != null)
        {
            StatusText = $"Running build task: {buildTask.Label}...";
            RevealOutputIfEnabled();

            var exitCode = await _taskRunnerService.RunTaskAsync(buildTask, projectDir);
            StatusText = exitCode == 0
                ? $"Build task '{buildTask.Label}' completed successfully"
                : $"Build task '{buildTask.Label}' failed (exit code {exitCode})";
        }
        else
        {
            await BuildAsync();
        }
    }

    [RelayCommand]
    private async Task RunTestTaskAsync()
    {
        var projectDir = _projectService.CurrentProject?.ProjectDirectory;
        if (string.IsNullOrEmpty(projectDir))
        {
            ShowNotification("No project open.", "warning");
            return;
        }

        var testTask = await _taskRunnerService.GetDefaultTestTaskAsync(projectDir);
        if (testTask != null)
        {
            StatusText = $"Running test task: {testTask.Label}...";
            RevealOutputIfEnabled();

            var exitCode = await _taskRunnerService.RunTaskAsync(testTask, projectDir);
            StatusText = exitCode == 0
                ? $"Test task '{testTask.Label}' completed successfully"
                : $"Test task '{testTask.Label}' failed (exit code {exitCode})";
        }
        else
        {
            ShowNotification("No test task configured. Add a task with group 'test' in tasks.json.", "info");
        }
    }

    [RelayCommand]
    private async Task ConfigureTasksAsync()
    {
        var projectDir = _projectService.CurrentProject?.ProjectDirectory;
        if (string.IsNullOrEmpty(projectDir))
        {
            ShowNotification("No project open. Open a project to configure tasks.", "warning");
            return;
        }

        var tasksFile = _taskRunnerService.GetTasksFilePath(projectDir);
        if (!File.Exists(tasksFile))
        {
            tasksFile = await _taskRunnerService.CreateDefaultTasksFileAsync(projectDir);
            ShowNotification("Created default tasks.json", "info");
        }

        await OpenFileAsync(tasksFile);
        StatusText = "Editing tasks.json";
    }

    [RelayCommand]
    private async Task ConfigureDefaultShellAsync()
    {
        // Use the profiles the terminal actually detected, not a hardcoded list. The old
        // implementation only announced a shell name; it never changed the terminal's profile
        // or saved the setting, so every choice was a dead menu option.
        var profiles = Terminal.AvailableProfiles.ToList();
        if (profiles.Count == 0)
        {
            ShowNotification("No terminal shell profiles were detected on this machine.", "warning");
            return;
        }

        var labels = profiles.Select(p => p.Name).ToList();
        var selected = await _dialogService.ShowListSelectionAsync(
            "Configure Default Shell", "Select default terminal shell:", labels);

        if (selected >= 0 && selected < profiles.Count)
        {
            var profile = profiles[selected];
            Terminal.SetDefaultProfileCommand.Execute(profile);
            StatusText = $"Default shell: {profile.Name}";
            ShowNotification($"Default terminal shell set to {profile.Name}", "info");
        }
    }

    #endregion

    #region Menu Commands — Help

    [RelayCommand]
    private void ShowWelcome()
    {
        _dockFactory.ShowWelcomeDocument();
        StatusText = "Welcome to Visual Game Studio";
    }

    [RelayCommand]
    private void ShowDocumentation()
    {
        OpenExternalUrl(
            "https://github.com/gracepriest/VisualGameStudioEngine/blob/master/docs/BasicLang-Reference.md",
            "Could not open documentation");
    }

    [RelayCommand]
    private void ShowReleaseNotes()
    {
        OpenExternalUrl(
            "https://github.com/gracepriest/VisualGameStudioEngine/releases",
            "Could not open release notes");
    }

    [RelayCommand]
    private void ReportIssue()
    {
        OpenExternalUrl(
            "https://github.com/gracepriest/VisualGameStudioEngine/issues/new",
            "Could not open issue tracker");
    }

    [RelayCommand]
    private void ViewLicense()
    {
        OpenExternalUrl(
            "https://github.com/gracepriest/VisualGameStudioEngine/blob/master/LICENSE.txt",
            "Could not open the license");
    }

    private void OpenExternalUrl(string url, string failureStatus)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            StatusText = failureStatus;
        }
    }

    [RelayCommand]
    private void CheckForUpdates()
    {
        // There is no updater service yet. Opening the releases page is honest and useful;
        // claiming "you are running the latest version" was not.
        OpenExternalUrl(
            "https://github.com/gracepriest/VisualGameStudioEngine/releases",
            "Could not open the releases page");
    }

    [RelayCommand]
    private async Task ShowAboutAsync()
    {
        await _dialogService.ShowMessageAsync(
            "About Visual Game Studio",
            "Visual Game Studio IDE v1.0\n\n" +
            "A complete game development platform with:\n" +
            // Keep in step with SolutionTypes.All / the New Project wizard's backend list.
            "- BasicLang compiler (C#, C++, JavaScript, LLVM, MSIL backends)\n" +
            "- Full-featured IDE with IntelliSense, debugging, and source control\n" +
            "- 2D game engine built on Raylib\n\n" +
            // No test count here: the one that used to sit on this line said "1725 tests
            // passing" long after the suite passed 5,000, and any number hardcoded in a
            // dialog is wrong by the next commit.
            "VS Code parity ~95%\n\n" +
            "Copyright (c) 2026 Visual Game Studio",
            DialogButtons.Ok, DialogIcon.Information);
    }

    #endregion
}
