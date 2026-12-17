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
