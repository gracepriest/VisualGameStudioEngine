using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;
using Avalonia.Input;
using NUnit.Framework;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The keymap table (plan Task 6.1, spec §5.7) is the one place a key is written. These read the table alone: no clash
/// in either keymap, nothing that had a key loses it, every key parses, and the rows the spec promised are there.
/// </summary>
[TestFixture]
public class KeymapTableTests
{
    private static readonly KeymapKind[] Both = { KeymapKind.VSCode, KeymapKind.Original };

    /// <summary>Every key one keymap gives, with the row it belongs to; "Shown" rows only repeat another row's key.</summary>
    private static IEnumerable<(string Key, KeymapEntry Row)> KeysOf(KeymapKind keymap) =>
        Keymaps.Table.Where(r => r.Scope != KeyScope.Shown)
            .SelectMany(r => r.ChordsFor(keymap).Select(k => (string.Join(" ", k.Select(Canonical)), r)));

    /// <summary>One spelling per key, so "Shift+Alt+Enter" and "Alt+Shift+Enter" are seen to be the same key.</summary>
    private static string Canonical(string gesture) => KeymapDisplay.Raw(KeyGesture.Parse(gesture));

    [TestCaseSource(nameof(Both))]
    public void NoTwoCommands_ShareAKey(KeymapKind keymap)
    {
        var clashes = KeysOf(keymap).GroupBy(k => k.Key)
            .Where(g => g.Select(k => (k.Row.CommandName, k.Row.Parameter)).Distinct().Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(k => k.Row.DisplayName))}")
            .ToList();
        Assert.That(clashes, Is.Empty);
    }

    /// <summary>A one-key binding on Ctrl+K would fire and ALSO start the chord; the prefix has to belong to the chords alone.</summary>
    [TestCaseSource(nameof(Both))]
    public void NoOneKeyShortcut_IsAlsoTheStartOfAChord(KeymapKind keymap)
    {
        var keys = KeysOf(keymap).ToList();
        var prefixes = keys.Where(k => k.Key.Contains(' ')).Select(k => k.Key.Split(' ')[0]).ToHashSet();
        Assert.That(keys.Where(k => prefixes.Contains(k.Key)).Select(k => $"{k.Key}: {k.Row.DisplayName}"), Is.Empty);
    }

    [TestCaseSource(nameof(Both))]
    public void EveryKey_Parses_AndEveryChord_IsTwoKeysAfterAKnownPrefix(KeymapKind keymap)
    {
        var bad = new List<string>();
        foreach (var row in Keymaps.Table)
        foreach (var chord in row.ChordsFor(keymap))
        {
            try
            {
                foreach (var gesture in chord) KeyGesture.Parse(gesture);
            }
            catch (Exception ex)
            {
                bad.Add($"{row.DisplayName}: {string.Join(" ", chord)} ({ex.Message})");
                continue;
            }

            if (chord.Count > 2 || (chord.Count == 2 && !Keymaps.ChordPrefixes.Contains(Canonical(chord[0]))))
                bad.Add($"{row.DisplayName}: {string.Join(" ", chord)}");
        }

        Assert.That(bad, Is.Empty);
    }

    /// <summary>
    /// Nobody's shortcut just disappears (plan Task 6.1): a command with a key in the original keymap has one in VS Code's,
    /// or another command that does the same job has one (spec §5.7, "the rest by their own show keys").
    /// </summary>
    [Test]
    public void EveryCommand_WithAnOriginalKey_StillHasAKey()
    {
        var lost = Keymaps.Table
            .Where(r => r.Original.Length > 0 && r.VSCode.Length == 0)
            .Where(r => !Keymaps.CoveredInVSCodeBy.TryGetValue(r.CommandName, out var by)
                        || !Keymaps.Table.Any(o => o.CommandName == by && o.VSCode.Length > 0))
            .Select(r => r.DisplayName);
        Assert.That(lost, Is.Empty);
    }

    [Test]
    public void EveryRow_NamesACommandTheMainWindowHas()
    {
        var missing = Keymaps.Table.Select(r => r.CommandName).Distinct()
            .Where(c => !typeof(ICommand).IsAssignableFrom(typeof(MainWindowViewModel).GetProperty(c)?.PropertyType));
        Assert.That(missing, Is.Empty);
    }

    /// <summary>The File menu showed these keys for a long time and nothing answered them (the Phase 6 brief's known gap).</summary>
    [TestCase("NewProjectCommand", "Ctrl+Shift+N")]
    [TestCase("OpenProjectCommand", "Ctrl+Shift+O")]
    [TestCase("OpenFileCommand", "Ctrl+O")]
    public void TheKeysTheFileMenuShowed_AreBound_InBothKeymaps(string command, string key)
    {
        var row = Keymaps.Table.Single(r => r.CommandName == command);
        Assert.Multiple(() =>
        {
            Assert.That(row.Scope, Is.EqualTo(KeyScope.Window));
            Assert.That(row.Original, Is.EqualTo(key));
            Assert.That(row.VSCode, Is.EqualTo(key));
        });
    }

    /// <summary>Spec §5.7, the table the owner signed: what each contested key does in the VS Code keymap.</summary>
    [TestCase("Ctrl+B", "ToggleSideBarCommand")]
    [TestCase("Ctrl+J", "TogglePanelCommand")]
    [TestCase("Ctrl+OemPipe", "SplitEditorRightCommand")]
    [TestCase("Ctrl+Shift+E", "ShowSolutionExplorerCommand")]
    [TestCase("Ctrl+Shift+G", "ShowSourceControlCommand")]
    [TestCase("Ctrl+Shift+X", "ShowExtensionsCommand")]
    [TestCase("Ctrl+Shift+M", "ShowProblemsCommand")]
    [TestCase("Ctrl+Shift+D", "ShowDebugPanelCommand")]
    [TestCase("Ctrl+Shift+U", "ShowOutputCommand")]
    [TestCase("F2", "RenameSymbolCommand")]
    [TestCase("Ctrl+R Ctrl+R", "RenameSymbolCommand")]
    [TestCase("Ctrl+R Ctrl+E", "EncapsulateFieldCommand")]
    [TestCase("Ctrl+R Ctrl+C", "GenerateConstructorCommand")]
    [TestCase("Ctrl+R Ctrl+I", "ExtractInterfaceCommand")]
    [TestCase("Ctrl+R Ctrl+M", "ExtractMethodCommand")]
    [TestCase("Ctrl+R Ctrl+N", "InlineMethodCommand")]
    [TestCase("Ctrl+R Ctrl+V", "IntroduceVariableCommand")]
    [TestCase("Ctrl+R Ctrl+T", "MoveTypeToFileCommand")]
    [TestCase("Ctrl+R Ctrl+O", "ChangeSignatureCommand")]
    [TestCase("Ctrl+Alt+L", "NextBookmarkCommand")]
    [TestCase("Ctrl+Alt+J", "PreviousBookmarkCommand")]
    [TestCase("Ctrl+Alt+K", "ToggleBookmarkCommand")]
    [TestCase("Ctrl+D1", "FocusEditorGroupCommand")]
    [TestCase("Ctrl+D0", "FocusSolutionExplorerCommand")]
    [TestCase("Ctrl+Alt+V", "ShowVariablesCommand")]
    [TestCase("Ctrl+K Z", "ToggleZenModeCommand")]
    [TestCase("Ctrl+K Ctrl+W", "ToggleWhitespaceCommand")]
    [TestCase("F1", "OpenCommandPaletteCommand")]
    [TestCase("Ctrl+K Ctrl+S", "ShowKeyboardShortcutsCommand")]
    [TestCase("Alt+Left", "NavigateBackCommand")]
    [TestCase("Alt+Right", "NavigateForwardCommand")]
    [TestCase("Ctrl+N", "NewFileCommand")]
    [TestCase("Ctrl+O", "OpenFileCommand")]
    [TestCase("Ctrl+W", "CloseEditorCommand")]
    public void TheVSCodeKeymap_FollowsTheSpecTable(string key, string command)
    {
        var owner = KeysOf(KeymapKind.VSCode).Where(k => k.Key == string.Join(" ", key.Split(' ').Select(Canonical)))
            .Select(k => k.Row.CommandName).Distinct().ToList();
        Assert.That(owner, Is.EqualTo(new[] { command }));
    }

    /// <summary>Keys the spec frees in VS Code's keymap: they used to run something, and now answer nothing (or the editor).</summary>
    [TestCase("Ctrl+Shift+I"), TestCase("Ctrl+Shift+V"), TestCase("Ctrl+Shift+T"), TestCase("Ctrl+Shift+OemMinus"),
     TestCase("Shift+F2"), TestCase("Ctrl+K"), TestCase("Ctrl+R"), TestCase("Ctrl+Shift+Z"), TestCase("Ctrl+Shift+W"),
     TestCase("Ctrl+D4"), TestCase("Ctrl+D5")]
    public void TheVSCodeKeymap_LeavesTheseKeysFree(string key) =>
        Assert.That(KeysOf(KeymapKind.VSCode).Where(k => k.Key == Canonical(key)).Select(k => k.Row.DisplayName), Is.Empty);

    [TestCase("vscode", KeymapKind.VSCode)]
    [TestCase("original", KeymapKind.Original)]
    [TestCase("Original ", KeymapKind.Original)]
    [TestCase("", KeymapKind.VSCode)]
    [TestCase(null, KeymapKind.VSCode)]
    [TestCase("emacs", KeymapKind.VSCode)]
    public void TheSetting_ReadsAsAKeymap(string? value, KeymapKind expected) =>
        Assert.That(Keymaps.Parse(value), Is.EqualTo(expected));

    /// <summary>The settings schema lives where the Shell cannot be seen, so its list is a copy: it must name exactly these.</summary>
    [Test]
    public void TheSettingsSchema_OffersExactlyTheKeymaps_WithVSCodeTheDefault()
    {
        var home = Path.Combine(Path.GetTempPath(), "vgs-keymap-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        try
        {
            using var service = new SettingsService(home);
            var schema = service.GetPropertySchema(Keymaps.SettingKey)!;
            Assert.Multiple(() =>
            {
                Assert.That(schema.Enum, Is.EquivalentTo(Enum.GetValues<KeymapKind>().Select(Keymaps.ToSetting)));
                Assert.That(schema.Default, Is.EqualTo(Keymaps.ToSetting(KeymapKind.VSCode)));
                Assert.That(Enum.GetValues<KeymapKind>().Select(k => Keymaps.Parse(Keymaps.ToSetting(k))), Is.EqualTo(Enum.GetValues<KeymapKind>()));
            });
        }
        finally
        {
            try { Directory.Delete(home, true); } catch (IOException) { }
        }
    }

    [TestCase("Ctrl+Shift+OemMinus", "Ctrl+Shift+-")]
    [TestCase("Ctrl+OemPeriod", "Ctrl+.")]
    [TestCase("Ctrl+OemTilde", "Ctrl+`")]
    [TestCase("Ctrl+OemPlus", "Ctrl++")]
    [TestCase("Ctrl+OemPipe", "Ctrl+\\")]
    [TestCase("Ctrl+D1", "Ctrl+1")]
    [TestCase("Ctrl+Shift+D0", "Ctrl+Shift+0")]
    [TestCase("Ctrl+K Ctrl+S", "Ctrl+K Ctrl+S")]
    [TestCase("F2; Ctrl+R Ctrl+R", "F2, Ctrl+R Ctrl+R")]
    [TestCase("Shift+Alt+Enter", "Shift+Alt+Enter")]
    [TestCase("", "")]
    public void AKey_ReadsAsAPersonWouldWriteIt(string raw, string shown) =>
        Assert.That(KeymapDisplay.Keys(raw), Is.EqualTo(shown));
}
