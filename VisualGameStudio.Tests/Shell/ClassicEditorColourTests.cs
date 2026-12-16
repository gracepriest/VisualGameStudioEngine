using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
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

    /// <summary>VS Code writes the transparency last (#RRGGBBAA); Avalonia's own parser expects it first.</summary>
    [AvaloniaTest]
    public void AnImportedThemesSeeThroughColours_AreReadInVsCodesOrder()
    {
        ThemeManager.LoadVsCodeThemeFromJson(
            """{"type":"dark","colors":{"editor.selectionBackground":"#1234","menu.background":"#10203080"},"tokenColors":[{"scope":"comment","settings":{"foreground":"#acb6bf8c"}}]}""",
            "AlphaProbe");
        try
        {
            ThemeManager.Apply("AlphaProbe");
            Assert.Multiple(() =>
            {
                Assert.That(EditorTheme.CommentColor, Is.EqualTo(Color.FromArgb(0x8C, 0xAC, 0xB6, 0xBF)));
                Assert.That(EditorTheme.SelectionBackground, Is.EqualTo(Color.FromArgb(0x44, 0x11, 0x22, 0x33)));
                Assert.That(((ISolidColorBrush)Application.Current!.Resources["IdeMenuBg"]!).Color, Is.EqualTo(Color.FromArgb(0x80, 0x10, 0x20, 0x30)));
            });
        }
        finally { PutBack("AlphaProbe"); }
    }

    /// <summary>The language server colours the code again a moment after a file opens, over the highlighter. It used
    /// fixed dark-theme colours, so a look's own colours lasted only until then.</summary>
    [AvaloniaTest]
    public async Task TheLanguageServersColours_FollowTheLook()
    {
        ThemeManager.LoadVsCodeThemeFromJson(
            """{"type":"light","colors":{"editor.background":"#FFFFFF","editor.foreground":"#222222"},"tokenColors":[{"scope":"keyword","settings":{"foreground":"#8800AA"}},{"scope":"variable","settings":{"foreground":"#AA0000"}}]}""",
            "ServerProbe");
        var file = Path.Combine(Path.GetTempPath(), "vgs-colour-" + Guid.NewGuid().ToString("N") + ".bas");
        File.WriteAllText(file, "Dim total As Integer = Twice(12)\n");
        try
        {
            using var rig = new MainWindowRig();
            var window = rig.ShowMainWindow();
            var document = await rig.OpenAsync(file);
            FramePixels.Capture(window);
            document.UpdateSemanticTokens(new[]
            {
                0, 0, 3, 14, 0, // Dim: modifier
                0, 4, 5, 8, 0, // total: variable
                0, 9, 7, 1, 0, // Integer: type
                0, 10, 5, 11, 0, // Twice: function
                0, 6, 2, 17, 0 // 12: number
            });

            string Drawn(string theme, IdeStyle style)
            {
                rig.Look(theme, style);
                FramePixels.Capture(window);
                FramePixels.Capture(window);
                var view = window.GetVisualDescendants().OfType<TextView>().Single(v => v.IsEffectivelyVisible && v.Document?.Text.StartsWith("Dim total") == true);
                var line = view.GetOrConstructVisualLine(view.Document.GetLineByNumber(1));
                return string.Join(' ', new[] { "Dim", "total", "Integer", "Twice", "12" }.Select(word =>
                {
                    var at = view.Document.Text.IndexOf(word, StringComparison.Ordinal);
                    var element = line.Elements.First(e => e.RelativeTextOffset <= at && at < e.RelativeTextOffset + e.DocumentLength);
                    return ((ISolidColorBrush)element.TextRunProperties.ForegroundBrush!).Color.ToUInt32().ToString("X8")[2..];
                }));
            }

            Assert.Multiple(() =>
            {
                Assert.That(Drawn("Light", IdeStyle.Workbench6), Is.EqualTo("00007F 000000 1C6E7A 000000 000000"));
                Assert.That(Drawn("Dark", IdeStyle.Workbench6), Is.EqualTo("7AA7FF E4E4E4 6FC8C0 E4E4E4 E4E4E4"));
                Assert.That(Drawn("ServerProbe", IdeStyle.Modern), Is.EqualTo("8800AA AA0000 267F99 795E26 098658"), "the theme's colours, then VS Code's light ones");
                Assert.That(Drawn("Dark", IdeStyle.Modern), Is.EqualTo("569CD6 9CDCFE 4EC9B0 DCDCAA B5CEA8"), "as before");
            });
        }
        finally
        {
            PutBack("ServerProbe");
            File.Delete(file);
        }
    }
}
