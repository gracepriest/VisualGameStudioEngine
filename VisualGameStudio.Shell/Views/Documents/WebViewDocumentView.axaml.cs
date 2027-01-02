using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Shell.Views.Documents;

/// <summary>
/// Shows an extension's page in the browser control, or the page's source where there is none.
/// <para>The browser lives only while the tab is in front, as in VS Code: a page that wants to keep something uses
/// <c>setState</c>, which outlives it.</para>
/// </summary>
public partial class WebViewDocumentView : UserControl
{
    private WebViewDocumentViewModel? _document;
    private NativeWebView? _browser;

    public WebViewDocumentView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Show(DataContext as WebViewDocumentViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Show(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (VisualRoot != null) Show(DataContext as WebViewDocumentViewModel);
    }

    private void Show(WebViewDocumentViewModel? document)
    {
        if (document == _document) return;

        if (_document != null)
        {
            _document.PropertyChanged -= OnDocumentChanged;
            ThemeManager.ThemeChanged -= OnThemeChanged;
            RemoveBrowser();
        }
        _document = document;
        if (document == null) return;

        document.PropertyChanged += OnDocumentChanged;
        ThemeManager.ThemeChanged += OnThemeChanged;
        Load();
    }

    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WebViewDocumentViewModel.Address)) Load();
    }

    private void Load()
    {
        if (_document is not { } document || document.HtmlContent.Length == 0) return; // no page yet

        var problem = WebEngine.Problem ?? (document.Address.Length == 0 ? "The extension host could not serve this page." : null);
        SourceView.IsVisible = problem != null;
        SourceReason.Text = $"{problem} This is the page's source.";
        if (problem != null)
        {
            document.PageIsAway();
            return;
        }

        document.PageLoads();
        if (_browser == null)
        {
            _browser = new NativeWebView();
            _browser.EnvironmentRequested += WebEngine.Configure;
            _browser.NavigationStarted += OnNavigationStarted;
            _browser.NavigationCompleted += OnNavigationCompleted;
            _browser.NewWindowRequested += OnNewWindowRequested;
            _browser.WebMessageReceived += OnWebMessageReceived;
            PageHost.Children.Add(_browser);
        }
        _browser.Navigate(new Uri(document.Address));
    }

    private void RemoveBrowser()
    {
        if (_browser is not { } browser) return;
        _browser = null;
        _document?.PageIsAway();
        browser.NavigationStarted -= OnNavigationStarted;
        browser.NavigationCompleted -= OnNavigationCompleted;
        browser.NewWindowRequested -= OnNewWindowRequested;
        browser.WebMessageReceived -= OnWebMessageReceived;
        PageHost.Children.Remove(browser);
    }

    /// <summary>The tab shows this one page. A link out of it opens in the user's own browser.</summary>
    private void OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        if (e.Request is not { } target || _document is not { } document || IsOwnPage(target, document.Address)) return;
        e.Cancel = true;
        document.OpenLink(target.AbsoluteUri);
    }

    public static bool IsOwnPage(Uri target, string address) =>
        target.Scheme == "about" ||
        (Uri.TryCreate(address, UriKind.Absolute, out var own) &&
         target.GetLeftPart(UriPartial.Path) == own.GetLeftPart(UriPartial.Path));

    private void OnNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.Request is { } target) _document?.OpenLink(target.AbsoluteUri);
    }

    private async void OnNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess || sender is not NativeWebView browser || _document is not { } document) return;
        await RunAsync(browser, WebViewTheme.Script(this));
        if (browser != _browser) return; // closed while it was being coloured
        await document.SetPageReadyAsync(json => browser.InvokeScript(
            $"window.dispatchEvent(new MessageEvent('message', {{ data: {json}, origin: location.origin }}))"));
    }

    private void OnWebMessageReceived(object? sender, WebMessageReceivedEventArgs e)
    {
        if (e.Body is { } body) _document?.Receive(body);
    }

    private async void OnThemeChanged(object? sender, bool dark)
    {
        if (_browser is { } browser) await RunAsync(browser, WebViewTheme.Script(this));
    }

    private static async Task RunAsync(NativeWebView browser, string script)
    {
        try
        {
            await browser.InvokeScript(script);
        }
        catch (Exception ex)
        {
            // Nearly always a page that is already gone. ⛔ All of them: the callers are event handlers, where one more kind of
            // exception from the browser would end the IDE.
            System.Diagnostics.Debug.WriteLine($"[WebView] script not run: {ex.Message}");
        }
    }
}
