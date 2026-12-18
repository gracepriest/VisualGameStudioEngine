using System.Collections.Generic;
using System.Linq;
using Dock.Model.Controls;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Events;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Editor groups (plan Phase 5, Task 5.2): the factory answers from the whole tree, not from one cached document dock.
/// A tab dragged into a second group was invisible to Save All, session restore and "the active document".
/// </summary>
[TestFixture]
public class EditorGroupsTests
{
    private DockFactory _factory = null!;
    private IDock _main = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new DockFactory();
        _factory.InitLayout(_factory.CreateLayout());
        _main = Groups().Single();
    }

    private static CodeEditorDocumentViewModel NewFile(string name) =>
        new(new Mock<IFileService>().Object, new Mock<IEventAggregator>().Object) { FilePath = "/proj/" + name };

    private CodeEditorDocumentViewModel Open(string name)
    {
        var vm = NewFile(name);
        _factory.AddDocument(vm);
        return vm;
    }

    private static CodeEditorDocument TabOf(IDockable node, CodeEditorDocumentViewModel vm) =>
        All(node).OfType<CodeEditorDocument>().Single(d => d.ViewModel == vm);

    private static IEnumerable<IDockable> All(IDockable node) =>
        node is IDock { VisibleDockables: { } children } ? children.SelectMany(All).Prepend(node) : new[] { node };

    private List<IDocumentDock> Groups() => All(_factory.RootDock!).OfType<IDocumentDock>().ToList();

    /// <summary>What Dock itself does when a tab is dropped on a group's edge: a new group, the tab moved in, then the split.</summary>
    private IDock DragToNewGroup(CodeEditorDocumentViewModel vm, DockOperation side)
    {
        var tab = TabOf(_factory.RootDock!, vm);
        var from = (IDock)tab.Owner!;
        var group = _factory.CreateDocumentDock();
        group.VisibleDockables = _factory.CreateList<IDockable>();
        _factory.MoveDockable(from, group, tab, null);
        _factory.SplitToDock(from, group, side);
        _factory.SetActiveDockable(tab);
        _factory.SetFocusedDockable(group, tab);
        return group;
    }

    [Test]
    public void ATabInASecondGroup_IsFound_BySaveAll_ActiveDocument_AndActivate()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        DragToNewGroup(b, DockOperation.Right);

        Assert.Multiple(() =>
        {
            Assert.That(_factory.GetAllDocuments(), Is.EquivalentTo(new[] { a, b }), "Save All sees both");
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(b), "the group last focused is the active one");
        });

        _factory.ActivateDocument(a);
        Assert.That(_factory.GetActiveDocument(), Is.SameAs(a));
        _factory.ActivateDocument(b);
        Assert.That(_factory.GetActiveDocument(), Is.SameAs(b), "a tab in the second group can be activated");
    }

    [Test]
    public void ANewFile_OpensInTheLastFocusedGroup()
    {
        Open("a.bas");
        var b = Open("b.bas");
        var right = DragToNewGroup(b, DockOperation.Right);

        var c = Open("c.bas");

        Assert.Multiple(() =>
        {
            Assert.That(TabOf(_factory.RootDock!, c).Owner, Is.SameAs(right));
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(c));
        });
    }

    [Test]
    public void CloseActiveDocument_ClosesTheActiveGroupsTab()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        DragToNewGroup(b, DockOperation.Bottom);

        _factory.CloseActiveDocument();

        Assert.That(_factory.GetAllDocuments(), Is.EqualTo(new[] { a }));
    }

    [Test]
    public void ClosingTheLastTabOfAnExtraGroup_ClosesTheGroup()
    {
        Open("a.bas");
        var b = Open("b.bas");
        DragToNewGroup(b, DockOperation.Right);

        _factory.CloseDockable(TabOf(_factory.RootDock!, b));

        Assert.That(Groups(), Is.EqualTo(new[] { _main }));
    }

    /// <summary>
    /// Review finding: with every file floated out, the floating group must not inherit the main group's id. A floating
    /// window can close, and the main window must keep its editor area (the panel is put back beside it).
    /// </summary>
    [Avalonia.Headless.NUnit.AvaloniaTest] // a floating window is a real Window
    public void FloatingEveryFile_LeavesTheMainGroupInTheMainWindow()
    {
        var a = Open("a.bas");
        _factory.FloatDockable(TabOf(_factory.RootDock!, a));
        var floating = _factory.DocumentGroups().Single(g => g != _main);

        _factory.TidyGroups();

        Assert.Multiple(() =>
        {
            Assert.That(Groups(), Does.Contain(_main), "the main window keeps its (empty) editor area");
            Assert.That(_main.Id, Is.EqualTo("DocumentDock"));
            Assert.That(floating.Id, Is.Not.EqualTo("DocumentDock"));
            Assert.That(_factory.GetAllDocuments(), Is.EqualTo(new[] { a }), "the floated file is still an open document");
            Assert.That(() => _factory.TogglePanel(), Throws.Nothing);
            Assert.That(() => _factory.TogglePanel(), Throws.Nothing);
        });
    }

    /// <summary>One group always remains, and it carries the id code and saved layouts rely on (spec §5.6).</summary>
    [Test]
    public void EmptyingTheMainGroup_LeavesTheOtherOne_WithTheMainGroupsId()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        var right = DragToNewGroup(b, DockOperation.Right);

        _factory.CloseDockable(TabOf(_factory.RootDock!, a));
        foreach (var start in All(_main).OfType<WelcomeDocument>().ToList()) _factory.CloseDockable(start);

        var groups = Groups();
        Assert.Multiple(() =>
        {
            Assert.That(groups, Is.EqualTo(new[] { right }));
            Assert.That(right.Id, Is.EqualTo("DocumentDock"));
            Assert.That(right.IsCollapsable, Is.False, "the last group never closes");
            Assert.That(_factory.GetAllDocuments(), Is.EqualTo(new[] { b }));
        });

        _factory.CloseDockable(TabOf(_factory.RootDock!, b));
        var c = Open("c.bas");
        Assert.Multiple(() =>
        {
            Assert.That(Groups(), Is.EqualTo(new[] { right }), "closing its last tab leaves it in place");
            Assert.That(TabOf(_factory.RootDock!, c).Owner, Is.SameAs(right));
        });
    }

    [Test]
    public void EveryGroup_HasItsOwnId()
    {
        Open("a.bas");
        var b = Open("b.bas");
        var c = Open("c.bas");
        DragToNewGroup(b, DockOperation.Right);
        DragToNewGroup(c, DockOperation.Bottom);

        var ids = Groups().Select(g => g.Id).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(ids, Has.Count.EqualTo(3));
            Assert.That(ids, Is.Unique);
            Assert.That(ids, Has.All.Not.Empty);
            Assert.That(ids.Count(id => id == "DocumentDock"), Is.EqualTo(1));
        });
    }

    /// <summary>Session restore needs to know where each file was and to put it back there (plan Task 5.2 ⚠).</summary>
    [Test]
    public void TheGroups_SurviveASaveAndRestore()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        var c = Open("c.bas");
        var right = DragToNewGroup(b, DockOperation.Right);
        _factory.ActivateDocument(c);
        var saved = _factory.SerializeCurrentLayout()!;
        var where = new[] { a, b, c }.ToDictionary(vm => vm.FilePath!, vm => _factory.GroupIdOf(vm));

        Assert.That(where[b.FilePath!], Is.EqualTo(right.Id));

        var other = new DockFactory();
        other.InitLayout(other.CreateLayout());
        other.TryApplyLayout(saved);
        var copies = new[] { a, b, c }.Select(vm => NewFile(System.IO.Path.GetFileName(vm.FilePath!))).ToList();
        foreach (var copy in copies)
        {
            other.FocusGroup(where[copy.FilePath!]);
            other.AddDocument(copy);
        }
        other.TidyGroups();

        Assert.Multiple(() =>
        {
            Assert.That(copies.Select(other.GroupIdOf), Is.EqualTo(new[] { "DocumentDock", right.Id, "DocumentDock" }));
            Assert.That(All(other.RootDock!).OfType<IDocumentDock>().Count(), Is.EqualTo(2));
        });
    }

    // ── Move and split (plan Task 5.3) ──────────────────────────────────────────────────────────────────────────────

    private static IDock? Parent(IDockable node, IDockable child) =>
        node is IDock { VisibleDockables: { } children } dock
            ? children.Contains(child) ? dock : children.Select(c => Parent(c, child)).FirstOrDefault(p => p != null)
            : null;

    [TestCase(DockOperation.Right, Orientation.Horizontal)]
    [TestCase(DockOperation.Bottom, Orientation.Vertical)]
    public void MoveToANewGroup_PutsTheFileInAGroupOfItsOwn_OnThatSide(DockOperation side, Orientation split)
    {
        var a = Open("a.bas");
        var b = Open("b.bas");

        Assert.That(_factory.MoveToNewGroup(b, side), Is.True);

        var groups = Groups();
        var newGroup = groups.Single(g => g != _main);
        var parent = (IProportionalDock)Parent(_factory.RootDock!, newGroup)!;
        Assert.Multiple(() =>
        {
            Assert.That(newGroup.VisibleDockables!.OfType<CodeEditorDocument>().Select(d => d.ViewModel), Is.EqualTo(new[] { b }));
            Assert.That(parent.Orientation, Is.EqualTo(split));
            Assert.That(parent.VisibleDockables!.IndexOf(newGroup), Is.GreaterThan(parent.VisibleDockables.IndexOf(_main)), "after the old group");
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(b));
            Assert.That(_factory.GetAllDocuments(), Is.EquivalentTo(new[] { a, b }));
        });
    }

    [Test]
    public void TheOnlyTabInAGroup_IsNotMoved()
    {
        foreach (var start in All(_main).OfType<WelcomeDocument>().ToList()) _factory.CloseDockable(start);
        var a = Open("a.bas");

        Assert.Multiple(() =>
        {
            Assert.That(_factory.MoveToNewGroup(a, DockOperation.Right), Is.False);
            Assert.That(Groups(), Is.EqualTo(new[] { _main }));
        });
    }

    [Test]
    public void SingleLayout_PutsEveryFileBackInOneGroup_KeepingTheActiveOne()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        var c = Open("c.bas");
        _factory.MoveToNewGroup(b, DockOperation.Right);
        _factory.MoveToNewGroup(c, DockOperation.Bottom);

        _factory.ArrangeEditorGroups(EditorGroupLayout.Single);

        Assert.Multiple(() =>
        {
            Assert.That(Groups(), Has.Count.EqualTo(1));
            Assert.That(Groups()[0].Id, Is.EqualTo("DocumentDock"));
            Assert.That(_factory.GetAllDocuments(), Is.EquivalentTo(new[] { a, b, c }));
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(c));
        });
    }

    [Test]
    public void TwoColumns_PutsTheActiveFileInASecondColumn()
    {
        Open("a.bas");
        Open("b.bas");
        var c = Open("c.bas");

        _factory.ArrangeEditorGroups(EditorGroupLayout.TwoColumns);

        var groups = Groups();
        Assert.Multiple(() =>
        {
            Assert.That(groups, Has.Count.EqualTo(2));
            Assert.That(((IProportionalDock)Parent(_factory.RootDock!, groups[1])!).Orientation, Is.EqualTo(Orientation.Horizontal));
            Assert.That(groups[1].VisibleDockables!.OfType<CodeEditorDocument>().Single().ViewModel, Is.SameAs(c));
        });
    }

    /// <summary>A grid of four groups, filled from the open files; there are never empty groups to fill it with.</summary>
    [TestCase(4, 4)]
    [TestCase(2, 2)]
    public void Grid_SpreadsTheFiles_OverUpToFourGroups(int files, int groups)
    {
        foreach (var start in All(_main).OfType<WelcomeDocument>().ToList()) _factory.CloseDockable(start);
        var open = Enumerable.Range(1, files).Select(i => Open($"f{i}.bas")).ToList();

        _factory.ArrangeEditorGroups(EditorGroupLayout.Grid);

        var made = Groups();
        Assert.Multiple(() =>
        {
            Assert.That(made, Has.Count.EqualTo(groups));
            Assert.That(made.Select(g => g.VisibleDockables!.Count), Has.All.EqualTo(1));
            Assert.That(_factory.GetAllDocuments(), Is.EquivalentTo(open));
            Assert.That(made.Count(g => g.Id == "DocumentDock"), Is.EqualTo(1));
        });
    }

    [Test]
    public void FocusGroup_ByNumber_MakesThatGroupActive()
    {
        var a = Open("a.bas");
        var b = Open("b.bas");
        _factory.MoveToNewGroup(b, DockOperation.Right);

        Assert.Multiple(() =>
        {
            Assert.That(_factory.FocusGroupAt(0), Is.True);
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(a));
            Assert.That(_factory.FocusGroupAt(1), Is.True);
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(b));
            Assert.That(_factory.FocusGroupAt(2), Is.False, "there is no third group");
            Assert.That(_factory.GetActiveDocument(), Is.SameAs(b));
        });
    }

    /// <summary>A saved group whose files are all gone is not brought back empty.</summary>
    [Test]
    public void ARestoredGroupWithNoFiles_Closes()
    {
        Open("a.bas");
        var b = Open("b.bas");
        DragToNewGroup(b, DockOperation.Right);
        var saved = _factory.SerializeCurrentLayout()!;

        var other = new DockFactory();
        other.InitLayout(other.CreateLayout());
        other.TryApplyLayout(saved);
        other.AddDocument(NewFile("a.bas")); // b.bas no longer exists
        other.TidyGroups();

        Assert.That(All(other.RootDock!).OfType<IDocumentDock>().Select(g => g.Id), Is.EqualTo(new[] { "DocumentDock" }));
    }
}
