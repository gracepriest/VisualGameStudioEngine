using CommunityToolkit.Mvvm.ComponentModel;
using VisualGameStudio.Core.Abstractions.ViewModels;

namespace VisualGameStudio.Shell.ViewModels.Documents;

/// <summary>A web page an extension opened with <c>vscode.window.createWebviewPanel()</c>.</summary>
public partial class WebViewDocumentViewModel : ViewModelBase, IDocumentViewModel
{
    private readonly List<(string Json, TaskCompletionSource<bool> Delivered)> _waiting = new();
    private Func<string, Task>? _deliver;
    private bool _closed;
    private bool _away;

    [ObservableProperty]
    private string _htmlContent = "";

    /// <summary>Where the page is served, or empty when it has none: then its source is all there is to show.</summary>
    [ObservableProperty]
    private string _address = "";

    [ObservableProperty]
    private string _title = "Page";

    public string PanelId { get; }

    public string ViewType { get; }

    public string ExtensionId { get; }

    public string Id => $"webview:{PanelId}";
    public string? FilePath => null;
    public bool IsDirty => false;
    public bool CanClose => true;

    public event EventHandler? DirtyChanged { add { } remove { } }
    public event EventHandler? TitleChanged;

    /// <summary>The page sent something to its extension.</summary>
    public event EventHandler<string>? MessageReceived;

    /// <summary>The page wants a web address opened, which happens outside the IDE.</summary>
    public event EventHandler<string>? LinkOpened;

    public WebViewDocumentViewModel(string panelId, string viewType, string extensionId, string? title = null)
    {
        PanelId = panelId;
        ViewType = viewType;
        ExtensionId = extensionId;
        if (!string.IsNullOrEmpty(title)) _title = title;
    }

    partial void OnTitleChanged(string value) => TitleChanged?.Invoke(this, EventArgs.Empty);

    public void SetPage(string html, string address)
    {
        HtmlContent = html;
        Address = address;
    }

    public void Receive(string body) => MessageReceived?.Invoke(this, body);

    public void OpenLink(string address) => LinkOpened?.Invoke(this, address);

    /// <summary>
    /// Passes a message to the page. One that comes before the page has loaded waits for it, because extensions send the
    /// first one right after setting the HTML. One for a page that is not on the screen is lost, as in VS Code: the page
    /// starts again when its tab is shown again.
    /// </summary>
    public Task<bool> PostAsync(string json)
    {
        if (_closed || _away) return Task.FromResult(false);
        var message = (json, new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
        _waiting.Add(message);
        _ = DeliverAsync();
        return message.Item2.Task;
    }

    /// <summary>The page is being loaded, so messages wait from here on.</summary>
    public void PageLoads()
    {
        _deliver = null;
        _away = false;
    }

    /// <summary>The page has loaded: this is how to reach it.</summary>
    public Task SetPageReadyAsync(Func<string, Task> deliver)
    {
        _deliver = deliver;
        return DeliverAsync();
    }

    /// <summary>The page left the screen, or cannot be shown.</summary>
    public void PageIsAway()
    {
        _away = true;
        LoseWaiting();
    }

    private void LoseWaiting()
    {
        _deliver = null;
        foreach (var (_, delivered) in _waiting) delivered.TrySetResult(false);
        _waiting.Clear();
    }

    private async Task DeliverAsync()
    {
        while (_deliver is { } deliver && _waiting.Count > 0)
        {
            var (json, delivered) = _waiting[0];
            _waiting.RemoveAt(0);
            try
            {
                await deliver(json);
                delivered.TrySetResult(true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WebView] message not delivered: {ex.Message}");
                delivered.TrySetResult(false); // the page went away while it was being told
            }
        }
    }

    /// <summary>The tab is gone.</summary>
    public void MarkClosed()
    {
        _closed = true;
        LoseWaiting();
    }

    // There is nothing to save in a page.
    public Task<bool> SaveAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<bool> SaveAsAsync(string path, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<bool> CloseAsync() => Task.FromResult(true);
}
