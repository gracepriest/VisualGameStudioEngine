using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Dock.Avalonia.Controls;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// High Contrast on the windows the docking library creates. A torn-off panel lives in Dock's <see cref="HostWindow"/>,
/// which a plain <c>Window</c> selector does not match.
/// </summary>
[TestFixture]
public class HighContrastFloatingWindowTests
{
    private const string AppStyles = "avares://VisualGameStudio/Resources/Styles/AppStyles.axaml";

    /// <summary>What PR 217 does: a window of our own on top of Dock's.</summary>
    private sealed class FloatingWindowSubclass : HostWindow
    {
    }

    private static StyleInclude Include(string source) => new(new Uri(source)) { Source = new Uri(source) };

    private static void Show(Window window, ThemeVariant variant, bool highContrast, Action body)
    {
        window.Width = 200;
        window.Height = 120;
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = variant; // on the application, as ThemeManager does
        ThemeManager.ApplyHighContrastClass(window.Classes, highContrast);
        try
        {
            window.Show();
            window.CaptureRenderedFrame()?.Dispose();
            body();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    /// <summary>On the application, as App.axaml does: a window looks its own theme up when it is created.</summary>
    private static void WithTheIdeStyles(Action body)
    {
        var styles = new[] { "avares://Dock.Avalonia.Themes.Fluent/DockFluentTheme.axaml", AppStyles }.Select(Include).ToList();
        var app = Application.Current!;
        app.Styles.AddRange(styles);
        try { body(); }
        finally { app.Styles.RemoveAll(styles); }
    }

    private static string Colour(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color.ToString() : brush?.ToString() ?? "none";

    private static string LookOfAButtonIn(Window window)
    {
        var look = "";
        var button = new Button { Content = "OK", Width = 80, Height = 30 };
        window.Content = button;
        Show(window, AppThemes.HighContrast, highContrast: true, () => look =
            $"face {Colour(button.Background)}, text {Colour(button.Foreground)}, border {Colour(button.BorderBrush)} {button.BorderThickness}");
        return look;
    }

    [AvaloniaTest]
    public void AButtonOnAFloatingPanel_LooksLikeOneInAnOrdinaryWindow([Values] bool subclass) => WithTheIdeStyles(() =>
    {
        var ordinary = LookOfAButtonIn(new Window());
        Assert.That(ordinary, Does.Contain("border White 1"), "precondition: the High Contrast rule reaches an ordinary window");
        Assert.That(LookOfAButtonIn(subclass ? new FloatingWindowSubclass() : new HostWindow()), Is.EqualTo(ordinary));
    });

    /// <summary>
    /// Every High Contrast rule, not only the button's. Two that are missing leave a floating panel half styled.
    /// </summary>
    [AvaloniaTest]
    public void EveryHighContrastRule_ReachesFloatingWindows()
    {
        var rules = ((Styles)Include(AppStyles).Loaded).OfType<Style>()
            .Select(style => style.Selector?.ToString() ?? "")
            .Where(selector => selector.Contains(".highContrast"))
            .ToList();
        Assert.That(rules, Has.Count.GreaterThanOrEqualTo(60), "precondition: the rules were read");
        Assert.That(rules.Where(selector => !selector.StartsWith(":is(Window).highContrast ")), Is.Empty);
    }

    /// <summary>
    /// While a tab is dragged, Dock covers the drop target with a see-through window that holds the arrows.
    /// <c>:is(Window)</c> matches it too, so a background given to that selector alone would hide the target.
    /// </summary>
    [AvaloniaTest]
    public void TheDragWindows_StaySeeThrough([Values] bool highContrast, [Values] bool preview) => WithTheIdeStyles(() =>
    {
        Window window = preview ? new DragPreviewWindow() : new DockAdornerWindow();
        Show(window, highContrast ? AppThemes.HighContrast : ThemeVariant.Dark, highContrast,
            () => Assert.That(window.Background, Is.Null));
    });
}
