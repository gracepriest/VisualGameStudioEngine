using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.Views;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Closing a tab, a floating window or the IDE itself used to throw unsaved edits away without a question. Every one of
/// them asks now, once per gesture, and anything but a clear Yes or No leaves everything open.
/// </summary>
[TestFixture]
public class CloseAsksAboutUnsavedWorkTests
{
    private string _dir = null!;
    private MainWindowRig _rig = null!;
    private readonly List<string> _questions = new();
    private Window? _window;

    [SetUp]
    public void SetUp()
    {
        _dir = Directory.CreateTempSubdirectory("vgs-close-asks-").FullName;
        _questions.Clear();
        _window = null;
        _rig = new MainWindowRig();
        _rig.Mock<IFileService>()
            .Setup(f => f.WriteFileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string path, string text, CancellationToken _) => File.WriteAllTextAsync(path, text));
    }

    [TearDown]
    public void TearDown()
    {
        _rig.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private async Task<CodeEditorDocumentViewModel> OpenAsync(string name, bool edited = true)
    {
        var path = Path.Combine(_dir, name);
        await File.WriteAllTextAsync(path, "on disk\n");
        var document = await _rig.OpenAsync(path);
        if (edited) Type(document, "edited ");
        return document;
    }

    private static void Type(CodeEditorDocumentViewModel document, string text)
    {
        document.TextDocument.Insert(0, text);
        document.UpdateTextFromEditor(document.TextDocument.Text);
        Assert.That(document.IsDirty, Is.True, "precondition: the edit is unsaved");
    }

    private string OnDisk(string name) => File.ReadAllText(Path.Combine(_dir, name));

    private void TheUserAnswers(DialogResult answer) =>
        _rig.Mock<IDialogService>().Setup(d => d.ShowMessageAsync(
                It.IsAny<string>(), It.IsAny<string>(), DialogButtons.YesNoCancel, It.IsAny<DialogIcon>()))
            .Returns((string _, string message, DialogButtons _, DialogIcon _) =>
            {
                _questions.Add(message);
                return Task.FromResult(answer);
            });

    private CodeEditorDocument Tab(CodeEditorDocumentViewModel document) =>
        Dockables(_rig.Shell.Layout!).OfType<CodeEditorDocument>().Single(d => ReferenceEquals(d.ViewModel, document));

    private static IEnumerable<IDockable> Dockables(IDockable root) =>
        new[] { root }.Concat((root as IDock)?.VisibleDockables?.SelectMany(Dockables) ?? Enumerable.Empty<IDockable>());

    /// <summary>The question is asked after the gesture that caused it, so let it run its course.</summary>
    private async Task SettleAsync()
    {
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(20);
            if (_window != null) MainWindowRig.Pump(_window);
        }
    }

    // ── One tab ────────────────────────────────────────────────────────

    /// <summary>The X drawn on the tab, found in the real dock control.</summary>
    [AvaloniaTest]
    public async Task TheTabsOwnX_AsksFirst([Values(DialogResult.Cancel, DialogResult.None)] DialogResult answer)
    {
        _window = _rig.ShowDock();
        var document = await OpenAsync("Main.bas");
        MainWindowRig.Pump(_window);
        TheUserAnswers(answer);

        var x = _window.GetVisualDescendants().OfType<Button>()
            .First(b => b.CommandParameter is CodeEditorDocument && b.IsEffectivelyVisible);
        x.Command!.Execute(x.CommandParameter);
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(_questions[0], Does.Contain("Main.bas"));
        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { document }));
        Assert.That(document.Text, Is.EqualTo("edited on disk\n"));
        _window.Close();
    }

    [AvaloniaTest]
    public async Task CloseEditor_SavesOnYes_AndOnlyThatFile()
    {
        var other = await OpenAsync("Other.bas");
        await OpenAsync("Main.bas");
        TheUserAnswers(DialogResult.Yes);

        _rig.Shell.CloseEditorCommand.Execute(null);
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { other }));
        Assert.That(OnDisk("Main.bas"), Is.EqualTo("edited on disk\n"));
        Assert.That(OnDisk("Other.bas"), Is.EqualTo("on disk\n"), "the file that stays open was not part of the question");
        Assert.That(other.IsDirty, Is.True);
    }

    [AvaloniaTest]
    public async Task CloseEditor_DiscardsOnNo()
    {
        await OpenAsync("Main.bas");
        TheUserAnswers(DialogResult.No);

        _rig.Shell.CloseEditorCommand.Execute(null);
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(_rig.OpenTabs, Is.Empty);
        Assert.That(OnDisk("Main.bas"), Is.EqualTo("on disk\n"));
    }

    [AvaloniaTest]
    public async Task ASavedFile_ClosesAtOnce_WithoutAQuestion()
    {
        await OpenAsync("Main.bas", edited: false);
        TheUserAnswers(DialogResult.Cancel);

        _rig.Shell.CloseEditorCommand.Execute(null);

        Assert.That(_rig.OpenTabs, Is.Empty);
        Assert.That(_questions, Is.Empty);
    }

    [AvaloniaTest]
    public async Task WhenTheSaveFails_TheTabStaysOpen()
    {
        var document = await OpenAsync("Main.bas");
        TheUserAnswers(DialogResult.Yes);
        _rig.Mock<IFileService>()
            .Setup(f => f.WriteFileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("read-only"));

        _rig.Shell.CloseEditorCommand.Execute(null);
        await SettleAsync();

        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { document }));
    }

    /// <summary>The tab menu's Close All reaches each tab in turn. That is one gesture, so one question.</summary>
    [AvaloniaTest]
    public async Task CloseAll_AsksOnce_ForEveryUnsavedFile()
    {
        await OpenAsync("A.bas");
        await OpenAsync("Saved.bas", edited: false);
        var last = await OpenAsync("B.bas");
        TheUserAnswers(DialogResult.Yes);

        _rig.Dock.CloseAllDockables(Tab(last));
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(_questions[0], Does.Contain("2 files"));
        Assert.That(_rig.OpenTabs, Is.Empty);
        Assert.That(new[] { OnDisk("A.bas"), OnDisk("B.bas") }, Is.All.EqualTo("edited on disk\n"));
    }

    // ── A floating window ──────────────────────────────────────────────

    private async Task<(CodeEditorDocumentViewModel Document, Window Floating)> FloatAsync()
    {
        _window = _rig.ShowDock();
        await OpenAsync("Docked.bas", edited: false);
        var document = await OpenAsync("Floated.bas");
        MainWindowRig.Pump(_window);
        _rig.Dock.FloatDockable(Tab(document));
        MainWindowRig.Pump(_window);
        return (document, (Window)_rig.Shell.Layout!.Windows!.Single().Host!);
    }

    [AvaloniaTest]
    public async Task AFloatingWindow_StaysOpen_WhenTheUserCancels()
    {
        var (document, floating) = await FloatAsync();
        TheUserAnswers(DialogResult.Cancel);

        floating.Close();
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(floating.IsVisible, Is.True);
        Assert.That(Dockables(_rig.Shell.Layout!.Windows!.Single().Layout!).OfType<CodeEditorDocument>().Single().ViewModel,
            Is.SameAs(document));
        TheUserAnswers(DialogResult.No);
        _window!.Close();
    }

    [AvaloniaTest]
    public async Task AFloatingWindow_SavesAndCloses_OnYes()
    {
        var (_, floating) = await FloatAsync();
        TheUserAnswers(DialogResult.Yes);

        floating.Close();
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(OnDisk("Floated.bas"), Is.EqualTo("edited on disk\n"));
        Assert.That(floating.IsVisible, Is.False);
        _window!.Close();
    }

    // ── The IDE ────────────────────────────────────────────────────────

    /// <summary>The real main window, over the rig's shell.</summary>
    private async Task WithMainWindowAsync(Func<MainWindow, Task> test)
    {
        _rig.UseTheme();
        var main = new MainWindow { DataContext = _rig.Shell, Width = 1200, Height = 800 };
        try
        {
            main.Show();
            _window = main;
            await test(main);
        }
        finally
        {
            TheUserAnswers(DialogResult.No);
            if (main.IsVisible) main.Close();
            await SettleAsync();
        }
    }

    [AvaloniaTest]
    public Task TheMainWindowsX_AsksFirst([Values(DialogResult.Cancel, DialogResult.None)] DialogResult answer) =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Main.bas");
            TheUserAnswers(answer);

            main.Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(main.IsVisible, Is.True);
            Assert.That(_rig.OpenTabs.Single().Text, Is.EqualTo("edited on disk\n"));
        });

    [AvaloniaTest]
    public Task TheMainWindowsX_SavesThenCloses_AskingOnce() =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Main.bas");
            TheUserAnswers(DialogResult.Yes);

            main.Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(OnDisk("Main.bas"), Is.EqualTo("edited on disk\n"));
            Assert.That(main.IsVisible, Is.False);
        });

    [AvaloniaTest]
    public Task TheMainWindowsX_OnNo_ClosesWithoutAskingAgain() =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Main.bas");
            TheUserAnswers(DialogResult.No);

            main.Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(OnDisk("Main.bas"), Is.EqualTo("on disk\n"));
            Assert.That(main.IsVisible, Is.False);
        });

    [AvaloniaTest]
    public Task WithNothingUnsaved_TheMainWindowJustCloses() =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Main.bas", edited: false);
            TheUserAnswers(DialogResult.Cancel);

            main.Close();

            Assert.That(_questions, Is.Empty);
            Assert.That(main.IsVisible, Is.False);
        });

    /// <summary>The floating windows are asked to close before the main one is. Still one question, about everything.</summary>
    [AvaloniaTest]
    public Task TheMainWindowsX_WithAFloatingWindow_AsksOnceAboutEverything([Values(DialogResult.Cancel, DialogResult.No)] DialogResult answer) =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Docked.bas");
            var floated = await OpenAsync("Floated.bas");
            MainWindowRig.Pump(main);
            _rig.Dock.FloatDockable(Tab(floated));
            MainWindowRig.Pump(main);
            var floating = (Window)_rig.Shell.Layout!.Windows!.Single().Host!;
            Assert.That(floating.Owner, Is.SameAs(main), "precondition: it closes with the main window");
            TheUserAnswers(answer);

            main.Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(_questions[0], Does.Contain("2 files"));
            Assert.That(main.IsVisible, Is.EqualTo(answer == DialogResult.Cancel));
            Assert.That(floating.IsVisible, Is.EqualTo(answer == DialogResult.Cancel));
        });

    /// <summary>First.bas in a floating window, and Second.bas (unsaved) in one torn off it.</summary>
    private async Task<List<Window>> FloatTwoAsync(Window main, bool ownedByTheOther, bool firstEdited = false)
    {
        await OpenAsync("Docked.bas", edited: false);
        var first = await OpenAsync("First.bas", firstEdited);
        var second = await OpenAsync("Second.bas");
        MainWindowRig.Pump(main);
        _rig.Dock.FloatDockable(Tab(first));
        MainWindowRig.Pump(main);
        var firstTab = Dockables(_rig.Shell.Layout!.Windows!.Single().Layout!).OfType<CodeEditorDocument>().Single();
        var secondTab = Tab(second);
        _rig.Dock.MoveDockable((IDock)secondTab.Owner!, (IDock)firstTab.Owner!, secondTab, null);
        MainWindowRig.Pump(main);
        _rig.Dock.FloatDockable(secondTab, new DockWindowOptions
        {
            ParentWindow = ownedByTheOther ? _rig.Shell.Layout!.Windows!.Single() : null
        });
        MainWindowRig.Pump(main);
        var windows = main.OwnedWindows.Concat(main.OwnedWindows.SelectMany(w => w.OwnedWindows)).ToList();
        Assert.That(windows, Has.Count.EqualTo(2), "precondition: two floating windows");
        Assert.That(main.OwnedWindows, Has.Count.EqualTo(ownedByTheOther ? 1 : 2), "precondition");
        return windows;
    }

    [AvaloniaTest]
    public Task AFloatingWindow_ClosesWithTheOneTornOffIt_AskingOnce() =>
        WithMainWindowAsync(async main =>
        {
            var windows = await FloatTwoAsync(main, ownedByTheOther: true, firstEdited: true);
            TheUserAnswers(DialogResult.Yes);

            main.OwnedWindows.Single().Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(_questions[0], Does.Contain("2 files"));
            Assert.That(new[] { OnDisk("First.bas"), OnDisk("Second.bas") }, Is.All.EqualTo("edited on disk\n"));
            Assert.That(windows.Select(w => w.IsVisible), Is.All.False);
            Assert.That(main.IsVisible, Is.True);
        });

    /// <summary>Dragged off a floating window, the new window belongs to that one and is asked before it.</summary>
    [AvaloniaTest]
    public Task TheMainWindowsX_WithAWindowTornOffAFloatingOne_StillAsksOnce([Values] bool ownedByTheOther) =>
        WithMainWindowAsync(async main =>
        {
            var windows = await FloatTwoAsync(main, ownedByTheOther);
            TheUserAnswers(DialogResult.Cancel);

            main.Close();
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(_questions[0], Does.Contain("Second.bas").And.Contain("exiting"));
            Assert.That(windows.Select(w => w.IsVisible), Is.All.True);
        });

    [AvaloniaTest]
    public Task Exit_StaysOpen_WhenTheQuestionIsDismissed() =>
        WithMainWindowAsync(async main =>
        {
            await OpenAsync("Main.bas");
            TheUserAnswers(DialogResult.None);

            await _rig.Shell.ExitCommand.ExecuteAsync(null);
            await SettleAsync();

            Assert.That(_questions, Has.Count.EqualTo(1));
            Assert.That(main.IsVisible, Is.True);
        });

    /// <summary>An untitled document's path is a bare name: saving it plainly writes into the IDE's working folder.</summary>
    [AvaloniaTest]
    public Task Exit_AsksWhereToSaveAnUntitledFile() =>
        WithMainWindowAsync(async main =>
        {
            await _rig.Shell.NewFileCommand.ExecuteAsync(null);
            Type(_rig.OpenTabs.Single(), "a new idea");
            TheUserAnswers(DialogResult.Yes);
            _rig.Mock<IDialogService>().Setup(d => d.ShowSaveFileDialogAsync(It.IsAny<FileDialogOptions>())).ReturnsAsync((string?)null);

            await _rig.Shell.ExitCommand.ExecuteAsync(null);
            await SettleAsync();

            Assert.That(main.IsVisible, Is.True, "no place was picked, so nothing is saved and nothing closes");
            _rig.Mock<IFileService>().Verify(f => f.WriteFileAsync("Untitled-1.bas", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        });

    // ── The solution ───────────────────────────────────────────────────

    private async Task<SolutionService> OpenSolutionAsync()
    {
        var solutions = new SolutionService();
        _rig.Use<ISolutionService>(solutions);
        _ = _rig.Shell;
        await solutions.CreateSolutionAsync("Shop", _dir);
        return solutions;
    }

    [AvaloniaTest]
    public async Task CloseSolution_StaysOpen_WhenTheQuestionIsDismissed()
    {
        var solutions = await OpenSolutionAsync();
        var document = await OpenAsync("Main.bas");
        TheUserAnswers(DialogResult.None);

        await _rig.Shell.CloseSolutionCommand.ExecuteAsync(null);
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(solutions.HasSolution, Is.True);
        Assert.That(_rig.OpenTabs, Is.EqualTo(new[] { document }));
    }

    [AvaloniaTest]
    public async Task CloseSolution_OnNo_ClosesTheFiles_WithoutAskingAgain()
    {
        var solutions = await OpenSolutionAsync();
        await OpenAsync("Main.bas");
        TheUserAnswers(DialogResult.No);

        await _rig.Shell.CloseSolutionCommand.ExecuteAsync(null);
        await SettleAsync();

        Assert.That(_questions, Has.Count.EqualTo(1));
        Assert.That(solutions.HasSolution, Is.False);
        Assert.That(_rig.OpenTabs, Is.Empty);
    }

    [AvaloniaTest]
    public async Task CloseProject_StaysOpen_WhenTheQuestionIsDismissed()
    {
        var project = new VisualGameStudio.Core.Models.BasicLangProject { Name = "App", FilePath = Path.Combine(_dir, "App.blproj") };
        _rig.Mock<IProjectService>().SetupGet(p => p.CurrentProject).Returns(project);
        _rig.Mock<IProjectService>().SetupGet(p => p.HasUnsavedChanges).Returns(true);
        TheUserAnswers(DialogResult.None);

        await _rig.Shell.CloseProjectCommand.ExecuteAsync(null);

        Assert.That(_questions, Has.Count.EqualTo(1));
        _rig.Mock<IProjectService>().Verify(p => p.CloseProjectAsync(), Times.Never);
    }
}
