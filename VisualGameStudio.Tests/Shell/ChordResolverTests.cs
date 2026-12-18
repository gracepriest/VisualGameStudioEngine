using System.Collections.Generic;
using Avalonia.Input;
using NUnit.Framework;
using VisualGameStudio.Shell.Services;

namespace VisualGameStudio.Tests.Shell;

/// <summary>The two-key state machine on its own (plan Task 6.2): no window, no UI.</summary>
[TestFixture]
public class ChordResolverTests
{
    private List<string> _ran = null!;
    private ChordResolver _chords = null!;

    [SetUp]
    public void SetUp()
    {
        _ran = new List<string>();
        ChordResolver.Chord Chord(string first, string second, string name) =>
            new(KeyGesture.Parse(first), KeyGesture.Parse(second), () => _ran.Add(name), $"{first} {second}");
        _chords = new ChordResolver(new[]
        {
            Chord("Ctrl+K", "Ctrl+S", "shortcuts"),
            Chord("Ctrl+K", "Z", "zen"),
            Chord("Ctrl+R", "Ctrl+R", "rename"),
            Chord("Ctrl+R", "Ctrl+S", "not-shortcuts"),
        });
    }

    [Test]
    public void APrefix_Waits_ThenTheSecondKey_Runs()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_chords.Handle(Key.K, KeyModifiers.Control), Is.EqualTo(ChordOutcome.Started));
            Assert.That(_chords.IsWaiting, Is.True);
            Assert.That(_chords.WaitingFor, Is.EqualTo("Ctrl+K"));
            Assert.That(_ran, Is.Empty, "nothing runs on the first key");
            Assert.That(_chords.Handle(Key.S, KeyModifiers.Control), Is.EqualTo(ChordOutcome.Fired));
            Assert.That(_ran, Is.EqualTo(new[] { "shortcuts" }));
            Assert.That(_chords.IsWaiting, Is.False);
        });
    }

    [Test]
    public void TheSameSecondKey_RunsWhatItsOwnPrefixSays()
    {
        _chords.Handle(Key.R, KeyModifiers.Control);
        _chords.Handle(Key.S, KeyModifiers.Control);
        Assert.That(_ran, Is.EqualTo(new[] { "not-shortcuts" }));
    }

    [Test]
    public void ASecondKey_WithNoModifier_IsAKeyOfItsOwn()
    {
        _chords.Handle(Key.K, KeyModifiers.Control);
        Assert.That(_chords.Handle(Key.Z, KeyModifiers.None), Is.EqualTo(ChordOutcome.Fired));
        Assert.That(_ran, Is.EqualTo(new[] { "zen" }));
    }

    [Test]
    public void Escape_EndsTheWait_AndRunsNothing()
    {
        _chords.Handle(Key.K, KeyModifiers.Control);
        Assert.Multiple(() =>
        {
            Assert.That(_chords.Handle(Key.Escape, KeyModifiers.None), Is.EqualTo(ChordOutcome.Cancelled));
            Assert.That(_chords.IsWaiting, Is.False);
            Assert.That(_chords.LastMiss, Is.Null, "Esc is not a miss to report");
            Assert.That(_ran, Is.Empty);
        });
    }

    [Test]
    public void AnUnknownSecondKey_EndsTheWait_RunsNothing_AndSaysWhichKeys()
    {
        _chords.Handle(Key.K, KeyModifiers.Control);
        Assert.Multiple(() =>
        {
            Assert.That(_chords.Handle(Key.X, KeyModifiers.None), Is.EqualTo(ChordOutcome.Cancelled));
            Assert.That(_chords.LastMiss, Is.EqualTo("Ctrl+K X"));
            Assert.That(_ran, Is.Empty);
            // ...and the next key is an ordinary key again, not a second key.
            Assert.That(_chords.Handle(Key.S, KeyModifiers.Control), Is.EqualTo(ChordOutcome.NotMine));
        });
    }

    [Test]
    public void HoldingDownAModifier_DoesNotEndTheWait()
    {
        _chords.Handle(Key.K, KeyModifiers.Control);
        Assert.That(_chords.Handle(Key.LeftCtrl, KeyModifiers.Control), Is.EqualTo(ChordOutcome.StillWaiting));
        Assert.That(_chords.Handle(Key.S, KeyModifiers.Control), Is.EqualTo(ChordOutcome.Fired));
    }

    [Test]
    public void AKeyThatStartsNoChord_IsNotTheResolvers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_chords.Handle(Key.S, KeyModifiers.Control), Is.EqualTo(ChordOutcome.NotMine));
            Assert.That(_chords.Handle(Key.K, KeyModifiers.Control | KeyModifiers.Shift), Is.EqualTo(ChordOutcome.NotMine));
            Assert.That(_chords.Handle(Key.LeftCtrl, KeyModifiers.Control), Is.EqualTo(ChordOutcome.NotMine));
            Assert.That(_chords.IsWaiting, Is.False);
        });
    }

    [Test]
    public void LosingFocus_EndsTheWait()
    {
        var seen = new List<ChordOutcome>();
        _chords.StateChanged += (_, outcome) => seen.Add(outcome);
        _chords.Handle(Key.K, KeyModifiers.Control);
        _chords.Cancel();
        Assert.Multiple(() =>
        {
            Assert.That(_chords.IsWaiting, Is.False);
            Assert.That(seen, Is.EqualTo(new[] { ChordOutcome.Started, ChordOutcome.Cancelled }));
            Assert.That(_chords.Handle(Key.S, KeyModifiers.Control), Is.EqualTo(ChordOutcome.NotMine));
            Assert.That(_ran, Is.Empty);
        });
    }
}
