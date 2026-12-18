using System.Collections.Generic;
using System.Linq;
using VisualGameStudio.Shell.Services;

namespace VisualGameStudio.Shell.ViewModels.Dialogs;

/// <summary>
/// One keyboard-shortcut entry for the F1 "Keyboard Shortcuts" dialog and the Settings ▸ Keyboard
/// grid. Both surfaces are honest, read-only references (Decision D4): the shortcut text comes from
/// the keymap the window really bound, not a hand-maintained parallel list.
/// </summary>
public sealed class ShortcutInfo
{
    /// <summary>Grouping bucket shown/searched in the F1 dialog (File, Edit, Debug, …).</summary>
    public string Category { get; init; } = "";

    /// <summary>Human-readable command name (e.g. "Restart Debugging").</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>The bound command's property name on the main window's view model (e.g. "RestartDebuggingCommand").</summary>
    public string CommandName { get; init; } = "";

    /// <summary>
    /// The keys in the table's raw token form (<c>"Ctrl+Shift+OemMinus"</c>, a chord <c>"Ctrl+K Ctrl+S"</c>, more than
    /// one key separated by <c>;</c>). Empty when the command has no key in this keymap.
    /// </summary>
    public string Gesture { get; init; } = "";

    /// <summary>True when the window binds the key (a key binding or a chord); false for keys the editor owns, and for
    /// keys only shown beside a menu item.</summary>
    public bool IsGlobalKeyBinding { get; init; }

    /// <summary>The keys humanized for display, e.g. "Ctrl+Shift+-", "F2, Ctrl+R Ctrl+R".</summary>
    public string DisplayGesture => KeymapDisplay.Keys(Gesture);
}

/// <summary>
/// The shortcut reference for the F1 dialog and the Settings grid: <see cref="Keymaps.Table"/> read for one keymap
/// (plan Task 6.1). The table is the source; this only shapes it. Callers pass the keymap the window is using — there is
/// no static "current keymap" here, so two windows or two tests can never disagree through it.
/// </summary>
public static class KeyboardShortcutRegistry
{
    /// <summary>The window-bound keys of <paramref name="keymap"/>: every row the window answers, with its keys.</summary>
    public static IReadOnlyList<ShortcutInfo> Global(KeymapKind keymap) =>
        For(keymap).Where(s => s.IsGlobalKeyBinding && s.Gesture.Length > 0).ToList();

    public static IReadOnlyList<ShortcutInfo> For(KeymapKind keymap) =>
        Keymaps.Table
            .Where(e => e.Scope != KeyScope.Shown)
            .Select(e => new ShortcutInfo
            {
                Category = e.Category,
                DisplayName = e.DisplayName,
                CommandName = e.CommandName,
                Gesture = e.KeysFor(keymap),
                IsGlobalKeyBinding = e.Scope == KeyScope.Window,
            })
            .ToList();

    /// <summary>See <see cref="KeymapDisplay.HumanizeGesture"/>.</summary>
    public static string HumanizeGesture(string gesture) => KeymapDisplay.HumanizeGesture(gesture);
}
