using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace VisualGameStudio.Shell.Services;

/// <summary>How a key reads to a person: <c>Ctrl+Shift+OemMinus</c> is <c>Ctrl+Shift+-</c>, a chord keeps its space.</summary>
public static class KeymapDisplay
{
    /// <summary>A row's key text for display: <c>"F2; Ctrl+R Ctrl+R"</c> reads <c>"F2, Ctrl+R Ctrl+R"</c>.</summary>
    public static string Keys(string raw) =>
        string.Join(", ", Keymaps.SplitKeys(raw).Select(chord => string.Join(" ", chord.Select(HumanizeGesture))));

    public static string Gesture(KeyGesture gesture) => HumanizeGesture(Raw(gesture));

    /// <summary>A gesture in the token form the table uses (<c>Ctrl+Shift+OemMinus</c>).</summary>
    public static string Raw(KeyGesture gesture)
    {
        var parts = new List<string>();
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Meta");
        parts.Add(gesture.Key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>
    /// Converts a raw Avalonia gesture ("Ctrl+Shift+OemMinus", "Ctrl+D1") into a friendly display string
    /// ("Ctrl+Shift+-", "Ctrl+1"). Idempotent for already-friendly tokens. A trailing "+" stays a plus key.
    /// </summary>
    public static string HumanizeGesture(string gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return "";
        var parts = gesture.Split('+');
        for (var i = 0; i < parts.Length; i++) parts[i] = HumanizeToken(parts[i].Trim());
        return string.Join("+", parts);
    }

    private static string HumanizeToken(string token) => token switch
    {
        "OemMinus" => "-",
        "OemPlus" => "+",
        "OemPeriod" => ".",
        "OemComma" => ",",
        "OemTilde" => "`",
        "OemQuestion" => "/",
        "OemPipe" => "\\",
        "OemBackslash" => "\\",
        "OemOpenBrackets" => "[",
        "OemCloseBrackets" => "]",
        "OemSemicolon" => ";",
        "OemQuotes" => "'",
        // Number-row digits are reported as D0–D9 by Avalonia; show the bare digit.
        "D0" => "0", "D1" => "1", "D2" => "2", "D3" => "3", "D4" => "4",
        "D5" => "5", "D6" => "6", "D7" => "7", "D8" => "8", "D9" => "9",
        _ => token
    };
}

/// <summary>
/// The key text a menu item shows. Avalonia's <c>MenuItem.InputGesture</c> holds one gesture, so a chord could never be
/// shown there; this writes the text straight into the theme's <c>PART_InputGestureText</c> instead (measured: the
/// Fluent template names it), for one key or two.
/// </summary>
public static class MenuKeyHints
{
    public static readonly AttachedProperty<string?> HintProperty =
        AvaloniaProperty.RegisterAttached<MenuItem, MenuItem, string?>("Hint");

    public static string? GetHint(MenuItem item) => item.GetValue(HintProperty);

    public static void SetHint(MenuItem item, string? value) => item.SetValue(HintProperty, value);

    static MenuKeyHints()
    {
        HintProperty.Changed.AddClassHandler<MenuItem>((item, _) =>
        {
            item.TemplateApplied -= OnTemplateApplied;
            item.TemplateApplied += OnTemplateApplied;
            Write(item, null);
        });
    }

    private static void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (sender is MenuItem item) Write(item, e.NameScope);
    }

    private static void Write(MenuItem item, INameScope? scope)
    {
        // The item's own gesture would only ever show one key, and the table is the one place a key is written.
        item.InputGesture = null;
        var part = scope?.Find<TextBlock>("PART_InputGestureText")
            ?? item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText");
        if (part != null) part.Text = GetHint(item) ?? "";
    }
}

/// <summary>
/// Builds a window's keys from one keymap column of <see cref="Keymaps.Table"/> (plan Task 6.1): its
/// <c>KeyBindings</c>, the chords for its <see cref="ChordResolver"/>, and the key text beside every menu item.
/// Re-running it for another keymap replaces all three.
/// </summary>
public static class KeymapBinder
{
    /// <summary>What a keymap became on one window.</summary>
    public sealed record Applied(KeymapKind Keymap, ChordResolver Chords, IReadOnlyList<string> Missing);

    public static Applied Apply(Window window, object viewModel, KeymapKind keymap)
    {
        var missing = new List<string>();
        var rows = new List<(KeymapEntry Entry, ICommand Command, IReadOnlyList<string> Key)>();
        foreach (var entry in Keymaps.Table.Where(e => e.Scope == KeyScope.Window))
        {
            var keys = entry.ChordsFor(keymap);
            if (keys.Count == 0) continue;
            if (CommandOf(viewModel, entry.CommandName) is not { } command)
            {
                missing.Add(entry.CommandName);
                continue;
            }

            rows.AddRange(keys.Select(k => (entry, command, k)));
        }

        var chords = new ChordResolver(rows.Where(r => r.Key.Count == 2).Select(r =>
        {
            var (entry, command, key) = r;
            return new ChordResolver.Chord(
                KeyGesture.Parse(key[0]), KeyGesture.Parse(key[1]),
                () => { if (command.CanExecute(entry.Parameter)) command.Execute(entry.Parameter); },
                KeymapDisplay.Keys(string.Join(" ", key)));
        }));

        window.KeyBindings.Clear();
        foreach (var (entry, command, key) in rows.Where(r => r.Key.Count == 1))
        {
            window.KeyBindings.Add(new KeyBinding
            {
                Gesture = KeyGesture.Parse(key[0]),
                Command = new UnlessWaitingForASecondKey(command, chords),
                CommandParameter = entry.Parameter,
            });
        }

        WriteMenuHints(window, viewModel, keymap);
        return new Applied(keymap, chords, missing);
    }

    /// <summary>
    /// A window's <c>KeyBindings</c> answer a key before any handler the window adds (measured: Ctrl+S arrived at the
    /// window's own tunnel handler already handled, Save having run). So while a chord waits for its second key, every
    /// one-key binding says it cannot run: a binding that cannot run leaves the key unhandled, and the chord gets it —
    /// Ctrl+K Ctrl+S opens the shortcuts and does not also save.
    /// </summary>
    public sealed class UnlessWaitingForASecondKey : ICommand
    {
        private readonly ChordResolver _chords;

        public UnlessWaitingForASecondKey(ICommand inner, ChordResolver chords)
        {
            Inner = inner;
            _chords = chords;
        }

        /// <summary>The view model's command this binding runs.</summary>
        public ICommand Inner { get; }

        public event EventHandler? CanExecuteChanged
        {
            add => Inner.CanExecuteChanged += value;
            remove => Inner.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => !_chords.IsWaiting && Inner.CanExecute(parameter);

        public void Execute(object? parameter) => Inner.Execute(parameter);
    }

    /// <summary>The key text for every menu item whose command (and parameter) has a row; blank for the rest.</summary>
    public static void WriteMenuHints(Window window, object viewModel, KeymapKind keymap)
    {
        var rows = Keymaps.Table
            .Select(e => (Entry: e, Command: CommandOf(viewModel, e.CommandName)))
            .Where(r => r.Command != null)
            .ToList();

        foreach (var item in MenuItemsOf(window))
        {
            if (item.Command == null) continue;
            var parameter = item.CommandParameter?.ToString();
            var row = rows.FirstOrDefault(r => ReferenceEquals(r.Command, item.Command) && r.Entry.Parameter == parameter);
            var text = row.Entry == null ? "" : KeymapDisplay.Keys(row.Entry.KeysFor(keymap));
            MenuKeyHints.SetHint(item, text.Length > 0 ? text : null);
        }
    }

    /// <summary>Every menu item of the window's menus, the closed submenus included (they are logical children).</summary>
    public static IEnumerable<MenuItem> MenuItemsOf(Window window) =>
        window.GetLogicalDescendants().OfType<Menu>().SelectMany(m => m.GetLogicalDescendants().OfType<MenuItem>());

    public static ICommand? CommandOf(object viewModel, string commandName) =>
        viewModel.GetType().GetProperty(commandName)?.GetValue(viewModel) as ICommand;
}
