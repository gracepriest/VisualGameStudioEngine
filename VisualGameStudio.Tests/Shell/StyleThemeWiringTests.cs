using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Styling;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class StyleThemeWiringTests
{
    private static readonly object[] Variants =
    {
        new object[] { IdeSkin.Modern, true, false, ThemeVariant.Dark },
        new object[] { IdeSkin.Modern, false, false, ThemeVariant.Light },
        new object[] { IdeSkin.Flat, false, false, ThemeVariant.Light },
        new object[] { IdeSkin.Bevel, true, false, AppThemes.ClassicDark },
        new object[] { IdeSkin.Bevel, false, false, AppThemes.ClassicLight },
        new object[] { IdeSkin.Bevel, true, true, AppThemes.HighContrast }
    };

    [TestCaseSource(nameof(Variants))]
    public void TheVariant_ComesFromThemeAndSkin(IdeSkin skin, bool dark, bool hc, ThemeVariant expected)
        => Assert.That(ThemeManager.VariantFor(skin, dark, hc), Is.EqualTo(expected));

    [AvaloniaTest]
    public void ChangingStyle_KeepsTheTheme_ChangesTheVariant_AndTellsListenersOnce()
    {
        var before = Application.Current!.RequestedThemeVariant;
        var heard = 0;
        void Count(object? s, IdeStyle e) => heard++;
        StyleManager.StyleChanged += Count;
        try
        {
            ThemeManager.Apply("Light");
            StyleManager.Apply(IdeStyle.Workbench6);
            StyleManager.Apply(IdeStyle.Workbench6);

            Assert.That(ThemeManager.CurrentTheme, Is.EqualTo("Light"));
            Assert.That(Application.Current.RequestedThemeVariant, Is.EqualTo(AppThemes.ClassicLight));
            Assert.That(heard, Is.EqualTo(1));

            // Every new window is stamped by the same call the Loaded hook makes.
            var window = new Window();
            ThemeManager.Register(window);
            Assert.That(window.Classes, Does.Contain("bevel").And.Contain("compact"));
        }
        finally
        {
            StyleManager.StyleChanged -= Count;
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply("Dark");
            Application.Current.RequestedThemeVariant = before;
        }
    }

    [Test]
    public void TheSavedStyle_IsReadAtStartup()
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.Get<string>(StyleManager.SettingKey, It.IsAny<string>(), It.IsAny<SettingsScope>())).Returns("workbench6");
        try
        {
            StyleManager.LoadFromSettings(settings.Object);
            Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
        }
        finally { StyleManager.LoadFromSettings(null); }
        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Modern));
    }
}
