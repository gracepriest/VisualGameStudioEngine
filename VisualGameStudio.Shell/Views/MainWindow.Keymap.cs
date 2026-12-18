using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.Views.Panels;

namespace VisualGameStudio.Shell.Views;

/// <summary>
/// The window's keys (plan Phase 6). Every key comes from the active keymap's column of <see cref="Keymaps.Table"/>:
/// one-key shortcuts become <c>KeyBindings</c>, two-key ones go to a <see cref="ChordResolver"/> that sees each key before
/// the editor does, and the menus show the same table's text.
/// </summary>
public partial class MainWindow
{
    private KeymapBinder.Applied? _keymap;
    private MainWindowViewModel? _keymapVm;

    /// <summary>
    /// Set when the resolver used a key that also types a character (Z in <c>Ctrl+K Z</c>, or a stray letter that ended
    /// a chord): the TextInput that follows that KeyDown must not reach the editor either.
    /// </summary>
    private bool _swallowNextTextInput;

    /// <summary>What the window bound for the keymap now in force; null before it has a view model.</summary>
    public KeymapBinder.Applied? AppliedKeymap => _keymap;

    private void InitializeKeymapHandling()
    {
        // Tunnel: the window sees the key on its way DOWN to the focused control, so a chord key never reaches the editor.
        AddHandler(KeyDownEvent, OnChordKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnChordTextInput, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => _keymap?.Chords.Cancel();
        Opened += (_, _) =>
        {
            if (_keymapVm != null) KeymapBinder.WriteMenuHints(this, _keymapVm, _keymapVm.ActiveKeymap);
            _keymapVm?.ShowKeymapNoticeOnce();
        };
    }

    /// <summary>Called when the view model arrives or leaves.</summary>
    private void AttachKeymap(MainWindowViewModel? vm)
    {
        if (_keymapVm != null) _keymapVm.PropertyChanged -= OnKeymapPropertyChanged;
        _keymapVm = vm;
        if (vm == null) return;
        vm.PropertyChanged += OnKeymapPropertyChanged;
        ApplyKeymap();
    }

    private void OnKeymapPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.ActiveKeymap)) Dispatcher.UIThread.Post(ApplyKeymap);
    }

    private void ApplyKeymap()
    {
        if (_keymapVm == null) return;
        if (_keymap != null)
        {
            _keymap.Chords.StateChanged -= OnChordStateChanged;
            _keymap.Chords.Cancel();
        }

        _keymap = KeymapBinder.Apply(this, _keymapVm, _keymapVm.ActiveKeymap);
        _keymap.Chords.StateChanged += OnChordStateChanged;

        // The menu items' commands come through their own bindings, which may settle after this runs: write again once
        // they have.
        Dispatcher.UIThread.Post(() =>
        {
            if (_keymapVm != null) KeymapBinder.WriteMenuHints(this, _keymapVm, _keymapVm.ActiveKeymap);
        }, DispatcherPriority.Background);
    }

    private void OnChordKeyDown(object? sender, KeyEventArgs e)
    {
        _swallowNextTextInput = false;
        var chords = _keymap?.Chords;
        if (chords == null) return;

        // The terminal keeps Ctrl+R (reverse search in every shell): it never starts a chord there.
        if (!chords.IsWaiting && e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control && FocusIsInTerminal()) return;

        var outcome = chords.Handle(e.Key, e.KeyModifiers);
        if (outcome == ChordOutcome.NotMine) return;

        e.Handled = true;
        // The second key may type a character next (a plain Z, or AltGr+Q = Ctrl+Alt+Q typing "@"); it was the chord's, so
        // that character is too. Ctrl without Alt never types, and setting the flag then could eat text that arrives with
        // no KeyDown of its own (an input method).
        var ctrlOnly = e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (outcome is ChordOutcome.Fired or ChordOutcome.Cancelled && !ctrlOnly)
            _swallowNextTextInput = true;
    }

    private void OnChordTextInput(object? sender, TextInputEventArgs e)
    {
        if (!_swallowNextTextInput) return;
        _swallowNextTextInput = false;
        e.Handled = true;
    }

    private bool FocusIsInTerminal() =>
        FocusManager?.GetFocusedElement() is Avalonia.Visual focused
        && (focused is TerminalView || focused.GetVisualAncestors().OfType<TerminalView>().Any());

    private void OnChordStateChanged(object? sender, ChordOutcome outcome)
    {
        if (sender is not ChordResolver chords) return;
        switch (outcome)
        {
            case ChordOutcome.Started:
                ShowTemporaryStatusBarMessage($"({chords.WaitingFor}) was pressed. Waiting for the second key...", 10);
                break;
            case ChordOutcome.Cancelled when chords.LastMiss != null:
                ShowTemporaryStatusBarMessage($"The keys ({chords.LastMiss}) are not a command.", 3);
                break;
            default:
                RestoreStatusBarMessage();
                break;
        }
    }

    /// <summary>
    /// Ends the "waiting" message now, putting back the text it replaced — unless something else (a build) has written
    /// the status bar meanwhile: that newer text stays.
    /// </summary>
    private void RestoreStatusBarMessage()
    {
        if (_subscribedVm == null || _previousStatusText == null || !_subscribedVm.StatusText.Contains("Waiting for the second key")) return;
        _statusBarMessageTimer?.Stop();
        _subscribedVm.StatusText = _previousStatusText;
        _previousStatusText = null;
    }
}
