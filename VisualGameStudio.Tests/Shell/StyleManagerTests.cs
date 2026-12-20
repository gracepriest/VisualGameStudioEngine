using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class StyleManagerTests
{
    private static List<string> Stamp(IdeStyle style, bool highContrast, params string[] before)
    {
        var classes = before.ToList();
        StyleManager.ApplyStyleClasses(classes, style, highContrast);
        return classes;
    }

    [Test]
    public void Workbench6_IsCompactAndBevelled()
        => Assert.That(Stamp(IdeStyle.Workbench6, false), Is.EquivalentTo(new[] { "compact", "bevel" }));

    [Test]
    public void Modern_HasNoClasses_AndRemovesThoseOfThePreviousStyle()
        => Assert.That(Stamp(IdeStyle.Modern, false, "compact", "bevel", "other"), Is.EqualTo(new[] { "other" }));

    /// <summary>High Contrast is an accessibility choice: size stays, bevels go.</summary>
    [Test]
    public void HighContrast_KeepsCompact_DropsTheBevel()
        => Assert.That(Stamp(IdeStyle.Workbench6, true, "bevel"), Is.EqualTo(new[] { "compact" }));

    [Test]
    public void StampingTwice_AddsNothing()
        => Assert.That(Stamp(IdeStyle.Workbench6, false, "compact", "bevel"), Has.Count.EqualTo(2));

    /// <summary>Phase 8: a new install, with no style saved, gets Workbench 6.</summary>
    [TestCase(null), TestCase(""), TestCase("  ")]
    public void AMissingStyle_IsTheDefault_Workbench6(string? id)
    {
        Assert.That(IdeStyle.Default, Is.SameAs(IdeStyle.Workbench6));
        Assert.That(IdeStyle.FromId(id), Is.SameAs(IdeStyle.Workbench6));
    }

    /// <summary>⛔ A value this build does not know (a newer build's style, a typo) is still Modern, never the new default.</summary>
    [TestCase("nope"), TestCase("workbench7")]
    public void AnUnknownStyle_IsStillModern(string id)
        => Assert.That(IdeStyle.FromId(id), Is.SameAs(IdeStyle.Modern));

    [Test]
    public void TheSavedStyle_IsWorkbench6WhenNoneIsSaved_AndTheUsersOwnWhenOneIs()
    {
        var none = new Moq.Mock<VisualGameStudio.Core.Abstractions.Services.ISettingsService>();
        none.Setup(s => s.Get(StyleManager.SettingKey, Moq.It.IsAny<string>(), VisualGameStudio.Core.Abstractions.Services.SettingsScope.User))
            .Returns((string _, string fallback, VisualGameStudio.Core.Abstractions.Services.SettingsScope _) => fallback);
        var chose = new Moq.Mock<VisualGameStudio.Core.Abstractions.Services.ISettingsService>();
        chose.Setup(s => s.Get(StyleManager.SettingKey, Moq.It.IsAny<string>(), VisualGameStudio.Core.Abstractions.Services.SettingsScope.User))
            .Returns("modern");

        Assert.Multiple(() =>
        {
            Assert.That(StyleManager.Saved(none.Object), Is.SameAs(IdeStyle.Workbench6), "a new install");
            Assert.That(StyleManager.Saved(chose.Object), Is.SameAs(IdeStyle.Modern), "a user who chose Modern keeps it");
        });
    }

    [Test]
    public void EveryStyle_IsFoundByItsId_AndIdsAreUnique()
    {
        Assert.That(IdeStyle.All.Select(s => s.Id), Is.Unique);
        foreach (var style in IdeStyle.All)
            Assert.That(IdeStyle.FromId(style.Id.ToUpperInvariant()), Is.SameAs(style));
    }
}
