using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Views.Panels;

namespace VisualGameStudio.Tests.Shell;

/// <summary>The real panels, docked in the real main window.</summary>
[TestFixture]
public class ActivityBarAndPanelHeaderTests
{
    /// <summary>The bar used emoji, which each system draws its own way; an icon with no source is an empty button.</summary>
    [AvaloniaTest]
    public void EveryActivityBarButton_ShowsAnIcon([Values("Dark", "Light", "High Contrast")] string theme, [Values("modern", "workbench6")] string style)
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        rig.Look(theme, IdeStyle.FromId(style));
        FramePixels.Capture(window);

        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("activityBarButton")).ToList();
        Assert.That(buttons, Has.Count.EqualTo(6));
        foreach (var button in buttons)
        {
            var name = Avalonia.Automation.AutomationProperties.GetName(button);
            var icon = button.GetVisualDescendants().OfType<Image>().SingleOrDefault();
            Assert.That(icon?.Source, Is.Not.Null, name);
            Assert.That(icon!.Bounds.Size, Is.EqualTo(new Size(24, 24)), name);
            Assert.That(button.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible), Is.Empty, name);
        }
    }

    /// <summary>Dock's caption already names the panel. The compact styles hide the panel's own copy and keep its buttons.</summary>
    [AvaloniaTest]
    public void APanelsOwnTitle_IsHiddenInTheClassicLook_AndItsButtonsStay([Values("GitBlame", "Timeline")] string tool)
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        rig.Dock.ActivateTool(tool);
        rig.Look("Light", IdeStyle.Modern);
        FramePixels.Capture(window);
        Visual Panel() => window.GetVisualDescendants().Single(v => tool == "Timeline" ? v is TimelineView : v is GitBlameView);
        TextBlock Title() => Panel().GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text is "Git Blame" or "Timeline");
        var title = Title();
        var header = title.GetVisualAncestors().OfType<Border>().First();

        Assert.Multiple(() =>
        {
            Assert.That(title.IsEffectivelyVisible, "Modern shows it, as before");
            Assert.That(title.FontSize, Is.EqualTo(14), "Modern: the size it had");
            Assert.That(((ISolidColorBrush)header.Background!).Color, Is.EqualTo(Color.Parse("#EEEEF2")), "Modern: the background it had");
            Assert.That(header.Padding, Is.EqualTo(new Thickness(8, 4)));
        });

        // Workbench 6 has its own arrangement, built afresh, where this panel is not open: open it there.
        rig.Look("Light", IdeStyle.Workbench6);
        rig.Dock.ActivateTool(tool);
        FramePixels.Capture(window);
        title = Title();
        header = title.GetVisualAncestors().OfType<Border>().First();
        var refresh = Panel().GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Refresh");
        Assert.Multiple(() =>
        {
            Assert.That(title.IsEffectivelyVisible, Is.False);
            Assert.That(refresh.IsEffectivelyVisible);
            Assert.That(((ISolidColorBrush)header.Background!).Color, Is.EqualTo(Color.Parse("#D4D0C8")), "the same grey as every other panel's header");
        });
    }
}
