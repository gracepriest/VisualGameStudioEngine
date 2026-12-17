using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests.Dialogs;

/// <summary>The one-window New Project dialog: template first, then where it goes. It drives the wizard view model,
/// so what it creates is what the wizard would.</summary>
[TestFixture]
public class NewProjectDialogViewModelTests
{
    internal sealed class FakeTemplateService : IProjectTemplateService
    {
        public List<string> Calls { get; } = new();
        public CreateProjectOptions? LastOptions { get; private set; }
        public CreateSolutionOptions? LastSolution { get; private set; }
        public bool Fail { get; set; }

        public IReadOnlyList<SolutionType> GetSolutionTypes() => SolutionTypes.All;
        public IReadOnlyList<ProjectTemplate> GetProjectTemplates(SolutionType solutionType) =>
            ProjectTemplates.All.Where(t => t.SupportedSolutionTypes.Contains(solutionType.Id)).ToList();
        public IReadOnlyList<ProjectTemplate> GetAllProjectTemplates() => ProjectTemplates.All;

        public Task<ProjectCreationResult> CreateProjectAsync(CreateProjectOptions options, CancellationToken ct = default)
        {
            Calls.Add("create project");
            LastOptions = options;
            return Task.FromResult(Fail
                ? new ProjectCreationResult { Success = false, Error = "The folder is not empty." }
                : new ProjectCreationResult { Success = true, ProjectPath = Path.Combine(options.Location, options.Name, options.Name + ".blproj") });
        }

        public Task<SolutionCreationResult> CreateSolutionAsync(CreateSolutionOptions options, CancellationToken ct = default)
        {
            Calls.Add("create solution");
            LastSolution = options;
            var result = new SolutionCreationResult { Success = true, SolutionPath = Path.Combine(options.Location, options.Name, options.Name + ".blsln") };
            result.ProjectPaths.Add("first.blproj");
            return Task.FromResult(result);
        }

        public ProjectValidationResult ValidateProjectOptions(CreateProjectOptions options) => new() { IsValid = true };
        public void RegisterTemplate(ProjectTemplate template) { }
        public IReadOnlyList<ProjectTemplate> GetRecentTemplates() => new List<ProjectTemplate>();
    }

    /// <summary>
    /// Answers once <see cref="Answer"/> is called. ⛔ Call it only after the dialog is built: with no UI thread (a
    /// plain test) the probe's answer is applied on a pool thread, and an answer that lands while the constructor is
    /// still filling its lists throws "Collection was modified" (it did, on Linux CI). In the IDE the answer waits for
    /// the UI thread, so the product has no such race.
    /// </summary>
    internal sealed class FakeProbe : ICppToolchainProbe
    {
        private readonly ToolchainAvailability _availability;
        private readonly ManualResetEventSlim _answer = new();
        public FakeProbe(ToolchainAvailability availability) => _availability = availability;
        public void Answer() => _answer.Set();
        public ToolchainAvailability Probe()
        {
            _answer.Wait(TimeSpan.FromSeconds(10));
            return _availability;
        }
    }

    /// <summary>Answers only when released, as the real probe does about a second after the dialog opens.</summary>
    private sealed class LateProbe : ICppToolchainProbe
    {
        private readonly ToolchainAvailability _availability;
        public ManualResetEventSlim Release { get; } = new();
        public LateProbe(ToolchainAvailability availability) => _availability = availability;
        public ToolchainAvailability Probe()
        {
            Release.Wait(TimeSpan.FromSeconds(10));
            return _availability;
        }
    }

    private static readonly ToolchainAvailability AllInstalled = new(Llvm: true, Gcc: true, Msvc: true);
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "vgs-np-dialog");
    private static BasicLangSolution OpenArcade => new() { FilePath = Path.Combine(Root, "Arcade", "Arcade.blsln"), SolutionName = "Arcade" };

    private static NewProjectDialogViewModel Dialog(out FakeTemplateService service, ToolchainAvailability? toolchains = null,
        BasicLangSolution? open = null, Func<Task>? save = null, NewProjectDestination start = NewProjectDestination.OwnSolution)
    {
        service = new FakeTemplateService();
        var probe = new FakeProbe(toolchains ?? AllInstalled);
        var vm = new NewProjectDialogViewModel(service, probe, null, open, save, start);
        probe.Answer();
        vm.Wizard.ToolchainProbeTask.GetAwaiter().GetResult();
        return vm;
    }

    private static void Pick(NewProjectDialogViewModel vm, ProjectTemplate template, string? target = null)
    {
        vm.SelectedTemplate = vm.VisibleTemplates.Single(t => t.Template == template);
        if (target != null) vm.SelectedTarget = vm.Targets.Single(t => t.Name == target);
    }

    /// <summary>Every template, compiled to every target the dialog offers for it, creates exactly that.</summary>
    [Test]
    public async Task EveryTemplate_ToEveryTarget_CreatesThatTemplate_ForThatTarget()
    {
        var vm = Dialog(out _);
        var wrong = new List<string>();
        foreach (var template in ProjectTemplates.All)
        {
            Pick(vm, template);
            foreach (var target in vm.Targets.ToList())
            {
                vm.SelectedTarget = target;
                var options = vm.BuildCreateOptions();
                if (options.Template != template || options.SolutionType.Id != target.SolutionType.Id || options.CppToolchain != target.ToolchainId)
                    wrong.Add($"{template.Id} → {target.Name}: {options.Template.Id}, {options.SolutionType.Id}, {options.CppToolchain}");
            }
        }
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    public async Task TheTargets_AreExactlyWhatTheTemplateSupports_MsilAndLlvmIncluded()
    {
        var vm = Dialog(out _);
        foreach (var template in ProjectTemplates.All)
        {
            Pick(vm, template);
            Assert.That(vm.Targets.Select(t => t.SolutionType.Id).Distinct(), Is.EquivalentTo(template.SupportedSolutionTypes), template.Id);
            if (template.SupportedSolutionTypes.Contains("cpp"))
                Assert.That(vm.Targets.Where(t => t.SolutionType.Id == "cpp").Select(t => t.ToolchainId), Is.EqualTo(new[] { "llvm", "gcc", "msvc" }), template.Id);
        }

        Pick(vm, ProjectTemplates.ConsoleApp);
        Assert.That(vm.Targets.Select(t => t.Name), Does.Contain("MSIL").And.Contain("LLVM"));
    }

    [Test]
    public async Task AMissingToolchain_IsGreyed_AndNeverWrittenIntoTheProject()
    {
        var vm = Dialog(out _, new ToolchainAvailability(Llvm: false, Gcc: true, Msvc: false));
        Pick(vm, ProjectTemplates.CppConsoleApp);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Targets.Where(t => !t.IsEnabled).Select(t => t.ToolchainId), Is.EqualTo(new[] { "llvm", "msvc" }));
            Assert.That(vm.SelectedTarget!.ToolchainId, Is.EqualTo("gcc"), "the first one that is there");
            Assert.That(vm.BuildCreateOptions().CppToolchain, Is.EqualTo("gcc"));
        });

        var none = Dialog(out _, new ToolchainAvailability(false, false, false));
        Pick(none, ProjectTemplates.CppConsoleApp);
        Assert.That(none.BuildCreateOptions().CppToolchain, Is.Null);
    }

    /// <summary>The wizard learns which toolchains exist only while C++ is its language; the dialog shows both kinds at once.</summary>
    [Test]
    public async Task AMissingToolchain_IsGreyed_WhileABasicLangTargetIsChosen()
    {
        var vm = Dialog(out _, new ToolchainAvailability(Llvm: true, Gcc: true, Msvc: false));
        Pick(vm, ProjectTemplates.NewComComponent, "C# (.NET)");
        Assert.That(vm.Targets.Single(t => t.ToolchainId == "msvc").IsEnabled, Is.False);
    }

    /// <summary>The probe answers after the user has chosen. The choices on screen must follow what it found.</summary>
    [Test]
    public async Task WhenTheProbeAnswersLate_TheChoicesOnScreenFollowIt()
    {
        var probe = new LateProbe(new ToolchainAvailability(Llvm: false, Gcc: true, Msvc: false));
        var vm = new NewProjectDialogViewModel(new FakeTemplateService(), probe);
        Pick(vm, ProjectTemplates.NewComComponent, "LLVM (clang++)");
        probe.Release.Set();
        await vm.Wizard.ToolchainProbeTask;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Targets.Where(t => t.ToolchainId != null && !t.IsEnabled).Select(t => t.ToolchainId), Is.EqualTo(new[] { "llvm", "msvc" }));
            Assert.That(vm.SelectedTarget!.ToolchainId, Is.EqualTo("gcc"), "the wizard moved to gcc, and so does the dialog");
            Assert.That(vm.BuildCreateOptions().CppToolchain, Is.EqualTo("gcc"));
        });

        var basic = new LateProbe(new ToolchainAvailability(Llvm: true, Gcc: true, Msvc: false));
        var other = new NewProjectDialogViewModel(new FakeTemplateService(), basic);
        Pick(other, ProjectTemplates.NewComComponent, "C# (.NET)");
        basic.Release.Set();
        await other.Wizard.ToolchainProbeTask;
        Assert.That(other.Targets.Single(t => t.ToolchainId == "msvc").IsEnabled, Is.False, "greyed while a BasicLang target is chosen");
    }

    [Test]
    public async Task ANewTemplate_KeepsTheTarget_WhenItSupportsIt()
    {
        var vm = Dialog(out _);
        Pick(vm, ProjectTemplates.ConsoleApp, "MSIL");
        Pick(vm, ProjectTemplates.ClassLibrary);
        Assert.That(vm.SelectedTarget!.Name, Is.EqualTo("MSIL"));
        Pick(vm, ProjectTemplates.WebSite);
        Assert.That(vm.SelectedTarget!.SolutionType.Id, Is.EqualTo("javascript"));
    }

    [Test]
    public async Task TheKindFilter_SeparatesBasicLangFromCpp()
    {
        var vm = Dialog(out _);
        vm.SelectedKind = "C++";
        Assert.That(vm.VisibleTemplates.Select(t => t.Template.Id), Is.EquivalentTo(
            ProjectTemplates.All.Where(t => t.SupportedSolutionTypes.Contains("cpp")).Select(t => t.Id)));
        vm.SelectedKind = "BasicLang";
        Assert.That(vm.VisibleTemplates.Select(t => t.Template.Id), Does.Not.Contain("cpp-console-app").And.Contain("newcom-component"));
        Assert.That(vm.VisibleTemplates, Does.Contain(vm.SelectedTemplate), "the choice follows the filter");
    }

    [Test]
    public async Task SwitchingWhereItGoes_BackAndForth_KeepsTheNamesAndTheFolder()
    {
        var vm = Dialog(out _, open: OpenArcade);
        vm.Wizard.ProjectName = "Game1";
        vm.Folder = Path.Combine(Root, "Mine");
        vm.Destination = NewProjectDestination.NewSolution;
        vm.Solution.SolutionName = "Arcade2";
        vm.Destination = NewProjectDestination.OpenSolution;

        Assert.Multiple(() =>
        {
            Assert.That(vm.ShownFolder, Is.EqualTo(OpenArcade.SolutionDirectory));
            Assert.That(vm.IsFolderLocked);
        });

        vm.Destination = NewProjectDestination.NewSolution;
        Assert.Multiple(() =>
        {
            Assert.That(vm.ShownFolder, Is.EqualTo(Path.Combine(Root, "Mine")));
            Assert.That(vm.Wizard.ProjectName, Is.EqualTo("Game1"));
            Assert.That(vm.Solution.SolutionName, Is.EqualTo("Arcade2"));
        });
    }

    [Test]
    public async Task TheOpenSolution_CannotBeChosen_WhenNoneIsOpen()
    {
        var vm = Dialog(out _, start: NewProjectDestination.OpenSolution);
        Assert.Multiple(() =>
        {
            Assert.That(vm.CanAddToOpenSolution, Is.False);
            Assert.That(vm.Destination, Is.EqualTo(NewProjectDestination.OwnSolution));
        });
    }

    [Test]
    public async Task ThePathPreview_SaysWhereTheProjectGoes()
    {
        var vm = Dialog(out _, open: OpenArcade);
        var mine = Path.Combine(Root, "Mine");
        vm.Folder = mine;
        vm.Wizard.ProjectName = "Game1";
        vm.Solution.SolutionName = "Arcade2";

        var seen = new List<string>();
        vm.Wizard.CreateSolutionFolder = true;
        seen.Add(vm.PathPreview);
        vm.Wizard.CreateSolutionFolder = false;
        seen.Add(vm.PathPreview);
        vm.Destination = NewProjectDestination.NewSolution;
        seen.Add(vm.PathPreview);
        vm.Destination = NewProjectDestination.OpenSolution;
        seen.Add(vm.PathPreview);

        Assert.That(seen, Is.EqualTo(new[]
        {
            Path.Combine(mine, "Game1", "Game1"), Path.Combine(mine, "Game1"),
            Path.Combine(mine, "Arcade2", "Game1"), Path.Combine(OpenArcade.SolutionDirectory, "Game1")
        }));
    }

    [Test]
    public async Task Creating_EndsWithTheDestinationChosen_NotTheOneItOpenedWith()
    {
        var vm = Dialog(out var service, open: OpenArcade);
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        Pick(vm, ProjectTemplates.ConsoleApp);
        vm.Wizard.ProjectName = "Game1";
        vm.Folder = Path.Combine(Root, "Mine");
        vm.Destination = NewProjectDestination.NewSolution;
        vm.Solution.SolutionName = "Arcade2";

        await vm.AcceptCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Outcome.Kind, Is.EqualTo(NewProjectOutcomeKind.Created));
            Assert.That(vm.Outcome.Destination, Is.EqualTo(NewProjectDestination.NewSolution));
            Assert.That(service.LastSolution!.Name, Is.EqualTo("Arcade2"));
            Assert.That(service.LastSolution.Location, Is.EqualTo(Path.Combine(Root, "Mine")));
            Assert.That(service.LastSolution.InitialProjects.Single().Name, Is.EqualTo("Game1"));
            Assert.That(closed, Is.EqualTo(1));
        });
    }

    /// <summary>The template service reads the solution from disk, so edits made since it was loaded must be there first.</summary>
    [Test]
    public async Task AddingToTheOpenSolution_SavesItFirst()
    {
        FakeTemplateService? service = null;
        var vm = Dialog(out service, open: OpenArcade, save: () => { service!.Calls.Add("save"); return Task.CompletedTask; },
            start: NewProjectDestination.OpenSolution);
        Pick(vm, ProjectTemplates.ClassLibrary);
        vm.Wizard.ProjectName = "Tiles";

        await vm.AcceptCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(service.Calls, Is.EqualTo(new[] { "save", "create project" }));
            Assert.That(service.LastOptions!.ExistingSolutionPath, Is.EqualTo(OpenArcade.FilePath));
            Assert.That(vm.Outcome.Destination, Is.EqualTo(NewProjectDestination.OpenSolution));
        });
    }

    [Test]
    public async Task AFailedCreation_ShowsWhy_AndTheDialogStaysOpen()
    {
        var vm = Dialog(out var service);
        service.Fail = true;
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;
        Pick(vm, ProjectTemplates.ConsoleApp);
        vm.Wizard.ProjectName = "Game1";

        await vm.AcceptCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Wizard.ErrorMessage, Is.EqualTo("The folder is not empty."));
            Assert.That(closed, Is.Zero);
            Assert.That(vm.Outcome.Kind, Is.EqualTo(NewProjectOutcomeKind.Cancelled));
        });
    }

    [Test]
    public void OK_IsAvailable_OnlyWhenThereIsSomethingToDo()
    {
        var vm = Dialog(out _);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Wizard.ProjectName = "Game1";
        Assert.That(vm.CanAccept, "a name, a folder and a template");
        vm.SelectedTabIndex = (int)NewProjectDialogTab.Recent;
        Assert.That(vm.CanAccept, Is.False, "nothing picked yet");
        vm.SelectedRecent = new RecentProjectInfo { Path = @"C:\Games\Arcade.blsln", Name = "Arcade" };
        Assert.Multiple(() =>
        {
            Assert.That(vm.PickedPath, Is.EqualTo(@"C:\Games\Arcade.blsln"));
            Assert.That(vm.CanAccept);
            Assert.That(raised, Does.Contain(nameof(NewProjectDialogViewModel.CanAccept)));
        });
        vm.SelectedTab = NewProjectDialogTab.Existing;
        Assert.That(vm.CanAccept, Is.False, "a pick on another tab does not carry over");
    }

    [Test]
    public async Task TheExistingTab_ListsProjectsAndSolutions_AndOpensThePickedOne()
    {
        var folder = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "Sub"));
        foreach (var file in new[] { "Arcade.blsln", Path.Combine("Sub", "Tiles.blproj"), "Notes.blprojx", "Readme.txt" })
            File.WriteAllText(Path.Combine(folder, file), "");
        try
        {
            var vm = Dialog(out _);
            vm.ExistingFolder = folder;
            Assert.That(vm.ExistingItems.Select(Path.GetFileName), Is.EquivalentTo(new[] { "Arcade.blsln", "Tiles.blproj" }));

            vm.SelectedTab = NewProjectDialogTab.Existing;
            vm.PickedPath = vm.ExistingItems.First();
            await vm.AcceptCommand.ExecuteAsync(null);
            Assert.That(vm.Outcome, Is.EqualTo(new NewProjectOutcome(NewProjectOutcomeKind.Open, vm.Destination, null, vm.ExistingItems.First())));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
