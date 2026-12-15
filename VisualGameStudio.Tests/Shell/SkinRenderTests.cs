using System;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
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
}
