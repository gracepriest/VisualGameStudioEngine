# IDE Styles (VS Code behaviour, VS 6.0 feel) Implementation Plan

> **For agentic workers:** REQUIRED: Use superpowers:subagent-driven-development (if subagents available) or superpowers:executing-plans to implement this plan. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user switch the IDE between today's look and three 6.0-flavoured styles, with VS Code's behaviour in all of them, and give New Project a dialog that matches each style.

**Architecture:** A style is a skin (window classes + colour palettes) plus a layout preset, chosen by one setting and held by a new `StyleManager` beside `ThemeManager`. Behaviour (groups, toggles, shortcuts) is built once, for every style. The New Project dialogs are three windows over one new view model, which drives the existing wizard view model.

**Tech Stack:** .NET 8, Avalonia 11.3.13 (Fluent), Dock.Avalonia 11.3.12.1, CommunityToolkit.Mvvm, AvaloniaEdit, NUnit + Avalonia.Headless + Skia.

**Spec:** `docs/superpowers/specs/2026-12-15-ide-styles-vs6-design.md` (D1–D8, §5). Where this plan and the spec disagree, the spec wins.
**Assets:** `docs/superpowers/plans/assets/2026-12-15-ide-styles-vs6/`
**Base:** master `fbce3f3c`.

---

## How to read this plan

- **Phase 1 is written at full step granularity, with code. Phases 2–9 are at TASK granularity**: files, what each must do, tests, risks. Re-anchor a phase and expand it into steps just before it starts, in its own file `2026-…-ide-styles-phaseN.md`. Writing nine phases of line-exact steps now would produce steps that are wrong by the time they run.
- ⚠ **Line numbers are hints.** Another coder pushes to master. Find code by the quoted text; if the text is gone, stop and re-read the area.
- **One branch and one PR per phase.** Each phase leaves the IDE usable, and Modern unchanged to look at until Phase 8.
- **Tests stay lean.** Per task: the fixtures it touches. Per phase: `tools/test-fast.ps1` once, at the end. No full suite.
- ⛔ **PowerShell only** (the Bash tool opens WSL, which does not start on this PC). Never rewrite repo files with `Get-Content`/`Set-Content`. Commit messages go through a file: `git commit -F`.
- ⛔ Leave alone and never commit: the 15 modified `.js` files under `IDE/Services/ExtensionHost`, `IDE/BclShim.h`, `IDE/newcom_abi.h`. Always `git add` by name.
- After any AXAML change: `dotnet clean` the Shell before building.

**Already measured.** Phase 1 Tasks 1–5 and 7 were applied to a throwaway copy of `fbce3f3c` and their tests passed there, with the theme, High Contrast, menu-wiring, shortcut-registry, command-palette and form-layout fixtures. Task 6 (the Settings dialog), `IdeStyleMenuTests`, and the whole app running were **not** tried.

## File structure

| File | New? | Responsibility | Phase |
|---|---|---|---|
| `VisualGameStudio.Shell/IdeStyle.cs` | new | The list of styles | 1, 4, 7 |
| `VisualGameStudio.Shell/StyleManager.cs` | new | Current style, window classes, change event | 1 |
| `VisualGameStudio.Shell/SkinPalette.cs` | new | Bevel colours for imported themes | 1 |
| `VisualGameStudio.Shell/AppThemes.cs` | | `ClassicLight`, `ClassicDark` | 1 |
| `VisualGameStudio.Shell/ThemeManager.cs` | | Picks the variant for theme + skin | 1 |
| `…/Resources/Styles/AppStyles.axaml` | | Two palettes; includes `SkinStyles` | 1 |
| `…/Resources/Styles/SkinStyles.axaml` | new | The `compact` / `bevel` / `flat` selectors | 1, 2, 7 |
| `…/ViewModels/Dialogs/SettingsViewModel.cs` | | Style (1), startup choice (3), keymap (6) | 1, 3, 6 |
| `…/Resources/Icons/IdeIcons.axaml` | new | 16px command icons | 2 |
| `…/Views/Controls/ModernToolbar.axaml`, `ClassicToolbar.axaml` | new | One toolbar each | 2 |
| `…/Resources/Icons/TemplateIcons.axaml` | new | 32px template icons, C++ badge, banner | 3, 7 |
| `…/ViewModels/Dialogs/NewProjectDialogViewModel.cs` | new | Template-first New Project logic | 3 |
| `…/Services/NewProjectFlow.cs` | new | Opens the right window, finishes the result | 3 |
| `…/Views/Dialogs/NewProjectWorkbenchView.axaml` | new | The Visual C++ 6 window | 3 |
| `…/Views/Dialogs/NewProjectVb6View.axaml`, `NewProjectWizardClassicView.axaml` | new | The other two | 7 |
| `…/Dock/LayoutPreset.cs` | new | Where each tool starts, per style | 4, 7 |
| `…/Dock/DockFactory.cs` | | Presets, groups, region toggles | 4, 5 |
| `…/ViewModels/Panels/ToolboxToolViewModel.cs`, `PropertiesToolViewModel.cs` | new | Docked designer tools | 4 |
| `…/Services/ChordResolver.cs`, `…/ViewModels/Dialogs/Keymap.cs` | new | Two-key shortcuts; the two sets | 6 |
| `…/Views/Controls/ClassicTitleBar.axaml` | new | The 6.0 title bar | 9 |

---

# Phase 1: the style switch and the 6.0 skin

Ships: "Workbench 6" in Settings, the View menu and the command palette. It changes the look only.

**Built on `feat/ide-styles-phase1`.** ⚠ The shipped `SkinStyles.axaml` differs from the one in the assets folder: every rule starts with `:is(Window)`, because a floating panel's window is Dock's `HostWindow` and a plain `Window` selector does not match it. Write later phases' rules the same way, but never give `:is(Window)` itself a background: it also matches Dock's see-through drag windows, and the drop arrows would sit on an opaque sheet. The style is always saved for the user, never for a project. The file also fixes number boxes and squares off buttons that set their own corner radius.

### Task 0: Pre-flight

- [ ] **Step 1: Branch in a worktree.** `git fetch origin`, then `git worktree add ..\vgs-ide-styles -b feat/ide-styles-1 origin/master`. ⛔ Not in the main checkout: other sessions use it.
- [ ] **Step 2: Bring the docs over.** Copy the spec, this plan and the assets folder into the worktree and commit only those three paths: `docs: IDE styles spec, plan and mockups`.
- [ ] **Step 3: Baseline.** Run `tools/test-fast.ps1` and save the sorted list of failing test NAMES in the scratch folder. Expected: only the known machine failures. Compare names later, never counts.

### Task 1: `IdeStyle` and the window classes

**Files:** create `VisualGameStudio.Shell/IdeStyle.cs`, `VisualGameStudio.Shell/StyleManager.cs`; test `VisualGameStudio.Tests/Shell/StyleManagerTests.cs`.

- [ ] **Step 1: Write the failing tests**

```csharp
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
```

- [ ] **Step 2: Run, expect a compile failure** ("The name 'StyleManager' does not exist").

```powershell
dotnet test VisualGameStudio.Tests/VisualGameStudio.Tests.csproj -c Release --filter "FullyQualifiedName~StyleManagerTests"
```

- [ ] **Step 3: Create `IdeStyle.cs`**

```csharp
namespace VisualGameStudio.Shell;

/// <summary>How a style draws things. Independent of the colour theme.</summary>
public enum IdeSkin { Modern, Bevel, Flat }

/// <summary>
/// One selectable look for the IDE. <see cref="All"/> is the only list of styles: Settings, the palette and
/// the tests read it, and IdeStyleMenuTests pins the View menu to it. A style is listed only once it is built.
/// </summary>
public sealed record IdeStyle(string Id, string DisplayName, IdeSkin Skin, bool IsCompact)
{
    public static readonly IdeStyle Modern = new("modern", "Modern", IdeSkin.Modern, IsCompact: false);
    public static readonly IdeStyle Workbench6 = new("workbench6", "Workbench 6", IdeSkin.Bevel, IsCompact: true);

    // ⚠ Must stay below the fields it lists: static fields initialize in text order.
    public static IReadOnlyList<IdeStyle> All { get; } = new[] { Modern, Workbench6 };

    /// <summary>Unknown ids (an older build, a typo in settings.json) fall back to Modern.</summary>
    public static IdeStyle FromId(string? id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Modern;
}
```

- [ ] **Step 4: Create `StyleManager.cs`** (the rest of the class arrives in Task 4)

```csharp
namespace VisualGameStudio.Shell;

/// <summary>
/// The current <see cref="IdeStyle"/>. Colours stay <see cref="ThemeManager"/>'s job; this class decides only
/// which skin they are drawn with and which classes every window carries.
/// </summary>
public static class StyleManager
{
    /// <summary>Stamps or removes the classes SkinStyles.axaml selects on. Idempotent in both directions.</summary>
    public static void ApplyStyleClasses(IList<string> classes, IdeStyle style, bool highContrast)
    {
        if (classes == null) return;
        Set(classes, "compact", style.IsCompact);
        Set(classes, "bevel", style.Skin == IdeSkin.Bevel && !highContrast);
        Set(classes, "flat", style.Skin == IdeSkin.Flat && !highContrast);
    }

    private static void Set(IList<string> classes, string name, bool wanted)
    {
        if (!wanted) classes.Remove(name);
        else if (!classes.Contains(name)) classes.Add(name);
    }
}
```

- [ ] **Step 5: Run the same filter. Expected: all pass.**
- [ ] **Step 6: Commit** the three files: `feat(ide): IdeStyle and the style window classes`.

### Task 2: The classic palettes

**Files:** modify `VisualGameStudio.Shell/AppThemes.cs`, `VisualGameStudio.Shell/Resources/Styles/AppStyles.axaml`; test `VisualGameStudio.Tests/Shell/SkinPaletteTests.cs`.

- [ ] **Step 1: Add the two variants** to `AppThemes.cs`, after `HighContrast`:

```csharp
    /// <summary>Classic grey, for the 6.0 skins with the Light theme. Falls back to Light.</summary>
    public static readonly ThemeVariant ClassicLight = new("ClassicLight", ThemeVariant.Light);

    /// <summary>Charcoal with the same bevels, for the 6.0 skins with the Dark theme. Falls back to Dark.</summary>
    public static readonly ThemeVariant ClassicDark = new("ClassicDark", ThemeVariant.Dark);
```

- [ ] **Step 2: Write the failing tests.** They read the AXAML as XML, so a missing key cannot hide behind the fallback to Light or Dark.

```csharp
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
```


- [ ] **Step 3: Run `--filter "FullyQualifiedName~SkinPaletteTests"`.** Expected: compile failure (`SkinPalette` missing).
- [ ] **Step 4: Create `SkinPalette.cs`**

```csharp
using Avalonia;
using Avalonia.Media;

namespace VisualGameStudio.Shell;

/// <summary>
/// Bevel colours for an imported VS Code theme. The built-in palettes name theirs in AppStyles.axaml; an
/// imported theme has no such colours, so they are mixed from its own menu and selection colours.
/// </summary>
public static class SkinPalette
{
    public static readonly IReadOnlyList<string> Keys =
        new[] { "SkinFace", "SkinRaised", "SkinSunken", "SkinCaption", "SkinCaptionFg" };

    public static IReadOnlyDictionary<string, object> Derive(Color face, Color caption)
    {
        var light = Mix(face, Colors.White, 0.28);
        var shade = Mix(face, Colors.Black, 0.45);
        return new Dictionary<string, object>
        {
            ["SkinFace"] = new SolidColorBrush(face),
            ["SkinRaised"] = Bevel(light, shade),
            ["SkinSunken"] = Bevel(shade, light),
            ["SkinCaption"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(caption, 0),
                    new GradientStop(Mix(caption, face, 0.5), 1)
                }
            },
            ["SkinCaptionFg"] = new SolidColorBrush(
                Contrast(caption, Colors.White) >= Contrast(caption, Colors.Black) ? Colors.White : Colors.Black)
        };
    }

    /// <summary>WCAG contrast ratio, 1 to 21.</summary>
    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static BoxShadows Bevel(Color topLeft, Color bottomRight) => new(
        new BoxShadow { IsInset = true, OffsetX = 1, OffsetY = 1, Color = topLeft },
        new[] { new BoxShadow { IsInset = true, OffsetX = -1, OffsetY = -1, Color = bottomRight } });

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
```

- [ ] **Step 5: Paste the palettes.** Insert the whole of `assets/…/ClassicPalettes.axaml.txt` into `AppStyles.axaml`, directly above `</ResourceDictionary.ThemeDictionaries>`. ⛔ Not in a separate file: a nested palette silently loses to Light (spec §5.2).
- [ ] **Step 6: `dotnet clean` the Shell, run the filter again. Expected: all pass.** The lowest measured pair is 5.38:1.
- [ ] **Step 7: Commit:** `feat(ide): classic grey and charcoal palettes`.

### Task 3: The stylesheet, checked by pixels

**Files:** create `VisualGameStudio.Shell/Resources/Styles/SkinStyles.axaml`, `VisualGameStudio.Tests/Shell/FramePixels.cs`, `VisualGameStudio.Tests/Shell/SkinRenderTests.cs`; modify `AppStyles.axaml`.

- [ ] **Step 1: Create the pixel helper `FramePixels.cs`**

```csharp
using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace VisualGameStudio.Tests.Shell;

/// <summary>Reads single pixels out of a rendered headless window.</summary>
internal static class FramePixels
{
    public static WriteableBitmap Capture(Window window)
    {
        // A few ticks, not one: styles applied by a class settle on the pass after the one that adds it.
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        return window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("No rendered frame: Skia is required to render pixels.");
    }

    public static Color At(WriteableBitmap frame, int x, int y)
    {
        using var data = frame.Lock();
        var bytes = new byte[4];
        Marshal.Copy(data.Address + y * data.RowBytes + x * 4, bytes, 0, 4);
        return data.Format == PixelFormat.Bgra8888
            ? Color.FromRgb(bytes[2], bytes[1], bytes[0])
            : Color.FromRgb(bytes[0], bytes[1], bytes[2]);
    }
}
```

- [ ] **Step 2: Write the failing tests**

```csharp
using System;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class SkinRenderTests
{
    private static (Color TopLeft, Color Face, Color BottomRight) RenderButton(
        ThemeVariant variant, IdeStyle style, bool highContrast = false)
    {
        var button = new Button { Width = 80, Height = 30 };
        Canvas.SetLeft(button, 10);
        Canvas.SetTop(button, 10);
        var window = new Window
        {
            Width = 120, Height = 60, RequestedThemeVariant = variant, Content = new Canvas { Children = { button } }
        };
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        StyleManager.ApplyStyleClasses(window.Classes, style, highContrast);
        ThemeManager.ApplyHighContrastClass(window.Classes, highContrast);
        try
        {
            window.Show();
            using var frame = FramePixels.Capture(window);
            return (FramePixels.At(frame, 10, 24), FramePixels.At(frame, 50, 25), FramePixels.At(frame, 89, 24));
        }
        finally { window.Close(); }
    }

    [AvaloniaTest]
    public void Workbench6_Light_IsARaisedClassicGreyButton()
        => Assert.That(RenderButton(AppThemes.ClassicLight, IdeStyle.Workbench6),
            Is.EqualTo((Color.Parse("#FFFFFF"), Color.Parse("#D4D0C8"), Color.Parse("#808080"))));

    [AvaloniaTest]
    public void Workbench6_Dark_IsARaisedCharcoalButton()
        => Assert.That(RenderButton(AppThemes.ClassicDark, IdeStyle.Workbench6),
            Is.EqualTo((Color.Parse("#63656B"), Color.Parse("#3B3C40"), Color.Parse("#222327"))));

    /// <summary>⛔ High Contrast must look the same whatever the style: include order is the only guard.</summary>
    [AvaloniaTest]
    public void HighContrast_LooksTheSameInEveryStyle()
        => Assert.That(RenderButton(AppThemes.HighContrast, IdeStyle.Workbench6, highContrast: true),
            Is.EqualTo(RenderButton(AppThemes.HighContrast, IdeStyle.Modern, highContrast: true)));

    [AvaloniaTest]
    public void Modern_HasNoBevel()
    {
        var (topLeft, _, bottomRight) = RenderButton(ThemeVariant.Dark, IdeStyle.Modern);
        Assert.That(topLeft, Is.EqualTo(bottomRight));
    }
}
```

- [ ] **Step 3: Run `--filter "FullyQualifiedName~SkinRenderTests"`.** Expected: the two Workbench tests FAIL on colour; the other two pass.
- [ ] **Step 4: Copy** `assets/…/SkinStyles.axaml` to `VisualGameStudio.Shell/Resources/Styles/SkinStyles.axaml` (the csproj already embeds `Resources\**`).
- [ ] **Step 5: Include it** in `AppStyles.axaml` after the `GridSplitter:pointerover` style and directly above the banner `HIGH CONTRAST THEME OVERRIDES — MUST STAY LAST`:

```xml
  <!-- The IDE styles (compact / bevel / flat). ⛔ Above the High Contrast block: HC must win. -->
  <StyleInclude Source="avares://VisualGameStudio/Resources/Styles/SkinStyles.axaml"/>
```

- [ ] **Step 6: Guard the include order.** Add this to `SkinPaletteTests` (no new usings needed):

```csharp
    /// <summary>⛔ Avalonia has no specificity: the last matching style wins, so High Contrast must come last.</summary>
    [Test]
    public void TheSkinStyles_AreIncludedAboveEveryHighContrastRule()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "VisualGameStudio.Shell", "Resources", "Styles", "AppStyles.axaml");
            if (!File.Exists(file)) continue;
            var styles = XDocument.Load(file).Root!.Elements().ToList();
            var include = styles.FindIndex(e => e.Attribute("Source")?.Value.EndsWith("SkinStyles.axaml") == true);
            var firstHighContrast = styles.FindIndex(e => e.Attribute("Selector")?.Value.StartsWith("Window.highContrast") == true);
            Assert.That(include, Is.InRange(0, firstHighContrast));
            return;
        }
        Assert.Ignore("AppStyles.axaml not found from the test base directory.");
    }
```

  ⚠ *Measured:* the pixel test alone does not see a wrong order, because the `bevel` class is already absent in High Contrast. Two guards, two tests: moving the include to the end fails this one; removing `&& !highContrast` from `ApplyStyleClasses` fails the other two. Try both, then undo.
- [ ] **Step 7: `dotnet clean`, run `--filter "FullyQualifiedName~SkinRenderTests|FullyQualifiedName~SkinPaletteTests"`. Expected: all pass.**
- [ ] **Step 8: Commit:** `feat(ide): the 6.0 stylesheet, checked by pixels`.

### Task 4: Wire it into themes and startup

**Files:** modify `ThemeManager.cs`, `StyleManager.cs`, `App.axaml.cs`; test `StyleManagerTests.cs`, new `VisualGameStudio.Tests/Shell/StyleThemeWiringTests.cs`.

- [ ] **Step 1: Write the failing tests**

```csharp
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
```


- [ ] **Step 2: Run `--filter "FullyQualifiedName~StyleThemeWiringTests"`.** Expected: compile failure.
- [ ] **Step 3: Finish `StyleManager`**: add above `ApplyStyleClasses`

```csharp
    public const string SettingKey = "workbench.style";

    public static IdeStyle Current { get; private set; } = IdeStyle.Modern;

    /// <summary>Raised after a switch, once the theme and every open window have the new look.</summary>
    public static event EventHandler<IdeStyle>? StyleChanged;

    static StyleManager() => SettingsConsumerRegistry.RegisterConsumer(
        SettingKey, "StyleManager.LoadFromSettings → theme variant + window classes");

    /// <summary>Startup only: picks the style before the first theme is applied. Applies nothing itself.</summary>
    public static void LoadFromSettings(ISettingsService? service)
        => Current = IdeStyle.FromId(service?.Get<string>(SettingKey, IdeStyle.Modern.Id));

    /// <summary>Switches live. Re-applying the current theme is what picks the new variant and re-stamps windows.</summary>
    public static void Apply(IdeStyle style)
    {
        if (style == Current) return;
        Current = style;
        ThemeManager.Apply(ThemeManager.CurrentTheme);
        StyleChanged?.Invoke(null, style);
    }
```

with `using VisualGameStudio.Core.Abstractions.Services;` and `using VisualGameStudio.ProjectSystem.Services;`.

- [ ] **Step 4: Change `ThemeManager`**

```csharp
    /// <summary>The one place a theme and a skin become an Avalonia variant. High Contrast beats every skin.</summary>
    public static ThemeVariant VariantFor(IdeSkin skin, bool isDark, bool isHighContrast)
    {
        if (isHighContrast) return AppThemes.HighContrast;
        if (skin == IdeSkin.Bevel) return isDark ? AppThemes.ClassicDark : AppThemes.ClassicLight;
        return isDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }
```

  - In `Apply`, delete the local `variant` and its assignments in the switch (keep `IsDark` / `IsHighContrast`), and set `Application.Current.RequestedThemeVariant = VariantFor(StyleManager.Current.Skin, IsDark, IsHighContrast);`. Move the comment about High Contrast's fallback to `VariantFor`.
  - In `Register`, after the High Contrast line: `StyleManager.ApplyStyleClasses(window.Classes, StyleManager.Current, IsHighContrast);`
  - In `SweepOpenWindowsHighContrastClass`, replace the loop body with `Register(window);` and rename the method `SweepOpenWindows` (two callers).

- [ ] **Step 5: Load the style at startup.** In `App.axaml.cs`, directly above `try { ThemeManager.ApplyFromSettings(); }`:

```csharp
        // The style decides which palette the theme below resolves to, so it is read first.
        try { StyleManager.LoadFromSettings(Services.GetService<ISettingsService>()); }
        catch (Exception ex) { LogCrash("STYLE_LOAD", ex); }
```

- [ ] **Step 6: Run `--filter "FullyQualifiedName~StyleThemeWiringTests|FullyQualifiedName~StyleManagerTests|FullyQualifiedName~HighContrast|FullyQualifiedName~ThemeVariant"`. Expected: all pass.**
- [ ] **Step 7: Commit:** `feat(ide): the style picks the palette and stamps every window`.

### Task 5: Imported VS Code themes keep the bevels

**Files:** modify `ThemeManager.cs` (`ApplyVsCodeTheme`, `ApplyResourceOverrides`, `ClearResourceOverrides`); test `VisualGameStudio.Tests/Shell/ImportedThemeSkinTests.cs`.

- [ ] **Step 1: Write the failing test**

```csharp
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
            app.RequestedThemeVariant = before;
            File.Delete(file);
        }
    }
}
```

  ⛔ *Measured:* with AppStyles on the **window**, as the other render tests do it, the window's own palette is nearer than the application's overrides, and this test fails for a reason the product does not have.
- [ ] **Step 2: Run it. Expected: FAIL**, face `#3B3C40` or no bevel.
- [ ] **Step 3: Implement**
  - `ApplyVsCodeTheme`: replace the plain Dark/Light assignment with

```csharp
        // An imported High Contrast theme keeps today's route (plain variant + its own colours), without bevels.
        var skin = IsHighContrast ? IdeSkin.Modern : StyleManager.Current.Skin;
        Application.Current.RequestedThemeVariant = VariantFor(skin, IsDark, isHighContrast: false);
        SweepOpenWindows();
        ClearResourceOverrides();   // two imported themes in a row: the first one's extra keys must not survive
        ApplyResourceOverrides(theme);
        if (skin == IdeSkin.Bevel) ApplyDerivedBevel();
```

```csharp
    /// <summary>An imported theme names no bevel colours; without these it would keep classic charcoal's.</summary>
    private static void ApplyDerivedBevel()
    {
        var resources = Application.Current!.Resources;
        if (resources.TryGetValue("IdeMenuBg", out var menu) && menu is ISolidColorBrush face)
        {
            var caption = resources.TryGetValue("IdeSelectionBg", out var sel) && sel is ISolidColorBrush s ? s.Color : face.Color;
            foreach (var (key, value) in SkinPalette.Derive(face.Color, caption)) resources[key] = value;
        }
    }
```

  - `ClearResourceOverrides`: also remove every key in `SkinPalette.Keys`.
- [ ] **Step 4: Run the new test and the existing theme fixtures (`--filter "FullyQualifiedName~Theme"`). Expected: pass.** ⚠ A selection colour with transparency (`#44475A75`) gives a wrong caption: drop the alpha by mixing over the face if a real theme shows it.
- [ ] **Step 5: Commit:** `feat(ide): imported themes get bevels from their own colours`.

### Task 6: The setting and the Settings dialog

**Files:** modify `SettingsService.cs` (schema), `SettingsViewModel.cs`, `SettingsConsumerContractTests.cs`; test `VisualGameStudio.Tests/Shell/StyleSettingTests.cs`.

- [ ] **Step 1: Write the failing tests**: (a) `DialogSettingKeys` contains `workbench.style`; (b) the schema's enum values equal `IdeStyle.All` ids, in order; (c) with an isolated `SettingsService(tempHome)`, setting the combo through `SetStringSetting(nameof(SettingsViewModel.SelectedStyle), "workbench6")` writes the store and makes `StyleManager.Current` Workbench 6, and `RevertToSnapshot()` restores both. Reset `StyleManager` in `TearDown`.
- [ ] **Step 2: Run. Expected: FAIL** (a compile failure first).
- [ ] **Step 3: Schema**: in `SettingsService.cs`, under `workbench.colorTheme`:

```csharp
                // ⚠ Same ids as IdeStyle.All (this project cannot see the Shell): StyleSettingTests pins the pair.
                Prop("workbench.style", SettingsPropertyType.String, "IDE Style", "modern", "Controls how the IDE looks. The color theme is a separate setting.",
                    enumVals: new[] { "modern", "workbench6" }),
```

- [ ] **Step 4: Dialog**: in `SettingsViewModel.cs`, next to each `SelectedTheme` site:

| Where | Add |
|---|---|
| after `_availableThemes` | `[ObservableProperty] private string _selectedStyle = IdeStyle.Modern.Id;` and `[ObservableProperty] private ObservableCollection<string> _availableStyles = new(IdeStyle.All.Select(s => s.Id));` |
| `MakeCombo("workbench.colorTheme"…` | `MakeCombo("workbench.style", "IDE Style", "How the IDE looks. The color theme is separate.", "Workbench", nameof(SelectedStyle), AvailableStyles, "modern"),` |
| `GetStringSetting` / `SetStringSetting` / key map | one line each, as for `StartupEditor` |
| end of `SetStringSetting` | `if (prop == nameof(SelectedStyle)) StyleManager.Apply(IdeStyle.FromId(SelectedStyle));` |
| JSON save, after the theme block | `StyleManager.Apply(IdeStyle.FromId(_settingsService.Get<string>(StyleManager.SettingKey, "modern", SettingsScope.Effective)));` |
| `SnapshotForRevert` / `RevertToSnapshot` | `_openStyle = StyleManager.Current;` / before the theme block: `StyleManager.Apply(_openStyle);` |
| reset to defaults, after the theme | the same line as the JSON save |
| scope load | `SelectedStyle = _settingsService.Get(StyleManager.SettingKey, "modern", scope);` |

- [ ] **Step 5: Contract test**: add `RuntimeHelpers.RunClassConstructor(typeof(StyleManager).TypeHandle); // workbench.style` under the `ThemeManager` line.
- [ ] **Step 6: Run `--filter "FullyQualifiedName~StyleSettingTests|FullyQualifiedName~SettingsConsumerContract|FullyQualifiedName~SettingsViewModel|FullyQualifiedName~SettingsWorkbench"`. Expected: pass.**
- [ ] **Step 7: Commit:** `feat(ide): IDE Style setting, live with cancel`.

### Task 7: View menu and command palette

**Files:** modify `MainWindow.axaml`, `MainWindowViewModel.cs` (constructor), `MainWindowViewModel.Commands.cs`, `CommandPaletteViewModel.cs`, `KeyboardShortcutRegistry.cs`; test `VisualGameStudio.Tests/Shell/IdeStyleMenuTests.cs`.

- [ ] **Step 1: Write the failing test**: load `MainWindow.axaml` as XML, collect the `CommandParameter` of every `MenuItem` bound to `SetIdeStyleCommand`, and require it to equal `IdeStyle.All.Select(s => s.Id)`.
- [ ] **Step 2: Run. Expected: FAIL** (empty list).
- [ ] **Step 3: Commands**, after `OpenColorThemeAsync`:

```csharp
    /// <summary>The style in use, for the View menu's check marks.</summary>
    public string IdeStyleId => StyleManager.Current.Id;

    [RelayCommand]
    private void SetIdeStyle(string? id)
    {
        var style = IdeStyle.FromId(id);
        StyleManager.Apply(style);
        _settingsService?.Set(StyleManager.SettingKey, style.Id, SettingsScope.User);
        StatusText = $"IDE style: {style.DisplayName}";
    }

    [RelayCommand]
    private async Task OpenIdeStyleAsync()
    {
        if (App.MainWindow == null) return;
        var styles = IdeStyle.All;
        var selected = await _dialogService.ShowListSelectionAsync(
            "IDE Style", "Select a style:", styles.Select(s => s.DisplayName).ToList());
        if (selected >= 0 && selected < styles.Count) SetIdeStyle(styles[selected].Id);
    }
```

  In the constructor, where the other app-level events are subscribed: `StyleManager.StyleChanged += (_, _) => OnPropertyChanged(nameof(IdeStyleId));`

- [ ] **Step 4: Menu**, above `<MenuItem Header="_Appearance">`:

```xml
        <MenuItem Header="IDE _Style">
          <MenuItem Header="_Modern" Command="{Binding SetIdeStyleCommand}" CommandParameter="modern">
            <MenuItem.Icon>
              <CheckBox IsChecked="{Binding IdeStyleId, Mode=OneWay, Converter={x:Static ObjectConverters.Equal}, ConverterParameter=modern}" IsHitTestVisible="False" BorderThickness="0" Padding="0" MinWidth="0"/>
            </MenuItem.Icon>
          </MenuItem>
          <MenuItem Header="_Workbench 6" Command="{Binding SetIdeStyleCommand}" CommandParameter="workbench6">
            <MenuItem.Icon>
              <CheckBox IsChecked="{Binding IdeStyleId, Mode=OneWay, Converter={x:Static ObjectConverters.Equal}, ConverterParameter=workbench6}" IsHitTestVisible="False" BorderThickness="0" Padding="0" MinWidth="0"/>
            </MenuItem.Icon>
          </MenuItem>
        </MenuItem>
```

- [ ] **Step 5: Palette**: `AddCommand("Preferences", "IDE Style...", null, () => vm.OpenIdeStyleCommand.Execute(null));` under Color Theme, and `P("Tools", "IDE Style...", "OpenIdeStyleCommand", ""),` in the registry's `PaletteOnly`.
- [ ] **Step 6: Run `--filter "FullyQualifiedName~IdeStyleMenuTests|FullyQualifiedName~RelayCommandWiring|FullyQualifiedName~MainMenuWiring|FullyQualifiedName~KeyboardShortcutRegistry"`. Expected: pass**, with no new entry in the dead-command list.
- [ ] **Step 7: Commit:** `feat(ide): IDE Style in the View menu and the command palette`.

### Task 8: Look at it, then the phase gate

- [ ] **Step 1:** `tools/build.ps1`, run `VisualGameStudio.Shell\bin\Release\net8.0\VisualGameStudio.exe` (⛔ not `IDE\VisualGameStudio.exe`, which is an old copy).
- [ ] **Step 2: Check by eye**, in Workbench 6 with Light, Dark and one imported theme: menus and submenus, a context menu, tool captions and their pin and close buttons, document tabs, the New Project and Settings windows, a floating panel, a form in the designer. Switch back to Modern: nothing may have changed from before. Then High Contrast in both styles.
- [ ] **Step 3:** Known and expected here, fixed later: text toolbars and emoji (Phase 2), leftover dark patches from literal colours (Phase 8). List anything else.
- [ ] **Step 4: One combined review** of the phase's diff (superpowers:requesting-code-review), then fix.
- [ ] **Step 5:** `tools/test-fast.ps1`; compare failing names with Task 0's list. Expected: no new names.
- [ ] **Step 6:** Ask the owner before pushing or opening a PR.

---

# Phase 2: icons, toolbars, menus, status bar

Ships: Workbench 6 looks like the mockup from the menu bar down to the status bar, in today's arrangement.

**Built on `feat/ide-styles-phase2`.** What later phases need to know:
- The activity bar's emoji became icons in every style, Modern too.
- `HighlightingLoader` now recolours its definitions from `EditorTheme`, so an imported theme's syntax colours reach the editor; they used to be read and ignored. `SemanticTokenHighlighter` follows them as well: it paints over the highlighter a moment after a file opens, so any new editor colour has to go through both.
- VS Code writes see-through colours as #RRGGBBAA. Read theme colours with `EditorTheme.TryParseVsCodeColor`, never `Color.Parse`.
- Not changed, for Phase 8: Modern in the Light theme still gets the server's dark-theme colours (pale names on white), and a fresh start in it gets the dark syntax colours until the theme is switched (`UpdateForTheme` does not set `_isRegistered`).
- For Phase 6: the File menu, the command palette and the Start Page name Ctrl+Shift+N and Ctrl+Shift+O, which nothing binds. The classic toolbar's tooltips leave them out.

**Task 2.1: `IdeIcons.axaml`.** One 16×16 `DrawingImage` per command icon, drawn from the shapes in `assets/…/mockup/mock.js` (dictionary `I`). Line colours come from a brush that follows the theme, so dark works without a second set. ⛔ Nothing copied from Visual Studio.
*Test:* every icon key used in AXAML exists; every icon renders something in light and dark (not blank, two icons are never identical).

**Task 2.2: split the toolbar.** Move today's toolbar from `MainWindow.axaml` into `ModernToolbar.axaml` unchanged; add `ClassicToolbar.axaml`: grips, icon buttons with tooltips, separators, the configuration combo, and the "Go to file or command" box bound to the existing Quick Open command. The main window shows one, by style.
*Tests:* both toolbars bind only commands that exist; every command on Modern's is on the classic one; debug buttons keep their place and are disabled when not debugging.
*Risk:* tests that read `MainWindow.axaml` for toolbar bindings. Teach their file finder about the two new files; do not delete assertions.

**Task 2.3: status bar.** Replace the white literals with `IdeStatusBarFg` (new key in all five palettes: Dark, Light, High Contrast, both classics, and the list in `ClearResourceOverrides`). In bevel, the cells are sunken and the bar is grey.
*Tests:* palette parity (Task 2 of Phase 1 covers the key); contrast of the new pair, in debug colour too.

**Task 2.4: activity bar and panel headers.** Icons replace the emoji in every style that has an activity bar. `TerminalView` has a `panelHeader` with no `panelTitle`, and `GitBlameView` and `TimelineView` draw a title without either class: give them the classes so `compact` hides the repeat.
*Test:* host one real panel in a `ToolControl` with `compact`; its own title is hidden and its buttons are still there.

**Task 2.5: classic editor colours.** For `ClassicLight` and `ClassicDark`, feed `EditorTheme.ApplyCustomColors` the mockup's syntax colours (navy keywords, green comments on white; their dark equivalents).
*Test:* the keyword colour in each variant; leaving the style restores the stock colours. ⚠ An imported theme keeps its own.

**Gate:** as Phase 1 Task 8.

---

# Phase 3: the New Project dialog

Ships: in Workbench 6, File ▸ New Project, New Solution and Add New Project all open the one-window Visual C++ 6 dialog. Modern keeps today's windows. Mockup: `assets/…/new-project/`.

**Task 3.1: let the wizard view model be driven.** `NewProjectWizardViewModel.cs`: expose the probe result read-only (`ToolchainAvailability? Availability`, raised when the probe lands), so a caller can grey a C++ toolchain while a BasicLang backend is selected. No behaviour change; its ~35 tests stay untouched, `Backends_keep_LLVM_and_MSIL_selectable` included.

**Task 3.2: `NewProjectDialogViewModel`** (new). Owns one wizard view model and:
- `Templates` (all, filtered by kind BasicLang / C++, category and search), `SelectedTemplate`;
- `Targets` for the selected template: one per BasicLang solution type it supports, and for `cpp` one per toolchain, with `IsEnabled` from the probe. It keeps the current target when the new template also supports it;
- `Destination` = `OwnSolution | NewSolution | OpenSolution`, with `CanAddToOpenSolution`, `SolutionName`, and the path preview. New Solution reuses `NewSolutionViewModel`'s name and folder rules: hold one, do not copy them;
- Framework, C++ standard, namespace, git and folder options, passed through from the wizard;
- `Existing` and `Recent` lists, and `PickedPath` when one is chosen;
- `Outcome`: created (destination + `ProjectCreationResult`), open this path, or cancelled.

Order that works with the wizard's cascade: set `SelectedLanguageOption` (rebuilds the backends), then `SelectedBackend` (rebuilds the templates and may drop the template), then `SelectedTemplate` last.
⚠ The probe can move the wizard's `SelectedBackend` by itself when it finds the chosen toolchain missing. Follow it, or the dialog shows one target and creates another.
*Tests:*
- **The matrix:** for every template in `ProjectTemplates.All` × every target offered, `BuildCreateOptions()` carries that template, solution type and toolchain. Read the templates from the catalog; no hand-written list.
- The offered targets are exactly the template's `SupportedSolutionTypes`, MSIL and LLVM included.
- A toolchain that is not installed is greyed, and is not written into the project.
- Switching destination back and forth keeps the name and the folder.

**Task 3.3: `NewProjectFlow`** (new service). Takes the starting destination, shows the window for the current style, and finishes by the **result's** destination: open the project, load the solution, or reload it. The three endings are today's code in `NewProjectAsync`, `NewSolutionAsync` and `AddNewProjectToSolutionAsync`, moved. Creating uses the existing `SolutionWizardMapper`.
- ⛔ For `OpenSolution`, call `SaveSolutionAsync()` inside the create step, not before the dialog: the user can choose that destination after it opens.
- ✅ *Done separately* (`8aefcd4b`, branch `fix/reset-layout-recent-solutions`): a recent `.blsln` opens as a solution from Open Recent and the Start Page. Merge that branch first and keep `OpenRecentSolutionTests` green.
*Tests:* each destination end to end on a temp folder through the real template service (model: `NewSolutionEndToEndTests`, `AddProjectToSolutionEndToEndTests`); a solution changed in memory is still whole after adding a project to it.
*Pinned test changed on purpose:* `NewProjectWizardSwapGuardTests` looks for `NewProjectSelectView` in `MainWindowViewModel.cs`. Point it at `NewProjectFlow.cs`, and keep its check that nothing constructs the old `CreateProjectView`.

**Task 3.4: `TemplateIcons.axaml`.** One 32×32 drawing per template icon key, plus the C++ badge, from the shapes in `assets/…/new-project/np.js` (dictionary `G`).
*Test:* every template's icon key has an image; two keys never draw the same picture.

**Task 3.5: `NewProjectWorkbenchView`.** The Visual C++ 6 layout: tabs New / Existing / Recent; kind filter and template list at the left; name, folder, target, framework or C++ standard, namespace, destination and git at the right; path preview; OK and Cancel. Enter creates, Esc cancels, double-click on a template creates when the name is filled in. The window sets `BrowseLocationCommand`, as today's configure window does. Errors show in the window and leave it open.
*Tests (real window, headless):* choose a template, type a name, press OK: the right options reach a fake service; a failed creation shows its message and the window stays; keyboard only, start to finish; at 125% text size nothing is cut off.

**Task 3.6: the startup setting.** `StartupEditorMode.NewProjectDialog`, value `newProjectDialog`, in the schema (`SettingsService.cs:1139`), the dialog's list (`SettingsViewModel.cs:525`) and `ResolveStartupEditorMode`. `CreateLayout` still seeds the Start Page for it. Open the dialog from the main window's `Opened` event, not from the view model's constructor (there is no window to own it yet), and only if no project, solution or file has been opened.
The checkbox writes `welcomePage` when ticked and `newProjectDialog` when cleared.
*Tests:* extend `SettingsWorkbenchWiringTests`; the Start Page is there behind the dialog; the checkbox round-trips; with the default setting nothing opens.

**Gate:** as Phase 1 Task 8, and by hand: create one project of each kind that this PC can build, in a scratch folder, and build it.

**Built on `feat/ide-styles-phase3`** (from master `07ea2f1a`; it does not contain Phase 2). Where it differs from the tasks above:
- 3.1 also added `NewProjectWizardViewModel.BackendsFor(language)`, the one list of backends both windows read.
- 3.2: the template list filters by kind (All / BasicLang / C++), and C++-only templates sort last and carry the badge. There is a category filter in the view model but not in the window, and no search box (the mockup has neither). Picking a target re-drives the wizard in the cascade order above; a `_driving` flag keeps the wizard's own echo from moving the dialog back.
- 3.3: the three endings moved into `MainWindowViewModel.NewProject.cs` (`INewProjectEndings`), and today's wizard ends through them too, so the two styles cannot drift. ⚠ `NewProjectWizardSwapGuardTests` was left pointing at `MainWindowViewModel.cs` on purpose: Modern still opens `NewProjectSelectView` there. `NewProjectRoutingTests` pins the Workbench 6 route instead (each command asks the style before it builds the wizard; Add New Project no longer saves before the dialog opens).
- 3.4: the icons are loaded by the dialog window's own resources, not `AppStyles.axaml`, so this branch and Phase 2 (which merges `IdeIcons.axaml` there) do not touch the same lines. `TemplateIconImage` shows the blank page for a key nobody drew.
- 3.5: tests that drive the dialog in a headless `[AvaloniaTest]` must never block on `ToolchainProbeTask`: the probe finishes on the UI thread, so `GetResult()` there waits forever (it hung a run). Pump `Dispatcher.UIThread.RunJobs()` until it completes.
- 3.6: the Workbench 6 dialog's "Don't show this dialog when the IDE starts" box writes the setting; Modern's startup opens today's wizard, which has no such box (Settings changes it). The Start Page's own checkbox shows unticked while the setting is `newProjectDialog`.
- Not done here: "with the default setting nothing opens" has no test (it needs the whole main window view model), and the by-hand gate (create and build one project of each kind) has not been run.
---

# Phase 4: the Workbench 6 arrangement

Ships: choosing Workbench 6 moves the tools into its layout, live, and moves them back for Modern.

**Task 4.1: move live tabs, never reopen them.** First because it is the dangerous one. A new `DockFactory` route builds an arrangement and moves the existing document view models into it, keeping order and the active tab. `ResetLayout` (`MainWindowViewModel.cs:1858`) uses it instead of `ApplyLayoutAndDocumentsAsync`, which closes every file and reads it again from disk.
*Tests, written first:* with a document edited and not saved, Reset Layout keeps the text, the undo history, the caret and the unsaved mark, and the language service is not told the file closed. ✅ *Reproduced and fixed separately* (`8aefcd4b`, branch `fix/reset-layout-recent-solutions`): it did lose unsaved work. Merge that branch first, then build the presets on `DockFactory.ResetToDefaultLayout`, which moves the live tabs, and keep `ResetLayoutKeepsDocumentsTests` green.

**Task 4.2: `LayoutPreset`.** A description, not code: for each tool its region and order, plus whether there is an activity bar. `CreateLayout(LayoutPreset)`; `_toolHomeDockId` becomes the preset's answer. Modern's preset must rebuild today's tree exactly.
*Tests:* Modern's tree serializes the same as before the change (take the snapshot first); every tool known to the factory has a home in every preset; closing and reopening each tool puts it back in that home.

**Task 4.3: docked Toolbox and Properties.** Two tool view models that forward the active document's existing toolbox and property grid. ⛔ They hold no selection of their own (spec §5.4). `CodeEditorDocumentView` hides its own columns while a docked one is on screen; Workbench 6 shows them when a form is active and puts them away again after.
*Tests:* select on the canvas, change a property in the docked grid, delete from the tray: the document's one selection store drives all three; with two forms open the tools follow the active tab; with no form they say so instead of showing the last one.

**Task 4.4: the Workspace window.** One left tool dock with icon tabs along its bottom (Files, Search, Git, Debug, Add-ins), no activity bar.

**Task 4.5: remember the arrangement per style.** `WorkspaceStateModel.LayoutsByStyle`; `DockLayout` stays Modern's; the schema version is not raised. Switch order: save the old style's layout, stamp the classes, build the new one, move the documents.
*Tests:* a state file from before this change still loads; two styles in one project keep separate layouts; a build without `LayoutsByStyle` still reads the file.

**Gate:** as before, plus: switch styles ten times with edited files and a floating panel open.

**Built on `feat/ide-styles-phase4`** (from master `e4d1b713`): Tasks 4.1, 4.2, 4.4 and 4.5. What later phases need to know:
- `LayoutPreset` (`Shell/Dock/LayoutPreset.cs`) is the one place a style's arrangement is written down: the tools each region starts with, in order, and every tool's home. `LayoutPresetTests.ModernsDefaultTree_IsTodaysTree` pins Modern to the tree from before presets; a Visual Basic 6 preset is one more entry. ⚠ A tool whose home is `BottomRightTools` is a debug tool and is closed when debugging ends (`LayoutPreset.DebugTools`): Workbench 6 homes Breakpoints in the Workspace window so its Debug tab survives.
- `DockFactory.ArrangeKeepingDocuments` is the only rebuild route: Reset Layout and the style switch both MOVE the tabs. A switch moves the Start Page too, or leaves it closed; Reset Layout opens it, as a fresh start would. A floating panel is closed by a switch and comes back to its home when reopened.
- `StyleLayouts` holds each style's arrangement for the open project and writes `LayoutsByStyle` (Modern's is also `DockLayout`). The switch runs on `StyleManager.StyleChanged`, after the classes are stamped.
- ⚠ The saved-layout format (`DockNode`) has never kept a tool dock's `Alignment`; a restored tree has `Unset`. Nothing visible depends on it today. Add the field if pinning ever does.
- The Workspace tabs are Dock's own tab icon slot (`ToolControl.IconTemplate`, set in `SkinStyles.axaml` for `.bevel`) filled by `ToolTabIcon`, which marks a tab with an icon `iconTab`.
- ⏳ **Task 4.3 (docked Toolbox and Properties) is not built.** Workbench 6's mockup draws them inside the document, beside the canvas — which the designer already does — so the docked windows matter first for a Visual Basic 6 style. Its tests stand as written above.
- ⚠ Tests: `MainWindowRig` closes its window on dispose, but the IDE now holds a window open over unsaved edits, and the rig then strips the app's styles off a live window (Avalonia throws re-templating it, after the test body). A test that edits a file must undo the edit before the rig is disposed.

---

# Phase 5: VS Code behaviour

Ships, in every style: side bar and panel toggles, editor groups, back and forward.

**Task 5.1: region toggles.** `ToggleSideBar` and `TogglePanel` hide a region and restore the same windows at the same size, in every preset. While debugging, the panel keeps the debug windows it opened.

**Task 5.2: `DockFactory` answers for all groups.** Replace the cached `_documentDock` inside `GetActiveDocument`, `GetAllDocuments`, `ActivateDocument`, `AddDocument` and `CloseActiveDocument` with a walk of the tree, floating windows included; the last focused group is the active one. The public methods keep their signatures, so their callers do not change.
*Tests:* a tab dragged to a second group is found by Save All, by session restore and by "active document"; closing the last tab of an extra group closes the group; one group always remains, with id `DocumentDock`. ⚠ Session restore must bring the groups back, not only the files.

**Task 5.3: move and split.** Move to Right / Down Group, Single / Two Columns / Grid, focus group 1–3. Split Editor uses the split the editor already has (spec §5.6). New command needed: Close Editor.

**Task 5.4: back and forward.** Record on file switch, go to definition and jumps of more than five lines, into the existing `NavigationHistoryService`. ⚠ It never raises `StateChanged` itself; raise it or the buttons stay grey. A position moved by edits above it, or in a closed file, still goes somewhere sensible.

**Task 5.5: take the live commands off the dead lists**: `DeadCommandsPinnedUntilWired` in `RelayCommandWiringTests` and the stub list in `MainMenuWiringTests`. ⛔ Remove an entry only when the command is bound **and** does its job.

**Built on `feat/ide-styles-phase5`** (from master `05f541f9`): Tasks 5.1–5.5. What later phases need to know:
- Menus: View ▸ Appearance ▸ Side Bar / Panel; View ▸ Editor Layout (split, move, Single / Two Columns / Grid, focus group 1–3); File ▸ Close Editor; Edit ▸ Go Back / Go Forward. All are in the command palette. **No key gestures were added** (D5: Phase 6 sets them). Ctrl+1–3 is already taken by Focus panels, so focusing a group needs Phase 6's map.
- A hidden region is taken out of the tree and kept in `DockFactory`. `SerializeCurrentLayout` splices it back in, so a saved layout always has both regions. Opening a tool whose home is in a hidden region shows the region again. `CreateLayout` and `TryApplyLayout` forget hidden regions.
- ⛔ **Never ask `_documentDock` for "the documents"**: it is only the group that never closes. `DocumentGroups()`, `ActiveGroup` and `AllDocumentTabs()` answer from the tree, floating windows included. A new group gets an id of its own (Dock leaves it empty). If the main group empties while another group has files, that group takes the id `DocumentDock`.
- Empty extra groups close through `TidyGroups`, which runs after a close, and is queued after a Dock move or remove. `KeepEmptyGroups()` holds them open for the length of a session restore, because a restore builds the groups empty and fills them across awaits.
- ⚠ Groups are **not** carried across a style switch or Reset Layout: `ArrangeKeepingDocuments` moves every tab into the main group. A session saves and restores groups through `OpenDocumentState.Group` (null means the main group); the schema version is unchanged.
- Grid is built from the open files (Dock has no empty groups), so with fewer than four files it makes fewer groups.
- Back/Forward: a file switch and every caret move are offered to `NavigationHistoryService`, which keeps a move of five lines or fewer as the same place. Each step holds a `TextAnchor`. A closed file reopens; a deleted one is dropped; a step where you already are is skipped. `CodeEditorDocumentViewModel.NavigateTo` called before an editor view exists now waits for the view instead of being lost.

---

# Phase 6: shortcuts

Ships: VS Code's keys by default, the old set behind a setting, two-key shortcuts.

**Task 6.1: the registry becomes the source.** Each command gets a gesture per keymap (`Keymap.cs`, the table in spec §5.7). The window's bindings, the menu hints, the F1 dialog and the Settings grid are built from the active one, and the fixed `Window.KeyBindings` go. New command needed: Show Git Changes.
*Tests:* no two commands share a gesture in one keymap; every command with a shortcut in the old set has one in the new; every gesture parses. `KeyboardShortcutRegistryTests` compared the registry with the AXAML; it now compares it with the bindings the window really built.

**Task 6.2: chords.** `ChordResolver`, a small state machine with no UI, fed by the window before the editor sees the key. It starts only on Ctrl+K or Ctrl+R, shows "waiting for the second key" in the status bar, and Esc, any unknown second key or losing focus cancels it. ⚠ A key used by the resolver must not also be typed into the editor or sent to the terminal: the terminal keeps Ctrl+R.
*Tests:* the state machine; then one real editor window, where Ctrl+K Ctrl+S opens the shortcuts and types nothing.

**Task 6.3: the setting** `workbench.keymap` (`vscode` default, `original`), live. The first start after the update says once, in a notification, that the keys changed and where to change them back. ⛔ This phase changes what people's fingers do; show the owner the table in the PR.

**Built on `feat/ide-styles-phase6`** (from master `20838ceb`): Tasks 6.1–6.3, plus the known gap (Ctrl+Shift+N, Ctrl+Shift+O and Ctrl+O were shown on the File menu and bound to nothing; now bound in both keymaps). What later phases need to know:
- ⛔ **`Services/Keymaps.cs` is the only list of keys.** The window's `KeyBindings`, the chords, the menu text, the F1 dialog, the Settings grid and the Command Palette all read it for the keymap in force. `MainWindow.axaml` has no `KeyBindings` and no `InputGesture` left. A new command that wants a key gets a row; never an `InputGesture` in markup or a key string in the palette.
- A row's `Scope`: `Window` (the window binds it), `Editor` (shown only; the editor owns Undo, Copy …), `Shown` (repeats another row's key beside a second menu item: Continue = F5, Run Build Task = Ctrl+Shift+B, Exit = Alt+F4). Clash tests skip `Shown`.
- The menus show the table's text through `MenuKeyHints`, which writes into the Fluent template's `PART_InputGestureText` (measured). `MenuItem.InputGesture` holds one gesture, so it could never show a chord.
- ⚠ **A window's `KeyBindings` answer a key BEFORE any handler the window adds**, even a tunnel one (measured: Ctrl+S arrived already handled, Save run). So every binding's command is wrapped (`KeymapBinder.UnlessWaitingForASecondKey`): while a chord waits it says it cannot run, and the key falls through to the chord. A test comparing bindings must unwrap `.Inner`.
- Chords: `ChordResolver` (no UI), fed by a tunnel `KeyDown` on the main window. A plain second key's `TextInput` is swallowed too. Ctrl+R with focus in `TerminalView` never starts a chord. No one-key binding may equal a chord prefix (a test).
- "Show Git Changes" was already there: `ShowSourceControlCommand` (Ctrl+Shift+G).
- Not added (spec §5.7 doesn't ask): Ctrl+K Ctrl+O and other VS Code chords. Editing single keys stays out of scope; `KeybindingService` is still unused.
- ⚠ A headless test that types into a file must leave it clean before the window closes, or the close asks about the unsaved change and the question's layout throws once the test has ended (`KeymapWindowTests.ForgetTheEdits`).

---

# Phase 7: Visual Basic 6 and Classic finish

Ships: all four styles, each with its own New Project window.

**Task 7.1: Visual Basic 6.** Its `IdeStyle` and `LayoutPreset` (Toolbox grid at the left, Project above Properties at the right), an icon-grid view for the toolbox, and the menu, schema and tests that list styles.
**Task 7.2: Classic finish.** Its `IdeStyle` (flat, compact, Modern's preset), the `flat` selectors from the mockup's direction C, and an activity bar with icons.
**Task 7.3: `NewProjectVb6View`.** Banner of our own, tabs, large icons, settings under the list, the startup checkbox always shown.
**Task 7.4: `NewProjectWizardClassicView`.** Kinds, category, large icons or a list (remembered), Go, then a second page with Back. One window with two pages, not two windows.
*Tests for 7.3 and 7.4:* the same window tests as Task 3.5, run over every style's window from one list, so a style without a working dialog fails. A test also requires every style to name its dialog.
**Task 7.5:** delete the dead `CreateProjectView` (+ `.cs`) and `CreateProjectViewModel.cs`. Nothing opens them.

**Built on `feat/ide-styles-phase7`** (from master `8fb5d64e`): Tasks 7.1–7.5 and the deferred Task 4.3. What later phases need to know:
- **Every style names its New Project window**: `IdeStyle.NewProject` (`Wizard`, `VisualCpp6`, `VisualBasic6`, `CodeBlocks`) is a required constructor argument, and `Views/Dialogs/NewProjectWindows.Create` is the one switch from it to a window; anything else throws. `NewProjectWindowTests` runs the Task 3.5 window tests over every style but Modern from `IdeStyle.All`. Shared wiring (folder picker, close, double-click to accept) is `NewProjectWindows.Wire`.
- The startup checkbox is shown in every own window. Opened from the menu, it shows the current setting and **only a change is written**, so opening the dialog never turns the startup dialog on or off behind the user's back. "Large icons or a list" is `workbench.newProject.viewAsList`, schema only (the Settings dialog does not manage it), written only on change.
- The VB6 window has no Help button (nothing to open). The Code::Blocks window is one window with two pages: Enter on page 1 is Go, on page 2 Create; Back keeps every choice. A field on a page just made visible takes the focus only after layout, so it is posted at `DispatcherPriority.Loaded` (measured: an immediate `Focus()` did nothing).
- **Docked Toolbox and Properties (Task 4.3)**: `DesignerToolsViewModel` exposes the ACTIVE form document (`Form`, null with no form or a form in Code view), and the views bind straight to that document's own `Toolbox` and `PropertyGrid`. No selection or copy lives in the tools (spec §5.4). `DockFactory.DesignerTools.Refresh()` runs on active/focused dockable changes and on close. The form hides its own toolbox/grid column while a docked one is ATTACHED (`DesignerDocking` counters with disposable tokens; an inactive Dock tab detaches, so the column comes back). ⚠ `IsVisible` goes on a wrapper, not on the inner view: the inner view's own `DataContext` is `Form.Toolbox`, so a `HasForm` binding there fails with no form and leaves it shown.
- Workbench 6 (`LayoutPreset.ShowsDesignerToolsWithAForm`) opens the two windows when a form becomes active, without taking the focus, and with no form closes **only the ones it opened**. A window the user opened stays. What "opened for the form" means, after review:
  - a window the user closes, or opens from the View menu, is theirs from then on;
  - it is saved as such (`DockNode.ShownForForm`, false in older files), so a restart or a style switch can still put it away;
  - a fresh arrangement (Reset Layout) starts with none, and every rearrangement follows the form still active;
  - a form never brings back a side bar or panel the user hid, and never docks a second copy of a window that is in a hidden region or a floating window.
- ⚠ The docked views bind their inner `DataContext` in code, **only while attached**, and set a local `null` on detach. A new view comes with every reopened window, while the tools view model lives as long as the factory. A detached view left bound kept following every later form and stayed subscribed to its grid's events.
- `RevealRegionFor` reveals the bottom panel only for a bottom home: before, "not left" also meant the new right column, so F4 brought back a hidden panel.
- Keys: Properties is F4 in both keymaps. The Toolbox has **no key**: Visual Studio's Ctrl+Alt+X is Exception Settings here. Both are in the View menu and the palette.
- The right-hand column is a new region: `RightDock` (vertical) holding `RightTopTools` and `RightBottomTools`, made only when a preset has right tools, or on demand when a tool's home is there. A saved layout brings it back. The serializer keeps the tree, not alignment or each dock's active child, so the save/restore test compares which dock holds which tool.
- Classic finish (`flat`): the activity bar's width is a style now (`Border.activityBar`), since a local `Width` beat the flat rule. Flat also sets the document tab text to `IdeFg` (Fluent's white selected-tab text was unreadable on the window colour), the status bar text to `IdeStatusBarFg` (Modern's muted greys and blues are pinned for Modern), and a darker debugging orange `#A35200`, about 5:1 with white text where Modern's `#CC6800` is about 3.8:1. `StatusBarSkinTests` reads the bar for all three classic looks.
- The two new windows keep their scroll bar on screen (`AllowAutoHide="False"`): Fluent's bar appears only under the pointer, which hid "More options" and the last checkbox below the fold.

---

# Phase 8: the sweep, then the new default

Ships: Workbench 6 is what a new install shows.

**Task 8.1: literal colours.** 888 of them in 77 AXAML files on the base commit. Start with a counting test that records today's number per file and only lets it fall. Then go in batches: main window and panels, common dialogs, the rest. Text, background and border colours become `Ide*` brushes; colours that carry meaning (syntax, diff, severity) stay, and are listed with a reason.
**Task 8.2: look at every dialog** in Workbench 6, light and dark, at compact size: render each headlessly to a PNG in the scratch folder and read through them. Fixed widths and heights that cut text off are the likely finds.
**Task 8.3: the default.** Change the schema default and `IdeStyle`'s fallback **for a missing setting** to `workbench6`. ⛔ An unknown value still falls back to Modern. A user who already chose a style keeps it. On first start, offer the styles once on the Start Page.
*Gate:* the owner looks at the build and says yes before this task's commit. This is the one change every user sees without asking for it.

**Built on `feat/ide-styles-phase8`** (from master `27c04a36`): Tasks 8.1–8.3, plus the two Light gaps Phase 2 left. What later phases need to know:

- **The count.** `LiteralColourCountTests` counted 765 literals in 83 files on the base commit (the 888 above counted keyed palette entries too; a keyed element is a definition, which is where colours belong). The sweep took it to 163 in 21. After review the counter also counts named colours (`White`; not `Transparent`), which added 23 more, all white text on a coloured fill (186 in 26 files now); every ceiling left carries its reason in the test. A ceiling may only fall: the test fails when a file gains one, and also when it loses one and its ceiling was not lowered. The icon drawings are not counted.
- **What stays literal, and why:** the High Contrast block (fixed by design); Modern's blue status bar text (the classic looks override it in `SkinStyles`); see-through hover on any bar; `Button.primary`'s blue with white text, and the dialogs that copy that pair; badges that are a colour on purpose (error/notification red, the Install green, the Definition and WebView blue); glyphs and markers (breakpoint dots, kind letters, the current-thread arrow, the match pill); the terminal's own ANSI default; the minimaps' drawing; the diff summary chip; the VB6 banner's gradient; Classic finish's debugging orange. ⚠ Colours set in C# code are not counted. Three of them broke against the newly themed views and were fixed after review: the diff rows (now `IdeDiffAddedBg`/`IdeDiffRemovedBg`/`IdeWarningBg`/`IdePanelBg`, `DiffRowThemeTests`), the breadcrumb's text (now `IdeFg`; the kind is in the icon chip), the data tip forcing `#D4D4D4`. Still in code and dark in every theme: the minimap, the breadcrumb's drop-down menu, the terminal palette. ⚠ Settings' "Modified" badges are White on `IdeAccent`, unreadable on High Contrast's yellow accent — predates Phase 8, needs an on-accent text key (follow-up).
- **Code shown in a dialog has its own keys:** `IdeCodeKeyword`, `IdeCodeFunction`, `IdeCodeType`, `IdeCodeVariable`, `IdeCodeConstant`, `IdeCodeString`, `IdeCodeNumber`, `IdeCodeComment`, in all five palettes. Dark is Dark+ exactly; the others were tuned until `SkinPaletteTests.CodeColours_AreReadableOnEverySurface` holds 4.5:1 on `IdeBg`, `IdePanelBg` and `IdeEditorBg` (not `IdeInputBg`: code is not drawn in an input box, and Dark+ would fail it).
- **The two Light gaps.** (1) A fresh start in Light got dark syntax colours: the first editor called `RegisterHighlighting`, which loaded the dark BasicLang file, and `UpdateForTheme` never set `_isRegistered`, so it did it again. It now loads `GetDefinitionForTheme(EditorTheme…)` and `UpdateForTheme` marks itself registered. (2) The semantic colours the language server paints over that were Dark+ in every theme; Light now gets Light+ (`SemanticTokenHighlighter.LightStock`). Both have tests, the first written red.
- **Six dialogs had no buttons.** Inline Variable, Inline Field, Inline Constant, Pull Members Up, Push Members Down and Use Base Type docked their buttons LAST in a DockPanel in a fixed-height window; a DockPanel hands out space in child order, so the buttons were arranged with no height. The buttons are now docked first. `DialogButtonsFitTests` builds every dialog that can be built without services, in Workbench 6, and fails on a visible button outside its window. Found only by rendering: nothing else looked at them.
- **The default, three rules.** A missing or blank setting is Workbench 6 (`IdeStyle.Default`, the schema default, Settings' combo and Reset). An unknown value is still Modern. `StyleManager.Saved(null)` — no settings service at all — stays Modern, so the tests' resets keep meaning Modern. `StyleManager.Current` starts as Modern until settings are read.
- **The offer** is a band at the top of the Start Page, listing `IdeStyle.All` with the one in use marked; it is shown once and the flag `workbench.style.offerShown` is set when it is SHOWN, not when it is answered, so a user who ignores it is not asked again. ⛔ "Shown" means the view's `OnLoaded` (`WelcomeDocumentViewModel.OnStartPageShown`), never the view model's constructor: the view model is a singleton built on every launch, including those that restore a project and show no Start Page, and the first version spent the offer there unseen (found by review; `BuildingTheStartPage_WithoutShowingIt_DoesNotSpendTheOffer`). `TheStartPageOnScreen_ShowsTheBand_AndItsButtonsChooseAStyle` drives the real view. Choosing applies and saves; "Keep this one" saves nothing. `MainWindowRig` marks it seen unless a test asks for a first start, and now puts the style back to Modern before each window (a test that resets settings would otherwise leave Workbench 6 applied for the next).
- ⚠ **The theme default is still Dark** (owner's call, not changed here): a new install gets Workbench 6 in Classic dark, not the grey 6.0 light.
- ⚠ **An existing user who never chose a style moves to Workbench 6 too** — nothing tells them apart from a new install — and a project's layout saved before styles existed is filed under Modern (`StyleLayouts`), so their custom layout does not apply until they switch back. The offer is how they learn of it.

---

# Phase 9: the 6.0 title bar

Ships: Workbench 6 and Visual Basic 6 with their own caption on the main window, or the Windows one if it cannot be made right (D6).

**Task 9.1: spike first**, in scratch: extended client area, drag, double-click, maximised margins, 100/125/150% scaling, two monitors, and Windows 11's snap menu (`WM_NCHITTEST` answering `HTMAXBUTTON`). Write down what works. ⛔ If any of these cannot be made right, stop here and keep the Windows title bar.
**Task 9.2: `ClassicTitleBar.axaml`** and its on/off by style, live; grey when the window is inactive; never in High Contrast, full screen or Zen Mode, and never off Windows.
*By hand:* every item from the spike, again, in the product.

**Built on `feat/ide-styles-phase9`** (from master `3e5a2ba0`). The spike found nothing that cannot be made right, so 9.2 was built. "Tried" below means on this PC (Windows 11 build 26300; monitors 1920×1080 and 2560×1440, both at 100%; auto-hidden taskbar), first in a scratch window and then in the real `MainWindow` over temporary settings, with simulated mouse input going through Windows.

| Item | Result |
|---|---|
| Drag; drag down from maximised; drop on the top edge | Tried, works |
| Double-click | Tried, maximises and restores, the same as with Windows' bar. (The spike's first clicks failed on a normal window too: they were sent from the window's own thread, which was busy with the first click. Send them from another thread.) |
| Alt+F4, system menu, Minimise, Maximise, Close, resize from the top edge | Tried, work |
| Maximised margins | Tried on both monitors: the client area is exactly the work area. Avalonia's own `OffScreenMargin` was 1px short |
| 100% | Tried |
| 125% / 150% | ⚠ **Simulated only** (`WM_DPICHANGED` sent to the window): sizes, margins and hit-testing were right. No monitor here runs at them, and display settings were not changed |
| Two monitors | Tried: drag across, maximise and full screen on each. ⚠ Not with two different scales |
| Snap menu | Tried: opens over Maximise |
| Auto-hidden taskbar over a maximised window | Tried: slides out (it did not with Avalonia's client area, which hangs over the screen's edge) |

- **Windows does the work.** `ClassicTitleBarFrame` only answers `WM_NCHITTEST` (caption, system menu, `HTMAXBUTTON`) and `WM_NCCALCSIZE` when maximised. Dragging, snapping and the system menu are Windows' own.
- **On when the window has the `bevel` class** and is not in Zen Mode. High Contrast already drops that class. Full screen hides the bar but keeps the client area extended.
- ⛔ **`NoChrome` makes Avalonia disable Close in the system menu**, and Alt+F4 and the taskbar's "Close window" go with it. Nothing fails; it was seen in a screenshot of the menu. `KeepCloseEnabled` puts it back after every change of state.
- ⛔ **A press on `HTMAXBUTTON` must be handled**, or Windows draws its own old button, but then Avalonia never sees the press and open menus stay open. The frame sends a press on `HTBORDER` instead, which only Avalonia reacts to.
- The bar is outside the `DockPanel` that zooming scales; inside it, Close would leave the window at 110%.
- Inactive colours are `SkinCaptionInactive` / `SkinCaptionInactiveFg` in both classic palettes, and derived for an imported theme.
- Headless tests (`ClassicTitleBarTests`) send the frame Windows' messages directly. ⚠ They cannot see whether Windows delivers them: re-run the table by hand after an Avalonia upgrade.

---

## Risks across phases

| Risk | Where it is handled |
|---|---|
| A style switch or Reset Layout loses unsaved work | Task 4.1, test first |
| A nested palette silently falls back to Light | Phase 1 Task 2, pixel tests in Task 3 |
| High Contrast loses to a skin | Phase 1 Task 3, two guards with a test each |
| A skin rule restyles every button in every panel | Use `/template/` for caption buttons; already so in the stylesheet |
| The dialog creates something other than what it shows | Task 3.2's matrix, and following the probe |
| A new command no one can reach | `RelayCommandWiringTests`, each phase |
| Someone else pushes to master | Find by quoted text; a fresh branch per phase |
| Phase 5 and 6 together change habits | Separate PRs; the keymap setting; a notice |
