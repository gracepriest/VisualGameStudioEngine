using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// What an extension's <c>workspace.applyEdit()</c> does to the real shell: the files change, the answer is true only when
/// they did, and an edit with one impossible part changes nothing.
/// </summary>
[TestFixture]
public class ExtensionEditTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "vgs-ext-edit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { /* in %TEMP% */ }
    }

    private string FileWith(string name, string text)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static MainWindowRig NewRig()
    {
        var rig = new MainWindowRig();
        rig.Use<IFileService>(new FileService());
        _ = rig.Shell;
        return rig;
    }

    private static async Task<bool> Edit(MainWindowRig rig, params ExtensionEditOperation[] operations)
    {
        var args = new ApplyEditRequestedEventArgs { Operations = operations };
        rig.Mock<IExtensionService>().Raise(s => s.ApplyEditRequested += null, args);
        for (var i = 0; i < 200 && !args.Completion.Task.IsCompleted; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Assert.That(args.Completion.Task.IsCompleted, Is.True, "the extension must always get an answer");
        Dispatcher.UIThread.RunJobs();
        return args.Completion.Task.Result;
    }

    private static ExtensionEditOperation Text(string path, params (int Line, int Col, int EndLine, int EndCol, string New)[] edits) => new()
    {
        Kind = ExtensionEditKind.Text,
        Path = path,
        Edits = edits.Select(e => new TextEditInfo
        {
            StartLine = e.Line, StartColumn = e.Col, EndLine = e.EndLine, EndColumn = e.EndCol, NewText = e.New
        }).ToList()
    };

    [AvaloniaTest]
    public async Task AnOpenFile_ChangesInTheEditor_StaysUnsaved_AndCanBeUndone()
    {
        var path = FileWith("a.txt", "one two");
        using var rig = NewRig();
        var tab = await rig.OpenAsync(path);

        Assert.That(await Edit(rig, Text(path, (1, 5, 1, 8, "three"))), Is.True);

        Assert.That(tab.TextDocument.Text, Is.EqualTo("one three"));
        Assert.That(tab.Text, Is.EqualTo("one three"), "what a save writes");
        Assert.That(tab.IsDirty, Is.True);
        Assert.That(File.ReadAllText(path), Is.EqualTo("one two"), "not saved behind the user's back");
        tab.TextDocument.UndoStack.Undo();
        Assert.That(tab.TextDocument.Text, Is.EqualTo("one two"));
    }

    [AvaloniaTest]
    public async Task ATabThatIsNotShowing_IsEditedToo()
    {
        var hidden = FileWith("hidden.txt", "x");
        var shown = FileWith("shown.txt", "y");
        using var rig = NewRig();
        var tab = await rig.OpenAsync(hidden);
        await rig.OpenAsync(shown);

        Assert.That(await Edit(rig, Text(hidden, (1, 1, 1, 2, "changed"))), Is.True);

        Assert.That(tab.Text, Is.EqualTo("changed"));
        Assert.That(tab.IsDirty, Is.True);
    }

    [AvaloniaTest]
    public async Task AClosedFile_IsWritten_KeepingItsLineEndingsAndByteOrderMark()
    {
        var path = Path.Combine(_folder, "closed.txt");
        File.WriteAllText(path, "one\r\ntwo\r\nthree\r\n", new UTF8Encoding(true));
        using var rig = NewRig();

        Assert.That(await Edit(rig, Text(path, (1, 4, 3, 1, "\nmiddle\n"))), Is.True);

        Assert.That(File.ReadAllText(path), Is.EqualTo("one\r\nmiddle\r\nthree\r\n"));
        Assert.That(File.ReadAllBytes(path).Take(3), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
    }

    [AvaloniaTest]
    public async Task AFileThatIsNotUnicode_IsRefused_NotDamaged()
    {
        var path = Path.Combine(_folder, "ansi.txt");
        var before = new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9 };
        File.WriteAllBytes(path, before);
        using var rig = NewRig();

        Assert.That(await Edit(rig, Text(path, (1, 1, 1, 2, "C"))), Is.False);

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task OneImpossiblePart_MeansNothingChanges()
    {
        var good = FileWith("good.txt", "one");
        using var rig = NewRig();
        var tab = await rig.OpenAsync(good);
        var created = Path.Combine(_folder, "new.txt");

        var answer = await Edit(rig,
            Text(good, (1, 1, 1, 4, "two")),
            new ExtensionEditOperation { Kind = ExtensionEditKind.Create, Path = created },
            Text(Path.Combine(_folder, "missing.txt"), (1, 1, 1, 1, "x")));

        Assert.That(answer, Is.False);
        Assert.That(tab.TextDocument.Text, Is.EqualTo("one"));
        Assert.That(File.Exists(created), Is.False);
    }

    [AvaloniaTest]
    public async Task AFileCreatedByTheEdit_CanBeFilledByIt()
    {
        var path = Path.Combine(_folder, "sub", "new.txt");
        using var rig = NewRig();

        Assert.That(await Edit(rig,
            new ExtensionEditOperation { Kind = ExtensionEditKind.Create, Path = path, Contents = Encoding.UTF8.GetBytes("b") },
            Text(path, (1, 1, 1, 1, "a"))), Is.True);

        Assert.That(File.ReadAllText(path), Is.EqualTo("ab"));
    }

    [AvaloniaTest]
    public async Task CreatingOverAnExistingFile_NeedsLeave()
    {
        var path = FileWith("there.txt", "keep");
        using var rig = NewRig();

        Assert.That(await Edit(rig, new ExtensionEditOperation { Kind = ExtensionEditKind.Create, Path = path }), Is.False);
        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Create, Path = path, IgnoreIfExists = true }), Is.True);
        Assert.That(File.ReadAllText(path), Is.EqualTo("keep"));

        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Create, Path = path, Overwrite = true }), Is.True);
        Assert.That(File.ReadAllText(path), Is.Empty);
    }

    [AvaloniaTest]
    public async Task ARenamedOpenFile_ReopensUnderItsNewName_WithTheEditsChanges()
    {
        var from = FileWith("old.txt", "class Old");
        var to = Path.Combine(_folder, "moved", "New.txt");
        using var rig = NewRig();
        await rig.OpenAsync(from);

        Assert.That(await Edit(rig,
            Text(from, (1, 7, 1, 10, "New")),
            new ExtensionEditOperation { Kind = ExtensionEditKind.Rename, Path = from, NewPath = to }), Is.True);
        for (var i = 0; i < 200 && rig.OpenTabs.Count == 0; i++) { Dispatcher.UIThread.RunJobs(); await Task.Delay(10); }

        Assert.That(File.Exists(from), Is.False);
        Assert.That(File.ReadAllText(to), Is.EqualTo("class New"));
        Assert.That(rig.OpenTabs.Select(t => t.FilePath), Is.EqualTo(new[] { to }));
    }

    [AvaloniaTest]
    public async Task ADeletedFile_LosesItsTab()
    {
        var path = FileWith("gone.txt", "x");
        using var rig = NewRig();
        await rig.OpenAsync(path);

        Assert.That(await Edit(rig, new ExtensionEditOperation { Kind = ExtensionEditKind.Delete, Path = path }), Is.True);

        Assert.That(File.Exists(path), Is.False);
        Assert.That(rig.OpenTabs, Is.Empty);
    }

    [AvaloniaTest]
    public async Task TheUsersUnsavedWork_IsNeverDeletedOrMoved()
    {
        var path = FileWith(Path.Combine("src", "mine.txt"), "saved");
        using var rig = NewRig();
        var tab = await rig.OpenAsync(path);
        tab.TextDocument.Insert(0, "unsaved ");
        tab.UpdateTextFromEditor(tab.TextDocument.Text);

        var folder = Path.GetDirectoryName(path)!;
        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Delete, Path = folder, Recursive = true }), Is.False);
        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Rename, Path = path, NewPath = path + "2" }), Is.False);

        Assert.That(File.Exists(path), Is.True);
        Assert.That(tab.TextDocument.Text, Is.EqualTo("unsaved saved"));
    }

    [AvaloniaTest]
    public async Task ARenameOfAFoldersCapitals_KeepsWhatIsInIt([Values] bool overwrite)
    {
        FileWith(Path.Combine("utils", "a.txt"), "kept");
        using var rig = NewRig();

        Assert.That(await Edit(rig, new ExtensionEditOperation
        {
            Kind = ExtensionEditKind.Rename, Overwrite = overwrite,
            Path = Path.Combine(_folder, "utils"), NewPath = Path.Combine(_folder, "Utils")
        }), Is.True);

        Assert.That(Directory.GetDirectories(_folder).Select(Path.GetFileName), Is.EqualTo(new[] { "Utils" }));
        Assert.That(File.ReadAllText(Path.Combine(_folder, "Utils", "a.txt")), Is.EqualTo("kept"));
    }

    [AvaloniaTest]
    public async Task AFolder_CannotReplaceTheOneItIsIn()
    {
        var file = FileWith(Path.Combine("pkg", "pkg", "a.txt"), "kept");
        var inner = Path.GetDirectoryName(file)!;
        var outer = Path.GetDirectoryName(inner)!;
        using var rig = NewRig();

        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Rename, Path = inner, NewPath = outer, Overwrite = true }), Is.False);
        Assert.Throws<IOException>(() => ExtensionFileSystem.Rename(inner, outer, overwrite: true));

        Assert.That(File.ReadAllText(file), Is.EqualTo("kept"));
    }

    [AvaloniaTest]
    public async Task AFolderWithContents_IsNotDeletedWithoutRecursive()
    {
        var inside = FileWith(Path.Combine("full", "a.txt"), "x");
        using var rig = NewRig();

        Assert.That(await Edit(rig, new ExtensionEditOperation
            { Kind = ExtensionEditKind.Delete, Path = Path.GetDirectoryName(inside)! }), Is.False);

        Assert.That(File.Exists(inside), Is.True);
    }
}
