using System.Linq;
using Dock.Model.Core;
using NUnit.Framework;
using VisualGameStudio.Shell.Dock;

namespace VisualGameStudio.Tests.Shell;

/// <summary>Side bar and panel toggles (plan Phase 5, Task 5.1): a region is hidden and comes back as it was.</summary>
[TestFixture]
public class RegionTogglesTests
{
    private static readonly LayoutPreset[] Presets = { LayoutPreset.Modern, LayoutPreset.Workbench6 };

    private static DockFactory NewFactory(LayoutPreset preset)
    {
        var factory = new DockFactory { Preset = preset };
        factory.InitLayout(factory.CreateLayout());
        return factory;
    }

    private static IDockable? Find(IDockable node, string id)
    {
        if (node.Id == id) return node;
        if (node is IDock { VisibleDockables: { } children })
            foreach (var c in children)
                if (Find(c, id) is { } hit) return hit;
        return null;
    }

    private static int Count(IDockable node, string id) =>
        (node.Id == id ? 1 : 0) + (node is IDock { VisibleDockables: { } children } ? children.Sum(c => Count(c, id)) : 0);

    [TestCaseSource(nameof(Presets))]
    public void TheSideBar_Hides_AndComesBack_WithTheSameWindowsAtTheSameSize(LayoutPreset preset)
    {
        var factory = NewFactory(preset);
        var root = factory.RootDock!;
        var left = (IDock)Find(root, "LeftDock")!;
        left.Proportion = 0.27; // as if the user had dragged the splitter
        factory.ActivateTool("GitChanges");
        var before = LayoutPresetTests.Describe(root);

        var shownAfterFirst = factory.ToggleSideBar();
        var hidden = LayoutPresetTests.Describe(root);
        var shownAfterSecond = factory.ToggleSideBar();

        Assert.Multiple(() =>
        {
            Assert.That(shownAfterFirst, Is.False);
            Assert.That(hidden, Does.Not.Contain("LeftDock").And.Not.Contain("SolutionExplorer"));
            Assert.That(shownAfterSecond, Is.True);
            Assert.That(LayoutPresetTests.Describe(root), Is.EqualTo(before));
            Assert.That(Find(root, "LeftDock"), Is.SameAs(left));
        });
    }

    [TestCaseSource(nameof(Presets))]
    public void ThePanel_Hides_AndComesBack_WithTheDebugWindowsItHad(LayoutPreset preset)
    {
        var factory = NewFactory(preset);
        var root = factory.RootDock!;
        factory.ActivateTool("CallStack"); // a debug session opened its windows
        ((IDock)Find(root, "BottomDock")!).Proportion = 0.42;
        var before = LayoutPresetTests.Describe(root);

        Assert.That(factory.TogglePanel(), Is.False);
        Assert.That(LayoutPresetTests.Describe(root), Does.Not.Contain("BottomDock").And.Not.Contain("CallStack"));

        Assert.That(factory.TogglePanel(), Is.True);
        Assert.That(LayoutPresetTests.Describe(root), Is.EqualTo(before));
    }

    [Test]
    public void ASideBarOnTheRight_ComesBackOnTheRight()
    {
        var home = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"RegionToggles_{System.Guid.NewGuid()}");
        System.IO.Directory.CreateDirectory(home);
        using var settings = new VisualGameStudio.ProjectSystem.Services.SettingsService(home);
        try
        {
            settings.Set("workbench.sideBar.location", "right");
            var factory = new DockFactory(settings);
            factory.InitLayout(factory.CreateLayout());
            var before = LayoutPresetTests.Describe(factory.RootDock!);
            Assert.That(before, Does.Match("MainArea[\\s\\S]*LeftDock"), "the side bar starts on the right");

            factory.ToggleSideBar();
            factory.ToggleSideBar();

            Assert.That(LayoutPresetTests.Describe(factory.RootDock!), Is.EqualTo(before));
        }
        finally
        {
            try { System.IO.Directory.Delete(home, true); } catch { /* ignore */ }
        }
    }

    /// <summary>Opening a window that lives in a hidden region shows the region; it never builds a second one.</summary>
    [TestCase("Terminal", "BottomDock")]
    [TestCase("Variables", "BottomDock")]
    [TestCase("SolutionExplorer", "LeftDock")]
    public void OpeningAWindowInAHiddenRegion_ShowsThatRegion(string tool, string region)
    {
        var factory = NewFactory(LayoutPreset.Modern);
        factory.ToggleSideBar();
        factory.TogglePanel();

        factory.ActivateTool(tool);

        var root = factory.RootDock!;
        Assert.Multiple(() =>
        {
            Assert.That(Count(root, region), Is.EqualTo(1));
            Assert.That(Find(root, tool), Is.Not.Null);
            Assert.That(region == "LeftDock" ? factory.IsSideBarVisible : factory.IsPanelVisible, Is.True);
        });
    }

    [Test]
    public void TheEndOfADebugSession_ClosesTheDebugWindows_InAHiddenPanelToo()
    {
        var factory = NewFactory(LayoutPreset.Modern);
        factory.ActivateTool("Variables");
        factory.TogglePanel();

        factory.CloseDebugPanels();
        factory.TogglePanel();

        Assert.Multiple(() =>
        {
            Assert.That(Find(factory.RootDock!, "Variables"), Is.Null);
            Assert.That(Find(factory.RootDock!, "Output"), Is.Not.Null);
        });
    }

    /// <summary>A layout saved while a region is hidden still has the region: the next start must not lose its windows.</summary>
    [Test]
    public void ALayoutSavedWhileHidden_StillHasBothRegions()
    {
        var factory = NewFactory(LayoutPreset.Modern);
        factory.ToggleSideBar();
        factory.TogglePanel();

        var saved = factory.SerializeCurrentLayout()!;
        var other = new DockFactory();
        var rebuilt = other.TryApplyLayout(saved)!;

        Assert.Multiple(() =>
        {
            Assert.That(Find(rebuilt, "LeftDock"), Is.Not.Null);
            Assert.That(Find(rebuilt, "BottomDock"), Is.Not.Null);
            Assert.That(Find(rebuilt, "SolutionExplorer"), Is.Not.Null);
            Assert.That(Find(rebuilt, "Output"), Is.Not.Null);
            // and the live tree is still the hidden one
            Assert.That(factory.IsSideBarVisible, Is.False);
            Assert.That(LayoutPresetTests.Describe(factory.RootDock!), Does.Not.Contain("LeftDock"));
        });
    }

    [Test]
    public void ANewArrangement_ShowsBothRegions()
    {
        var factory = NewFactory(LayoutPreset.Modern);
        factory.ToggleSideBar();
        factory.TogglePanel();

        var root = factory.ResetToDefaultLayout();

        Assert.Multiple(() =>
        {
            Assert.That(factory.IsSideBarVisible && factory.IsPanelVisible);
            Assert.That(Count(root, "LeftDock"), Is.EqualTo(1));
            Assert.That(Count(root, "BottomDock"), Is.EqualTo(1));
        });
    }
}
