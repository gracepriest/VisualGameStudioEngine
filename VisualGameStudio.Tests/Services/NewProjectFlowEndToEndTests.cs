using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests.Services;

/// <summary>The New Project dialog's flow, end to end on a temp folder through the real template and solution
/// services. The dialog itself is stood in for by code that makes the user's choices and presses OK.</summary>
[TestFixture]
public class NewProjectFlowEndToEndTests
{
    private string _dir = null!;

    private sealed class Endings : INewProjectEndings
    {
        public List<string> Calls { get; } = new();
        public ProjectCreationResult? Result { get; private set; }

        public Task OpenCreatedProjectAsync(ProjectCreationResult result) { Calls.Add("open project"); Result = result; return Task.CompletedTask; }
        public Task LoadCreatedSolutionAsync(ProjectCreationResult result) { Calls.Add("load solution"); Result = result; return Task.CompletedTask; }
        public Task ReloadSolutionAfterAddAsync(ProjectCreationResult result, string solutionPath) { Calls.Add("reload " + Path.GetFileName(solutionPath)); Result = result; return Task.CompletedTask; }
        public Task OpenExistingAsync(string path) { Calls.Add("open " + Path.GetFileName(path)); return Task.CompletedTask; }
    }


    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "NewProjectFlow_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* in %TEMP% */ }
    }

    private (NewProjectFlow Flow, Endings Endings, Mock<ISettingsService> Settings) Flow(ISolutionService solutions, Func<NewProjectDialogViewModel, Task> user)
    {
        var endings = new Endings();
        var settings = new Mock<ISettingsService>();
        // Answers only once the dialog is built (see FakeProbe for why).
        var probe = new VisualGameStudio.Tests.Dialogs.NewProjectDialogViewModelTests.FakeProbe(new(true, true, true));
        var flow = new NewProjectFlow(new ProjectTemplateService(new Mock<IGitService>().Object), probe, solutions, null, settings.Object, endings,
            async dialog =>
            {
                probe.Answer();
                await dialog.Wizard.ToolchainProbeTask;
                await user(dialog);
            });
        return (flow, endings, settings);
    }

    private Func<NewProjectDialogViewModel, Task> Create(string name, Action<NewProjectDialogViewModel>? choose = null) => async dialog =>
    {
        dialog.SelectedTemplate = dialog.VisibleTemplates.First(t => t.Template.Id == "console-app");
        dialog.Wizard.ProjectName = name;
        dialog.Folder = _dir;
        dialog.Wizard.CreateGitRepository = false;
        choose?.Invoke(dialog);
        await dialog.AcceptCommand.ExecuteAsync(null);
        Assert.That(dialog.Wizard.ErrorMessage, Is.Null, "the dialog reported a problem");
    };

    [Test]
    public async Task ItsOwnSolution_CreatesTheProject_AndOpensIt()
    {
        var (flow, endings, _) = Flow(new SolutionService(), Create("Game1"));
        await flow.RunAsync(NewProjectDestination.OwnSolution);

        Assert.That(endings.Calls, Is.EqualTo(new[] { "open project" }));
        Assert.That(File.Exists(endings.Result!.ProjectPath), endings.Result.ProjectPath);
    }

    [Test]
    public async Task ANewSolution_IsCreatedWithTheProject_AndLoaded()
    {
        var (flow, endings, _) = Flow(new SolutionService(), Create("Game1", d =>
        {
            d.Destination = NewProjectDestination.NewSolution;
            d.Solution.SolutionName = "Arcade";
        }));
        await flow.RunAsync(NewProjectDestination.NewSolution);

        Assert.That(endings.Calls, Is.EqualTo(new[] { "load solution" }));
        var solution = await new SolutionService().LoadSolutionAsync(endings.Result!.SolutionPath!);
        Assert.That(solution.Projects.Select(p => p.Name), Is.EqualTo(new[] { "Game1" }));
        Assert.That(Path.GetDirectoryName(endings.Result.SolutionPath), Is.EqualTo(Path.Combine(_dir, "Arcade")));
    }

    /// <summary>Opened from New Solution, but the user chose "its own solution" in the dialog.</summary>
    [Test]
    public async Task TheEnding_FollowsTheDialogsChoice_NotTheMenuItem()
    {
        var (flow, endings, _) = Flow(new SolutionService(), Create("Game1", d => d.Destination = NewProjectDestination.OwnSolution));
        await flow.RunAsync(NewProjectDestination.NewSolution);
        Assert.That(endings.Calls, Is.EqualTo(new[] { "open project" }));
    }

    /// <summary>The template service reads the solution file, so an edit made since it was loaded must be saved first,
    /// and must still be there afterwards.</summary>
    [Test]
    public async Task AddingToTheOpenSolution_KeepsWhatWasChangedInMemory()
    {
        var templates = new ProjectTemplateService(new Mock<IGitService>().Object);
        var first = new CreateProjectOptions { Name = "A", SolutionType = SolutionTypes.DotNet, Template = ProjectTemplates.ConsoleApp };
        var made = await templates.CreateSolutionAsync(SolutionWizardMapper.BuildSolutionOptions("Arcade", _dir, initGit: false, first));
        var solutions = new SolutionService();
        await solutions.LoadSolutionAsync(made.SolutionPath!);
        solutions.CurrentSolution!.DefaultProject = null;
        solutions.SetStartupProject("A");

        var (flow, endings, _) = Flow(solutions, Create("B", d => d.Destination = NewProjectDestination.OpenSolution));
        await flow.RunAsync(NewProjectDestination.OpenSolution);

        Assert.That(endings.Calls, Is.EqualTo(new[] { "reload Arcade.blsln" }));
        var reloaded = await new SolutionService().LoadSolutionAsync(made.SolutionPath!);
        Assert.Multiple(() =>
        {
            Assert.That(reloaded.Projects.Select(p => p.Name), Is.EquivalentTo(new[] { "A", "B" }));
            Assert.That(reloaded.DefaultProject, Is.EqualTo("A"), "the in-memory change was saved, not lost");
        });
    }

    [Test]
    public async Task PickingAnExistingProject_OpensIt_AndCreatesNothing()
    {
        File.WriteAllText(Path.Combine(_dir, "Old.blsln"), "");
        var (flow, endings, _) = Flow(new SolutionService(), async dialog =>
        {
            dialog.ExistingFolder = _dir;
            dialog.SelectedTab = NewProjectDialogTab.Existing;
            dialog.PickedPath = dialog.ExistingItems.Single();
            await dialog.AcceptCommand.ExecuteAsync(null);
        });
        await flow.RunAsync(NewProjectDestination.OwnSolution);

        Assert.That(endings.Calls, Is.EqualTo(new[] { "open Old.blsln" }));
        Assert.That(Directory.GetDirectories(_dir), Is.Empty);
    }

    [Test]
    public async Task Cancelling_DoesNothing()
    {
        var (flow, endings, settings) = Flow(new SolutionService(), d => { d.CancelCommand.Execute(null); return Task.CompletedTask; });
        await flow.RunAsync(NewProjectDestination.OwnSolution);
        Assert.That(endings.Calls, Is.Empty);
        settings.Verify(s => s.Set(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SettingsScope>()), Times.Never, "not opened at startup: the setting is not the dialog's");
    }

    /// <summary>"Don't show this dialog when the IDE starts" is the startup setting: ticked means the Start Page.</summary>
    [TestCase(true, "welcomePage"), TestCase(false, "newProjectDialog")]
    public async Task AtStartup_TheCheckbox_WritesTheStartupSetting(bool dontShow, string expected)
    {
        var (flow, _, settings) = Flow(new SolutionService(), d =>
        {
            Assert.That(d.OpenedAtStartup);
            d.DontShowAtStartup = dontShow;
            d.CancelCommand.Execute(null);
            return Task.CompletedTask;
        });
        await flow.RunAsync(NewProjectDestination.OwnSolution, atStartup: true);
        settings.Verify(s => s.Set("workbench.startupEditor", expected, SettingsScope.User), Times.Once);
    }

    /// <summary>Visual Basic 6 shows the box from the menu too. There it starts as the setting is, and only a change is
    /// written: opening the window from the menu must not switch the startup dialog on or off.</summary>
    [TestCase("newProjectDialog", false), TestCase("welcomePage", true)]
    public async Task FromTheMenu_TheCheckboxShowsTheSetting_AndOnlyAChangeIsWritten(string current, bool ticked)
    {
        var (flow, _, settings) = Flow(new SolutionService(), d =>
        {
            Assert.That(d.DontShowAtStartup, Is.EqualTo(ticked), "the box starts as the setting is");
            d.CancelCommand.Execute(null);
            return Task.CompletedTask;
        });
        settings.Setup(s => s.Get("workbench.startupEditor", It.IsAny<string>(), It.IsAny<SettingsScope>())).Returns(current);
        await flow.RunAsync(NewProjectDestination.OwnSolution);
        settings.Verify(s => s.Set("workbench.startupEditor", It.IsAny<string>(), It.IsAny<SettingsScope>()), Times.Never);

        var (again, _, changed) = Flow(new SolutionService(), d =>
        {
            d.DontShowAtStartup = !d.DontShowAtStartup;
            d.CancelCommand.Execute(null);
            return Task.CompletedTask;
        });
        changed.Setup(s => s.Get("workbench.startupEditor", It.IsAny<string>(), It.IsAny<SettingsScope>())).Returns(current);
        await again.RunAsync(NewProjectDestination.OwnSolution);
        changed.Verify(s => s.Set("workbench.startupEditor", ticked ? "newProjectDialog" : "welcomePage", SettingsScope.User), Times.Once);
    }

    /// <summary>The Classic finish's Large icons / List is remembered from one opening to the next.</summary>
    [Test]
    public async Task LargeIconsOrAList_IsRemembered()
    {
        var (flow, _, settings) = Flow(new SolutionService(), d =>
        {
            Assert.That(d.ShowTemplatesAsList, Is.True, "it opens as it was left");
            d.ShowTemplatesAsList = false;
            d.CancelCommand.Execute(null);
            return Task.CompletedTask;
        });
        settings.Setup(s => s.Get(NewProjectFlow.ViewAsListKey, It.IsAny<bool>(), It.IsAny<SettingsScope>())).Returns(true);
        await flow.RunAsync(NewProjectDestination.OwnSolution);
        settings.Verify(s => s.Set(NewProjectFlow.ViewAsListKey, false, SettingsScope.User), Times.Once);
    }
}
