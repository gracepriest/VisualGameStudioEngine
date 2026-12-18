using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Back and Forward (plan Phase 5, Task 5.4): what is recorded (a file switch, a jump of more than five lines), that the
/// commands light up, and that a step still goes somewhere sensible after edits above it, a close, or a delete.
/// </summary>
[TestFixture]
public class NavigationHistoryTests
{
    private string _dir = null!;

    [SetUp]
    public void SetUp() => _dir = Directory.CreateTempSubdirectory("vgs-history-").FullName;

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private async Task<CodeEditorDocumentViewModel> OpenAsync(MainWindowRig rig, string name, int lines = 60)
    {
        var path = Path.Combine(_dir, name);
        if (!File.Exists(path))
        {
            await File.WriteAllTextAsync(path, string.Join("\n", Enumerable.Range(1, lines).Select(i => $"' {name} line {i}")));
        }
        return await rig.OpenAsync(path);
    }

    private static string Where(MainWindowRig rig)
    {
        var active = (CodeEditorDocumentViewModel)rig.Dock.GetActiveDocument()!;
        return $"{Path.GetFileName(active.FilePath)}:{active.CaretLine}";
    }

    // ---- the service ------------------------------------------------------------------------------------------

    [Test]
    public void TheService_RaisesStateChanged_WhenBackOrForwardTurnsOnOrOff()
    {
        var history = new NavigationHistoryService();
        var raised = 0;
        history.StateChanged += (_, _) => raised++;

        history.RecordPosition("a.bas", 1, 1);   // nothing to go back to yet
        var afterFirst = raised;
        history.RecordPosition("b.bas", 1, 1);   // Back turns on
        var afterSecond = raised;
        history.GoBack();                        // Back off, Forward on
        var afterBack = raised;

        Assert.Multiple(() =>
        {
            Assert.That(afterFirst, Is.EqualTo(0));
            Assert.That(afterSecond, Is.EqualTo(1));
            Assert.That(afterBack, Is.EqualTo(2));
            Assert.That((history.CanGoBack, history.CanGoForward), Is.EqualTo((false, true)));
        });
    }

    [TestCase(true, "a.bas")]
    [TestCase(false, "d.bas")]
    public void DroppingAStepThatLedNowhere_LeavesTheNextStepInTheSameDirection(bool walkingBack, string next)
    {
        var history = new NavigationHistoryService();
        foreach (var file in new[] { "a.bas", "b.bas", "c.bas", "d.bas" }) history.RecordPosition(file, 1, 1);
        if (walkingBack)
        {
            history.GoBack();                    // c
            history.GoBack();                    // b: gone
        }
        else
        {
            history.GoBack();
            history.GoBack();
            history.GoBack();                    // a
            history.GoForward();                 // b: gone
        }

        history.DropCurrent(walkingBack);
        var step = walkingBack ? history.GoBack() : history.GoForward();

        Assert.That(walkingBack ? step?.FilePath : history.GoForward()?.FilePath, Is.EqualTo(next));
    }

    [Test]
    public void ClosingAFile_KeepsTheLineItsAnchorReached_AndLetsTheDocumentGo()
    {
        var text = new AvaloniaEdit.Document.TextDocument(string.Join("\n", Enumerable.Range(1, 30).Select(i => $"line {i}")));
        var history = new NavigationHistoryService();
        history.RecordPosition("a.bas", 20, 1, text.CreateAnchor(text.GetLineByNumber(20).Offset));
        history.RecordPosition("b.bas", 1, 1);
        text.Insert(0, "new\nnew\n");

        history.ForgetAnchors("a.bas");
        var step = history.GoBack();

        Assert.Multiple(() =>
        {
            Assert.That(step?.Line, Is.EqualTo(22), "where the anchor had got to by the close");
            Assert.That(step?.Anchor, Is.Null, "no hold on the closed document");
        });
    }

    // ---- the shell --------------------------------------------------------------------------------------------

    [AvaloniaTest]
    public async Task AFileSwitch_IsAStep_AndBackAndForwardWalkIt()
    {
        using var rig = new MainWindowRig();
        var told = 0;
        rig.Shell.NavigateBackCommand.CanExecuteChanged += (_, _) => told++;  // what un-greys the menu item
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(20);
        await OpenAsync(rig, "b.bas");
        var canBack = rig.Shell.NavigateBackCommand.CanExecute(null);
        Assert.That(told, Is.GreaterThan(0), "a bound Back item is told it can run now");
        var canForwardBefore = rig.Shell.NavigateForwardCommand.CanExecute(null);

        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);
        var back = Where(rig);
        var canForward = rig.Shell.NavigateForwardCommand.CanExecute(null);
        await rig.Shell.NavigateForwardCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(canBack, Is.True, "Back lights up once there is somewhere to go back to");
            Assert.That(canForwardBefore, Is.False);
            Assert.That(back, Is.EqualTo("a.bas:20"));
            Assert.That(canForward, Is.True);
            Assert.That(Where(rig), Is.EqualTo("b.bas:1"));
        });
    }

    [AvaloniaTest]
    public async Task OnlyAJumpOfMoreThanFiveLines_IsAStep()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(4);                         // three lines down: the same place
        var afterSmallMove = rig.Shell.NavigateBackCommand.CanExecute(null);
        a.NavigateTo(40);                        // a jump (Go to Definition, Go to Line…)

        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(afterSmallMove, Is.False);
            Assert.That(Where(rig), Is.EqualTo("a.bas:4"));
        });
    }

    [AvaloniaTest]
    public async Task LinesAddedAboveAPlace_CarryItDown()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(20);
        a.NavigateTo(50);
        a.TextDocument.Insert(0, "' one\n' two\n' three\n");
        a.UpdateTextFromEditor(a.TextDocument.Text);

        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);
        var landed = Where(rig);

        a.TextDocument.Remove(0, "' one\n' two\n' three\n".Length);
        a.UpdateTextFromEditor(a.TextDocument.Text);
        a.IsDirty = false;
        Assert.That(landed, Is.EqualTo("a.bas:23"), "the line the user was on, not the number it had");
    }

    [AvaloniaTest]
    public async Task BackIntoAClosedFile_OpensItAgain()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(30);
        await OpenAsync(rig, "b.bas");
        rig.Dock.ActivateDocument(a);
        rig.Dock.CloseActiveDocument();
        var closed = rig.OpenTabs.Any(d => d.FilePath == a.FilePath);

        // The history is a:1, a:30, b:1, a:30 (closed). Back once is b; Back again is a, which is no longer open.
        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);
        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);

        Assert.Multiple(() =>
        {
            Assert.That(closed, Is.False);
            Assert.That(Where(rig), Is.EqualTo("a.bas:30"));
        });
    }

    [AvaloniaTest]
    public async Task AStepIntoADeletedFile_IsSkipped()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(10);
        var b = await OpenAsync(rig, "b.bas");
        await OpenAsync(rig, "c.bas");
        rig.Dock.ActivateDocument(b);
        rig.Dock.CloseActiveDocument();
        File.Delete(Path.Combine(_dir, "b.bas"));
        rig.Dock.ActivateDocument(rig.OpenTabs.Single(d => d.FilePath!.EndsWith("c.bas")));

        await rig.Shell.NavigateBackCommand.ExecuteAsync(null);

        Assert.That(Where(rig), Is.EqualTo("a.bas:10"), "b.bas is gone, so Back goes on to the step before it");
    }

    [AvaloniaTest]
    public async Task AFileThatGotShorter_LandsOnItsLastLine()
    {
        using var rig = new MainWindowRig();
        var a = await OpenAsync(rig, "a.bas");
        a.NavigateTo(55);
        await OpenAsync(rig, "b.bas");
        rig.Dock.ActivateDocument(a);
        rig.Dock.CloseActiveDocument();
        await File.WriteAllTextAsync(Path.Combine(_dir, "a.bas"), "' short\n' file");

        await rig.Shell.NavigateBackCommand.ExecuteAsync(null); // b
        await rig.Shell.NavigateBackCommand.ExecuteAsync(null); // a, reopened, now two lines long

        Assert.That(Where(rig), Is.EqualTo("a.bas:2"));
    }
}
