using System.Text.Json;

namespace VisualGameStudio.Core.Abstractions.Services;

/// <summary>
/// What extensions may ask the IDE to show or do. The IDE implements it and hands it to <see cref="IExtensionService.Ui"/>.
/// Called from a background thread. A method that throws refuses the request, and the extension gets its message.
/// </summary>
public interface IExtensionUi
{
    #region Questions

    /// <summary>The places of the items picked, or null when the user closed the list.</summary>
    Task<IReadOnlyList<int>?> PickAsync(ExtensionPick pick, CancellationToken withdrawn);

    /// <param name="validate">Answers what is wrong with a text, or null.</param>
    /// <returns>Null when the user closed the box.</returns>
    Task<string?> AskTextAsync(ExtensionInput input, Func<string, Task<string?>> validate, CancellationToken withdrawn);

    /// <summary>The files or folders chosen, or null.</summary>
    Task<IReadOnlyList<string>?> ChooseFilesAsync(ExtensionFileDialog dialog);

    Task<string?> ChooseSaveFileAsync(ExtensionFileDialog dialog);

    #endregion

    #region Editor and settings

    Task<bool> ShowDocumentAsync(string uri, ExtensionDocumentOptions options);

    Task<IReadOnlyList<string>> GetLanguagesAsync();

    /// <summary>False when the document is not open or the language is not known.</summary>
    Task<bool> SetLanguageAsync(string uri, string languageId);

    /// <param name="value">Null takes the setting away.</param>
    Task UpdateSettingAsync(string key, JsonElement? value, bool workspace);

    Task<string> ReadClipboardAsync();

    Task WriteClipboardAsync(string text);

    /// <summary>Opens a web or mail address outside the IDE.</summary>
    Task<bool> OpenExternalAsync(string uri);

    Task ExecuteCommandAsync(string command, JsonElement arguments);

    Task<IReadOnlyList<string>> GetCommandsAsync();

    #endregion

    #region Running things

    /// <param name="name">The name of a launch configuration, when <paramref name="configuration"/> is null.</param>
    Task<bool> StartDebuggingAsync(string? name, JsonElement? configuration, bool noDebug);

    Task StopDebuggingAsync();

    /// <summary>Runs a task to its end and answers its exit code.</summary>
    Task<int> RunTaskAsync(ExtensionTask task, CancellationToken stop);

    #endregion

    #region Web pages

    void CreateWebView(string webviewId, string extensionId, string viewType, string title, bool preserveFocus);

    /// <param name="address">Where the page is served, or empty when it could not be: then there is only its source to show.</param>
    void SetWebViewPage(string webviewId, string html, string address);

    void SetWebViewTitle(string webviewId, string title);

    void RevealWebView(string webviewId, bool preserveFocus);

    void CloseWebView(string webviewId);

    /// <summary>Passes a message, as JSON, to the page. False when no page could take it.</summary>
    Task<bool> PostToWebViewAsync(string webviewId, string messageJson);

    #endregion

    #region Trees, status bar and output

    void CreateTreeView(string viewId, string extensionId, string title);

    void UpdateTreeView(string viewId, string title, string description, string message);

    /// <param name="element">The row whose children changed, or null for the whole tree.</param>
    void RefreshTreeView(string viewId, string? element);

    /// <param name="path">The rows from the top of the tree down to the wanted one.</param>
    Task RevealTreeItemAsync(string viewId, IReadOnlyList<string> path, bool select, bool focus, bool expand);

    void CloseTreeView(string viewId);

    void UpdateStatusBarItem(ExtensionStatusBarItem item);

    void RemoveStatusBarItem(string id);

    void ShowOutput(bool preserveFocus);

    #endregion

    /// <summary>The extension host stopped or crashed, so everything extensions put on the screen is dead.</summary>
    void HostStopped();
}

/// <summary>A list for the user to pick from.</summary>
public record ExtensionPick
{
    public string Title { get; init; } = "";
    public string PlaceHolder { get; init; } = "";
    public bool CanPickMany { get; init; }
    public bool MatchOnDescription { get; init; }
    public bool MatchOnDetail { get; init; }
    public List<ExtensionPickItem> Items { get; init; } = new();
}

public record ExtensionPickItem
{
    public string Label { get; init; } = "";
    public string Description { get; init; } = "";
    public string Detail { get; init; } = "";
    public bool Picked { get; init; }
    public bool IsSeparator { get; init; }
}

public record ExtensionInput
{
    public string Title { get; init; } = "";
    public string Prompt { get; init; } = "";
    public string PlaceHolder { get; init; } = "";
    public string Value { get; init; } = "";
    public bool Password { get; init; }
}

public record ExtensionFileDialog
{
    public string Title { get; init; } = "";
    public string DefaultPath { get; init; } = "";
    public List<ExtensionFileFilter> Filters { get; init; } = new();
    public bool Folders { get; init; }
    public bool Many { get; init; }
}

public record ExtensionFileFilter
{
    public string Name { get; init; } = "";
    public List<string> Extensions { get; init; } = new();
}

public record ExtensionDocumentOptions
{
    public bool PreserveFocus { get; init; }
    public ExtensionSelection? Selection { get; init; }
}

/// <summary>A selection, from zero. The caret is at the active end.</summary>
public record ExtensionSelection
{
    public int AnchorLine { get; init; }
    public int AnchorCharacter { get; init; }
    public int ActiveLine { get; init; }
    public int ActiveCharacter { get; init; }
}

public record ExtensionTask
{
    public string Name { get; init; } = "";
    public bool IsShell { get; init; }
    public string Command { get; init; } = "";
    public List<string> Args { get; init; } = new();
    public string? Cwd { get; init; }
    public Dictionary<string, string?>? Env { get; init; }
}

public record ExtensionStatusBarItem
{
    public string Id { get; init; } = "";
    public string Text { get; init; } = "";
    public string? Tooltip { get; init; }
    public bool HasCommand { get; init; }
    public bool OnRight { get; init; }
    public int Priority { get; init; }
}
