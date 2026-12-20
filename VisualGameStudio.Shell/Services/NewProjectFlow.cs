using System;
using System.Threading.Tasks;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Services;

/// <summary>What the IDE does once a project exists, or an existing one was picked. The main window implements it;
/// today's three menu commands end the same way.</summary>
public interface INewProjectEndings
{
    /// <summary>A project in its own solution: open it.</summary>
    Task OpenCreatedProjectAsync(ProjectCreationResult result);

    /// <summary>A new solution with this project in it: load the solution.</summary>
    Task LoadCreatedSolutionAsync(ProjectCreationResult result);

    /// <summary>A project added to the open solution: reload the solution from disk.</summary>
    Task ReloadSolutionAfterAddAsync(ProjectCreationResult result, string solutionPath);

    /// <summary>A project or solution picked on the Existing or Recent tab: open it the usual way.</summary>
    Task OpenExistingAsync(string path);
}

/// <summary>
/// File ▸ New Project, New Solution and Add New Project in a style with its own New Project dialog. The menu item
/// only picks where the project goes FIRST: the user can change that in the dialog, so what happens afterwards is
/// decided by the outcome, never by the menu item.
/// </summary>
public sealed class NewProjectFlow
{
    private readonly IProjectTemplateService _templateService;
    private readonly ICppToolchainProbe _toolchainProbe;
    private readonly ISolutionService _solutionService;
    private readonly IRecentProjectsService? _recent;
    private readonly ISettingsService? _settings;
    private readonly INewProjectEndings _endings;
    private readonly Func<NewProjectDialogViewModel, Task> _show;

    /// <param name="show">Shows the dialog and returns once it has closed.</param>
    public NewProjectFlow(IProjectTemplateService templateService, ICppToolchainProbe toolchainProbe, ISolutionService solutionService,
        IRecentProjectsService? recent, ISettingsService? settings, INewProjectEndings endings, Func<NewProjectDialogViewModel, Task> show)
    {
        _templateService = templateService;
        _toolchainProbe = toolchainProbe;
        _solutionService = solutionService;
        _recent = recent;
        _settings = settings;
        _endings = endings;
        _show = show;
    }

    /// <summary>The styles with their own New Project window. The others keep the wizard.</summary>
    public static bool HasOwnDialog(IdeStyle style) => style.NewProject != NewProjectWindow.Wizard;

    /// <summary>Where the Classic finish's window remembers Large icons or List.</summary>
    public const string ViewAsListKey = "workbench.newProject.viewAsList";

    public async Task<NewProjectOutcome> RunAsync(NewProjectDestination start, bool atStartup = false)
    {
        var open = _solutionService.HasSolution ? _solutionService.CurrentSolution : null;
        var dialog = new NewProjectDialogViewModel(_templateService, _toolchainProbe, _recent, open,
            open == null ? null : () => _solutionService.SaveSolutionAsync(), start)
        {
            OpenedAtStartup = atStartup,
            // From the menu the box shows what the next start will do (Visual Basic 6 shows it every time).
            DontShowAtStartup = !atStartup && DockFactory.ResolveStartupEditorMode(_settings) != StartupEditorMode.NewProjectDialog,
            ShowTemplatesAsList = _settings?.Get(ViewAsListKey, false) ?? false
        };
        var dontShow = dialog.DontShowAtStartup;
        var asList = dialog.ShowTemplatesAsList;

        await _show(dialog);

        // At startup the answer is always written. From the menu only a change is: leaving the box alone must not
        // turn the startup dialog on, or off, behind the user's back.
        if (atStartup || dialog.DontShowAtStartup != dontShow)
            _settings?.Set("workbench.startupEditor", dialog.DontShowAtStartup ? "welcomePage" : "newProjectDialog", SettingsScope.User);
        if (dialog.ShowTemplatesAsList != asList)
            _settings?.Set(ViewAsListKey, dialog.ShowTemplatesAsList, SettingsScope.User);

        var outcome = dialog.Outcome;
        switch (outcome.Kind)
        {
            case NewProjectOutcomeKind.Created when outcome.Result is { } result:
                switch (outcome.Destination)
                {
                    case NewProjectDestination.NewSolution:
                        await _endings.LoadCreatedSolutionAsync(result);
                        break;
                    case NewProjectDestination.OpenSolution:
                        await _endings.ReloadSolutionAfterAddAsync(result, open!.FilePath);
                        break;
                    default:
                        await _endings.OpenCreatedProjectAsync(result);
                        break;
                }
                break;
            case NewProjectOutcomeKind.Open when outcome.Path is { } path:
                await _endings.OpenExistingAsync(path);
                break;
        }
        return outcome;
    }
}
