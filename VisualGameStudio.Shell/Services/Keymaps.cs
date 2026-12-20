using System;
using System.Collections.Generic;
using System.Linq;

namespace VisualGameStudio.Shell.Services;

/// <summary>Which set of keys the IDE answers to (<c>workbench.keymap</c>, plan Phase 6).</summary>
public enum KeymapKind
{
    /// <summary>VS Code's keys: the default from Phase 6 (owner decision D5).</summary>
    VSCode,

    /// <summary>The keys this IDE had before Phase 6.</summary>
    Original,
}

/// <summary>Who answers a key: what the window binds, and what it only shows.</summary>
public enum KeyScope
{
    /// <summary>The window binds it: a <c>KeyBinding</c>, or a chord the <see cref="ChordResolver"/> fires.</summary>
    Window,

    /// <summary>The code editor owns the key (Undo, Copy, Toggle Comment …): shown, never bound by the window.</summary>
    Editor,

    /// <summary>
    /// Shown beside a menu item whose key another row binds (Continue is F5, which Start Debugging answers) or the system
    /// answers (Exit, Alt+F4). Never bound, and left out of the clash checks.
    /// </summary>
    Shown,
}

/// <summary>
/// One command and its keys in each keymap. A key is one Avalonia gesture (<c>Ctrl+Shift+B</c>) or a chord of two
/// separated by a space (<c>Ctrl+K Ctrl+S</c>); a command with more than one key lists them separated by <c>;</c>.
/// </summary>
public sealed record KeymapEntry(
    string Category,
    string DisplayName,
    string CommandName,
    string Original,
    string VSCode,
    KeyScope Scope = KeyScope.Window,
    string? Parameter = null)
{
    /// <summary>The raw key text for <paramref name="keymap"/>; empty when the command has no key there.</summary>
    public string KeysFor(KeymapKind keymap) => keymap == KeymapKind.Original ? Original : VSCode;

    /// <summary>Each key for <paramref name="keymap"/>: one gesture, or the two gestures of a chord.</summary>
    public IReadOnlyList<IReadOnlyList<string>> ChordsFor(KeymapKind keymap) => Keymaps.SplitKeys(KeysFor(keymap));
}

/// <summary>
/// ⛔ THE source of every keyboard shortcut in the IDE (plan Phase 6, spec §5.7). The window's bindings, the chords, the
/// menu hints, the F1 dialog and the Settings grid are all built from the active keymap's column of this table; nothing
/// else lists a key. Change a key here, and only here.
/// </summary>
public static class Keymaps
{
    /// <summary>The setting that picks the keymap: <c>vscode</c> (the default) or <c>original</c>.</summary>
    public const string SettingKey = "workbench.keymap";

    /// <summary>Set once the "the keys changed" notice has been shown, so it is shown once.</summary>
    public const string NoticeShownKey = "workbench.keymap.noticeShown";

    public static KeymapKind Parse(string? value) =>
        string.Equals(value?.Trim(), "original", StringComparison.OrdinalIgnoreCase) ? KeymapKind.Original : KeymapKind.VSCode;

    public static string ToSetting(KeymapKind keymap) => keymap == KeymapKind.Original ? "original" : "vscode";

    /// <summary>The prefixes a chord may start with (spec §5.7): Ctrl+K, and Ctrl+R as Visual Studio uses it.</summary>
    public static IReadOnlyList<string> ChordPrefixes { get; } = new[] { "Ctrl+K", "Ctrl+R" };

    public static IReadOnlyList<KeymapEntry> Table { get; } = new List<KeymapEntry>
    {
        //                 category      name                              command                              original                 VS Code
        // ---- File ----
        new("File", "New File", "NewFileCommand", "", "Ctrl+N"),
        new("File", "New Project...", "NewProjectCommand", "Ctrl+Shift+N", "Ctrl+Shift+N"),
        new("File", "Open Project...", "OpenProjectCommand", "Ctrl+Shift+O", "Ctrl+Shift+O"),
        new("File", "New Solution...", "NewSolutionCommand", "", ""),
        new("File", "Open File...", "OpenFileCommand", "Ctrl+O", "Ctrl+O"),
        new("File", "Open Folder...", "OpenFolderCommand", "", ""),
        new("File", "Open Workspace...", "OpenWorkspaceCommand", "", ""),
        new("File", "Save", "SaveCommand", "Ctrl+S", "Ctrl+S"),
        new("File", "Save All", "SaveAllCommand", "Ctrl+Shift+S", "Ctrl+Shift+S"),
        new("File", "Close Editor", "CloseEditorCommand", "", "Ctrl+W"),
        new("File", "Exit", "ExitCommand", "Alt+F4", "Alt+F4", KeyScope.Shown),

        // ---- Edit (the editor owns these keys) ----
        new("Edit", "Undo", "UndoCommand", "Ctrl+Z", "Ctrl+Z", KeyScope.Editor),
        new("Edit", "Redo", "RedoCommand", "Ctrl+Y", "Ctrl+Y", KeyScope.Editor),
        new("Edit", "Cut", "CutCommand", "Ctrl+X", "Ctrl+X", KeyScope.Editor),
        new("Edit", "Copy", "CopyCommand", "Ctrl+C", "Ctrl+C", KeyScope.Editor),
        new("Edit", "Paste", "PasteCommand", "Ctrl+V", "Ctrl+V", KeyScope.Editor),
        new("Edit", "Toggle Comment", "ToggleCommentCommand", "Ctrl+OemQuestion", "Ctrl+OemQuestion", KeyScope.Editor),
        new("Edit", "Duplicate Line", "DuplicateLineCommand", "Ctrl+D", "Ctrl+D", KeyScope.Editor),
        new("Edit", "Move Line Up", "MoveLineUpCommand", "Alt+Up", "Alt+Up", KeyScope.Editor),
        new("Edit", "Move Line Down", "MoveLineDownCommand", "Alt+Down", "Alt+Down", KeyScope.Editor),
        new("Edit", "Delete Line", "DeleteLineCommand", "Ctrl+Shift+K", "Ctrl+Shift+K", KeyScope.Editor),
        new("Edit", "Select All", "SelectAllCommand", "Ctrl+A", "Ctrl+A", KeyScope.Editor),
        new("Edit", "Add Cursor Above", "AddCursorAboveCommand", "Ctrl+Alt+Up", "Ctrl+Alt+Up", KeyScope.Editor),
        new("Edit", "Add Cursor Below", "AddCursorBelowCommand", "Ctrl+Alt+Down", "Ctrl+Alt+Down", KeyScope.Editor),

        // ---- Edit: find and go to ----
        new("Edit", "Find...", "FindCommand", "Ctrl+F", "Ctrl+F"),
        new("Edit", "Replace...", "ReplaceCommand", "Ctrl+H", "Ctrl+H"),
        new("Edit", "Find in Files...", "ShowFindInFilesCommand", "Ctrl+Shift+F", "Ctrl+Shift+F"),
        new("Edit", "Go to Line...", "GoToLineCommand", "Ctrl+G", "Ctrl+G"),
        new("Edit", "Go to Symbol...", "GoToSymbolCommand", "Ctrl+T", "Ctrl+T"),
        new("Edit", "Go to Definition", "GoToDefinitionCommand", "F12", "F12"),
        new("Edit", "Go to Implementation", "GoToImplementationCommand", "Ctrl+F12", "Ctrl+F12"),
        new("Edit", "Find All References", "FindReferencesCommand", "Shift+F12", "Shift+F12"),
        new("Edit", "Go Back", "NavigateBackCommand", "", "Alt+Left"),
        new("Edit", "Go Forward", "NavigateForwardCommand", "", "Alt+Right"),
        new("Edit", "Go to Next Error", "GoToNextErrorCommand", "F8", "F8"),
        new("Edit", "Go to Previous Error", "GoToPreviousErrorCommand", "Shift+F8", "Shift+F8"),
        new("Edit", "Toggle Column Selection Mode", "ToggleColumnSelectionModeCommand", "Alt+Shift+Insert", "Alt+Shift+Insert"),

        // ---- Edit: refactoring. VS Code takes their Ctrl+Shift keys; they move to Ctrl+R chords (spec §5.7) ----
        new("Edit", "Rename Symbol...", "RenameSymbolCommand", "Ctrl+R", "F2; Ctrl+R Ctrl+R"),
        new("Edit", "Extract Method...", "ExtractMethodCommand", "Ctrl+Shift+M", "Ctrl+R Ctrl+M"),
        new("Edit", "Inline Method...", "InlineMethodCommand", "Ctrl+Shift+I", "Ctrl+R Ctrl+N"),
        new("Edit", "Introduce Variable...", "IntroduceVariableCommand", "Ctrl+Shift+V", "Ctrl+R Ctrl+V"),
        new("Edit", "Change Signature...", "ChangeSignatureCommand", "Ctrl+Shift+OemMinus", "Ctrl+R Ctrl+O"),
        new("Edit", "Encapsulate Field...", "EncapsulateFieldCommand", "Ctrl+Shift+E", "Ctrl+R Ctrl+E"),
        new("Edit", "Move Type to File...", "MoveTypeToFileCommand", "Ctrl+Shift+T", "Ctrl+R Ctrl+T"),
        new("Edit", "Extract Interface...", "ExtractInterfaceCommand", "Ctrl+Shift+X", "Ctrl+R Ctrl+I"),
        new("Edit", "Generate Constructor...", "GenerateConstructorCommand", "Ctrl+Shift+G", "Ctrl+R Ctrl+C"),
        new("Edit", "Implement Interface...", "ImplementInterfaceCommand", "Ctrl+OemPeriod", "Ctrl+OemPeriod"),

        // ---- Bookmarks: Ctrl+K becomes a chord prefix and F2 is Rename, so they move to Ctrl+Alt ----
        new("Bookmarks", "Toggle Bookmark", "ToggleBookmarkCommand", "Ctrl+K", "Ctrl+Alt+K"),
        new("Bookmarks", "Next Bookmark", "NextBookmarkCommand", "F2", "Ctrl+Alt+L"),
        new("Bookmarks", "Previous Bookmark", "PreviousBookmarkCommand", "Shift+F2", "Ctrl+Alt+J"),

        // ---- View: the VS Code views ----
        new("View", "Command Palette...", "OpenCommandPaletteCommand", "Ctrl+Shift+P", "Ctrl+Shift+P; F1"),
        new("View", "Quick Open...", "OpenQuickOpenCommand", "Ctrl+P", "Ctrl+P"),
        new("View", "Toggle Side Bar", "ToggleSideBarCommand", "", "Ctrl+B"),
        new("View", "Toggle Panel", "TogglePanelCommand", "", "Ctrl+J"),
        new("View", "Explorer", "ShowSolutionExplorerCommand", "", "Ctrl+Shift+E"),
        new("View", "Source Control", "ShowSourceControlCommand", "", "Ctrl+Shift+G"),
        new("View", "Extensions", "ShowExtensionsCommand", "", "Ctrl+Shift+X"),
        new("View", "Run and Debug", "ShowDebugPanelCommand", "", "Ctrl+Shift+D"),
        new("View", "Problems", "ShowProblemsCommand", "", "Ctrl+Shift+M"),

        // ---- View: panels ----
        new("View", "Output", "ShowOutputCommand", "Ctrl+Alt+O", "Ctrl+Alt+O; Ctrl+Shift+U"),
        new("View", "Error List", "ShowErrorListCommand", "Ctrl+Alt+E", "Ctrl+Alt+E"),
        new("View", "Terminal", "ShowTerminalCommand", "Ctrl+OemTilde", "Ctrl+OemTilde"),
        new("View", "New Terminal", "CreateNewTerminalCommand", "Ctrl+Shift+OemTilde", "Ctrl+Shift+OemTilde"),
        // The form designer's windows (plan Task 4.3). F4 is Properties in Visual Basic 6 and Visual Studio; their
        // Toolbox key, Ctrl+Alt+X, is Exception Settings here, so the Toolbox has none.
        new("View", "Toolbox", "ShowToolboxCommand", "", ""),
        new("View", "Properties Window", "ShowPropertiesCommand", "F4", "F4"),
        new("View", "Zen Mode", "ToggleZenModeCommand", "Ctrl+Shift+Z", "Ctrl+K Z"),
        new("View", "Full Screen", "ToggleFullScreenCommand", "Shift+Alt+Enter", "Shift+Alt+Enter"),
        new("View", "Toggle Render Whitespace", "ToggleWhitespaceCommand", "Ctrl+Shift+W", "Ctrl+K Ctrl+W"),
        new("View", "Zoom In", "ZoomInCommand", "Ctrl+OemPlus", "Ctrl+OemPlus"),
        new("View", "Zoom Out", "ZoomOutCommand", "Ctrl+OemMinus", "Ctrl+OemMinus"),
        new("View", "Reset Zoom", "ZoomResetCommand", "Ctrl+Shift+D0", "Ctrl+Shift+D0"),

        // ---- View: focus. VS Code's Ctrl+1–3 are editor groups and Ctrl+0 the side bar ----
        new("View", "Focus Solution Explorer", "FocusSolutionExplorerCommand", "Ctrl+D1", "Ctrl+D0"),
        new("View", "Focus Editor", "FocusEditorCommand", "Ctrl+D2", ""),
        new("View", "Focus Output", "FocusOutputCommand", "Ctrl+D3", ""),
        new("View", "Focus Terminal", "FocusTerminalCommand", "Ctrl+D4", ""),
        new("View", "Focus Error List", "FocusErrorListCommand", "Ctrl+D5", ""),
        new("View", "Focus Variables", "FocusVariablesCommand", "Ctrl+D0", ""),
        new("View", "Focus First Editor Group", "FocusEditorGroupCommand", "", "Ctrl+D1", Parameter: "1"),
        new("View", "Focus Second Editor Group", "FocusEditorGroupCommand", "", "Ctrl+D2", Parameter: "2"),
        new("View", "Focus Third Editor Group", "FocusEditorGroupCommand", "", "Ctrl+D3", Parameter: "3"),
        new("View", "Split Editor Right", "SplitEditorRightCommand", "", "Ctrl+OemPipe"),
        new("View", "Focus Next Panel", "FocusNextPanelCommand", "F6", "F6"),
        new("View", "Focus Previous Panel", "FocusPreviousPanelCommand", "Shift+F6", "Shift+F6"),

        // ---- Build ----
        new("Build", "Build Project", "BuildCommand", "Ctrl+Shift+B", "Ctrl+Shift+B"),
        new("Build", "Run Build Task...", "RunBuildTaskCommand", "Ctrl+Shift+B", "Ctrl+Shift+B", KeyScope.Shown),

        // ---- Debug ----
        new("Debug", "Start Debugging", "StartDebuggingCommand", "F5", "F5"),
        new("Debug", "Continue", "ContinueCommand", "F5", "F5", KeyScope.Shown),
        new("Debug", "Start Without Debugging", "StartWithoutDebuggingCommand", "Ctrl+F5", "Ctrl+F5"),
        new("Debug", "Restart Debugging", "RestartDebuggingCommand", "Ctrl+Shift+F5", "Ctrl+Shift+F5"),
        new("Debug", "Stop Debugging", "StopDebuggingCommand", "Shift+F5", "Shift+F5"),
        new("Debug", "Attach to Process...", "AttachToProcessCommand", "Ctrl+Alt+P", "Ctrl+Alt+P"),
        new("Debug", "Toggle Breakpoint", "ToggleBreakpointCommand", "F9", "F9"),
        new("Debug", "New Function Breakpoint...", "NewFunctionBreakpointCommand", "Ctrl+Shift+F9", "Ctrl+Shift+F9"),
        new("Debug", "Run to Cursor", "RunToCursorCommand", "Ctrl+F10", "Ctrl+F10"),
        new("Debug", "Set Next Statement", "SetNextStatementCommand", "Ctrl+Shift+F10", "Ctrl+Shift+F10"),
        new("Debug", "Step Over", "StepOverCommand", "F10", "F10"),
        new("Debug", "Step Into", "StepIntoCommand", "F11", "F11"),
        new("Debug", "Step Out", "StepOutCommand", "Shift+F11", "Shift+F11"),
        new("Debug", "Breakpoints", "ShowBreakpointsCommand", "Ctrl+Alt+B", "Ctrl+Alt+B"),
        new("Debug", "Call Stack", "ShowCallStackCommand", "Ctrl+Alt+C", "Ctrl+Alt+C"),
        new("Debug", "Variables", "ShowVariablesCommand", "Ctrl+Alt+V", "Ctrl+Alt+V"),
        new("Debug", "Watch", "ShowWatchCommand", "Ctrl+Alt+W", "Ctrl+Alt+W"),
        new("Debug", "Immediate Window", "ShowImmediateWindowCommand", "Ctrl+Alt+I", "Ctrl+Alt+I"),
        new("Debug", "Exception Settings...", "ShowExceptionSettingsCommand", "Ctrl+Alt+X", "Ctrl+Alt+X"),

        // ---- Help / Tools ----
        new("Help", "Keyboard Shortcuts...", "ShowKeyboardShortcutsCommand", "F1", "Ctrl+K Ctrl+S"),
        new("Tools", "Settings...", "SettingsCommand", "", ""),
        new("Tools", "Color Theme...", "OpenColorThemeCommand", "", ""),
        new("Tools", "IDE Style...", "OpenIdeStyleCommand", "", ""),
    };

    /// <summary>
    /// Old keys that have no key of their own in the VS Code keymap because another command in it does the same job
    /// (spec §5.7: "the rest by their own show keys"). Read by the test that nothing loses its shortcut.
    /// </summary>
    public static IReadOnlyDictionary<string, string> CoveredInVSCodeBy { get; } = new Dictionary<string, string>
    {
        ["FocusEditorCommand"] = "FocusEditorGroupCommand",      // Ctrl+1: the first editor group
        ["FocusOutputCommand"] = "ShowOutputCommand",            // Ctrl+Shift+U / Ctrl+Alt+O
        ["FocusTerminalCommand"] = "ShowTerminalCommand",        // Ctrl+`
        ["FocusErrorListCommand"] = "ShowErrorListCommand",      // Ctrl+Alt+E
        ["FocusVariablesCommand"] = "ShowVariablesCommand",      // Ctrl+Alt+V
    };

    /// <summary>Splits a row's key text: <c>"F2; Ctrl+R Ctrl+R"</c> is two keys, the second a chord of two gestures.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> SplitKeys(string keys) =>
        string.IsNullOrWhiteSpace(keys)
            ? Array.Empty<IReadOnlyList<string>>()
            : keys.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(k => (IReadOnlyList<string>)k.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .ToList();
}
