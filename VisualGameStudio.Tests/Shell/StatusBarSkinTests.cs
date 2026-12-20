using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class StatusBarSkinTests
{
    private static Border Bar(Window window) =>
        window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "MainStatusBar");

    /// <summary>Every piece of text on the bar, with the colour it is drawn in and the colour painted behind it. A count
    /// inside a red badge (the error icon's "x", the bell's number) is read against the badge, not the bar.</summary>
    private static List<(string Text, Color Colour, Color Behind)> Texts(Window window)
    {
        FramePixels.Capture(window);
        var bar = Bar(window);
        return bar.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && t.Text[0] < 0xD800)
            .Select(t => (t.Text!, ((ISolidColorBrush)t.Foreground!).Color, Behind(t, bar))).ToList();
    }

    /// <summary>The nearest opaque fill under <paramref name="text"/>, up to and including the bar itself. A see-through
    /// fill (a hover tint, a transparent button) shows what is under it, so it is passed over.</summary>
    private static Color Behind(TextBlock text, Border bar)
    {
        foreach (var visual in text.GetVisualAncestors())
        {
            var fill = visual switch
            {
                Border b => b.Background,
                Panel p => p.Background,
                Avalonia.Controls.Presenters.ContentPresenter c => c.Background,
                Avalonia.Controls.Primitives.TemplatedControl c => c.Background,
                _ => null
            };
            if (fill is ISolidColorBrush { Color.A: 255, Opacity: 1.0 } solid) return solid.Color;
            if (ReferenceEquals(visual, bar)) break;
        }
        return Background(bar);
    }

    private static Color Background(Border bar) => ((ISolidColorBrush)bar.Background!).Color;

    private static Color Background(Window window) => Background(Bar(window));

    private static IEnumerable<string> Unreadable(List<(string Text, Color Colour, Color Behind)> texts) =>
        texts.Where(t => SkinPalette.Contrast(t.Colour, t.Behind) < 4.5).Select(t => $"{t.Text}: {t.Colour} on {t.Behind}");

    private static void Fill(MainWindowRig rig)
    {
        rig.Shell.StatusText = "Ready";
        rig.Shell.BlameAnnotationText = "someone, 2 days ago";
        rig.Shell.StatusBar.LanguageMode = "BasicLang";
        rig.Shell.ShowNotification("probe"); // the bell's count badge only exists while there is a notification
    }

    /// <summary>Every style but Modern, from the one list: a new style is read here without anyone adding it.</summary>
    private static IEnumerable<string> ClassicLooks() => IdeStyle.All.Where(s => s != IdeStyle.Modern).Select(s => s.Id);

    [AvaloniaTest]
    public void EveryStatusBarText_IsReadable_InTheClassicLooks([ValueSource(nameof(ClassicLooks))] string style,
        [Values("Light", "Dark")] string theme, [Values] bool debugging)
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        Fill(rig);
        rig.Look(theme, IdeStyle.FromId(style));
        rig.Shell.IsDebugging = debugging;

        var texts = Texts(window);
        Assert.That(texts, Has.Count.GreaterThan(9), "precondition: the bar is filled in");
        Assert.That(texts.Where(t => t.Text == "1").Select(t => t.Behind), Is.EqualTo(new[] { Color.Parse("#E51400") }),
            "precondition: the bell's count is on the bar, and is read against its badge");
        Assert.That(Unreadable(texts), Is.Empty);
    }

    /// <summary>The count badge is the same red pill in every look and theme, so its number is checked where it is
    /// drawn: the frame's pixel just inside the pill's left edge must be the pill's red, not the bar showing through.</summary>
    [AvaloniaTest]
    public void TheNotificationBadge_IsDrawnOnItsOwnRed([Values("modern", "workbench6")] string style, [Values("Light", "Dark")] string theme)
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        Fill(rig);
        rig.Look(theme, IdeStyle.FromId(style));

        var frame = FramePixels.Capture(window);
        var count = Bar(window).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "1" && t.IsEffectivelyVisible);
        var badge = count.GetVisualAncestors().OfType<Border>().First();
        var inside = badge.TranslatePoint(new Avalonia.Point(2, badge.Bounds.Height / 2), window)!.Value;
        Assert.That(FramePixels.At(frame, (int)inside.X, (int)inside.Y), Is.EqualTo(Color.Parse("#E51400")));
        Assert.That(SkinPalette.Contrast(((ISolidColorBrush)count.Foreground!).Color, Color.Parse("#E51400")),
            Is.GreaterThanOrEqualTo(4.5));
    }

    /// <summary>Workbench 6's grey bar must not change the blue one. These are the colours Modern had before it.</summary>
    [AvaloniaTest]
    public void Modern_KeepsItsStatusBarColours()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        Fill(rig);
        rig.Look("Light", IdeStyle.Workbench6);
        rig.Look("Light", IdeStyle.Modern);

        var colours = Texts(window).GroupBy(t => t.Text).ToDictionary(g => g.Key, g => g.First().Colour);
        Assert.Multiple(() =>
        {
            Assert.That(Background(window), Is.EqualTo(Color.Parse("#007ACC")));
            Assert.That(colours["Ready"], Is.EqualTo(Colors.White));
            Assert.That(colours["Ln 1, Col 1"], Is.EqualTo(Colors.White));
            Assert.That(colours["someone, 2 days ago"], Is.EqualTo(Color.Parse("#808080")));
            Assert.That(colours["UTF-8"], Is.EqualTo(Color.Parse("#BBBBBB")));
            Assert.That(colours["BasicLang"], Is.EqualTo(Color.Parse("#569CD6")));
            Assert.That(colours["Ctrl+Shift+P"], Is.EqualTo(Color.Parse("#606060")));
            Assert.That(colours["0"], Is.EqualTo(Color.Parse("#888888")), "no errors");
        });
    }

    /// <summary>The error and warning numbers light up when there is something to count. Modern only: the classic bar's
    /// icons carry the colour.</summary>
    [AvaloniaTest]
    public void TheCounts_ChangeColour_WhenThereIsSomethingToCount()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        rig.Look("Dark", IdeStyle.Modern);
        rig.Shell.ErrorList.ErrorCount = 3;
        rig.Shell.ErrorList.WarningCount = 5;

        var texts = Texts(window);
        Assert.That(texts.Single(t => t.Text == "3").Colour, Is.EqualTo(Color.Parse("#E51400")));
        Assert.That(texts.Single(t => t.Text == "5").Colour, Is.EqualTo(Color.Parse("#F0AD4E")));
    }

    /// <summary>One text colour, two backgrounds: the theme's own face, and the built-in orange while debugging.</summary>
    [AvaloniaTest]
    public void AnImportedThemesStatusBar_IsReadable_WhileDebuggingToo(
        [Values("#002B36 #839496", "#282C34 #ABB2BF", "#FDF6E3 #657B83")] string faceAndText, [Values] bool debugging)
    {
        var colours = faceAndText.Split(' ');
        var type = colours[0] == "#FDF6E3" ? "light" : "dark";
        ThemeManager.LoadVsCodeThemeFromJson(
            $$$"""{"type":"{{{type}}}","colors":{"editor.background":"{{{colours[0]}}}","editor.foreground":"{{{colours[1]}}}","menu.background":"{{{colours[0]}}}"}}""", "BarProbe2");
        try
        {
            using var rig = new MainWindowRig();
            var window = rig.ShowMainWindow();
            Fill(rig);
            rig.Look("BarProbe2", IdeStyle.Workbench6);
            rig.Shell.IsDebugging = debugging;
            Assert.That(Unreadable(Texts(window)), Is.Empty);
        }
        finally { ThemeManager.RemoveExtensionTheme("BarProbe2"); }
    }

    /// <summary>An imported theme has its own face colour; a bar in the built-in grey would look pasted on.</summary>
    [AvaloniaTest]
    public void AnImportedTheme_GivesTheClassicBarItsOwnFace()
    {
        ThemeManager.LoadVsCodeThemeFromJson(
            """{"type":"dark","colors":{"editor.background":"#282A36","editor.foreground":"#F8F8F2","menu.background":"#282A36"}}""", "BarProbe");
        try
        {
            using var rig = new MainWindowRig();
            var window = rig.ShowMainWindow();
            Fill(rig);
            rig.Look("BarProbe", IdeStyle.Workbench6);

            var texts = Texts(window);
            Assert.That(Background(window), Is.EqualTo(Color.Parse("#282A36")));
            Assert.That(texts.Single(t => t.Text == "Ready").Colour, Is.EqualTo(Color.Parse("#F8F8F2")));
        }
        finally { ThemeManager.RemoveExtensionTheme("BarProbe"); }
    }
}
