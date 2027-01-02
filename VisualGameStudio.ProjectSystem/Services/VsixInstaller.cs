using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// Handles downloading, installing, uninstalling, and updating VS Code extensions (.vsix files)
/// from the Open VSX Registry or local files. Extensions are extracted to ~/.vgs/extensions/.
/// </summary>
public class VsixInstaller : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly OpenVsxClient _vsxClient;

    /// <summary>
    /// True when this instance created the client and must therefore dispose it. An INJECTED client
    /// belongs to whoever passed it — since the container now shares one across the installer and
    /// the extensions panel, disposing it here would close an HttpClient the panel still searches
    /// through, and the panel would start reporting every search as a failure.
    /// </summary>
    private readonly bool _ownsVsxClient;
    private readonly string _extensionsDir;
    private readonly string _stateFilePath;
    private readonly object _stateLock = new();
    private ExtensionStateFile _state;
    private bool _disposed;

    /// <summary>
    /// Gets the directory where extensions are installed.
    /// </summary>
    public string ExtensionsDirectory => _extensionsDir;

    /// <summary>
    /// Raised when an extension is installed or updated.
    /// </summary>
    public event EventHandler<VsixInstallerEventArgs>? ExtensionInstalled;

    /// <summary>
    /// Raised when an extension is uninstalled.
    /// </summary>
    public event EventHandler<VsixInstallerEventArgs>? ExtensionUninstalled;

    public VsixInstaller(OpenVsxClient? vsxClient = null, string? extensionsDir = null)
    {
        _vsxClient = vsxClient ?? new OpenVsxClient();
        _ownsVsxClient = vsxClient == null;

        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _extensionsDir = extensionsDir ?? Path.Combine(userHome, ".vgs", "extensions");
        _stateFilePath = Path.Combine(_extensionsDir, "extensions.json");

        Directory.CreateDirectory(_extensionsDir);
        FinishWhatACrashLeft();
        _state = LoadState();
    }

    /// <summary>
    /// Downloads a VSIX from Open VSX and returns the local file path of the downloaded .vsix.
    /// </summary>
    /// <param name="publisher">Publisher namespace (e.g., "redhat").</param>
    /// <param name="name">Extension name (e.g., "java").</param>
    /// <param name="version">Specific version or null/"latest" for the latest.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Path to the downloaded .vsix file in a temp directory.</returns>
    public async Task<string> DownloadExtensionAsync(
        string publisher,
        string name,
        string? version = null,
        CancellationToken ct = default)
    {
        // Resolve download URL
        var downloadUrl = await _vsxClient.ResolveDownloadUrlAsync(publisher, name, version, ct);
        if (string.IsNullOrEmpty(downloadUrl))
        {
            throw new InvalidOperationException(
                $"Extension {publisher}.{name}" +
                (version != null ? $" version {version}" : "") +
                $" is not on Open VSX, or has no build for this computer ({OpenVsxExtensionDetail.CurrentPlatform}).");
        }

        // Download to temp file
        var tempDir = Path.Combine(Path.GetTempPath(), "vgs-extensions");
        Directory.CreateDirectory(tempDir);

        var fileName = $"{publisher}.{name}-{version ?? "latest"}.vsix";
        var tempPath = Path.Combine(tempDir, fileName);

        await _vsxClient.DownloadVsixToFileAsync(downloadUrl, tempPath, ct: ct);

        return tempPath;
    }

    /// <summary>
    /// Installs an extension from a local .vsix file.
    /// Extracts to ~/.vgs/extensions/{publisher}.{name}-{version}/ and registers in state file.
    /// </summary>
    /// <param name="vsixPath">Path to the .vsix file.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Information about the installed extension.</returns>
    public async Task<ExtensionInfo> InstallVsixAsync(string vsixPath, CancellationToken ct = default)
    {
        if (!File.Exists(vsixPath))
        {
            throw new FileNotFoundException("VSIX file not found.", vsixPath);
        }

        // Extract to temp directory first to read manifest
        var tempDir = Path.Combine(Path.GetTempPath(), $"vgs-install-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Extract ZIP (.vsix is a ZIP archive).
            // ⛔ SafeZip: a .vsix is UNTRUSTED third-party input, so an entry named `../x`
            // would write outside tempDir. This is the highest-risk of the five sites.
            BasicLang.Runtime.SafeZip.ExtractToDirectory(vsixPath, tempDir, overwriteFiles: true);

            // Find package.json — may be at root or in extension/ subdirectory
            var packageJsonPath = FindPackageJson(tempDir);
            if (packageJsonPath == null)
            {
                throw new InvalidOperationException(
                    "Invalid VSIX: no package.json found. The archive must contain " +
                    "an extension/package.json or a root package.json.");
            }

            // Parse manifest
            var manifestJson = await File.ReadAllTextAsync(packageJsonPath, ct);
            var manifest = JsonSerializer.Deserialize<VsixPackageManifest>(manifestJson, JsonOptions);

            if (manifest == null || string.IsNullOrEmpty(manifest.Name))
            {
                throw new InvalidOperationException("Invalid package.json: missing required 'name' field.");
            }

            if (string.IsNullOrEmpty(manifest.Publisher))
            {
                throw new InvalidOperationException("Invalid package.json: missing required 'publisher' field.");
            }

            if (string.IsNullOrEmpty(manifest.Version))
            {
                throw new InvalidOperationException("Invalid package.json: missing required 'version' field.");
            }

            // ⛔ These three name the folder to install into, and the old one there is deleted: a version with a path in it
            // would replace a folder of the user's.
            foreach (var part in new[] { manifest.Publisher, manifest.Name, manifest.Version })
            {
                if (!CanBeInAFolderName(part))
                {
                    throw new InvalidOperationException($"Invalid package.json: '{part}' cannot be used in an extension's name or version.");
                }
            }

            // Validate engine compatibility (loose check — accept if vscode engine is specified)
            ValidateCompatibility(manifest);

            var extensionId = $"{manifest.Publisher}.{manifest.Name}";
            var installDirName = $"{extensionId}-{manifest.Version}";
            var installDir = Path.Combine(_extensionsDir, installDirName);

            // In a VSIX, the extension content is typically under an "extension/" subdirectory.
            var extensionContentDir = Path.GetDirectoryName(packageJsonPath)!;

            // Everything that can fail halfway (disk full, a virus scanner, a cancel) happens beside the working
            // version, which is only swapped out by two renames.
            using var staging = new Staging(_extensionsDir);
            var holdsTheOnlyCopy = false;
            try
            {
                var incoming = Path.Combine(staging.Folder, "new");
                CopyDirectory(extensionContentDir, incoming);
                ct.ThrowIfCancellationRequested();

                var replaced = Path.Combine(staging.Folder, "old");
                var replacing = Directory.Exists(installDir);
                if (replacing) MoveDirectory(installDir, replaced);
                try
                {
                    MoveDirectory(incoming, installDir);
                }
                catch when (replacing)
                {
                    holdsTheOnlyCopy = true;
                    MoveDirectory(replaced, installDir);
                    holdsTheOnlyCopy = false;
                    throw;
                }
            }
            finally
            {
                if (!holdsTheOnlyCopy) Discard(staging.Folder);
            }

            RemoveOtherVersions(extensionId, installDir);

            // Build extension info
            var info = new ExtensionInfo
            {
                Id = extensionId,
                Name = manifest.DisplayName ?? manifest.Name,
                Publisher = manifest.Publisher,
                Version = manifest.Version,
                Description = manifest.Description ?? "",
                InstallPath = installDir,
                Enabled = true,
                ActivationEvents = manifest.ActivationEvents ?? new List<string>(),
                InstalledAt = DateTime.UtcNow,
                UpdatedAt = null,
                HasStaticContributions = HasStaticContributions(manifest),
                HasDynamicExtension = !string.IsNullOrEmpty(manifest.Main) || !string.IsNullOrEmpty(manifest.Browser),
                Categories = manifest.Categories ?? new List<string>()
            };

            // Update state
            lock (_stateLock)
            {
                _state.Extensions.RemoveAll(e => e.Id.Equals(extensionId, StringComparison.OrdinalIgnoreCase));
                _state.Extensions.Add(info);
                SaveState();
            }

            ExtensionInstalled?.Invoke(this, new VsixInstallerEventArgs(info, VsixInstallerAction.Installed));
            return info;
        }
        finally
        {
            // Clean up temp extraction directory
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    /// <summary>
    /// Downloads a .vsix from an already-resolved URL and installs it in one step.
    /// </summary>
    /// <remarks>
    /// The sibling of <see cref="DownloadAndInstallAsync"/> for callers that hold a download URL
    /// rather than a publisher/name pair — the extensions panel gets one straight out of an Open VSX
    /// search result and would otherwise have to resolve it a second time.
    ///
    /// <para>It routes through <see cref="OpenVsxClient.DownloadVsixToFileAsync"/> so the download
    /// gets the streaming, deadline and User-Agent handling that the hand-rolled copies of this leg
    /// did not have.</para>
    /// </remarks>
    /// <param name="downloadUrl">Direct URL to the .vsix file.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<ExtensionInfo> InstallFromUrlAsync(string downloadUrl, CancellationToken ct = default)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "vgs-extensions");
        Directory.CreateDirectory(tempDir);

        var tempPath = Path.Combine(tempDir, $"download-{Guid.NewGuid():N}.vsix");
        try
        {
            await _vsxClient.DownloadVsixToFileAsync(downloadUrl, tempPath, ct: ct);
            return await InstallVsixAsync(tempPath, ct);
        }
        finally
        {
            try { File.Delete(tempPath); } catch { }
        }
    }

    /// <summary>
    /// Downloads an extension from Open VSX and installs it in one step.
    /// </summary>
    /// <param name="publisher">Publisher namespace.</param>
    /// <param name="name">Extension name.</param>
    /// <param name="version">Specific version or null for latest.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task<ExtensionInfo> DownloadAndInstallAsync(
        string publisher,
        string name,
        string? version = null,
        CancellationToken ct = default)
    {
        var vsixPath = await DownloadExtensionAsync(publisher, name, version, ct);
        try
        {
            return await InstallVsixAsync(vsixPath, ct);
        }
        finally
        {
            try { File.Delete(vsixPath); } catch { }
        }
    }

    /// <summary>
    /// Removes every installed version of an extension, and its state entry. Each folder leaves in one rename, so a file
    /// still in use fails the uninstall with the extension whole rather than half deleted.
    /// </summary>
    /// <param name="extensionId">Extension ID in publisher.name format.</param>
    public void UninstallExtension(string extensionId)
    {
        ExtensionInfo? removed;

        lock (_stateLock)
        {
            using var staging = new Staging(_extensionsDir);
            var moved = new List<(string From, string To)>();
            try
            {
                foreach (var folder in FoldersOf(extensionId).ToList())
                {
                    var to = Path.Combine(staging.Folder, moved.Count.ToString());
                    MoveDirectory(folder, to);
                    moved.Add((folder, to));
                }
            }
            catch
            {
                // Another version is in use. If one of these cannot go back, staging stays: it holds the only copy.
                foreach (var (from, to) in moved) MoveDirectory(to, from);
                Discard(staging.Folder);
                throw;
            }

            Discard(staging.Folder);

            removed = _state.Extensions.FirstOrDefault(e => e.Id.Equals(extensionId, StringComparison.OrdinalIgnoreCase));
            if (removed != null)
            {
                _state.Extensions.Remove(removed);
                SaveState();
            }
        }

        if (removed != null)
        {
            ExtensionUninstalled?.Invoke(this, new VsixInstallerEventArgs(removed, VsixInstallerAction.Uninstalled));
        }
    }

    /// <summary>The version on Open VSX that is newer than <paramref name="installedVersion"/> and runs on this
    /// computer, with its download; null when there is none. Throws when the registry cannot be asked.</summary>
    public async Task<(string Version, string DownloadUrl)?> FindUpdateAsync(
        string extensionId, string installedVersion, CancellationToken ct = default)
    {
        var parts = extensionId.Split('.', 2);
        if (parts.Length != 2) return null;

        var detail = await _vsxClient.GetExtensionAsync(parts[0], parts[1], ct);
        if (detail == null || !IsNewer(detail.Version, installedVersion)) return null;

        return detail.DownloadUrlFor(OpenVsxExtensionDetail.CurrentPlatform) is { } url ? (detail.Version, url) : null;
    }

    /// <summary>Whether <paramref name="candidate"/> is a later version than <paramref name="installed"/>, as semantic
    /// versions order them: 1.10.0 after 1.9.0, and 2.0.0 after 2.0.0-beta.</summary>
    public static bool IsNewer(string candidate, string installed)
    {
        var (a, aPre) = Parse(candidate);
        var (b, bPre) = Parse(installed);

        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var byNumber = a.ElementAtOrDefault(i).CompareTo(b.ElementAtOrDefault(i));
            if (byNumber != 0) return byNumber > 0;
        }

        if (aPre.Length == 0 || bPre.Length == 0) return aPre.Length == 0 && bPre.Length > 0;

        for (var i = 0; i < Math.Min(aPre.Length, bPre.Length); i++)
        {
            var aIsNumber = long.TryParse(aPre[i], out var x);
            var bIsNumber = long.TryParse(bPre[i], out var y);
            var order = aIsNumber && bIsNumber ? x.CompareTo(y)
                : aIsNumber != bIsNumber ? (aIsNumber ? -1 : 1)
                : string.CompareOrdinal(aPre[i], bPre[i]);
            if (order != 0) return order > 0;
        }

        return aPre.Length > bPre.Length;

        static (long[] Numbers, string[] PreRelease) Parse(string version)
        {
            var parts = version.Split('+')[0].Split('-', 2);
            return (parts[0].Split('.').Select(p => long.TryParse(p, out var n) ? n : 0).ToArray(),
                parts.Length > 1 ? parts[1].Split('.') : Array.Empty<string>());
        }
    }

    /// <summary>
    /// Gets all installed extensions from the state file.
    /// </summary>
    public IReadOnlyList<ExtensionInfo> GetInstalledExtensions()
    {
        lock (_stateLock)
        {
            return _state.Extensions.ToList();
        }
    }

    /// <summary>
    /// Gets a specific installed extension by ID.
    /// </summary>
    public ExtensionInfo? GetInstalledExtension(string extensionId)
    {
        lock (_stateLock)
        {
            return _state.Extensions.FirstOrDefault(e =>
                e.Id.Equals(extensionId, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Enables or disables an installed extension.
    /// </summary>
    public void SetEnabled(string extensionId, bool enabled)
    {
        lock (_stateLock)
        {
            var entry = _state.Extensions.FirstOrDefault(e =>
                e.Id.Equals(extensionId, StringComparison.OrdinalIgnoreCase));
            if (entry != null)
            {
                entry.Enabled = enabled;
                SaveState();
            }
        }
    }

    #region Private Methods

    private static string? FindPackageJson(string extractDir)
    {
        // Check extension/ subdirectory first (standard VSIX layout)
        var inExtDir = Path.Combine(extractDir, "extension", "package.json");
        if (File.Exists(inExtDir))
            return inExtDir;

        // Check root (some extensions may have it at root)
        var atRoot = Path.Combine(extractDir, "package.json");
        if (File.Exists(atRoot))
            return atRoot;

        return null;
    }

    private static void ValidateCompatibility(VsixPackageManifest manifest)
    {
        // We accept any extension that targets VS Code (engines.vscode is present).
        // We don't enforce exact version matching since we support static contributions
        // (grammars, themes, snippets) which don't depend on VS Code API version.
        // Dynamic extensions (with main/browser entry points) will be flagged but still installed.

        if (manifest.Engines == null)
        {
            // No engines specified — allow installation
            return;
        }

        // If engines.vscode is not present, this might not be a VS Code extension
        if (!manifest.Engines.ContainsKey("vscode"))
        {
            System.Diagnostics.Debug.WriteLine(
                $"Warning: Extension {manifest.Publisher}.{manifest.Name} " +
                "does not specify engines.vscode. It may not be a VS Code extension.");
        }
    }

    private static bool HasStaticContributions(VsixPackageManifest manifest)
    {
        if (manifest.Contributes == null) return false;

        return (manifest.Contributes.Grammars?.Count > 0) ||
               (manifest.Contributes.Themes?.Count > 0) ||
               (manifest.Contributes.Snippets?.Count > 0) ||
               (manifest.Contributes.Languages?.Count > 0) ||
               (manifest.Contributes.IconThemes?.Count > 0);
    }

    /// <summary>Deletes every version of an extension but the one in <paramref name="installDir"/>, as far as they are
    /// not in use.</summary>
    public void RemoveOtherVersions(string extensionId, string installDir)
    {
        foreach (var other in FoldersOf(extensionId).Where(d => !IsSamePath(d, installDir)).ToList())
        {
            TryDelete(other);
        }
    }

    /// <summary>
    /// The folders holding any version of an extension. ⛔ By the id in each manifest, not by the folder's name:
    /// "acme.foo-" is also how the folder of "acme.foo-bar" begins.
    /// </summary>
    private IEnumerable<string> FoldersOf(string extensionId)
    {
        foreach (var dir in Directory.GetDirectories(_extensionsDir))
        {
            VsixPackageManifest? manifest;
            try
            {
                manifest = ReadManifest(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                continue; // unreadable, so not known to be this extension
            }

            if (extensionId.Equals($"{manifest?.Publisher}.{manifest?.Name}", StringComparison.OrdinalIgnoreCase))
            {
                yield return dir;
            }
        }
    }

    private static VsixPackageManifest? ReadManifest(string folder) => FindPackageJson(folder) is { } path
        ? JsonSerializer.Deserialize<VsixPackageManifest>(File.ReadAllText(path), JsonOptions)
        : null;

    private static bool CanBeInAFolderName(string part) =>
        part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '+' or '~' or '-');

    /// <summary>A folder on the extensions' own disk, so a move out of it is a rename. Discovery sees no manifest at its
    /// top level and passes it by. Its lock file is held open as long as it is in use, and a crash lets go of it.</summary>
    private sealed class Staging : IDisposable
    {
        private readonly FileStream _lock;

        public string Folder { get; }

        public Staging(string extensionsDir)
        {
            Folder = Path.Combine(extensionsDir, $".staging-{Guid.NewGuid():N}");
            _lock = Lock(Folder);
            Directory.CreateDirectory(Folder);
        }

        /// <summary>Throws an <see cref="IOException"/> while another IDE is using the folder.</summary>
        public static FileStream Lock(string folder) =>
            new(folder + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

        public void Dispose() => _lock.Dispose();
    }

    /// <summary>
    /// Puts back the extensions an install or uninstall had moved aside when the IDE died, and deletes what is left of it.
    /// </summary>
    private void FinishWhatACrashLeft()
    {
        try
        {
            foreach (var folder in Directory.GetDirectories(_extensionsDir, ".deleted-*")) TryDelete(folder);
            foreach (var folder in Directory.GetDirectories(_extensionsDir, ".staging-*"))
            {
                try
                {
                    using var ours = Staging.Lock(folder);
                    // "new" is a copy that may be half made; everything else was whole when it was moved here.
                    foreach (var aside in Directory.GetDirectories(folder).Where(d => Path.GetFileName(d) != "new")) PutBack(aside);
                    Discard(folder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"Left '{folder}' as it is: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Could not look for unfinished installs: {ex.Message}");
        }
    }

    private void PutBack(string folder)
    {
        VsixPackageManifest? manifest;
        try
        {
            manifest = ReadManifest(folder);
        }
        catch (JsonException)
        {
            return; // no extension that could be loaded
        }

        if (manifest is not { Publisher.Length: > 0, Name.Length: > 0, Version.Length: > 0 }) return;
        var name = $"{manifest.Publisher}.{manifest.Name}-{manifest.Version}";
        var home = Path.Combine(_extensionsDir, name);
        if (CanBeInAFolderName(name) && !Directory.Exists(home)) MoveDirectory(folder, home);
    }

    /// <summary>Deletes a staging folder under another name first, so one that is half deleted when the IDE dies is not
    /// taken for one that holds an extension.</summary>
    private static void Discard(string folder)
    {
        var doomed = Path.Combine(Path.GetDirectoryName(folder)!, $".deleted-{Guid.NewGuid():N}");
        try
        {
            MoveDirectory(folder, doomed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without its manifest, what may be left of an extension is not put back at the next start.
            doomed = folder;
            foreach (var manifest in Directory.GetDirectories(folder).Select(FindPackageJson).OfType<string>()) TryDeleteFile(manifest);
        }

        TryDelete(doomed);
    }

    private static void TryDeleteFile(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsSamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>A rename, tried again briefly: a virus scanner holds files for a moment after they are written.</summary>
    private static void MoveDirectory(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100 * attempt);
            }
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Could not delete '{folder}': {ex.Message}");
        }
    }

    private ExtensionStateFile LoadState()
    {
        if (File.Exists(_stateFilePath))
        {
            try
            {
                var json = File.ReadAllText(_stateFilePath);
                var state = JsonSerializer.Deserialize<ExtensionStateFile>(json, JsonOptions);
                if (state != null) return state;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load extension state: {ex.Message}");
            }
        }

        return new ExtensionStateFile();
    }

    private void SaveState()
    {
        try
        {
            var json = JsonSerializer.Serialize(_state, JsonOptions);
            File.WriteAllText(_stateFilePath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save extension state: {ex.Message}");
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }

        foreach (var dir in Directory.GetDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            if (_ownsVsxClient)
            {
                _vsxClient.Dispose();
            }
            _disposed = true;
        }
    }

    #endregion
}

#region State and Manifest Models

/// <summary>
/// Persisted state file for installed extensions (~/.vgs/extensions/extensions.json).
/// </summary>
public class ExtensionStateFile
{
    [JsonPropertyName("extensions")]
    public List<ExtensionInfo> Extensions { get; set; } = new();
}

/// <summary>
/// Describes an installed extension, stored in the state file and returned by the installer.
/// </summary>
public class ExtensionInfo
{
    /// <summary>
    /// Extension ID in publisher.name format.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>
    /// Display name.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>
    /// Publisher name.
    /// </summary>
    [JsonPropertyName("publisher")]
    public string Publisher { get; set; } = "";

    /// <summary>
    /// Installed version.
    /// </summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>
    /// Description.
    /// </summary>
    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    /// <summary>
    /// Absolute path to the installation directory.
    /// </summary>
    [JsonPropertyName("installPath")]
    public string InstallPath { get; set; } = "";

    /// <summary>
    /// Whether the extension is enabled (contributions will be loaded).
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Activation events from package.json (e.g., "onLanguage:python").
    /// </summary>
    [JsonPropertyName("activationEvents")]
    public List<string> ActivationEvents { get; set; } = new();

    /// <summary>
    /// When the extension was first installed.
    /// </summary>
    [JsonPropertyName("installedAt")]
    public DateTime InstalledAt { get; set; }

    /// <summary>
    /// When the extension was last updated, or null if never updated.
    /// </summary>
    [JsonPropertyName("updatedAt")]
    public DateTime? UpdatedAt { get; set; }

    /// <summary>
    /// Whether this extension has static contributions (grammars, themes, snippets)
    /// that can be loaded without Node.js.
    /// </summary>
    [JsonPropertyName("hasStaticContributions")]
    public bool HasStaticContributions { get; set; }

    /// <summary>
    /// Whether this extension has a dynamic entry point (main/browser field)
    /// that requires Node.js to run.
    /// </summary>
    [JsonPropertyName("hasDynamicExtension")]
    public bool HasDynamicExtension { get; set; }

    /// <summary>
    /// Extension categories.
    /// </summary>
    [JsonPropertyName("categories")]
    public List<string> Categories { get; set; } = new();
}

/// <summary>
/// Package.json manifest parsed from the VSIX.
/// Contains both standard npm fields and VS Code extension fields.
/// </summary>
internal class VsixPackageManifest
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("publisher")]
    public string? Publisher { get; set; }

    [JsonPropertyName("main")]
    public string? Main { get; set; }

    [JsonPropertyName("browser")]
    public string? Browser { get; set; }

    [JsonPropertyName("categories")]
    public List<string>? Categories { get; set; }

    [JsonPropertyName("keywords")]
    public List<string>? Keywords { get; set; }

    [JsonPropertyName("activationEvents")]
    public List<string>? ActivationEvents { get; set; }

    [JsonPropertyName("engines")]
    public Dictionary<string, string>? Engines { get; set; }

    [JsonPropertyName("icon")]
    public string? Icon { get; set; }

    [JsonPropertyName("license")]
    public string? License { get; set; }

    [JsonPropertyName("repository")]
    public JsonElement? Repository { get; set; }

    [JsonPropertyName("contributes")]
    public VsixContributes? Contributes { get; set; }
}

/// <summary>
/// The "contributes" section of package.json, parsed for static contribution detection.
/// </summary>
internal class VsixContributes
{
    [JsonPropertyName("languages")]
    public List<JsonElement>? Languages { get; set; }

    [JsonPropertyName("grammars")]
    public List<JsonElement>? Grammars { get; set; }

    [JsonPropertyName("themes")]
    public List<JsonElement>? Themes { get; set; }

    [JsonPropertyName("snippets")]
    public List<JsonElement>? Snippets { get; set; }

    [JsonPropertyName("iconThemes")]
    public List<JsonElement>? IconThemes { get; set; }

    [JsonPropertyName("commands")]
    public List<JsonElement>? Commands { get; set; }

    [JsonPropertyName("keybindings")]
    public List<JsonElement>? Keybindings { get; set; }

    [JsonPropertyName("configuration")]
    public JsonElement? Configuration { get; set; }

    [JsonPropertyName("debuggers")]
    public List<JsonElement>? Debuggers { get; set; }
}

/// <summary>
/// Event args for VsixInstaller events.
/// </summary>
public class VsixInstallerEventArgs : EventArgs
{
    public ExtensionInfo Extension { get; }
    public VsixInstallerAction Action { get; }

    public VsixInstallerEventArgs(ExtensionInfo extension, VsixInstallerAction action)
    {
        Extension = extension;
        Action = action;
    }
}

/// <summary>
/// Action that triggered the installer event.
/// </summary>
public enum VsixInstallerAction
{
    Installed,
    Updated,
    Uninstalled
}

#endregion
