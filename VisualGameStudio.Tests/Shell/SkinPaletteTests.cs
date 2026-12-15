using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Avalonia.Media;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class SkinPaletteTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>"Dark" is a plain key; the custom variants are written as <c>{x:Static local:AppThemes.Name}</c>.</summary>
    private static Dictionary<string, string?> Palette(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "VisualGameStudio.Shell", "Resources", "Styles", "AppStyles.axaml");
            if (!File.Exists(file)) continue;
            return XDocument.Load(file).Descendants()
                .Where(e => e.Name.LocalName == "ResourceDictionary")
                .Single(e => e.Attribute(X + "Key")?.Value is { } key
                             && (key == name || key.EndsWith($".{name}}}", StringComparison.Ordinal)))
                .Elements()
                .ToDictionary(e => e.Attribute(X + "Key")!.Value, e => e.Attribute("Color")?.Value);
        }
        Assert.Ignore("AppStyles.axaml not found from the test base directory.");
        return new();
    }

    [TestCase("ClassicLight"), TestCase("ClassicDark")]
    public void AClassicPalette_HasEveryKeyTheDarkOneHas_AndTheSkinKeys(string name)
    {
        var classic = Palette(name).Keys;
        Assert.That(Palette("Dark").Keys.Except(classic), Is.Empty,
            "a missing key falls back to the plain theme without a word");
        Assert.That(SkinPalette.Keys.Except(classic), Is.Empty);
    }

    private static readonly (string Fg, string Bg)[] Readable =
    {
        ("IdeFg", "IdeBg"), ("IdeFg", "IdePanelBg"), ("IdeFg", "IdeMenuBg"), ("IdeFg", "IdeHoverBg"),
        ("IdeFg", "IdeInputBg"), ("IdeFg", "IdeContextBg"), ("IdeFg", "IdeListSelected"), ("IdeFg", "IdeListHover"),
        ("IdeSecondaryFg", "IdeSecondaryBg"), ("IdeFgMuted", "IdeBg"), ("IdeFgMuted", "IdePanelBg"),
        ("IdeActivityBarFg", "IdeActivityBarBg"), ("IdeWarningFg", "IdeWarningBg"),
        ("IdeSuccessFg", "IdeSuccessBg"), ("IdeErrorFg", "IdeErrorBg")
    };

    [TestCase("ClassicLight"), TestCase("ClassicDark")]
    public void Text_IsReadableOnItsOwnBackground(string name)
    {
        var palette = Palette(name);
        foreach (var (fg, bg) in Readable)
            Assert.That(SkinPalette.Contrast(Color.Parse(palette[fg]!), Color.Parse(palette[bg]!)),
                Is.GreaterThanOrEqualTo(4.5), $"{name}: {fg} on {bg}");
    }
}
