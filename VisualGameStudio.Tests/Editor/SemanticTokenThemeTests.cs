using Avalonia.Media;
using NUnit.Framework;
using VisualGameStudio.Editor;
using VisualGameStudio.Editor.Highlighting;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Editor;

/// <summary>
/// The server's semantic colours are painted over the highlighter's a moment after a file opens. Their stock set
/// was VS Code's dark one in every theme, so in Light a method name turned pale yellow on white (#DCDCAA, about
/// 1.4:1) the moment the server answered. Each theme now has its own set, readable on its own editor background.
/// </summary>
[TestFixture]
[NonParallelizable]
public class SemanticTokenThemeTests
{
    private const int Tokens = 19; // the legend: namespace … operator

    [TearDown]
    public void BackToDark() => EditorTheme.SetTheme(isDark: true, isHighContrast: false);

    [TestCase(false, "#FFFFFF", TestName = "Light: every token reads on the white editor")]
    [TestCase(true, "#1E1E1E", TestName = "Dark: every token reads on the dark editor")]
    public void EveryStockToken_IsReadable(bool isDark, string editorBg)
    {
        EditorTheme.SetTheme(isDark, isHighContrast: false);
        var bg = Color.Parse(editorBg);

        Assert.Multiple(() =>
        {
            for (var type = 0; type < Tokens; type++)
            {
                var brush = SemanticTokenHighlighter.BrushForTokenType(type) as ISolidColorBrush;
                Assert.That(brush, Is.Not.Null, $"token {type} has a colour");
                Assert.That(SkinPalette.Contrast(brush!.Color, bg), Is.GreaterThanOrEqualTo(4.5), $"token {type}");
            }
        });
    }

    [Test]
    public void Light_UsesLightPlusMethodColour_AndDarkKeepsItsOwn()
    {
        EditorTheme.SetTheme(isDark: false, isHighContrast: false);
        var light = ((ISolidColorBrush)SemanticTokenHighlighter.BrushForTokenType(12)!).Color;
        EditorTheme.SetTheme(isDark: true, isHighContrast: false);
        var dark = ((ISolidColorBrush)SemanticTokenHighlighter.BrushForTokenType(12)!).Color;

        Assert.That(light, Is.EqualTo(Color.Parse("#795E26")));
        Assert.That(dark, Is.EqualTo(Color.Parse("#DCDCAA")));
    }
}
