using System.Linq;
using System.Text;
using Dock.Model.Controls;
using Dock.Model.Core;
using NUnit.Framework;
using VisualGameStudio.Shell.Dock;

namespace VisualGameStudio.Tests.Shell;

/// <summary>Where each style puts the tools (plan Phase 4, Task 4.2).</summary>
[TestFixture]
public class LayoutPresetTests
{
    /// <summary>
    /// Today's tree, captured from the code BEFORE presets existed. Modern's preset must rebuild it exactly: a saved
    /// Modern layout, the reopen helpers and every "which dock is this" lookup lean on its shape.
    /// </summary>
    private const string ModernTreeBeforePresets =
        "RootDock Root active=\n" +
        "  ProportionalDock  Horizontal\n" +
        "    ProportionalDock LeftDock p=0.2 Vertical\n" +
        "      ToolDock LeftTools Left active=SolutionExplorer\n" +
        "        SolutionExplorerTool SolutionExplorer\n" +
        "        GitChangesTool GitChanges\n" +
        "        GitBranchesTool GitBranches\n" +
        "        GitStashTool GitStash\n" +
        "        GitBlameTool GitBlame\n" +
        "        TimelineTool Timeline\n" +
        "        DocumentOutlineTool DocumentOutline\n" +
        "        BookmarksTool Bookmarks\n" +
        "        ExtensionsTool Extensions\n" +
        "    ProportionalDockSplitter \n" +
        "    ProportionalDock MainArea Vertical\n" +
        "      DocumentDock DocumentDock p=0.6 active=Welcome\n" +
        "        WelcomeDocument Welcome\n" +
        "      ProportionalDockSplitter \n" +
        "      ProportionalDock BottomDock p=0.35 Horizontal\n" +
        "        ToolDock BottomLeftTools p=0.5 Bottom active=Output\n" +
        "          OutputTool Output\n" +
        "          ErrorListTool ErrorList\n" +
        "          ProblemsTool Problems\n" +
        "          TerminalTool Terminal\n" +
        "          FindInFilesTool FindInFiles\n" +
        "          CallHierarchyTool CallHierarchy\n";

    [Test]
    public void ModernsDefaultTree_IsTodaysTree()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Assert.That(Describe(root), Is.EqualTo(ModernTreeBeforePresets));
    }

    private const string Workbench6Tree =
        "RootDock Root active=\n" +
        "  ProportionalDock  Horizontal\n" +
        "    ProportionalDock LeftDock p=0.2 Vertical\n" +
        "      ToolDock LeftTools Left active=SolutionExplorer\n" +
        "        SolutionExplorerTool SolutionExplorer\n" +
        "        FindInFilesTool FindInFiles\n" +
        "        GitChangesTool GitChanges\n" +
        "        BreakpointsTool Breakpoints\n" +
        "        ExtensionsTool Extensions\n" +
        "    ProportionalDockSplitter \n" +
        "    ProportionalDock MainArea Vertical\n" +
        "      DocumentDock DocumentDock p=0.6 active=Welcome\n" +
        "        WelcomeDocument Welcome\n" +
        "      ProportionalDockSplitter \n" +
        "      ProportionalDock BottomDock p=0.35 Horizontal\n" +
        "        ToolDock BottomLeftTools p=0.5 Bottom active=Output\n" +
        "          OutputTool Output\n" +
        "          ErrorListTool ErrorList\n" +
        "          ProblemsTool Problems\n" +
        "          TerminalTool Terminal\n" +
        "          CallHierarchyTool CallHierarchy\n";

    /// <summary>The Workspace window: Files, Search, Git, Debug and Add-ins at the left (spec §3, the mockup).</summary>
    [Test]
    public void Workbench6_PutsTheWorkspaceTabsAtTheLeft()
    {
        var factory = new DockFactory { Preset = LayoutPreset.Workbench6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Assert.That(Describe(root), Is.EqualTo(Workbench6Tree));
    }

    private const string VisualBasic6Tree =
        "RootDock Root active=\n" +
        "  ProportionalDock  Horizontal\n" +
        "    ProportionalDock LeftDock p=0.2 Vertical\n" +
        "      ToolDock LeftTools Left active=Toolbox\n" +
        "        ToolboxTool Toolbox\n" +
        "    ProportionalDockSplitter \n" +
        "    ProportionalDock MainArea Vertical\n" +
        "      DocumentDock DocumentDock p=0.6 active=Welcome\n" +
        "        WelcomeDocument Welcome\n" +
        "      ProportionalDockSplitter \n" +
        "      ProportionalDock BottomDock p=0.35 Horizontal\n" +
        "        ToolDock BottomLeftTools p=0.5 Bottom active=Output\n" +
        "          OutputTool Output\n" +
        "          ErrorListTool ErrorList\n" +
        "          ProblemsTool Problems\n" +
        "          TerminalTool Terminal\n" +
        "          FindInFilesTool FindInFiles\n" +
        "          CallHierarchyTool CallHierarchy\n" +
        "    ProportionalDockSplitter \n" +
        "    ProportionalDock RightDock p=0.2 Vertical\n" +
        "      ToolDock RightTopTools p=0.4 Right active=SolutionExplorer\n" +
        "        SolutionExplorerTool SolutionExplorer\n" +
        "      ProportionalDockSplitter \n" +
        "      ToolDock RightBottomTools Right active=Properties\n" +
        "        PropertiesTool Properties\n";

    /// <summary>The Toolbox at the left, the Project window above Properties at the right, output at the bottom (spec §3).</summary>
    [Test]
    public void VisualBasic6_PutsTheToolboxLeft_AndProjectAboveProperties_Right()
    {
        var factory = new DockFactory { Preset = LayoutPreset.VisualBasic6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Assert.That(Describe(root), Is.EqualTo(VisualBasic6Tree));
    }

    /// <summary>Workbench 6 and Visual Basic 6 have no activity bar; the Classic finish keeps Modern's arrangement and bar.</summary>
    [Test]
    public void EachStyle_HasItsPreset_AndOnlyModernsArrangementHasTheActivityBar()
    {
        Assert.Multiple(() =>
        {
            Assert.That(LayoutPreset.Modern.HasActivityBar);
            Assert.That(LayoutPreset.Workbench6.HasActivityBar, Is.False);
            Assert.That(LayoutPreset.VisualBasic6.HasActivityBar, Is.False);
            Assert.That(LayoutPreset.For(VisualGameStudio.Shell.IdeStyle.Modern), Is.SameAs(LayoutPreset.Modern));
            Assert.That(LayoutPreset.For(VisualGameStudio.Shell.IdeStyle.Workbench6), Is.SameAs(LayoutPreset.Workbench6));
            Assert.That(LayoutPreset.For(VisualGameStudio.Shell.IdeStyle.VisualBasic6), Is.SameAs(LayoutPreset.VisualBasic6));
            Assert.That(LayoutPreset.For(VisualGameStudio.Shell.IdeStyle.Classic), Is.SameAs(LayoutPreset.Modern));
        });
    }

    private static readonly LayoutPreset[] Presets = { LayoutPreset.Modern, LayoutPreset.Workbench6, LayoutPreset.VisualBasic6 };

    /// <summary>A layout saved with the right-hand column comes back with it.</summary>
    [Test]
    public void TheRightHandColumn_SurvivesASaveAndARestore()
    {
        var factory = new DockFactory { Preset = LayoutPreset.VisualBasic6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var saved = new DockLayoutSerializer().Capture(root);

        Assert.That(saved, Is.Not.Null);
        var restored = new DockFactory { Preset = LayoutPreset.VisualBasic6 }.TryApplyLayout(saved!);

        Assert.That(restored, Is.Not.Null);
        // The serializer keeps the tree, not every attribute (alignment and the active child come back differently in
        // every region, the left one included) and no documents: compare which dock holds which tools.
        static string Shape(string tree) => System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(tree, @"(?m)^\s*WelcomeDocument.*\n", ""), @"(?m)^(\s*\S+ \S*).*$", "$1");
        Assert.That(Shape(Describe(restored!)), Is.EqualTo(Shape(VisualBasic6Tree)));
    }

    [TestCaseSource(nameof(Presets))]
    public void EveryTool_HasAHome_AndGoesBackThereWhenReopened(LayoutPreset preset)
    {
        var factory = new DockFactory { Preset = preset };
        var root = factory.CreateLayout();
        factory.InitLayout(root);

        var wrong = new System.Collections.Generic.List<string>();
        foreach (var id in factory.GetToolFactoryMap().Keys)
        {
            var home = preset.HomeOf(id);
            if (home == null) { wrong.Add($"{id}: no home"); continue; }

            if (FindWithParent(root, id) is { } open) factory.CloseDockable(open.Tool);
            factory.ActivateTool(id);
            var reopened = FindWithParent(factory.RootDock!, id);
            if (reopened?.Parent.Id != home) wrong.Add($"{id}: reopened in {reopened?.Parent.Id ?? "nowhere"}, home is {home}");
        }
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>Breakpoints is the Workspace's Debug tab in Workbench 6: the end of a debug session must not close it.</summary>
    [Test]
    public void TheEndOfADebugSession_LeavesTheWorkspaceAlone()
    {
        var factory = new DockFactory { Preset = LayoutPreset.Workbench6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        factory.ActivateTool("Variables");

        factory.CloseDebugPanels();

        Assert.Multiple(() =>
        {
            Assert.That(FindWithParent(root, "Breakpoints")?.Parent.Id, Is.EqualTo("LeftTools"));
            Assert.That(FindWithParent(factory.RootDock!, "Variables"), Is.Null);
        });
    }

    /// <summary>Switching arrangement moves the open tabs, the same instances, into the new one (spec §5.5).</summary>
    [Test]
    public void ChangingThePreset_MovesTheOpenTabs_IntoTheNewArrangement()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var first = new CodeEditorDocument { Id = "a.bas", Title = "a.bas" };
        var second = new CodeEditorDocument { Id = "b.bas", Title = "b.bas" };
        var docs = (IDock)FindWithParent(root, "DocumentDock")!.Value.Tool;
        factory.AddDockable(docs, first);
        factory.AddDockable(docs, second);
        factory.SetActiveDockable(first);

        factory.Preset = LayoutPreset.Workbench6;
        var after = factory.ArrangeKeepingDocuments(saved: null);

        var newDocs = (IDock)FindWithParent(after, "DocumentDock")!.Value.Tool;
        Assert.Multiple(() =>
        {
            Assert.That(newDocs.VisibleDockables!.OfType<CodeEditorDocument>(), Is.EqualTo(new[] { first, second }));
            Assert.That(newDocs.ActiveDockable, Is.SameAs(first));
            Assert.That(FindWithParent(after, "FindInFiles")?.Parent.Id, Is.EqualTo("LeftTools"));
        });
    }

    private static (IDockable Tool, IDock Parent)? FindWithParent(IDockable node, string id, IDock? parent = null)
    {
        if (node.Id == id && parent != null) return (node, parent);
        if (node is IDock { VisibleDockables: { } children } dock)
            foreach (var c in children)
                if (FindWithParent(c, id, dock) is { } hit) return hit;
        return null;
    }

    /// <summary>One line per dockable: type, id, and what decides where it sits and what shows.</summary>
    internal static string Describe(IDockable root)
    {
        var sb = new StringBuilder();
        void Walk(IDockable d, int depth)
        {
            sb.Append(new string(' ', depth * 2)).Append(d.GetType().Name).Append(' ').Append(d.Id ?? "-");
            if (d is IDock dock)
            {
                if (!double.IsNaN(dock.Proportion)) sb.Append(" p=").Append(dock.Proportion);
                if (dock is IProportionalDock pd) sb.Append(' ').Append(pd.Orientation);
                if (dock is IToolDock td) sb.Append(' ').Append(td.Alignment);
                if (dock.ActiveDockable != null) sb.Append(" active=").Append(dock.ActiveDockable.Id);
            }
            sb.Append('\n');
            if (d is IDock { VisibleDockables: { } children })
                foreach (var c in children) Walk(c, depth + 1);
        }
        Walk(root, 0);
        return sb.ToString();
    }
}
