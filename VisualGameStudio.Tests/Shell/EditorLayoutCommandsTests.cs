using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.NUnit;
using Dock.Model.Controls;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The editor-group commands through the real shell (plan Phase 5, Tasks 5.2 and 5.3): what the View ▸ Editor Layout
/// menu binds, the save that follows "the active document", and a session restore that brings the groups back.
/// </summary>
[TestFixture]
public class EditorLayoutCommandsTests
{
    private string _dir = null!;

    [SetUp]
    public void SetUp() => _dir = Directory.CreateTempSubdirectory("vgs-groups-").FullName;

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private async Task<CodeEditorDocumentViewModel> OpenAsync(MainWindowRig rig, string name)
    {
        var path = Path.Combine(_dir, name);
        await File.WriteAllTextAsync(path, $"' {name}\n");
        return await rig.OpenAsync(path);
    }

    private static List<IDocumentDock> Groups(MainWindowRig rig) => rig.Dock.DocumentGroups().ToList();

    [AvaloniaTest]
    public async Task MoveToRightGroup_ThenSave_SavesTheFileInThatGroup()
    {
        using var rig = new MainWindowRig();
        await OpenAsync(rig, "a.bas");
        var b = await OpenAsync(rig, "b.bas");
        b.TextDocument.Insert(0, "x");
        b.UpdateTextFromEditor(b.TextDocument.Text);

        rig.Shell.MoveEditorToRightGroupCommand.Execute(null);
        rig.Shell.FocusEditorGroupCommand.Execute("2");
        await rig.Shell.SaveCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(Groups(rig), Has.Count.EqualTo(2));
            Assert.That(rig.Dock.GroupIdOf(b), Is.Not.EqualTo("DocumentDock"));
            Assert.That(b.IsDirty, Is.False, "Save found the active document in the second group");
        });
        rig.Mock<IFileService>().Verify(f => f.WriteFileAsync(b.FilePath!, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [AvaloniaTest]
    public async Task TheLayoutCommands_Arrange_AndSingleBringsEverythingBack()
    {
        using var rig = new MainWindowRig();
        var files = new List<CodeEditorDocumentViewModel>();
        foreach (var name in new[] { "a.bas", "b.bas", "c.bas", "d.bas" }) files.Add(await OpenAsync(rig, name));

        rig.Shell.GridLayoutCommand.Execute(null);
        var grid = Groups(rig).Count;
        rig.Shell.SingleEditorLayoutCommand.Execute(null);
        var single = Groups(rig).Count;
        rig.Shell.TwoColumnsLayoutCommand.Execute(null);
        var two = Groups(rig).Count;

        Assert.Multiple(() =>
        {
            Assert.That(grid, Is.EqualTo(4));
            Assert.That(single, Is.EqualTo(1));
            Assert.That(two, Is.EqualTo(2));
            Assert.That(rig.OpenTabs, Is.EquivalentTo(files), "no file was closed or reopened");
        });
    }

    [AvaloniaTest]
    public async Task SplitEditor_ShowsTheSameFileTwice_AndAgainClosesTheSplit()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");

        rig.Shell.SplitEditorRightCommand.Execute(null);
        var right = (a.IsSplitView, a.SplitOrientation);
        rig.Shell.SplitEditorDownCommand.Execute(null);
        var down = (a.IsSplitView, a.SplitOrientation);
        rig.Shell.SplitEditorDownCommand.Execute(null);

        Assert.Multiple(() =>
        {
            Assert.That(right, Is.EqualTo((true, SplitOrientation.Vertical)), "side by side");
            Assert.That(down, Is.EqualTo((true, SplitOrientation.Horizontal)), "one above the other");
            Assert.That(a.IsSplitView, Is.False, "the same command again closes it");
            Assert.That(Groups(rig), Has.Count.EqualTo(1), "a split is not a group");
        });
    }

    /// <summary>⚠ Session restore must bring the groups back, not only the files (plan Task 5.2).</summary>
    [AvaloniaTest]
    public async Task ASessionRestore_PutsEachFileBackInItsGroup()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        var b = await OpenAsync(rig, "b.bas");
        await OpenAsync(rig, "c.bas");
        rig.Shell.MoveEditorToBelowGroupCommand.Execute(null); // c goes below
        rig.Dock.ActivateDocument(b);
        rig.Shell.MoveEditorToRightGroupCommand.Execute(null); // b goes right
        var before = new[] { "a.bas", "b.bas", "c.bas" }.ToDictionary(n => n, n => rig.Dock.GroupIdOf(rig.OpenTabs.Single(d => d.FilePath!.EndsWith(n))));

        var state = (WorkspaceStateModel)typeof(MainWindowViewModel)
            .GetMethod("CaptureWorkspaceState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(rig.Shell, null)!;
        await (Task)typeof(MainWindowViewModel)
            .GetMethod("ApplyLayoutAndDocumentsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(rig.Shell, new object?[] { state.DockLayout, state.OpenDocuments, state.ActiveDocumentPath })!;

        var after = new[] { "a.bas", "b.bas", "c.bas" }.ToDictionary(n => n, n => rig.Dock.GroupIdOf(rig.OpenTabs.Single(d => d.FilePath!.EndsWith(n))));
        Assert.Multiple(() =>
        {
            Assert.That(Groups(rig), Has.Count.EqualTo(3));
            Assert.That(after, Is.EqualTo(before));
            Assert.That(before.Values.Distinct().Count(), Is.EqualTo(3), "three groups to begin with");
            Assert.That(after["a.bas"], Is.EqualTo("DocumentDock"));
        });
        _ = a;
    }
}
