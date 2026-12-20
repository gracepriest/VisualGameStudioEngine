using System.Reflection;
using AvaloniaEdit.Highlighting;
using NUnit.Framework;
using VisualGameStudio.Editor;
using VisualGameStudio.Editor.Highlighting;

namespace VisualGameStudio.Tests.Editor;

/// <summary>
/// A fresh start in a light theme: the theme is applied before any editor exists, then the first editor registers
/// the highlighting. That registration used to load the DARK BasicLang colours over the light ones, so the first
/// file opened pale on white until the theme was switched (Phase 2's "not changed, for Phase 8").
/// </summary>
[TestFixture]
[NonParallelizable]
public class HighlightingStartupThemeTests
{
    private static readonly FieldInfo Registered =
        typeof(HighlightingLoader).GetField("_isRegistered", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new MissingFieldException(nameof(HighlightingLoader), "_isRegistered");

    [TearDown]
    public void BackToDark()
    {
        EditorTheme.SetTheme(isDark: true, isHighContrast: false);
        HighlightingLoader.UpdateForTheme(isDark: true);
    }

    [Test]
    public void TheFirstEditor_AfterALightThemeIsApplied_KeepsTheLightColours()
    {
        // As at startup: nothing registered yet, then the theme, then the first editor.
        Registered.SetValue(null, false);
        EditorTheme.SetTheme(isDark: true, isHighContrast: false);
        EditorTheme.SetTheme(isDark: false, isHighContrast: false);

        HighlightingLoader.RegisterHighlighting();

        var comment = HighlightingManager.Instance.GetDefinition("BasicLang")!.GetNamedColor("Comment");
        Assert.That(comment!.Foreground!.ToString(), Does.Contain("008000").IgnoreCase.Or.EqualTo("Green"),
            "BasicLangLight's comment colour");
    }

    [Test]
    public void TheFirstEditor_LoadsTheThemeEditorThemeHolds_NotTheDarkDefault()
    {
        Registered.SetValue(null, false);
        EditorTheme.SetTheme(isDark: true, isHighContrast: false);
        EditorTheme.SetTheme(isDark: false, isHighContrast: false);
        Registered.SetValue(null, false); // the flag alone must not decide which colours load

        HighlightingLoader.RegisterHighlighting();

        var comment = HighlightingManager.Instance.GetDefinition("BasicLang")!.GetNamedColor("Comment");
        Assert.That(comment!.Foreground!.ToString(), Does.Contain("008000").IgnoreCase.Or.EqualTo("Green"));
    }
}
