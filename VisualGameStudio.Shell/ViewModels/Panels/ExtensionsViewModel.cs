using System.Collections.ObjectModel;
using System.Timers;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Abstractions.ViewModels;
using VisualGameStudio.Editor.Utils;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Shell.ViewModels.Panels;

/// <summary>
/// The Extensions panel: finds extensions on Open VSX and installs, updates, enables, disables and removes them.
/// <para>What is installed, and in what state, is the extension service's to say. The panel shows it and never touches the
/// extensions' folders.</para>
/// </summary>
public partial class ExtensionsViewModel : ViewModelBase, IDisposable
{
    /// <summary>
    /// The registry client. The panel used to hold its own HttpClient, its own base URLs and its own
    /// copy of the response DTOs — the last of the four Open VSX clients that existed in this repo.
    /// </summary>
    private readonly OpenVsxClient _openVsxClient;

    /// <summary>
    /// True when this ViewModel created the client — i.e. the designer's parameterless path. The
    /// container's client is shared with VsixInstaller and outlives this panel.
    /// </summary>
    private readonly bool _ownsOpenVsxClient;

    private readonly System.Timers.Timer _searchDebounceTimer;
    private CancellationTokenSource? _searchCts;
    private IExtensionService? _extensionService;

    private bool _shown;
    private bool _extensionsLoaded;
    private bool _checkingForUpdates;
    private bool _checkedOnItsOwn;

    [ObservableProperty]
    private ObservableCollection<ExtensionItemViewModel> _installedExtensions = new();

    [ObservableProperty]
    private ObservableCollection<ExtensionItemViewModel> _searchResults = new();

    [ObservableProperty]
    private string _searchQuery = "";

    [ObservableProperty]
    private bool _isSearching;

    /// <summary>An extension is being installed, updated, enabled, disabled or removed; one at a time.</summary>
    [ObservableProperty]
    private bool _isWorking;

    [ObservableProperty]
    private ExtensionItemViewModel? _selectedExtension;

    [ObservableProperty]
    private bool _showDetail;

    /// <summary>"Installed", "Popular", "Recommended" or "Search".</summary>
    [ObservableProperty]
    private string _activeFilter = "Installed";

    [ObservableProperty]
    private string _statusMessage = "";

    /// <summary>A search finished and matched nothing. Not set by one that failed, whose answer is unknown.</summary>
    [ObservableProperty]
    private bool _foundNothing;

    /// <summary>The page of the detail view: "Details" or "Changelog".</summary>
    [ObservableProperty]
    private string _detailPage = "Details";

    /// <param name="openVsxClient">
    /// The shared registry client. Optional so the designer's parameterless construction still
    /// works; the container passes its singleton, which is the same instance VsixInstaller uses.
    /// </param>
    public ExtensionsViewModel(OpenVsxClient? openVsxClient = null)
    {
        _openVsxClient = openVsxClient ?? new OpenVsxClient();
        _ownsOpenVsxClient = openVsxClient == null;

        _searchDebounceTimer = new System.Timers.Timer(400);
        _searchDebounceTimer.AutoReset = false;
        _searchDebounceTimer.Elapsed += OnSearchDebounceElapsed;
    }

    /// <summary>
    /// Sets the extension service for proper install/activate integration.
    /// Called from MainWindowViewModel after DI construction.
    /// </summary>
    public void SetExtensionService(IExtensionService extensionService)
    {
        _extensionService = extensionService;

        extensionService.ExtensionInstalled += OnExtensionChanged;
        extensionService.ExtensionUninstalled += OnExtensionChanged;
        extensionService.ExtensionEnabled += OnExtensionChanged;
        extensionService.ExtensionDisabled += OnExtensionChanged;
        extensionService.ExtensionActivated += OnExtensionChanged;

        ShowInstalled();
    }

    /// <summary>The panel is on screen.</summary>
    public void OnShown()
    {
        _shown = true;
        CheckForUpdatesOnce();
    }

    /// <summary>The service has found the extensions installed on this computer.</summary>
    public void OnExtensionsLoaded()
    {
        _extensionsLoaded = true;
        ShowInstalled();
        CheckForUpdatesOnce();
    }

    /// <summary>Asks Open VSX on its own accord once, and not before somebody looks at the panel.</summary>
    private void CheckForUpdatesOnce()
    {
        if (!_shown || !_extensionsLoaded || _checkedOnItsOwn) return;
        _checkedOnItsOwn = true;
        _ = CheckForUpdatesAsync();
    }

    private void OnExtensionChanged(object? sender, ExtensionEventArgs e)
    {
        // The service raises these on whatever thread the extension host answered on.
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) ShowInstalled();
        else Avalonia.Threading.Dispatcher.UIThread.Post(ShowInstalled);
    }

    /// <summary>Brings the lists in line with the service. Items are kept, not replaced, so a selection survives.</summary>
    private void ShowInstalled()
    {
        var installed = _extensionService?.InstalledExtensions ?? Array.Empty<Extension>();

        foreach (var gone in InstalledExtensions.Where(i => !installed.Any(e => IsSame(i, e.Id))).ToList())
        {
            InstalledExtensions.Remove(gone);
        }

        foreach (var extension in installed)
        {
            var item = InstalledExtensions.FirstOrDefault(i => IsSame(i, extension.Id));
            if (item == null)
            {
                InstalledExtensions.Add(item = new ExtensionItemViewModel
                {
                    Namespace = extension.Id,
                    Name = extension.Manifest?.Name ?? extension.Name,
                    Publisher = extension.Publisher
                });
            }

            item.DisplayName = string.IsNullOrEmpty(extension.Name) ? extension.Id : extension.Name;
            item.Description = extension.Description;
            if (item.Version != extension.Version)
            {
                item.Version = extension.Version;
                item.AvailableVersion = null;
            }
            item.Categories = new ObservableCollection<string>(extension.Categories);
            ShowState(item, extension);
            _ = LoadIconAsync(item, extension.IconPath);
        }

        foreach (var result in SearchResults)
        {
            ShowState(result, installed.FirstOrDefault(e => IsSame(result, e.Id)));
        }
    }

    private static bool IsSame(ExtensionItemViewModel item, string id) =>
        item.Namespace.Equals(id, StringComparison.OrdinalIgnoreCase);

    private void ShowState(ExtensionItemViewModel item, Extension? extension)
    {
        item.IsInstalled = extension != null;
        item.IsEnabled = extension?.IsEnabled ?? false;
        item.InstallPath = extension?.InstallPath;
        if (extension != null)
        {
            item.Status = !extension.IsEnabled ? "Disabled" : extension.Status == ExtensionStatus.Error ? "Did not start" : "";
        }
    }

    partial void OnSearchQueryChanged(string value)
    {
        _searchDebounceTimer.Stop();
        if (!string.IsNullOrWhiteSpace(value))
        {
            _searchDebounceTimer.Start();
        }
        else if (ActiveFilter == "Search")
        {
            SetFilter("Installed");
        }
    }

    partial void OnSelectedExtensionChanged(ExtensionItemViewModel? value)
    {
        ShowDetail = value != null;
        DetailPage = "Details";
        if (value != null)
        {
            _ = LoadDetailsAsync(value);
        }
    }

    private void OnSearchDebounceElapsed(object? sender, ElapsedEventArgs e)
    {
        // Timer callbacks arrive on a threadpool thread. SearchMarketplaceAsync
        // mutates UI-bound state (SearchResults, IsSearching, ...), so it must
        // start on the UI thread; its awaits then also resume there.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var query = SearchQuery;
            if (!string.IsNullOrWhiteSpace(query))
            {
                _ = SearchMarketplaceAsync("Search", query, "relevance");
            }
        });
    }

    [RelayCommand]
    private async Task InstallAsync(ExtensionItemViewModel? extension)
    {
        if (extension == null || extension.IsInstalled) return;

        await ChangeAsync(extension, "Installing", "installed", "install", async service =>
        {
            // ⛔ Not the search result's download link: for an extension with native parts that is a build for
            // whichever platform the registry lists first. Only the details name the one for this computer.
            var detail = await _openVsxClient.GetExtensionAsync(extension.Publisher, extension.Name);
            if (detail == null) return "it is no longer on Open VSX";

            var platform = OpenVsxExtensionDetail.CurrentPlatform;
            if (detail.DownloadUrlFor(platform) is not { } url) return $"it has no version for this computer ({platform})";

            // ⛔ NOTHING TO DO AFTER THIS. The service loads the contributions and activates; a discovery or an
            // activation from here would register the same extension twice, with keybindings that fire twice.
            var result = await service.InstallFromUrlAsync(url);
            return result.Success ? null : result.Error ?? "unknown error";
        });
    }

    [RelayCommand]
    private async Task UninstallAsync(ExtensionItemViewModel? extension)
    {
        if (extension is not { IsInstalled: true }) return;

        await ChangeAsync(extension, "Uninstalling", "uninstalled", "uninstall", async service =>
            await service.UninstallAsync(extension.Namespace) ? null : "one of its files may be in use. See the Output panel");
    }

    [RelayCommand]
    private async Task UpdateAsync(ExtensionItemViewModel? extension)
    {
        if (extension is not { IsInstalled: true }) return;

        await ChangeAsync(extension, "Updating", "updated", "update", async service =>
        {
            var result = await service.UpdateAsync(extension.Namespace);
            return result.Success ? null : result.Error ?? "unknown error";
        });

        if (SelectedExtension == extension) await LoadDetailsAsync(extension);
    }

    [RelayCommand]
    private async Task EnableAsync(ExtensionItemViewModel? extension)
    {
        if (extension is not { CanEnable: true }) return;

        await ChangeAsync(extension, "Enabling", "enabled", "enable", async service =>
            await service.EnableAsync(extension.Namespace) ? null : "see the Output panel");
    }

    [RelayCommand]
    private async Task DisableAsync(ExtensionItemViewModel? extension)
    {
        if (extension is not { CanDisable: true }) return;

        await ChangeAsync(extension, "Disabling", "disabled", "disable", async service =>
            await service.DisableAsync(extension.Namespace) ? null : "see the Output panel");
    }

    /// <summary>Does one thing to an extension and says how it went.</summary>
    /// <param name="change">Returns why it could not be done, or null when it was.</param>
    private async Task ChangeAsync(ExtensionItemViewModel extension, string doing, string done, string verb,
        Func<IExtensionService, Task<string?>> change)
    {
        if (IsWorking) return;

        IsWorking = true;
        StatusMessage = $"{doing} {extension.DisplayName}...";
        string? problem;
        try
        {
            // Without a service only from the designer's parameterless construction.
            problem = _extensionService is { } service ? await change(service) : "the extension service is unavailable";
        }
        catch (Exception ex)
        {
            problem = ex.Message;
        }

        IsWorking = false;
        ShowInstalled();
        StatusMessage = problem != null ? $"Could not {verb} {extension.DisplayName}: {problem}."
            : extension.IsInstalled && extension.Status == "Did not start"
                ? $"{extension.DisplayName} {done}, but it did not start. See the Output panel."
                : $"{extension.DisplayName} {done}.";
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        ShowInstalled();
        await CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_extensionService == null || _checkingForUpdates) return;

        _checkingForUpdates = true;
        StatusMessage = "Checking for updates...";
        try
        {
            var updates = await _extensionService.CheckForUpdatesAsync();
            foreach (var item in InstalledExtensions)
            {
                item.AvailableVersion = updates.FirstOrDefault(u => IsSame(item, u.Extension.Id))?.NewVersion;
            }

            StatusMessage = updates.Count switch
            {
                0 => "No updates found.",
                1 => "1 update available.",
                _ => $"{updates.Count} updates available."
            };
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not check for updates: {ex.Message}";
        }
        finally
        {
            _checkingForUpdates = false;
        }
    }

    [RelayCommand]
    private void OpenExtensionSettings()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vgs", "extensions");
        if (Directory.Exists(folder))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
    }

    [RelayCommand]
    private void SetFilter(string filter)
    {
        _searchDebounceTimer.Stop();
        SelectedExtension = null;

        switch (filter)
        {
            case "Installed":
                _searchCts?.Cancel();
                IsSearching = false;
                FoundNothing = false;
                ActiveFilter = filter;
                break;
            case "Popular":
                _ = SearchMarketplaceAsync(filter, "", "downloadCount");
                break;
            case "Recommended":
                _ = SearchMarketplaceAsync(filter, "", "rating");
                break;
        }
    }

    [RelayCommand]
    private void SetDetailPage(string page) => DetailPage = page;

    [RelayCommand]
    private void BackToList() => SelectedExtension = null;

    private async Task SearchMarketplaceAsync(string filter, string query, string sortBy)
    {
        _searchCts?.Cancel();
        var search = _searchCts = new CancellationTokenSource();

        IsSearching = true;
        FoundNothing = false;
        ActiveFilter = filter;
        try
        {
            var found = await _openVsxClient.SearchAsync(
                query, sortBy: sortBy, sortOrder: "desc", limit: 30, ct: search.Token);

            // ⛔ Cancellation is checked BEFORE the error channel, and the order is load-bearing.
            // SearchAsync deliberately never throws — it turns every failure into Error, INCLUDING
            // the OperationCanceledException raised when the next keystroke supersedes this search.
            // Reading Error first would flash "Search failed: A task was canceled" at anyone typing
            // faster than the 400ms debounce.
            if (search.IsCancellationRequested) return;

            SearchResults.Clear();

            // An empty list means the registry genuinely matched nothing; a non-null Error means
            // the answer is unknown. The panel could previously only ever say "No extensions found",
            // including when Open VSX was down (9da01b0).
            if (found.Error != null)
            {
                StatusMessage = $"Search failed: {found.Error}";
                return;
            }

            foreach (var ext in found.Extensions)
            {
                var item = new ExtensionItemViewModel
                {
                    Name = ext.Name,
                    DisplayName = ext.DisplayName ?? ext.Name,
                    Description = ext.Description ?? "",
                    Version = ext.Version,
                    Publisher = ext.Namespace,
                    Namespace = $"{ext.Namespace}.{ext.Name}",
                    Rating = ext.AverageRating ?? 0,
                    // Open VSX counts downloads in a long; the panel binds an int. Saturating
                    // rather than casting, because an unchecked narrowing would wrap a very
                    // popular extension's count to a negative number.
                    InstallCount = (int)Math.Min(ext.DownloadCount, int.MaxValue),
                    Categories = new ObservableCollection<string>(ext.Categories ?? new())
                };
                SearchResults.Add(item);
                _ = LoadIconAsync(item, ext.Files?.GetValueOrDefault("icon"), search.Token);
            }

            ShowInstalled();
            FoundNothing = SearchResults.Count == 0;
            StatusMessage = FoundNothing ? "No extensions found" : $"Found {SearchResults.Count} extension(s)";
        }
        catch (Exception ex) when (!search.IsCancellationRequested)
        {
            StatusMessage = $"Search failed: {ex.Message}";
        }
        finally
        {
            // A search that was overtaken leaves the busy sign to the one that overtook it.
            if (_searchCts == search) IsSearching = false;
        }
    }

    /// <summary>Loads the readme and changelog: an installed extension's own, otherwise those on Open VSX.</summary>
    private async Task LoadDetailsAsync(ExtensionItemViewModel extension)
    {
        var version = extension.Version;
        if (extension.DetailsVersion == version) return;

        extension.Readme = "Loading...";
        extension.Changelog = "Loading...";
        try
        {
            string? readme, changelog;
            if (extension.InstallPath is { Length: > 0 } folder)
            {
                readme = await ReadInstalledAsync(folder, "readme");
                changelog = await ReadInstalledAsync(folder, "changelog");
            }
            else
            {
                var detail = await _openVsxClient.GetExtensionAsync(extension.Publisher, extension.Name)
                    ?? throw new InvalidOperationException("it is no longer on Open VSX");
                extension.InstallCount = (int)Math.Min(detail.DownloadCount, int.MaxValue);
                if (detail.Deprecated && !extension.IsInstalled) extension.Status = "No longer maintained";
                readme = await DownloadAsync(detail, "readme");
                changelog = await DownloadAsync(detail, "changelog");
            }

            extension.Readme = await Task.Run(() => MarkdownLite.ToPlainText(readme)) is { Length: > 0 } text
                ? text : "This extension has no readme.";
            extension.Changelog = await Task.Run(() => MarkdownLite.ToPlainText(changelog)) is { Length: > 0 } changes
                ? changes : "This extension has no changelog.";
            extension.DetailsVersion = version;
        }
        catch (Exception ex)
        {
            extension.Readme = extension.Changelog = $"The details could not be loaded: {ex.Message}";
        }
    }

    /// <summary>Shows an extension's picture when it has loaded. One that cannot be had leaves the general picture.</summary>
    private async Task LoadIconAsync(ExtensionItemViewModel item, string? source, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(source) || item.IconSource == source) return;
        item.IconSource = source;
        try
        {
            var bytes = Path.IsPathRooted(source)
                ? await File.ReadAllBytesAsync(source, ct)
                : await _openVsxClient.GetBytesAsync(source, maxBytes: 2 * 1024 * 1024, ct);
            var icon = await Task.Run(() => Bitmap.DecodeToWidth(new MemoryStream(bytes), 96), ct);
            if (item.IconSource == source) item.Icon = icon;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"No icon for {item.Namespace}: {ex.Message}");
        }
    }

    private static async Task<string?> ReadInstalledAsync(string folder, string name)
    {
        var file = Directory.EnumerateFiles(folder).FirstOrDefault(f =>
            Path.GetFileName(f).Equals(name + ".md", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(f).Equals(name + ".txt", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        return file == null ? null : await File.ReadAllTextAsync(file);
    }

    private async Task<string?> DownloadAsync(OpenVsxExtensionDetail detail, string name) =>
        detail.Files?.GetValueOrDefault(name) is { Length: > 0 } url ? await _openVsxClient.GetTextAsync(url) : null;

    public void Dispose()
    {
        if (_extensionService is { } service)
        {
            service.ExtensionInstalled -= OnExtensionChanged;
            service.ExtensionUninstalled -= OnExtensionChanged;
            service.ExtensionEnabled -= OnExtensionChanged;
            service.ExtensionDisabled -= OnExtensionChanged;
            service.ExtensionActivated -= OnExtensionChanged;
        }

        _searchDebounceTimer.Stop();
        _searchDebounceTimer.Elapsed -= OnSearchDebounceElapsed;
        _searchDebounceTimer.Dispose();

        _searchCts?.Cancel();

        // Only the designer's self-built client. The container's is shared with VsixInstaller and
        // disposing it here would break installs.
        if (_ownsOpenVsxClient)
        {
            _openVsxClient.Dispose();
        }
    }
}
