using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Views.Controls;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Workbench 6's Workspace window (plan Task 4.4): icon tabs along its bottom — Files, Search, Git, Debug, Add-ins —
/// the chosen one also named, as in the mockup. Five named tabs do not fit a side bar's width.
/// </summary>
[TestFixture]
public class WorkspaceTabsTests
{
    private static ToolTabStrip Strip(Window window, string dockId) => window.GetVisualDescendants().OfType<ToolControl>()
        .Single(c => (c.DataContext as global::Dock.Model.Core.IDockable)?.Id == dockId)
        .GetVisualDescendants().OfType<ToolTabStrip>().Single();

    private static ContentPresenter Part(ToolTabStripItem tab, string name) =>
        tab.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == name);

    private static bool HasIcon(ToolTabStripItem tab) =>
        Part(tab, "PART_IconPresenter").GetVisualDescendants().OfType<ToolTabIcon>().Any(i => i.Source != null && i.IsEffectivelyVisible);

    private static bool ShowsName(ToolTabStripItem tab) => Part(tab, "PART_HeaderPresenter").IsEffectivelyVisible;

    [AvaloniaTest]
    public void TheWorkspaceTabs_AreIcons_TheChosenOneNamed_AndAllFit()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        window.Width = 1280;
        window.Height = 800;
        rig.Look("Light", IdeStyle.Workbench6);
        FramePixels.Capture(window);

        var strip = Strip(window, "LeftTools");
        var tabs = strip.GetVisualDescendants().OfType<ToolTabStripItem>().ToList();
        var bottom = Strip(window, "BottomLeftTools").GetVisualDescendants().OfType<ToolTabStripItem>().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(tabs, Has.Count.EqualTo(5));
            Assert.That(tabs.Where(t => !HasIcon(t)).Select(t => t.Content), Is.Empty, "every Workspace tab has its icon");
            Assert.That(tabs.Where(ShowsName).Select(t => t.IsSelected), Is.EqualTo(new[] { true }), "only the chosen tab is named");
            Assert.That(tabs.Max(t => t.TranslatePoint(new Avalonia.Point(t.Bounds.Width, 0), strip)!.Value.X),
                Is.LessThanOrEqualTo(strip.Bounds.Width), "all five fit");
            Assert.That(bottom.Where(HasIcon), Is.Empty, "the output tabs stay text");
            Assert.That(bottom.All(ShowsName), "the output tabs stay text");
        });

        rig.Look("Light", IdeStyle.Modern);
        FramePixels.Capture(window);
        var modernTabs = Strip(window, "LeftTools").GetVisualDescendants().OfType<ToolTabStripItem>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(modernTabs.Where(HasIcon), Is.Empty, "Modern's side bar is unchanged");
            Assert.That(modernTabs.All(ShowsName), "Modern's side bar is unchanged");
        });
    }
}
