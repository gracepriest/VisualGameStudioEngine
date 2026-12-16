using System.IO;
using System.Threading.Tasks;
using Avalonia.Headless.NUnit;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// File ▸ Open Recent lists solutions as well as projects. A <c>.blsln</c> used to be handed to the PROJECT loader, which
/// refuses it — after closing the project that was open.
/// </summary>
[TestFixture]
public class OpenRecentSolutionTests
{
    private string _dir = null!;
    private MainWindowRig _rig = null!;
    private SolutionService _solutions = null!;
    private ProjectService _projects = null!;

    [SetUp]
    public void SetUp()
    {
        _dir = Directory.CreateTempSubdirectory("vgs-open-recent-").FullName;
        _rig = new MainWindowRig();
        _solutions = new SolutionService();
        _projects = new ProjectService(_rig.Mock<IFileService>().Object);
        _rig.Use<ISolutionService>(_solutions);
        _rig.Use<IProjectService>(_projects);
    }

    [TearDown]
    public void TearDown()
    {
        _rig.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>A solution file as the IDE writes one, with nothing open afterwards.</summary>
    private async Task<string> SolutionOnDiskAsync()
    {
        var path = (await new SolutionService().CreateSolutionAsync("Shop", _dir)).FilePath;
        Assert.That(File.Exists(path), Is.True, "precondition");
        return path;
    }

    private void NoErrorWasShown() =>
        _rig.Mock<IDialogService>().Verify(d => d.ShowMessageAsync(
            "Error", It.IsAny<string>(), It.IsAny<DialogButtons>(), It.IsAny<DialogIcon>()), Times.Never);

    [AvaloniaTest]
    public async Task ARecentSolution_OpensAsASolution()
    {
        var path = await SolutionOnDiskAsync();

        await _rig.Shell.OpenRecentProjectCommand.ExecuteAsync(path);

        NoErrorWasShown();
        Assert.That(_solutions.CurrentSolution?.SolutionName, Is.EqualTo("Shop"));
        Assert.That(_rig.Shell.HasSolutionOpen, Is.True);
        _rig.Mock<IRecentProjectsService>().Verify(r => r.AddRecentProject(path, "Shop", It.IsAny<string?>()), Times.Once);
    }

    [AvaloniaTest]
    public async Task TheStartPage_OpensARecentSolutionToo()
    {
        var path = await SolutionOnDiskAsync();
        _ = _rig.Shell;

        _rig.StartPage.OpenRecentProjectCommand.Execute(new RecentProjectItem { Name = "Shop", FilePath = path });
        await (_rig.Shell.OpenRecentProjectCommand.ExecutionTask ?? Task.CompletedTask);

        NoErrorWasShown();
        Assert.That(_solutions.CurrentSolution?.SolutionName, Is.EqualTo("Shop"));
    }

    /// <summary>The project loader closes the open project BEFORE it reads the new file, so the refusal cost the user both.</summary>
    [AvaloniaTest]
    public async Task OpeningARecentSolution_LeavesTheOpenProjectOpen()
    {
        var project = Path.Combine(_dir, "App.blproj");
        await File.WriteAllTextAsync(project,
            "<BasicLangProject Version=\"1.0\"><PropertyGroup><ProjectName>App</ProjectName></PropertyGroup></BasicLangProject>");
        await _rig.Shell.OpenRecentProjectCommand.ExecuteAsync(project);

        await _rig.Shell.OpenRecentProjectCommand.ExecuteAsync(await SolutionOnDiskAsync());

        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
    }

    /// <summary>The route a project takes is unchanged.</summary>
    [AvaloniaTest]
    public async Task ARecentProject_StillOpensAsAProject()
    {
        var project = Path.Combine(_dir, "App.blproj");
        await File.WriteAllTextAsync(project,
            "<BasicLangProject Version=\"1.0\"><PropertyGroup><ProjectName>App</ProjectName></PropertyGroup></BasicLangProject>");

        await _rig.Shell.OpenRecentProjectCommand.ExecuteAsync(project);

        NoErrorWasShown();
        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
        Assert.That(_solutions.HasSolution, Is.False);
    }
}
