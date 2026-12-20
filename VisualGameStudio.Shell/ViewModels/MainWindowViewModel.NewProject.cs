using System;
using System.IO;
using System.Threading.Tasks;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>
/// How a new project ends, whichever window made it: today's wizard (Modern) and the one-window New Project dialog
/// (Workbench 6) both finish through these, so they cannot drift apart.
/// </summary>
public partial class MainWindowViewModel : INewProjectEndings
{
    /// <summary>File ▸ New Project, New Solution or Add New Project in a style with its own dialog.
    /// <paramref name="start"/> is only where the dialog starts; the user can change it.</summary>
    private async Task RunNewProjectDialogAsync(NewProjectDestination start, bool atStartup = false)
    {
        if (App.MainWindow == null) return;
        var flow = new NewProjectFlow(_projectTemplateService, _cppToolchainProbe, _solutionService, _recentProjectsService,
            _settingsService, this, dialog => Views.Dialogs.NewProjectWindows.Create(StyleManager.Current, dialog).ShowDialog(App.MainWindow));
        await flow.RunAsync(start, atStartup);
    }

    /// <summary>
    /// <c>workbench.startupEditor = newProjectDialog</c>: once the main window is up, open the New Project window, as
    /// Visual C++ 6 did. Not when something is already open. Workbench 6 opens its own dialog (with a "don't show
    /// this at startup" box); Modern opens today's wizard.
    /// </summary>
    public async Task ShowStartupNewProjectAsync()
    {
        if (Dock.DockFactory.ResolveStartupEditorMode(_settingsService) != Dock.StartupEditorMode.NewProjectDialog) return;
        if (_solutionService.HasSolution || _projectService.CurrentProject != null) return;

        try
        {
            if (NewProjectFlow.HasOwnDialog(StyleManager.Current))
                await RunNewProjectDialogAsync(NewProjectDestination.OwnSolution, atStartup: true);
            else
                await NewProjectCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            // Runs from the window's Opened event: a throw here would take the IDE down as it starts.
            StatusText = $"Could not open the New Project window: {ex.Message}";
        }
    }

    /// <summary>The project is in its own solution: open it.</summary>
    public async Task OpenCreatedProjectAsync(ProjectCreationResult result)
    {
        if (!result.Success || string.IsNullOrEmpty(result.ProjectPath)) return;
        try
        {
            var opened = await OpenProjectFileAsync(result.ProjectPath);
            StatusText = $"Project created{(opened ? "" : ", not opened")}: {Path.GetFileNameWithoutExtension(result.ProjectPath)}";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to open created project: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
    }

    /// <summary>A new solution holds the project: load it, remember it, open its starting files.</summary>
    public async Task LoadCreatedSolutionAsync(ProjectCreationResult result)
    {
        if (!result.Success || string.IsNullOrEmpty(result.SolutionPath)) return;
        try
        {
            SetBusy(true, "Creating solution...");
            var solution = await _solutionService.LoadSolutionAsync(result.SolutionPath);
            SolutionExplorer.LoadSolution(solution);

            // Track in recent projects
            _recentProjectsService.AddRecentProject(result.SolutionPath, solution.SolutionName);

            Title = $"{solution.SolutionName} - Visual Game Studio";
            StatusText = $"Solution created: {solution.SolutionName}";

            foreach (var f in result.FilesToOpen)
            {
                await OpenFileAsync(f);
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to create solution: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>The project was added to the open solution: reload the solution from disk and open its files.</summary>
    public async Task ReloadSolutionAfterAddAsync(ProjectCreationResult result, string solutionPath)
    {
        if (!result.Success) return;
        try
        {
            SetBusy(true, "Adding project to solution...");
            var solution = await _solutionService.LoadSolutionAsync(solutionPath);
            SolutionExplorer.LoadSolution(solution);

            foreach (var f in result.FilesToOpen)
            {
                await OpenFileAsync(f);
            }

            StatusText = "Project added to solution";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to add project: {ex.Message}",
                DialogButtons.Ok, DialogIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>A project or solution picked on the Existing or Recent tab opens as Open Recent would.</summary>
    public Task OpenExistingAsync(string path) => OpenRecentProjectAsync(path);
}
