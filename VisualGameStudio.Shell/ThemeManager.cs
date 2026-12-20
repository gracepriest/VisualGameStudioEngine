using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models.Extensions;
using VisualGameStudio.Editor;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell;

/// <summary>
/// Manages IDE theme switching (Dark, Light, High Contrast, and VS Code extension themes).
/// Applies Avalonia's RequestedThemeVariant, updates DynamicResource brushes, and notifies
/// the editor to update colors.
/// </summary>
public static class ThemeManager
{
    /// <summary>
    /// Raised when the theme changes so editors can update their colors.
    /// The bool parameter is true when the theme is a dark variant.
    /// </summary>
    public static event EventHandler<bool>? ThemeChanged;

    /// <summary>
    /// Gets whether the current theme is a dark variant.
    /// </summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>
    /// Gets whether the current theme is the High Contrast variant.
    /// </summary>
    public static bool IsHighContrast { get; private set; }

    /// <summary>
    /// Gets the current theme name ("Dark", "Light", "High Contrast", or an extension theme name).
    /// </summary>
    public static string CurrentTheme { get; private set; } = "Dark";

    /// <summary>
    /// Gets the currently applied VS Code theme, or null if a built-in theme is active.
    /// </summary>
    public static LoadedTheme? CurrentVsCodeTheme { get; private set; }

    /// <summary>
    /// Loaded VS Code extension themes available for selection.
    /// Key is the display label, value is the loaded theme data.
    /// </summary>
    private static readonly Dictionary<string, LoadedTheme> _extensionThemes = new();

    /// <summary>
    /// Theme loader instance for parsing VS Code theme JSON files.
    /// </summary>
    private static readonly VsCodeThemeLoader _themeLoader = new();

    /// <summary>Settings key holding the file paths of imported VS Code theme JSON files.</summary>
    public const string ImportedThemesKey = "workbench.importedThemes";

    static ThemeManager()
    {
        // ThemeManager is the sole consumer of the color-theme setting: it reads
        // workbench.colorTheme at startup (ResolveStartupThemeName) and applies the matching
        // Avalonia RequestedThemeVariant. Name that consumer so the Phase 3 contract test knows
        // this dialog setting is live.
        SettingsConsumerRegistry.RegisterConsumer(
            "workbench.colorTheme",
            "ThemeManager.ResolveStartupThemeName → RequestedThemeVariant");

        // Imported (extension) theme file paths are persisted here and reloaded at startup
        // (ReloadImportedThemesAsync) before the saved theme is applied, so an imported theme
        // survives a restart. Not a dialog setting, but named for discoverability.
        SettingsConsumerRegistry.RegisterConsumer(
            ImportedThemesKey,
            "ThemeManager.ReloadImportedThemesAsync → re-register imported themes at startup");
    }

    /// <summary>
    /// Gets the names of all loaded extension themes.
    /// </summary>
    public static IReadOnlyList<string> ExtensionThemeNames => _extensionThemes.Keys.ToList();

    /// <summary>
    /// Gets all available theme names (built-in + extension themes).
    /// </summary>
    public static IReadOnlyList<string> AllThemeNames
    {
        get
        {
            var names = new List<string> { "Dark", "Light", "High Contrast" };
            names.AddRange(_extensionThemes.Keys.OrderBy(k => k));
            return names;
        }
    }

    /// <summary>
    /// Applies the theme from the saved settings on startup. Reads the single store
    /// (~/.vgs via <see cref="ISettingsService"/>) — no longer the retired legacy %APPDATA% file.
    /// Must be called after the DI container is built and <c>LoadUserSettingsAtStartup</c> has run
    /// (see <c>App.OnFrameworkInitializationCompleted</c>) so the store is populated from disk.
    /// </summary>
    public static void ApplyFromSettings()
    {
        var service = App.Services?.GetService(typeof(ISettingsService)) as ISettingsService;
        var theme = ResolveStartupThemeName(service);
        Apply(theme, raiseEvent: false);
    }

    /// <summary>
    /// Resolves the theme name to apply at startup from the single settings store, running the
    /// one-time legacy-theme migration first. Pure (no Avalonia dependency) so it is unit-testable;
    /// <see cref="ApplyFromSettings"/> wraps it and hands the result to <see cref="Apply"/>.
    /// </summary>
    public static string ResolveStartupThemeName(ISettingsService? service)
        => ResolveStartupThemeName(service, SettingsViewModel.LegacyThemeStorePath);

    /// <summary>
    /// Test/seam overload of <see cref="ResolveStartupThemeName(ISettingsService?)"/> that takes an
    /// explicit legacy-store path so tests never touch the real %APPDATA% file.
    /// </summary>
    public static string ResolveStartupThemeName(ISettingsService? service, string? legacyPath)
    {
        if (service == null) return "Dark";

        if (!string.IsNullOrEmpty(legacyPath))
        {
            SettingsViewModel.MigrateLegacyThemeIfNeeded(service, legacyPath);
        }

        // "Dark" mirrors the SettingsService schema default for workbench.colorTheme.
        return service.Get<string>("workbench.colorTheme", "Dark");
    }

    /// <summary>
    /// Applies the named theme ("Dark", "Light", "High Contrast", or a loaded extension theme name).
    /// </summary>
    public static void Apply(string themeName, bool raiseEvent = true)
    {
        if (Application.Current == null) return;

        // Check if this is an extension theme
        if (_extensionThemes.TryGetValue(themeName, out var extensionTheme))
        {
            ApplyVsCodeTheme(extensionTheme, raiseEvent);
            return;
        }

        // Built-in theme
        CurrentVsCodeTheme = null;

        switch (themeName)
        {
            case "Dark":
                IsDark = true;
                IsHighContrast = false;
                break;
            case "Light":
                IsDark = false;
                IsHighContrast = false;
                break;
            case "High Contrast":
                IsDark = true;
                IsHighContrast = true;
                break;
            default:
                // Unknown theme name — e.g. a saved workbench.colorTheme naming an imported theme
                // whose JSON file was deleted (so it never got re-registered at startup), or a stale
                // name. Fall back to Dark, but say so instead of silently rendering Dark as if the
                // saved theme applied. (Extension themes were already handled above.)
                System.Diagnostics.Debug.WriteLine(
                    $"[ThemeManager] Unknown theme '{themeName}'; falling back to Dark.");
                themeName = "Dark";
                IsDark = true;
                IsHighContrast = false;
                break;
        }

        CurrentTheme = themeName;
        Application.Current.RequestedThemeVariant = VariantFor(StyleManager.Current.Skin, IsDark, IsHighContrast);

        // Apply High Contrast overrides and the IDE style via style classes on the top-level windows
        SweepOpenWindows();

        // Clear any custom resource overrides from a previous extension theme
        ClearResourceOverrides();

        // Update editor colors (Editor project doesn't reference Shell,
        // so we bridge via the static EditorTheme class)
        if (StyleManager.Current.Skin == IdeSkin.Bevel && !IsHighContrast)
            ClassicEditorColors.Apply(IsDark);
        else
            EditorTheme.SetTheme(IsDark, IsHighContrast);

        if (raiseEvent)
        {
            ThemeChanged?.Invoke(null, IsDark);
        }
    }

    /// <summary>
    /// The one place a theme and a skin become an Avalonia variant. High Contrast beats every skin: it is a custom
    /// variant whose parent is Dark, so the keys its dictionary in AppStyles.axaml defines win and the rest fall back
    /// to the Dark palette. (Proven in ThemeVariantFallbackSpikeTests.)
    /// </summary>
    public static ThemeVariant VariantFor(IdeSkin skin, bool isDark, bool isHighContrast)
    {
        if (isHighContrast) return AppThemes.HighContrast;
        if (skin == IdeSkin.Bevel) return isDark ? AppThemes.ClassicDark : AppThemes.ClassicLight;
        return isDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    /// <summary>
    /// Loads a VS Code theme JSON file and registers it as an available theme.
    /// Returns the display label if successful, null otherwise.
    /// </summary>
    public static Task<string?> LoadVsCodeThemeFileAsync(string filePath)
        => LoadVsCodeThemeFileAsync(filePath, null, null, "user");

    /// <summary>
    /// Registers a theme file under an explicit <paramref name="label"/>.
    ///
    /// Extension-contributed themes MUST pass the manifest's
    /// <c>contributes.themes[].label</c>: theme files' internal "name" fields are not unique
    /// across an extension's variants — Dracula's dracula.json and dracula-soft.json both call
    /// themselves "Dracula" — so deriving the label from the file collapses both onto one
    /// registry key and the second silently overwrites the first. The manifest labels
    /// ("Dracula Theme" / "Dracula Theme Soft") are what VS Code shows, and are distinct.
    ///
    /// Passing null for label/uiTheme keeps the file-derived behaviour, which is correct for
    /// the user-facing file-picker import where there is no manifest.
    /// </summary>
    public static async Task<string?> LoadVsCodeThemeFileAsync(
        string filePath, string? label, string? uiTheme, string extensionId = "user")
    {
        try
        {
            var info = _themeLoader.PeekThemeInfo(filePath);
            if (info == null) return null;

            var (name, type) = info.Value;
            var effectiveLabel = string.IsNullOrWhiteSpace(label) ? name : label!;
            var effectiveUiTheme = string.IsNullOrWhiteSpace(uiTheme)
                ? (type == "light" ? "vs" : type == "hc" ? "hc-black" : "vs-dark")
                : uiTheme!;

            var theme = await _themeLoader.LoadThemeAsync(
                filePath, effectiveLabel, effectiveLabel, effectiveUiTheme, extensionId);
            if (theme == null) return null;

            _extensionThemes[theme.Label] = theme;
            return theme.Label;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// True if <paramref name="themeName"/> names a built-in theme or a currently-loaded extension
    /// theme. Pure (no Avalonia) so the unknown-theme fallback is unit-testable — <see cref="Apply"/>
    /// early-returns when <c>Application.Current</c> is null, which it is in the headless suite.
    /// </summary>
    public static bool IsKnownTheme(string? themeName)
        => themeName is "Dark" or "Light" or "High Contrast"
           || (themeName != null && _extensionThemes.ContainsKey(themeName));

    /// <summary>
    /// The theme name <see cref="Apply"/> would actually render for <paramref name="themeName"/>:
    /// the name itself when known, otherwise "Dark" (the graceful fallback for a saved theme whose
    /// file is missing). Mirrors the fallback branch in <see cref="Apply"/>.
    /// </summary>
    public static string ResolveEffectiveThemeName(string? themeName)
        => IsKnownTheme(themeName) ? themeName! : "Dark";

    /// <summary>
    /// Re-registers previously imported VS Code theme files listed under
    /// <see cref="ImportedThemesKey"/> so an imported theme survives a restart. MUST run before
    /// <see cref="ApplyFromSettings"/> (see <c>App.OnFrameworkInitializationCompleted</c>) so that a
    /// saved <c>workbench.colorTheme</c> naming an imported theme resolves instead of silently
    /// falling back to Dark. Missing / unreadable files are pruned from the setting so the list does
    /// not accumulate stale paths (a deleted theme file then reports "unknown theme" via
    /// <see cref="Apply"/> rather than resurrecting). No Avalonia dependency — safe to run pre-UI /
    /// off the UI thread.
    /// </summary>
    public static async Task ReloadImportedThemesAsync(ISettingsService? service)
    {
        if (service == null) return;

        var paths = service.Get<List<string>>(ImportedThemesKey, new List<string>()) ?? new List<string>();
        if (paths.Count == 0) return;

        var surviving = new List<string>();
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue; // prune missing
            var label = await LoadVsCodeThemeFileAsync(path).ConfigureAwait(false);
            if (label != null) surviving.Add(path); // prune unreadable/invalid too
        }

        // Rewrite the list only if it actually shrank, so we don't schedule a needless save.
        if (surviving.Count != paths.Count)
        {
            service.Set(ImportedThemesKey, surviving, SettingsScope.User);
        }
    }

    /// <summary>
    /// Records <paramref name="filePath"/> under <see cref="ImportedThemesKey"/> (idempotent) so it
    /// is reloaded on the next launch by <see cref="ReloadImportedThemesAsync"/>. Call after a
    /// successful <see cref="LoadVsCodeThemeFileAsync"/> from the import UI.
    /// </summary>
    public static void RememberImportedThemePath(ISettingsService? service, string? filePath)
    {
        if (service == null || string.IsNullOrWhiteSpace(filePath)) return;

        var paths = service.Get<List<string>>(ImportedThemesKey, new List<string>()) ?? new List<string>();
        if (!paths.Contains(filePath, StringComparer.OrdinalIgnoreCase))
        {
            paths.Add(filePath);
            service.Set(ImportedThemesKey, paths, SettingsScope.User);
        }
    }

    /// <summary>
    /// Loads a VS Code theme from JSON content and registers it.
    /// </summary>
    public static string? LoadVsCodeThemeFromJson(string json, string displayName)
    {
        try
        {
            var type = "vs-dark";
            if (json.Contains("\"type\"") && json.Contains("\"light\""))
                type = "vs";

            var theme = _themeLoader.LoadThemeFromJson(json, displayName, displayName, type, "user");
            if (theme == null) return null;

            _extensionThemes[theme.Label] = theme;
            return theme.Label;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Registers a pre-loaded theme for selection.
    /// </summary>
    public static void RegisterExtensionTheme(LoadedTheme theme)
    {
        _extensionThemes[theme.Label] = theme;
    }

    /// <summary>
    /// Removes a loaded extension theme.
    /// </summary>
    public static bool RemoveExtensionTheme(string label)
    {
        return _extensionThemes.Remove(label);
    }

    /// <summary>
    /// Scans a directory for VS Code theme JSON files and loads them all.
    /// Returns the number of themes loaded.
    /// </summary>
    public static async Task<int> LoadThemesFromDirectoryAsync(string directory)
    {
        if (!Directory.Exists(directory)) return 0;

        var count = 0;
        var jsonFiles = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories);

        foreach (var file in jsonFiles)
        {
            var label = await LoadVsCodeThemeFileAsync(file);
            if (label != null) count++;
        }

        return count;
    }

    #region Window class registration

    /// <summary>
    /// Backing flag so <see cref="EnsureGlobalWindowClassHook"/> installs its class handler once.
    /// </summary>
    private static bool _globalWindowHookInstalled;

    /// <summary>
    /// Installs a process-wide class handler on <see cref="Control.LoadedEvent"/> so EVERY
    /// <see cref="Window"/> — the main window, every dialog, and Dock's floating <c>HostWindow</c>s,
    /// present and future — has the <c>highContrast</c> style class stamped (or removed) to match the
    /// active theme the instant it loads. Idempotent; safe to call more than once.
    ///
    /// Why this is the reliable route (verified against the Avalonia 11.3.13 source): <c>LoadedEvent</c>
    /// is a <see cref="Avalonia.Interactivity.RoutingStrategies.Direct"/> routed event raised on each
    /// control — including the Window itself — as it loads, and
    /// <c>RoutedEvent.AddClassHandler&lt;TTarget&gt;</c> matches the sender by <c>IsInstanceOfType</c>,
    /// so a handler registered for <see cref="Window"/> also fires for every Window subclass (e.g.
    /// Dock's <c>HostWindow</c>). This is the one global per-window hook Avalonia exposes —
    /// <c>Window.Opened</c> is a plain CLR event with no global equivalent — so it covers all windows
    /// from a single site instead of stamping each <c>ShowDialog</c> caller by hand.
    /// </summary>
    public static void EnsureGlobalWindowClassHook()
    {
        if (_globalWindowHookInstalled) return;

        Control.LoadedEvent.AddClassHandler<Window>((window, _) => Register(window));
        _globalWindowHookInstalled = true;
    }

    /// <summary>
    /// Stamps (or removes) the <c>highContrast</c> class and the IDE style's classes on a single
    /// <paramref name="window"/> to match the current <see cref="IsHighContrast"/> and
    /// <see cref="StyleManager.Current"/>. Invoked by the global Loaded hook (see <see cref="EnsureGlobalWindowClassHook"/>) for every window, and directly at the main
    /// window and Dock <c>HostWindow</c> creation sites so the class is already present before the
    /// window's first render.
    /// </summary>
    public static void Register(Window window)
    {
        if (window == null) return;
        ApplyHighContrastClass(window.Classes, IsHighContrast);
        StyleManager.ApplyStyleClasses(window.Classes, StyleManager.Current, IsHighContrast);
    }

    /// <summary>
    /// Pure add/remove decision for the <c>highContrast</c> class, factored onto an
    /// <see cref="IList{T}"/> so it is unit-testable without constructing a <see cref="Window"/> (the
    /// test suite has no Avalonia platform). Adds the class when <paramref name="highContrast"/> is
    /// true and it is absent; removes it otherwise. Idempotent in both directions.
    /// </summary>
    public static void ApplyHighContrastClass(IList<string> classes, bool highContrast)
    {
        if (classes == null) return;
        const string highContrastClass = "highContrast";
        if (highContrast)
        {
            if (!classes.Contains(highContrastClass))
                classes.Add(highContrastClass);
        }
        else
        {
            classes.Remove(highContrastClass);
        }
    }

    #endregion

    #region Private Implementation

    private static void ApplyVsCodeTheme(LoadedTheme theme, bool raiseEvent)
    {
        if (Application.Current == null) return;

        CurrentVsCodeTheme = theme;
        IsDark = theme.Type != ThemeType.Light;
        IsHighContrast = theme.Type == ThemeType.HighContrastDark || theme.Type == ThemeType.HighContrastLight;
        CurrentTheme = theme.Label;

        // An imported High Contrast theme keeps the plain variant and its own colours, without bevels.
        var skin = IsHighContrast ? IdeSkin.Modern : StyleManager.Current.Skin;
        Application.Current.RequestedThemeVariant = VariantFor(skin, IsDark, isHighContrast: false);
        SweepOpenWindows();
        ClearResourceOverrides(); // two imported themes in a row: the first one's extra keys must not survive
        ApplyResourceOverrides(theme);
        if (skin == IdeSkin.Bevel) ApplyDerivedBevel();

        var tokenColorMap = _themeLoader.ExtractTokenColorMap(theme);
        EditorTheme.ApplyCustomColors(theme.Colors, tokenColorMap, IsDark);

        if (raiseEvent)
        {
            ThemeChanged?.Invoke(null, IsDark);
        }
    }

    private static void ApplyResourceOverrides(LoadedTheme theme)
    {
        if (Application.Current == null) return;

        var ideResources = _themeLoader.MapToIdeResourceKeys(theme);
        foreach (var kvp in ideResources)
        {
            if (EditorTheme.TryParseVsCodeColor(kvp.Value, out var color))
                Application.Current.Resources[kvp.Key] = new SolidColorBrush(color);
        }

        var detailedResources = _themeLoader.MapToResourceKeys(theme);
        foreach (var kvp in detailedResources)
        {
            if (EditorTheme.TryParseVsCodeColor(kvp.Value, out var color))
                Application.Current.Resources[kvp.Key] = new SolidColorBrush(color);
        }
    }

    /// <summary>An imported theme names no bevel colours; without these it would keep classic charcoal's.</summary>
    private static void ApplyDerivedBevel()
    {
        var resources = Application.Current!.Resources;
        if (resources.TryGetValue("IdeMenuBg", out var menu) && menu is ISolidColorBrush face)
        {
            var caption = resources.TryGetValue("IdeSelectionBg", out var sel) && sel is ISolidColorBrush s ? s.Color : face.Color;
            foreach (var (key, value) in SkinPalette.Derive(face.Color, caption)) resources[key] = value;
            // The status bar is the face too, and orange while debugging. Its text is the theme's own when that can be
            // read on both.
            resources["IdeStatusBarBg"] = new SolidColorBrush(face.Color);
            var text = resources.TryGetValue("IdeFg", out var fg) && fg is ISolidColorBrush f ? f.Color : face.Color;
            var debug = Application.Current.TryGetResource("IdeStatusBarDebugBg", VariantFor(IdeSkin.Bevel, IsDark, false), out var bg)
                && bg is ISolidColorBrush d ? d.Color : face.Color;
            resources["IdeStatusBarFg"] = new SolidColorBrush(SkinPalette.ReadableOn(text, face.Color, debug));
        }
    }

    private static void ClearResourceOverrides()
    {
        if (Application.Current == null) return;

        var keysToRemove = new[]
        {
            "IdeBg", "IdeFg", "IdePanelBg", "IdeMenuBg", "IdeBorder", "IdeHoverBg",
            "IdeInputBg", "IdeInputBorder", "IdeSelectionBg", "IdeHeaderBg",
            "IdeThumbBg", "IdeThumbHover", "IdeContextBg", "IdeContextBorder",
            "IdeSecondaryBg", "IdeSecondaryFg", "IdeSecondaryBorder", "IdeSecondaryHover",
            "IdeListHover", "IdeListSelected", "IdeFooterBg", "IdeFooterBorder",
            "IdeStatusBarBg", "IdeStatusBarDebugBg", "IdeStatusBarFg",
            // Task 1.6 surface keys — kept in sync so imported VS Code themes can retint and
            // cleanly release editor/accent/muted/overlay/activity-bar/semantic surfaces.
            "IdeEditorBg", "IdeAccent", "IdeFgMuted", "IdeFgSubtle", "IdeOverlayBg",
            "IdeActivityBarBg", "IdeActivityBarFg", "IdeIconLine",
            "IdeWarningBg", "IdeWarningBorder", "IdeWarningFg",
            "IdeSuccessBg", "IdeSuccessBorder", "IdeSuccessFg",
            "IdeErrorBg", "IdeErrorBorder", "IdeErrorFg",
            "IdeDiffAddedBg", "IdeDiffRemovedBg",
            "IdeCodeKeyword", "IdeCodeFunction", "IdeCodeType", "IdeCodeVariable",
            "IdeCodeConstant", "IdeCodeString", "IdeCodeNumber", "IdeCodeComment"
        };

        foreach (var key in keysToRemove.Concat(SkinPalette.Keys))
        {
            Application.Current.Resources.Remove(key);
        }

        foreach (var resourceKey in VsCodeColorMapping.ColorKeyMap.Values)
        {
            Application.Current.Resources.Remove(resourceKey);
        }
    }

    /// <summary>
    /// Re-stamps the <c>highContrast</c> and IDE style classes across all currently open windows to match the
    /// active theme. Runs at theme-switch time (from <see cref="Apply"/>/<see cref="ApplyVsCodeTheme"/>) to
    /// update windows that are already open; windows opened later are handled by the global Loaded
    /// hook (see <see cref="EnsureGlobalWindowClassHook"/>). Removes the class when leaving High
    /// Contrast, so switching out is covered too.
    /// </summary>
    private static void SweepOpenWindows()
    {
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var window in desktop.Windows)
            {
                Register(window);
            }
        }
    }

    #endregion
}
