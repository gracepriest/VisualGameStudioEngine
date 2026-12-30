using System.Text;
using AvaloniaEdit.Document;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Editor.Formatting;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>
/// Answers an extension's <c>workspace.applyEdit()</c>. The whole edit is worked through in memory first, so one part that
/// cannot be done means nothing is changed. Everything up to the answer is synchronous on the UI thread: nobody can type
/// between the check and the change.
/// </summary>
public partial class MainWindowViewModel
{
    private int _closedFileVersion = 1;

    private void OnExtensionApplyEditRequested(object? sender, ApplyEditRequestedEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
        {
            if (e.Completion.Task.IsCompleted) return; // the host timed out and already told the extension "no"

            var reopen = new List<string>();
            var changing = false;
            try
            {
                if (FindProblem(e.Operations) is { } problem)
                {
                    _outputService?.WriteError(
                        $"[Extensions] An extension's edit was refused, nothing was changed: {problem}", OutputCategory.General);
                    e.Completion.TrySetResult(false);
                    return;
                }

                changing = true;
                foreach (var operation in e.Operations) Apply(operation, reopen);
                e.Completion.TrySetResult(true);
            }
            catch (Exception ex)
            {
                _outputService?.WriteError(
                    $"[Extensions] An extension's edit failed{(changing ? " and may be partly done" : ", nothing was changed")}: {ex.Message}",
                    OutputCategory.General);
                e.Completion.TrySetResult(false);
            }

            // After the answer: opening a file waits for its language server, and the extension should not.
            var active = _dockFactory.GetActiveDocument() as CodeEditorDocumentViewModel;
            foreach (var path in reopen.Where(File.Exists)) await OpenFileAsync(path);
            if (reopen.Count > 0 && active != null) _dockFactory.ActivateDocument(active);
        });
    }

    /// <summary>Why the edit cannot be done, or null when all of it can. Changes nothing.</summary>
    private string? FindProblem(IReadOnlyList<ExtensionEditOperation> operations)
    {
        // What the earlier operations will have done. The text is lazy: a renamed picture is never read.
        var files = new Dictionary<string, Lazy<string>>(StringComparer.OrdinalIgnoreCase);
        var gone = new List<string>();

        foreach (var op in operations)
        {
            if (op.Kind == ExtensionEditKind.Text)
            {
                if (op.Edits.Count == 0) continue;
                if (Find(op.Path) is not { } text) return $"'{op.Path}' does not exist";

                var document = new TextDocument(text.Value);
                if (!LspTextEditApplier.CanApply(document, op.Edits)) return $"its changes to '{op.Path}' overlap";
                LspTextEditApplier.Apply(document, op.Edits);
                var result = document.Text;
                files[op.Path] = new Lazy<string>(() => result);
                continue;
            }

            if (!Path.IsPathFullyQualified(op.Path)) return $"'{op.Path}' is not a file on this computer";

            switch (op.Kind)
            {
                case ExtensionEditKind.Create:
                    if (Exists(op.Path))
                    {
                        if (!op.Overwrite && op.IgnoreIfExists) continue;
                        if (!op.Overwrite || Directory.Exists(op.Path)) return $"'{op.Path}' already exists";
                        if (Unsaved(op.Path) is { } unsaved) return unsaved;
                    }
                    files[op.Path] = new Lazy<string>(() => Encoding.UTF8.GetString(op.Contents));
                    break;

                case ExtensionEditKind.Delete:
                    if (!Exists(op.Path))
                    {
                        if (op.IgnoreIfNotExists) continue;
                        return $"'{op.Path}' does not exist";
                    }
                    if (!op.Recursive && Directory.Exists(op.Path) && Directory.EnumerateFileSystemEntries(op.Path).Any())
                        return $"the folder '{op.Path}' is not empty";
                    if (Unsaved(op.Path) is { } lost) return lost;
                    Remove(op.Path);
                    break;

                case ExtensionEditKind.Rename:
                    if (!Path.IsPathFullyQualified(op.NewPath)) return $"'{op.NewPath}' is not a file on this computer";
                    if (!Exists(op.Path)) return $"'{op.Path}' does not exist";
                    var sameName = string.Equals(op.Path, op.NewPath, StringComparison.OrdinalIgnoreCase);
                    if (!sameName && IsInside(op.NewPath, op.Path)) return $"'{op.Path}' cannot move into itself";
                    if (!sameName && Exists(op.NewPath))
                    {
                        if (!op.Overwrite && op.IgnoreIfExists) continue;
                        if (!op.Overwrite) return $"'{op.NewPath}' already exists";
                        if (IsInside(op.Path, op.NewPath)) return $"'{op.Path}' cannot replace a folder it is inside of";
                        if (Unsaved(op.NewPath) is { } overwritten) return overwritten;
                    }
                    if (Unsaved(op.Path) is { } moved) return moved;
                    var content = Find(op.Path);
                    Remove(op.Path);
                    if (content != null) files[op.NewPath] = content;
                    break;
            }
        }

        return null;

        Lazy<string>? Find(string path)
        {
            if (files.TryGetValue(path, out var changed)) return changed;
            if (gone.Any(g => IsInside(path, g))) return null;
            if (_openDocuments.TryGetValue(path, out var open)) return new Lazy<string>(() => open.TextDocument.Text);
            return Path.IsPathFullyQualified(path) && File.Exists(path) ? new Lazy<string>(() => ReadForEdit(path).Text) : null;
        }

        bool Exists(string path) =>
            Find(path) != null || (!gone.Any(g => IsInside(path, g)) && Directory.Exists(path));

        void Remove(string path)
        {
            foreach (var inside in files.Keys.Where(f => IsInside(f, path)).ToList()) files.Remove(inside);
            gone.Add(path);
        }

        string? Unsaved(string path) =>
            _openDocuments.Values.FirstOrDefault(d => d.IsDirty && IsInside(d.FilePath, path)) is { } dirty
                ? $"'{dirty.FilePath}' has unsaved changes"
                : null;
    }

    private void Apply(ExtensionEditOperation op, List<string> reopen)
    {
        switch (op.Kind)
        {
            case ExtensionEditKind.Text when op.Edits.Count == 0:
                break;

            case ExtensionEditKind.Text when _openDocuments.TryGetValue(op.Path, out var open):
                ApplyToOpenDocument(open, op.Edits);
                break;

            case ExtensionEditKind.Text:
                var (text, encoding) = ReadForEdit(op.Path);
                var document = new TextDocument(text);
                LspTextEditApplier.Apply(document, op.Edits);
                File.WriteAllText(op.Path, document.Text, encoding);
                // An extension can hold a document the IDE has no tab for (openTextDocument).
                _ = _extensionService.NotifyDocumentChangedAsync(op.Path, ++_closedFileVersion, document.Text);
                _ = _extensionService.NotifyDocumentSavedAsync(op.Path, document.Text);
                break;

            case ExtensionEditKind.Create:
                if (File.Exists(op.Path) && !op.Overwrite) break;
                ExtensionFileSystem.WriteFile(op.Path, Convert.ToBase64String(op.Contents));
                if (_openDocuments.TryGetValue(op.Path, out var overwritten)) overwritten.SetContent(File.ReadAllText(op.Path));
                break;

            case ExtensionEditKind.Delete:
                if (!File.Exists(op.Path) && !Directory.Exists(op.Path)) break;
                ExtensionFileSystem.Delete(op.Path, op.Recursive);
                CloseTabsInside(op.Path);
                break;

            case ExtensionEditKind.Rename:
                var sameName = string.Equals(op.Path, op.NewPath, StringComparison.OrdinalIgnoreCase);
                if (!sameName && !op.Overwrite && (File.Exists(op.NewPath) || Directory.Exists(op.NewPath))) break;

                // Unsaved here means changed by this same edit: anything else was refused.
                foreach (var changed in OpenInside(op.Path).Where(d => d.IsDirty))
                    File.WriteAllText(changed.FilePath!, changed.TextDocument.Text);

                if (Path.GetDirectoryName(op.NewPath) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
                ExtensionFileSystem.Rename(op.Path, op.NewPath, op.Overwrite);

                if (!sameName) CloseTabsInside(op.NewPath);
                foreach (var old in CloseTabsInside(op.Path)) reopen.Add(op.NewPath + old[op.Path.Length..]);
                break;
        }
    }

    /// <summary>Undoable, and leaves the file unsaved, as typing would. The text is handed over here because a tab that is
    /// not showing has no editor to do it.</summary>
    private static void ApplyToOpenDocument(CodeEditorDocumentViewModel document, IReadOnlyList<TextEditInfo> edits)
    {
        LspTextEditApplier.Apply(document.TextDocument, edits);
        var text = document.TextDocument.Text;
        if (document.Text != text) document.UpdateTextFromEditor(text);
    }

    private List<CodeEditorDocumentViewModel> OpenInside(string path) =>
        _openDocuments.Values.Where(d => IsInside(d.FilePath, path)).ToList();

    private List<string> CloseTabsInside(string path)
    {
        var closed = OpenInside(path);
        _dockFactory.CloseWithoutAsking(() => closed.ForEach(_dockFactory.CloseDocument));
        return closed.Select(d => d.FilePath!).ToList();
    }

    /// <summary>True for <paramref name="path"/> itself and for anything in the folder it names.</summary>
    private static bool IsInside(string? file, string path) =>
        file != null && file.StartsWith(path, StringComparison.OrdinalIgnoreCase) &&
        (file.Length == path.Length || Path.EndsInDirectorySeparator(path) || file[path.Length] == Path.DirectorySeparatorChar);

    /// <summary>
    /// Keeps a byte order mark. Text that is not Unicode throws rather than being written back with its accented letters
    /// replaced.
    /// </summary>
    private static (string Text, Encoding Encoding) ReadForEdit(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, throwOnInvalidBytes: true));
        var text = reader.ReadToEnd();
        return (text, reader.CurrentEncoding);
    }
}
