using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class ImportedThemeSkinTests
{
    private static (Color TopLeft, Color Face, Color BottomRight) RenderButton()
    {
        var button = new Button { Width = 80, Height = 30 };
        Canvas.SetLeft(button, 10);
        Canvas.SetTop(button, 10);
        var window = new Window { Width = 120, Height = 60, Content = new Canvas { Children = { button } } };
        ThemeManager.Register(window);
        try
        {
            window.Show();
            using var frame = FramePixels.Capture(window);
            return (FramePixels.At(frame, 10, 24), FramePixels.At(frame, 50, 25), FramePixels.At(frame, 89, 24));
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public async Task AnImportedTheme_GetsBevelsFromItsOwnMenuColour_AndLeavesNothingBehind()
    {
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        var file = Path.Combine(Path.GetTempPath(), $"skin-{Guid.NewGuid():N}.json");
        File.WriteAllText(file,
            """{"name":"SkinProbe","type":"dark","colors":{"editor.background":"#282A36","menu.background":"#282A36","list.activeSelectionBackground":"#44475A"},"tokenColors":[]}""");
        // On the APPLICATION, as App.axaml does: on the window, its palette would sit nearer than the overrides.
        var styles = new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        };
        app.Styles.Add(styles);
        try
        {
            var label = await ThemeManager.LoadVsCodeThemeFileAsync(file);
            Assert.That(label, Is.Not.Null, "precondition: the theme loads");
            StyleManager.Apply(IdeStyle.Workbench6);
            ThemeManager.Apply(label!);

            var (topLeft, face, bottomRight) = RenderButton();
            Assert.That(face, Is.EqualTo(Color.Parse("#282A36")));
            Assert.That(topLeft.R, Is.GreaterThan(face.R), "lit edge");
            Assert.That(bottomRight.R, Is.LessThan(face.R), "shaded edge");

            ThemeManager.Apply("Dark");
            Assert.That(RenderButton().Face, Is.EqualTo(Color.Parse("#3B3C40")));
            Assert.That(SkinPalette.Keys.Where(k => app.Resources.ContainsKey(k)), Is.Empty);
        }
        finally
        {
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply("Dark");
            app.Styles.Remove(styles);
            ThemeManager.RemoveExtensionTheme("SkinProbe");
            app.RequestedThemeVariant = before;
            File.Delete(file);
        }
    }

    /// <summary>Two imported themes in a row: what only the first one sets must not colour the second.</summary>
    [AvaloniaTest]
    public void AnImportedTheme_KeepsNothingOfTheOneBeforeIt() => WithThemes(() =>
    {
        ThemeManager.LoadVsCodeThemeFromJson("""{"type":"dark","colors":{"editor.background":"#101010","menu.background":"#880000"}}""", "SkinFirst");
        ThemeManager.LoadVsCodeThemeFromJson("""{"type":"dark","colors":{"editor.background":"#101010"}}""", "SkinSecond");

        ThemeManager.Apply("SkinSecond");
        var alone = MenuColour();
        ThemeManager.Apply("SkinFirst");
        Assert.That(MenuColour(), Is.EqualTo("#ff880000"), "precondition");
        ThemeManager.Apply("SkinSecond");

        Assert.That(MenuColour(), Is.EqualTo(alone));

        static string? MenuColour() =>
            Application.Current!.Resources.TryGetValue("IdeMenuBg", out var brush) ? ((ISolidColorBrush)brush!).Color.ToString() : null;
    }, "SkinFirst", "SkinSecond");

    /// <summary>An imported High Contrast theme is as much an accessibility choice as the built-in one: no bevels.</summary>
    [AvaloniaTest]
    public void AnImportedHighContrastTheme_GetsNoBevels() => WithThemes(() =>
    {
        ThemeManager.RegisterExtensionTheme(new VisualGameStudio.Core.Models.Extensions.LoadedTheme
        {
            Label = "SkinHc", Type = VisualGameStudio.Core.Models.Extensions.ThemeType.HighContrastDark,
            Colors = new() { ["menu.background"] = "#000000" }
        });
        StyleManager.Apply(IdeStyle.Workbench6);
        ThemeManager.Apply("SkinHc");

        var window = new Window();
        ThemeManager.Register(window);

        Assert.That(window.Classes, Does.Not.Contain("bevel").And.Contain("highContrast"));
        Assert.That(Application.Current!.RequestedThemeVariant, Is.EqualTo(Avalonia.Styling.ThemeVariant.Dark));
        Assert.That(SkinPalette.Keys.Where(k => Application.Current.Resources.ContainsKey(k)), Is.Empty);
    }, "SkinHc");

    private static void WithThemes(Action body, params string[] labels)
    {
        var before = Application.Current!.RequestedThemeVariant;
        try { body(); }
        finally
        {
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply("Dark");
            foreach (var label in labels) ThemeManager.RemoveExtensionTheme(label);
            Application.Current.RequestedThemeVariant = before;
        }
    }
}
