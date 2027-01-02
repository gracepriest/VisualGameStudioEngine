using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.Editor.Completion;
using VisualGameStudio.Editor.Folding;
using VisualGameStudio.Editor.Highlighting;
using VisualGameStudio.Editor.Margins;
using VisualGameStudio.Editor.MultiCursor;
using VisualGameStudio.Editor.Rendering;
using VisualGameStudio.Editor.Services;
using VisualGameStudio.Editor.TextMarkers;

namespace VisualGameStudio.Editor.Controls;

public partial class CodeEditorControl : UserControl
{
    private TextEditor _textEditor = null!;
    private FoldingManager? _foldingManager;
    private readonly BasicLangFoldingStrategy _foldingStrategy = new();
    private readonly BracketHighlighter _bracketHighlighter = new();
    private readonly BracketPairColorizer _bracketPairColorizer = new();
    private TextMarkerService? _textMarkerService;
    private BookmarkMargin? _bookmarkMargin;
    private System.Timers.Timer? _foldingUpdateTimer;
    private System.Timers.Timer? _hoverTimer;
    private Point _lastHoverPosition;
    private string? _lastHoverWord;
    private MultiCursorManager? _multiCursorManager;
    private MultiCursorRenderer? _multiCursorRenderer;
    private MultiCursorInputHandler? _multiCursorInputHandler;
    private IndentationGuideRenderer? _indentationGuideRenderer;
    private bool _isInitialized = false;
    private CompletionWindow? _completionWindow;
    private readonly CompletionSession _completionSession = new();
    /// <summary>
    /// Lazy completionItem/resolve as the completion-list selection moves (Task 13). Owns the
    /// per-selection cancellation and stale-reply drop; this control only feeds it selection
    /// changes and repaints the tooltip when it announces an enriched row.
    /// </summary>
    private readonly CompletionSelectionResolver _completionSelectionResolver = new();
    private DispatcherTimer? _completionDebounceTimer;
    /// <summary>Debounce for the initial word-trigger completion request (VS Code-like).</summary>
    private const double CompletionDebounceMilliseconds = 120;
    /// <summary>The word the currently visible hover tooltip belongs to (null when no tooltip is shown).</summary>
    private string? _tooltipWord;
    private BreakpointMargin? _breakpointMargin;
    private GitGutterMargin? _gitGutterMargin;
    private DiagnosticMargin? _diagnosticMargin;
    private bool _isUpdatingFoldings = false;
    private bool _isFoldingEnabled = true;
    private MinimapControl? _minimap;
    private bool _isUpdatingTextFromEditor = false;  // Prevents binding feedback loop
    private bool _hasLoadedInitialText = false;  // After initial load, don't overwrite from binding
    private Avalonia.Controls.Primitives.Popup? _errorTooltip;
    private TextBlock? _errorTooltipText;
    private int _lastHoverOffset = -1;
    private IReadOnlyList<DocumentLinkInfo>? _documentLinks;
    private InlineFindReplaceControl? _inlineFindReplace;
    private StickyScrollControl? _stickyScroll;
    private bool _autoCloseBrackets = true;
    private IConfigurableIndentationStrategy? _indentationStrategy;
    private ILanguageService? _languageService;
    /// <summary>
    /// The single live settings store, pushed in from the host (CodeEditorDocumentView). Null in
    /// design-time / bare construction, in which case IntelliSense behaves as if all gates are on
    /// and the completion debounce uses the built-in <see cref="CompletionDebounceMilliseconds"/>.
    /// Read at point-of-use so intellisense.* changes are live without any subscription.
    /// </summary>
    private ISettingsService? _settingsService;
    private string? _documentFilePath;
    // Color-swatch gate path only — deliberately NOT _documentFilePath, so split-view
    // panes can gate swatches without inheriting any LSP-path behavior.
    private string? _colorGateFilePath;
    private bool _isColumnSelectionMode;
    private CurrentLineNumberMargin? _currentLineNumberMargin;
    private TextMarkers.SelectionOccurrenceHighlighter? _selectionOccurrenceHighlighter;
    private bool _trimTrailingWhitespaceOnSave;

    // Smooth scrolling state
    private bool _smoothScrollingEnabled = true;
    private double _scrollTargetY;
    private double _scrollCurrentY;
    private double _scrollTargetX;
    private double _scrollCurrentX;
    private DispatcherTimer? _smoothScrollTimer;
    private const double SmoothScrollDuration = 100.0; // milliseconds
    private const double SmoothScrollInterval = 8.0;   // ~120fps timer tick
    private const double SmoothScrollEpsilon = 0.5;    // snap threshold in pixels
    private bool _isSmoothScrolling;

    // Cursor fade animation state
    private CursorFadeRenderer? _cursorFadeRenderer;

    // Inline color picker state
    private TextMarkers.InlineColorRenderer? _inlineColorRenderer;
    private Avalonia.Controls.Primitives.Popup? _colorPickerPopup;
    private ColorPickerPopup? _colorPickerControl;

    private static readonly Dictionary<char, char> AutoClosePairs = new()
    {
        { '(', ')' }, { '[', ']' }, { '{', '}' }, { '"', '"' }, { '\'', '\'' }
    };
    private static readonly HashSet<char> ClosingBrackets = new() { ')', ']', '}' };

    /// <summary>
    /// Pairs that wrap selected text when typed with an active selection.
    /// Mirrors VS Code's "surroundingPairs" from language-configuration.json.
    /// </summary>
    private static readonly Dictionary<char, char> SurroundingPairs = new()
    {
        { '(', ')' }, { '[', ']' }, { '{', '}' }, { '"', '"' }
    };

    public bool AutoCloseBrackets
    {
        get => _autoCloseBrackets;
        set => _autoCloseBrackets = value;
    }

    public static readonly StyledProperty<bool> StickyScrollEnabledProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(StickyScrollEnabled), defaultValue: true);

    public static readonly StyledProperty<string> TextProperty =
        AvaloniaProperty.Register<CodeEditorControl, string>(nameof(Text), defaultValue: "");

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(IsReadOnly), defaultValue: false);

    public static readonly StyledProperty<bool> ShowLineNumbersProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(ShowLineNumbers), defaultValue: true);

    public static readonly StyledProperty<bool> WordWrapProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(WordWrap), defaultValue: false);

    public static readonly StyledProperty<bool> BracketPairColorizationProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(BracketPairColorization), defaultValue: true);

    public static readonly StyledProperty<bool> SmoothScrollingProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(SmoothScrolling), defaultValue: true);

    public static readonly StyledProperty<double> EditorFontSizeProperty =
        AvaloniaProperty.Register<CodeEditorControl, double>(nameof(EditorFontSize), defaultValue: 14.0);

    public static readonly StyledProperty<string> EditorFontFamilyProperty =
        AvaloniaProperty.Register<CodeEditorControl, string>(nameof(EditorFontFamily),
            defaultValue: "Cascadia Code, Consolas, Courier New, monospace");

    public static readonly StyledProperty<bool> EnableFontLigaturesProperty =
        AvaloniaProperty.Register<CodeEditorControl, bool>(nameof(EnableFontLigatures), defaultValue: false);

    public static readonly StyledProperty<TextDocument?> DocumentProperty =
        AvaloniaProperty.Register<CodeEditorControl, TextDocument?>(nameof(Document));

    /// <summary>
    /// Gets or sets the TextDocument. When set, this document (with its undo history) is used directly.
    /// This is preferred over Text property for preserving undo across tab switches.
    /// </summary>
    public TextDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public string Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public bool ShowLineNumbers
    {
        get => GetValue(ShowLineNumbersProperty);
        set => SetValue(ShowLineNumbersProperty, value);
    }

    public bool WordWrap
    {
        get => GetValue(WordWrapProperty);
        set => SetValue(WordWrapProperty, value);
    }

    /// <summary>
    /// Gets or sets whether bracket pair colorization is enabled.
    /// When enabled, nested brackets are colored by depth (Gold, Violet, Cyan).
    /// </summary>
    public bool BracketPairColorization
    {
        get => GetValue(BracketPairColorizationProperty);
        set
        {
            SetValue(BracketPairColorizationProperty, value);
            _bracketPairColorizer.IsEnabled = value;
            _textEditor?.TextArea?.TextView?.Redraw();
        }
    }

    /// <summary>
    /// Gets or sets whether sticky scroll is enabled.
    /// When enabled, enclosing scope headers are pinned at the top of the editor during scrolling.
    /// </summary>
    public bool StickyScrollEnabled
    {
        get => GetValue(StickyScrollEnabledProperty);
        set => SetValue(StickyScrollEnabledProperty, value);
    }

    /// <summary>
    /// Gets or sets whether smooth scrolling is enabled.
    /// When enabled, mouse wheel scrolling is animated with easing instead of jumping instantly.
    /// </summary>
    public bool SmoothScrolling
    {
        get => GetValue(SmoothScrollingProperty);
        set => SetValue(SmoothScrollingProperty, value);
    }

    public double EditorFontSize
    {
        get => GetValue(EditorFontSizeProperty);
        set => SetValue(EditorFontSizeProperty, value);
    }

    public string EditorFontFamily
    {
        get => GetValue(EditorFontFamilyProperty);
        set => SetValue(EditorFontFamilyProperty, value);
    }

    /// <summary>
    /// Gets or sets whether font ligatures are enabled.
    /// When enabled, supported fonts (Cascadia Code, Fira Code, JetBrains Mono, etc.)
    /// will render character sequences like !=, ==, => as single ligature glyphs.
    /// </summary>
    public bool EnableFontLigatures
    {
        get => GetValue(EnableFontLigaturesProperty);
        set => SetValue(EnableFontLigaturesProperty, value);
    }

    /// <summary>
    /// Gets or sets whether trailing whitespace is trimmed when saving.
    /// </summary>
    public bool TrimTrailingWhitespaceOnSave
    {
        get => _trimTrailingWhitespaceOnSave;
        set => _trimTrailingWhitespaceOnSave = value;
    }

    public int CaretLine => _textEditor?.TextArea?.Caret?.Line ?? 1;
    public int CaretColumn => _textEditor?.TextArea?.Caret?.Column ?? 1;
    public int CaretOffset => _textEditor?.CaretOffset ?? 0;

    /// <summary>
    /// Gets or sets whether column (rectangular) selection mode is active.
    /// When enabled, all mouse and keyboard selections produce rectangular selections
    /// without requiring the Alt key to be held.
    /// Alt+click/drag always works for rectangular selection regardless of this setting.
    /// </summary>
    public bool IsColumnSelectionMode
    {
        get => _isColumnSelectionMode;
        set
        {
            if (_isColumnSelectionMode == value) return;
            _isColumnSelectionMode = value;

            if (_textEditor?.TextArea != null)
            {
                // When column mode is active, convert the current selection to rectangular
                // or clear to a simple caret position
                if (value && _textEditor.TextArea.Selection is not RectangleSelection
                    && !_textEditor.TextArea.Selection.IsEmpty)
                {
                    var start = _textEditor.TextArea.Selection.StartPosition;
                    var end = _textEditor.TextArea.Selection.EndPosition;
                    _textEditor.TextArea.Selection = new RectangleSelection(_textEditor.TextArea, start, end);
                }
            }

            ColumnSelectionModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Toggles column (rectangular) selection mode on/off.
    /// </summary>
    public void ToggleColumnSelectionMode()
    {
        IsColumnSelectionMode = !IsColumnSelectionMode;
    }

    /// <summary>
    /// Raised when column selection mode is toggled.
    /// </summary>
    public event EventHandler? ColumnSelectionModeChanged;

    /// <summary>
    /// Gets information about the current selection
    /// </summary>
    public SelectionInfo? GetSelectionInfo()
    {
        if (_textEditor == null) return null;

        var selection = _textEditor.TextArea.Selection;
        if (selection.IsEmpty)
            return null;

        var segment = selection.SurroundingSegment;
        var document = _textEditor.Document;

        var startLocation = document.GetLocation(segment.Offset);
        var endLocation = document.GetLocation(segment.EndOffset);

        return new SelectionInfo
        {
            StartLine = startLocation.Line,
            StartColumn = startLocation.Column,
            EndLine = endLocation.Line,
            EndColumn = endLocation.Column,
            SelectedText = _textEditor.SelectedText
        };
    }

    /// <summary>
    /// Gets the selected text only
    /// </summary>
    public string? GetSelectedText()
    {
        return _textEditor?.SelectedText;
    }

    /// <summary>
    /// Returns true if there is an active selection
    /// </summary>
    public bool HasSelection => _textEditor?.TextArea?.Selection?.IsEmpty == false;

    public event EventHandler? TextChanged;
    public event EventHandler? CaretPositionChanged;
    public event EventHandler<string>? AddToWatchRequested;
    public event EventHandler<DataTipRequestEventArgs>? DataTipRequested;
    public event EventHandler<CompletionRequestEventArgs>? CompletionRequested;
    public event EventHandler<int>? BreakpointToggled;
    public event EventHandler<int>? ConditionalBreakpointRequested;
    public event EventHandler<int>? LogpointRequested;
    public event EventHandler<int>? EditBreakpointRequested;
    public event EventHandler<int>? RemoveBreakpointRequested;
    public event EventHandler<int>? ToggleEnableBreakpointRequested;
    public event EventHandler? EditorReady;
    public event EventHandler? GoToDefinitionRequested;
    public event EventHandler? PeekDefinitionRequested;
    public event EventHandler? FindAllReferencesRequested;
    public event EventHandler? RenameSymbolRequested;
    public event EventHandler? CodeActionsRequested;
    public event EventHandler? FormatDocumentRequested;
    public event EventHandler<SignatureHelpRequestEventArgs>? SignatureHelpRequested;
    public event EventHandler<DocumentHighlightRequestEventArgs>? DocumentHighlightRequested;
    public event EventHandler<DocumentLinkClickedEventArgs>? DocumentLinkClicked;
    public event EventHandler? GoToLineRequested;
    public event EventHandler<FileDroppedEventArgs>? FileDropped;

    /// <summary>
    /// Returns true if the editor is fully initialized and ready for use
    /// </summary>
    public bool IsReady => _isInitialized && _textEditor != null;

    /// <summary>
    /// Initializes bookmark support for this editor
    /// </summary>
    public void InitializeBookmarks(IBookmarkService bookmarkService, string? filePath)
    {
        if (_textEditor == null || _bookmarkMargin != null) return;

        _bookmarkMargin = new BookmarkMargin(_textEditor, bookmarkService);
        _bookmarkMargin.SetFilePath(filePath);

        // Insert bookmark margin at the beginning (before line numbers)
        _textEditor.TextArea.LeftMargins.Insert(0, _bookmarkMargin);
    }

    /// <summary>
    /// Updates the file path for bookmark tracking
    /// </summary>
    public void UpdateBookmarkFilePath(string? filePath)
    {
        _bookmarkMargin?.SetFilePath(filePath);
    }

    /// <summary>
    /// Injects the LSP language service so folding ranges can be fetched from the server.
    /// When set, UpdateFoldings will prefer LSP-based ranges over the local regex strategy.
    /// </summary>
    public void SetLanguageService(ILanguageService? languageService, string? filePath)
    {
        _languageService = languageService;
        _documentFilePath = filePath;

        // Apply file-appropriate highlighting now that the path is known.
        // No-ops before OnInitialized (_textEditor is null); whichever hook
        // fires last wins — both orders end with the correct highlighting.
        SetHighlightingForFile(filePath);

        // Pick BasicLang vs C-style auto-indent for this file's language.
        SelectIndentationStrategy();

        // Gate inline color swatches by file language.
        SetColorGateFile(filePath);
    }

    /// <summary>
    /// Tells the inline color-swatch renderer which file this editor shows, so
    /// detection is gated by language (<see cref="TextMarkers.ColorMatchFinder.ClassifyFile"/>).
    /// Deliberately separate from <see cref="SetLanguageService"/>: split-view panes
    /// need the color gate WITHOUT gaining LSP behavior (folding/completion), so they
    /// call this directly and never touch <c>_documentFilePath</c>. Safe before
    /// OnInitialized (renderer not created yet) — creation replays the stored path,
    /// so whichever hook fires last wins.
    /// </summary>
    public void SetColorGateFile(string? filePath)
    {
        _colorGateFilePath = filePath;
        _inlineColorRenderer?.SetFile(filePath);
    }

    /// <summary>
    /// Sets the syntax highlighting for the editor based on the file extension.
    /// Checks TextMate grammars loaded from VS Code extensions first, then falls back
    /// to AvalonEdit built-in definitions, and finally to BasicLang highlighting.
    /// </summary>
    /// <param name="filePath">The file path to determine highlighting for.</param>
    public void SetHighlightingForFile(string? filePath)
    {
        if (_textEditor == null || string.IsNullOrEmpty(filePath))
            return;

        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext))
            return;

        // BasicLang files use the built-in highlighting
        if (ext.Equals(".bas", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".bl", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".basic", StringComparison.OrdinalIgnoreCase))
        {
            var basicLangDef = HighlightingManager.Instance.GetDefinition("BasicLang");
            if (basicLangDef != null)
            {
                _textEditor.SyntaxHighlighting = basicLangDef;
            }
            return;
        }

        // Check TextMate-derived definitions (from VS Code extensions)
        var definition = Highlighting.HighlightingLoader.GetDefinitionForExtension(ext);
        if (definition != null)
        {
            _textEditor.SyntaxHighlighting = definition;
            return;
        }

        // Fall back to AvalonEdit's built-in definitions
        var builtIn = HighlightingManager.Instance.GetDefinitionByExtension(ext);
        if (builtIn != null)
        {
            _textEditor.SyntaxHighlighting = builtIn;
            return;
        }

        // No highlighting found - clear it
        _textEditor.SyntaxHighlighting = null;
    }

    /// <summary>
    /// Gets the active language configuration for the current file, if one was loaded
    /// from a VS Code extension. Used for bracket matching, auto-close, and comments.
    /// </summary>
    public Highlighting.LanguageConfigurationData? GetActiveLanguageConfiguration()
    {
        if (string.IsNullOrEmpty(_documentFilePath))
            return null;

        var ext = Path.GetExtension(_documentFilePath);
        return Highlighting.HighlightingLoader.GetLanguageConfigurationForExtension(ext);
    }

    static CodeEditorControl()
    {
        // Task 2.3 — name the IntelliSense consumers so the Phase 3 settings-consumer contract test
        // can prove these dialog settings are actually wired (registered at type initialization, like
        // CodeEditorDocumentView). All four are read at point-of-use (live for free): autoComplete /
        // signatureHelp / delay here in the control; quickInfo in the MainWindowViewModel hover
        // handler (the control's hover timer also drives error tooltips, which must stay).
        SettingsConsumerRegistry.RegisterConsumer("intellisense.autoComplete", "CodeEditorControl.TriggerCompletion → gates auto (word/member) completion triggers; Ctrl+Space still works");
        SettingsConsumerRegistry.RegisterConsumer("intellisense.signatureHelp", "CodeEditorControl.TriggerSignatureHelp → gates the ( / , signature-help trigger");
        SettingsConsumerRegistry.RegisterConsumer("intellisense.delay", "CodeEditorControl.RestartCompletionDebounce → completion debounce interval");
        SettingsConsumerRegistry.RegisterConsumer("intellisense.quickInfo", "MainWindowViewModel hover handler → gates the LSP quick-info request");
    }

    public CodeEditorControl()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Provides the live settings store so IntelliSense gates (intellisense.autoComplete /
    /// signatureHelp / delay) can be read at point-of-use. Pushed in by the host alongside
    /// <see cref="SetLanguageService"/>.
    /// </summary>
    public void SetSettingsService(ISettingsService? settingsService)
    {
        _settingsService = settingsService;
    }

    /// <summary>
    /// True when auto (non-invoked) completion triggers are allowed. intellisense.autoComplete off
    /// suppresses the auto-popup while leaving explicit Ctrl+Space (Invoked) working. Static + pure
    /// for headless testing; a null service means "enabled" (the schema default).
    /// </summary>
    public static bool IsAutoCompleteEnabled(ISettingsService? settings)
        => settings == null || settings.Get("intellisense.autoComplete", true);

    /// <summary>
    /// True when signature help may be triggered. Static + pure for headless testing; a null service
    /// means "enabled" (the schema default).
    /// </summary>
    public static bool IsSignatureHelpEnabled(ISettingsService? settings)
        => settings == null || settings.Get("intellisense.signatureHelp", true);

    /// <summary>
    /// Resolves the completion debounce interval (ms) from intellisense.delay, clamped to 0..2000.
    /// Static + pure for headless testing. Falls back to the built-in
    /// <see cref="CompletionDebounceMilliseconds"/> when no service is set.
    /// </summary>
    public static int ResolveCompletionDelayMs(ISettingsService? settings)
    {
        if (settings == null) return (int)CompletionDebounceMilliseconds;

        var delay = settings.Get("intellisense.delay", 200);
        if (delay < 0) delay = 0;
        else if (delay > 2000) delay = 2000;
        return delay;
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _textEditor = this.FindControl<TextEditor>("TextEditor")!;

        // Initialize minimap
        _minimap = this.FindControl<MinimapControl>("Minimap");
        _minimap?.AttachEditor(_textEditor);

        // Initialize sticky scroll
        _stickyScroll = this.FindControl<StickyScrollControl>("StickyScroll");
        if (_stickyScroll != null)
        {
            _stickyScroll.AttachEditor(_textEditor);
            _stickyScroll.LineClicked += OnStickyScrollLineClicked;
        }

        // Initialize inline find/replace overlay
        _inlineFindReplace = this.FindControl<InlineFindReplaceControl>("InlineFindReplace");
        _inlineFindReplace?.AttachToEditor(_textEditor);
        if (_inlineFindReplace != null)
        {
            _inlineFindReplace.CloseRequested += (_, _) =>
            {
                _textEditor?.Focus();
            };
        }

        // Register syntax highlighting
        HighlightingLoader.RegisterHighlighting();

        // Apply file-appropriate highlighting when the document path is already
        // known (SetLanguageService may run before OnInitialized); otherwise
        // default to BasicLang (untitled documents).
        if (!string.IsNullOrEmpty(_documentFilePath))
        {
            SetHighlightingForFile(_documentFilePath);
        }
        else
        {
            var highlighting = HighlightingManager.Instance.GetDefinition("BasicLang");
            if (highlighting != null)
            {
                _textEditor.SyntaxHighlighting = highlighting;
            }
        }

        // Setup folding
        _foldingManager = FoldingManager.Install(_textEditor.TextArea);

        // Add click handler for fold margin
        _textEditor.TextArea.LeftMargins.CollectionChanged += (s, e) =>
        {
            foreach (var margin in _textEditor.TextArea.LeftMargins)
            {
                if (margin is FoldingMargin foldingMargin)
                {
                    foldingMargin.PointerPressed -= OnFoldingMarginPointerPressed;
                    foldingMargin.PointerPressed += OnFoldingMarginPointerPressed;
                }
            }
        };

        // Check existing margins
        foreach (var margin in _textEditor.TextArea.LeftMargins)
        {
            if (margin is FoldingMargin foldingMargin)
            {
                foldingMargin.PointerPressed += OnFoldingMarginPointerPressed;
            }
        }

        // Setup text marker service for error squiggles
        _textMarkerService = new TextMarkerService(_textEditor.Document);
        _textEditor.TextArea.TextView.LineTransformers.Add(_textMarkerService);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_textMarkerService);

        // Setup diagnostic gutter margin (error/warning/info icons)
        _diagnosticMargin = new DiagnosticMargin(_textEditor);
        _textEditor.TextArea.LeftMargins.Insert(0, _diagnosticMargin);

        // Setup bracket highlighter
        _textEditor.TextArea.TextView.LineTransformers.Add(_bracketHighlighter);

        // Setup bracket pair colorization (colors nested brackets by depth)
        _bracketPairColorizer.IsEnabled = BracketPairColorization;
        _bracketPairColorizer.Invalidate(_textEditor.Document);
        _textEditor.TextArea.TextView.LineTransformers.Add(_bracketPairColorizer);

        // Setup multi-cursor support
        _multiCursorManager = new MultiCursorManager(_textEditor);
        _multiCursorRenderer = new MultiCursorRenderer(_textEditor, _multiCursorManager);
        _multiCursorInputHandler = new MultiCursorInputHandler(_textEditor, _multiCursorManager);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_multiCursorRenderer);
        _multiCursorManager.CursorsChanged += OnMultiCursorsChanged;

        // Setup indentation guide renderer
        _indentationGuideRenderer = new IndentationGuideRenderer(_textEditor);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_indentationGuideRenderer);

        // Configure editor appearance
        ConfigureEditor();

        // Setup custom line number margin with current-line highlighting
        SetupCurrentLineNumberMargin();

        // Setup selection occurrence highlighter (highlights all matches of selected text)
        _selectionOccurrenceHighlighter = new TextMarkers.SelectionOccurrenceHighlighter(_textEditor);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_selectionOccurrenceHighlighter);

        // Subscribe to text changes
        _textEditor.TextChanged += OnEditorTextChanged;
        _textEditor.TextArea.Caret.PositionChanged += OnCaretPositionChanged;
        _textEditor.TextArea.Caret.PositionChanged += OnCaretPositionChangedForBrackets;
        _textEditor.TextArea.Caret.PositionChanged += OnCaretPositionChangedForLineNumbers;
        _textEditor.TextArea.Caret.PositionChanged += OnCaretPositionChangedForSignatureHelp;
        _textEditor.TextArea.Caret.PositionChanged += OnCaretPositionChangedForCompletion;
        _textEditor.TextArea.SelectionChanged += OnSelectionChangedForOccurrences;

        // Subscribe to input events for multi-cursor
        _textEditor.TextArea.PointerPressed += OnTextAreaPointerPressed;
        _textEditor.TextArea.PointerReleased += OnTextAreaPointerReleasedForColumnSelection;
        _textEditor.TextArea.KeyUp += OnTextAreaKeyUpForColumnSelection;
        _textEditor.TextArea.KeyDown += OnTextAreaKeyDown;
        _textEditor.TextArea.TextEntering += OnTextAreaTextEntering;
        _textEditor.TextArea.TextEntered += OnTextAreaTextEntered;

        // Listen at the TextEditor level for margin clicks (with tunneling)
        _textEditor.AddHandler(PointerPressedEvent, OnEditorPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // Enable drag-and-drop for text movement and file drops
        DragDrop.SetAllowDrop(_textEditor, true);
        DragDrop.SetAllowDrop(_textEditor.TextArea, true);
        _textEditor.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        _textEditor.AddHandler(DragDrop.DropEvent, OnDrop);

        // Setup folding update timer (debounced)
        EnsureFoldingUpdateTimer();

        // Setup hover timer for data tips (debounced)
        EnsureHoverTimer();

        // Subscribe to pointer move for hover detection
        _textEditor.TextArea.PointerMoved += OnTextAreaPointerMoved;
        _textEditor.TextArea.PointerExited += OnTextAreaPointerExited;

        // Setup smooth scrolling: intercept mouse wheel on the TextEditor
        _textEditor.AddHandler(PointerWheelChangedEvent, OnEditorPointerWheelChanged,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // Setup smooth scrolling timer
        EnsureSmoothScrollTimer();

        // Initialize scroll targets to current position
        _scrollCurrentY = _textEditor.TextArea.TextView.ScrollOffset.Y;
        _scrollCurrentX = _textEditor.TextArea.TextView.ScrollOffset.X;
        _scrollTargetY = _scrollCurrentY;
        _scrollTargetX = _scrollCurrentX;

        // Setup cursor fade animation renderer
        _cursorFadeRenderer = new CursorFadeRenderer(_textEditor);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_cursorFadeRenderer);

        // Setup inline color swatch renderer. Replay the file path in case
        // SetColorGateFile/SetLanguageService already ran before the renderer existed.
        _inlineColorRenderer = new TextMarkers.InlineColorRenderer(_textEditor);
        _inlineColorRenderer.SetFile(_colorGateFilePath);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_inlineColorRenderer);
        _inlineColorRenderer.ColorSwatchClicked += OnColorSwatchClicked;

        // Mark as initialized and apply any pending document/text from binding
        _isInitialized = true;

        // Prefer Document property (preserves undo history across tab switches)
        if (Document != null)
        {
            ApplyDocument(Document);
            _hasLoadedInitialText = true;
        }
        else if (!string.IsNullOrEmpty(Text))
        {
            // Only set text if it's different - this preserves undo when text matches
            if (_textEditor.Document.Text != Text)
            {
                _textEditor.Document.Text = Text;
                // Clear undo stack only for initial load
                _textEditor.Document.UndoStack.ClearAll();
            }
            _hasLoadedInitialText = true;
            UpdateFoldings();
        }

        // Notify that the editor is ready for use
        EditorReady?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Dock hosts (tab drag to another dock group, float/re-dock, panel
        // maximize/restore) detach and re-attach the same control instance.
        // OnDetachedFromVisualTree tears down timers and global event
        // subscriptions, so they must be re-established here. Every call
        // below is idempotent, which also makes the very first attach
        // (right after OnInitialized) and any double-attach safe.
        if (_isInitialized)
        {
            EnsureFoldingUpdateTimer();
            EnsureHoverTimer();
            EnsureSmoothScrollTimer();

            // Re-subscribe to theme changes (unsubscribe first so handlers
            // never stack) and re-apply colors in case the theme changed
            // while this editor was detached.
            EditorTheme.ThemeChanged -= OnEditorThemeChanged;
            EditorTheme.ThemeChanged += OnEditorThemeChanged;
            ApplyEditorThemeColors();

            // Resume the cursor fade animation stopped on detach.
            _cursorFadeRenderer?.Start();

            // Re-wire minimap and sticky scroll; their Attach methods detach
            // any previous subscriptions first, so this is re-entrant safe.
            if (_textEditor != null)
            {
                _minimap?.AttachEditor(_textEditor);
                _stickyScroll?.AttachEditor(_textEditor);
            }
        }

        // When using Document binding, the Document carries the undo history
        // and is the source of truth. Don't touch it on reattach.
        if (Document != null)
        {
            // Just refresh the display
            UpdateFoldings();
            return;
        }

        // Fallback for Text-only binding (legacy mode)
        if (_textEditor != null && !string.IsNullOrEmpty(Text))
        {
            if (_textEditor.Document.Text != Text)
            {
                _textEditor.Document.Text = Text;
                UpdateFoldings();
            }
        }
    }

    /// <summary>
    /// Creates the debounced folding-update timer if it does not already exist.
    /// Called from OnInitialized and again from OnAttachedToVisualTree because
    /// OnDetachedFromVisualTree disposes the timer (the docking system can
    /// detach and re-attach the same editor instance).
    /// </summary>
    private void EnsureFoldingUpdateTimer()
    {
        if (_foldingUpdateTimer != null)
            return;

        _foldingUpdateTimer = new System.Timers.Timer(500);
        _foldingUpdateTimer.Elapsed += (s, e) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(UpdateFoldings);
        };
        _foldingUpdateTimer.AutoReset = false;
    }

    /// <summary>
    /// Creates the debounced hover (data tip) timer if it does not already exist.
    /// See <see cref="EnsureFoldingUpdateTimer"/> for why this is re-run on attach.
    /// </summary>
    private void EnsureHoverTimer()
    {
        if (_hoverTimer != null)
            return;

        _hoverTimer = new System.Timers.Timer(500);
        _hoverTimer.Elapsed += OnHoverTimerElapsed;
        _hoverTimer.AutoReset = false;
    }

    /// <summary>
    /// Creates the smooth-scroll animation timer if it does not already exist.
    /// See <see cref="EnsureFoldingUpdateTimer"/> for why this is re-run on attach.
    /// </summary>
    private void EnsureSmoothScrollTimer()
    {
        if (_smoothScrollTimer != null)
            return;

        _smoothScrollTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(SmoothScrollInterval)
        };
        _smoothScrollTimer.Tick += OnSmoothScrollTick;
    }

    /// <summary>
    /// Apply a new TextDocument to the editor, updating all dependent services
    /// </summary>
    private void ApplyDocument(TextDocument newDocument)
    {
        if (_textEditor == null || newDocument == null) return;

        // Uninstall folding from old document
        if (_foldingManager != null)
        {
            try { FoldingManager.Uninstall(_foldingManager); }
            catch (Exception) { /* Ignore */ }
        }

        // Set the new document
        _textEditor.Document = newDocument;

        // Reinstall folding on new document
        _foldingManager = FoldingManager.Install(_textEditor.TextArea);

        // Update text marker service for new document
        if (_textMarkerService != null)
        {
            try
            {
                _textEditor.TextArea.TextView.LineTransformers.Remove(_textMarkerService);
                _textEditor.TextArea.TextView.BackgroundRenderers.Remove(_textMarkerService);
            }
            catch (Exception) { /* Ignore */ }
        }
        _textMarkerService = new TextMarkerService(_textEditor.Document);
        _textEditor.TextArea.TextView.LineTransformers.Add(_textMarkerService);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_textMarkerService);

        // Update inline find/replace renderer for new document
        _inlineFindReplace?.OnDocumentChanged();

        // Force visual refresh to display the document content
        _textEditor.TextArea.TextView.Redraw();
        UpdateFoldings();
    }

    /// <summary>
    /// Sets a shared TextDocument, preserving its undo history.
    /// Call this after the editor is ready to enable undo across tab switches.
    /// </summary>
    public void SetSharedDocument(TextDocument sharedDocument)
    {
        if (_textEditor == null || sharedDocument == null) return;

        // Apply the shared document directly to the inner TextEditor
        _textEditor.Document = sharedDocument;

        // Reinstall folding for the new document
        if (_foldingManager != null)
        {
            try { FoldingManager.Uninstall(_foldingManager); }
            catch (Exception) { /* Ignore */ }
        }
        _foldingManager = FoldingManager.Install(_textEditor.TextArea);

        // Update text marker service
        if (_textMarkerService != null)
        {
            try
            {
                _textEditor.TextArea.TextView.LineTransformers.Remove(_textMarkerService);
                _textEditor.TextArea.TextView.BackgroundRenderers.Remove(_textMarkerService);
            }
            catch (Exception) { /* Ignore */ }
        }
        _textMarkerService = new TextMarkerService(_textEditor.Document);
        _textEditor.TextArea.TextView.LineTransformers.Add(_textMarkerService);
        _textEditor.TextArea.TextView.BackgroundRenderers.Add(_textMarkerService);

        _hasLoadedInitialText = true;

        // Force visual refresh
        _textEditor.TextArea.TextView.Redraw();
        UpdateFoldings();
    }

    private void OnTextAreaPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Check if click is in the fold margin area (left side before line numbers)
        if (_textEditor == null) return;

        try
        {
            var point = e.GetCurrentPoint(_textEditor.TextArea);

            // Handle Ctrl+Click for document links and Go to Definition
            if (point.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                var textView = _textEditor.TextArea.TextView;
                var pos = textView.GetPositionFloor(point.Position + textView.ScrollOffset);
                if (pos.HasValue)
                {
                    // Check if click is on a document link first
                    var link = GetDocumentLinkAt(pos.Value.Line, pos.Value.Column);
                    if (link != null)
                    {
                        DocumentLinkClicked?.Invoke(this, new DocumentLinkClickedEventArgs(link.Target, link.Tooltip));
                        e.Handled = true;
                        return;
                    }

                    // Move caret to clicked position first
                    _textEditor.TextArea.Caret.Position = pos.Value;
                    // Trigger go to definition
                    GoToDefinitionRequested?.Invoke(this, EventArgs.Empty);
                    e.Handled = true;
                    return;
                }
            }

            if (point.Properties.IsLeftButtonPressed && !_isUpdatingFoldings && !_isFoldingInProgress)
            {
                // The fold margin is typically the first ~12 pixels on the left
                // Line number margin comes after that
                var textView = _textEditor.TextArea.TextView;
                var leftMarginWidth = GetLeftMarginWidth();

                if (point.Position.X < leftMarginWidth)
                {
                    // Click is in margin area - check for fold toggle
                    var visualLine = textView.GetVisualLineFromVisualTop(point.Position.Y + textView.ScrollOffset.Y);
                    if (visualLine != null && _foldingManager != null)
                    {
                        var lineStartOffset = visualLine.FirstDocumentLine.Offset;
                        var lineEndOffset = visualLine.FirstDocumentLine.EndOffset;

                        // Validate offsets
                        if (lineStartOffset >= 0 && lineEndOffset <= _textEditor.Document.TextLength)
                        {
                            var allFoldings = _foldingManager.AllFoldings?.ToList();
                            var folding = _foldingManager.GetFoldingsContaining(lineStartOffset).FirstOrDefault()
                                       ?? allFoldings?.FirstOrDefault(f =>
                                           f.StartOffset >= lineStartOffset && f.StartOffset <= lineEndOffset);

                            if (folding != null)
                            {
                                folding.IsFolded = !folding.IsFolded;
                                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                                {
                                    try { textView?.Redraw(); }
                                    catch (Exception) { /* Ignore */ }
                                });
                                e.Handled = true;
                                return;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error in text area pointer pressed: {ex.Message}");
        }

        _multiCursorInputHandler?.HandlePointerPressed(e);
    }

    /// <summary>
    /// After a mouse selection completes, convert to rectangular selection if column mode is active.
    /// </summary>
    private void OnTextAreaPointerReleasedForColumnSelection(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isColumnSelectionMode || _textEditor?.TextArea == null) return;
        ConvertToRectangularSelectionIfNeeded();
    }

    /// <summary>
    /// After a keyboard selection (Shift+Arrow), convert to rectangular selection if column mode is active.
    /// </summary>
    private void OnTextAreaKeyUpForColumnSelection(object? sender, KeyEventArgs e)
    {
        if (!_isColumnSelectionMode || _textEditor?.TextArea == null) return;

        // Only act on shift+arrow key combinations that produce selections
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            switch (e.Key)
            {
                case Key.Up:
                case Key.Down:
                case Key.Left:
                case Key.Right:
                case Key.Home:
                case Key.End:
                case Key.PageUp:
                case Key.PageDown:
                    ConvertToRectangularSelectionIfNeeded();
                    break;
            }
        }
    }

    /// <summary>
    /// Converts the current normal selection to a rectangular selection if column mode is active.
    /// </summary>
    private void ConvertToRectangularSelectionIfNeeded()
    {
        if (_textEditor?.TextArea == null) return;
        var selection = _textEditor.TextArea.Selection;
        if (selection.IsEmpty || selection is RectangleSelection) return;

        try
        {
            var start = selection.StartPosition;
            var end = selection.EndPosition;
            _textEditor.TextArea.Selection = new RectangleSelection(_textEditor.TextArea, start, end);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error converting to rectangular selection: {ex.Message}");
        }
    }

    private double GetLeftMarginWidth()
    {
        double width = 0;
        foreach (var margin in _textEditor!.TextArea.LeftMargins)
        {
            width += margin.Bounds.Width;
        }
        return width;
    }

    private void OnEditorPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_textEditor == null || _foldingManager == null || _isUpdatingFoldings || _isFoldingInProgress) return;

        try
        {
            var point = e.GetCurrentPoint(_textEditor);
            if (!point.Properties.IsLeftButtonPressed) return;

            // Check if click is in the fold margin area (first ~15 pixels)
            if (point.Position.X >= 0 && point.Position.X < 15)
            {
                var textView = _textEditor.TextArea.TextView;
                var visualLine = textView.GetVisualLineFromVisualTop(point.Position.Y + textView.ScrollOffset.Y);
                if (visualLine != null)
                {
                    var lineStartOffset = visualLine.FirstDocumentLine.Offset;
                    var lineEndOffset = visualLine.FirstDocumentLine.EndOffset;

                    // Validate offsets
                    if (lineStartOffset >= 0 && lineEndOffset <= _textEditor.Document.TextLength)
                    {
                        var allFoldings = _foldingManager.AllFoldings?.ToList();
                        var folding = _foldingManager.GetFoldingsContaining(lineStartOffset).FirstOrDefault()
                                   ?? allFoldings?.FirstOrDefault(f =>
                                       f.StartOffset >= lineStartOffset && f.StartOffset <= lineEndOffset);

                        if (folding != null)
                        {
                            folding.IsFolded = !folding.IsFolded;
                            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            {
                                try { textView?.Redraw(); }
                                catch (Exception) { /* Ignore */ }
                            });
                            e.Handled = true;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error in editor pointer pressed: {ex.Message}");
        }
    }

    private bool _isFoldingInProgress;

    private void OnFoldingMarginPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Prevent re-entrancy or clicks during folding update
        if (_isFoldingInProgress || _isUpdatingFoldings) return;

        try
        {
            _isFoldingInProgress = true;

            if (_foldingManager == null || _textEditor == null || sender == null) return;

            var point = e.GetCurrentPoint((Avalonia.Visual)sender);
            if (!point.Properties.IsLeftButtonPressed) return;

            // Get the visual line at the click position
            var textView = _textEditor.TextArea?.TextView;
            if (textView == null || !textView.VisualLinesValid) return;

            var visualLine = textView.GetVisualLineFromVisualTop(point.Position.Y + textView.ScrollOffset.Y);

            if (visualLine?.FirstDocumentLine != null)
            {
                var lineStartOffset = visualLine.FirstDocumentLine.Offset;
                var lineEndOffset = visualLine.FirstDocumentLine.EndOffset;

                // Validate offsets
                if (lineStartOffset < 0 || lineEndOffset > _textEditor.Document.TextLength) return;

                // Find folding at this line - use ToList() to avoid collection modification issues
                var allFoldings = _foldingManager.AllFoldings?.ToList();
                if (allFoldings == null) return;

                var folding = _foldingManager.GetFoldingsContaining(lineStartOffset).FirstOrDefault()
                           ?? allFoldings.FirstOrDefault(f =>
                               f.StartOffset >= lineStartOffset && f.StartOffset <= lineEndOffset);

                if (folding != null)
                {
                    folding.IsFolded = !folding.IsFolded;
                    // Use dispatcher to avoid issues during event handling
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        try { textView?.Redraw(); }
                        catch (Exception) { /* Ignore redraw errors */ }
                    });
                    e.Handled = true;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error in folding margin click: {ex.Message}");
        }
        finally
        {
            _isFoldingInProgress = false;
        }
    }

    private void OnTextAreaKeyDown(object? sender, KeyEventArgs e)
    {
        // Handle Tab for snippet expansion: if no completion window is open and current word
        // matches a snippet prefix exactly, expand the snippet instead of inserting a tab
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None && !IsCompletionWindowOpen)
        {
            if (TryExpandSnippet())
            {
                e.Handled = true;
                return;
            }
        }

        // Handle Ctrl+F to open inline Find bar
        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            ShowInlineFind();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+H to open inline Find & Replace bar
        if (e.Key == Key.H && e.KeyModifiers == KeyModifiers.Control)
        {
            ShowInlineFindReplace();
            e.Handled = true;
            return;
        }

        // Escape ends the completion session: both a pending one (request in
        // flight, no window yet) and one whose window is open (AvaloniaEdit
        // closes the window itself) — so a late response can never (re)open
        // the popup after the user dismissed it.
        if (e.Key == Key.Escape && _completionSession.State != CompletionSession.SessionState.None)
        {
            _completionSession.End();
            CancelCompletionDebounce();
            // Not marking handled: Escape may also close other UI.
        }

        // Up/Down cycles signature-help overloads while the popup shows
        // multiple signatures (and no completion window owns the keys)
        if (_signatureHelpPopup?.IsOpen == true && !IsCompletionWindowOpen
            && _signatureHelpData != null && _signatureHelpData.Signatures.Count > 1
            && (e.Key == Key.Up || e.Key == Key.Down) && e.KeyModifiers == KeyModifiers.None)
        {
            var count = _signatureHelpData.Signatures.Count;
            _signatureHelpActiveSignature = e.Key == Key.Down
                ? (_signatureHelpActiveSignature + 1) % count
                : (_signatureHelpActiveSignature - 1 + count) % count;
            RenderSignatureHelp();
            e.Handled = true;
            return;
        }

        // Handle Escape to close inline Find bar
        if (e.Key == Key.Escape && _inlineFindReplace?.IsVisible == true)
        {
            _inlineFindReplace.CloseFindBar();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Space for code completion
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
        {
            TriggerCompletion();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+M to toggle folding at current line
        if (e.Key == Key.M && e.KeyModifiers == KeyModifiers.Control)
        {
            ToggleFoldAtCaret();
            e.Handled = true;
            return;
        }

        // Handle Shift+F9 to add to watch
        if (e.Key == Key.F9 && e.KeyModifiers == KeyModifiers.Shift)
        {
            RequestAddToWatch();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+D to duplicate line
        if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control)
        {
            DuplicateLine();
            e.Handled = true;
            return;
        }

        // Handle Shift+Alt+Up to copy line up (must be before Alt+Up)
        if (e.Key == Key.Up && e.KeyModifiers == (KeyModifiers.Shift | KeyModifiers.Alt))
        {
            CopyLineUp();
            e.Handled = true;
            return;
        }

        // Handle Shift+Alt+Down to copy line down (must be before Alt+Down)
        if (e.Key == Key.Down && e.KeyModifiers == (KeyModifiers.Shift | KeyModifiers.Alt))
        {
            CopyLineDown();
            e.Handled = true;
            return;
        }

        // Handle Alt+Up to move line up
        if (e.Key == Key.Up && e.KeyModifiers == KeyModifiers.Alt)
        {
            MoveLineUp();
            e.Handled = true;
            return;
        }

        // Handle Alt+Down to move line down
        if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt)
        {
            MoveLineDown();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Shift+K to delete line
        if (e.Key == Key.K && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            DeleteLine();
            e.Handled = true;
            return;
        }

        // Handle F12 to go to definition
        if (e.Key == Key.F12 && e.KeyModifiers == KeyModifiers.None)
        {
            GoToDefinitionRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Alt+F12 for peek definition
        if (e.Key == Key.F12 && e.KeyModifiers == KeyModifiers.Alt)
        {
            PeekDefinitionRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Shift+F12 to find all references
        if (e.Key == Key.F12 && e.KeyModifiers == KeyModifiers.Shift)
        {
            FindAllReferencesRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle F2 to rename symbol
        if (e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None)
        {
            RenameSymbolRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Ctrl+. for code actions (quick fixes)
        if (e.Key == Key.OemPeriod && e.KeyModifiers == KeyModifiers.Control)
        {
            CodeActionsRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Shift+F for format document
        if (e.Key == Key.F && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            FormatDocumentRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Alt+Z to toggle word wrap
        if (e.Key == Key.Z && e.KeyModifiers == KeyModifiers.Alt)
        {
            WordWrap = !WordWrap;
            e.Handled = true;
            return;
        }

        // Handle Ctrl+G for Go to Line
        if (e.Key == Key.G && e.KeyModifiers == KeyModifiers.Control)
        {
            GoToLineRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // Handle Ctrl+/ to toggle line comment
        if (e.Key == Key.Oem2 && e.KeyModifiers == KeyModifiers.Control)
        {
            ToggleLineComment();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Shift+\ to go to matching bracket
        if (e.Key == Key.OemPipe && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            GoToBracket();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+J to join lines
        if (e.Key == Key.J && e.KeyModifiers == KeyModifiers.Control)
        {
            JoinLines();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Shift+U to transform selection to uppercase
        if (e.Key == Key.U && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            TransformToUpperCase();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+U to transform selection to lowercase
        if (e.Key == Key.U && e.KeyModifiers == KeyModifiers.Control)
        {
            TransformToLowerCase();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Enter to insert line below
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control)
        {
            InsertLineBelow();
            e.Handled = true;
            return;
        }

        // Handle Ctrl+Shift+Enter to insert line above
        if (e.Key == Key.Enter && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            InsertLineAbove();
            e.Handled = true;
            return;
        }

        // Handle Enter — language-specific block behavior.
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            if (Core.Utilities.LanguageFileTypes.IsCppSourceFile(_documentFilePath))
            {
                // C-style: pressing Enter between { and } opens an indented body line.
                // Deliberately does NOT run TryAutoInsertEndBlock — the VB End/Next/Loop
                // keywords wrongly matched C++ for/while/class/try/do lines.
                if (TryExpandBraceBlock())
                {
                    e.Handled = true;
                    return;
                }
            }
            else
            {
                // BasicLang (and other non-C++ files): auto-insert the matching End block
                // (Sub/End Sub, etc.). Scheduled after the default Enter handling
                // (which inserts the newline and applies indentation).
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    TryAutoInsertEndBlock();
                }, Avalonia.Threading.DispatcherPriority.Background);
            }
        }

        // Handle Backspace to delete empty auto-close pairs
        if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None && _autoCloseBrackets)
        {
            if (DeleteEmptyPair())
            {
                e.Handled = true;
                return;
            }
        }

        // Handle Backspace dismissing the completion session when the typed
        // word is fully deleted (both the open window and a pending request)
        if (e.Key == Key.Back &&
            (_completionWindow != null || _completionSession.State == CompletionSession.SessionState.Requested))
        {
            // Schedule check after the backspace is processed
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var prefix = GetCurrentWordPrefix();
                if (string.IsNullOrEmpty(prefix))
                {
                    _completionWindow?.Close();
                    _completionSession.End();
                    CancelCompletionDebounce();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        _multiCursorInputHandler?.HandleKeyDown(e);
    }

    private void OnTextAreaTextEntering(object? sender, TextInputEventArgs e)
    {
        // Typed-character behavior while the completion window is open.
        // Server items are frequently block SNIPPETS ('For' carries a whole
        // For...Next body, methods carry "Name($0)"), so ordinary typing must
        // never commit them: only '.' and '(' commit — inserting the selected
        // item's identifier WORD only, never the snippet body — and every
        // other non-identifier char (space, '=', ...) closes the window
        // WITHOUT committing. Enter/Tab keep full snippet-commit semantics
        // via AvaloniaEdit's own completion list handling.
        if (_completionWindow != null && e.Text?.Length == 1)
        {
            switch (CompletionCommitRules.GetActionForTypedChar(e.Text[0]))
            {
                case CompletionCommitRules.TypedCharAction.CommitWord:
                    var commitWord = GetSelectedCompletionCommitWord();
                    if (commitWord != null)
                    {
                        // "Console.WriteL" + '(' => "WriteLine" + the '(' the
                        // user typed; "name" + '.' => "name" + '.'
                        CommitCompletionWord(commitWord);
                    }
                    else
                    {
                        // Selected item has no identifier-like word (e.g.
                        // "If...Else"): a typed char never commits it.
                        _completionWindow.Close();
                    }
                    break;

                case CompletionCommitRules.TypedCharAction.CloseWithoutCommit:
                    // 'For' + space => "For " — the word stays as typed.
                    _completionWindow.Close();
                    break;
            }
            // Deliberately NOT handled: the typed character itself inserts
            // normally after the commit/close.
        }

        // Surround selected text with matching pairs (VS Code-style surrounding
        // pairs). Never fires while a snippet is in placeholder mode (stacked
        // input handler active): the "selection" is then the placeholder the
        // user is expected to TYPE OVER — wrapping it in ()/"" would corrupt
        // the snippet (e.g. "WriteLine((value))" after an Enter-commit + '(').
        if (!string.IsNullOrEmpty(e.Text) && e.Text.Length == 1
            && _textEditor?.TextArea?.Selection != null
            && !_textEditor.TextArea.Selection.IsEmpty
            && _textEditor.TextArea.StackedInputHandlers.IsEmpty
            && SurroundingPairs.TryGetValue(e.Text[0], out var closingPair))
        {
            var selection = _textEditor.TextArea.Selection;
            var segment = selection.SurroundingSegment;
            var selectedText = _textEditor.SelectedText;
            var document = _textEditor.Document;

            // Wrap selection: replace "text" with "(text)" etc.
            var wrapped = e.Text[0] + selectedText + closingPair;
            document.BeginUpdate();
            try
            {
                document.Replace(segment.Offset, segment.Length, wrapped);
                // Select the inner text (between the pair chars)
                _textEditor.Select(segment.Offset + 1, selectedText.Length);
            }
            finally
            {
                document.EndUpdate();
            }
            e.Handled = true;
            return;
        }

        // Skip-over closing brackets if the next char is already that bracket
        if (_autoCloseBrackets && !string.IsNullOrEmpty(e.Text) && e.Text.Length == 1
            && ClosingBrackets.Contains(e.Text[0]) && _textEditor?.Document != null)
        {
            var offset = _textEditor.CaretOffset;
            if (offset < _textEditor.Document.TextLength
                && _textEditor.Document.GetCharAt(offset) == e.Text[0])
            {
                // Skip over the existing closing bracket
                _textEditor.CaretOffset = offset + 1;
                e.Handled = true;
                return;
            }
        }

        // Skip-over closing quote if next char matches
        if (_autoCloseBrackets && !string.IsNullOrEmpty(e.Text) && e.Text.Length == 1
            && (e.Text[0] == '"') && _textEditor?.Document != null)
        {
            var offset = _textEditor.CaretOffset;
            if (offset < _textEditor.Document.TextLength
                && _textEditor.Document.GetCharAt(offset) == e.Text[0])
            {
                _textEditor.CaretOffset = offset + 1;
                e.Handled = true;
                return;
            }
        }

        _multiCursorInputHandler?.HandleTextInput(e);

        // Auto-trigger completion when typing a dot (for member access).
        // A '.' always starts a fresh session/request (VS Code behavior).
        if (e.Text == ".")
        {
            CancelCompletionDebounce();
            // End any previous word session NOW, synchronously: its in-flight
            // response must never open a popup positioned after the dot (the
            // deferred member trigger below runs at Background priority, so a
            // stale response could otherwise sneak in first).
            _completionSession.End();
            // Schedule completion trigger after the dot is inserted
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                TriggerCompletion(CompletionSession.CompletionTriggerKind.MemberAccess);
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
        // Auto-trigger signature help when typing ( or ,
        else if (e.Text == "(" || e.Text == ",")
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                TriggerSignatureHelp();
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
        // Dismiss signature help when typing )
        else if (e.Text == ")")
        {
            DismissSignatureHelp();
        }
        // Identifier characters: refilter in place while a session is active,
        // otherwise start a new session from the FIRST character ('_' included).
        else if (!string.IsNullOrEmpty(e.Text) && e.Text.Length == 1
                 && (char.IsLetterOrDigit(e.Text[0]) || e.Text[0] == '_'))
        {
            // While the completion window is open (or its one request is in
            // flight) NO new LSP request is fired — AvaloniaEdit's
            // CompletionList refilters the cached full list in place as the
            // document changes.
            if (IsCompletionWindowOpen || _completionSession.HasPendingRequest)
            {
                return;
            }

            // Schedule check after the character is inserted
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (IsCompletionWindowOpen || _completionSession.HasPendingRequest)
                {
                    return;
                }

                var prefix = GetCurrentWordPrefix();
                // Trigger from the first identifier char of a word, but not
                // when the word starts with a digit (numeric literals).
                if (!string.IsNullOrEmpty(prefix) && (char.IsLetter(prefix[0]) || prefix[0] == '_'))
                {
                    RestartCompletionDebounce();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// (Re)starts the word-trigger debounce so fast typing coalesces into a
    /// single completion request once the user pauses briefly.
    /// </summary>
    private void RestartCompletionDebounce()
    {
        if (_completionDebounceTimer == null)
        {
            _completionDebounceTimer = new DispatcherTimer();
            _completionDebounceTimer.Tick += OnCompletionDebounceTick;
        }

        // intellisense.delay — read at use so a change to the debounce takes effect on the next
        // keystroke with no subscription (clamped 0..2000; falls back to the built-in 120 ms).
        _completionDebounceTimer.Interval =
            TimeSpan.FromMilliseconds(ResolveCompletionDelayMs(_settingsService));

        _completionDebounceTimer.Stop();
        _completionDebounceTimer.Start();
    }

    private void OnCompletionDebounceTick(object? sender, EventArgs e)
    {
        _completionDebounceTimer?.Stop();

        if (IsCompletionWindowOpen || _completionSession.HasPendingRequest)
        {
            return;
        }

        var prefix = GetCurrentWordPrefix();
        if (!string.IsNullOrEmpty(prefix) && (char.IsLetter(prefix[0]) || prefix[0] == '_'))
        {
            TriggerCompletion(CompletionSession.CompletionTriggerKind.Word);
        }
    }

    private void CancelCompletionDebounce()
    {
        _completionDebounceTimer?.Stop();
    }

    /// <summary>
    /// Get the current word being typed (prefix before cursor)
    /// </summary>
    private string? GetCurrentWordPrefix()
    {
        if (_textEditor?.Document == null) return null;

        var offset = _textEditor.CaretOffset;
        if (offset <= 0) return null;

        var document = _textEditor.Document;
        int start = offset;

        // Walk backwards to find the start of the word
        while (start > 0)
        {
            char c = document.GetCharAt(start - 1);
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                start--;
            }
            else
            {
                break;
            }
        }

        if (start == offset) return null;

        return document.GetText(start, offset - start);
    }

    private void OnMultiCursorsChanged(object? sender, EventArgs e)
    {
        _textEditor?.TextArea.TextView.Redraw();
    }

    private void ConfigureEditor()
    {
        // Apply theme-aware colors
        ApplyEditorThemeColors();

        // Subscribe to theme changes
        EditorTheme.ThemeChanged += OnEditorThemeChanged;

        // Configure options
        _textEditor.Options.EnableRectangularSelection = true;
        _textEditor.Options.EnableHyperlinks = true;
        _textEditor.Options.EnableEmailHyperlinks = false;
        _textEditor.Options.EnableTextDragDrop = true;
        _textEditor.Options.ShowTabs = false;
        _textEditor.Options.ShowSpaces = false;
        _textEditor.Options.ShowEndOfLine = false;
        _textEditor.Options.HighlightCurrentLine = true;
        _textEditor.Options.IndentationSize = 4;
        _textEditor.Options.ConvertTabsToSpaces = true;

        // Smart indentation, chosen by file language (BasicLang keywords vs C-style braces).
        SelectIndentationStrategy();

        // Apply initial font ligature setting
        ApplyFontLigatures(EnableFontLigatures);
    }

    /// <summary>
    /// Applies or removes font ligature support on the text editor.
    /// Avalonia 11 enables ligatures by default in its text rendering pipeline.
    /// To disable ligatures, we switch to a "noligs" font family variant string
    /// that tells the shaper to suppress the 'liga' and 'clig' features.
    /// AvaloniaEdit does not expose a direct ligature toggle, so we control this
    /// by setting a custom FontFeatures string on the TextArea's TextView.
    /// </summary>
    private void ApplyFontLigatures(bool enable)
    {
        if (_textEditor?.TextArea?.TextView == null)
            return;

        try
        {
            // In Avalonia 11, ligatures are on by default when the font supports them.
            // We re-apply the font family to force the text shaper to pick up the change.
            // The actual ligature control is done via the font family string:
            // Appending "#NoLig" does not work in Avalonia, so we use a different approach.
            //
            // AvaloniaEdit's TextView inherits from Avalonia.Controls.Control which has
            // the FontFeatures attached property in Avalonia 11.2+. For 11.1 we store
            // the setting and re-apply the font family which triggers a re-render.
            // Ligatures are rendered by the HarfBuzz shaper when the font supports them.
            //
            // For Avalonia 11.1: Ligatures are always rendered if the font has them.
            // We store the preference so that when Avalonia is updated to 11.2+ where
            // FontFeatures is available, we can apply "liga=0,clig=0" to disable them.

            _fontLigaturesEnabled = enable;

            // Force a re-render of all text by resetting the font family
            var currentFamily = _textEditor.FontFamily?.Name ?? EditorFontFamily;
            _textEditor.FontFamily = new FontFamily(currentFamily);
            _textEditor.TextArea.TextView.Redraw();
        }
        catch
        {
            // Font ligature application is non-critical
        }
    }

    private bool _fontLigaturesEnabled;

    /// <summary>
    /// Applies theme colors to the editor surface. Called on init and when the theme changes.
    /// </summary>
    private void ApplyEditorThemeColors()
    {
        _textEditor.Background = new SolidColorBrush(EditorTheme.Background);
        _textEditor.Foreground = new SolidColorBrush(EditorTheme.Foreground);

        // Line number styling
        _textEditor.LineNumbersForeground = new SolidColorBrush(EditorTheme.LineNumbersForeground);

        // Current line highlighting
        _textEditor.TextArea.TextView.CurrentLineBackground = new SolidColorBrush(EditorTheme.CurrentLineBackground);
        _textEditor.TextArea.TextView.CurrentLineBorder = new Pen(new SolidColorBrush(EditorTheme.CurrentLineBackground));

        // Selection colors
        _textEditor.TextArea.SelectionBrush = new SolidColorBrush(EditorTheme.SelectionBackground);
        _textEditor.TextArea.SelectionForeground = null; // Keep text color

        // Refresh the text view
        _textEditor.TextArea.TextView.Redraw();
    }

    private void OnEditorThemeChanged(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ApplyEditorThemeColors();

            // Update custom line number margin colors
            _currentLineNumberMargin?.UpdateThemeColors();

            // Re-apply syntax highlighting with theme-appropriate colors
            // Try file-specific highlighting first, then fall back to BasicLang
            if (!string.IsNullOrEmpty(_documentFilePath))
            {
                SetHighlightingForFile(_documentFilePath);
            }
            else
            {
                var highlighting = HighlightingManager.Instance.GetDefinition("BasicLang");
                if (highlighting != null)
                {
                    _textEditor.SyntaxHighlighting = highlighting;
                }
            }
        });
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        // Update Text property but prevent feedback loop that clears undo
        _isUpdatingTextFromEditor = true;
        try
        {
            SetCurrentValue(TextProperty, _textEditor.Text);
        }
        finally
        {
            _isUpdatingTextFromEditor = false;
        }

        TextChanged?.Invoke(this, EventArgs.Empty);

        // Rebuild bracket pair colorization depth map
        _bracketPairColorizer.Invalidate(_textEditor.Document);

        // Restart folding update timer
        _foldingUpdateTimer?.Stop();
        _foldingUpdateTimer?.Start();

        // Request debounced semantic token refresh
        RequestSemanticTokenRefresh();
    }

    private void OnCaretPositionChanged(object? sender, EventArgs e)
    {
        CaretPositionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaretPositionChangedForBrackets(object? sender, EventArgs e)
    {
        _bracketHighlighter.UpdateBracketHighlight(_textEditor.Document, _textEditor.CaretOffset);
        _textEditor.TextArea.TextView.Redraw();
    }

    private void OnCaretPositionChangedForLineNumbers(object? sender, EventArgs e)
    {
        _currentLineNumberMargin?.InvalidateLineNumbers();
    }

    /// <summary>
    /// Dismisses a pending (windowless) completion session when the caret
    /// moves in a way that is NOT continued typing at the request position —
    /// a mouse click further along the line, Home/End, arrows, a typed '.'
    /// etc. Without this, a late LSP response opens the popup wherever the
    /// user navigated to (and Enter could then silently replace the word
    /// under the caret). The open-window case is handled by the
    /// CompletionWindow itself.
    /// </summary>
    private void OnCaretPositionChangedForCompletion(object? sender, EventArgs e)
    {
        if (_completionSession.State != CompletionSession.SessionState.Requested) return;
        if (_textEditor?.Document == null) return;

        if (!_completionSession.IsCaretConsistentWithTyping(
                _textEditor.CaretOffset, CaretLine, GetTextSinceSessionTrigger()))
        {
            _completionSession.End();
        }
    }

    /// <summary>
    /// The document text between the active session's trigger offset and the
    /// caret, or null when that range is no longer valid (caret before the
    /// trigger, document shrank, ...).
    /// </summary>
    private string? GetTextSinceSessionTrigger()
    {
        if (_textEditor?.Document == null) return null;

        var document = _textEditor.Document;
        var start = _completionSession.TriggerOffset;
        var caret = _textEditor.CaretOffset;
        if (start < 0 || caret < start || caret > document.TextLength) return null;

        return document.GetText(start, caret - start);
    }

    private void OnSelectionChangedForOccurrences(object? sender, EventArgs e)
    {
        if (_selectionOccurrenceHighlighter != null)
        {
            _selectionOccurrenceHighlighter.UpdateSelection();
            _textEditor?.TextArea?.TextView?.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Selection);
        }
    }

    /// <summary>
    /// Replaces the built-in line number margin with a custom one that highlights the current line number.
    /// </summary>
    private void SetupCurrentLineNumberMargin()
    {
        if (_textEditor?.TextArea == null) return;

        // Remove the built-in LineNumberMargin
        var margins = _textEditor.TextArea.LeftMargins;
        for (int i = margins.Count - 1; i >= 0; i--)
        {
            if (margins[i].GetType().Name == "LineNumberMargin")
            {
                margins.RemoveAt(i);
            }
        }

        // Add our custom margin that highlights the current line number
        _currentLineNumberMargin = new CurrentLineNumberMargin(_textEditor)
        {
            FontFamily = _textEditor.FontFamily,
            FontSize = _textEditor.FontSize - 1, // slightly smaller
        };
        _currentLineNumberMargin.UpdateThemeColors();

        // Insert after diagnostic margin (index 0) so it appears where line numbers normally go
        var insertIndex = 0;
        for (int i = 0; i < margins.Count; i++)
        {
            if (margins[i] is DiagnosticMargin)
            {
                insertIndex = i + 1;
                break;
            }
        }
        margins.Insert(insertIndex, _currentLineNumberMargin);
    }

    private void UpdateFoldings()
    {
        // If a language server owns this file and is connected, ask IT for folding ranges.
        // _languageService is the ALREADY-ROUTED service for this document — SetLanguageService is
        // handed the registry's GetFor(filePath) result — so this reaches BasicLang for .bas and
        // clangd for .cpp once clangd is registered, and is simply null for files no server serves.
        if (!_isUpdatingFoldings && _isFoldingEnabled
            && _foldingManager != null && _textEditor?.Document != null && _textEditor?.TextArea != null
            && _languageService != null && _languageService.IsConnected && !string.IsNullOrEmpty(_documentFilePath))
        {
            _ = UpdateFoldingsFromLspAsync();
            return;
        }

        // No connected server for this file. The regex fallback (BasicLangFoldingStrategy) is
        // BasicLang-SPECIFIC: its StartPattern matches `if`/`for`/`while`/`class`/`namespace`/... at
        // line start case-insensitively, and no End pattern ever matches C++, so on a .cpp file every
        // keyword line becomes an "(unclosed)" fold spanning to end-of-file. Only run it for BasicLang
        // files (and untitled/no-path editors, which default to BasicLang like the highlighting does);
        // clear any stale folds for everything else. (clangd brings real .cpp folding once registered.)
        if (!string.IsNullOrEmpty(_documentFilePath)
            && !VisualGameStudio.Core.Utilities.BasicLangFileTypes.IsBasicLangSourceFile(_documentFilePath))
        {
            _foldingManager?.UpdateFoldings(Array.Empty<NewFolding>(), -1);
            return;
        }

        // Fall back to local regex-based folding strategy (BasicLang)
        ApplyFoldings(null);
    }

    private async Task UpdateFoldingsFromLspAsync()
    {
        if (_isUpdatingFoldings || _languageService == null || _documentFilePath == null) return;
        try
        {
            var ranges = await _languageService.GetFoldingRangesAsync(_documentFilePath);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                ApplyFoldings(ranges != null && ranges.Count > 0 ? ranges : null);
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"LSP folding error: {ex.Message}");
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ApplyFoldings(null));
        }
    }

    private void ApplyFoldings(IReadOnlyList<FoldingRangeInfo>? lspRanges)
    {
        // Prevent re-entrancy and skip if folding disabled
        if (_isUpdatingFoldings || !_isFoldingEnabled) return;
        if (_foldingManager == null || _textEditor?.Document == null || _textEditor?.TextArea == null) return;

        _isUpdatingFoldings = true;
        try
        {
            // Store which lines were folded before update
            var foldedLines = new HashSet<int>();
            try
            {
                foreach (var folding in _foldingManager.AllFoldings)
                {
                    if (folding.IsFolded)
                    {
                        // Get line number from offset - may throw if offset is now invalid
                        try
                        {
                            var line = _textEditor.Document.GetLineByOffset(
                                Math.Min(folding.StartOffset, _textEditor.Document.TextLength));
                            foldedLines.Add(line.LineNumber);
                        }
                        catch (Exception) { /* Offset invalid, skip */ }
                    }
                }
            }
            catch (Exception) { /* Collection may have been modified, skip preservation */ }

            // Completely reinstall folding manager to avoid stale state
            try
            {
                FoldingManager.Uninstall(_foldingManager);
            }
            catch (Exception) { /* May already be invalid */ }

            _foldingManager = FoldingManager.Install(_textEditor.TextArea);

            // Apply new foldings - prefer LSP ranges, fall back to local strategy
            if (lspRanges != null && lspRanges.Count > 0)
            {
                var newFoldings = new List<AvaloniaEdit.Folding.NewFolding>();
                var doc = _textEditor.Document;

                foreach (var range in lspRanges)
                {
                    if (range.StartLine < 1 || range.EndLine < 1
                        || range.StartLine > doc.LineCount || range.EndLine > doc.LineCount)
                        continue;

                    var startLine = doc.GetLineByNumber(range.StartLine);
                    var endLine = doc.GetLineByNumber(range.EndLine);
                    var startOffset = startLine.Offset;
                    var endOffset = endLine.EndOffset;

                    if (endOffset > startOffset)
                    {
                        var lineText = doc.GetText(startLine.Offset, startLine.Length).Trim();
                        var name = lineText.Length > 50 ? lineText.Substring(0, 50) + "..." : lineText;

                        newFoldings.Add(new AvaloniaEdit.Folding.NewFolding(startOffset, endOffset)
                        {
                            Name = name,
                            DefaultClosed = false
                        });
                    }
                }

                newFoldings.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
                _foldingManager.UpdateFoldings(newFoldings, -1);
            }
            else
            {
                _foldingStrategy.UpdateFoldings(_foldingManager, _textEditor.Document);
            }

            // Re-attach fold margin click handlers
            foreach (var margin in _textEditor.TextArea.LeftMargins)
            {
                if (margin is FoldingMargin foldingMargin)
                {
                    // Remove any existing handlers first to avoid duplicates
                    foldingMargin.PointerPressed -= OnFoldingMarginPointerPressed;
                    foldingMargin.PointerPressed += OnFoldingMarginPointerPressed;
                }
            }

            // Restore folded state for lines that were previously folded
            if (foldedLines.Count > 0)
            {
                foreach (var folding in _foldingManager.AllFoldings)
                {
                    try
                    {
                        var line = _textEditor.Document.GetLineByOffset(
                            Math.Min(folding.StartOffset, _textEditor.Document.TextLength));
                        if (foldedLines.Contains(line.LineNumber))
                        {
                            folding.IsFolded = true;
                        }
                    }
                    catch (Exception) { /* Ignore invalid folding */ }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error updating foldings: {ex.Message}");
            // If update fails, try to reinstall a fresh folding manager
            try
            {
                if (_foldingManager != null)
                {
                    try { FoldingManager.Uninstall(_foldingManager); }
                    catch (Exception) { /* Already uninstalled or invalid */ }
                }
                _foldingManager = FoldingManager.Install(_textEditor!.TextArea);
            }
            catch (Exception) { /* Give up on folding for now */ }
        }
        finally
        {
            _isUpdatingFoldings = false;
        }
    }

    /// <summary>
    /// Toggles the folding at the current caret position
    /// </summary>
    public void ToggleFoldAtCaret()
    {
        if (_foldingManager == null || _textEditor == null || _isUpdatingFoldings) return;

        try
        {
            var offset = _textEditor.CaretOffset;
            if (offset < 0 || offset > _textEditor.Document.TextLength) return;

            var folding = _foldingManager.GetFoldingsContaining(offset).FirstOrDefault();

            if (folding != null)
            {
                folding.IsFolded = !folding.IsFolded;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    try { _textEditor?.TextArea?.TextView?.Redraw(); }
                    catch (Exception) { /* Ignore redraw errors */ }
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error toggling fold: {ex.Message}");
        }
    }

    /// <summary>
    /// Folds all foldable regions
    /// </summary>
    public void FoldAll()
    {
        if (_foldingManager == null || _isUpdatingFoldings) return;
        try
        {
            foreach (var folding in _foldingManager.AllFoldings.ToList())
            {
                try { folding.IsFolded = true; }
                catch (Exception) { /* Ignore invalid folding */ }
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try { _textEditor?.TextArea?.TextView?.Redraw(); }
                catch (Exception) { /* Ignore redraw errors */ }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error folding all: {ex.Message}");
        }
    }

    /// <summary>
    /// Unfolds all folded regions
    /// </summary>
    public void UnfoldAll()
    {
        if (_foldingManager == null || _isUpdatingFoldings) return;
        try
        {
            foreach (var folding in _foldingManager.AllFoldings.ToList())
            {
                try { folding.IsFolded = false; }
                catch (Exception) { /* Ignore invalid folding */ }
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try { _textEditor?.TextArea?.TextView?.Redraw(); }
                catch (Exception) { /* Ignore redraw errors */ }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error unfolding all: {ex.Message}");
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Skip if not initialized yet - OnInitialized will apply pending values
        if (!_isInitialized || _textEditor == null) return;

        if (change.Property == TextProperty)
        {
            // Skip if this change came from the editor itself (prevents feedback loop)
            if (_isUpdatingTextFromEditor) return;

            // Skip if we're using Document binding - Document is the source of truth
            // and handles its own undo stack. Setting Text would corrupt the undo history.
            if (Document != null) return;

            var newText = change.GetNewValue<string>() ?? "";

            // Only update document if text actually differs
            if (_textEditor.Document.Text != newText)
            {
                var isInitialLoad = !_hasLoadedInitialText;

                // Use BeginUpdate/EndUpdate to group as a single undo operation
                _textEditor.Document.BeginUpdate();
                try
                {
                    _textEditor.Document.Text = newText;
                }
                finally
                {
                    _textEditor.Document.EndUpdate();
                }
                _hasLoadedInitialText = true;

                // Only clear undo on initial file load
                if (isInitialLoad && !string.IsNullOrEmpty(newText))
                {
                    _textEditor.Document.UndoStack.ClearAll();
                }
                UpdateFoldings();
            }
        }
        else if (change.Property == IsReadOnlyProperty)
        {
            _textEditor.IsReadOnly = change.GetNewValue<bool>();
        }
        else if (change.Property == ShowLineNumbersProperty)
        {
            // Toggle our custom line number margin visibility instead of the built-in one
            if (_currentLineNumberMargin != null)
            {
                _currentLineNumberMargin.IsVisible = change.GetNewValue<bool>();
            }
            else
            {
                _textEditor.ShowLineNumbers = change.GetNewValue<bool>();
            }
        }
        else if (change.Property == WordWrapProperty)
        {
            _textEditor.WordWrap = change.GetNewValue<bool>();
        }
        else if (change.Property == EditorFontSizeProperty)
        {
            _textEditor.FontSize = change.GetNewValue<double>();
        }
        else if (change.Property == EditorFontFamilyProperty)
        {
            _textEditor.FontFamily = new FontFamily(change.GetNewValue<string>() ?? "Consolas");
        }
        else if (change.Property == EnableFontLigaturesProperty)
        {
            ApplyFontLigatures(change.GetNewValue<bool>());
        }
        else if (change.Property == DocumentProperty)
        {
            var newDoc = change.GetNewValue<TextDocument?>();
            if (newDoc != null)
            {
                ApplyDocument(newDoc);
                _hasLoadedInitialText = true;  // Document has undo history, don't overwrite
            }
        }
        else if (change.Property == StickyScrollEnabledProperty)
        {
            if (_stickyScroll != null)
            {
                _stickyScroll.IsEnabled2 = change.GetNewValue<bool>();
            }
        }
        else if (change.Property == SmoothScrollingProperty)
        {
            _smoothScrollingEnabled = change.GetNewValue<bool>();
            if (!_smoothScrollingEnabled)
            {
                // Stop any in-progress animation
                _smoothScrollTimer?.Stop();
                _isSmoothScrolling = false;
            }
        }
    }

    public void SetCaretPosition(int line, int column)
    {
        if (_textEditor?.TextArea?.Caret != null)
        {
            _textEditor.TextArea.Caret.Line = line;
            _textEditor.TextArea.Caret.Column = column;
            _textEditor.ScrollTo(line, column);
        }
    }

    public void Focus()
    {
        _textEditor?.Focus();
    }

    /// <summary>
    /// Opens the inline find bar (Ctrl+F).
    /// </summary>
    public void ShowInlineFind()
    {
        _inlineFindReplace?.OpenFind();
    }

    /// <summary>
    /// Opens the inline find and replace bar (Ctrl+H).
    /// </summary>
    public void ShowInlineFindReplace()
    {
        _inlineFindReplace?.OpenFindReplace();
    }

    /// <summary>
    /// Closes the inline find/replace bar if open.
    /// </summary>
    public void HideInlineFind()
    {
        _inlineFindReplace?.CloseFindBar();
    }

    /// <summary>
    /// Gets whether the inline find/replace bar is currently visible.
    /// </summary>
    public bool IsInlineFindVisible => _inlineFindReplace?.IsVisible == true;

    public void SelectAll()
    {
        _textEditor?.SelectAll();
    }

    /// <summary>
    /// Sets the selection to a specific range (1-based line/column)
    /// </summary>
    public void SetSelection(int startLine, int startColumn, int endLine, int endColumn)
    {
        if (_textEditor?.Document == null) return;

        var doc = _textEditor.Document;
        var start = doc.GetLineByNumber(Math.Clamp(startLine, 1, doc.LineCount));
        var end = doc.GetLineByNumber(Math.Clamp(endLine, 1, doc.LineCount));

        var startOffset = start.Offset + Math.Min(startColumn - 1, start.Length);
        var endOffset = end.Offset + Math.Min(endColumn - 1, end.Length);

        _textEditor.Select(startOffset, endOffset - startOffset);
        _textEditor.ScrollToLine(startLine);
    }

    /// <summary>Selects from a place (1-based) to the caret, which stays where it is.</summary>
    public void SelectToCaret(int anchorLine, int anchorColumn)
    {
        if (_textEditor?.Document is not { } document) return;
        var line = document.GetLineByNumber(Math.Clamp(anchorLine, 1, document.LineCount));
        var anchor = line.Offset + Math.Clamp(anchorColumn - 1, 0, line.Length);
        _textEditor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(_textEditor.TextArea, anchor, _textEditor.CaretOffset);
    }

    /// <summary>
    /// Sets the selection by offset and length, and scrolls to it.
    /// </summary>
    public void SetSelection(int offset, int length)
    {
        if (_textEditor?.Document == null) return;
        offset = Math.Clamp(offset, 0, _textEditor.Document.TextLength);
        length = Math.Clamp(length, 0, _textEditor.Document.TextLength - offset);
        _textEditor.Select(offset, length);
        var loc = _textEditor.Document.GetLocation(offset);
        _textEditor.ScrollToLine(loc.Line);
    }

    public void Copy()
    {
        _textEditor?.Copy();
    }

    public void Cut()
    {
        _textEditor?.Cut();
    }

    public void Paste()
    {
        _textEditor?.Paste();
    }

    public void Undo()
    {
        _textEditor?.Undo();
    }

    public void Redo()
    {
        _textEditor?.Redo();
    }

    public bool CanUndo => _textEditor?.CanUndo ?? false;
    public bool CanRedo => _textEditor?.CanRedo ?? false;

    /// <summary>
    /// Gets the currently selected text, or the word under the caret if no selection
    /// </summary>
    public string? GetSelectedTextOrWordUnderCaret()
    {
        if (_textEditor == null) return null;

        var selectedText = _textEditor.SelectedText;
        if (!string.IsNullOrWhiteSpace(selectedText))
            return selectedText.Trim();

        return GetWordAtOffset(_textEditor.CaretOffset);
    }

    /// <summary>
    /// Triggers the Add to Watch request for the selected text or word under caret
    /// </summary>
    public void RequestAddToWatch()
    {
        var expression = GetSelectedTextOrWordUnderCaret();
        if (!string.IsNullOrWhiteSpace(expression))
        {
            AddToWatchRequested?.Invoke(this, expression);
        }
    }

    /// <summary>
    /// Gets the text marker service for adding error/warning markers
    /// </summary>
    public TextMarkerService? TextMarkerService => _textMarkerService;

    /// <summary>
    /// Adds an error marker at the specified location
    /// </summary>
    public void AddErrorMarker(int startOffset, int length, string? message = null)
    {
        _textMarkerService?.Create(startOffset, length, TextMarkerType.Error, message);
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Adds a warning marker at the specified location
    /// </summary>
    public void AddWarningMarker(int startOffset, int length, string? message = null)
    {
        _textMarkerService?.Create(startOffset, length, TextMarkerType.Warning, message);
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Clears all markers
    /// </summary>
    public void ClearMarkers()
    {
        _textMarkerService?.Clear();
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Toggles whitespace rendering (spaces, tabs, end of line markers)
    /// </summary>
    /// <returns>True if whitespace is now visible, false if hidden</returns>
    public bool ToggleWhitespace()
    {
        if (_textEditor == null) return false;

        var newState = !_textEditor.Options.ShowSpaces;
        _textEditor.Options.ShowSpaces = newState;
        _textEditor.Options.ShowTabs = newState;
        _textEditor.Options.ShowEndOfLine = newState;
        return newState;
    }

    /// <summary>
    /// Sets whitespace rendering to a specific state
    /// </summary>
    public void SetWhitespaceVisible(bool visible)
    {
        if (_textEditor == null) return;

        _textEditor.Options.ShowSpaces = visible;
        _textEditor.Options.ShowTabs = visible;
        _textEditor.Options.ShowEndOfLine = visible;
    }

    /// <summary>
    /// Applies the editor.tabSize / editor.insertSpaces settings to the AvaloniaEdit options and
    /// keeps the active indentation strategy in sync. Replaces the hardcoded 4-spaces defaults
    /// set at editor init so these become live, settings-driven values.
    /// </summary>
    public void SetIndentation(int indentationSize, bool convertTabsToSpaces)
    {
        if (_textEditor == null) return;

        if (indentationSize > 0)
            _textEditor.Options.IndentationSize = indentationSize;
        _textEditor.Options.ConvertTabsToSpaces = convertTabsToSpaces;

        if (_indentationStrategy != null)
        {
            _indentationStrategy.IndentSize = _textEditor.Options.IndentationSize;
            _indentationStrategy.UseTabs = !convertTabsToSpaces;
        }
    }

    /// <summary>
    /// Picks the indentation strategy for the current file: C-style (curly-brace) for C/C++,
    /// BasicLang (Sub/If/For keywords) otherwise. Called at editor init and whenever the
    /// document path changes (<see cref="SetLanguageService"/>) — the BasicLang keyword rules
    /// never match C++ and would leave Enter jammed against a closing brace, so gating by
    /// language is required. No-op before OnInitialized (the editor is not built yet); init
    /// replays this once the editor exists.
    /// </summary>
    private void SelectIndentationStrategy()
    {
        if (_textEditor == null) return;

        var wantCStyle = Core.Utilities.LanguageFileTypes.IsCppSourceFile(_documentFilePath);
        var isCStyle = _indentationStrategy is CStyleIndentationStrategy;

        // Only rebuild when the language kind actually changes.
        if (_indentationStrategy == null || wantCStyle != isCStyle)
        {
            _indentationStrategy = wantCStyle
                ? new CStyleIndentationStrategy()
                : new BasicLangIndentationStrategy();
            _textEditor.TextArea.IndentationStrategy = _indentationStrategy;
        }

        _indentationStrategy.IndentSize = _textEditor.Options.IndentationSize;
        _indentationStrategy.UseTabs = !_textEditor.Options.ConvertTabsToSpaces;
    }

    /// <summary>
    /// Applies the editor.highlightCurrentLine setting (hardcoded true at init otherwise).
    /// </summary>
    public void SetHighlightCurrentLine(bool highlight)
    {
        if (_textEditor == null) return;
        _textEditor.Options.HighlightCurrentLine = highlight;
    }

    /// <summary>
    /// Shows or hides this editor's minimap. Pushed from ApplyEditorSettings (editor.minimap.enabled)
    /// and from the View-menu Toggle Minimap command. Replaces the dead
    /// <c>{Binding ShowMinimap, FallbackValue=True}</c> binding that resolved against the document
    /// view-model (which has no such property, so the True fallback always won).
    /// </summary>
    public void SetMinimapVisible(bool visible)
    {
        if (_minimap != null)
            _minimap.IsVisible = visible;
    }

    /// <summary>
    /// Toggles line comment on the current selection or line
    /// </summary>
    /// <summary>
    /// The inclusive line range covered by the current selection, or the caret line when there
    /// is no selection. A selection that ends exactly at the start of a line does not pull in
    /// that trailing line (matching CopyLineUp/MoveLine behavior).
    /// </summary>
    private (int startLine, int endLine) GetSelectedLineRange()
    {
        var document = _textEditor!.Document;
        var selection = _textEditor.TextArea.Selection;

        if (selection.IsEmpty)
        {
            var caretLine = _textEditor.TextArea.Caret.Line;
            return (caretLine, caretLine);
        }

        var startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
        var endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;
        var endLineStart = document.GetLineByNumber(endLine).Offset;
        if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
            endLine--;

        return (startLine, endLine);
    }

    public void ToggleLineComment()
    {
        if (_textEditor?.Document == null) return;
        var (startLine, endLine) = GetSelectedLineRange();
        LineEditOperations.ToggleLineComment(_textEditor.Document, startLine, endLine);
    }

    /// <summary>
    /// Duplicates the current line or selection
    /// </summary>
    public void DuplicateLine()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        document.BeginUpdate();
        try
        {
            if (selection.IsEmpty)
            {
                // Duplicate current line
                var line = document.GetLineByNumber(_textEditor.TextArea.Caret.Line);
                var lineText = document.GetText(line.Offset, line.TotalLength);

                // If this is the last line without newline, add one
                if (!lineText.EndsWith("\n") && !lineText.EndsWith("\r\n"))
                {
                    lineText = Environment.NewLine + document.GetText(line.Offset, line.Length);
                }

                document.Insert(line.EndOffset, lineText.TrimEnd('\r', '\n') + Environment.NewLine);

                // Move caret to the duplicated line
                _textEditor.TextArea.Caret.Line = line.LineNumber + 1;
            }
            else
            {
                // Duplicate selection
                var segment = selection.SurroundingSegment;
                var selectedText = document.GetText(segment);

                // Insert at the end of selection
                document.Insert(segment.EndOffset, selectedText);

                // Select the newly duplicated text
                _textEditor.Select(segment.EndOffset, selectedText.Length);
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Moves the current line or selected lines up
    /// </summary>
    public void MoveLineUp()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        int startLine, endLine;
        if (selection.IsEmpty)
        {
            startLine = endLine = _textEditor.TextArea.Caret.Line;
        }
        else
        {
            startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
            endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;

            // If selection ends at start of line, don't include that line
            var endLineStart = document.GetLineByNumber(endLine).Offset;
            if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
            {
                endLine--;
            }
        }

        // Can't move up if already at first line
        if (startLine <= 1) return;

        document.BeginUpdate();
        try
        {
            var prevLine = document.GetLineByNumber(startLine - 1);
            var prevLineText = document.GetText(prevLine.Offset, prevLine.TotalLength);

            // Get the lines to move
            var firstLine = document.GetLineByNumber(startLine);
            var lastLine = document.GetLineByNumber(endLine);
            var linesToMoveOffset = firstLine.Offset;
            var linesToMoveLength = lastLine.EndOffset - firstLine.Offset;
            var linesToMoveText = document.GetText(linesToMoveOffset, linesToMoveLength);

            // Ensure lines to move end with newline
            if (!linesToMoveText.EndsWith("\n"))
            {
                linesToMoveText += Environment.NewLine;
            }

            // Remove the previous line's newline from prevLineText for proper insertion
            var prevLineContent = prevLineText.TrimEnd('\r', '\n');

            // Calculate new text: moved lines + previous line
            var startOffset = prevLine.Offset;
            var totalLength = lastLine.EndOffset - prevLine.Offset;

            // Handle case where last line doesn't have newline
            var newText = linesToMoveText.TrimEnd('\r', '\n') + Environment.NewLine + prevLineContent;
            if (endLine < document.LineCount)
            {
                newText += Environment.NewLine;
            }

            // Replace the entire region
            document.Replace(startOffset, totalLength, newText.TrimEnd('\r', '\n') + (endLine < document.LineCount ? Environment.NewLine : ""));

            // Adjust caret position
            var newCaretLine = _textEditor.TextArea.Caret.Line - 1;
            if (newCaretLine >= 1)
            {
                _textEditor.TextArea.Caret.Line = newCaretLine;
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Moves the current line or selected lines down
    /// </summary>
    public void MoveLineDown()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        int startLine, endLine;
        if (selection.IsEmpty)
        {
            startLine = endLine = _textEditor.TextArea.Caret.Line;
        }
        else
        {
            startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
            endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;

            // If selection ends at start of line, don't include that line
            var endLineStart = document.GetLineByNumber(endLine).Offset;
            if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
            {
                endLine--;
            }
        }

        // Can't move down if already at last line
        if (endLine >= document.LineCount) return;

        document.BeginUpdate();
        try
        {
            var nextLine = document.GetLineByNumber(endLine + 1);
            var nextLineText = document.GetText(nextLine.Offset, nextLine.TotalLength);

            // Get the lines to move
            var firstLine = document.GetLineByNumber(startLine);
            var lastLine = document.GetLineByNumber(endLine);
            var linesToMoveOffset = firstLine.Offset;
            var linesToMoveLength = lastLine.EndOffset - firstLine.Offset;
            var linesToMoveText = document.GetText(linesToMoveOffset, linesToMoveLength);

            // Calculate the region to replace
            var startOffset = firstLine.Offset;
            var totalLength = nextLine.EndOffset - firstLine.Offset;

            // Build new text: next line + lines to move
            var nextLineContent = nextLineText.TrimEnd('\r', '\n');
            var movedContent = linesToMoveText.TrimEnd('\r', '\n');

            var newText = nextLineContent + Environment.NewLine + movedContent;
            if (endLine + 1 < document.LineCount)
            {
                newText += Environment.NewLine;
            }

            // Replace the entire region
            document.Replace(startOffset, totalLength, newText.TrimEnd('\r', '\n') + (endLine + 1 < document.LineCount ? Environment.NewLine : ""));

            // Adjust caret position
            var newCaretLine = _textEditor.TextArea.Caret.Line + 1;
            if (newCaretLine <= document.LineCount)
            {
                _textEditor.TextArea.Caret.Line = newCaretLine;
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Deletes the current line
    /// </summary>
    public void DeleteLine()
    {
        if (_textEditor?.Document == null) return;
        // Delete every line the selection spans (or just the caret line when there is none).
        var (startLine, endLine) = GetSelectedLineRange();
        LineEditOperations.DeleteLineRange(_textEditor.Document, startLine, endLine);
    }

    /// <summary>
    /// Copies the current line (or selected lines) and inserts the copy above.
    /// Equivalent to VS Code's Shift+Alt+Up.
    /// </summary>
    public void CopyLineUp()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        int startLine, endLine;
        if (selection.IsEmpty)
        {
            startLine = endLine = _textEditor.TextArea.Caret.Line;
        }
        else
        {
            startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
            endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;
            var endLineStart = document.GetLineByNumber(endLine).Offset;
            if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
                endLine--;
        }

        document.BeginUpdate();
        try
        {
            var firstLine = document.GetLineByNumber(startLine);
            var lastLine = document.GetLineByNumber(endLine);
            var linesText = document.GetText(firstLine.Offset, lastLine.EndOffset - firstLine.Offset);

            // Insert the copied lines above the block
            document.Insert(firstLine.Offset, linesText + Environment.NewLine);
            // Caret stays on the same line number (original content shifted down)
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Copies the current line (or selected lines) and inserts the copy below.
    /// Equivalent to VS Code's Shift+Alt+Down.
    /// </summary>
    public void CopyLineDown()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        int startLine, endLine;
        if (selection.IsEmpty)
        {
            startLine = endLine = _textEditor.TextArea.Caret.Line;
        }
        else
        {
            startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
            endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;
            var endLineStart = document.GetLineByNumber(endLine).Offset;
            if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
                endLine--;
        }

        document.BeginUpdate();
        try
        {
            var firstLine = document.GetLineByNumber(startLine);
            var lastLine = document.GetLineByNumber(endLine);
            var linesText = document.GetText(firstLine.Offset, lastLine.EndOffset - firstLine.Offset);

            // Insert after the last line
            document.Insert(lastLine.EndOffset, Environment.NewLine + linesText);

            // Move caret to the duplicated block below
            int lineCount = endLine - startLine + 1;
            _textEditor.TextArea.Caret.Line = _textEditor.TextArea.Caret.Line + lineCount;
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Navigates to the matching bracket.
    /// Supports character-level brackets: ( ) [ ] { }
    /// and BasicLang block keywords: Sub/End Sub, If/End If, For/Next, While/End While, etc.
    /// </summary>
    public void GoToBracket()
    {
        if (_textEditor?.Document == null) return;

        var document = _textEditor.Document;
        var caretOffset = _textEditor.CaretOffset;

        // Try character-level bracket matching (check char at caret and before caret)
        int matchOffset = TryFindMatchingCharBracket(document, caretOffset);
        if (matchOffset >= 0)
        {
            _textEditor.CaretOffset = matchOffset;
            _textEditor.ScrollTo(_textEditor.TextArea.Caret.Line, _textEditor.TextArea.Caret.Column);
            return;
        }

        // Try BasicLang block-keyword matching
        var currentLine = document.GetLineByOffset(caretOffset);
        var lineText = document.GetText(currentLine.Offset, currentLine.Length).TrimStart();
        var lineTextUpper = lineText.ToUpperInvariant();

        // Define block start/end pairs
        var blockPairs = new (string Start, string End)[]
        {
            ("SUB ", "END SUB"),
            ("FUNCTION ", "END FUNCTION"),
            ("IF ", "END IF"),
            ("FOR ", "NEXT"),
            ("WHILE ", "END WHILE"),
            ("DO ", "LOOP"),
            ("SELECT ", "END SELECT"),
            ("CLASS ", "END CLASS"),
            ("MODULE ", "END MODULE"),
            ("STRUCTURE ", "END STRUCTURE"),
            ("NAMESPACE ", "END NAMESPACE"),
            ("TRY", "END TRY"),
            ("WITH ", "END WITH"),
            ("PROPERTY ", "END PROPERTY"),
            ("ENUM ", "END ENUM"),
        };

        foreach (var (start, end) in blockPairs)
        {
            var startTrimmed = start.TrimEnd();
            if (lineTextUpper.StartsWith(start) || lineTextUpper == startTrimmed)
            {
                int targetLine = FindMatchingBlockEnd(document, currentLine.LineNumber, startTrimmed, end);
                if (targetLine > 0)
                {
                    _textEditor.TextArea.Caret.Line = targetLine;
                    _textEditor.TextArea.Caret.Column = 1;
                    _textEditor.ScrollTo(targetLine, 1);
                    return;
                }
            }
            else if (lineTextUpper.StartsWith(end) || lineTextUpper == end)
            {
                int targetLine = FindMatchingBlockStart(document, currentLine.LineNumber, startTrimmed, end);
                if (targetLine > 0)
                {
                    _textEditor.TextArea.Caret.Line = targetLine;
                    _textEditor.TextArea.Caret.Column = 1;
                    _textEditor.ScrollTo(targetLine, 1);
                    return;
                }
            }
        }
    }

    private int TryFindMatchingCharBracket(TextDocument document, int caretOffset)
    {
        var brackets = new Dictionary<char, char>
        {
            { '(', ')' }, { ')', '(' },
            { '[', ']' }, { ']', '[' },
            { '{', '}' }, { '}', '{' }
        };
        var openBrackets = new HashSet<char> { '(', '[', '{' };

        // Check character at caret position
        if (caretOffset < document.TextLength)
        {
            var ch = document.GetCharAt(caretOffset);
            if (brackets.TryGetValue(ch, out var match))
                return FindCharBracketMatch(document, caretOffset, ch, match, openBrackets.Contains(ch));
        }

        // Check character before caret
        if (caretOffset > 0)
        {
            var ch = document.GetCharAt(caretOffset - 1);
            if (brackets.TryGetValue(ch, out var match))
                return FindCharBracketMatch(document, caretOffset - 1, ch, match, openBrackets.Contains(ch));
        }

        return -1;
    }

    private static int FindCharBracketMatch(TextDocument document, int offset, char bracket, char match, bool isOpening)
    {
        int direction = isOpening ? 1 : -1;
        int depth = 1;
        int pos = offset + direction;
        const int maxScan = 10000;
        int scanned = 0;

        while (pos >= 0 && pos < document.TextLength && scanned < maxScan)
        {
            var c = document.GetCharAt(pos);
            if (c == bracket) depth++;
            else if (c == match) { depth--; if (depth == 0) return pos; }
            pos += direction;
            scanned++;
        }
        return -1;
    }

    private static int FindMatchingBlockEnd(TextDocument document, int fromLine, string startKeyword, string endKeyword)
    {
        int depth = 1;
        for (int i = fromLine + 1; i <= document.LineCount; i++)
        {
            var line = document.GetLineByNumber(i);
            var text = document.GetText(line.Offset, line.Length).TrimStart().ToUpperInvariant();
            if (text.StartsWith(startKeyword + " ") || text == startKeyword) depth++;
            if (text.StartsWith(endKeyword) && (text.Length == endKeyword.Length || !char.IsLetterOrDigit(text[endKeyword.Length]))) depth--;
            if (depth == 0) return i;
        }
        return -1;
    }

    private static int FindMatchingBlockStart(TextDocument document, int fromLine, string startKeyword, string endKeyword)
    {
        int depth = 1;
        for (int i = fromLine - 1; i >= 1; i--)
        {
            var line = document.GetLineByNumber(i);
            var text = document.GetText(line.Offset, line.Length).TrimStart().ToUpperInvariant();
            if (text.StartsWith(endKeyword) && (text.Length == endKeyword.Length || !char.IsLetterOrDigit(text[endKeyword.Length]))) depth++;
            if (text.StartsWith(startKeyword + " ") || text == startKeyword) depth--;
            if (depth == 0) return i;
        }
        return -1;
    }

    /// <summary>
    /// Joins the current line with the next line, removing leading whitespace from the joined line.
    /// Equivalent to VS Code's Ctrl+J.
    /// </summary>
    public void JoinLines()
    {
        if (_textEditor == null) return;

        var document = _textEditor.Document;
        var caretLine = _textEditor.TextArea.Caret.Line;
        if (caretLine >= document.LineCount) return;

        document.BeginUpdate();
        try
        {
            var currentLine = document.GetLineByNumber(caretLine);
            var nextLine = document.GetLineByNumber(caretLine + 1);
            var nextLineText = document.GetText(nextLine.Offset, nextLine.Length).TrimStart();

            // Determine separator: add space only when both sides have content
            var currentLineText = document.GetText(currentLine.Offset, currentLine.Length);
            var separator = currentLineText.Length > 0
                && !char.IsWhiteSpace(currentLineText[^1])
                && nextLineText.Length > 0
                ? " " : "";

            document.Replace(currentLine.EndOffset, nextLine.EndOffset - currentLine.EndOffset, separator + nextLineText);
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Transforms the selected text to UPPERCASE.
    /// If no selection, transforms the word at the caret.
    /// </summary>
    public void TransformToUpperCase()
    {
        TransformSelectedText(t => t.ToUpperInvariant());
    }

    /// <summary>
    /// Transforms the selected text to lowercase.
    /// If no selection, transforms the word at the caret.
    /// </summary>
    public void TransformToLowerCase()
    {
        TransformSelectedText(t => t.ToLowerInvariant());
    }

    private void TransformSelectedText(Func<string, string> transform)
    {
        if (_textEditor?.Document == null) return;

        var document = _textEditor.Document;

        if (!string.IsNullOrEmpty(_textEditor.SelectedText))
        {
            var start = _textEditor.SelectionStart;
            var length = _textEditor.SelectionLength;
            var transformed = transform(_textEditor.SelectedText);
            if (_textEditor.SelectedText != transformed)
            {
                document.Replace(start, length, transformed);
                _textEditor.Select(start, length);
            }
        }
        else
        {
            // Transform current word at caret
            var offset = _textEditor.CaretOffset;
            var wordStart = offset;
            var wordEnd = offset;

            while (wordStart > 0 && char.IsLetterOrDigit(document.GetCharAt(wordStart - 1)))
                wordStart--;
            while (wordEnd < document.TextLength && char.IsLetterOrDigit(document.GetCharAt(wordEnd)))
                wordEnd++;

            if (wordStart == wordEnd) return;

            var word = document.GetText(wordStart, wordEnd - wordStart);
            var transformed = transform(word);
            if (word != transformed)
            {
                document.Replace(wordStart, word.Length, transformed);
            }
        }
    }

    /// <summary>
    /// Sorts selected lines in ascending alphabetical order.
    /// If no selection, sorts the entire document.
    /// </summary>
    public void SortLinesAscending()
    {
        SortSelectedLines(ascending: true);
    }

    /// <summary>
    /// Sorts selected lines in descending alphabetical order.
    /// If no selection, sorts the entire document.
    /// </summary>
    public void SortLinesDescending()
    {
        SortSelectedLines(ascending: false);
    }

    private void SortSelectedLines(bool ascending)
    {
        if (_textEditor?.Document == null) return;

        var document = _textEditor.Document;
        var selection = _textEditor.TextArea.Selection;

        int startLine, endLine;
        if (selection.IsEmpty)
        {
            startLine = 1;
            endLine = document.LineCount;
        }
        else
        {
            startLine = document.GetLineByOffset(selection.SurroundingSegment.Offset).LineNumber;
            endLine = document.GetLineByOffset(selection.SurroundingSegment.EndOffset).LineNumber;
            var endLineStart = document.GetLineByNumber(endLine).Offset;
            if (selection.SurroundingSegment.EndOffset == endLineStart && endLine > startLine)
                endLine--;
        }

        if (startLine >= endLine) return;

        document.BeginUpdate();
        try
        {
            var lines = new List<string>();
            for (int i = startLine; i <= endLine; i++)
            {
                var line = document.GetLineByNumber(i);
                lines.Add(document.GetText(line.Offset, line.Length));
            }

            if (ascending)
                lines.Sort(StringComparer.OrdinalIgnoreCase);
            else
                lines.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(b, a));

            var firstLine = document.GetLineByNumber(startLine);
            var lastLine = document.GetLineByNumber(endLine);
            document.Replace(firstLine.Offset, lastLine.EndOffset - firstLine.Offset, string.Join(Environment.NewLine, lines));
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Trims trailing whitespace from all lines in the document.
    /// Called before saving when TrimTrailingWhitespaceOnSave is enabled.
    /// </summary>
    public void TrimTrailingWhitespace()
    {
        if (_textEditor?.Document == null) return;

        var document = _textEditor.Document;
        document.BeginUpdate();
        try
        {
            // Iterate in reverse so offsets stay valid
            for (int i = document.LineCount; i >= 1; i--)
            {
                var line = document.GetLineByNumber(i);
                var lineText = document.GetText(line.Offset, line.Length);
                var trimmed = lineText.TrimEnd(' ', '\t');
                if (trimmed.Length < lineText.Length)
                {
                    document.Replace(line.Offset + trimmed.Length, lineText.Length - trimmed.Length, "");
                }
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>
    /// Finds text in the document
    /// </summary>
    public bool Find(string searchText, bool matchCase = false, bool wholeWord = false, bool useRegex = false)
    {
        if (_textEditor == null || string.IsNullOrEmpty(searchText))
            return false;

        var document = _textEditor.Document;
        var startOffset = _textEditor.CaretOffset;

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        // Search from caret to end
        var text = document.Text;
        var foundIndex = -1;

        if (useRegex)
        {
            try
            {
                var options = matchCase ? System.Text.RegularExpressions.RegexOptions.None :
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                var regex = new System.Text.RegularExpressions.Regex(searchText, options);
                var match = regex.Match(text, startOffset);
                if (match.Success)
                {
                    foundIndex = match.Index;
                    _textEditor.Select(foundIndex, match.Length);
                    _textEditor.ScrollTo(_textEditor.TextArea.Caret.Line, _textEditor.TextArea.Caret.Column);
                    return true;
                }
                // Wrap around
                match = regex.Match(text, 0);
                if (match.Success && match.Index < startOffset)
                {
                    foundIndex = match.Index;
                    _textEditor.Select(foundIndex, match.Length);
                    _textEditor.ScrollTo(_textEditor.TextArea.Caret.Line, _textEditor.TextArea.Caret.Column);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
        else
        {
            foundIndex = text.IndexOf(searchText, startOffset, comparison);
            if (foundIndex < 0)
            {
                // Wrap around
                foundIndex = text.IndexOf(searchText, 0, comparison);
            }

            if (foundIndex >= 0)
            {
                if (wholeWord && !IsWholeWord(text, foundIndex, searchText.Length))
                {
                    // Continue searching for whole word match
                    var searchStart = foundIndex + 1;
                    while (searchStart < text.Length)
                    {
                        foundIndex = text.IndexOf(searchText, searchStart, comparison);
                        if (foundIndex < 0) break;
                        if (IsWholeWord(text, foundIndex, searchText.Length))
                        {
                            _textEditor.Select(foundIndex, searchText.Length);
                            _textEditor.ScrollTo(_textEditor.TextArea.Caret.Line, _textEditor.TextArea.Caret.Column);
                            return true;
                        }
                        searchStart = foundIndex + 1;
                    }
                    return false;
                }

                _textEditor.Select(foundIndex, searchText.Length);
                _textEditor.ScrollTo(_textEditor.TextArea.Caret.Line, _textEditor.TextArea.Caret.Column);
                return true;
            }
        }

        return false;
    }

    private bool IsWholeWord(string text, int offset, int length)
    {
        var start = offset > 0 && char.IsLetterOrDigit(text[offset - 1]);
        var end = offset + length < text.Length && char.IsLetterOrDigit(text[offset + length]);
        return !start && !end;
    }

    /// <summary>
    /// Replaces the current selection with the specified text
    /// </summary>
    public bool Replace(string searchText, string replaceText, bool matchCase = false, bool wholeWord = false)
    {
        if (_textEditor == null || string.IsNullOrEmpty(searchText))
            return false;

        var selection = _textEditor.SelectedText;
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        if (string.Equals(selection, searchText, comparison))
        {
            _textEditor.Document.Replace(_textEditor.SelectionStart, _textEditor.SelectionLength, replaceText);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Replaces all occurrences of the search text
    /// </summary>
    public int ReplaceAll(string searchText, string replaceText, bool matchCase = false, bool wholeWord = false, bool useRegex = false)
    {
        if (_textEditor == null || string.IsNullOrEmpty(searchText))
            return 0;

        var document = _textEditor.Document;
        var text = document.Text;
        var count = 0;

        document.BeginUpdate();
        try
        {
            if (useRegex)
            {
                try
                {
                    var options = matchCase ? System.Text.RegularExpressions.RegexOptions.None :
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                    var regex = new System.Text.RegularExpressions.Regex(searchText, options);
                    var newText = regex.Replace(text, replaceText);
                    count = regex.Matches(text).Count;
                    document.Text = newText;
                }
                catch
                {
                    return 0;
                }
            }
            else
            {
                var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var offset = 0;

                while (offset < document.TextLength)
                {
                    var foundIndex = document.Text.IndexOf(searchText, offset, comparison);
                    if (foundIndex < 0) break;

                    if (!wholeWord || IsWholeWord(document.Text, foundIndex, searchText.Length))
                    {
                        document.Replace(foundIndex, searchText.Length, replaceText);
                        offset = foundIndex + replaceText.Length;
                        count++;
                    }
                    else
                    {
                        offset = foundIndex + 1;
                    }
                }
            }
        }
        finally
        {
            document.EndUpdate();
        }

        return count;
    }

    /// <summary>
    /// Gets the word at the specified offset
    /// </summary>
    public string? GetWordAtOffset(int offset)
    {
        if (_textEditor == null || offset < 0 || offset > _textEditor.Document.TextLength)
            return null;

        var document = _textEditor.Document;
        var start = offset;
        var end = offset;

        // Find word start
        while (start > 0 && IsWordChar(document.GetCharAt(start - 1)))
            start--;

        // Find word end
        while (end < document.TextLength && IsWordChar(document.GetCharAt(end)))
            end++;

        if (start < end)
            return document.GetText(start, end - start);

        return null;
    }

    private bool IsWordChar(char c)
    {
        return char.IsLetterOrDigit(c) || c == '_';
    }

    /// <summary>
    /// Gets the offset from line and column
    /// </summary>
    public int GetOffset(int line, int column)
    {
        if (_textEditor?.Document == null) return 0;
        var docLine = _textEditor.Document.GetLineByNumber(Math.Min(line, _textEditor.Document.LineCount));
        return docLine.Offset + Math.Min(column - 1, docLine.Length);
    }

    /// <summary>
    /// Gets the line number from offset
    /// </summary>
    public int GetLineFromOffset(int offset)
    {
        if (_textEditor?.Document == null) return 1;
        return _textEditor.Document.GetLineByOffset(Math.Min(offset, _textEditor.Document.TextLength)).LineNumber;
    }


    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        EditorTheme.ThemeChanged -= OnEditorThemeChanged;

        _foldingUpdateTimer?.Stop();
        _foldingUpdateTimer?.Dispose();
        _foldingUpdateTimer = null;

        _hoverTimer?.Stop();
        _hoverTimer?.Dispose();
        _hoverTimer = null;

        // Stop the pending completion debounce; a tick after detach would
        // fire a request against a torn-down editor.
        _completionDebounceTimer?.Stop();
        _completionDebounceTimer = null;

        _smoothScrollTimer?.Stop();
        _smoothScrollTimer = null;
        // Reset the animation flag so a wheel event after re-attach starts the
        // (re-created) timer instead of assuming an animation is in flight.
        _isSmoothScrolling = false;

        // Stop the pending semantic-token debounce timer; it captures `this`
        // and would otherwise keep the closed editor rooted and fire
        // SemanticTokensRefreshNeeded on a torn-down control.
        _semanticTokenTimer?.Stop();
        _semanticTokenTimer?.Dispose();
        _semanticTokenTimer = null;
        _semanticTokenCts?.Cancel();
        _semanticTokenCts?.Dispose();
        _semanticTokenCts = null;

        // Unhook from the singleton bookmark service so closed documents
        // don't leak the entire editor visual tree.
        _bookmarkMargin?.Detach();

        _cursorFadeRenderer?.Stop();

        _minimap?.DetachEditor();
        _stickyScroll?.DetachEditor();
    }
}

/// <summary>
/// Event args for file drop operations on the editor
/// </summary>
public class FileDroppedEventArgs : EventArgs
{
    public string FilePath { get; }

    public FileDroppedEventArgs(string filePath)
    {
        FilePath = filePath;
    }
}

/// <summary>
/// Event args for completion requests
/// </summary>
public class CompletionRequestEventArgs : EventArgs
{
    public int Line { get; }
    public int Column { get; }
    public int Offset { get; }

    public CompletionRequestEventArgs(int line, int column, int offset)
    {
        Line = line;
        Column = column;
        Offset = offset;
    }
}

/// <summary>
/// Event args for data tip requests
/// </summary>
public class DataTipRequestEventArgs : EventArgs
{
    public string Expression { get; }
    public double ScreenX { get; }
    public double ScreenY { get; }
    public int Line { get; }
    public int Column { get; }

    public DataTipRequestEventArgs(string expression, double screenX, double screenY, int line = 0, int column = 0)
    {
        Expression = expression;
        ScreenX = screenX;
        ScreenY = screenY;
        Line = line;
        Column = column;
    }
}

/// <summary>
/// Information about the current text selection
/// </summary>
public class SelectionInfo
{
    public int StartLine { get; set; }
    public int StartColumn { get; set; }
    public int EndLine { get; set; }
    public int EndColumn { get; set; }
    public string SelectedText { get; set; } = "";

    /// <summary>
    /// Gets whether the selection spans multiple lines
    /// </summary>
    public bool IsMultiLine => StartLine != EndLine;
}

/// <summary>
/// Event args for signature help requests
/// </summary>
public class SignatureHelpRequestEventArgs : EventArgs
{
    public int Line { get; }
    public int Column { get; }

    public SignatureHelpRequestEventArgs(int line, int column)
    {
        Line = line;
        Column = column;
    }
}

/// <summary>
/// Event args for document highlight requests
/// </summary>
public class DocumentHighlightRequestEventArgs : EventArgs
{
    public int Line { get; }
    public int Column { get; }

    public DocumentHighlightRequestEventArgs(int line, int column)
    {
        Line = line;
        Column = column;
    }
}

public class DocumentLinkClickedEventArgs : EventArgs
{
    public string Target { get; }
    public string? Tooltip { get; }

    public DocumentLinkClickedEventArgs(string target, string? tooltip)
    {
        Target = target;
        Tooltip = tooltip;
    }
}
