using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.Views.Dialogs;
using MainWindow = VisualGameStudio.Shell.Views.MainWindow;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The keys the REAL main window builds (plan Phase 6). This replaces the old check that compared the shortcut list with
/// the AXAML: the AXAML lists no keys any more, so the list is compared with the bindings the window really made.
/// </summary>
[TestFixture]
public class KeymapWindowTests
{
    private static string Canonical(KeyGesture g) => KeymapDisplay.Raw(g);

    private static void SetKeymap(MainWindowRig rig, MainWindow window, KeymapKind keymap)
    {
        rig.Settings.Set(Keymaps.SettingKey, Keymaps.ToSetting(keymap), SettingsScope.User);
        MainWindowRig.Pump(window);
    }

    [AvaloniaTest]
    public void TheWindow_BindsExactlyTheKeysOfTheKeymapInForce_AndFollowsTheSettingLive()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        MainWindowRig.Pump(window);

        foreach (var keymap in new[] { KeymapKind.VSCode, KeymapKind.Original, KeymapKind.VSCode })
        {
            SetKeymap(rig, window, keymap);
            var applied = window.AppliedKeymap!;

            var expectedSingles = Keymaps.Table.Where(r => r.Scope == KeyScope.Window)
                .SelectMany(r => r.ChordsFor(keymap).Where(k => k.Count == 1)
                    .Select(k => $"{Canonical(KeyGesture.Parse(k[0]))}={r.CommandName}:{r.Parameter}"))
                .OrderBy(s => s, StringComparer.Ordinal).ToList();
            var builtSingles = window.KeyBindings
                .Select(b => $"{Canonical(b.Gesture!)}={CommandName(rig.Shell, b.Command)}:{b.CommandParameter}")
                .OrderBy(s => s, StringComparer.Ordinal).ToList();

            var expectedChords = Keymaps.Table.Where(r => r.Scope == KeyScope.Window)
                .SelectMany(r => r.ChordsFor(keymap).Where(k => k.Count == 2).Select(k => KeymapDisplay.Keys(string.Join(" ", k))))
                .OrderBy(s => s, StringComparer.Ordinal).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(applied.Keymap, Is.EqualTo(keymap));
                Assert.That(applied.Missing, Is.Empty, "rows whose command the window could not find");
                Assert.That(builtSingles, Is.EqualTo(expectedSingles), $"{keymap}: one-key bindings");
                Assert.That(applied.Chords.Chords.Select(c => c.Display).OrderBy(s => s, StringComparer.Ordinal), Is.EqualTo(expectedChords),
                    $"{keymap}: chords");
            });
        }
    }

    /// <summary>The known gap from before Phase 6: the File menu showed these and nothing answered.</summary>
    [AvaloniaTest]
    public void CtrlShiftN_AndCtrlShiftO_ReachTheirCommands()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        MainWindowRig.Pump(window);

        ICommand? Bound(Key key) => Unwrap(window.KeyBindings
            .SingleOrDefault(b => b.Gesture!.Key == key && b.Gesture.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))?.Command);

        Assert.Multiple(() =>
        {
            Assert.That(Bound(Key.N), Is.SameAs(rig.Shell.NewProjectCommand));
            Assert.That(Bound(Key.O), Is.SameAs(rig.Shell.OpenProjectCommand));
        });
    }

    /// <summary>
    /// Plan Task 6.2's own test: one real editor, Ctrl+K Ctrl+S opens the shortcuts and types nothing. Ctrl+S alone is
    /// Save, so the file is left with an unsaved change to prove the chord's second key did not ALSO save it. A letter
    /// typed before and after proves the editor had the keyboard throughout.
    /// </summary>
    [AvaloniaTest]
    public async Task CtrlK_CtrlS_InARealEditor_OpensTheShortcuts_AndNeitherTypesNorSaves()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        var file = Path.Combine(Path.GetTempPath(), "vgs-chord-" + Guid.NewGuid().ToString("N") + ".bas");
        File.WriteAllText(file, "");
        var mainWindowBefore = App.MainWindow;
        SetAppMainWindow(window); // the command opens its dialog over App.MainWindow
        try
        {
            var document = await rig.OpenAsync(file);
            var editor = FocusEditor(window);

            window.KeyTextInput("a");
            window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
            MainWindowRig.Pump(window);
            var statusWhileWaiting = rig.Shell.StatusText;
            window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, "s");
            MainWindowRig.Pump(window);
            var dialog = window.OwnedWindows.OfType<KeyboardShortcutsDialog>().SingleOrDefault();
            var listed = (dialog?.DataContext as VisualGameStudio.Shell.ViewModels.Dialogs.KeyboardShortcutsViewModel)?.FilteredEntries
                .FirstOrDefault(e => e.Command == "Keyboard Shortcuts...")?.Keybinding;
            dialog?.Close();
            MainWindowRig.Pump(window);

            editor.TextArea.Focus();
            window.KeyTextInput("b");
            MainWindowRig.Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(statusWhileWaiting, Does.Contain("Ctrl+K").And.Contain("second key"));
                Assert.That(dialog, Is.Not.Null, "Ctrl+K Ctrl+S opens Keyboard Shortcuts");
                Assert.That(listed, Is.EqualTo("Ctrl+K Ctrl+S"), "the dialog lists the keys of the keymap in force");
                Assert.That(editor.Text, Is.EqualTo("ab"), "the chord's keys typed nothing into the file");
                Assert.That(document.IsDirty, Is.True, "Ctrl+S as a chord's second key must not also Save");
                Assert.That(File.ReadAllText(file), Is.Empty);
            });
        }
        finally
        {
            SetAppMainWindow(mainWindowBefore);
            ForgetTheEdits(rig);
            File.Delete(file);
        }
    }

    /// <summary>
    /// A chord's second key with no Ctrl or Alt also TYPES a character; the window must swallow that too. Ctrl+K X is no
    /// command, so this also shows a miss ends the wait, says so, and the next key is ordinary again.
    /// </summary>
    [AvaloniaTest]
    public async Task APlainSecondKey_IsNotTypedEither_EvenWhenItMakesNoChord()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        var file = Path.Combine(Path.GetTempPath(), "vgs-chord-" + Guid.NewGuid().ToString("N") + ".bas");
        File.WriteAllText(file, "");
        try
        {
            await rig.OpenAsync(file);
            var editor = FocusEditor(window);

            window.KeyTextInput("a");
            window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
            window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, "x");
            window.KeyTextInput("x");
            MainWindowRig.Pump(window);
            var status = rig.Shell.StatusText;
            window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
            window.KeyTextInput("b");
            MainWindowRig.Pump(window);

            Assert.Multiple(() =>
            {
                Assert.That(editor.Text, Is.EqualTo("ab"));
                Assert.That(status, Does.Contain("Ctrl+K X"));
                Assert.That(window.AppliedKeymap!.Chords.IsWaiting, Is.False);
            });
        }
        finally
        {
            ForgetTheEdits(rig);
            File.Delete(file);
        }
    }

    /// <summary>
    /// The test typed into the file; closing the window would then ask about the unsaved change (measured: the question's
    /// layout throws in the headless app once the test has ended). These tests are about keys, not that question.
    /// </summary>
    private static void ForgetTheEdits(MainWindowRig rig)
    {
        foreach (var tab in rig.OpenTabs) tab.IsDirty = false;
    }

    private static TextEditor FocusEditor(Window window)
    {
        MainWindowRig.Pump(window);
        var editor = window.GetVisualDescendants().OfType<TextEditor>().First(e => e.IsEffectivelyVisible);
        editor.TextArea.Focus();
        MainWindowRig.Pump(window);
        return editor;
    }

    /// <summary>The terminal keeps Ctrl+R (plan Task 6.2): with the terminal focused it never starts a chord.</summary>
    [AvaloniaTest]
    public void CtrlR_InTheTerminal_IsTheShells()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        rig.Shell.ShowTerminalCommand.Execute(null);
        MainWindowRig.Pump(window);
        var terminal = window.GetVisualDescendants().OfType<VisualGameStudio.Shell.Views.Panels.TerminalView>().FirstOrDefault(t => t.IsEffectivelyVisible);
        if (terminal == null) Assert.Inconclusive("the terminal view did not appear in the headless window");
        var focusable = terminal!.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Focusable) ?? terminal;
        focusable.Focus();
        MainWindowRig.Pump(window);

        window.KeyPress(Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
        var waitingInTerminal = window.AppliedKeymap!.Chords.IsWaiting;

        Assert.That(waitingInTerminal, Is.False, "Ctrl+R in the terminal must go to the shell, not start a chord");
    }

    [AvaloniaTest]
    public void TheMenus_ShowTheKeysOfTheKeymapInForce_TwoKeyOnesIncluded()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        MainWindowRig.Pump(window);

        string? Hint(ICommand command) =>
            KeymapBinder.MenuItemsOf(window).Where(i => ReferenceEquals(i.Command, command)).Select(MenuKeyHints.GetHint).FirstOrDefault();

        var vsCode = (Hint(rig.Shell.ShowKeyboardShortcutsCommand), Hint(rig.Shell.NewProjectCommand), Hint(rig.Shell.RenameSymbolCommand));
        SetKeymap(rig, window, KeymapKind.Original);
        var original = (Hint(rig.Shell.ShowKeyboardShortcutsCommand), Hint(rig.Shell.NewProjectCommand), Hint(rig.Shell.RenameSymbolCommand));

        Assert.Multiple(() =>
        {
            Assert.That(vsCode, Is.EqualTo(("Ctrl+K Ctrl+S", "Ctrl+Shift+N", "F2, Ctrl+R Ctrl+R")));
            Assert.That(original, Is.EqualTo(("F1", "Ctrl+Shift+N", "Ctrl+R")));
            Assert.That(KeymapBinder.MenuItemsOf(window).Where(i => i.InputGesture != null).Select(i => i.Header?.ToString()), Is.Empty,
                "no menu item keeps a key of its own; the table is the only list");
        });
    }

    /// <summary>
    /// The Command Palette names keys too, and had its own hand-written list (Ctrl+W shown, nothing bound). It reads the
    /// table now: every key it names is the table's key for that command in the keymap in force.
    /// </summary>
    [AvaloniaTest]
    public void ThePalette_NamesTheKeysOfTheKeymapInForce()
    {
        using var rig = new MainWindowRig();

        Dictionary<string, string?> Palette(KeymapKind keymap)
        {
            rig.Shell.ActiveKeymap = keymap;
            var palette = new VisualGameStudio.Shell.ViewModels.Dialogs.CommandPaletteViewModel();
            palette.RegisterCommands(rig.Shell);
            var items = (System.Collections.IEnumerable)typeof(VisualGameStudio.Shell.ViewModels.Dialogs.CommandPaletteViewModel)
                .GetField("_allCommands", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(palette)!;
            return items.Cast<VisualGameStudio.Shell.ViewModels.Dialogs.CommandPaletteItem>()
                .GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First().Shortcut);
        }

        var vsCode = Palette(KeymapKind.VSCode);
        var original = Palette(KeymapKind.Original);
        var everyKeyTheTableKnows = Enum.GetValues<KeymapKind>()
            .SelectMany(k => Keymaps.Table.Select(r => KeymapDisplay.Keys(r.KeysFor(k)))).Where(s => s.Length > 0).ToHashSet();

        Assert.Multiple(() =>
        {
            Assert.That(vsCode["Keyboard Shortcuts..."], Is.EqualTo("Ctrl+K Ctrl+S"));
            Assert.That(original["Keyboard Shortcuts..."], Is.EqualTo("F1"));
            Assert.That(vsCode["Close Editor"], Is.EqualTo("Ctrl+W"));
            Assert.That(original["Close Editor"], Is.Null, "the original keys never had one");
            Assert.That(vsCode.Values.Concat(original.Values).OfType<string>().Where(k => !everyKeyTheTableKnows.Contains(k)), Is.Empty,
                "a key the palette names that the table does not give");
        });
    }

    /// <summary>The hint is drawn where the theme draws a menu item's key, for one key or two.</summary>
    [AvaloniaTest]
    public void AMenuItem_DrawsItsHint_InTheThemesKeyText()
    {
        var item = new MenuItem { Header = "Shortcuts" };
        MenuKeyHints.SetHint(item, "Ctrl+K Ctrl+S");
        var window = new Window { Content = new StackPanel { Children = { item } } };
        window.Show();
        MainWindowRig.Pump(window);
        var drawn = item.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "PART_InputGestureText")?.Text;
        MenuKeyHints.SetHint(item, null);
        var cleared = item.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Name == "PART_InputGestureText")?.Text;
        window.Close();

        Assert.That((drawn, cleared), Is.EqualTo(("Ctrl+K Ctrl+S", "")));
    }

    /// <summary>On the first start after the update it is said; nothing says it again.</summary>
    [AvaloniaTest]
    public void TheKeysChangedNotice_IsShownOnce()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow(firstStart: true); // opening the window says it
        MainWindowRig.Pump(window);
        rig.Shell.ShowKeymapNoticeOnce();
        MainWindowRig.Pump(window);

        var said = rig.Shell.StatusBar.Notifications.Where(n => n.Message.Contains("follow VS Code")).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(said, Has.Count.EqualTo(1), "said once; asking again says nothing");
            Assert.That(said[0].Message, Does.Contain("original"), "it says how to get the old keys back");
            Assert.That(rig.Settings.Get(Keymaps.NoticeShownKey, false, SettingsScope.User), Is.True);
        });
    }

    [AvaloniaTest]
    public void TheNoticesButton_SwitchesToTheOriginalKeys_AtOnce()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        MainWindowRig.Pump(window);
        rig.Settings.Set(Keymaps.NoticeShownKey, false, SettingsScope.User); // as on the first start after the update
        NotificationEventArgs? toast = null;
        rig.Shell.NotificationRequested += (_, e) => toast = e;
        rig.Shell.ShowKeymapNoticeOnce();

        var button = toast?.Actions?.SingleOrDefault(a => a.Label == "Use the original keys");
        Assert.That(button, Is.Not.Null);
        button!.Callback();
        MainWindowRig.Pump(window);

        Assert.Multiple(() =>
        {
            Assert.That(toast!.AutoDismiss, Is.False, "a notice with buttons stays until it is answered");
            Assert.That(window.AppliedKeymap!.Keymap, Is.EqualTo(KeymapKind.Original));
            Assert.That(rig.Settings.Get(Keymaps.SettingKey, "", SettingsScope.User), Is.EqualTo("original"));
        });
    }

    [AvaloniaTest]
    public void SomeoneWhoChoseTheOriginalKeys_IsNotTold()
    {
        using var rig = new MainWindowRig();
        var settings = rig.Mock<ISettingsService>();
        settings.Setup(s => s.Get(Keymaps.SettingKey, It.IsAny<string>(), It.IsAny<SettingsScope>())).Returns("original");
        var told = 0;
        rig.Shell.NotificationRequested += (_, _) => told++;

        rig.Shell.ShowKeymapNoticeOnce();

        Assert.Multiple(() =>
        {
            Assert.That(rig.Shell.ActiveKeymap, Is.EqualTo(KeymapKind.Original));
            Assert.That(told, Is.Zero);
            settings.Verify(s => s.Set(Keymaps.NoticeShownKey, true, SettingsScope.User), Times.Once, "remembered, so it is never asked again");
        });
    }

    private static ICommand? Unwrap(ICommand? command) =>
        command is KeymapBinder.UnlessWaitingForASecondKey guarded ? guarded.Inner : command;

    private static string? CommandName(MainWindowViewModel vm, ICommand? command) =>
        typeof(MainWindowViewModel).GetProperties()
            .FirstOrDefault(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && ReferenceEquals(p.GetValue(vm), Unwrap(command)))?.Name;

    private static void SetAppMainWindow(Window? window) =>
        typeof(App).GetProperty(nameof(App.MainWindow))!.SetValue(null, window);
}
