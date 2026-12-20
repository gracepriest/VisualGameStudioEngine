using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Abstractions.ViewModels;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Shell.ViewModels.Dialogs;

/// <summary>
/// Represents a single setting entry that can be searched and displayed in a flat list.
/// Supports User/Workspace scope display with badges and override indicators.
/// </summary>
public partial class SearchableSettingItem : ObservableObject,
    VisualGameStudio.Core.Abstractions.ViewModels.ITypedValueRow
{
    // ⛔ Every member the interface needs already existed here with the same name and a compatible
    // type — the interface was extracted FROM this class, not imposed on it. The two additions
    // below are the ones the designer's property grid needs and a setting never does.

    /// <summary>Settings rows are always editable; D9's frozen tier is a designer concept.</summary>
    public bool IsEditable => true;

    /// <summary>Never frozen, so never a reason.</summary>
    public string? FrozenReason => null;

    IReadOnlyList<string>? VisualGameStudio.Core.Abstractions.ViewModels.ITypedValueRow.Choices => Choices;

    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Category { get; init; } = "";
    public string PropertyName { get; init; } = "";
    public SettingControlKind ControlKind { get; init; }

    /// <summary>For FilePath settings (the six per-backend cpp.toolchain.* fields): which
    /// backend/slot the path validates against. Unused by other control kinds.</summary>
    public string BackendId { get; init; } = "";
    public ToolchainSlotKind Slot { get; init; }

    /// <summary>For ComboBox settings: the list of choices.</summary>
    public ObservableCollection<string>? Choices { get; init; }

    /// <summary>For NumericUpDown settings.</summary>
    public int Minimum { get; init; }
    public int Maximum { get; init; } = 100;
    public int Increment { get; init; } = 1;

    /// <summary>Back-reference to the owning ViewModel so bindings can read/write the actual property.</summary>
    public SettingsViewModel Owner { get; init; } = null!;

    /// <summary>The default value for this setting, used to detect modifications.</summary>
    public object DefaultValue { get; init; } = "";

    // Convenience booleans for AXAML IsVisible bindings
    public bool IsCheckBox => ControlKind == SettingControlKind.CheckBox;
    public bool IsNumericUpDown => ControlKind == SettingControlKind.NumericUpDown;
    public bool IsComboBox => ControlKind == SettingControlKind.ComboBox;
    public bool IsTextBox => ControlKind == SettingControlKind.TextBox;
    public bool IsColorPicker => ControlKind == SettingControlKind.ColorPicker;
    public bool IsFilePath => ControlKind == SettingControlKind.FilePath;

    public bool IsModified => ControlKind switch
    {
        SettingControlKind.CheckBox => BoolValue != (bool)DefaultValue,
        SettingControlKind.NumericUpDown => IntValue != (int)DefaultValue,
        SettingControlKind.ComboBox => !string.Equals(StringValue, (string)DefaultValue, StringComparison.Ordinal),
        SettingControlKind.TextBox => !string.Equals(StringValue, (string)DefaultValue, StringComparison.Ordinal),
        SettingControlKind.FilePath => !string.Equals(StringValue, (string)DefaultValue, StringComparison.Ordinal),
        _ => false
    };

    /// <summary>The scope where this setting is currently set (User, Workspace, or Default).</summary>
    [ObservableProperty]
    private string _scopeBadge = "";

    /// <summary>Whether this setting is overridden in workspace settings.</summary>
    [ObservableProperty]
    private bool _isOverriddenInWorkspace;

    /// <summary>Whether the setting is set in the current active scope.</summary>
    [ObservableProperty]
    private bool _isSetInCurrentScope;

    /// <summary>FilePath items only: the human-readable validation status ("" when empty/untouched).</summary>
    [ObservableProperty]
    private string _validationMessage = "";

    /// <summary>FilePath items only: a color string (hex) for <see cref="ValidationMessage"/>'s
    /// Foreground — bound directly in AXAML, same pattern as ProblemItemViewModel.SeverityColor.</summary>
    [ObservableProperty]
    private string _validationSeverity = "#808080";

    /// <summary>Guards the background --version enrichment (Task 11): cancelled and replaced on
    /// every re-edit so a stale probe can never overwrite a newer one's result.</summary>
    private CancellationTokenSource? _validationCts;

    // -- Proxy value properties so the flat list can bind without knowing the concrete property name --

    public bool BoolValue
    {
        get => Owner.GetBoolSetting(PropertyName);
        set { Owner.SetBoolSetting(PropertyName, value); OnPropertyChanged(); OnPropertyChanged(nameof(IsModified)); }
    }

    public int IntValue
    {
        get => Owner.GetIntSetting(PropertyName);
        set { Owner.SetIntSetting(PropertyName, value); OnPropertyChanged(); OnPropertyChanged(nameof(IsModified)); }
    }

    public string StringValue
    {
        get => Owner.GetStringSetting(PropertyName);
        set
        {
            Owner.SetStringSetting(PropertyName, value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsModified));
            if (IsFilePath) Revalidate(value);
        }
    }

    /// <summary>
    /// Instant existence-only validation (no <c>--version</c> spawn — matches build/probe), then a
    /// background enrichment pass that upgrades a recognized-but-unconfirmed Warning to Valid + the
    /// detected version. The prior background task is cancelled on every re-edit so a stale probe can
    /// never clobber a newer one's result. Never runs on the UI thread.
    ///
    /// <c>internal</c> (not <c>private</c>) so <see cref="SettingsViewModel"/> can also call this on
    /// dialog OPEN (spec §2): <c>LoadFromService</c> sets the six FilePath properties directly,
    /// bypassing <see cref="StringValue"/>'s setter — the only other caller of this method — so
    /// without this seam a previously-saved Invalid/Warning path would show blank/gray until the user
    /// re-touched the field. See <c>SettingsViewModel.RevalidateAllFilePathItems</c>.
    /// </summary>
    internal void Revalidate(string value)
    {
        _validationCts?.Cancel();

        var sync = ToolchainPathValidator.Validate(BackendId, Slot, value);
        ValidationMessage = sync.Message;
        ValidationSeverity = SeverityColorFor(sync.Status);

        if (sync.Status == ToolchainPathStatus.Empty) return;

        var cts = new CancellationTokenSource();
        _validationCts = cts;
        var token = cts.Token;

        Task.Run(() => ToolchainPathValidator.Validate(BackendId, Slot, value,
                versionProbe: ToolchainPathValidator.RealVersionProbe), token)
            .ContinueWith(t =>
            {
                if (token.IsCancellationRequested || t.IsCanceled || t.IsFaulted) return;
                var enriched = t.Result;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested) return;
                    ValidationMessage = enriched.Message;
                    ValidationSeverity = SeverityColorFor(enriched.Status);
                });
            }, TaskScheduler.Default);
    }

    private static string SeverityColorFor(ToolchainPathStatus status) => status switch
    {
        ToolchainPathStatus.Invalid => "#F14C4C",
        ToolchainPathStatus.Warning => "#CCA700",
        ToolchainPathStatus.Valid => "#89D185",
        _ => "#808080",
    };

    /// <summary>Browse for a compiler/debugger executable (FilePath items only). Resolves
    /// IDialogService via App.Services, matching the pattern already used elsewhere in this
    /// dialog (ConfirmResetAsync in SettingsDialog.axaml.cs / RefreshScopeBadges above).</summary>
    [RelayCommand]
    private async Task Browse()
    {
        if (App.Services?.GetService(typeof(IDialogService)) is not IDialogService dialogService) return;

        var result = await dialogService.ShowOpenFileDialogAsync(new FileDialogOptions
        {
            Title = Name,
            Filters = new List<FileDialogFilter>
            {
                new("Executable", "*.exe"),
                new("Batch", "*.bat"),
                new("All", "*"),
            }
        });

        if (!string.IsNullOrEmpty(result))
        {
            StringValue = result;
        }
    }

    /// <summary>Resets this setting to its default value.</summary>
    [RelayCommand]
    private void ResetToDefault()
    {
        switch (ControlKind)
        {
            case SettingControlKind.CheckBox:
                BoolValue = (bool)DefaultValue;
                break;
            case SettingControlKind.NumericUpDown:
                IntValue = (int)DefaultValue;
                break;
            case SettingControlKind.ComboBox:
            case SettingControlKind.TextBox:
            case SettingControlKind.FilePath:
                StringValue = (string)DefaultValue;
                break;
        }
    }

    /// <summary>Removes the workspace override for this setting, reverting to the user/default value.</summary>
    [RelayCommand]
    private void RemoveWorkspaceOverride()
    {
        Owner.RemoveWorkspaceOverride(Key);
        RefreshScopeBadges(
            App.Services?.GetService(typeof(ISettingsService)) as SettingsService,
            Owner.ActiveScope);
    }

    /// <summary>Updates scope badges from the settings service.</summary>
    public void RefreshScopeBadges(SettingsService? service, SettingsScope activeScope)
    {
        if (service == null) return;

        var scope = service.GetSettingScope(Key);
        ScopeBadge = scope switch
        {
            SettingsScope.Workspace => "Workspace",
            SettingsScope.User => "User",
            _ => ""
        };

        IsOverriddenInWorkspace = activeScope == SettingsScope.User && service.IsOverriddenInWorkspace(Key);
        IsSetInCurrentScope = service.IsModifiedInScope(Key, activeScope);
    }
}

public enum SettingControlKind
{
    CheckBox,
    NumericUpDown,
    ComboBox,
    TextBox,
    ColorPicker,
    FilePath
}

/// <summary>
/// Represents a category in the settings sidebar.
/// </summary>
public partial class SettingsCategoryItem : ObservableObject
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Icon { get; init; } = "";
    public int Order { get; init; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private int _settingsCount;

    [ObservableProperty]
    private int _modifiedCount;
}

public partial class SettingsViewModel : ViewModelBase
{
    private static readonly string LegacySettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VisualGameStudio",
        "settings.json");

    private SettingsService? _settingsService;

    // -- Cancel/X snapshot-revert (Task 0.4, decision D1a: live-apply + revert-on-cancel) --
    // Raw per-(key, scope) values captured when the dialog opened. A null value records "absent"
    // (the key had no override in that scope at open) as a distinct state, so Cancel/X can remove
    // an override that live-apply added rather than leaving a stale value behind. Changes are
    // reverted in the SAME scope they were made (User or Workspace).
    private readonly Dictionary<(string Key, SettingsScope Scope), object?> _openSnapshot = new();
    // Effective theme name at open; Cancel restores the service value then re-applies this visually.
    private string _openThemeName = "Dark";
    private IdeStyle _openStyle = StyleManager.Current;
    // Guards RevertToSnapshot so the Cancel-button path and the window-close (X / Esc) path — both
    // of which route through RevertToSnapshot — undo the changes exactly once.
    private bool _reverted;

    // Current active scope for editing
    [ObservableProperty]
    private SettingsScope _activeScope = SettingsScope.User;

    [ObservableProperty]
    private bool _isUserScopeActive = true;

    [ObservableProperty]
    private bool _isWorkspaceScopeActive;

    [ObservableProperty]
    private bool _isJsonEditorActive;

    [ObservableProperty]
    private bool _hasWorkspace;

    [ObservableProperty]
    private string _jsonEditorContent = "{\n}";

    [ObservableProperty]
    private ObservableCollection<string> _jsonValidationErrors = new();

    [ObservableProperty]
    private string _userSettingsPath = "";

    [ObservableProperty]
    private string _workspaceSettingsPath = "";

    // -- Sidebar Categories --
    [ObservableProperty]
    private ObservableCollection<SettingsCategoryItem> _categories = new();

    [ObservableProperty]
    private SettingsCategoryItem? _selectedCategory;

    [ObservableProperty]
    private ObservableCollection<SearchableSettingItem> _categorySettings = new();

    // Editor Settings (backed by ISettingsService for new settings, kept for legacy compat)
    [ObservableProperty]
    private string _fontFamily = "Cascadia Code";

    [ObservableProperty]
    private bool _fontLigatures;

    [ObservableProperty]
    private int _fontSize = 14;

    [ObservableProperty]
    private int _tabSize = 4;

    [ObservableProperty]
    private bool _convertTabsToSpaces = true;

    [ObservableProperty]
    private bool _showLineNumbers = true;

    [ObservableProperty]
    private bool _highlightCurrentLine = true;

    [ObservableProperty]
    private bool _showWhitespace;

    [ObservableProperty]
    private bool _wordWrap;

    [ObservableProperty]
    private bool _autoIndent = true;

    [ObservableProperty]
    private bool _bracketMatching = true;

    [ObservableProperty]
    private bool _autoCloseBrackets = true;

    [ObservableProperty]
    private bool _smoothScrolling = true;

    // Theme Settings
    [ObservableProperty]
    private string _selectedTheme = "Dark";

    [ObservableProperty]
    private ObservableCollection<string> _availableThemes = new(ThemeManager.AllThemeNames);

    [ObservableProperty]
    private string _selectedStyle = IdeStyle.Default.Id;

    [ObservableProperty]
    private ObservableCollection<string> _availableStyles = new(IdeStyle.All.Select(s => s.Id));

    // IntelliSense Settings
    [ObservableProperty]
    private bool _enableAutoComplete = true;

    [ObservableProperty]
    private bool _showQuickInfo = true;

    [ObservableProperty]
    private bool _showSignatureHelp = true;

    [ObservableProperty]
    private int _autoCompleteDelay = 200;

    // Build Settings
    [ObservableProperty]
    private bool _saveBeforeBuild = true;

    [ObservableProperty]
    private bool _showBuildOutput = true;

    [ObservableProperty]
    private string _defaultConfiguration = "Debug";

    [ObservableProperty]
    private ObservableCollection<string> _configurations = new() { "Debug", "Release" };

    // Format On Save
    [ObservableProperty]
    private bool _formatOnSave;

    // Trim Trailing Whitespace On Save
    [ObservableProperty]
    private bool _trimTrailingWhitespaceOnSave;

    // Render Whitespace
    [ObservableProperty]
    private string _renderWhitespace = "none";

    // D3: only "none"/"all" are supported by the editor (SetWhitespaceVisible is all-or-nothing).
    // "boundary"/"selection" stay in the schema but are dropped from the dialog to keep the UI
    // honest; ApplyEditorSettings still treats any non-"none" value as "all".
    [ObservableProperty]
    private ObservableCollection<string> _renderWhitespaceOptions = new() { "none", "all" };

    // Word Wrap mode
    [ObservableProperty]
    private string _wordWrapMode = "off";

    // D3: "wordWrapColumn" is unsupported (no column-based wrap surface); dropped from the dialog.
    [ObservableProperty]
    private ObservableCollection<string> _wordWrapModes = new() { "off", "on" };

    // Cursor Blinking
    [ObservableProperty]
    private string _cursorBlinking = "blink";

    [ObservableProperty]
    private ObservableCollection<string> _cursorBlinkingOptions = new() { "blink", "smooth", "phase", "expand", "solid" };

    // Auto Save
    [ObservableProperty]
    private string _autoSaveMode = "off";

    [ObservableProperty]
    private ObservableCollection<string> _autoSaveModes = new() { "off", "afterDelay", "onFocusChange", "onWindowChange" };

    [ObservableProperty]
    private int _autoSaveDelay = 1000;

    // Compiler Backend
    [ObservableProperty]
    private string _compilerBackend = "CSharp";

    [ObservableProperty]
    // ⚠ Must match SettingsService's enumVals for basiclang.compiler.backend — a value in one
    // list and not the other is either unselectable or accepted and then ignored.
    private ObservableCollection<string> _compilerBackends = new() { "CSharp", "MSIL", "LLVM", "CPP", "JavaScript" };

    // Keyboard Shortcuts
    [ObservableProperty]
    private ObservableCollection<KeyboardShortcut> _shortcuts = new();

    // Available Fonts - populated from system fonts at construction
    [ObservableProperty]
    private ObservableCollection<string> _availableFonts = new();

    // Search
    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private bool _isSearchActive;

    [ObservableProperty]
    private ObservableCollection<SearchableSettingItem> _filteredSettings = new();

    // -- Terminal Settings --
    [ObservableProperty]
    private string _terminalFontFamily = "";

    [ObservableProperty]
    private int _terminalFontSize = 14;

    [ObservableProperty]
    private string _terminalCursorStyle = "block";

    [ObservableProperty]
    private ObservableCollection<string> _terminalCursorStyles = new() { "block", "underline", "line" };

    [ObservableProperty]
    private string _terminalDefaultProfile = "";

    // -- Debug Settings --
    [ObservableProperty]
    private int _debugConsoleFontSize = 14;

    [ObservableProperty]
    private bool _debugAllowBreakpointsEverywhere;

    // -- Git Settings --
    [ObservableProperty]
    private bool _gitAutoFetch = true;

    [ObservableProperty]
    private int _gitAutoFetchInterval = 180;

    [ObservableProperty]
    private bool _gitConfirmSync = true;

    // -- Workbench Settings --
    // D3: workbench.iconTheme removed from the dialog — the IDE has no file-icon-theme rendering
    // surface (the old picker wrote nothing). The key remains in the schema for a future feature.
    [ObservableProperty]
    private string _startupEditor = "welcomePage";

    [ObservableProperty]
    private ObservableCollection<string> _startupEditors = new() { "welcomePage", "none", "newUntitledFile", "newProjectDialog" };

    /// <summary><c>workbench.keymap</c>: which keys the IDE answers to (plan Task 6.3).</summary>
    [ObservableProperty]
    private string _keymap = "vscode";

    [ObservableProperty]
    private ObservableCollection<string> _keymaps = new() { "vscode", "original" };

    [ObservableProperty]
    private string _sideBarLocation = "left";

    [ObservableProperty]
    private ObservableCollection<string> _sideBarLocations = new() { "left", "right" };

    // -- BasicLang Settings --
    [ObservableProperty]
    private string _lspServerPath = "";

    [ObservableProperty]
    private bool _lspAutoStart = true;

    // -- C++ Settings --
    [ObservableProperty]
    private string _clangdPath = "";

    // -- C++ per-backend toolchain overrides (Task 11) --
    [ObservableProperty]
    private string _llvmCompilerPath = "";

    [ObservableProperty]
    private string _llvmDebuggerPath = "";

    [ObservableProperty]
    private string _gccCompilerPath = "";

    [ObservableProperty]
    private string _gccDebuggerPath = "";

    [ObservableProperty]
    private string _msvcCompilerPath = "";

    [ObservableProperty]
    private string _msvcDebuggerPath = "";

    // -- Minimap Settings --
    [ObservableProperty]
    private bool _minimapEnabled = true;

    [ObservableProperty]
    private string _minimapSide = "right";

    [ObservableProperty]
    private ObservableCollection<string> _minimapSides = new() { "left", "right" };

    // -- Sticky Scroll --
    [ObservableProperty]
    private bool _stickyScrollEnabled = true;

    /// <summary>All searchable settings (built once).</summary>
    private List<SearchableSettingItem> _allSettings = new();

    /// <summary>
    /// The exact set of settings keys the dialog manages — i.e. every key that drives a control the
    /// user can edit in Tools → Settings (the inventory built by <see cref="BuildSearchableSettings"/>).
    /// Exposed so the Phase 3 settings-consumer contract test can enumerate the dialog inventory the
    /// same way the dialog does and assert each key names a real consumer. This is the single source
    /// of truth for "a setting the dialog exposes"; adding a <c>MakeBool/MakeCombo/...</c> entry above
    /// automatically enrolls the new key in the contract test.
    /// </summary>
    public IReadOnlyList<string> DialogSettingKeys => _allSettings.Select(s => s.Key).ToList();

    public Action? CloseDialog { get; set; }
    public bool DialogResult { get; private set; }

    /// <summary>
    /// Confirmation gate for Reset All (Task 0.5): (title, message) =&gt; confirmed. The dialog
    /// code-behind wires this to a real Yes/No dialog; tests set a stub. When null (unwired),
    /// Reset All fails safe and does nothing, so a reset can never fire without an explicit
    /// user confirmation.
    /// </summary>
    public Func<string, string, Task<bool>>? ConfirmResetInteraction { get; set; }

    /// <summary>
    /// The retired legacy <c>%APPDATA%\VisualGameStudio\settings.json</c> file that a USER-scope
    /// Reset All deletes, so the one-time migration shim cannot resurrect pre-reset values on the
    /// next launch. Overridable so reset tests point it at a temp file instead of the real store;
    /// production leaves it at <see cref="LegacySettingsPath"/>.
    /// </summary>
    public string LegacyResetPath { get; set; } = LegacySettingsPath;

    public static event EventHandler? SettingsChanged;

    public SettingsViewModel()
    {
        // Try to resolve SettingsService from DI
        try
        {
            _settingsService = App.Services?.GetService(typeof(ISettingsService)) as SettingsService;
        }
        catch { }

        PopulateAvailableFonts();
        InitializeShortcuts();
        LoadSettings();
        BuildSearchableSettings();
        // Defensive: if _settingsService was already resolved above, LoadSettings() (via
        // LoadFromService) ran BEFORE _allSettings existed, so the tail-of-LoadFromService
        // revalidation below was a no-op for this construction. Revalidate now that the items exist.
        RevalidateAllFilePathItems();
        BuildCategories();
        UpdateScopePaths();

        // Subscribe to settings file changes for live sync
        if (_settingsService != null)
        {
            _settingsService.SettingsChanged += OnExternalSettingsChanged;
        }

        // Capture the opening state so Cancel/X can revert every live-applied change (Task 0.4).
        SnapshotForRevert();
    }

    /// <summary>
    /// Constructor for injection.
    /// </summary>
    public SettingsViewModel(SettingsService settingsService) : this()
    {
        _settingsService = settingsService;
        LoadFromService();
        UpdateScopePaths();
        // Re-snapshot against the injected service (this() snapshotted against the DI/absent one).
        SnapshotForRevert();
    }

    /// <summary>
    /// Spec §2: validation must reflect the CURRENT value on dialog OPEN, not only on edit. The six
    /// cpp.toolchain.* FilePath properties are set directly by <see cref="LoadFromService"/> (and, at
    /// construction, potentially by the legacy load path in <see cref="LoadSettings"/>), bypassing
    /// <see cref="SearchableSettingItem.StringValue"/>'s setter — the only other trigger for
    /// <see cref="SearchableSettingItem.Revalidate"/> — so without this, a previously-saved
    /// Invalid/Warning path would show blank/gray until the user re-touched the field.
    ///
    /// Sync existence-only per item (same as StringValue's edit-time sync pass); each call also opts
    /// into that item's normal background --version enrichment (off the UI thread, CTS-debounced) —
    /// this deliberately does not add a SEPARATE synchronous version-probe path, just reuses the
    /// existing one. No-ops harmlessly if _allSettings isn't built yet (see call sites).
    /// </summary>
    private void RevalidateAllFilePathItems()
    {
        foreach (var item in _allSettings)
        {
            if (item.IsFilePath) item.Revalidate(item.StringValue);
        }
    }

    private void OnExternalSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        // Reload settings when file changes externally
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                LoadFromService();
                RefreshAllScopeBadges();
                RefreshCategoryModifiedCounts();
                // Refresh the current category view
                if (SelectedCategory != null)
                {
                    UpdateCategorySettings(SelectedCategory.Id);
                }
                // Update JSON editor if active
                if (IsJsonEditorActive)
                {
                    LoadJsonEditorContent();
                }
            });
        }
        catch { }
    }

    private void UpdateScopePaths()
    {
        if (_settingsService != null)
        {
            UserSettingsPath = _settingsService.UserSettingsPath;
            WorkspaceSettingsPath = _settingsService.WorkspaceSettingsPath ?? "";
            HasWorkspace = _settingsService.HasWorkspace;
        }
    }

    /// <summary>
    /// Populates the AvailableFonts collection from system-installed font families.
    /// </summary>
    private void PopulateAvailableFonts()
    {
        var priorityFonts = new[]
        {
            "Cascadia Code", "Cascadia Mono",
            "Consolas",
            "Fira Code",
            "JetBrains Mono",
            "Source Code Pro",
            "Hack",
            "Inconsolata",
            "IBM Plex Mono",
            "Ubuntu Mono",
            "Roboto Mono",
            "SF Mono",
            "Monaco",
            "Menlo",
            "DejaVu Sans Mono",
            "Courier New"
        };

        var systemFontNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var fontManager = FontManager.Current;
            foreach (var family in fontManager.SystemFonts)
            {
                systemFontNames.Add(family.Name);
            }
        }
        catch { }

        AvailableFonts.Clear();

        foreach (var font in priorityFonts)
        {
            if (systemFontNames.Contains(font))
            {
                AvailableFonts.Add(font);
                systemFontNames.Remove(font);
            }
        }

        foreach (var font in systemFontNames.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            AvailableFonts.Add(font);
        }

        if (AvailableFonts.Count == 0)
        {
            foreach (var font in priorityFonts)
                AvailableFonts.Add(font);
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        IsSearchActive = !string.IsNullOrWhiteSpace(value);
        ApplySearchFilter(value);
    }

    /// <summary>
    /// The search-results list must hide when the JSON editor is open, otherwise both render into
    /// the same content panel and overlap. Avalonia bindings can't AND two flags inline, so the
    /// dialog binds this composite instead of raw <see cref="IsSearchActive"/>.
    /// </summary>
    public bool IsSearchResultsVisible => IsSearchActive && !IsJsonEditorActive;

    partial void OnIsSearchActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSearchResultsVisible));
    }

    partial void OnIsJsonEditorActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSearchResultsVisible));

        // Any path that opens the JSON view (the toolbar button, the command-palette entry that
        // sets this directly, or the toggle command) loads the current raw JSON here, so callers
        // don't each have to remember to.
        if (value)
        {
            LoadJsonEditorContent();
        }
    }

    partial void OnSelectedCategoryChanged(SettingsCategoryItem? value)
    {
        if (value != null)
        {
            // Deselect others
            foreach (var cat in Categories)
                cat.IsSelected = cat == value;
            UpdateCategorySettings(value.Id);
        }
    }

    partial void OnActiveScopeChanged(SettingsScope value)
    {
        IsUserScopeActive = value == SettingsScope.User;
        IsWorkspaceScopeActive = value == SettingsScope.Workspace;

        // Reload settings for the new scope
        LoadFromService();
        RefreshAllScopeBadges();
        RefreshCategoryModifiedCounts();

        // LoadFromService updates the VM's backing properties, but the SearchableSettingItem value
        // proxies don't raise PropertyChanged when those change under them — so the already-realized
        // controls keep showing the PREVIOUS scope's values while writes now target the new scope.
        // Rebuild the category list AND the search results so their item containers re-read the
        // now-current values (same refresh the external-change handler does).
        if (SelectedCategory != null)
        {
            UpdateCategorySettings(SelectedCategory.Id);
        }
        ApplySearchFilter(SearchText);

        // Update JSON editor if active
        if (IsJsonEditorActive)
        {
            LoadJsonEditorContent();
        }
    }

    [RelayCommand]
    private void SwitchToUserScope()
    {
        ActiveScope = SettingsScope.User;
    }

    [RelayCommand]
    private void SwitchToWorkspaceScope()
    {
        if (HasWorkspace)
            ActiveScope = SettingsScope.Workspace;
    }

    [RelayCommand]
    private void ToggleJsonEditor()
    {
        // OnIsJsonEditorActiveChanged loads the JSON content when this flips true.
        IsJsonEditorActive = !IsJsonEditorActive;
    }

    [RelayCommand]
    private void OpenSettingsJson()
    {
        // Opens settings.json in the editor by activating JSON view
        // (OnIsJsonEditorActiveChanged loads the content).
        IsJsonEditorActive = true;
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = "";
    }

    [RelayCommand]
    private void ShowModifiedOnly()
    {
        SearchText = "@modified";
    }

    [RelayCommand]
    private async Task SaveJsonEditorAsync()
    {
        if (_settingsService == null) return;

        JsonValidationErrors.Clear();

        // Await the save and honour its result: malformed JSON used to be swallowed while the UI
        // implied success. On a parse failure, surface the error(s) and leave the store/theme alone.
        var result = await _settingsService.SetRawJsonAsync(JsonEditorContent, ActiveScope);
        if (!result.Success)
        {
            foreach (var error in result.Errors)
            {
                JsonValidationErrors.Add(error);
            }
            return;
        }

        LoadFromService();
        RefreshAllScopeBadges();
        RefreshCategoryModifiedCounts();

        // A raw-JSON edit can change workbench.colorTheme. Only the combo's SetStringSetting path
        // applied the theme live before; route JSON edits through ThemeManager too so the theme
        // switches the moment the user saves the JSON (not on next launch). Apply only after a
        // successful save (added in 2.7, preserved here).
        var newTheme = _settingsService.Get<string>("workbench.colorTheme", "Dark", SettingsScope.Effective);
        if (!string.Equals(newTheme, ThemeManager.CurrentTheme, StringComparison.Ordinal))
        {
            ThemeManager.Apply(newTheme);
        }
        ApplySavedStyle();
    }

    [RelayCommand]
    private void ValidateJsonEditor()
    {
        JsonValidationErrors.Clear();
        if (_settingsService == null) return;

        try
        {
            // Try to parse
            var stripped = StripJsonComments(JsonEditorContent);
            JsonSerializer.Deserialize<Dictionary<string, object>>(stripped);

            // Check for unknown keys
            var unknownKeys = _settingsService.ValidateJson(JsonEditorContent);
            foreach (var key in unknownKeys)
            {
                JsonValidationErrors.Add($"Unknown setting: \"{key}\"");
            }

            if (JsonValidationErrors.Count == 0)
            {
                JsonValidationErrors.Add("No issues found.");
            }
        }
        catch (JsonException ex)
        {
            JsonValidationErrors.Add($"JSON parse error: {ex.Message}");
        }
    }

    [RelayCommand]
    private void SelectCategory(string categoryId)
    {
        var cat = Categories.FirstOrDefault(c => c.Id == categoryId);
        if (cat != null)
            SelectedCategory = cat;
    }

    private void LoadJsonEditorContent()
    {
        if (_settingsService != null)
        {
            // Live-applied edits ride a 500ms debounce before they hit disk, and GetRawJson reads
            // the file — so flush first or the JSON editor shows text that lags the UI controls by
            // up to half a second (e.g. a font size you just changed still reads the old value).
            _settingsService.FlushPendingSaves();
            JsonEditorContent = _settingsService.GetRawJson(ActiveScope);
        }
    }

    private static string StripJsonComments(string json)
    {
        var result = new System.Text.StringBuilder();
        bool inString = false;
        bool escaped = false;

        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];

            if (escaped) { result.Append(c); escaped = false; continue; }
            if (c == '\\' && inString) { result.Append(c); escaped = true; continue; }
            if (c == '"' && !escaped) { inString = !inString; result.Append(c); continue; }

            if (!inString)
            {
                if (c == '/' && i + 1 < json.Length && json[i + 1] == '/')
                {
                    while (i < json.Length && json[i] != '\n') i++;
                    if (i < json.Length) result.Append('\n');
                    continue;
                }
                if (c == '/' && i + 1 < json.Length && json[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < json.Length && !(json[i] == '*' && json[i + 1] == '/')) i++;
                    i += 1;
                    continue;
                }
            }
            result.Append(c);
        }

        return System.Text.RegularExpressions.Regex.Replace(result.ToString(), @",\s*([\}\]])", "$1");
    }

    private void ApplySearchFilter(string query)
    {
        FilteredSettings.Clear();

        if (string.IsNullOrWhiteSpace(query))
            return;

        bool filterModifiedOnly = false;
        var cleanQuery = query;
        if (query.Contains("@modified", StringComparison.OrdinalIgnoreCase))
        {
            filterModifiedOnly = true;
            cleanQuery = query.Replace("@modified", "", StringComparison.OrdinalIgnoreCase).Trim();
        }

        var terms = cleanQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var item in _allSettings)
        {
            if (filterModifiedOnly && !item.IsModified)
                continue;

            bool matches = true;
            foreach (var term in terms)
            {
                if (!item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !item.Description.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !item.Category.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !item.Key.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }
            }
            if (matches)
                FilteredSettings.Add(item);
        }
    }

    private void UpdateCategorySettings(string categoryId)
    {
        CategorySettings.Clear();

        // Map category ID to category display name
        var catName = categoryId switch
        {
            "editor" => "Editor",
            "workbench" => "Workbench",
            "terminal" => "Terminal",
            "debug" => "Debug",
            "git" => "Git",
            "basiclang" => "BasicLang",
            "cpp" => "C++",
            "intellisense" => "IntelliSense",
            "build" => "Build",
            "files" => "Files",
            "keyboard" => "Keyboard",
            _ => categoryId
        };

        foreach (var item in _allSettings)
        {
            if (item.Category.Equals(catName, StringComparison.OrdinalIgnoreCase))
                CategorySettings.Add(item);
        }
    }

    private void BuildCategories()
    {
        Categories = new ObservableCollection<SettingsCategoryItem>
        {
            new() { Id = "editor", Name = "Editor", Icon = "\u270E", Order = 1 },
            new() { Id = "workbench", Name = "Workbench", Icon = "\u2699", Order = 2 },
            new() { Id = "terminal", Name = "Terminal", Icon = "\u2588", Order = 3 },
            // Debug category dropped: its only two settings were removed as persists-but-dead (D3).
            // The "debug" => "Debug" arms in the category-name maps below are harmless no-ops now and
            // are kept so a future real Debug setting can re-enable the category with one line here.
            new() { Id = "git", Name = "Git", Icon = "\u2387", Order = 5 },
            new() { Id = "basiclang", Name = "BasicLang", Icon = "\u2663", Order = 6 },
            new() { Id = "cpp", Name = "C++", Icon = "\u29c9", Order = 7 },
            new() { Id = "intellisense", Name = "IntelliSense", Icon = "\u2726", Order = 8 },
            new() { Id = "build", Name = "Build", Icon = "\u2692", Order = 9 },
            new() { Id = "files", Name = "Files", Icon = "\u2630", Order = 10 },
            new() { Id = "keyboard", Name = "Keyboard", Icon = "\u2328", Order = 11 },
        };

        RefreshCategoryModifiedCounts();

        // Select first category by default
        if (Categories.Count > 0)
        {
            SelectedCategory = Categories[0];
        }
    }

    private void RefreshCategoryModifiedCounts()
    {
        foreach (var cat in Categories)
        {
            var catName = cat.Id switch
            {
                "editor" => "Editor",
                "workbench" => "Workbench",
                "terminal" => "Terminal",
                "debug" => "Debug",
                "git" => "Git",
                "basiclang" => "BasicLang",
                "cpp" => "C++",
                "intellisense" => "IntelliSense",
                "build" => "Build",
                "files" => "Files",
                "keyboard" => "Keyboard",
                _ => cat.Id
            };

            var catSettings = _allSettings.Where(s => s.Category.Equals(catName, StringComparison.OrdinalIgnoreCase)).ToList();
            cat.SettingsCount = catSettings.Count;
            cat.ModifiedCount = catSettings.Count(s => s.IsModified);
        }
    }

    private void BuildSearchableSettings()
    {
        _allSettings = new List<SearchableSettingItem>
        {
            // ===== Editor =====
            // Font
            MakeCombo("editor.fontFamily", "Font Family", "Font family used in the code editor.", "Editor", nameof(FontFamily), AvailableFonts, "Cascadia Code"),
            MakeNumeric("editor.fontSize", "Font Size", "Font size for the code editor (in points).", "Editor", nameof(FontSize), 8, 72, defaultValue: 14),
            MakeBool("editor.fontLigatures", "Font Ligatures", "Enable font ligatures for supported fonts (e.g. Cascadia Code, Fira Code, JetBrains Mono).", "Editor", nameof(FontLigatures), false),

            // Tabs
            MakeNumeric("editor.tabSize", "Tab Size", "Number of spaces per tab stop.", "Editor", nameof(TabSize), 1, 16, defaultValue: 4),
            MakeBool("editor.insertSpaces", "Convert Tabs to Spaces", "Insert spaces instead of tab characters when pressing Tab.", "Editor", nameof(ConvertTabsToSpaces), true),

            // Display
            MakeBool("editor.lineNumbers", "Show Line Numbers", "Display line numbers in the editor gutter.", "Editor", nameof(ShowLineNumbers), true),
            MakeBool("editor.highlightCurrentLine", "Highlight Current Line", "Highlight the line where the cursor is located.", "Editor", nameof(HighlightCurrentLine), true),
            MakeCombo("editor.renderWhitespace", "Render Whitespace", "Controls rendering of whitespace characters.", "Editor", nameof(RenderWhitespace), RenderWhitespaceOptions, "none"),
            MakeCombo("editor.wordWrap", "Word Wrap", "Controls how lines should wrap.", "Editor", nameof(WordWrapMode), WordWrapModes, "off"),
            MakeBool("editor.minimap.enabled", "Minimap", "Controls whether the minimap is shown.", "Editor", nameof(MinimapEnabled), true),
            // D3: editor.minimap.side removed from the dialog — the minimap renderer has no
            // configurable side yet (always right). Key stays in the schema for a future feature.
            MakeBool("editor.stickyScroll.enabled", "Sticky Scroll", "Pin enclosing scope headers at the top of the editor.", "Editor", nameof(StickyScrollEnabled), true),

            // Behavior
            // D3: editor.autoIndent removed from the dialog — the editor always installs
            // BasicLangIndentationStrategy (CodeEditorControl); nothing reads this key to toggle it,
            // so the checkbox was placebo. Key stays in the schema for a future feature.
            MakeBool("editor.bracketPairColorization", "Bracket Pair Colorization", "Colorize matching brackets for easier code navigation.", "Editor", nameof(BracketMatching), true),
            MakeBool("editor.autoClosingBrackets", "Auto Close Brackets", "Automatically insert closing brackets, quotes, and parentheses.", "Editor", nameof(AutoCloseBrackets), true),
            MakeBool("editor.smoothScrolling", "Smooth Scrolling", "Animate scrolling for a smoother visual experience.", "Editor", nameof(SmoothScrolling), true),
            MakeBool("editor.formatOnSave", "Format On Save", "Format a file on save.", "Editor", nameof(FormatOnSave), false),
            MakeBool("editor.trimTrailingWhitespaceOnSave", "Trim Trailing Whitespace", "Remove trailing whitespace when saving a file.", "Editor", nameof(TrimTrailingWhitespaceOnSave), false),
            // D3: editor.cursorBlinking removed from the dialog — no cursor-blink rendering surface
            // exists yet. The key remains in the schema so a future feature can adopt it.

            // ===== Workbench =====
            MakeCombo("workbench.colorTheme", "Color Theme", "Overall color theme for the IDE.", "Workbench", nameof(SelectedTheme), AvailableThemes, "Dark"),
            MakeCombo(StyleManager.SettingKey, "IDE Style", "How the IDE looks. The color theme is a separate setting.", "Workbench", nameof(SelectedStyle), AvailableStyles, IdeStyle.Default.Id),
            MakeCombo(VisualGameStudio.Shell.Services.Keymaps.SettingKey, "Keyboard Shortcuts", "Which keys the IDE answers to: vscode (VS Code's keys) or original (the keys this IDE had before). Applies at once.", "Workbench", nameof(Keymap), Keymaps, "vscode"),
            // D3: workbench.iconTheme intentionally omitted — no file-icon-theme feature exists yet.
            MakeCombo("workbench.startupEditor", "Startup Editor", "Controls which editor is shown at startup when no project session is restored.", "Workbench", nameof(StartupEditor), StartupEditors, "welcomePage"),
            MakeCombo("workbench.sideBar.location", "Side Bar Location", "Controls the location of the sidebar. Takes effect after restart. A project with a saved layout keeps its captured side until you run View → Reset Layout (the restored layout wins over this setting).", "Workbench", nameof(SideBarLocation), SideBarLocations, "left"),

            // ===== Terminal =====
            MakeText("terminal.integrated.fontFamily", "Font Family", "Controls the font family of the terminal. Leave empty to use editor font.", "Terminal", nameof(TerminalFontFamily), ""),
            MakeNumeric("terminal.integrated.fontSize", "Font Size", "Controls the font size in the terminal (in pixels).", "Terminal", nameof(TerminalFontSize), 6, 72, defaultValue: 14),
            // D3: terminal.integrated.cursorStyle removed from the dialog — no terminal cursor-rendering
            // surface exists (the terminal is a SelectableTextBlock, not a real cursor grid). The key
            // remains in the schema so a future real-terminal renderer can adopt it.
            MakeText("terminal.integrated.defaultProfile", "Default Profile", "The default terminal shell profile.", "Terminal", nameof(TerminalDefaultProfile), ""),

            // ===== Debug =====
            // D3: debug.console.fontSize + debug.allowBreakpointsEverywhere removed from the dialog —
            // no debug-console font pipeline and no breakpoint-everywhere gate consume them, so both
            // were persists-but-dead. Keys stay in the schema for a future feature. With no live Debug
            // settings, the Debug category is dropped from the sidebar (see BuildCategories).

            // ===== Git =====
            MakeBool("git.autoFetch", "Auto Fetch", "Periodically fetch from remotes to keep the local repo up to date.", "Git", nameof(GitAutoFetch), true),
            MakeNumeric("git.autoFetchInterval", "Auto Fetch Interval", "Interval in seconds between automatic fetches.", "Git", nameof(GitAutoFetchInterval), 60, 3600, 30, defaultValue: 180),
            MakeBool("git.confirmSync", "Confirm Sync", "Ask for confirmation before synchronizing (push/pull).", "Git", nameof(GitConfirmSync), true),

            // ===== BasicLang =====
            MakeCombo("basiclang.compiler.backend", "Compiler Backend", "The default compilation backend for BasicLang projects.", "BasicLang", nameof(CompilerBackend), CompilerBackends, "CSharp"),
            MakeText("basiclang.lsp.path", "LSP Server Path", "Path to the BasicLang LSP server executable. Leave empty for auto-detection.", "BasicLang", nameof(LspServerPath), ""),
            MakeBool("basiclang.lsp.autoStart", "Auto Start LSP", "Automatically start the LSP server when a BasicLang file is opened.", "BasicLang", nameof(LspAutoStart), true),

            // ===== C++ =====
            MakeText(LanguageServerDescriptor.ClangdSettingsKey, "clangd Path", "Path to the clangd executable, used for C++ IntelliSense. Leave empty to search PATH.", "C++", nameof(ClangdPath), ""),

            // Per-backend compiler/debugger overrides (Task 11). Always User-scoped (see
            // AutoSaveSettingToService / LoadFromService) regardless of the dialog's active scope.
            MakeFilePath(CppToolchainOverrides.CompilerKey("llvm"), "LLVM Compiler Path",
                "Path to clang++.exe. Blank = auto-detect on PATH.", "C++", nameof(LlvmCompilerPath),
                "llvm", ToolchainSlotKind.Compiler),
            MakeFilePath(CppToolchainOverrides.DebuggerKey("llvm"), "LLVM Debugger Path",
                "Path to a DAP adapter (lldb-dap.exe). Blank = default lldb-dap locator.", "C++", nameof(LlvmDebuggerPath),
                "llvm", ToolchainSlotKind.Debugger),
            MakeFilePath(CppToolchainOverrides.CompilerKey("gcc"), "GCC Compiler Path",
                "Path to g++.exe. Blank = auto-detect on PATH.", "C++", nameof(GccCompilerPath),
                "gcc", ToolchainSlotKind.Compiler),
            MakeFilePath(CppToolchainOverrides.DebuggerKey("gcc"), "GCC Debugger Path",
                "Path to a DAP adapter (lldb-dap.exe). Blank = default lldb-dap locator.", "C++", nameof(GccDebuggerPath),
                "gcc", ToolchainSlotKind.Debugger),
            MakeFilePath(CppToolchainOverrides.CompilerKey("msvc"), "MSVC Compiler Path",
                "Path to vcvars64.bat or a Visual Studio install directory. Blank = auto-detect via vswhere.", "C++", nameof(MsvcCompilerPath),
                "msvc", ToolchainSlotKind.Compiler),
            MakeFilePath(CppToolchainOverrides.DebuggerKey("msvc"), "MSVC Debugger Path",
                "Path to a DAP adapter. Note: lldb-dap can't read MSVC PDB — breakpoints may not bind.", "C++", nameof(MsvcDebuggerPath),
                "msvc", ToolchainSlotKind.Debugger),

            // ===== IntelliSense =====
            MakeBool("intellisense.autoComplete", "Enable Auto Complete", "Show completion suggestions as you type.", "IntelliSense", nameof(EnableAutoComplete), true),
            MakeBool("intellisense.quickInfo", "Show Quick Info", "Display type and documentation info on hover.", "IntelliSense", nameof(ShowQuickInfo), true),
            MakeBool("intellisense.signatureHelp", "Show Signature Help", "Show parameter info when typing function arguments.", "IntelliSense", nameof(ShowSignatureHelp), true),
            MakeNumeric("intellisense.delay", "Auto Complete Delay", "Delay in milliseconds before showing completions.", "IntelliSense", nameof(AutoCompleteDelay), 0, 2000, 50, defaultValue: 200),

            // ===== Build =====
            MakeBool("build.saveBeforeBuild", "Save Before Build", "Automatically save all open files before building.", "Build", nameof(SaveBeforeBuild), true),
            MakeBool("build.showOutput", "Show Build Output", "Show the build output panel when a build starts.", "Build", nameof(ShowBuildOutput), true),
            MakeCombo("build.defaultConfiguration", "Default Configuration", "Default build configuration for new projects.", "Build", nameof(DefaultConfiguration), Configurations, "Debug"),

            // ===== Files =====
            MakeCombo("files.autoSave", "Auto Save", "Controls auto save of editors.", "Files", nameof(AutoSaveMode), AutoSaveModes, "off"),
            MakeNumeric("files.autoSaveDelay", "Auto Save Delay", "Delay in milliseconds after the last change before a dirty editor is auto saved. Only applies when Auto Save is set to afterDelay.", "Files", nameof(AutoSaveDelay), 100, 60000, 100, defaultValue: 1000),
        };
    }

    private SearchableSettingItem MakeBool(string key, string name, string desc, string category, string prop, bool defaultValue = true) =>
        new() { Key = key, Name = name, Description = desc, Category = category, PropertyName = prop, ControlKind = SettingControlKind.CheckBox, Owner = this, DefaultValue = defaultValue };

    private SearchableSettingItem MakeNumeric(string key, string name, string desc, string category, string prop, int min, int max, int inc = 1, int defaultValue = 0) =>
        new() { Key = key, Name = name, Description = desc, Category = category, PropertyName = prop, ControlKind = SettingControlKind.NumericUpDown, Minimum = min, Maximum = max, Increment = inc, Owner = this, DefaultValue = defaultValue };

    private SearchableSettingItem MakeCombo(string key, string name, string desc, string category, string prop, ObservableCollection<string> choices, string defaultValue = "") =>
        new() { Key = key, Name = name, Description = desc, Category = category, PropertyName = prop, ControlKind = SettingControlKind.ComboBox, Choices = choices, Owner = this, DefaultValue = defaultValue };

    private SearchableSettingItem MakeText(string key, string name, string desc, string category, string prop, string defaultValue = "") =>
        new() { Key = key, Name = name, Description = desc, Category = category, PropertyName = prop, ControlKind = SettingControlKind.TextBox, Owner = this, DefaultValue = defaultValue };

    private SearchableSettingItem MakeFilePath(string key, string name, string desc, string category, string prop,
        string backendId, ToolchainSlotKind slot, string defaultValue = "") =>
        new() { Key = key, Name = name, Description = desc, Category = category, PropertyName = prop, ControlKind = SettingControlKind.FilePath, Owner = this, DefaultValue = defaultValue, BackendId = backendId, Slot = slot };

    private void RefreshAllScopeBadges()
    {
        foreach (var item in _allSettings)
        {
            item.RefreshScopeBadges(_settingsService, ActiveScope);
        }
    }

    /// <summary>
    /// Removes a workspace override for the given setting key, reverting to user/default value.
    /// </summary>
    internal void RemoveWorkspaceOverride(string key)
    {
        if (_settingsService == null) return;

        _settingsService.Remove(key, SettingsScope.Workspace);

        // Reload the effective value for this setting
        LoadFromService();
        RefreshAllScopeBadges();
        RefreshCategoryModifiedCounts();
    }

    // -- Reflection-free property accessors for SearchableSettingItem proxies --

    internal bool GetBoolSetting(string prop) => prop switch
    {
        nameof(FontLigatures) => FontLigatures,
        nameof(ConvertTabsToSpaces) => ConvertTabsToSpaces,
        nameof(ShowLineNumbers) => ShowLineNumbers,
        nameof(HighlightCurrentLine) => HighlightCurrentLine,
        nameof(ShowWhitespace) => ShowWhitespace,
        nameof(WordWrap) => WordWrap,
        nameof(AutoIndent) => AutoIndent,
        nameof(BracketMatching) => BracketMatching,
        nameof(AutoCloseBrackets) => AutoCloseBrackets,
        nameof(SmoothScrolling) => SmoothScrolling,
        nameof(EnableAutoComplete) => EnableAutoComplete,
        nameof(ShowQuickInfo) => ShowQuickInfo,
        nameof(ShowSignatureHelp) => ShowSignatureHelp,
        nameof(SaveBeforeBuild) => SaveBeforeBuild,
        nameof(ShowBuildOutput) => ShowBuildOutput,
        nameof(FormatOnSave) => FormatOnSave,
        nameof(TrimTrailingWhitespaceOnSave) => TrimTrailingWhitespaceOnSave,
        nameof(GitAutoFetch) => GitAutoFetch,
        nameof(GitConfirmSync) => GitConfirmSync,
        nameof(DebugAllowBreakpointsEverywhere) => DebugAllowBreakpointsEverywhere,
        nameof(LspAutoStart) => LspAutoStart,
        nameof(MinimapEnabled) => MinimapEnabled,
        nameof(StickyScrollEnabled) => StickyScrollEnabled,
        _ => false
    };

    internal void SetBoolSetting(string prop, bool value)
    {
        switch (prop)
        {
            case nameof(FontLigatures): FontLigatures = value; break;
            case nameof(ConvertTabsToSpaces): ConvertTabsToSpaces = value; break;
            case nameof(ShowLineNumbers): ShowLineNumbers = value; break;
            case nameof(HighlightCurrentLine): HighlightCurrentLine = value; break;
            case nameof(ShowWhitespace): ShowWhitespace = value; break;
            case nameof(WordWrap): WordWrap = value; break;
            case nameof(AutoIndent): AutoIndent = value; break;
            case nameof(BracketMatching): BracketMatching = value; break;
            case nameof(AutoCloseBrackets): AutoCloseBrackets = value; break;
            case nameof(SmoothScrolling): SmoothScrolling = value; break;
            case nameof(EnableAutoComplete): EnableAutoComplete = value; break;
            case nameof(ShowQuickInfo): ShowQuickInfo = value; break;
            case nameof(ShowSignatureHelp): ShowSignatureHelp = value; break;
            case nameof(SaveBeforeBuild): SaveBeforeBuild = value; break;
            case nameof(ShowBuildOutput): ShowBuildOutput = value; break;
            case nameof(FormatOnSave): FormatOnSave = value; break;
            case nameof(TrimTrailingWhitespaceOnSave): TrimTrailingWhitespaceOnSave = value; break;
            case nameof(GitAutoFetch): GitAutoFetch = value; break;
            case nameof(GitConfirmSync): GitConfirmSync = value; break;
            case nameof(DebugAllowBreakpointsEverywhere): DebugAllowBreakpointsEverywhere = value; break;
            case nameof(LspAutoStart): LspAutoStart = value; break;
            case nameof(MinimapEnabled): MinimapEnabled = value; break;
            case nameof(StickyScrollEnabled): StickyScrollEnabled = value; break;
        }

        // Auto-save to service immediately
        AutoSaveSettingToService(prop, value);
        RefreshCategoryModifiedCounts();
    }

    internal int GetIntSetting(string prop) => prop switch
    {
        nameof(FontSize) => FontSize,
        nameof(TabSize) => TabSize,
        nameof(AutoCompleteDelay) => AutoCompleteDelay,
        nameof(TerminalFontSize) => TerminalFontSize,
        nameof(DebugConsoleFontSize) => DebugConsoleFontSize,
        nameof(GitAutoFetchInterval) => GitAutoFetchInterval,
        nameof(AutoSaveDelay) => AutoSaveDelay,
        _ => 0
    };

    internal void SetIntSetting(string prop, int value)
    {
        switch (prop)
        {
            case nameof(FontSize): FontSize = value; break;
            case nameof(TabSize): TabSize = value; break;
            case nameof(AutoCompleteDelay): AutoCompleteDelay = value; break;
            case nameof(TerminalFontSize): TerminalFontSize = value; break;
            case nameof(DebugConsoleFontSize): DebugConsoleFontSize = value; break;
            case nameof(GitAutoFetchInterval): GitAutoFetchInterval = value; break;
            case nameof(AutoSaveDelay): AutoSaveDelay = value; break;
        }

        AutoSaveSettingToService(prop, value);
        RefreshCategoryModifiedCounts();
    }

    internal string GetStringSetting(string prop) => prop switch
    {
        nameof(FontFamily) => FontFamily,
        nameof(SelectedTheme) => SelectedTheme,
        nameof(SelectedStyle) => SelectedStyle,
        nameof(DefaultConfiguration) => DefaultConfiguration,
        nameof(RenderWhitespace) => RenderWhitespace,
        nameof(WordWrapMode) => WordWrapMode,
        nameof(CursorBlinking) => CursorBlinking,
        nameof(AutoSaveMode) => AutoSaveMode,
        nameof(CompilerBackend) => CompilerBackend,
        nameof(TerminalFontFamily) => TerminalFontFamily,
        nameof(TerminalCursorStyle) => TerminalCursorStyle,
        nameof(TerminalDefaultProfile) => TerminalDefaultProfile,
        nameof(StartupEditor) => StartupEditor,
        nameof(Keymap) => Keymap,
        nameof(SideBarLocation) => SideBarLocation,
        nameof(LspServerPath) => LspServerPath,
        nameof(ClangdPath) => ClangdPath,
        nameof(LlvmCompilerPath) => LlvmCompilerPath,
        nameof(LlvmDebuggerPath) => LlvmDebuggerPath,
        nameof(GccCompilerPath) => GccCompilerPath,
        nameof(GccDebuggerPath) => GccDebuggerPath,
        nameof(MsvcCompilerPath) => MsvcCompilerPath,
        nameof(MsvcDebuggerPath) => MsvcDebuggerPath,
        nameof(MinimapSide) => MinimapSide,
        _ => ""
    };

    internal void SetStringSetting(string prop, string value)
    {
        switch (prop)
        {
            case nameof(FontFamily): FontFamily = value; break;
            case nameof(SelectedTheme): SelectedTheme = value; break;
            case nameof(SelectedStyle): SelectedStyle = value; break;
            case nameof(DefaultConfiguration): DefaultConfiguration = value; break;
            case nameof(RenderWhitespace): RenderWhitespace = value; break;
            case nameof(WordWrapMode): WordWrapMode = value; break;
            case nameof(CursorBlinking): CursorBlinking = value; break;
            case nameof(AutoSaveMode): AutoSaveMode = value; break;
            case nameof(CompilerBackend): CompilerBackend = value; break;
            case nameof(TerminalFontFamily): TerminalFontFamily = value; break;
            case nameof(TerminalCursorStyle): TerminalCursorStyle = value; break;
            case nameof(TerminalDefaultProfile): TerminalDefaultProfile = value; break;
            case nameof(StartupEditor): StartupEditor = value; break;
            case nameof(Keymap): Keymap = value; break;
            case nameof(SideBarLocation): SideBarLocation = value; break;
            case nameof(LspServerPath): LspServerPath = value; break;
            case nameof(ClangdPath): ClangdPath = value; break;
            case nameof(LlvmCompilerPath): LlvmCompilerPath = value; break;
            case nameof(LlvmDebuggerPath): LlvmDebuggerPath = value; break;
            case nameof(GccCompilerPath): GccCompilerPath = value; break;
            case nameof(GccDebuggerPath): GccDebuggerPath = value; break;
            case nameof(MsvcCompilerPath): MsvcCompilerPath = value; break;
            case nameof(MsvcDebuggerPath): MsvcDebuggerPath = value; break;
            case nameof(MinimapSide): MinimapSide = value; break;
        }

        AutoSaveSettingToService(prop, value);
        RefreshCategoryModifiedCounts();

        // Apply theme change immediately when changed
        if (prop == nameof(SelectedTheme))
        {
            ThemeManager.Apply(SelectedTheme);
        }
        else if (prop == nameof(SelectedStyle))
        {
            StyleManager.Apply(IdeStyle.FromId(SelectedStyle));
        }
        else if (prop == nameof(Keymap))
        {
            // The window follows the setting itself (SettingChanged); the grid here shows the keys it now has.
            InitializeShortcuts();
        }
    }

    /// <summary>Shows the style that is saved now, after something other than the style's own combo changed the settings.</summary>
    private void ApplySavedStyle() => StyleManager.Apply(StyleManager.Saved(_settingsService));

    /// <summary>
    /// Immediately writes a changed setting to the SettingsService (live sync).
    /// Maps property name back to its settings key and writes to the active scope.
    /// </summary>
    private void AutoSaveSettingToService(string prop, object? value)
    {
        if (_settingsService == null) return;

        var key = GetSettingsKeyForProperty(prop);
        if (string.IsNullOrEmpty(key)) return;

        // The six cpp.toolchain.* keys are always User-scoped (spec §1): a per-backend compiler/
        // debugger override is global toolchain config, not something that should silently split
        // across User/Workspace/Folder depending on which scope tab happens to be active in the
        // dialog. Force User regardless of ActiveScope; every other key keeps today's behavior.
        // The IDE style is the user's too: it is chosen at startup, before any project's settings load.
        // So are the keys: they belong to the person's fingers, not to a project.
        var scope = key.StartsWith("cpp.toolchain.", StringComparison.Ordinal) || key == StyleManager.SettingKey
                    || key == VisualGameStudio.Shell.Services.Keymaps.SettingKey
            ? SettingsScope.User
            : ActiveScope;

        // Special transformations: a couple of bool toggles persist as VS Code enum strings.
        // These used to `return` right here, BEFORE the SettingsChanged broadcast below — so a
        // ShowLineNumbers / AutoCloseBrackets dialog edit wrote the value but never told open
        // editors to re-read it (the live re-apply was silently skipped). Fall through to the
        // single broadcast instead.
        switch (prop)
        {
            case nameof(ShowLineNumbers):
                _settingsService.Set(key, (bool)value! ? "on" : "off", scope);
                break;
            case nameof(AutoCloseBrackets):
                _settingsService.Set(key, (bool)value! ? "always" : "never", scope);
                break;
            default:
                if (value is bool b)
                    _settingsService.Set(key, b, scope);
                else if (value is int i)
                    _settingsService.Set(key, i, scope);
                else if (value is string s)
                    _settingsService.Set(key, s, scope);
                break;
        }

        // Fire exactly once per call, for every key (normal and special-cased alike). The switch
        // above no longer returns early, so there is no double-fire for normal keys and no
        // missed-fire for the two special cases.
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string? GetSettingsKeyForProperty(string prop) => prop switch
    {
        nameof(FontFamily) => "editor.fontFamily",
        nameof(FontLigatures) => "editor.fontLigatures",
        nameof(FontSize) => "editor.fontSize",
        nameof(TabSize) => "editor.tabSize",
        nameof(ConvertTabsToSpaces) => "editor.insertSpaces",
        nameof(ShowLineNumbers) => "editor.lineNumbers",
        nameof(HighlightCurrentLine) => "editor.highlightCurrentLine",
        nameof(RenderWhitespace) => "editor.renderWhitespace",
        nameof(WordWrapMode) => "editor.wordWrap",
        nameof(AutoIndent) => "editor.autoIndent",
        nameof(BracketMatching) => "editor.bracketPairColorization",
        nameof(AutoCloseBrackets) => "editor.autoClosingBrackets",
        nameof(SmoothScrolling) => "editor.smoothScrolling",
        nameof(FormatOnSave) => "editor.formatOnSave",
        nameof(TrimTrailingWhitespaceOnSave) => "editor.trimTrailingWhitespaceOnSave",
        nameof(CursorBlinking) => "editor.cursorBlinking",
        nameof(MinimapEnabled) => "editor.minimap.enabled",
        nameof(MinimapSide) => "editor.minimap.side",
        nameof(StickyScrollEnabled) => "editor.stickyScroll.enabled",
        nameof(SelectedTheme) => "workbench.colorTheme",
        nameof(SelectedStyle) => StyleManager.SettingKey,
        nameof(StartupEditor) => "workbench.startupEditor",
        nameof(Keymap) => VisualGameStudio.Shell.Services.Keymaps.SettingKey,
        nameof(SideBarLocation) => "workbench.sideBar.location",
        nameof(TerminalFontFamily) => "terminal.integrated.fontFamily",
        nameof(TerminalFontSize) => "terminal.integrated.fontSize",
        nameof(TerminalCursorStyle) => "terminal.integrated.cursorStyle",
        nameof(TerminalDefaultProfile) => "terminal.integrated.defaultProfile",
        nameof(DebugConsoleFontSize) => "debug.console.fontSize",
        nameof(DebugAllowBreakpointsEverywhere) => "debug.allowBreakpointsEverywhere",
        nameof(GitAutoFetch) => "git.autoFetch",
        nameof(GitAutoFetchInterval) => "git.autoFetchInterval",
        nameof(GitConfirmSync) => "git.confirmSync",
        nameof(CompilerBackend) => "basiclang.compiler.backend",
        nameof(LspServerPath) => "basiclang.lsp.path",
        nameof(LspAutoStart) => "basiclang.lsp.autoStart",
        nameof(ClangdPath) => LanguageServerDescriptor.ClangdSettingsKey,
        nameof(LlvmCompilerPath) => CppToolchainOverrides.CompilerKey("llvm"),
        nameof(LlvmDebuggerPath) => CppToolchainOverrides.DebuggerKey("llvm"),
        nameof(GccCompilerPath) => CppToolchainOverrides.CompilerKey("gcc"),
        nameof(GccDebuggerPath) => CppToolchainOverrides.DebuggerKey("gcc"),
        nameof(MsvcCompilerPath) => CppToolchainOverrides.CompilerKey("msvc"),
        nameof(MsvcDebuggerPath) => CppToolchainOverrides.DebuggerKey("msvc"),
        nameof(EnableAutoComplete) => "intellisense.autoComplete",
        nameof(ShowQuickInfo) => "intellisense.quickInfo",
        nameof(ShowSignatureHelp) => "intellisense.signatureHelp",
        nameof(AutoCompleteDelay) => "intellisense.delay",
        nameof(SaveBeforeBuild) => "build.saveBeforeBuild",
        nameof(ShowBuildOutput) => "build.showOutput",
        nameof(DefaultConfiguration) => "build.defaultConfiguration",
        nameof(AutoSaveMode) => "files.autoSave",
        nameof(AutoSaveDelay) => "files.autoSaveDelay",
        _ => null
    };

    private void InitializeShortcuts()
    {
        // Honest read-only reference (Decision D4): generated from the keymap table the window builds its
        // keys from (plan Task 6.1), for the keymap that is set. CurrentBinding == DefaultBinding because the
        // grid is a reference, not an editor — editing single shortcuts is out of scope (spec §5.7).
        var keymap = VisualGameStudio.Shell.Services.Keymaps.Parse(
            _settingsService?.Get(VisualGameStudio.Shell.Services.Keymaps.SettingKey, "vscode", SettingsScope.User));
        Shortcuts.Clear();
        foreach (var s in KeyboardShortcutRegistry.For(keymap))
        {
            Shortcuts.Add(new KeyboardShortcut
            {
                Action = s.DisplayName,
                CurrentBinding = s.DisplayGesture,
                DefaultBinding = s.DisplayGesture
            });
        }
    }

    [RelayCommand]
    private void Save()
    {
        DialogResult = true;
        // Accepting the dialog keeps the live-applied changes; make the close path a no-op so a
        // later RevertToSnapshot (e.g. the window Closing handler) can never roll an OK back.
        _reverted = true;

        // Nothing to persist here: every edit was already live-written to the active scope by
        // AutoSaveSettingToService, so OK simply keeps those live changes. The old SaveToService()
        // re-dumped all ~45 keys into the active scope on every OK — with the Workspace tab active
        // that flooded a project's .vgs/settings.json with the entire schema. Re-apply the theme
        // defensively (it was already applied live on change; Apply no-ops when unchanged).
        ThemeManager.Apply(SelectedTheme);

        SettingsChanged?.Invoke(this, EventArgs.Empty);
        CloseDialog?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        DialogResult = false;
        // Undo every live-applied change before the window closes. The Closing handler routes
        // through the same guarded RevertToSnapshot, so this is safe to call from both paths.
        RevertToSnapshot();
        CloseDialog?.Invoke();
    }

    /// <summary>
    /// Captures the raw per-scope value of every setting the dialog manages (plus the effective
    /// theme) at the moment the dialog opens. Cancel/X replays this to restore exactly the state
    /// the user opened with, undoing all live-applied changes. "Absent" (no override in that
    /// scope) is recorded as a null value so Cancel removes an override live-apply added.
    /// </summary>
    private void SnapshotForRevert()
    {
        _reverted = false;
        _openStyle = StyleManager.Current;
        _openSnapshot.Clear();
        if (_settingsService == null) return;

        // The managed key set is derived from the dialog's own settings inventory (built by
        // BuildSearchableSettings) so it can never drift from a hardcoded duplicate list.
        foreach (var item in _allSettings)
        {
            var key = item.Key;
            _openSnapshot[(key, SettingsScope.User)] = _settingsService.Get(key, SettingsScope.User);
            if (_settingsService.HasWorkspace)
                _openSnapshot[(key, SettingsScope.Workspace)] = _settingsService.Get(key, SettingsScope.Workspace);
        }

        _openThemeName = _settingsService.Get("workbench.colorTheme", "Dark", SettingsScope.Effective);
    }

    /// <summary>
    /// Restores every managed setting to the raw per-scope value captured when the dialog opened,
    /// undoing all live-applied changes (theme included), re-applies the snapshot theme when the
    /// live theme drifted from it, and broadcasts <see cref="SettingsChanged"/> when anything was
    /// actually undone (open editors listen only to that event).
    /// Runs at most once (guarded) so the Cancel-button path and the window-close (X / Esc) path
    /// can both call it without double-reverting; Save() marks the dialog so close does not revert.
    /// </summary>
    public void RevertToSnapshot()
    {
        if (_reverted) return;
        _reverted = true;

        bool anyRestored = false;
        if (_settingsService != null)
        {
            foreach (var entry in _openSnapshot)
            {
                var (key, scope) = entry.Key;
                var snapshotValue = entry.Value;
                var currentValue = _settingsService.Get(key, scope);

                if (RawValueEquals(currentValue, snapshotValue))
                    continue; // unchanged since open — nothing to undo (and no needless write/event)

                if (snapshotValue == null)
                    _settingsService.Remove(key, scope); // had no override at open — remove the added one
                else
                    _settingsService.Set(key, snapshotValue, scope); // restore the opening value

                anyRestored = true;
            }
        }

        // Restore the theme that was showing at open — but only when the live theme actually
        // drifted from it: a full re-theme (RequestedThemeVariant + EditorTheme + ThemeChanged)
        // is not free, so a Cancel that never touched the theme must not re-apply it. Apply
        // early-returns when Application.Current is null (unit tests); the try/catch only guards
        // a real theme-apply fault from blocking dialog close (same defensive pattern as startup).
        bool themeReverted = false;
        try { StyleManager.Apply(_openStyle); } // does nothing when the style is unchanged
        catch { }
        if (!string.Equals(ThemeManager.CurrentTheme, _openThemeName, StringComparison.Ordinal))
        {
            try
            {
                ThemeManager.Apply(_openThemeName);
                themeReverted = true;
            }
            catch { }
        }

        // Mirror Save()/AutoSaveSettingToService: this static event is the ONLY signal open
        // CodeEditorDocumentViews listen to, so without it a canceled live-applied change (e.g.
        // font size) would stay visually applied even though the store correctly reverted. A
        // no-op Cancel (nothing restored, theme untouched) must not broadcast.
        if (anyRestored || themeReverted)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Compares two raw settings values (as returned by <c>ISettingsService.Get(key, scope)</c>),
    /// tolerating the int/long/double boxing differences a JSON round-trip can introduce. A null
    /// operand means "absent in that scope".
    /// </summary>
    private static bool RawValueEquals(object? a, object? b)
    {
        if (a is null) return b is null;
        if (b is null) return false;
        if (Equals(a, b)) return true;
        // Scalars loaded from disk are pre-normalized to string/int/double/bool by
        // SettingsService.ConvertJsonElement; JsonElement survives only for complex kinds
        // (objects/arrays), which none of the dialog-managed keys use.
        // Numbers can come back boxed as int, long, or double; compare by invariant string form
        // so 14 == 14L == 14.0, while strings ("on") and bools compare exactly.
        return string.Equals(
            System.Convert.ToString(a, CultureInfo.InvariantCulture),
            System.Convert.ToString(b, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Reset All: clears every dialog-managed setting in the CURRENTLY-ACTIVE scope back to its
    /// schema default, after an explicit user confirmation (Task 0.5).
    ///
    /// Design notes:
    ///  - <b>Confirmation required.</b> <see cref="ConfirmResetInteraction"/> is wired by the dialog
    ///    code-behind to a real Yes/No dialog and stubbed in tests; when null (unwired) the reset
    ///    fails safe and does nothing, so a reset can never fire without an explicit confirmation.
    ///  - <b>Scope-restricted.</b> Only the active scope's store is cleared (User tab → user store,
    ///    Workspace tab → workspace store), never both. The old <c>ResetAllToDefaults()</c> wiped
    ///    user + workspace + folder at once.
    ///  - <b>Snapshot interplay (deliberate).</b> Reset does NOT close the dialog and does NOT touch
    ///    the revert snapshot or <c>_reverted</c>. Consequence of the D1a model: a Cancel after a
    ///    Reset restores the values the dialog opened with (the snapshot revert undoes the reset).
    ///    That is the intended, consistent "Cancel = leave everything as it was at open" behavior
    ///    (pinned by <c>SettingsResetTests.Reset_ThenCancel_RestoresPreResetValues</c>).
    /// </summary>
    [RelayCommand]
    private async Task ResetToDefaults()
    {
        // Confirm first. Unwired (null) ⇒ fail safe, change nothing. Plain await (no
        // ConfigureAwait(false)): the continuation writes UI-bound observable properties, so it
        // must resume on the captured UI context in the running app (tests have none — fine).
        var confirm = ConfirmResetInteraction;
        if (confirm == null) return;

        // Capture the scope ONCE, before the await: the confirm dialog is parented to the main
        // window, so the user can flip the User/Workspace scope toggle while it is open. The
        // reset must hit exactly the scope named in the confirmation message, not whatever
        // happens to be active after the dialog closes.
        var scope = ActiveScope;
        var scopeName = scope == SettingsScope.Workspace ? "workspace" : "user";
        bool confirmed = await confirm(
            "Reset Settings",
            $"Reset all {scopeName} settings to their defaults? Open documents update immediately.");
        if (!confirmed) return;

        if (_settingsService != null)
        {
            // Clear ONLY the captured scope. ISettingsService has no "clear a scope" API, so
            // remove each dialog-managed key from that scope; every Remove rides the same atomic,
            // debounced save path a normal edit uses.
            foreach (var item in _allSettings)
            {
                _settingsService.Remove(item.Key, scope);
            }

            // A user-scope reset must also delete the retired legacy %APPDATA% file, or the
            // one-time migration shim would resurrect the pre-reset theme on next launch. Guarded
            // (the file may be absent or locked); path is overridable so tests stay off the real store.
            if (scope == SettingsScope.User)
            {
                try
                {
                    if (File.Exists(LegacyResetPath))
                        File.Delete(LegacyResetPath);
                }
                catch { /* legacy file absent or locked — nothing to migrate back anyway */ }
            }
        }

        // Reflect the reset in the dialog UI (reads the post-reset values back into the VM).
        LoadFromService();
        foreach (var shortcut in Shortcuts)
        {
            shortcut.CurrentBinding = shortcut.DefaultBinding;
        }
        RefreshAllScopeBadges();
        RefreshCategoryModifiedCounts();

        // Apply the resulting EFFECTIVE theme immediately (guarded like startup/Cancel). Removing
        // the active-scope override can change the effective theme — and when resetting Workspace
        // the effective theme may still come from User, so read Effective rather than the VM's
        // scope-local SelectedTheme. Apply early-returns when there is no Application (tests).
        if (_settingsService != null)
        {
            try
            {
                var effectiveTheme = _settingsService.Get<string>("workbench.colorTheme", "Dark", SettingsScope.Effective);
                ThemeManager.Apply(effectiveTheme);
                ApplySavedStyle();
            }
            catch { }
        }

        // Open editors listen ONLY to this static event; broadcast so they re-read the reset values.
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Loads settings from ISettingsService into the ViewModel properties.
    /// </summary>
    private void LoadFromService()
    {
        if (_settingsService == null) return;

        var scope = ActiveScope == SettingsScope.Workspace ? SettingsScope.Workspace : SettingsScope.Effective;

        FontFamily = _settingsService.Get("editor.fontFamily", "Cascadia Code", scope);
        FontLigatures = _settingsService.Get("editor.fontLigatures", false, scope);
        FontSize = _settingsService.Get("editor.fontSize", 14, scope);
        TabSize = _settingsService.Get("editor.tabSize", 4, scope);
        ConvertTabsToSpaces = _settingsService.Get("editor.insertSpaces", true, scope);
        ShowLineNumbers = _settingsService.Get("editor.lineNumbers", "on", scope) != "off";
        HighlightCurrentLine = _settingsService.Get("editor.highlightCurrentLine", true, scope);
        RenderWhitespace = _settingsService.Get("editor.renderWhitespace", "none", scope);
        ShowWhitespace = RenderWhitespace != "none";
        WordWrapMode = _settingsService.Get("editor.wordWrap", "off", scope);
        WordWrap = WordWrapMode != "off";
        AutoIndent = _settingsService.Get("editor.autoIndent", true, scope);
        BracketMatching = _settingsService.Get("editor.bracketPairColorization", true, scope);
        AutoCloseBrackets = _settingsService.Get("editor.autoClosingBrackets", "always", scope) != "never";
        SmoothScrolling = _settingsService.Get("editor.smoothScrolling", true, scope);
        FormatOnSave = _settingsService.Get("editor.formatOnSave", false, scope);
        TrimTrailingWhitespaceOnSave = _settingsService.Get("editor.trimTrailingWhitespaceOnSave", false, scope);
        CursorBlinking = _settingsService.Get("editor.cursorBlinking", "blink", scope);
        MinimapEnabled = _settingsService.Get("editor.minimap.enabled", true, scope);
        MinimapSide = _settingsService.Get("editor.minimap.side", "right", scope);
        StickyScrollEnabled = _settingsService.Get("editor.stickyScroll.enabled", true, scope);
        SelectedTheme = _settingsService.Get("workbench.colorTheme", "Dark", scope);
        SelectedStyle = _settingsService.Get(StyleManager.SettingKey, IdeStyle.Default.Id, SettingsScope.User);
        StartupEditor = _settingsService.Get("workbench.startupEditor", "welcomePage", scope);
        Keymap = VisualGameStudio.Shell.Services.Keymaps.ToSetting(
            VisualGameStudio.Shell.Services.Keymaps.Parse(_settingsService.Get(VisualGameStudio.Shell.Services.Keymaps.SettingKey, "vscode", SettingsScope.User)));
        SideBarLocation = _settingsService.Get("workbench.sideBar.location", "left", scope);
        TerminalFontFamily = _settingsService.Get("terminal.integrated.fontFamily", "", scope);
        TerminalFontSize = _settingsService.Get("terminal.integrated.fontSize", 14, scope);
        TerminalCursorStyle = _settingsService.Get("terminal.integrated.cursorStyle", "block", scope);
        TerminalDefaultProfile = _settingsService.Get("terminal.integrated.defaultProfile", "", scope);
        DebugConsoleFontSize = _settingsService.Get("debug.console.fontSize", 14, scope);
        DebugAllowBreakpointsEverywhere = _settingsService.Get("debug.allowBreakpointsEverywhere", false, scope);
        GitAutoFetch = _settingsService.Get("git.autoFetch", true, scope);
        GitAutoFetchInterval = _settingsService.Get("git.autoFetchInterval", 180, scope);
        GitConfirmSync = _settingsService.Get("git.confirmSync", true, scope);
        EnableAutoComplete = _settingsService.Get("intellisense.autoComplete", true, scope);
        ShowQuickInfo = _settingsService.Get("intellisense.quickInfo", true, scope);
        ShowSignatureHelp = _settingsService.Get("intellisense.signatureHelp", true, scope);
        AutoCompleteDelay = _settingsService.Get("intellisense.delay", 200, scope);
        SaveBeforeBuild = _settingsService.Get("build.saveBeforeBuild", true, scope);
        ShowBuildOutput = _settingsService.Get("build.showOutput", true, scope);
        DefaultConfiguration = _settingsService.Get("build.defaultConfiguration", "Debug", scope);
        AutoSaveMode = _settingsService.Get("files.autoSave", "off", scope);
        AutoSaveDelay = _settingsService.Get("files.autoSaveDelay", 1000, scope);
        CompilerBackend = _settingsService.Get("basiclang.compiler.backend", "CSharp", scope);
        LspServerPath = _settingsService.Get("basiclang.lsp.path", "", scope);
        LspAutoStart = _settingsService.Get("basiclang.lsp.autoStart", true, scope);
        ClangdPath = _settingsService.Get(LanguageServerDescriptor.ClangdSettingsKey, "", scope);

        // The six cpp.toolchain.* overrides are always User-scoped (spec §1): read at User here
        // regardless of `scope` so the dialog shows/edits the global toolchain config independent of
        // the active User/Workspace/Folder selector. Mirrors the AutoSaveSettingToService write-side force.
        LlvmCompilerPath = _settingsService.Get(CppToolchainOverrides.CompilerKey("llvm"), "", SettingsScope.User);
        LlvmDebuggerPath = _settingsService.Get(CppToolchainOverrides.DebuggerKey("llvm"), "", SettingsScope.User);
        GccCompilerPath = _settingsService.Get(CppToolchainOverrides.CompilerKey("gcc"), "", SettingsScope.User);
        GccDebuggerPath = _settingsService.Get(CppToolchainOverrides.DebuggerKey("gcc"), "", SettingsScope.User);
        MsvcCompilerPath = _settingsService.Get(CppToolchainOverrides.CompilerKey("msvc"), "", SettingsScope.User);
        MsvcDebuggerPath = _settingsService.Get(CppToolchainOverrides.DebuggerKey("msvc"), "", SettingsScope.User);

        // Spec §2: a value loaded from disk (dialog open, external settings-file change, or after
        // Reset All) must show its validation status immediately, not only after the user re-touches
        // the field. No-ops harmlessly if _allSettings isn't built yet (see the constructor's own
        // defensive call for that ordering).
        RevalidateAllFilePathItems();
    }

    private void LoadSettings()
    {
        // First try ISettingsService
        if (_settingsService != null)
        {
            LoadFromService();
            return;
        }

        // Legacy: load from old settings file
        try
        {
            if (File.Exists(LegacySettingsPath))
            {
                var json = File.ReadAllText(LegacySettingsPath);
                var settings = JsonSerializer.Deserialize<SettingsData>(json);

                if (settings != null)
                {
                    FontFamily = settings.FontFamily ?? FontFamily;
                    FontLigatures = settings.FontLigatures;
                    FontSize = settings.FontSize > 0 ? settings.FontSize : FontSize;
                    TabSize = settings.TabSize > 0 ? settings.TabSize : TabSize;
                    ConvertTabsToSpaces = settings.ConvertTabsToSpaces;
                    ShowLineNumbers = settings.ShowLineNumbers;
                    HighlightCurrentLine = settings.HighlightCurrentLine;
                    ShowWhitespace = settings.ShowWhitespace;
                    WordWrap = settings.WordWrap;
                    AutoIndent = settings.AutoIndent;
                    BracketMatching = settings.BracketMatching;
                    AutoCloseBrackets = settings.AutoCloseBrackets;
                    SmoothScrolling = settings.SmoothScrolling;
                    SelectedTheme = settings.SelectedTheme ?? SelectedTheme;
                    EnableAutoComplete = settings.EnableAutoComplete;
                    ShowQuickInfo = settings.ShowQuickInfo;
                    ShowSignatureHelp = settings.ShowSignatureHelp;
                    AutoCompleteDelay = settings.AutoCompleteDelay > 0 ? settings.AutoCompleteDelay : AutoCompleteDelay;
                    SaveBeforeBuild = settings.SaveBeforeBuild;
                    ShowBuildOutput = settings.ShowBuildOutput;
                    DefaultConfiguration = settings.DefaultConfiguration ?? DefaultConfiguration;

                    // The keyboard grid is an honest read-only reference generated from the real
                    // key bindings (Decision D4) — don't let stale legacy "Shortcuts" data override
                    // it (that was placebo rebinding that reset on reopen and rebound nothing).
                }
            }
        }
        catch
        {
            // Use defaults
        }
    }

    /// <summary>
    /// Absolute path to the retired legacy <c>%APPDATA%\VisualGameStudio\settings.json</c> store.
    /// Exposed only so the one-time theme-migration shim can locate it; nothing writes here anymore.
    /// </summary>
    public static string LegacyThemeStorePath => LegacySettingsPath;

    /// <summary>
    /// One-time migration off the retired legacy store: if the single store (~/.vgs via
    /// <see cref="ISettingsService"/>) has no <c>workbench.colorTheme</c> at User scope but the
    /// legacy file at <paramref name="legacyPath"/> still holds a <c>SelectedTheme</c>, copy it
    /// across so a returning user keeps their theme. The legacy file is NOT deleted here
    /// (Reset All owns that). Returns true iff a value was migrated. Path-parameterized so it can
    /// be exercised hermetically in tests without touching the real %APPDATA%.
    /// </summary>
    public static bool MigrateLegacyThemeIfNeeded(ISettingsService service, string legacyPath)
    {
        if (service == null) return false;

        // Only migrate when the single store has no theme of its own -- never let the stale
        // legacy value clobber a theme the new store already holds (that was the split-brain bug).
        if (service.Has("workbench.colorTheme", SettingsScope.User)) return false;

        var legacy = LoadLegacySettingsFrom(legacyPath);
        if (string.IsNullOrWhiteSpace(legacy.SelectedTheme)) return false;

        service.Set("workbench.colorTheme", legacy.SelectedTheme!, SettingsScope.User);
        return true;
    }

    private static SettingsData LoadLegacySettingsFrom(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<SettingsData>(json) ?? new SettingsData();
            }
        }
        catch
        {
        }
        return new SettingsData();
    }
}

public class KeyboardShortcut : ObservableObject
{
    private string _currentBinding = "";

    public string Action { get; set; } = "";
    public string DefaultBinding { get; set; } = "";

    public string CurrentBinding
    {
        get => _currentBinding;
        set => SetProperty(ref _currentBinding, value);
    }

    public bool IsModified => CurrentBinding != DefaultBinding;
}

public class SettingsData
{
    public string? FontFamily { get; set; }
    public bool FontLigatures { get; set; }
    public int FontSize { get; set; }
    public int TabSize { get; set; }
    public bool ConvertTabsToSpaces { get; set; } = true;
    public bool ShowLineNumbers { get; set; } = true;
    public bool HighlightCurrentLine { get; set; } = true;
    public bool ShowWhitespace { get; set; }
    public bool WordWrap { get; set; }
    public bool AutoIndent { get; set; } = true;
    public bool BracketMatching { get; set; } = true;
    public bool AutoCloseBrackets { get; set; } = true;
    public bool SmoothScrolling { get; set; } = true;
    public string? SelectedTheme { get; set; }
    public bool EnableAutoComplete { get; set; } = true;
    public bool ShowQuickInfo { get; set; } = true;
    public bool ShowSignatureHelp { get; set; } = true;
    public int AutoCompleteDelay { get; set; } = 200;
    public bool SaveBeforeBuild { get; set; } = true;
    public bool ShowBuildOutput { get; set; } = true;
    public string? DefaultConfiguration { get; set; }
    public Dictionary<string, string>? Shortcuts { get; set; }
}

/// <summary>
/// Converts a boolean IsModified value to a Thickness for the left border indicator.
/// Modified settings get a 3px blue left border; unmodified settings get no border.
/// </summary>
public class ModifiedBorderConverter : IValueConverter
{
    public static readonly ModifiedBorderConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true)
            return new Thickness(3, 0, 0, 0);
        return new Thickness(0);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts a scope badge string to visibility. Non-empty = visible.
/// </summary>
public class ScopeBadgeVisibilityConverter : IValueConverter
{
    public static readonly ScopeBadgeVisibilityConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string s && !string.IsNullOrEmpty(s);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// Converts a modified count (int) to visibility. Count > 0 = visible.
/// </summary>
public class ModifiedCountVisibilityConverter : IValueConverter
{
    public static readonly ModifiedCountVisibilityConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is int count && count > 0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
