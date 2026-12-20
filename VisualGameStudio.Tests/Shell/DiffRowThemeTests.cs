using Avalonia;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The diff viewer's line text is <c>IdeFg</c>, so the row fills under it must come from the same theme. They were fixed
/// dark colours in code, and in Light that was dark text on dark rows (Phase 8 review).
/// </summary>
[TestFixture]
[NonParallelizable]
public class DiffRowThemeTests
{
    [AvaloniaTest]
    public void EveryRowKind_IsReadable_InEveryTheme([Values("Dark", "Light", "High Contrast")] string theme)
    {
        var before = ThemeManager.CurrentTheme;
        var variant = Application.Current!.RequestedThemeVariant;
        // The IDE includes its styles at the APPLICATION level (App.axaml), which is where the rows read the theme from;
        // the test application does not, so add them for this test only.
        var styles = new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        };
        Application.Current.Styles.Add(styles);
        try
        {
            ThemeManager.Apply(theme);
            var app = Application.Current;
            Assert.That(app.TryGetResource("IdeFg", app.ActualThemeVariant, out var fg) && fg is ISolidColorBrush, "IdeFg");
            var text = ((ISolidColorBrush)fg!).Color;

            Assert.Multiple(() =>
            {
                foreach (var kind in Enum.GetValues<DiffLineType>())
                {
                    var line = new DiffLine { Type = kind };
                    foreach (var (side, brush) in new[] { ("row", line.BackgroundColor), ("left", line.LeftBackground), ("right", line.RightBackground) })
                    {
                        if (brush is not ISolidColorBrush fill || fill.Color.A == 0) continue; // no fill: the panel behind it
                        Assert.That(SkinPalette.Contrast(text, fill.Color), Is.GreaterThanOrEqualTo(4.5), $"{theme} {kind} {side}");
                    }
                }
            });
        }
        finally
        {
            Application.Current.Styles.Remove(styles);
            ThemeManager.Apply(before);
            Application.Current.RequestedThemeVariant = variant;
        }
    }
}
