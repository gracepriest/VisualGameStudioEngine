using System;
using System.IO;
using System.Linq;
using System.Threading;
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
/// Opening a project that has a saved layout closes every open document and reopens that project's own. It used to do so
/// without a word about unsaved edits, so they were simply gone.
/// </summary>
[TestFixture]
public class ProjectSwitchKeepsUnsavedWorkTests
{
    private string _dir = null!;
    private string _loose = null!;
    private string _project = null!;
    private MainWindowRig _rig = null!;
    private ProjectService _projects = null!;

    [SetUp]
    public void SetUp()
    {
        _dir = Directory.CreateTempSubdirectory("vgs-project-switch-").FullName;
        _loose = Path.Combine(_dir, "Loose.bas");
        File.WriteAllText(_loose, "on disk\n");

        var projectDir = Directory.CreateDirectory(Path.Combine(_dir, "App")).FullName;
        _project = Path.Combine(projectDir, "App.blproj");
        File.WriteAllText(_project,
            "<BasicLangProject Version=\"1.0\"><PropertyGroup><ProjectName>App</ProjectName></PropertyGroup></BasicLangProject>");

        _rig = new MainWindowRig();
        _projects = new ProjectService(_rig.Mock<IFileService>().Object);
        _rig.Use<IProjectService>(_projects);
        _rig.Mock<IFileService>()
            .Setup(f => f.WriteFileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string path, string text, CancellationToken _) => File.WriteAllTextAsync(path, text));

        // The saved layout is what makes opening the project replace the documents. ⚠ Captured when it is asked for:
        // there is no layout to capture until the shell exists, and a null one leaves the documents alone.
        _rig.Mock<IWorkspaceStateStore>().Setup(s => s.Load(It.IsAny<string>()))
            .Returns(() => new WorkspaceStateModel { DockLayout = _rig.Dock.SerializeCurrentLayout() });
    }

    [TearDown]
    public void TearDown()
    {
        _rig.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static void Type(CodeEditorDocumentViewModel document, string text)
    {
        document.TextDocument.Insert(0, text);
        document.UpdateTextFromEditor(document.TextDocument.Text);
    }

    private async Task<CodeEditorDocumentViewModel> UnsavedDocumentAsync()
    {
        var document = await _rig.OpenAsync(_loose);
        Type(document, "edited ");
        Assert.That(document.IsDirty, Is.True, "precondition: the edit is unsaved");
        return document;
    }

    private void TheUserAnswers(DialogResult answer) =>
        _rig.Mock<IDialogService>().Setup(d => d.ShowMessageAsync(
                It.IsAny<string>(), It.IsAny<string>(), DialogButtons.YesNoCancel, It.IsAny<DialogIcon>()))
            .ReturnsAsync(answer);

    private void Asked(Times times) =>
        _rig.Mock<IDialogService>().Verify(d => d.ShowMessageAsync(
            It.IsAny<string>(), It.IsAny<string>(), DialogButtons.YesNoCancel, It.IsAny<DialogIcon>()), times);

    private Task OpenTheProjectAsync() => _rig.Shell.OpenRecentProjectCommand.ExecuteAsync(_project);

    /// <summary>The documents are replaced from an event handler nothing awaits.</summary>
    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(20);
    }

    /// <summary>Closing the question with its X answers None, which must not read as "throw my work away".</summary>
    [AvaloniaTest]
    public async Task Cancelling_OpensNothing_AndKeepsTheEdits([Values(DialogResult.Cancel, DialogResult.None)] DialogResult answer)
    {
        var document = await UnsavedDocumentAsync();
        TheUserAnswers(answer);

        await OpenTheProjectAsync();
        await Task.Delay(300);

        Asked(Times.Once());
        Assert.Multiple(() =>
        {
            Assert.That(_projects.CurrentProject, Is.Null);
            Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { document }));
            Assert.That(document.Text, Is.EqualTo("edited on disk\n"));
            Assert.That(File.ReadAllText(_loose), Is.EqualTo("on disk\n"), "nothing was saved either");
        });
    }

    [AvaloniaTest]
    public async Task SayingYes_SavesTheEdits_ThenOpensTheProject()
    {
        await UnsavedDocumentAsync();
        TheUserAnswers(DialogResult.Yes);

        await OpenTheProjectAsync();

        Assert.That(File.ReadAllText(_loose), Is.EqualTo("edited on disk\n"));
        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
    }

    [AvaloniaTest]
    public async Task SayingNo_OpensTheProject_WithoutSaving()
    {
        await UnsavedDocumentAsync();
        TheUserAnswers(DialogResult.No);

        await OpenTheProjectAsync();
        await UntilAsync(() => _rig.OpenTabs.Count == 0);

        Asked(Times.Once());
        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
        Assert.That(_rig.OpenTabs, Is.Empty);
        Assert.That(File.ReadAllText(_loose), Is.EqualTo("on disk\n"));
    }

    [AvaloniaTest]
    public async Task WithNothingUnsaved_NothingIsAsked()
    {
        await _rig.OpenAsync(_loose);

        await OpenTheProjectAsync();

        Asked(Times.Never());
        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
    }

    /// <summary>"Yes" promised the edits would be on disk. If one is not, the project must not open over it.</summary>
    [AvaloniaTest]
    public async Task WhenTheSaveFails_TheProjectIsNotOpened()
    {
        var document = await UnsavedDocumentAsync();
        TheUserAnswers(DialogResult.Yes);
        _rig.Mock<IFileService>()
            .Setup(f => f.WriteFileAsync(_loose, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("read-only"));

        await OpenTheProjectAsync();
        await Task.Delay(300);

        Assert.That(_projects.CurrentProject, Is.Null);
        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { document }));
        _rig.Mock<IDialogService>().Verify(d => d.ShowMessageAsync(
            It.IsAny<string>(), It.Is<string>(m => m.Contains("Loose.bas")), DialogButtons.Ok, DialogIcon.Error), Times.Once);
    }

    /// <summary>An untitled document's path is a bare name, so saving it plainly writes into the IDE's own folder.</summary>
    [AvaloniaTest]
    public async Task AnUntitledDocument_IsSavedWhereTheUserPicks()
    {
        await _rig.Shell.NewFileCommand.ExecuteAsync(null);
        Type(_rig.OpenTabs.Single(), "a new idea");
        TheUserAnswers(DialogResult.Yes);
        var picked = Path.Combine(_dir, "Idea.bas");
        _rig.Mock<IDialogService>().Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<FileDialogOptions>())).ReturnsAsync(picked);

        await OpenTheProjectAsync();

        Assert.That(File.Exists(picked) ? File.ReadAllText(picked) : null, Is.EqualTo("a new idea"));
        _rig.Mock<IFileService>().Verify(f => f.WriteFileAsync("Untitled-1.bas", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.That(_projects.CurrentProject?.Name, Is.EqualTo("App"));
    }

    [AvaloniaTest]
    public async Task AnUntitledDocument_WhoseSaveIsCancelled_StaysOpen()
    {
        await _rig.Shell.NewFileCommand.ExecuteAsync(null);
        var untitled = _rig.OpenTabs.Single();
        Type(untitled, "a new idea");
        TheUserAnswers(DialogResult.Yes);
        _rig.Mock<IDialogService>().Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<FileDialogOptions>())).ReturnsAsync((string?)null);

        await OpenTheProjectAsync();
        await Task.Delay(300);

        Assert.That(_projects.CurrentProject, Is.Null);
        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { untitled }));
    }

    /// <summary>A file added to the project but not yet written to the <c>.blproj</c> is lost by the switch as well.</summary>
    [AvaloniaTest]
    public async Task AnUnsavedProjectFile_IsAskedAboutToo()
    {
        await OpenTheProjectAsync();
        await _projects.AddFileToProjectAsync(_loose);
        Assert.That(_projects.HasUnsavedChanges, Is.True, "precondition");
        TheUserAnswers(DialogResult.Cancel);

        await OpenTheProjectAsync();

        Asked(Times.Once());
        Assert.That(_projects.HasUnsavedChanges, Is.True);
    }

    /// <summary>Every other way to open a project: the question belongs to the switch, not to one menu item.</summary>
    [AvaloniaTest]
    public async Task EveryOtherRoute_AsksToo([Values("Open Project", "Open Folder", "Build a project in the tree")] string route)
    {
        await UnsavedDocumentAsync();
        TheUserAnswers(DialogResult.Cancel);
        _rig.Mock<IDialogService>().Setup(d => d.ShowOpenFileDialogAsync(It.IsAny<FileDialogOptions>())).ReturnsAsync(_project);
        _rig.Mock<IDialogService>().Setup(d => d.ShowFolderDialogAsync(It.IsAny<FolderDialogOptions>())).ReturnsAsync(Path.GetDirectoryName(_project));

        switch (route)
        {
            case "Open Project":
                await _rig.Shell.OpenProjectCommand.ExecuteAsync(null);
                break;
            case "Open Folder":
                await _rig.Shell.OpenFolderCommand.ExecuteAsync(null);
                break;
            default:
                typeof(VisualGameStudio.Shell.ViewModels.MainWindowViewModel)
                    .GetMethod("OnBuildProjectRequested", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(_rig.Shell, new object?[] { null, _project });
                await Task.Delay(300);
                break;
        }

        Asked(Times.Once());
        Assert.That(_projects.CurrentProject, Is.Null);
        Assert.That(_rig.OpenTabs.Single().Text, Is.EqualTo("edited on disk\n"));
        _rig.Mock<IBuildService>().Verify(b => b.BuildProjectAsync(It.IsAny<BasicLangProject>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
