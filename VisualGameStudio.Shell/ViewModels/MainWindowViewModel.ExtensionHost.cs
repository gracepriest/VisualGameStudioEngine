using Avalonia.Threading;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Utilities;

namespace VisualGameStudio.Shell.ViewModels;

/// <summary>What the window tells extensions (which folders and files are open), and what it takes back from one that is
/// switched off.</summary>
public partial class MainWindowViewModel
{
    private string? _openProjectFolder;

    // The themes each extension has put in the theme list, by extension id.
    private readonly Dictionary<string, HashSet<string>> _extensionThemeLabels = new(StringComparer.OrdinalIgnoreCase);

    private void ConnectExtensionHost()
    {
        ConnectExtensionUi();
        _workspaceService.WorkspaceChanged += (_, _) => _ = SendWorkspaceFoldersAsync();
        _extensionService.ExtensionHostStateChanged += (_, running) =>
        {
            if (running) OnUiThread(() =>
            {
                SendOpenDocuments();
                SendActiveEditor(again: true); // after the documents: it names one of them
            });
        };
        _extensionService.ExtensionDisabled += (_, e) => OnUiThread(() => RemoveThemesOf(e.Extension.Id));
        _extensionService.ExtensionUninstalled += (_, e) => OnUiThread(() => RemoveThemesOf(e.Extension.Id));
    }

    private static void OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    private async Task SendWorkspaceFoldersAsync()
    {
        var folders = new List<string>();
        if (!string.IsNullOrEmpty(_openProjectFolder)) folders.Add(_openProjectFolder);
        if (_workspaceService.Folders is { } workspace) folders.AddRange(workspace.Select(f => f.Path));

        try
        {
            await _extensionService.SetWorkspaceFoldersAsync(folders);
        }
        catch (Exception ex)
        {
            _outputService.WriteError(
                $"[Extensions] Could not tell extensions which folders are open: {ex.Message}", OutputCategory.General);
        }
    }

    /// <summary>A host that has just started, for the first time or after a crash, knows of no open file.</summary>
    private void SendOpenDocuments()
    {
        foreach (var (path, document) in _openDocuments.ToList())
        {
            var language = _documentLanguages.GetValueOrDefault(path) ?? LanguageFileTypes.GetEditorLanguageId(path);
            if (!string.IsNullOrEmpty(language))
            {
                _ = _extensionService.NotifyDocumentOpenedAsync(path, language, 1, document.TextDocument.Text);
            }
        }
    }

    private void RemoveThemesOf(string extensionId)
    {
        if (!_extensionThemeLabels.Remove(extensionId, out var labels)) return;

        foreach (var label in labels)
        {
            var inUse = string.Equals(ThemeManager.CurrentTheme, label, StringComparison.OrdinalIgnoreCase);
            var fallback = ThemeManager.IsDark ? "Dark" : "Light";
            ThemeManager.RemoveExtensionTheme(label);
            if (inUse) ThemeManager.Apply(fallback);
        }
    }
}
