using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// Outcome of <see cref="SettingsService.SetRawJsonAsync"/>. Previously the raw-JSON save
/// swallowed parse errors silently, so the Settings dialog implied success while discarding
/// malformed input. Callers now inspect <see cref="Success"/> and surface <see cref="Errors"/>.
/// </summary>
public sealed class SetRawJsonResult
{
    public bool Success { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

    public static SetRawJsonResult Ok() => new() { Success = true };
    public static SetRawJsonResult Fail(params string[] errors) =>
        new() { Success = false, Errors = errors };
}

/// <summary>
/// Service for managing IDE settings at different scopes with file watching and debounced save.
/// User settings: ~/.vgs/settings.json
/// Workspace settings: {projectRoot}/.vgs/settings.json
/// </summary>
public class SettingsService : ISettingsService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    private readonly Dictionary<string, object?> _defaultSettings = new();
    private readonly Dictionary<string, object?> _userSettings = new();
    private readonly Dictionary<string, object?> _workspaceSettings = new();
    private readonly Dictionary<string, object?> _folderSettings = new();
    private readonly List<SettingsSchema> _schemas = new();
    private readonly Dictionary<string, SettingsPropertySchema> _propertySchemas = new();

    private readonly string _userSettingsDir;
    private readonly string _userSettingsPath;
    private string? _workspacePath;

    private FileSystemWatcher? _userWatcher;
    private FileSystemWatcher? _workspaceWatcher;

    private CancellationTokenSource? _userSaveCts;
    private CancellationTokenSource? _workspaceSaveCts;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private bool _disposed;

    // Set by ScheduleSave, cleared when the debounced save actually runs. Consulted by Dispose:
    // a still-set flag there means an edit landed inside the debounce window and would be
    // silently lost if Dispose just cancelled the timer (the ~500ms exit data-loss window).
    private volatile bool _userSavePending;
    private volatile bool _workspaceSavePending;

    // Debounce delay for saves
    private const int SaveDebounceMs = 500;

    public SettingsService()
        : this(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
    {
    }

    /// <summary>
    /// Testable constructor that lets callers override the "home" directory under which
    /// ~/.vgs/settings.json is located. Production code should use the parameterless
    /// constructor; tests use this overload (pointed at a temp directory) so they never
    /// touch the real user profile's settings.
    /// </summary>
    public SettingsService(string userHomeDirectory)
    {
        _userSettingsDir = Path.Combine(userHomeDirectory, ".vgs");
        Directory.CreateDirectory(_userSettingsDir);
        _userSettingsPath = Path.Combine(_userSettingsDir, "settings.json");

        RegisterAllDefaultSchemas();
        SetupUserFileWatcher();
    }

    public event EventHandler<SettingChangedEventArgs>? SettingChanged;
    public event EventHandler<SettingsChangedEventArgs>? SettingsChanged;

    /// <summary>
    /// Raised when the workspace path changes (project opened/closed).
    /// The string argument is the new workspace path, or null if closed.
    /// </summary>
    public event EventHandler<string?>? WorkspacePathChanged;

    /// <summary>
    /// Gets the user settings file path.
    /// </summary>
    public string UserSettingsPath => _userSettingsPath;

    /// <summary>
    /// Gets the workspace settings file path, or null if no workspace is open.
    /// </summary>
    public string? WorkspaceSettingsPath =>
        _workspacePath != null ? Path.Combine(_workspacePath, ".vgs", "settings.json") : null;

    /// <summary>
    /// Gets whether a workspace is currently open.
    /// </summary>
    public bool HasWorkspace => _workspacePath != null;

    /// <summary>
    /// Gets the scope in which a setting is defined (for UI badges).
    /// Returns the highest-priority scope where the setting exists.
    /// </summary>
    public SettingsScope GetSettingScope(string key)
    {
        if (_workspaceSettings.ContainsKey(key))
            return SettingsScope.Workspace;
        if (_userSettings.ContainsKey(key))
            return SettingsScope.User;
        if (_defaultSettings.ContainsKey(key))
            return SettingsScope.Default;
        return SettingsScope.Default;
    }

    /// <summary>
    /// Returns true if the setting is overridden in workspace settings.
    /// </summary>
    public bool IsOverriddenInWorkspace(string key) => _workspaceSettings.ContainsKey(key);

    /// <summary>
    /// Returns true if the setting is modified from default in the given scope.
    /// </summary>
    public bool IsModifiedInScope(string key, SettingsScope scope)
    {
        var dict = GetDictForScope(scope);
        return dict != null && dict.ContainsKey(key);
    }

    public T Get<T>(string key, T defaultValue, SettingsScope scope = SettingsScope.Effective)
    {
        var value = Get(key, scope);
        if (value == null)
        {
            return defaultValue;
        }

        try
        {
            if (value is JsonElement jsonElement)
            {
                return JsonSerializer.Deserialize<T>(jsonElement.GetRawText(), JsonOptions) ?? defaultValue;
            }

            if (value is T typedValue)
            {
                return typedValue;
            }

            // Handle numeric conversions
            if (typeof(T) == typeof(int) && value is long longVal)
                return (T)(object)(int)longVal;
            if (typeof(T) == typeof(int) && value is double dblVal)
                return (T)(object)(int)dblVal;
            if (typeof(T) == typeof(double) && value is int intVal)
                return (T)(object)(double)intVal;
            if (typeof(T) == typeof(bool) && value is bool boolVal)
                return (T)(object)boolVal;

            return (T)Convert.ChangeType(value, typeof(T));
        }
        catch
        {
            return defaultValue;
        }
    }

    public T? GetValue<T>(string key, T? defaultValue = default)
    {
        return Get(key, defaultValue!, SettingsScope.Effective);
    }

    public object? Get(string key, SettingsScope scope = SettingsScope.Effective)
    {
        return scope switch
        {
            SettingsScope.Default => GetFromDictionary(_defaultSettings, key),
            SettingsScope.User => GetFromDictionary(_userSettings, key),
            SettingsScope.Workspace => GetFromDictionary(_workspaceSettings, key),
            SettingsScope.Folder => GetFromDictionary(_folderSettings, key),
            SettingsScope.Effective => GetEffectiveValue(key),
            _ => null
        };
    }

    public void Set<T>(string key, T value, SettingsScope scope = SettingsScope.User)
    {
        var dict = GetDictForScope(scope);
        if (dict == null) dict = _userSettings;

        var oldValue = GetFromDictionary(dict, key);
        SetToDictionary(dict, key, value);

        SettingChanged?.Invoke(this, new SettingChangedEventArgs(key, oldValue, value));
        SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(new[] { key }, scope));

        // Debounced save
        ScheduleSave(scope);
    }

    public void SetValue<T>(string key, T value)
    {
        Set(key, value, SettingsScope.User);
    }

    public void Remove(string key, SettingsScope scope = SettingsScope.User)
    {
        var dict = GetDictForScope(scope);
        if (dict == null) return;

        var oldValue = GetFromDictionary(dict, key);
        RemoveFromDictionary(dict, key);

        SettingChanged?.Invoke(this, new SettingChangedEventArgs(key, oldValue, null));
        SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(new[] { key }, scope));

        ScheduleSave(scope);
    }

    public bool Has(string key, SettingsScope scope = SettingsScope.Effective)
    {
        return Get(key, scope) != null;
    }

    public IReadOnlyDictionary<string, object?> GetAll(SettingsScope scope = SettingsScope.Effective)
    {
        return scope switch
        {
            SettingsScope.Default => new Dictionary<string, object?>(_defaultSettings),
            SettingsScope.User => new Dictionary<string, object?>(_userSettings),
            SettingsScope.Workspace => new Dictionary<string, object?>(_workspaceSettings),
            SettingsScope.Folder => new Dictionary<string, object?>(_folderSettings),
            SettingsScope.Effective => GetAllEffective(),
            _ => new Dictionary<string, object?>()
        };
    }

    public IReadOnlyDictionary<string, object?> GetSection(string prefix, SettingsScope scope = SettingsScope.Effective)
    {
        var all = GetAll(scope);
        var normalizedPrefix = prefix.EndsWith(".") ? prefix : prefix + ".";

        return all
            .Where(kvp => kvp.Key.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }

    public void ResetToDefault(string key)
    {
        Remove(key, SettingsScope.User);
        Remove(key, SettingsScope.Workspace);
        Remove(key, SettingsScope.Folder);
    }

    public void ResetAllToDefaults()
    {
        var affectedKeys = _userSettings.Keys.Concat(_workspaceSettings.Keys).Distinct().ToList();
        _userSettings.Clear();
        _workspaceSettings.Clear();
        _folderSettings.Clear();

        if (affectedKeys.Count > 0)
        {
            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(affectedKeys, SettingsScope.User));
        }

        ScheduleSave(SettingsScope.User);
        ScheduleSave(SettingsScope.Workspace);
    }

    public async Task LoadAsync()
    {
        // ConfigureAwait(false) throughout this chain: LoadAsync is blocked on during app
        // startup while the UI thread's dispatcher loop is not yet pumping — capturing that
        // synchronization context would deadlock.
        await LoadFromFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
        await LoadWorkspaceSettingsAsync().ConfigureAwait(false);
    }

    public async Task SaveAsync()
    {
        // ConfigureAwait(false) throughout this chain: a shutdown flush can call SaveAsync
        // from a context without a pumping dispatcher loop (same startup-deadlock hazard
        // LoadAsync guards against), so never capture a synchronization context here.
        await SaveToFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
        await SaveWorkspaceSettingsAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Saves settings for a specific scope.
    /// </summary>
    public async Task SaveScopeAsync(SettingsScope scope)
    {
        switch (scope)
        {
            case SettingsScope.User:
                await SaveToFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
                break;
            case SettingsScope.Workspace:
                await SaveWorkspaceSettingsAsync().ConfigureAwait(false);
                break;
        }
    }

    public async Task ImportAsync(string filePath)
    {
        if (!File.Exists(filePath)) return;

        try
        {
            var json = await File.ReadAllTextAsync(filePath);
            json = StripJsonComments(json);
            var settings = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);
            if (settings != null)
            {
                var affectedKeys = new List<string>();
                foreach (var kvp in settings)
                {
                    _userSettings[kvp.Key] = kvp.Value;
                    affectedKeys.Add(kvp.Key);
                }

                if (affectedKeys.Count > 0)
                {
                    SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(affectedKeys, SettingsScope.User));
                }
            }
        }
        catch
        {
            // Ignore import errors
        }
    }

    public async Task ExportAsync(string filePath, SettingsScope scope = SettingsScope.User)
    {
        try
        {
            var settings = GetAll(scope);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            await File.WriteAllTextAsync(filePath, json);
        }
        catch
        {
            // Ignore export errors
        }
    }

    public void RegisterSchema(SettingsSchema schema)
    {
        // Replace existing schema with same ID
        _schemas.RemoveAll(s => s.Id == schema.Id);
        _schemas.Add(schema);
        foreach (var prop in schema.Properties)
        {
            _propertySchemas[prop.Key] = prop;
            if (prop.Default != null && !_defaultSettings.ContainsKey(prop.Key))
            {
                _defaultSettings[prop.Key] = prop.Default;
            }
        }
    }

    public IReadOnlyList<SettingsSchema> GetSchemas()
    {
        return _schemas.OrderBy(s => s.Order).ToList();
    }

    public SettingsPropertySchema? GetPropertySchema(string key)
    {
        return _propertySchemas.TryGetValue(key, out var schema) ? schema : null;
    }

    public void SetWorkspacePath(string? path)
    {
        var oldPath = _workspacePath;
        _workspacePath = path;
        _workspaceSettings.Clear();
        TeardownWorkspaceWatcher();

        if (path != null)
        {
            _ = LoadWorkspaceSettingsAsync();
            SetupWorkspaceFileWatcher();
        }

        if (oldPath != path)
        {
            WorkspacePathChanged?.Invoke(this, path);

            // Fire SettingsChanged so consumers re-evaluate effective values
            var allKeys = _workspaceSettings.Keys.ToList();
            if (allKeys.Count > 0)
            {
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(allKeys, SettingsScope.Workspace));
            }
        }
    }

    /// <summary>
    /// Gets the raw JSON text for a scope's settings file.
    /// </summary>
    public string GetRawJson(SettingsScope scope)
    {
        try
        {
            var filePath = scope == SettingsScope.Workspace ? WorkspaceSettingsPath : _userSettingsPath;
            if (filePath != null && File.Exists(filePath))
            {
                return File.ReadAllText(filePath);
            }
        }
        catch { }

        return "{\n}";
    }

    /// <summary>
    /// Sets the raw JSON text for a scope's settings file. Returns a <see cref="SetRawJsonResult"/>
    /// so the caller can tell success from a parse failure — malformed JSON used to be swallowed
    /// silently while the dialog implied the save had stuck. On a parse error the in-memory store
    /// and the file are left untouched (no data loss) and the error message is returned.
    /// </summary>
    public async Task<SetRawJsonResult> SetRawJsonAsync(string json, SettingsScope scope)
    {
        // Parse FIRST, before mutating anything: a parse failure must leave the existing settings
        // intact rather than half-clearing the dictionary.
        Dictionary<string, JsonElement>? settings;
        try
        {
            var stripped = StripJsonComments(json);
            settings = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stripped, JsonOptions);
        }
        catch (JsonException ex)
        {
            return SetRawJsonResult.Fail($"JSON parse error: {ex.Message}");
        }

        if (settings == null)
        {
            return SetRawJsonResult.Fail("Settings JSON must be a JSON object (e.g. \"{ }\").");
        }

        try
        {
            var dict = GetDictForScope(scope) ?? _userSettings;
            var affectedKeys = dict.Keys.Union(settings.Keys).Distinct().ToList();

            dict.Clear();
            foreach (var kvp in settings)
            {
                dict[kvp.Key] = kvp.Value;
            }

            // Save the raw JSON (preserving comments) through the same lock + atomic
            // temp-file-then-replace choke point as SaveToFileAsync. This used to be a bare
            // File.WriteAllTextAsync that bypassed _saveLock entirely -- the most likely real
            // source of the interleaved-write corruption (duplicate keys) seen in the audit,
            // since the raw settings editor and a debounced Set()-triggered save could race.
            var filePath = scope == SettingsScope.Workspace ? WorkspaceSettingsPath : _userSettingsPath;
            if (filePath != null)
            {
                await SaveJsonToFileAsync(filePath, json).ConfigureAwait(false);
            }

            if (affectedKeys.Count > 0)
            {
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(affectedKeys, scope));
            }

            return SetRawJsonResult.Ok();
        }
        catch (Exception ex)
        {
            return SetRawJsonResult.Fail($"Failed to apply settings: {ex.Message}");
        }
    }

    /// <summary>
    /// Validates a JSON string and returns unknown keys.
    /// </summary>
    public List<string> ValidateJson(string json)
    {
        var unknownKeys = new List<string>();
        try
        {
            var stripped = StripJsonComments(json);
            var settings = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stripped, JsonOptions);
            if (settings != null)
            {
                foreach (var key in settings.Keys)
                {
                    if (!_propertySchemas.ContainsKey(key) && !_defaultSettings.ContainsKey(key))
                    {
                        unknownKeys.Add(key);
                    }
                }
            }
        }
        catch
        {
            // Parse error - handled by caller
        }
        return unknownKeys;
    }

    /// <summary>
    /// Gets all known setting keys for autocomplete.
    /// </summary>
    public IReadOnlyList<string> GetAllKnownKeys()
    {
        return _propertySchemas.Keys.OrderBy(k => k).ToList();
    }

    /// <summary>
    /// Synchronously writes any debounced-but-not-yet-flushed save to disk immediately. Callers
    /// that need the on-disk file to reflect the latest in-memory edits — notably the Settings
    /// dialog's raw-JSON editor, which reads the file text via <see cref="GetRawJson"/> — must
    /// call this first; otherwise a live-applied change made inside the ~500ms debounce window is
    /// still only in memory and the reader sees stale text. Cancels the pending debounce timers
    /// (a subsequent <see cref="Set{T}"/> re-arms them), then writes through the same
    /// <see cref="_saveLock"/> + atomic temp-file path as every other save. No-op when nothing is
    /// pending; never throws (mirrors <see cref="Dispose"/>'s flush).
    /// </summary>
    public void FlushPendingSaves()
    {
        if (_disposed) return;
        try
        {
            _userSaveCts?.Cancel();
            _workspaceSaveCts?.Cancel();
            if (!_userSavePending && !_workspaceSavePending) return;

            // Task.Run keeps the file writes off any ambient synchronization context so blocking
            // on the result here (a UI thread) cannot deadlock — the whole save chain is
            // ConfigureAwait(false).
            Task.Run(async () =>
            {
                if (_userSavePending)
                {
                    _userSavePending = false;
                    await SaveToFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
                }
                if (_workspaceSavePending)
                {
                    _workspaceSavePending = false;
                    await SaveWorkspaceSettingsAsync().ConfigureAwait(false);
                }
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[SettingsService] Failed to flush pending settings save: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _userWatcher?.Dispose();
        _workspaceWatcher?.Dispose();

        // Cancel the debounce timers FIRST so no new debounced save can start, then flush any
        // save that was still pending. Without the flush, an edit made within ~500ms of app
        // shutdown was silently lost: Dispose cancelled the pending save and nothing else ever
        // wrote it (App.ShutdownRequested does not flush settings). The flush goes through the
        // same _saveLock + atomic temp-file path as every other save (the whole chain carries
        // ConfigureAwait(false)); Task.Run keeps it off any ambient synchronization context so
        // blocking here cannot deadlock. Never throw from Dispose.
        _userSaveCts?.Cancel();
        _workspaceSaveCts?.Cancel();
        try
        {
            if (_userSavePending || _workspaceSavePending)
            {
                Task.Run(async () =>
                {
                    if (_userSavePending)
                    {
                        _userSavePending = false;
                        await SaveToFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
                    }
                    if (_workspaceSavePending)
                    {
                        _workspaceSavePending = false;
                        await SaveWorkspaceSettingsAsync().ConfigureAwait(false);
                    }
                }).GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[SettingsService] Failed to flush pending settings save on dispose: {ex.Message}");
        }

        _userSaveCts?.Dispose();
        _workspaceSaveCts?.Dispose();
        _saveLock.Dispose();
    }

    #region Private Methods

    private Dictionary<string, object?>? GetDictForScope(SettingsScope scope) => scope switch
    {
        SettingsScope.User => _userSettings,
        SettingsScope.Workspace => _workspaceSettings,
        SettingsScope.Folder => _folderSettings,
        SettingsScope.Default => _defaultSettings,
        _ => null
    };

    private object? GetEffectiveValue(string key)
    {
        // Priority: Folder > Workspace > User > Default
        var value = GetFromDictionary(_folderSettings, key);
        if (value != null) return value;

        value = GetFromDictionary(_workspaceSettings, key);
        if (value != null) return value;

        value = GetFromDictionary(_userSettings, key);
        if (value != null) return value;

        return GetFromDictionary(_defaultSettings, key);
    }

    private Dictionary<string, object?> GetAllEffective()
    {
        var result = new Dictionary<string, object?>();

        foreach (var kvp in _defaultSettings) result[kvp.Key] = kvp.Value;
        foreach (var kvp in _userSettings) result[kvp.Key] = kvp.Value;
        foreach (var kvp in _workspaceSettings) result[kvp.Key] = kvp.Value;
        foreach (var kvp in _folderSettings) result[kvp.Key] = kvp.Value;

        return result;
    }

    private static object? GetFromDictionary(Dictionary<string, object?> dict, string key)
    {
        if (dict.TryGetValue(key, out var value))
        {
            return value;
        }

        // Support dot-notation for nested JSON objects
        var parts = key.Split('.');
        if (parts.Length > 1)
        {
            var currentKey = "";
            for (int i = 0; i < parts.Length; i++)
            {
                currentKey = i == 0 ? parts[i] : currentKey + "." + parts[i];
                if (dict.TryGetValue(currentKey, out var current))
                {
                    if (i == parts.Length - 1)
                        return current;

                    if (current is JsonElement jsonElement && jsonElement.ValueKind == JsonValueKind.Object)
                    {
                        var remaining = string.Join(".", parts.Skip(i + 1));
                        if (jsonElement.TryGetProperty(remaining, out var nestedValue))
                            return nestedValue;
                    }
                }
            }
        }

        return null;
    }

    private static void SetToDictionary(Dictionary<string, object?> dict, string key, object? value)
    {
        dict[key] = value;
    }

    private static void RemoveFromDictionary(Dictionary<string, object?> dict, string key)
    {
        dict.Remove(key);
    }

    /// <summary>
    /// Strip single-line (//) and multi-line (/* */) comments from JSON.
    /// </summary>
    private static string StripJsonComments(string json)
    {
        // Remove single-line comments (// ...)
        // Be careful not to strip inside strings
        var result = new System.Text.StringBuilder();
        bool inString = false;
        bool escaped = false;

        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];

            if (escaped)
            {
                result.Append(c);
                escaped = false;
                continue;
            }

            if (c == '\\' && inString)
            {
                result.Append(c);
                escaped = true;
                continue;
            }

            if (c == '"' && !escaped)
            {
                inString = !inString;
                result.Append(c);
                continue;
            }

            if (!inString)
            {
                // Single-line comment
                if (c == '/' && i + 1 < json.Length && json[i + 1] == '/')
                {
                    // Skip to end of line
                    while (i < json.Length && json[i] != '\n')
                        i++;
                    if (i < json.Length)
                        result.Append('\n');
                    continue;
                }

                // Multi-line comment
                if (c == '/' && i + 1 < json.Length && json[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < json.Length && !(json[i] == '*' && json[i + 1] == '/'))
                        i++;
                    i += 1; // skip closing /
                    continue;
                }
            }

            result.Append(c);
        }

        // Also strip trailing commas before } or ]
        var cleaned = Regex.Replace(result.ToString(), @",\s*([\}\]])", "$1");
        return cleaned;
    }

    private async Task LoadFromFileAsync(string filePath, Dictionary<string, object?> dict)
    {
        if (!File.Exists(filePath)) return;

        try
        {
            // A save (temp-file write + atomic replace/move) can be transiently in-flight
            // when this fires from the file watcher, so the read tolerates being briefly
            // shared with a writer and retries once if the OS still reports it busy.
            var json = await ReadFileWithRetryAsync(filePath).ConfigureAwait(false);
            json = StripJsonComments(json);

            // System.Text.Json's Dictionary<TKey,TValue> deserialization already tolerates a
            // JSON object with a duplicated key (last occurrence wins, no throw) -- pinned by
            // SettingsServicePersistenceTests so this stays true if the runtime ever changes it.
            var settings = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);
            if (settings != null)
            {
                dict.Clear();
                foreach (var kvp in settings)
                {
                    dict[kvp.Key] = ConvertJsonElement(kvp.Value);
                }
            }
        }
        catch (Exception ex)
        {
            // Don't rethrow (a broken settings file must not break the caller), but don't
            // swallow silently either — malformed-JSON/locked-file errors were undiagnosable.
            System.Diagnostics.Debug.WriteLine($"[SettingsService] Failed to load {filePath}: {ex.Message}");
        }
    }

    /// <summary>
    /// Reads a file's full text, sharing read/write access with any concurrent writer, and
    /// retries once after a short delay if the OS reports the file busy (e.g. caught mid atomic
    /// replace). Used by the file-watcher reload path, where a save can legitimately still be
    /// in flight when the watcher fires.
    /// </summary>
    private static async Task<string> ReadFileWithRetryAsync(string filePath)
    {
        try
        {
            return await ReadFileShareReadWriteAsync(filePath).ConfigureAwait(false);
        }
        catch (IOException)
        {
            await Task.Delay(50).ConfigureAwait(false);
            return await ReadFileShareReadWriteAsync(filePath).ConfigureAwait(false);
        }
    }

    private static async Task<string> ReadFileShareReadWriteAsync(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static object? ConvertJsonElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt32(out int i) ? i : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => element // Keep complex types as JsonElement
        };
    }

    private async Task SaveToFileAsync(string filePath, Dictionary<string, object?> dict)
    {
        // Serialization is deferred into SaveCoreAsync so it runs UNDER _saveLock: dict is the
        // live settings Dictionary, and enumerating it must be shielded from a concurrent save
        // enumerating it at the same time (or a concurrent mutation landing mid-enumeration).
        await SaveCoreAsync(filePath, () => JsonSerializer.Serialize(dict, JsonOptions)).ConfigureAwait(false);
    }

    private async Task SaveJsonToFileAsync(string filePath, string json)
    {
        await SaveCoreAsync(filePath, () => json).ConfigureAwait(false);
    }

    /// <summary>
    /// Single choke point for every settings-file write (debounced saves, explicit
    /// SaveScopeAsync, and the raw-JSON editor via SetRawJsonAsync). Acquires
    /// <see cref="_saveLock"/> exactly once per save, produces the JSON inside the lock
    /// (shielding live-Dictionary enumeration from concurrent saves), and writes atomically
    /// so a reader (including the file watcher's reload, or a second IDE instance) can never
    /// observe a torn/partial file.
    /// </summary>
    private async Task SaveCoreAsync(string filePath, Func<string> serialize)
    {
        await _saveLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var json = serialize();
            await WriteFileAtomicallyAsync(filePath, json).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Don't rethrow (a failed save must not break the caller), but don't swallow
            // silently either — e.g. two processes racing the same .tmp path lose a save
            // with an IOException that would otherwise be undiagnosable.
            System.Diagnostics.Debug.WriteLine($"[SettingsService] Failed to save {filePath}: {ex.Message}");
        }
        finally
        {
            _saveLock.Release();
        }
    }

    /// <summary>
    /// Writes <paramref name="content"/> to <paramref name="filePath"/> by first writing the
    /// full content to a sibling ".tmp" file, then atomically swapping it into place --
    /// File.Replace when the destination already exists (same-volume, preserves the atomic
    /// guarantee), File.Move(overwrite:true) for the very first save when it doesn't yet.
    /// </summary>
    private static async Task WriteFileAtomicallyAsync(string filePath, string content)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tempPath = filePath + ".tmp";
        await File.WriteAllTextAsync(tempPath, content).ConfigureAwait(false);

        if (File.Exists(filePath))
        {
            File.Replace(tempPath, filePath, null);
        }
        else
        {
            File.Move(tempPath, filePath, overwrite: true);
        }
    }

    private async Task LoadWorkspaceSettingsAsync()
    {
        if (string.IsNullOrEmpty(_workspacePath)) return;
        var settingsPath = Path.Combine(_workspacePath, ".vgs", "settings.json");
        await LoadFromFileAsync(settingsPath, _workspaceSettings).ConfigureAwait(false);
    }

    private async Task SaveWorkspaceSettingsAsync()
    {
        if (string.IsNullOrEmpty(_workspacePath)) return;

        var settingsDir = Path.Combine(_workspacePath, ".vgs");
        var settingsPath = Path.Combine(settingsDir, "settings.json");

        if (_workspaceSettings.Count == 0)
        {
            // If no workspace settings remain, delete the file (but keep directory)
            try
            {
                if (File.Exists(settingsPath))
                    File.Delete(settingsPath);
            }
            catch { }
            return;
        }

        // Create .vgs directory on first write
        bool dirCreated = !Directory.Exists(settingsDir);
        await SaveToFileAsync(settingsPath, _workspaceSettings).ConfigureAwait(false);

        // Start watching if we just created the directory
        if (dirCreated && _workspaceWatcher == null)
        {
            SetupWorkspaceFileWatcher();
        }
    }

    // KEEP IN SYNC: these debounce mechanics are extracted as Core.Utilities.TrailingEdgeDebouncer —
    // behavioral changes here should be mirrored there (migrating this method onto the helper is deliberately deferred).
    private void ScheduleSave(SettingsScope scope)
    {
        if (scope == SettingsScope.User)
        {
            _userSavePending = true;
            _userSaveCts?.Cancel();
            _userSaveCts = new CancellationTokenSource();
            var token = _userSaveCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(SaveDebounceMs, token).ConfigureAwait(false);
                    if (!token.IsCancellationRequested)
                    {
                        // Clear BEFORE saving: the dict is serialized live under _saveLock, so
                        // this save already includes any concurrent edit; an edit arriving after
                        // the clear re-sets the flag and schedules its own save.
                        _userSavePending = false;
                        await SaveToFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { }
            });
        }
        else if (scope == SettingsScope.Workspace)
        {
            _workspaceSavePending = true;
            _workspaceSaveCts?.Cancel();
            _workspaceSaveCts = new CancellationTokenSource();
            var token = _workspaceSaveCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(SaveDebounceMs, token).ConfigureAwait(false);
                    if (!token.IsCancellationRequested)
                    {
                        _workspaceSavePending = false;
                        await SaveWorkspaceSettingsAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { }
            });
        }
    }

    #endregion

    #region File Watchers

    private void SetupUserFileWatcher()
    {
        try
        {
            _userWatcher = new FileSystemWatcher(_userSettingsDir, "settings.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _userWatcher.Changed += OnUserSettingsFileChanged;
        }
        catch
        {
            // Watcher setup may fail on some platforms
        }
    }

    private void SetupWorkspaceFileWatcher()
    {
        if (string.IsNullOrEmpty(_workspacePath)) return;

        try
        {
            var vgsDir = Path.Combine(_workspacePath, ".vgs");

            // Only watch if the .vgs directory already exists
            // (it will be created on first workspace setting write)
            if (Directory.Exists(vgsDir))
            {
                _workspaceWatcher = new FileSystemWatcher(vgsDir, "settings.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true
                };
                _workspaceWatcher.Changed += OnWorkspaceSettingsFileChanged;
            }
        }
        catch
        {
            // Watcher setup may fail
        }
    }

    private void TeardownWorkspaceWatcher()
    {
        if (_workspaceWatcher != null)
        {
            _workspaceWatcher.Changed -= OnWorkspaceSettingsFileChanged;
            _workspaceWatcher.Dispose();
            _workspaceWatcher = null;
        }
    }

    private void OnUserSettingsFileChanged(object sender, FileSystemEventArgs e)
    {
        // Reload on external change (debounced via semaphore)
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(100).ConfigureAwait(false); // small delay for file to be released
                await LoadFromFileAsync(_userSettingsPath, _userSettings).ConfigureAwait(false);
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(
                    _userSettings.Keys.ToList(), SettingsScope.User));
            }
            catch { }
        });
    }

    private void OnWorkspaceSettingsFileChanged(object sender, FileSystemEventArgs e)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(100).ConfigureAwait(false);
                await LoadWorkspaceSettingsAsync().ConfigureAwait(false);
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(
                    _workspaceSettings.Keys.ToList(), SettingsScope.Workspace));
            }
            catch { }
        });
    }

    #endregion

    #region Default Schema Registration

    private void RegisterAllDefaultSchemas()
    {
        RegisterSchema(new SettingsSchema
        {
            Id = "editor",
            Title = "Editor",
            Description = "Code editor settings",
            Order = 1,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("editor.fontSize", SettingsPropertyType.Integer, "Font Size", 14, "Controls the font size in pixels.", min: 6, max: 72),
                Prop("editor.fontFamily", SettingsPropertyType.String, "Font Family", "Cascadia Code", "Controls the font family."),
                Prop("editor.fontLigatures", SettingsPropertyType.Boolean, "Font Ligatures", false, "Enable font ligatures for supported fonts (Cascadia Code, Fira Code, JetBrains Mono)."),
                Prop("editor.tabSize", SettingsPropertyType.Integer, "Tab Size", 4, "The number of spaces a tab is equal to.", min: 1, max: 16),
                Prop("editor.insertSpaces", SettingsPropertyType.Boolean, "Insert Spaces", true, "Insert spaces when pressing Tab."),
                Prop("editor.wordWrap", SettingsPropertyType.String, "Word Wrap", "off", "Controls how lines should wrap.",
                    enumVals: new[] { "off", "on", "wordWrapColumn" }),
                Prop("editor.wordWrapColumn", SettingsPropertyType.Integer, "Word Wrap Column", 80, "Controls the wrapping column when wordWrap is set to wordWrapColumn.", min: 1, max: 200),
                Prop("editor.lineNumbers", SettingsPropertyType.String, "Line Numbers", "on", "Controls the display of line numbers.",
                    enumVals: new[] { "on", "off", "relative" }),
                Prop("editor.minimap.enabled", SettingsPropertyType.Boolean, "Minimap Enabled", true, "Controls whether the minimap is shown."),
                Prop("editor.minimap.side", SettingsPropertyType.String, "Minimap Side", "right", "Controls the side where the minimap is rendered.",
                    enumVals: new[] { "left", "right" }),
                Prop("editor.bracketPairColorization", SettingsPropertyType.Boolean, "Bracket Pair Colorization", true, "Enable bracket pair colorization."),
                Prop("editor.stickyScroll.enabled", SettingsPropertyType.Boolean, "Sticky Scroll", true, "Pin enclosing scope headers at the top of the editor."),
                Prop("editor.formatOnSave", SettingsPropertyType.Boolean, "Format On Save", false, "Format a file on save."),
                Prop("editor.trimTrailingWhitespaceOnSave", SettingsPropertyType.Boolean, "Trim Trailing Whitespace", false, "Remove trailing whitespace from all lines when saving a file."),
                Prop("editor.formatOnType", SettingsPropertyType.Boolean, "Format On Type", true, "Format the line after typing a semicolon or newline."),
                Prop("editor.autoClosingBrackets", SettingsPropertyType.String, "Auto Closing Brackets", "always", "Controls auto closing of brackets.",
                    enumVals: new[] { "always", "languageDefined", "beforeWhitespace", "never" }),
                Prop("editor.autoClosingQuotes", SettingsPropertyType.String, "Auto Closing Quotes", "always", "Controls auto closing of quotes.",
                    enumVals: new[] { "always", "languageDefined", "beforeWhitespace", "never" }),
                Prop("editor.smoothScrolling", SettingsPropertyType.Boolean, "Smooth Scrolling", true, "Animate scrolling for a smoother experience."),
                Prop("editor.cursorBlinking", SettingsPropertyType.String, "Cursor Blinking", "blink", "Controls cursor blinking animation style.",
                    enumVals: new[] { "blink", "smooth", "phase", "expand", "solid" }),
                Prop("editor.renderWhitespace", SettingsPropertyType.String, "Render Whitespace", "none", "Controls rendering of whitespace characters.",
                    enumVals: new[] { "none", "all", "boundary", "selection" }),
                Prop("editor.guides.indentation", SettingsPropertyType.Boolean, "Indentation Guides", true, "Controls whether the editor shows indentation guides."),
                Prop("editor.inlayHints.enabled", SettingsPropertyType.Boolean, "Inlay Hints", true, "Enable inlay hints in the editor."),
                Prop("editor.highlightCurrentLine", SettingsPropertyType.Boolean, "Highlight Current Line", true, "Highlight the active line."),
                Prop("editor.autoIndent", SettingsPropertyType.Boolean, "Auto Indent", true, "Automatically indent new lines."),
                Prop("editor.trimTrailingWhitespaceOnSave", SettingsPropertyType.Boolean, "Trim Trailing Whitespace", false, "Remove trailing whitespace when saving a file."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "workbench",
            Title = "Workbench",
            Description = "Workbench appearance and behavior",
            Order = 2,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("workbench.colorTheme", SettingsPropertyType.String, "Color Theme", "Dark", "Specifies the overall color theme.",
                    enumVals: new[] { "Dark", "Light", "High Contrast" }),
                // ⚠ Same ids as IdeStyle.All (this project cannot see the Shell): StyleSettingTests pins the pair.
                // The default is IdeStyle.Default (Workbench 6 since Phase 8); an unknown value is still Modern.
                Prop("workbench.style", SettingsPropertyType.String, "IDE Style", "workbench6", "Controls how the IDE looks. The color theme is a separate setting.",
                    enumVals: new[] { "modern", "workbench6", "vb6", "classic" }),
                // Written by the Classic finish's New Project window (its View as: Large icons / List), read when it opens.
                Prop("workbench.newProject.viewAsList", SettingsPropertyType.Boolean, "New Project: View as List", false,
                    "Whether the Classic finish's New Project window lists the templates instead of showing large icons."),
                // ⚠ Same values as Shell's Keymaps.Parse/ToSetting (this project cannot see the Shell): KeymapTableTests pins the pair.
                Prop("workbench.keymap", SettingsPropertyType.String, "Keyboard Shortcuts", "vscode", "Which keys the IDE answers to: vscode (VS Code's keys) or original (the keys this IDE had before). Applies at once.",
                    enumVals: new[] { "vscode", "original" }),
                Prop("workbench.iconTheme", SettingsPropertyType.String, "Icon Theme", "default", "Specifies the file icon theme.",
                    enumVals: new[] { "default", "minimal", "none" }),
                Prop("workbench.startupEditor", SettingsPropertyType.String, "Startup Editor", "welcomePage", "Controls which editor is shown at startup when no project session is restored.",
                    enumVals: new[] { "welcomePage", "none", "newUntitledFile", "newProjectDialog" }),
                Prop("workbench.sideBar.location", SettingsPropertyType.String, "Side Bar Location", "left", "Controls the location of the sidebar. Takes effect after restart. A project that already has a saved layout keeps the side it was captured with until you run View → Reset Layout (the restored layout wins over this setting).",
                    enumVals: new[] { "left", "right" }),
                // Not shown in the dialog: file paths of imported VS Code theme JSON files, reloaded at
                // startup so an imported theme survives a restart.
                Prop("workbench.importedThemes", SettingsPropertyType.Array, "Imported Themes", null,
                    "File paths of imported VS Code theme JSON files, reloaded at startup."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "terminal",
            Title = "Terminal",
            Description = "Integrated terminal settings",
            Order = 3,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("terminal.integrated.fontFamily", SettingsPropertyType.String, "Font Family", "", "Controls the font family of the terminal. Defaults to editor font."),
                Prop("terminal.integrated.fontSize", SettingsPropertyType.Integer, "Font Size", 14, "Controls the font size in pixels.", min: 6, max: 72),
                Prop("terminal.integrated.cursorStyle", SettingsPropertyType.String, "Cursor Style", "block", "Controls the style of terminal cursor.",
                    enumVals: new[] { "block", "underline", "line" }),
                Prop("terminal.integrated.defaultProfile", SettingsPropertyType.String, "Default Profile", "", "The default terminal profile."),
                Prop("terminal.integrated.defaultProfile.windows", SettingsPropertyType.String, "Default Profile (Windows)", "", "The default terminal profile on Windows."),
                Prop("terminal.integrated.defaultProfile.linux", SettingsPropertyType.String, "Default Profile (Linux)", "", "The default terminal profile on Linux."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "files",
            Title = "Files",
            Description = "File handling settings",
            Order = 4,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("files.autoSave", SettingsPropertyType.String, "Auto Save", "off", "Controls auto save of editors.",
                    enumVals: new[] { "off", "afterDelay", "onFocusChange", "onWindowChange" }),
                Prop("files.autoSaveDelay", SettingsPropertyType.Integer, "Auto Save Delay", 1000, "Controls the delay in ms after which an editor is saved automatically.", min: 100),
                Prop("files.exclude", SettingsPropertyType.Object, "Files Exclude", null, "Configure glob patterns for excluding files and folders."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "debug",
            Title = "Debug",
            Description = "Debugging settings",
            Order = 5,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("debug.console.fontSize", SettingsPropertyType.Integer, "Console Font Size", 14, "Controls the font size of the debug console.", min: 6, max: 72),
                Prop("debug.allowBreakpointsEverywhere", SettingsPropertyType.Boolean, "Allow Breakpoints Everywhere", false, "Allow setting breakpoints in any file."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "basiclang",
            Title = "BasicLang",
            Description = "BasicLang compiler and language settings",
            Order = 6,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("basiclang.compiler.backend", SettingsPropertyType.String, "Compiler Backend", "CSharp", "The default compilation backend.",
                    // ⚠ Kept in step with SettingsViewModel._compilerBackends and
                    // ProjectService.ResolveDefaultBackend — three independent copies of the
                    // same vocabulary, so a value missing from any one of them is
                    // unselectable or silently resolves to CSharp.
                    enumVals: new[] { "CSharp", "MSIL", "LLVM", "CPP", "JavaScript" }),
                Prop("basiclang.lsp.path", SettingsPropertyType.String, "LSP Server Path", "", "Path to the BasicLang LSP server executable. Leave empty for auto-detection."),
                Prop("basiclang.lsp.autoStart", SettingsPropertyType.Boolean, "Auto Start LSP", true, "Automatically start the LSP server when the IDE launches. When off, use the \"Start Language Server\" command to start it manually."),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "intellisense",
            Title = "IntelliSense",
            Description = "Auto-completion and code assistance settings",
            Order = 7,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("intellisense.autoComplete", SettingsPropertyType.Boolean, "Enable Auto Complete", true, "Show completion suggestions as you type."),
                Prop("intellisense.quickInfo", SettingsPropertyType.Boolean, "Show Quick Info", true, "Display type and documentation info on hover."),
                Prop("intellisense.signatureHelp", SettingsPropertyType.Boolean, "Show Signature Help", true, "Show parameter info when typing function arguments."),
                Prop("intellisense.delay", SettingsPropertyType.Integer, "Completion Delay", 200, "Delay in ms before showing completions.", min: 0, max: 2000),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "build",
            Title = "Build",
            Description = "Build settings",
            Order = 8,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("build.saveBeforeBuild", SettingsPropertyType.Boolean, "Save Before Build", true, "Automatically save all files before building."),
                Prop("build.showOutput", SettingsPropertyType.Boolean, "Show Build Output", true, "Show the output panel when a build starts."),
                Prop("build.defaultConfiguration", SettingsPropertyType.String, "Default Configuration", "Debug", "Default build configuration.",
                    enumVals: new[] { "Debug", "Release" }),
            }
        });

        RegisterSchema(new SettingsSchema
        {
            Id = "git",
            Title = "Git",
            Description = "Source control settings",
            Order = 9,
            Properties = new List<SettingsPropertySchema>
            {
                Prop("git.autoFetch", SettingsPropertyType.Boolean, "Auto Fetch", true, "Automatically fetch from remotes."),
                Prop("git.autoFetchInterval", SettingsPropertyType.Integer, "Auto Fetch Interval", 180, "Fetch interval in seconds.", min: 60),
                Prop("git.confirmSync", SettingsPropertyType.Boolean, "Confirm Sync", true, "Confirm before synchronizing."),
            }
        });

        // C++ tooling. Its own group rather than an entry under "basiclang": that group is the
        // BasicLang language's own settings, and C++ is a peer language here, not a BasicLang
        // feature.
        RegisterSchema(new SettingsSchema
        {
            Id = "cpp",
            Title = "C++",
            Description = "C++ language and tooling settings",
            Order = 10,
            Properties = new List<SettingsPropertySchema>
            {
                Prop(LanguageServerDescriptor.ClangdSettingsKey, SettingsPropertyType.String, "clangd Path", "",
                    "Path to the clangd executable, used for C++ IntelliSense. Leave empty to search PATH."),
                Prop(DebugAdapterDescriptor.LldbDapSettingsKey, SettingsPropertyType.String, "lldb-dap Path", "",
                    "Path to the lldb-dap executable, used for native C++ debugging. Leave empty to auto-detect."),
                Prop(CppToolchainOverrides.CompilerKey("llvm"), SettingsPropertyType.String, "LLVM Compiler Path", "",
                    "Path to clang++.exe. Blank = auto-detect on PATH."),
                Prop(CppToolchainOverrides.DebuggerKey("llvm"), SettingsPropertyType.String, "LLVM Debugger Path", "",
                    "Path to a DAP adapter (lldb-dap.exe). Blank = default lldb-dap locator."),
                Prop(CppToolchainOverrides.CompilerKey("gcc"), SettingsPropertyType.String, "GCC Compiler Path", "",
                    "Path to g++.exe. Blank = auto-detect on PATH."),
                Prop(CppToolchainOverrides.DebuggerKey("gcc"), SettingsPropertyType.String, "GCC Debugger Path", "",
                    "Path to a DAP adapter (lldb-dap.exe). Blank = default lldb-dap locator."),
                Prop(CppToolchainOverrides.CompilerKey("msvc"), SettingsPropertyType.String, "MSVC Compiler Path", "",
                    "Path to vcvars64.bat or a Visual Studio install directory. Blank = auto-detect via vswhere."),
                Prop(CppToolchainOverrides.DebuggerKey("msvc"), SettingsPropertyType.String, "MSVC Debugger Path", "",
                    "Path to a DAP adapter. Note: lldb-dap can't read MSVC PDB — breakpoints may not bind."),
            }
        });
    }

    private static SettingsPropertySchema Prop(
        string key, SettingsPropertyType type, string title, object? defaultValue,
        string description, double? min = null, double? max = null, string[]? enumVals = null)
    {
        return new SettingsPropertySchema
        {
            Key = key,
            Type = type,
            Title = title,
            Default = defaultValue,
            Description = description,
            Minimum = min,
            Maximum = max,
            Enum = enumVals?.Select(v => (object)v).ToList()
        };
    }

    #endregion
}
