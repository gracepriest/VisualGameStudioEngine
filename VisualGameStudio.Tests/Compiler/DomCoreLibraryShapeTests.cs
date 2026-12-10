using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Compiler;

/// <summary>
/// Pins the curated DOM declaration surface (ADR-0022): <c>dom-core.bli</c> is a reviewed
/// catalog, not a generated 1:1 image of lib.dom.d.ts. Every top-level
/// <c>Public Extern Class</c> must be on this list, and every name on this list must exist —
/// so a declaration can neither drift nor be removed silently, and an addition is a visible,
/// deliberate change to the curated surface.
/// </summary>
[TestFixture]
public class DomCoreLibraryShapeTests
{
    private static readonly string[] CuratedDomTypes =
    {
        "Document",
        "Element",
        "CSSStyleDeclaration",
        "DOMTokenList",
        "DomEvent",
        "Window",
        "Location",
        "DOMRect",
        "CSSStyleSheetList",
        "CSSStyleSheet",
        "CSSRuleList",
        "CSSRule",
        "CSSStyleRule",
        "CSSMediaRule",
    };

    [Test]
    public void DomCore_DeclaresExactlyTheCuratedTypes()
    {
        // dom-core.bli ships beside BasicLang.exe (BasicLang.csproj), which the test project
        // deploys next to the test host — the same deployment CliTestHarness.CliPath relies on.
        var path = Path.Combine(AppContext.BaseDirectory, "lib", "js", "dom-core.bli");
        if (!File.Exists(path))
            path = Path.Combine(AppContext.BaseDirectory, "dom-core.bli");
        Assert.That(File.Exists(path), Is.True, "dom-core.bli not deployed next to the tests");

        var source = File.ReadAllText(path);
        var declared = source.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("Public Extern Class", StringComparison.Ordinal))
            .Select(l => l["Public Extern Class".Length..].Trim())
            .ToList();

        var missing = CuratedDomTypes.Where(t => !declared.Contains(t)).ToList();
        var undeclared = declared.Where(t => !CuratedDomTypes.Contains(t)).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(missing, Is.Empty,
                "these curated types are missing from dom-core.bli (a declaration drifted): " + string.Join(", ", missing));
            Assert.That(undeclared, Is.Empty,
                "these types are declared in dom-core.bli but not pinned in CuratedDomTypes "
                + "(an addition is deliberate — add it to the list in the same commit): " + string.Join(", ", undeclared));
        });
    }
}
