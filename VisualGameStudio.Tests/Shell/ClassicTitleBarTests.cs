using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Views.Controls;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The 6.0 title bar on the REAL main window (plan Phase 9). What Windows itself does with it (dragging, the snap menu,
/// the taskbar) cannot run headless; those were tried by hand, see the plan. Off Windows the bar never shows.
/// </summary>
[TestFixture]
public class ClassicTitleBarTests
{
    private static (VisualGameStudio.Shell.Views.MainWindow Window, ClassicTitleBar Bar) Open(MainWindowRig rig, IdeStyle style, string theme = "Light")
    {
        var window = rig.ShowMainWindow();
        rig.Look(theme, style);
        MainWindowRig.Pump(window);
        return (window, window.GetVisualDescendants().OfType<ClassicTitleBar>().Single());
    }

    private static void AssertDrawn(Window window, ClassicTitleBar bar, bool drawn, string when)
    {
        Assert.That(bar.IsEffectivelyVisible, Is.EqualTo(drawn), $"{when}: our bar");
        Assert.That(window.ExtendClientAreaToDecorationsHint, Is.EqualTo(drawn), $"{when}: Windows' bar must be the other one");
    }

    [AvaloniaTest, Platform(Include = "Win")]
    public void OnlyTheTwo6Point0Styles_DrawTheBar_AndSwitchingIsLive()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Modern);
        foreach (var style in IdeStyle.All.Concat(IdeStyle.All))
        {
            rig.Look("Light", style);
            MainWindowRig.Pump(window);
            AssertDrawn(window, bar, style == IdeStyle.Workbench6 || style == IdeStyle.VisualBasic6, style.Id);
        }
    }

    [AvaloniaTest, Platform(Include = "Win")]
    public void HighContrastAndZenMode_GetTheWindowsBar_AndOursComesBack()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Workbench6);
        AssertDrawn(window, bar, true, "Light");

        rig.Look("High Contrast", IdeStyle.Workbench6);
        MainWindowRig.Pump(window);
        AssertDrawn(window, bar, false, "High Contrast");
        rig.Look("Dark", IdeStyle.Workbench6);
        MainWindowRig.Pump(window);
        AssertDrawn(window, bar, true, "Dark");

        rig.Shell.IsZenMode = true;
        MainWindowRig.Pump(window);
        AssertDrawn(window, bar, false, "Zen Mode");
        rig.Shell.IsZenMode = false;
        MainWindowRig.Pump(window);
        AssertDrawn(window, bar, true, "after Zen Mode");
    }

    [AvaloniaTest, Platform(Include = "Win")]
    public void FullScreen_ShowsNoBarAtAll()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Workbench6);

        rig.Shell.IsFullScreen = true;
        MainWindowRig.Pump(window);
        Assert.That(window.WindowState, Is.EqualTo(WindowState.FullScreen), "precondition");
        Assert.That(bar.IsEffectivelyVisible, Is.False);

        rig.Shell.IsFullScreen = false;
        MainWindowRig.Pump(window);
        AssertDrawn(window, bar, true, "after full screen");
    }

    /// <summary>Windows asks "what is under the pointer?"; dragging, double-click, the snap menu and resizing all follow from the answer.</summary>
    [AvaloniaTest, Platform(Include = "Win")]
    public void EveryPartOfTheBar_IsWhatItLooksLike()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Workbench6);
        Point Middle(string name)
        {
            var c = bar.GetVisualDescendants().OfType<Control>().Single(x => x.Name == name);
            Assert.That(c.Bounds.Width, Is.GreaterThan(8), $"{name} has room");
            Assert.That(c.Bounds.Height, Is.GreaterThan(8), $"{name} has room");
            return c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), bar)!.Value;
        }

        Assert.Multiple(() =>
        {
            Assert.That(bar.PartAt(Middle("SystemIcon"), true), Is.EqualTo(TitleBarPart.Icon));
            Assert.That(bar.PartAt(Middle("MinimizeButton"), true), Is.EqualTo(TitleBarPart.Button));
            Assert.That(bar.PartAt(Middle("MaximizeButton"), true), Is.EqualTo(TitleBarPart.Maximize));
            Assert.That(bar.PartAt(Middle("CloseButton"), true), Is.EqualTo(TitleBarPart.Button));
            var middle = new Point(bar.Bounds.Width / 2, bar.Bounds.Height / 2);
            Assert.That(bar.PartAt(middle, true), Is.EqualTo(TitleBarPart.Caption));
            Assert.That(bar.PartAt(new Point(middle.X, bar.Bounds.Height + 1), true), Is.EqualTo(TitleBarPart.None), "the menu below");

            Assert.That(bar.PartAt(new Point(middle.X, 1), true), Is.EqualTo(TitleBarPart.None), "the top edge resizes");
            Assert.That(bar.PartAt(new Point(1, middle.Y), true), Is.EqualTo(TitleBarPart.None), "the left edge resizes");
            Assert.That(bar.PartAt(new Point(middle.X, 0), false), Is.EqualTo(TitleBarPart.Caption), "maximised: draggable from the very top");
        });
    }

    /// <summary>Zooming the IDE scales its content past the window's right edge; the Close button must not go with it.</summary>
    [AvaloniaTest, Platform(Include = "Win")]
    public void ZoomingTheIde_LeavesTheBarAlone()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Workbench6);
        rig.Shell.ZoomInCommand.Execute(null);
        MainWindowRig.Pump(window);
        Assert.That(window.GetVisualDescendants().OfType<DockPanel>().Any(p => p.RenderTransform is ScaleTransform { ScaleX: > 1 }), "precondition: zoomed");

        var close = bar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CloseButton");
        var right = close.TranslatePoint(new Point(close.Bounds.Width, 0), window)!.Value.X;
        Assert.That(right, Is.InRange(window.ClientSize.Width - 10, window.ClientSize.Width));
        Assert.That(bar.TranslatePoint(new Point(0, bar.Bounds.Height), window)!.Value.Y, Is.LessThan(30));
    }

    [AvaloniaTest, Platform(Include = "Win")]
    public void TheButtons_MaximiseRestoreAndMinimise_AndTheTitleIsTheWindows()
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.VisualBasic6);
        Button Get(string name) => bar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        void Click(string name) => Get(name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.That(bar.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text), Does.Contain(window.Title));

        Click("MaximizeButton");
        Assert.That(window.WindowState, Is.EqualTo(WindowState.Maximized));
        Assert.That(ToolTip.GetTip(Get("MaximizeButton")), Is.EqualTo("Restore"));
        Click("MaximizeButton");
        Assert.That(window.WindowState, Is.EqualTo(WindowState.Normal));
        Assert.That(ToolTip.GetTip(Get("MaximizeButton")), Is.EqualTo("Maximize"));
        Click("MinimizeButton");
        Assert.That(window.WindowState, Is.EqualTo(WindowState.Minimized));
    }

    /// <summary>Grey when another window is in front, and readable either way, in both 6.0 palettes and a derived one.</summary>
    [AvaloniaTest, Platform(Include = "Win")]
    public void TheBar_IsGreyWhenInactive_AndReadable([Values("Light", "Dark")] string theme)
    {
        using var rig = new MainWindowRig();
        var (window, bar) = Open(rig, IdeStyle.Workbench6, theme);
        // Through the window, whose own setter is private: it is the frame that must pass this on.
        void Activate(bool isActive) => typeof(WindowBase).GetProperty(nameof(WindowBase.IsActive))!.SetValue(window, isActive);
        Activate(true);
        MainWindowRig.Pump(window);
        var active = Stops(bar);
        Activate(false);
        MainWindowRig.Pump(window);
        var inactive = Stops(bar);

        Assert.That(inactive, Is.Not.EqualTo(active));
        foreach (var c in inactive)
            Assert.That(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)), Is.LessThan(16), $"{c} is not grey");
        Assert.That(SkinPalette.Contrast(TitleColour(bar), inactive[0]), Is.GreaterThanOrEqualTo(4.5));
    }

    /// <summary>The route a mouse takes: Windows' messages, not Avalonia's clicks. That Windows delivers them to the
    /// frame at all, only the by-hand run shows.</summary>
    [AvaloniaTest, Platform(Include = "Win")]
    public void WindowsMessages_FindTheParts_AndPressMaximize()
    {
        using var rig = new MainWindowRig();
        rig.ShowMainWindow(); // for the application's styles
        var bar = new ClassicTitleBar { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var host = new Window { Width = 400, Height = 200, Content = new Panel { Children = { bar } } };
        host.Classes.Add("bevel");
        var frame = new ClassicTitleBarFrame(host, bar);
        frame.SetOn(true);
        host.Show();
        MainWindowRig.Pump(host);
        try
        {
            Button Get(string name) => bar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            (long Answer, bool Handled) Send(uint msg, int wParam, Visual? over = null)
            {
                var p = over?.PointToScreen(new Point(over.Bounds.Width / 2, over.Bounds.Height / 2)) ?? default;
                var handled = false;
                var answer = frame.OnMessage(IntPtr.Zero, msg, wParam, (p.Y << 16) | (p.X & 0xFFFF), ref handled);
                return (answer.ToInt64(), handled);
            }
            const uint hitTest = 0x84, move = 0xA0, down = 0xA1, up = 0xA2, leave = 0x2A2;
            const int caption = 2, maximize = 9;
            var button = Get("MaximizeButton");

            Assert.That(Send(hitTest, 0, button), Is.EqualTo((9L, true)), "HTMAXBUTTON, which opens the snap menu");
            Assert.That(Send(hitTest, 0, Get("CloseButton")), Is.EqualTo((1L, true)), "HTCLIENT");
            Assert.That(Send(hitTest, 0, bar), Is.EqualTo((2L, true)), "HTCAPTION, which drags and double-clicks");

            Send(move, maximize);
            Assert.That(button.Classes, Does.Contain("hot"));
            Send(leave, 0);
            Assert.That(button.Classes, Does.Not.Contain("hot"));

            Assert.That(Send(down, maximize).Handled, Is.True, "or Windows draws its own button");
            Assert.That(button.Classes, Does.Contain("down"));
            Assert.That(Send(up, caption).Handled, Is.False);
            Send(move, maximize);
            Assert.That(button.Classes, Does.Not.Contain("down"), "the press ended on the caption");
            Send(up, maximize);
            Assert.That(host.WindowState, Is.EqualTo(WindowState.Normal), "a release without a press");

            Send(down, maximize);
            Send(up, maximize);
            Assert.That(host.WindowState, Is.EqualTo(WindowState.Maximized));

            frame.SetOn(false);
            Assert.That(Send(hitTest, 0, button).Handled, Is.False, "off: Windows answers for its own bar");
        }
        finally
        {
            host.Close();
        }
    }

    [TestCase("#282A36", "#44475A"), TestCase("#F3F3F3", "#0060C0"), TestCase("#808080", "#FFCC00")]
    public void AnImportedTheme_GetsAReadableInactiveBar(string face, string caption)
    {
        var skin = SkinPalette.Derive(Color.Parse(face), Color.Parse(caption));
        var text = ((ISolidColorBrush)skin["SkinCaptionInactiveFg"]).Color;
        foreach (var stop in ((LinearGradientBrush)skin["SkinCaptionInactive"]).GradientStops)
            Assert.That(SkinPalette.Contrast(text, stop.Color), Is.GreaterThanOrEqualTo(4.5));
    }

    private static Color[] Stops(ClassicTitleBar bar) =>
        ((IGradientBrush)bar.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Caption").Background!).GradientStops.Select(s => s.Color).ToArray();

    private static Color TitleColour(ClassicTitleBar bar) =>
        ((ISolidColorBrush)bar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "TitleText").Foreground!).Color;
}
