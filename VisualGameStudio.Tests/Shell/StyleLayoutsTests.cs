using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Dock;
using IDock = Dock.Model.Core.IDock;
using IDockable = Dock.Model.Core.IDockable;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Each style remembers its own arrangement per project (spec §5.5). <c>DockLayout</c> stays Modern's, so a build
/// from before styles reads the file as it always did, and there is no schema bump (a bump discards everything).
/// </summary>
[TestFixture]
public class StyleLayoutsTests
{
    private static DockNode Node(string id) => new() { Id = id };

    [Test]
    public void AFileFromBeforeStyles_IsModernsLayout()
    {
        var layouts = new StyleLayouts();
        layouts.Load(new WorkspaceStateModel { DockLayout = Node("old") });

        Assert.Multiple(() =>
        {
            Assert.That(layouts.For(IdeStyle.Modern)?.Id, Is.EqualTo("old"));
            Assert.That(layouts.For(IdeStyle.Workbench6), Is.Null, "Workbench 6 starts from its own default");
        });
    }

    [Test]
    public void EachStyle_KeepsItsOwnLayout_AndDockLayoutStaysModerns()
    {
        var layouts = new StyleLayouts();
        layouts.Remember(IdeStyle.Modern, Node("m"));
        layouts.Remember(IdeStyle.Workbench6, Node("w"));

        var state = new WorkspaceStateModel();
        layouts.WriteTo(state);
        var reread = new StyleLayouts();
        reread.Load(state);

        Assert.Multiple(() =>
        {
            Assert.That(state.DockLayout?.Id, Is.EqualTo("m"));
            Assert.That(reread.For(IdeStyle.Modern)?.Id, Is.EqualTo("m"));
            Assert.That(reread.For(IdeStyle.Workbench6)?.Id, Is.EqualTo("w"));
        });
    }

    [Test]
    public void Loading_ForgetsTheLastProjectsLayouts()
    {
        var layouts = new StyleLayouts();
        layouts.Remember(IdeStyle.Workbench6, Node("other project"));
        layouts.Load(null);
        Assert.That(layouts.For(IdeStyle.Workbench6), Is.Null);
    }

    /// <summary>
    /// The plan's gate: switch ten times with edited files and a floating panel open. The tabs stay the same instances
    /// (so unsaved text survives), each style comes back to the arrangement it was left in, and every tool is still
    /// reachable.
    /// </summary>
    [Avalonia.Headless.NUnit.AvaloniaTest]
    public void SwitchingTenTimes_KeepsTheTabs_AndEachStylesArrangement()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var a = new CodeEditorDocument { Id = "a.bas", Title = "a.bas" };
        var b = new CodeEditorDocument { Id = "b.bas", Title = "b.bas" };
        var docs = (IDock)factory.FindDockable(root, d => d.Id == "DocumentDock")!;
        factory.AddDockable(docs, a);
        factory.AddDockable(docs, b);
        factory.SetActiveDockable(b);
        factory.FloatDockable(factory.FindDockable(root, d => d.Id == "Terminal")!);
        Assert.That(factory.RootDock!.Windows, Is.Not.Empty, "the fixture has a floating panel");

        // The user's Modern arrangement: Terminal floated out, so it is not where Modern's default puts it.
        var layouts = new StyleLayouts();
        var modernAsLeft = Placement(factory.RootDock!);
        string? wb6AsLeft = null;
        for (var i = 0; i < 10; i++)
        {
            var to = i % 2 == 0 ? IdeStyle.Workbench6 : IdeStyle.Modern;
            var from = to == IdeStyle.Modern ? IdeStyle.Workbench6 : IdeStyle.Modern;
            var after = layouts.SwitchTo(factory, from, to);

            var tabs = ((IDock)factory.FindDockable(after, d => d.Id == "DocumentDock")!).VisibleDockables!;
            Assert.That(tabs, Is.EqualTo(new IDockable[] { tabs[0], a, b }), $"switch {i + 1}: the same tabs");
            Assert.That(tabs[0], Is.InstanceOf<WelcomeDocument>(), $"switch {i + 1}: the Start Page was open, so it stays");
            Assert.That(factory.Preset, Is.SameAs(LayoutPreset.For(to)));

            var shape = Placement(after);
            if (to == IdeStyle.Workbench6) Assert.That(shape, Is.EqualTo(wb6AsLeft ??= shape), $"switch {i + 1}: Workbench 6 as left");
            else Assert.That(shape, Is.EqualTo(modernAsLeft), $"switch {i + 1}: Modern as left");
        }

        foreach (var id in factory.GetToolFactoryMap().Keys)
        {
            factory.ActivateTool(id);
            Assert.That(factory.FindDockable(factory.RootDock!, d => d.Id == id), Is.Not.Null, $"{id} still opens");
        }
    }
    /// <summary>
    /// Where everything is, in what order — not which split Dock marks active, nor a tool dock's Alignment, which the
    /// saved-layout format has never kept (DockNode has no field for it; Modern's per-project restore loses it too).
    /// </summary>
    private static string Placement(IDockable root) => System.Text.RegularExpressions.Regex.Replace(
        LayoutPresetTests.Describe(root), @" active=\S*| (Left|Right|Top|Bottom|Unset)(?=\s)", "");

    /// <summary>A remembered arrangement that no longer rebuilds (a tool removed in a later build, a hand-edited file)
    /// gives the style's default, with the tabs in it.</summary>
    [Test]
    public void ARememberedLayoutThatDoesNotRebuild_GivesTheDefault_WithTheTabs()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var a = new CodeEditorDocument { Id = "a.bas", Title = "a.bas" };
        factory.AddDockable((IDock)factory.FindDockable(root, d => d.Id == "DocumentDock")!, a);
        var layouts = new StyleLayouts();
        layouts.Remember(IdeStyle.Workbench6, new DockNode { Kind = DockNodeKind.Tool, Id = "NoSuchTool" });

        var after = layouts.SwitchTo(factory, IdeStyle.Modern, IdeStyle.Workbench6);

        Assert.Multiple(() =>
        {
            Assert.That(factory.FindDockable(after, d => ReferenceEquals(d, a)), Is.Not.Null);
            Assert.That(LayoutPresetTests.Describe(after), Does.Contain("FindInFilesTool FindInFiles"));
        });
    }

    [Test]
    public void AClosedStartPage_StaysClosed_AcrossASwitch()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        factory.RemoveDockable(factory.FindDockable(root, d => d.Id == "Welcome")!, collapse: false);

        var after = new StyleLayouts().SwitchTo(factory, IdeStyle.Modern, IdeStyle.Workbench6);

        Assert.That(factory.FindDockable(after, d => d.Id == "Welcome"), Is.Null);
    }

    /// <summary>Through the real store: the file a build from before styles wrote, and the new field round-tripping.</summary>
    [Test]
    public void TheStore_ReadsAnOldFile_AndKeepsLayoutsByStyle()
    {
        var root = Path.Combine(Path.GetTempPath(), $"StyleLayouts_{System.Guid.NewGuid()}");
        var project = Path.Combine(root, "proj");
        Directory.CreateDirectory(project);
        try
        {
            var store = new WorkspaceStateStore(Path.Combine(root, "store"));
            var dir = store.GetWorkspaceDirectory(project);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "state.json"),
                "{ \"version\": 1, \"dockLayout\": { \"id\": \"old\" }, \"openDocuments\": [] }");

            var old = store.Load(project);
            Assert.That(old?.DockLayout?.Id, Is.EqualTo("old"), "an old file still loads");

            old!.LayoutsByStyle = new Dictionary<string, DockNode> { ["workbench6"] = Node("w") };
            store.Save(project, old);
            Assert.That(store.Load(project)?.LayoutsByStyle?["workbench6"].Id, Is.EqualTo("w"));
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* best effort */ }
        }
    }
}
