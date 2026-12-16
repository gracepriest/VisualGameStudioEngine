using System;
using System.Linq;
using Avalonia;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit.Highlighting;
using NUnit.Framework;
using VisualGameStudio.Editor;
using VisualGameStudio.Editor.Highlighting;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class ClassicEditorColourTests
{
    private ThemeVariant? _before;

    [SetUp]
    public void Register()
    {
        _before = Application.Current?.RequestedThemeVariant;
        HighlightingLoader.RegisterHighlighting();
    }

    private void PutBack(params string[] themes)
    {
        StyleManager.Apply(IdeStyle.Modern);
        ThemeManager.Apply("Dark");
        foreach (var theme in themes) ThemeManager.RemoveExtensionTheme(theme);
        Application.Current!.RequestedThemeVariant = _before;
    }

    private static Color Syntax(string name, string language = "BasicLang") =>
        HighlightingManager.Instance.GetDefinition(language).GetNamedColor(name).Foreground.GetColor(null)!.Value;

    private static void Look(string theme, IdeStyle style)
    {
        ThemeManager.Apply(theme);
        StyleManager.Apply(style);
    }

    [AvaloniaTest]
    public void EachLook_HasItsOwnKeywordColour_AndLeavingTheStyleRestoresTheStockOne()
    {
        try
        {
            string Keyword(string theme, IdeStyle style)
            {
                Look(theme, style);
                return $"{Syntax("Keyword")} {Syntax("Keyword", "C++")}".ToUpperInvariant();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Keyword("Light", IdeStyle.Workbench6), Is.EqualTo("#FF00007F #FF00007F"), "navy, as in VB6");
                Assert.That(Keyword("Dark", IdeStyle.Workbench6), Is.EqualTo("#FF7AA7FF #FF7AA7FF"));
                Assert.That(Keyword("High Contrast", IdeStyle.Workbench6), Is.EqualTo("YELLOW #FF569CD6"), "High Contrast always wins");
                Assert.That(Keyword("Light", IdeStyle.Modern), Is.EqualTo("BLUE BLUE"));
                Assert.That(Keyword("Dark", IdeStyle.Modern), Is.EqualTo("#FF569CD6 #FF569CD6"));
            });
        }
        finally { PutBack(); }
    }

    [AvaloniaTest]
    public void TheEditorSurface_IsClassic_OnlyInTheClassicLook()
    {
        try
        {
            Look("Light", IdeStyle.Workbench6);
            Assert.That(EditorTheme.MarginBackground, Is.EqualTo(Color.Parse("#E9E6DF")));
            Assert.That(EditorTheme.CurrentLineBackground, Is.EqualTo(Color.Parse("#FFFBE0")));
            StyleManager.Apply(IdeStyle.Modern);
            Assert.That(EditorTheme.MarginBackground, Is.EqualTo(Color.Parse("#F0F0F0")));
        }
        finally { PutBack(); }
    }

    [AvaloniaTest]
    public void EverySyntaxColour_IsReadable([Values("Light", "Dark")] string theme, [Values("BasicLang", "C++")] string language)
    {
        try
        {
            Look(theme, IdeStyle.Workbench6);
            Assert.That(HighlightingManager.Instance.GetDefinition(language).NamedHighlightingColors
                .Select(c => (c.Name, Colour: c.Foreground.GetColor(null)!.Value))
                .Where(c => SkinPalette.Contrast(c.Colour, EditorTheme.Background) < 4.5), Is.Empty);
        }
        finally { PutBack(); }
    }

    /// <summary>The theme's colours used to be read and then ignored, and a light theme was given the dark set.</summary>
    [AvaloniaTest]
    public void AnImportedTheme_KeepsItsOwnSyntaxColours_InEveryStyle([Values("modern", "workbench6")] string style)
    {
        ThemeManager.LoadVsCodeThemeFromJson(
            """{"type":"light","colors":{"editor.background":"#FFFFFF"},"tokenColors":[{"scope":"keyword","settings":{"foreground":"#8800AA"}},{"scope":"comment","settings":{"foreground":"#117700","fontStyle":"italic"}}]}""",
            "SyntaxProbe");
        try
        {
            Look("SyntaxProbe", IdeStyle.FromId(style));
            Assert.Multiple(() =>
            {
                Assert.That(Syntax("Keyword"), Is.EqualTo(Color.Parse("#8800AA")));
                Assert.That(Syntax("Comment"), Is.EqualTo(Color.Parse("#117700")));
                Assert.That(Syntax("String"), Is.EqualTo(Color.Parse("#A31515")), "not named by the theme: the stock light colour");
            });
        }
        finally { PutBack("SyntaxProbe"); }
    }
}
