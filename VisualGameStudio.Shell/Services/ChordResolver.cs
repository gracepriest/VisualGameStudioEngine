using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;

namespace VisualGameStudio.Shell.Services;

/// <summary>What <see cref="ChordResolver.Handle"/> did with a key.</summary>
public enum ChordOutcome
{
    /// <summary>Not a chord key and no chord is waiting: the key goes on to whoever wants it.</summary>
    NotMine,

    /// <summary>A prefix (Ctrl+K, Ctrl+R): the resolver waits for the second key. The key is used up.</summary>
    Started,

    /// <summary>The second key of a known chord: its command ran. The key is used up.</summary>
    Fired,

    /// <summary>Esc, or a second key that makes no chord: the wait ends and nothing runs. The key is used up.</summary>
    Cancelled,

    /// <summary>A modifier key (Ctrl, Shift …) pressed while waiting: the wait goes on.</summary>
    StillWaiting,
}

/// <summary>
/// Two-key shortcuts (plan Task 6.2): Ctrl+K Ctrl+S, Ctrl+R Ctrl+M … A small state machine with no UI; the window feeds
/// it every key before the editor sees it and does what the outcome says. A key the resolver used (a prefix, a
/// second key, even one that made no chord) must reach nothing else: it is neither typed into the editor nor sent on.
/// </summary>
public sealed class ChordResolver
{
    /// <summary>One chord: the two gestures, what it runs, and how it reads (<c>Ctrl+K Ctrl+S</c>).</summary>
    public sealed record Chord(KeyGesture First, KeyGesture Second, Action Run, string Display);

    private readonly IReadOnlyList<Chord> _chords;
    private KeyGesture? _waitingAfter;

    public ChordResolver(IEnumerable<Chord> chords) => _chords = chords.ToList();

    /// <summary>The chords it knows.</summary>
    public IReadOnlyList<Chord> Chords => _chords;

    /// <summary>True between a prefix and the key after it.</summary>
    public bool IsWaiting => _waitingAfter != null;

    /// <summary>The prefix being waited on, as the user reads it; null when not waiting.</summary>
    public string? WaitingFor => _waitingAfter == null ? null : KeymapDisplay.Gesture(_waitingAfter);

    /// <summary>The last second key that made no chord, as "Ctrl+K X"; for the status bar.</summary>
    public string? LastMiss { get; private set; }

    /// <summary>Raised when <see cref="IsWaiting"/> changes, after the outcome is settled.</summary>
    public event EventHandler<ChordOutcome>? StateChanged;

    public ChordOutcome Handle(Key key, KeyModifiers modifiers)
    {
        if (IsModifier(key)) return IsWaiting ? ChordOutcome.StillWaiting : ChordOutcome.NotMine;

        if (_waitingAfter == null)
        {
            var prefix = _chords.FirstOrDefault(c => Same(c.First, key, modifiers))?.First;
            if (prefix == null) return ChordOutcome.NotMine;
            _waitingAfter = prefix;
            LastMiss = null;
            StateChanged?.Invoke(this, ChordOutcome.Started);
            return ChordOutcome.Started;
        }

        var after = _waitingAfter;
        _waitingAfter = null;
        var chord = key == Key.Escape
            ? null
            : _chords.FirstOrDefault(c => SameGesture(c.First, after) && Same(c.Second, key, modifiers));
        if (chord == null)
        {
            LastMiss = key == Key.Escape ? null : $"{KeymapDisplay.Gesture(after)} {KeymapDisplay.Gesture(new KeyGesture(key, modifiers))}";
            StateChanged?.Invoke(this, ChordOutcome.Cancelled);
            return ChordOutcome.Cancelled;
        }

        StateChanged?.Invoke(this, ChordOutcome.Fired);
        chord.Run();
        return ChordOutcome.Fired;
    }

    /// <summary>Ends a wait without running anything: the window lost focus, or the keymap changed.</summary>
    public void Cancel()
    {
        if (_waitingAfter == null) return;
        _waitingAfter = null;
        LastMiss = null;
        StateChanged?.Invoke(this, ChordOutcome.Cancelled);
    }

    private static bool Same(KeyGesture gesture, Key key, KeyModifiers modifiers) =>
        gesture.Key == key && gesture.KeyModifiers == modifiers;

    private static bool SameGesture(KeyGesture a, KeyGesture b) => a.Key == b.Key && a.KeyModifiers == b.KeyModifiers;

    private static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
        or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin;
}
