using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class SkinRenderTests
{
    private static (Color TopLeft, Color Face, Color BottomRight) RenderButton(
        ThemeVariant variant, IdeStyle style, bool highContrast = false)
    {
        var button = new Button { Width = 80, Height = 30 };
        Canvas.SetLeft(button, 10);
        Canvas.SetTop(button, 10);
        var window = new Window
        {
            Width = 120, Height = 60, RequestedThemeVariant = variant, Content = new Canvas { Children = { button } }
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        StyleManager.ApplyStyleClasses(window.Classes, style, highContrast);
        ThemeManager.ApplyHighContrastClass(window.Classes, highContrast);
        try
        {
            window.Show();
            using var frame = FramePixels.Capture(window);
            return (FramePixels.At(frame, 10, 24), FramePixels.At(frame, 50, 25), FramePixels.At(frame, 89, 24));
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public void Workbench6_Light_IsARaisedClassicGreyButton()
        => Assert.That(RenderButton(AppThemes.ClassicLight, IdeStyle.Workbench6),
            Is.EqualTo((Color.Parse("#FFFFFF"), Color.Parse("#D4D0C8"), Color.Parse("#808080"))));

    [AvaloniaTest]
    public void Workbench6_Dark_IsARaisedCharcoalButton()
        => Assert.That(RenderButton(AppThemes.ClassicDark, IdeStyle.Workbench6),
            Is.EqualTo((Color.Parse("#63656B"), Color.Parse("#3B3C40"), Color.Parse("#222327"))));

    /// <summary>⛔ High Contrast must look the same whatever the style: include order is the only guard.</summary>
    [AvaloniaTest]
    public void HighContrast_LooksTheSameInEveryStyle()
        => Assert.That(RenderButton(AppThemes.HighContrast, IdeStyle.Workbench6, highContrast: true),
            Is.EqualTo(RenderButton(AppThemes.HighContrast, IdeStyle.Modern, highContrast: true)));

    [AvaloniaTest]
    public void Modern_HasNoBevel()
    {
        var (topLeft, _, bottomRight) = RenderButton(ThemeVariant.Dark, IdeStyle.Modern);
        Assert.That(topLeft, Is.EqualTo(bottomRight));
    }

    /// <summary>A number box has its own frame around the text and the arrows; a second bevel inside it is cut in half.</summary>
    [AvaloniaTest]
    public void ANumberBox_HasNoSecondBevelAroundItsText()
    {
        var number = new NumericUpDown { Width = 110, Height = 32, Value = 14 };
        var window = new Window { Width = 160, Height = 80, RequestedThemeVariant = AppThemes.ClassicLight, Content = number };
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        StyleManager.ApplyStyleClasses(window.Classes, IdeStyle.Workbench6, highContrast: false);
        try
        {
            window.Show();
            using var frame = FramePixels.Capture(window);
            var text = number.GetVisualDescendants().OfType<TextBox>().Single();
            var border = text.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BorderElement");
            Assert.That(border.BoxShadow.Count, Is.Zero);

            var presenter = text.GetVisualDescendants().OfType<TextPresenter>().Single();
            var middle = presenter.TranslatePoint(new Point(0, presenter.Bounds.Height / 2), number)!.Value.Y;
            Assert.That(middle, Is.EqualTo(16).Within(2), "the number sits in the middle of the box");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// A torn-off panel lives in Dock's own window type. A plain <c>Window</c> selector does not match it, so a rule
    /// written that way leaves it unstyled although it carries the right classes.
    /// </summary>
    [AvaloniaTest]
    public void AFloatingWindow_GetsTheStyleToo()
    {
        // On the application, as App.axaml does: the window looks its own theme up when it is created.
        var app = Application.Current!;
        var styles = new[]
        {
            "avares://Dock.Avalonia.Themes.Fluent/DockFluentTheme.axaml",
            "avares://VisualGameStudio/Resources/Styles/AppStyles.axaml"
        }.Select(source => new StyleInclude(new Uri(source)) { Source = new Uri(source) }).ToList();
        app.Styles.AddRange(styles);

        var button = new Button { Width = 80, Height = 30 };
        var window = new Dock.Avalonia.Controls.HostWindow
        {
            Width = 200, Height = 120, RequestedThemeVariant = AppThemes.ClassicLight, Content = button
        };
        StyleManager.ApplyStyleClasses(window.Classes, IdeStyle.Workbench6, highContrast: false);
        try
        {
            window.Show();
            using var frame = FramePixels.Capture(window);
            Assert.That((window.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#D4D0C8")));
            Assert.That((button.Background as ISolidColorBrush)?.Color, Is.EqualTo(Color.Parse("#D4D0C8")));
            Assert.That(button.FontSize, Is.EqualTo(11));
        }
        finally
        {
            window.Close();
            app.Styles.RemoveAll(styles);
        }
    }
}
