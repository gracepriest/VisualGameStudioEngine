using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// API client for the Open VSX Registry (https://open-vsx.org).
/// Enables searching, browsing, and downloading VS Code extensions.
/// </summary>
public class OpenVsxClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly HttpClient _httpClient;
    private bool _disposed;

    /// <summary>
    /// Base URL for the Open VSX API.
    /// </summary>
    public string BaseUrl { get; }

    public OpenVsxClient(string? baseUrl = null)
    {
        BaseUrl = baseUrl ?? "https://open-vsx.org";
        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(BaseUrl),
            Timeout = TimeSpan.FromSeconds(30)
        };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "VisualGameStudio/1.0");
        _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
    }

    /// <summary>
    /// Searches for extensions on the Open VSX Registry.
    /// </summary>
    /// <param name="query">Search query string.</param>
    /// <param name="category">Optional category filter (e.g., "Themes", "Programming Languages").</param>
    /// <param name="sortBy">Sort criteria: "relevance", "downloadCount", "rating", "timestamp". Anything else is a 400.</param>
    /// <param name="sortOrder">Sort direction: "asc" or "desc".</param>
    /// <param name="limit">Maximum number of results (default 20, max 100).</param>
    /// <param name="offset">Offset for pagination.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<OpenVsxSearchResult> SearchAsync(
        string query,
        string? category = null,
        string sortBy = "relevance",
        string sortOrder = "desc",
        int limit = 20,
        int offset = 0,
        CancellationToken ct = default)
    {
        try
        {
            var url = $"/api/-/search?query={Uri.EscapeDataString(query)}&size={limit}&offset={offset}&sortBy={sortBy}&sortOrder={sortOrder}";
            if (!string.IsNullOrEmpty(category))
            {
                url += $"&category={Uri.EscapeDataString(category)}";
            }

            var response = await _httpClient.GetAsync(url, ct);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<OpenVsxSearchResult>(JsonOptions, ct);
            return result ?? new OpenVsxSearchResult();
        }
        catch (Exception ex)
        {
            // Deliberately does NOT throw: search runs on a keystroke path, where an exception is
            // worse than a message. But it must not report failure as emptiness either — the
            // caller gets the reason and decides how to show it.
            System.Diagnostics.Debug.WriteLine($"OpenVSX search failed: {ex.Message}");
            return new OpenVsxSearchResult { Error = ex.Message };
        }
    }

    /// <summary>
    /// Gets detailed information about a specific extension.
    /// </summary>
    /// <param name="publisher">Publisher namespace (e.g., "redhat").</param>
    /// <param name="name">Extension name (e.g., "java").</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Null when the registry has no such extension. Any other failure throws: "not there" and "could not
    /// ask" are different answers.</returns>
    public Task<OpenVsxExtensionDetail?> GetExtensionAsync(string publisher, string name, CancellationToken ct = default) =>
        GetDetailAsync($"/api/{Uri.EscapeDataString(publisher)}/{Uri.EscapeDataString(name)}", ct);

    private async Task<OpenVsxExtensionDetail?> GetDetailAsync(string url, CancellationToken ct)
    {
        using var response = await _httpClient.GetAsync(url, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OpenVsxExtensionDetail>(JsonOptions, ct);
    }

    /// <summary>Downloads a text file the registry lists for an extension, such as its readme.</summary>
    public async Task<string> GetTextAsync(string url, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("*/*");
        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    /// <summary>Downloads a small file the registry lists for an extension, such as its icon. Throws when it is larger
    /// than <paramref name="maxBytes"/>.</summary>
    public async Task<byte[]> GetBytesAsync(string url, int maxBytes, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("*/*");
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(maxBytes);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>
    /// Gets information about a specific version of an extension.
    /// </summary>
    /// <param name="publisher">Publisher namespace.</param>
    /// <param name="name">Extension name.</param>
    /// <param name="version">Specific version string (e.g., "1.2.3").</param>
    /// <param name="ct">Cancellation token.</param>
    public Task<OpenVsxExtensionDetail?> GetExtensionVersionAsync(
        string publisher,
        string name,
        string version,
        CancellationToken ct = default) =>
        GetDetailAsync(
            $"/api/{Uri.EscapeDataString(publisher)}/{Uri.EscapeDataString(name)}/{Uri.EscapeDataString(version)}", ct);

    /// <summary>
    /// Gets popular extensions from the registry.
    /// </summary>
    /// <param name="limit">Maximum number of results.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<OpenVsxSearchResult> GetPopularAsync(int limit = 20, CancellationToken ct = default)
    {
        return await SearchAsync("", sortBy: "downloadCount", sortOrder: "desc", limit: limit, ct: ct);
    }

    /// <summary>
    /// Gets recently updated extensions from the registry.
    /// </summary>
    /// <param name="limit">Maximum number of results.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<OpenVsxSearchResult> GetRecentAsync(int limit = 20, CancellationToken ct = default)
    {
        return await SearchAsync("", sortBy: "timestamp", sortOrder: "desc", limit: limit, ct: ct);
    }

    /// <summary>
    /// Gets top-rated extensions from the registry.
    /// </summary>
    /// <param name="limit">Maximum number of results.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<OpenVsxSearchResult> GetTopRatedAsync(int limit = 20, CancellationToken ct = default)
    {
        return await SearchAsync("", sortBy: "rating", sortOrder: "desc", limit: limit, ct: ct);
    }

    /// <summary>
    /// Downloads a VSIX file for an extension. Returns the byte stream.
    /// </summary>
    /// <param name="downloadUrl">Direct download URL from the extension detail's Files dictionary.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<Stream> DownloadVsixAsync(string downloadUrl, CancellationToken ct = default)
    {
        var response = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStreamAsync(ct);
    }

    /// <summary>
    /// Downloads a VSIX file to a specified path on disk, with optional progress reporting.
    /// </summary>
    /// <param name="downloadUrl">Direct download URL from the extension detail's Files dictionary.</param>
    /// <param name="destinationPath">Local path to save the .vsix file.</param>
    /// <param name="progress">Optional progress reporter (bytes downloaded, total bytes).</param>
    /// <param name="ct">Cancellation token.</param>
    /// <remarks>
    /// Delegates to <see cref="FileDownloader"/>, which is this method's own loop lifted out and
    /// fixed of three hazards it had. Keeping the signature means callers are unaffected.
    ///
    /// <list type="number">
    /// <item><b>A 30-second cap on the whole transfer.</b> The constructor sets
    /// <c>Timeout = 30s</c> on <c>_httpClient</c>, which is right for the JSON API calls — but under
    /// <c>ResponseHeadersRead</c> that timeout covers the BODY read too, so any VSIX taking longer
    /// than 30 seconds was aborted mid-stream. FileDownloader uses an infinite client timeout and a
    /// per-call deadline instead.</item>
    /// <item><b>No staging.</b> It streamed straight into <c>File.Create(destinationPath)</c>, so a
    /// failed transfer left a TRUNCATED .vsix exactly where a valid one belongs — which then
    /// extracts as a corrupt archive rather than reporting a download failure. FileDownloader
    /// stages through <c>.partial</c> and moves only on success.</item>
    /// <item><b><c>Accept: application/json</c> on a binary GET</b>, inherited from the shared
    /// client's headers. Wrong for a .vsix, and a strict CDN may answer 406.</item>
    /// </list>
    ///
    /// <para>The deadline is generous because extension packages are large and a user on a slow
    /// link should not be cut off; a caller wanting a tighter bound cancels through
    /// <paramref name="ct"/>.</para>
    /// </remarks>
    public async Task DownloadVsixToFileAsync(
        string downloadUrl,
        string destinationPath,
        IProgress<(long bytesDownloaded, long totalBytes)>? progress = null,
        CancellationToken ct = default)
    {
        using var downloader = new FileDownloader();
        await downloader.DownloadAsync(
            downloadUrl,
            destinationPath,
            deadline: TimeSpan.FromMinutes(10),
            progress: progress,
            ct: ct);
    }

    /// <summary>
    /// Resolves the VSIX download URL for an extension by publisher/name/version.
    /// If version is null or "latest", gets the latest version.
    /// </summary>
    /// <param name="publisher">Publisher namespace.</param>
    /// <param name="name">Extension name.</param>
    /// <param name="version">Specific version or null for latest.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The download URL, or null if the extension was not found or has no build for this computer.</returns>
    public async Task<string?> ResolveDownloadUrlAsync(
        string publisher,
        string name,
        string? version = null,
        CancellationToken ct = default)
    {
        OpenVsxExtensionDetail? detail;

        if (string.IsNullOrEmpty(version) || version.Equals("latest", StringComparison.OrdinalIgnoreCase))
        {
            detail = await GetExtensionAsync(publisher, name, ct);
        }
        else
        {
            detail = await GetExtensionVersionAsync(publisher, name, version, ct);
        }

        return detail?.DownloadUrlFor(OpenVsxExtensionDetail.CurrentPlatform);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _httpClient.Dispose();
            _disposed = true;
        }
    }
}

#region Open VSX API Response Models

/// <summary>
/// Search result from the Open VSX API.
/// </summary>
public class OpenVsxSearchResult
{
    /// <summary>
    /// Why the query failed, or <c>null</c> when it succeeded. An empty
    /// <see cref="Extensions"/> list with a null error means the registry genuinely matched
    /// nothing; a non-null error means the answer is unknown.
    ///
    /// <para>Without this the two are indistinguishable, and the UI can only ever say "No
    /// extensions found" — including when the registry is unreachable. That is the same failure the
    /// panel already shipped once: nothing threw, so it truthfully reported nothing.</para>
    ///
    /// <para>⛔ <see cref="JsonIgnoreAttribute"/> is load-bearing. Open VSX itself returns an
    /// <c>error</c> field on some responses, so without this a server could populate the IDE's own
    /// failure channel. This reports OUR transport and parse failures, never the payload's.</para>
    /// </summary>
    [JsonIgnore]
    public string? Error { get; set; }

    /// <summary>
    /// Total number of matching extensions.
    /// </summary>
    [JsonPropertyName("totalSize")]
    public int TotalSize { get; set; }

    /// <summary>
    /// Offset for pagination.
    /// </summary>
    [JsonPropertyName("offset")]
    public int Offset { get; set; }

    /// <summary>
    /// List of matching extensions.
    /// </summary>
    [JsonPropertyName("extensions")]
    public List<OpenVsxSearchExtension> Extensions { get; set; } = new();
}

/// <summary>
/// An extension entry in search results.
/// </summary>
public class OpenVsxSearchExtension
{
    /// <summary>
    /// Extension URL on Open VSX.
    /// </summary>
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    /// <summary>
    /// File download URLs.
    /// </summary>
    [JsonPropertyName("files")]
    public Dictionary<string, string> Files { get; set; } = new();

    /// <summary>
    /// Extension name.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>
    /// Publisher namespace.
    /// </summary>
    [JsonPropertyName("namespace")]
    public string Namespace { get; set; } = "";

    /// <summary>
    /// Current version.
    /// </summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>
    /// Display name.
    /// </summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    /// <summary>
    /// Short description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// Timestamp of last update.
    /// </summary>
    [JsonPropertyName("timestamp")]
    public string? Timestamp { get; set; }

    /// <summary>
    /// Total download count.
    /// </summary>
    [JsonPropertyName("downloadCount")]
    public long DownloadCount { get; set; }

    /// <summary>
    /// Average rating (0-5).
    /// </summary>
    [JsonPropertyName("averageRating")]
    public double? AverageRating { get; set; }

    /// <summary>
    /// Categories (e.g., "Themes", "Programming Languages"). Present so the extensions panel can
    /// show category chips on a search result without a second request for the detail document.
    /// </summary>
    [JsonPropertyName("categories")]
    public List<string>? Categories { get; set; }

    /// <summary>
    /// Extension ID in publisher.name format.
    /// </summary>
    public string Id => $"{Namespace}.{Name}";
}

/// <summary>
/// Detailed extension information from Open VSX.
/// </summary>
public class OpenVsxExtensionDetail
{
    /// <summary>
    /// Publisher namespace.
    /// </summary>
    [JsonPropertyName("namespace")]
    public string Namespace { get; set; } = "";

    /// <summary>
    /// Namespace details.
    /// </summary>
    [JsonPropertyName("namespaceAccess")]
    public string? NamespaceAccess { get; set; }

    /// <summary>
    /// Extension name.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>
    /// Display name.
    /// </summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    /// <summary>
    /// Description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// Current version.
    /// </summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>
    /// Pre-release flag.
    /// </summary>
    [JsonPropertyName("preRelease")]
    public bool PreRelease { get; set; }

    /// <summary>
    /// Verified publisher.
    /// </summary>
    [JsonPropertyName("verified")]
    public bool Verified { get; set; }

    /// <summary>
    /// List of all published versions.
    /// </summary>
    [JsonPropertyName("allVersions")]
    public Dictionary<string, string>? AllVersions { get; set; }

    /// <summary>
    /// File URLs (keys: download, manifest, icon, readme, changelog, license).
    /// The "download" key contains the .vsix download URL.
    /// </summary>
    [JsonPropertyName("files")]
    public Dictionary<string, string>? Files { get; set; }

    /// <summary>The .vsix of each build, keyed by platform ("win32-x64", ..., or "universal").</summary>
    [JsonPropertyName("downloads")]
    public Dictionary<string, string>? Downloads { get; set; }

    /// <summary>The platform <see cref="Files"/> belongs to.</summary>
    [JsonPropertyName("targetPlatform")]
    public string? TargetPlatform { get; set; }

    /// <summary>The publisher has marked the extension as no longer maintained.</summary>
    [JsonPropertyName("deprecated")]
    public bool Deprecated { get; set; }

    /// <summary>This computer, as VS Code names it.</summary>
    public static string CurrentPlatform { get; } =
        (OperatingSystem.IsWindows() ? "win32" : OperatingSystem.IsMacOS() ? "darwin" : "linux") + "-" +
        System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture.Arm => "armhf",
            _ => "x64"
        };

    /// <summary>
    /// The .vsix that runs on <paramref name="platform"/>, or null when there is none.
    /// ⛔ Not <c>files["download"]</c>: for an extension with native parts that is whichever build the registry lists
    /// first, Alpine Linux on ARM for some, and it installs without complaint and then never starts.
    /// </summary>
    public string? DownloadUrlFor(string platform)
    {
        if (Downloads is { Count: > 0 })
        {
            return Downloads.GetValueOrDefault(platform) ?? Downloads.GetValueOrDefault("universal");
        }

        return TargetPlatform is null or "universal" || TargetPlatform == platform
            ? Files?.GetValueOrDefault("download")
            : null;
    }

    /// <summary>
    /// Categories (e.g., "Themes", "Programming Languages").
    /// </summary>
    [JsonPropertyName("categories")]
    public List<string>? Categories { get; set; }

    /// <summary>
    /// Tags/keywords.
    /// </summary>
    [JsonPropertyName("tags")]
    public List<string>? Tags { get; set; }

    /// <summary>
    /// License identifier (e.g., "MIT").
    /// </summary>
    [JsonPropertyName("license")]
    public string? License { get; set; }

    /// <summary>
    /// Homepage URL.
    /// </summary>
    [JsonPropertyName("homepage")]
    public string? Homepage { get; set; }

    /// <summary>
    /// Repository URL.
    /// </summary>
    [JsonPropertyName("repository")]
    public string? Repository { get; set; }

    /// <summary>
    /// Bug tracker URL.
    /// </summary>
    [JsonPropertyName("bugs")]
    public string? Bugs { get; set; }

    /// <summary>
    /// Download count.
    /// </summary>
    [JsonPropertyName("downloadCount")]
    public long DownloadCount { get; set; }

    /// <summary>
    /// Average rating.
    /// </summary>
    [JsonPropertyName("averageRating")]
    public double? AverageRating { get; set; }

    /// <summary>
    /// Review count.
    /// </summary>
    [JsonPropertyName("reviewCount")]
    public int ReviewCount { get; set; }

    /// <summary>
    /// VS Code engine version required.
    /// </summary>
    [JsonPropertyName("engines")]
    public Dictionary<string, string>? Engines { get; set; }

    /// <summary>
    /// Extension dependencies (publisher.name format).
    /// </summary>
    [JsonPropertyName("dependencies")]
    public List<OpenVsxExtensionRef>? Dependencies { get; set; }

    /// <summary>
    /// Bundled extensions.
    /// </summary>
    [JsonPropertyName("bundledExtensions")]
    public List<OpenVsxExtensionRef>? BundledExtensions { get; set; }

    /// <summary>
    /// Publication timestamp.
    /// </summary>
    [JsonPropertyName("timestamp")]
    public string? Timestamp { get; set; }

    /// <summary>
    /// Extension ID in publisher.name format.
    /// </summary>
    public string Id => $"{Namespace}.{Name}";
}

/// <summary>
/// Reference to another extension (dependency or bundled).
/// </summary>
public class OpenVsxExtensionRef
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("namespace")]
    public string Namespace { get; set; } = "";

    [JsonPropertyName("extension")]
    public string Extension { get; set; } = "";
}

#endregion
