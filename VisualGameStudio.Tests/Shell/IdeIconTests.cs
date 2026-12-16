using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class IdeIconTests
{
    private const int Size = 32;
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string ShellFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var shell = Path.Combine(dir.FullName, "VisualGameStudio.Shell");
            if (File.Exists(Path.Combine(shell, "VisualGameStudio.Shell.csproj"))) return shell;
        }
        Assert.Ignore("VisualGameStudio.Shell not found from the test base directory.");
        return "";
    }

    private static List<string> Keys() =>
        XDocument.Load(Path.Combine(ShellFolder(), "Resources", "Icons", "IdeIcons.axaml")).Root!
            .Elements().Select(e => e.Attribute(X + "Key")!.Value).ToList();

    /// <summary>A missing dynamic resource draws nothing and says nothing.</summary>
    [Test]
    public void EveryIconAViewUses_IsInTheSet()
    {
        var shell = ShellFolder();
        var sep = Path.DirectorySeparatorChar;
        var used = Directory.EnumerateFiles(shell, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}") && !f.EndsWith("IdeIcons.axaml"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\{(?:Dynamic|Static)Resource (Icon\w+)\}"))
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        Assert.That(used, Is.Not.Empty, "precondition: the views use icons");
        Assert.That(used.Except(Keys()), Is.Empty);
    }

    [AvaloniaTest]
    public void EveryIcon_DrawsSomething_AndNoTwoLookTheSame([Values("Light", "Dark", "HighContrast")] string theme)
    {
        using var look = new Look(theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => AppThemes.HighContrast
        });
        var blank = look.Draw(null);
        var seen = new Dictionary<string, string>();
        foreach (var key in Keys())
        {
            var picture = look.Draw(key);
            Assert.That(picture, Is.Not.EqualTo(blank), $"{key} is blank in {theme}");
            Assert.That(seen.TryAdd(picture, key), Is.True, () => $"{key} looks exactly like {seen[picture]} in {theme}");
        }
    }

    /// <summary>The outline colour belongs to the theme; an icon already on screen must follow a switch.</summary>
    [AvaloniaTest]
    public void AnIconOnScreen_ChangesItsOutline_WhenTheThemeChanges()
    {
        using var look = new Look(ThemeVariant.Light);
        var window = look.Show("IconNew");
        var light = Look.Read(window);

        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        var switched = Look.Read(window);
        window.Close();

        Assert.That(switched, Is.Not.EqualTo(light), "precondition: the two themes draw this icon differently");
        Assert.That(switched, Is.EqualTo(look.Draw("IconNew")), "the icon on screen must match one drawn fresh in Dark");
    }

    /// <summary>The application's styles and a theme, put back afterwards.</summary>
    private sealed class Look : IDisposable
    {
        private readonly ThemeVariant? _before = Application.Current!.RequestedThemeVariant;
        private readonly StyleInclude _styles;

        public Look(ThemeVariant theme)
        {
            var source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml");
            _styles = new StyleInclude(source) { Source = source };
            Application.Current!.Styles.Add(_styles);
            Application.Current.RequestedThemeVariant = theme;
        }

        public Window Show(string? key)
        {
            var image = new Image { Width = Size, Height = Size };
            if (key != null) image.Bind(Image.SourceProperty, image.GetResourceObservable(key));
            // One fixed face for every theme, so a difference can only come from the icon.
            var window = new Window { Width = Size, Height = Size, Content = image, Background = Brushes.Gray };
            window.Show();
            return window;
        }

        public string Draw(string? key)
        {
            var window = Show(key);
            var pixels = Read(window);
            window.Close();
            return pixels;
        }

        public static string Read(Window window)
        {
            var frame = FramePixels.Capture(window);
            var pixels = from y in Enumerable.Range(0, Size)
                         from x in Enumerable.Range(0, Size)
                         let c = FramePixels.At(frame, x, y)
                         from part in new[] { c.R, c.G, c.B }
                         select part;
            return Convert.ToHexString(SHA256.HashData(pixels.ToArray())); // short enough to read in a failure
        }

        public void Dispose()
        {
            Application.Current!.Styles.Remove(_styles);
            Application.Current.RequestedThemeVariant = _before;
        }
    }
}
