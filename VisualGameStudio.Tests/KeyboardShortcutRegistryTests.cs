using System.Linq;
using NUnit.Framework;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests;

/// <summary>
/// The F1 "Keyboard Shortcuts" dialog and the Settings ▸ Keyboard grid (Decision D4) read the keymap table for the keymap
/// in force (plan Task 6.1). That the window really binds the same keys is <c>KeymapWindowTests</c>' job; this checks the
/// list the two surfaces show.
/// </summary>
[TestFixture]
public class KeyboardShortcutRegistryTests
{
    [TestCase(KeymapKind.VSCode), TestCase(KeymapKind.Original)]
    public void TheListShows_EveryRow_WithTheKeysOfItsOwnKeymap(KeymapKind keymap)
    {
        var shown = KeyboardShortcutRegistry.For(keymap);
        var rows = Keymaps.Table.Where(r => r.Scope != KeyScope.Shown).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(shown.Select(s => s.DisplayName), Is.EqualTo(rows.Select(r => r.DisplayName)));
            Assert.That(shown.Select(s => s.Gesture), Is.EqualTo(rows.Select(r => r.KeysFor(keymap))));
        });
    }

    [Test]
    public void TheTwoKeymaps_ShowDifferentKeys_ForTheContestedCommands()
    {
        string Key(KeymapKind keymap, string command) =>
            KeyboardShortcutRegistry.For(keymap).First(s => s.CommandName == command).DisplayGesture;

        Assert.Multiple(() =>
        {
            Assert.That(Key(KeymapKind.VSCode, "ShowKeyboardShortcutsCommand"), Is.EqualTo("Ctrl+K Ctrl+S"));
            Assert.That(Key(KeymapKind.Original, "ShowKeyboardShortcutsCommand"), Is.EqualTo("F1"));
            Assert.That(Key(KeymapKind.VSCode, "RenameSymbolCommand"), Is.EqualTo("F2, Ctrl+R Ctrl+R"));
            Assert.That(Key(KeymapKind.Original, "RenameSymbolCommand"), Is.EqualTo("Ctrl+R"));
        });
    }

    [Test]
    public void CorrectsKnownWrongEntries_FromTheOldHandMaintainedList()
    {
        // Ctrl+Shift+F5 is Restart Debugging — the old list mislabeled it "Run in External Console".
        foreach (var keymap in new[] { KeymapKind.VSCode, KeymapKind.Original })
        {
            Assert.That(KeyboardShortcutRegistry.Global(keymap).Where(s => s.Gesture == "Ctrl+Shift+F5").Select(s => s.DisplayName),
                Is.EqualTo(new[] { "Restart Debugging" }));
            Assert.That(KeyboardShortcutRegistry.For(keymap).Any(s => s.DisplayName == "Run in External Console"), Is.False,
                "'Run in External Console' was a phantom command with no real binding — it must not appear.");
        }

        var changeSig = KeyboardShortcutRegistry.Global(KeymapKind.Original).Single(s => s.CommandName == "ChangeSignatureCommand");
        Assert.That(changeSig.DisplayGesture, Is.EqualTo("Ctrl+Shift+-"));
    }

    [Test]
    public void TheEditorsOwnKeys_AreListed_ButNotCountedAsWindowBindings()
    {
        var undo = KeyboardShortcutRegistry.For(KeymapKind.VSCode).Single(s => s.CommandName == "UndoCommand");
        Assert.Multiple(() =>
        {
            Assert.That(undo.DisplayGesture, Is.EqualTo("Ctrl+Z"));
            Assert.That(undo.IsGlobalKeyBinding, Is.False);
            Assert.That(KeyboardShortcutRegistry.Global(KeymapKind.VSCode).Any(s => s.CommandName == "UndoCommand"), Is.False);
        });
    }
}
