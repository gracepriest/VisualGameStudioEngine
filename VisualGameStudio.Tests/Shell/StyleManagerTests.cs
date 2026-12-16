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

    [TestCase(null), TestCase(""), TestCase("nope")]
    public void AnUnknownStyle_IsModern(string? id)
        => Assert.That(IdeStyle.FromId(id), Is.SameAs(IdeStyle.Modern));

    [Test]
    public void EveryStyle_IsFoundByItsId_AndIdsAreUnique()
    {
        Assert.That(IdeStyle.All.Select(s => s.Id), Is.Unique);
        foreach (var style in IdeStyle.All)
            Assert.That(IdeStyle.FromId(style.Id.ToUpperInvariant()), Is.SameAs(style));
    }
}
