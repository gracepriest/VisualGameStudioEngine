using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Editor.Controls;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Window ▸ Reset Layout moves panels; it must never touch the text. It used to tear every open document down and
/// reopen it from disk, which discarded unsaved edits without asking and dropped untitled documents entirely.
/// </summary>
[TestFixture]
public class ResetLayoutKeepsDocumentsTests
{
    private string _dir = null!;
    private MainWindowRig _rig = null!;

    [SetUp]
    public void SetUp()
    {
        _dir = Directory.CreateTempSubdirectory("vgs-reset-layout-").FullName;
        _rig = new MainWindowRig();
    }

    [TearDown]
    public void TearDown()
    {
        _rig.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string Source(string name, string text = "Sub Main()\nEnd Sub\n")
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>An edit made in the editor: the buffer changes, and the view reports the new text.</summary>
    private static void Type(CodeEditorDocumentViewModel document, string text)
    {
        document.TextDocument.Insert(0, text);
        document.UpdateTextFromEditor(document.TextDocument.Text);
    }

    private Task ResetAsync()
    {
        _rig.Shell.ResetLayoutCommand.Execute(null);
        return Task.CompletedTask;
    }

    [AvaloniaTest]
    public async Task UnsavedEdits_AndUndo_SurviveTheReset()
    {
        var document = await _rig.OpenAsync(Source("Main.bas"));
        Type(document, "' not saved\n");
        Assert.That(document.IsDirty, Is.True, "precondition: the edit is unsaved");

        await ResetAsync();

        var after = _rig.OpenTabs.Single();
        Assert.Multiple(() =>
        {
            Assert.That(after.Text, Does.StartWith("' not saved"));
            Assert.That(after.IsDirty, Is.True);
            Assert.That(after.TextDocument.UndoStack.CanUndo, Is.True);
        });
    }

    [AvaloniaTest]
    public async Task AnUntitledDocument_SurvivesTheReset()
    {
        await _rig.Shell.NewFileCommand.ExecuteAsync(null);
        Type(_rig.OpenTabs.Single(), "' a new idea\n");

        await ResetAsync();

        Assert.That(_rig.OpenTabs.Select(d => d.Text), Is.EqualTo(new[] { "' a new idea\n" }));
    }

    [AvaloniaTest]
    public async Task TabOrder_AndTheActiveTab_AreKept()
    {
        var first = await _rig.OpenAsync(Source("A.bas"));
        await _rig.OpenAsync(Source("B.bas"));
        await _rig.OpenAsync(Source("C.bas"));
        _rig.Dock.ActivateDocument(first);
        _rig.Mock<IAutoSaveService>().Invocations.Clear();

        await ResetAsync();

        // With files.autoSave = onFocusChange this call WRITES the file: the user left no tab, so nothing may be saved.
        _rig.Mock<IAutoSaveService>().Verify(s => s.NotifyEditorLostFocus(It.IsAny<string>()), Times.Never);

        Assert.Multiple(() =>
        {
            Assert.That(_rig.OpenTabs.Select(d => Path.GetFileName(d.FilePath)), Is.EqualTo(new[] { "A.bas", "B.bas", "C.bas" }));
            Assert.That((_rig.Dock.GetActiveDocument() as CodeEditorDocumentViewModel)?.FilePath, Is.EqualTo(first.FilePath));
        });
    }

    /// <summary>The file never closed, so nothing may be told that it did, and edits must still reach auto-save.</summary>
    [AvaloniaTest]
    public async Task TheLanguageServer_IsNotToldTheFileClosed_AndAutoSaveStillTracksIt()
    {
        var server = new Mock<ILanguageService>();
        server.SetupGet(s => s.IsConnected).Returns(true);
        _rig.Mock<ILanguageServiceRegistry>().Setup(r => r.GetFor(It.IsAny<string>())).Returns(server.Object);
        var path = Source("Main.bas");
        var document = await _rig.OpenAsync(path);
        server.Invocations.Clear();
        _rig.Mock<IAutoSaveService>().Invocations.Clear();

        await ResetAsync();
        Type(document, "x");

        server.Verify(s => s.CloseDocumentAsync(It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()), Times.Never);
        server.Verify(s => s.OpenDocumentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<System.Threading.CancellationToken>()), Times.Never);
        _rig.Mock<IAutoSaveService>().Verify(s => s.UnregisterDocument(It.IsAny<string>()), Times.Never);
        _rig.Mock<IAutoSaveService>().Verify(s => s.NotifyDocumentChanged(path), Times.AtLeastOnce);
    }

    /// <summary>The tool windows do go back: that is what the command is for.</summary>
    [AvaloniaTest]
    public async Task TheToolWindows_AreStillReset()
    {
        await _rig.OpenAsync(Source("Main.bas"));
        var output = Find(_rig.Shell.Layout!, "Output")!;
        _rig.Dock.CloseDockable(output);
        Assert.That(Find(_rig.Shell.Layout!, "Output"), Is.Null, "precondition: Output is closed");

        await ResetAsync();

        Assert.That(Find(_rig.Shell.Layout!, "Output"), Is.Not.Null);
    }

    /// <summary>A document in a floating window is not in the main tab well, and must come back to it.</summary>
    [AvaloniaTest]
    public async Task AFloatingDocument_ComesBackToTheTabs_WithItsEdits()
    {
        var window = _rig.ShowDock();
        await _rig.OpenAsync(Source("A.bas"));
        var floated = await _rig.OpenAsync(Source("B.bas"));
        MainWindowRig.Pump(window);
        Type(floated, "' not saved\n");
        var floatedTab = Tab(floated);
        _rig.Dock.FloatDockable(floatedTab);
        MainWindowRig.Pump(window);
        // OpenTabs counts a floating window's files too (plan Task 5.2: Save All must see them), so ask the main group.
        Assert.That(_rig.Dock.DocumentGroups()[0].VisibleDockables, Does.Not.Contain(floatedTab), "precondition: B is in its own window");
        var floating = (Window)_rig.Shell.Layout!.Windows!.Single().Host!;
        Assert.That(floating.IsVisible, Is.True, "precondition");

        await ResetAsync();
        MainWindowRig.Pump(window);

        Assert.Multiple(() =>
        {
            Assert.That(_rig.OpenTabs.Select(d => Path.GetFileName(d.FilePath)), Is.EqualTo(new[] { "A.bas", "B.bas" }));
            Assert.That(_rig.OpenTabs.Last().Text, Does.StartWith("' not saved"));
            Assert.That(floating.IsVisible, Is.False, "the floating window is gone");
        });
        window.Close();
    }

    /// <summary>The same for a tab that was in the background when the reset ran: its view is built later.</summary>
    [AvaloniaTest]
    public async Task ABackgroundTab_KeepsItsCaretToo()
    {
        var window = _rig.ShowDock();
        var background = await _rig.OpenAsync(Source("A.bas", "one\ntwo\nthree\n"));
        MainWindowRig.Pump(window);
        Editor(window).SetCaretPosition(3, 2);
        await _rig.OpenAsync(Source("B.bas"));
        MainWindowRig.Pump(window);

        await ResetAsync();
        MainWindowRig.Pump(window);
        _rig.Dock.ActivateDocument(background);
        MainWindowRig.Pump(window);

        Assert.That((Editor(window).CaretLine, Editor(window).CaretColumn), Is.EqualTo((3, 2)));
        window.Close();
    }

    /// <summary>The real editor view is rebuilt by the reset, so the caret has to be put back.</summary>
    [AvaloniaTest]
    public async Task TheCaret_StaysWhereItWas_InTheRealEditor()
    {
        var window = _rig.ShowDock();
        var document = await _rig.OpenAsync(Source("Main.bas", "one\ntwo\nthree\nfour\n"));
        MainWindowRig.Pump(window);
        Editor(window).SetCaretPosition(3, 2);
        MainWindowRig.Pump(window);
        Assert.That(document.CaretLine, Is.EqualTo(3), "precondition: the view reports the caret");

        await ResetAsync();
        MainWindowRig.Pump(window);

        Assert.That((Editor(window).CaretLine, Editor(window).CaretColumn), Is.EqualTo((3, 2)));
        window.Close();
    }

    private static CodeEditorControl Editor(Window window) =>
        window.GetVisualDescendants().OfType<CodeEditorControl>().First(e => e.IsEffectivelyVisible);

    private CodeEditorDocument Tab(CodeEditorDocumentViewModel document) =>
        (Find(_rig.Shell.Layout!, "DocumentDock") as IDock)!.VisibleDockables!.OfType<CodeEditorDocument>()
            .Single(d => ReferenceEquals(d.ViewModel, document));

    private static IDockable? Find(IDockable root, string id) =>
        root.Id == id
            ? root
            : (root as IDock)?.VisibleDockables?.Select(d => Find(d, id)).FirstOrDefault(d => d != null);
}
