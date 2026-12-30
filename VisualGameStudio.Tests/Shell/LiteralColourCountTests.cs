using System.Text.RegularExpressions;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// A colour typed into a view (<c>Foreground="#CCCCCC"</c>) ignores the theme and the IDE style: it
/// is the dark patch left on a light window. Text, background and border colours come from the
/// <c>Ide*</c> brushes. This test holds the number of literal colours per file to a ceiling that
/// may only fall: a file may not gain one, and when one is removed the ceiling is lowered to match,
/// so the gain cannot be spent again later.
/// </summary>
/// <remarks>
/// A literal is a <c>#hex</c> value or a named colour (<c>White</c>; not <c>Transparent</c>) in a quoted attribute of
/// an element with no <c>x:Key</c>. Colours set in C# are not seen here. A
/// keyed element is a definition (the palettes), which is where colours belong. The icon drawings
/// are left out: each line is coloured on purpose, and the lines that follow the theme already use
/// <c>IdeIconLine</c>. Phase 8 took the count from 765 in 83 files to what is below; every number
/// left has its reason beside it. Code shown in a dialog uses the <c>IdeCode*</c> keys.
/// </remarks>
[TestFixture]
public class LiteralColourCountTests
{
    private static readonly Regex Tag = new(@"<[A-Za-z][^>]*>", RegexOptions.Compiled);
    private static readonly Regex Literal = new(@"=""\s*#[0-9A-Fa-f]{3,8}\s*""", RegexOptions.Compiled);
    // A named colour ("White", "Gray") ignores the theme just as #hex does. Transparent is not a colour choice.
    private static readonly Regex Word = new(@"=""\s*([A-Za-z]+)\s*""", RegexOptions.Compiled);
    private static readonly HashSet<string> ColourNames = typeof(Avalonia.Media.Colors)
        .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Drawings = { "IdeIcons.axaml", "TemplateIcons.axaml" };

    /// <summary>The most literal colours each file may hold, and why. Lower a number when it falls.</summary>
    private static readonly Dictionary<string, int> Ceiling = new()
    {
        // White letter on the symbol-kind chip (the chip's colour is the kind).
        ["VisualGameStudio.Editor/Controls/BreadcrumbControl.axaml"] = 1,
        // The minimap's own drawing surface.
        ["VisualGameStudio.Editor/Controls/MinimapControl.axaml"] = 1,
        // White count on the badge's fill, which its owner sets (an error red, an accent blue).
        ["VisualGameStudio.Shell/Controls/BadgeControl.axaml"] = 1,
        // The High Contrast block (fixed black, white and yellow by design); Modern's blue status bar text, pinned
        // for Modern (the classic looks override it in SkinStyles); see-through hover on any bar; Button.primary's
        // fixed blue with white text; the activity bar, dark in every palette. Also the palettes' own caption gradients,
        // active and inactive (Phase 9): definitions, but a stop inside a keyed brush has no key of its own.
        ["VisualGameStudio.Shell/Resources/Styles/AppStyles.axaml"] = 115,
        // Classic finish's debugging orange, darker than Modern's so white reads on it.
        ["VisualGameStudio.Shell/Resources/Styles/SkinStyles.axaml"] = 1,
        // "Add to Watch": Button.primary's blue with white text.
        ["VisualGameStudio.Shell/Views/Controls/DataTipPopup.axaml"] = 2,
        // See-through hover, pressed and separators on any bar fill; the error, merge-conflict and notification
        // badges, red with white text.
        ["VisualGameStudio.Shell/Views/Controls/StatusBarControl.axaml"] = 9,
        // ⚠ White on IdeAccent for the "Modified" badges and count: unreadable on High Contrast's yellow accent.
        // Predates Phase 8; needs an on-accent text key in every palette (follow-up).
        ["VisualGameStudio.Shell/Views/Dialogs/SettingsDialog.axaml"] = 3,
        // Button.primary's pair (fill, white text, hover); the destructive Clear button's fill and hover.
        ["VisualGameStudio.Shell/Views/Dialogs/BreakpointConditionDialog.axaml"] = 5,
        // The +/-/~ summary chip, dark in every theme so its glyphs read; the diff minimap's own drawing.
        ["VisualGameStudio.Shell/Views/Dialogs/DiffViewerView.axaml"] = 5,
        // Button.primary's pair.
        ["VisualGameStudio.Shell/Views/Dialogs/FileHistoryWindow.axaml"] = 3,
        // Button.primary's pair.
        ["VisualGameStudio.Shell/Views/Dialogs/FunctionBreakpointDialog.axaml"] = 3,
        // The product banner's gradient, with white text on it.
        ["VisualGameStudio.Shell/Views/Dialogs/NewProjectVb6View.axaml"] = 5,
        // The "Definition" badge, blue with white text.
        ["VisualGameStudio.Shell/Views/Dialogs/RenameDialog.axaml"] = 2,
        // The "WebView" badge, blue with white text.
        ["VisualGameStudio.Shell/Views/Documents/WebViewDocumentView.axaml"] = 2,
        // The "New Project +" tile, blue with a white glyph.
        ["VisualGameStudio.Shell/Views/Documents/WelcomeDocumentView.axaml"] = 2,
        // The error and notification badges, red with white text.
        ["VisualGameStudio.Shell/Views/MainWindow.axaml"] = 4,
        // Breakpoint glyphs: red and orange dots, a kind marker.
        ["VisualGameStudio.Shell/Views/Panels/BreakpointsView.axaml"] = 5,
        // The Install and Update buttons, green with white text.
        ["VisualGameStudio.Shell/Views/Panels/ExtensionsView.axaml"] = 2,
        // The match-highlight pill, amber with black text.
        ["VisualGameStudio.Shell/Views/Panels/FindInFilesView.axaml"] = 2,
        // White letter on the current-branch marker's fill.
        ["VisualGameStudio.Shell/Views/Panels/GitBranchesView.axaml"] = 1,
        // White status letter (M/A/D) on its status colour.
        ["VisualGameStudio.Shell/Views/Panels/GitChangesView.axaml"] = 2,
        // The error badge, red with a white cross.
        ["VisualGameStudio.Shell/Views/Panels/ProblemsView.axaml"] = 2,
        // The B/M/C/F/N kind letters.
        ["VisualGameStudio.Shell/Views/Panels/SolutionExplorerView.axaml"] = 5,
        // The terminal's own default background and text, the ANSI palette's.
        ["VisualGameStudio.Shell/Views/Panels/TerminalView.axaml"] = 4,
        // The current-thread arrow, a marker.
        ["VisualGameStudio.Shell/Views/Panels/ThreadsView.axaml"] = 1,
    };

    [Test]
    public void NoViewGainsALiteralColour_AndEveryFallIsKept()
    {
        var actual = CountAll();
        var problems = new List<string>();

        foreach (var (file, count) in actual)
        {
            var ceiling = Ceiling.GetValueOrDefault(file);
            if (count > ceiling)
                problems.Add($"{file}: {count} literal colours, at most {ceiling} allowed. Use an Ide* brush.");
            else if (count < ceiling)
                problems.Add($"{file}: down to {count} from {ceiling}. Lower its ceiling to {count}.");
        }

        foreach (var (file, ceiling) in Ceiling)
            if (!actual.ContainsKey(file))
                problems.Add($"{file}: has none left (or is gone). Remove its ceiling of {ceiling}.");

        Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
    }

    [Test]
    public void TheCounter_SeesALiteral_AndSkipsADefinition()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Count("""<TextBlock Foreground="#CCCCCC" Background="#1E1E1E"/>"""), Is.EqualTo(2));
            Assert.That(Count("""<Setter Property="Foreground" Value="#569CD6"/>"""), Is.EqualTo(1));
            Assert.That(Count("""<SolidColorBrush x:Key="IdeFg" Color="#CCCCCC"/>"""), Is.EqualTo(0));
            Assert.That(Count("""<TextBlock Foreground="{DynamicResource IdeFg}"/>"""), Is.EqualTo(0));
            Assert.That(Count("""<TextBlock Foreground="White" Background="Transparent" Text="Center"/>"""), Is.EqualTo(1),
                "a named colour counts; Transparent and words that are not colours do not");
        });
    }

    internal static int Count(string axaml)
    {
        var n = 0;
        foreach (Match tag in Tag.Matches(axaml))
        {
            if (tag.Value.Contains("x:Key=", StringComparison.Ordinal)) continue;
            n += Literal.Matches(tag.Value).Count;
            foreach (Match word in Word.Matches(tag.Value))
            {
                var name = word.Groups[1].Value;
                if (!name.Equals("Transparent", StringComparison.OrdinalIgnoreCase) && ColourNames.Contains(name)) n++;
            }
        }
        return n;
    }

    private static Dictionary<string, int> CountAll()
    {
        var root = RepoRoot();
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var project in new[] { "VisualGameStudio.Shell", "VisualGameStudio.Editor" })
        {
            foreach (var path in Directory.EnumerateFiles(Path.Combine(root, project), "*.axaml", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (rel.Contains("/bin/") || rel.Contains("/obj/")) continue;
                if (Drawings.Contains(Path.GetFileName(path))) continue;
                var n = Count(File.ReadAllText(path));
                if (n > 0) result[rel] = n;
            }
        }
        return result;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "VisualGameStudio.Shell"))
                && Directory.Exists(Path.Combine(dir.FullName, "VisualGameStudio.Editor")))
                return dir.FullName;
        throw new DirectoryNotFoundException("could not locate the repository root from the test directory");
    }
}
