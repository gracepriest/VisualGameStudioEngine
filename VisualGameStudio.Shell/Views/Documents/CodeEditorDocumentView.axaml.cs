using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.Editor.Completion;
using VisualGameStudio.Editor.Controls;
using VisualGameStudio.Editor.Margins;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.Controls;
using VisualGameStudio.Shell.ViewModels.Designer;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.Views.Controls;

namespace VisualGameStudio.Shell.Views.Documents;

public partial class CodeEditorDocumentView : UserControl
{
    private int _currentMatchIndex;
    private int _totalMatches;
    private CodeEditorDocumentViewModel? _subscribedVm;
    private bool _editorEventsWired;

    static CodeEditorDocumentView()
    {
        // ApplyEditorSettings is the consumer for every editor.* setting that maps onto a live
        // editor property. Register the consumers here (once, at type initialization) so the
        // Phase 3 contract test can prove these dialog settings are actually wired. The five below
        // are the pre-existing consumers (font family/size/ligatures, line numbers, word wrap);
        // Task 2.1 adds the rest alongside their wiring in ApplyEditorSettings.
        SettingsConsumerRegistry.RegisterConsumer("editor.fontFamily", "CodeEditorDocumentView.ApplyEditorSettings → EditorFontFamily");
        SettingsConsumerRegistry.RegisterConsumer("editor.fontSize", "CodeEditorDocumentView.ApplyEditorSettings → EditorFontSize");
        SettingsConsumerRegistry.RegisterConsumer("editor.fontLigatures", "CodeEditorDocumentView.ApplyEditorSettings → EnableFontLigatures");
        SettingsConsumerRegistry.RegisterConsumer("editor.lineNumbers", "CodeEditorDocumentView.ApplyEditorSettings → ShowLineNumbers");
        SettingsConsumerRegistry.RegisterConsumer("editor.wordWrap", "CodeEditorDocumentView.ApplyEditorSettings → WordWrap");

        // Task 2.1 additions — each wired in ApplyEditorSettings above.
        SettingsConsumerRegistry.RegisterConsumer("editor.tabSize", "CodeEditorDocumentView.ApplyEditorSettings → Options.IndentationSize");
        SettingsConsumerRegistry.RegisterConsumer("editor.insertSpaces", "CodeEditorDocumentView.ApplyEditorSettings → Options.ConvertTabsToSpaces");
        SettingsConsumerRegistry.RegisterConsumer("editor.highlightCurrentLine", "CodeEditorDocumentView.ApplyEditorSettings → Options.HighlightCurrentLine");
        SettingsConsumerRegistry.RegisterConsumer("editor.stickyScroll.enabled", "CodeEditorDocumentView.ApplyEditorSettings → StickyScrollEnabled");
        SettingsConsumerRegistry.RegisterConsumer("editor.bracketPairColorization", "CodeEditorDocumentView.ApplyEditorSettings → BracketPairColorization");
        SettingsConsumerRegistry.RegisterConsumer("editor.autoClosingBrackets", "CodeEditorDocumentView.ApplyEditorSettings → AutoCloseBrackets");
        SettingsConsumerRegistry.RegisterConsumer("editor.smoothScrolling", "CodeEditorDocumentView.ApplyEditorSettings → SmoothScrolling");
        SettingsConsumerRegistry.RegisterConsumer("editor.minimap.enabled", "CodeEditorDocumentView.ApplyEditorSettings → SetMinimapVisible");
        SettingsConsumerRegistry.RegisterConsumer("editor.renderWhitespace", "CodeEditorDocumentView.ApplyEditorSettings → SetWhitespaceVisible");
    }

    public CodeEditorDocumentView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnViewKeyDown;

        // ⛔⛔ PointerPressed on the toolbox CANNOT be wired as a XAML attribute. ListBox marks the
        // press HANDLED while updating selection, and `PointerPressed="..."` subscribes without
        // handledEventsToo — so the handler never ran, _toolboxDragKind stayed null, and every
        // OnToolboxPointerMoved returned at its first line. The row highlighted and nothing could
        // ever be dragged onto the canvas.
        //
        // MEASURED (Avalonia 11.3.13, headless): pressing a ListBox row fires the XAML-style
        // handler False / a handledEventsToo handler True with e.Handled ALREADY true.
        // PointerMoved and PointerReleased are NOT handled — they stay as XAML attributes, and
        // moving this one alone is the whole fix.
        ToolboxList.AddHandler(
            InputElement.PointerPressedEvent,
            OnToolboxPointerPressed,
            RoutingStrategies.Bubble,
            handledEventsToo: true);

        // Task 25: the component tray is a drop target for the same toolbox drag the canvas
        // accepts — but it routes to ITS OWN command (see OnTrayDrop).
        ComponentTray.AddHandler(DragDrop.DragOverEvent, OnTrayDragOver);
        ComponentTray.AddHandler(DragDrop.DropEvent, OnTrayDrop);
    }

    // ==================================================================
    // Task 25 — the component tray
    // ==================================================================

    /// <summary>
    /// A click on a tray item selects it through the shared <c>Selection</c> — the canvas's own
    /// subscription then pushes it into the property grid — and moves keyboard focus INTO the tray,
    /// which is what makes its Delete KeyBinding live.
    /// </summary>
    private void OnTrayItemPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not FormTrayItem item ||
            DataContext is not CodeEditorDocumentViewModel vm)
        {
            return;
        }

        vm.Tray.Select(
            item,
            add: e.KeyModifiers.HasFlag(KeyModifiers.Shift),
            toggle: e.KeyModifiers.HasFlag(KeyModifiers.Control));
        ComponentTray.Focus();
        e.Handled = true;
    }

    /// <summary>Double-click: the default handler, exactly as on the canvas (Task 22).</summary>
    private void OnTrayItemDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not FormTrayItem item ||
            DataContext is not CodeEditorDocumentViewModel vm)
        {
            return;
        }

        vm.ActivateControlCommand.Execute(item.Control);
        e.Handled = true;
    }

    private static string? DraggedKind(DragEventArgs e) =>
        e.Data.Contains(FormCanvasControl.ControlKindFormat) &&
        e.Data.Get(FormCanvasControl.ControlKindFormat) is string kind &&
        !string.IsNullOrEmpty(kind)
            ? kind
            : null;

    private void OnTrayDragOver(object? sender, DragEventArgs e)
    {
        // Copy only for a COMPONENT kind: the cursor says no to a Button over the tray before the
        // drop does, which is where a refusal is cheapest.
        var kind = DraggedKind(e);
        e.DragEffects = kind != null && BasicLang.Forms.FormControlCatalog.Find(kind) is { IsComponent: true }
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// ⛔ The tray's OWN command, never the canvas's <c>PlaceDroppedControlCommand</c>: a
    /// <c>FormControlDropRequest</c> carries no origin, so the canvas path would place a control
    /// kind at (0,0). <c>TrayDropCommand</c> places a component and refuses a control by name.
    /// </summary>
    private void OnTrayDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;

        var kind = DraggedKind(e);
        if (kind == null || DataContext is not CodeEditorDocumentViewModel vm)
        {
            return;
        }

        vm.TrayDropCommand.Execute(kind);
    }

    private void UnsubscribeFromViewModel(CodeEditorDocumentViewModel vm)
    {
        vm.NavigationRequested -= OnNavigationRequested;
        vm.FindRequested -= OnFindRequested;
        vm.ReplaceRequested -= OnReplaceRequested;
        vm.ToggleCommentRequested -= OnToggleCommentRequestedHandler;
        vm.ToggleWhitespaceRequested -= OnToggleWhitespaceRequestedHandler;
        vm.ToggleMinimapRequested -= OnToggleMinimapRequestedHandler;
        vm.ToggleColumnSelectionRequested -= OnToggleColumnSelectionRequestedHandler;
        vm.DuplicateLineRequested -= OnDuplicateLineRequestedHandler;
        vm.MoveLineUpRequested -= OnMoveLineUpRequestedHandler;
        vm.MoveLineDownRequested -= OnMoveLineDownRequestedHandler;
        vm.DeleteLineRequested -= OnDeleteLineRequestedHandler;
        vm.UndoRequested -= OnUndoRequestedHandler;
        vm.RedoRequested -= OnRedoRequestedHandler;
        vm.CutRequested -= OnCutRequestedHandler;
        vm.CopyRequested -= OnCopyRequestedHandler;
        vm.PasteRequested -= OnPasteRequestedHandler;
        vm.GetSelectionInfo = null;
        vm.DiagnosticsUpdated -= OnDiagnosticsUpdated;
        vm.CodeLensUpdated -= OnCodeLensUpdated;
        vm.InlineDebugValuesUpdated -= OnInlineDebugValuesUpdated;
        vm.ExecutionLineChanged -= OnExecutionLineChanged;
        vm.BreakpointVisualsUpdated -= OnBreakpointVisualsUpdated;
        vm.CompletionReceived -= OnCompletionReceived;
        vm.HoverResultReceived -= OnHoverResultReceived;
        vm.SignatureHelpResultReceived -= OnSignatureHelpResultReceived;
        vm.DocumentHighlightResultReceived -= OnDocumentHighlightResultReceived;
        vm.RenameResultReceived -= OnRenameResultReceived;
        vm.SelectionRangeReceived -= OnSelectionRangeReceived;
        vm.SemanticTokensUpdated -= OnSemanticTokensUpdated;
        vm.BlameAnnotationUpdated -= OnBlameAnnotationUpdated;
        vm.DirtyChanged -= OnDirtyChangedForGitGutter;
    }

    private void UnsubscribeFromEditor()
    {
        if (MainEditor != null && _editorEventsWired)
        {
            MainEditor.CompletionRequested -= OnCompletionRequested;
            MainEditor.GoToDefinitionRequested -= OnEditorGoToDefinition;
            MainEditor.PeekDefinitionRequested -= OnEditorPeekDefinition;
            MainEditor.FindAllReferencesRequested -= OnEditorFindAllReferences;
            MainEditor.RenameSymbolRequested -= OnEditorRenameSymbol;
            MainEditor.CodeActionsRequested -= OnEditorCodeActions;
            MainEditor.FormatDocumentRequested -= OnEditorFormatDocument;
            MainEditor.CodeLensClicked -= OnEditorCodeLensClicked;
            MainEditor.DataTipRequested -= OnDataTipRequested;
            MainEditor.SignatureHelpRequested -= OnEditorSignatureHelp;
            MainEditor.DocumentHighlightRequested -= OnEditorDocumentHighlight;
            MainEditor.DocumentLinkClicked -= OnEditorDocumentLinkClicked;
            MainEditor.FileDropped -= OnEditorFileDropped;
            MainEditor.EditorReady -= OnEditorReady;
            MainEditor.ConditionalBreakpointRequested -= OnEditorConditionalBreakpoint;
            MainEditor.LogpointRequested -= OnEditorLogpoint;
            MainEditor.EditBreakpointRequested -= OnEditorEditBreakpoint;
            MainEditor.RemoveBreakpointRequested -= OnEditorRemoveBreakpoint;
            MainEditor.ToggleEnableBreakpointRequested -= OnEditorToggleEnableBreakpoint;
            MainEditor.LostFocus -= OnEditorLostFocus;
            _highlightDebounceTimer?.Stop();
            _highlightDebounceTimer?.Dispose();
            _highlightDebounceTimer = null;
            _editorEventsWired = false;
        }
    }

    // Named handlers to allow unsubscribe (replaces lambdas).
    //
    // They route through LiveEditor, which is null unless THIS view is attached to the visual
    // tree (i.e. it is the shown document tab). Dock can leave a leaked/hidden duplicate view of
    // the same document subscribed to the view-model's edit events; without this guard a single
    // command double-applies — once per view, each at its own stale caret. That was the root
    // cause of Toggle Comment (and Duplicate/Move/Delete/Cut/Paste/Undo/Redo) hitting two lines.
    private CodeEditorControl? LiveEditor =>
        Avalonia.VisualTree.VisualExtensions.GetVisualRoot(this) != null ? MainEditor : null;

    private void OnToggleCommentRequestedHandler(object? s, EventArgs args) => LiveEditor?.ToggleLineComment();
    private void OnToggleWhitespaceRequestedHandler(object? s, bool show)
    {
        // Set the whitespace state directly (not toggling) so it tracks the view-model state.
        LiveEditor?.SetWhitespaceVisible(show);
    }
    private void OnToggleMinimapRequestedHandler(object? s, bool show)
    {
        // Push minimap visibility straight onto the editor. This event had no subscriber before —
        // the View-menu Toggle Minimap did nothing — and the old {Binding ShowMinimap} was dead, so
        // this handler + CodeEditorControl.SetMinimapVisible are what make the toggle real.
        LiveEditor?.SetMinimapVisible(show);
    }
    private void OnToggleColumnSelectionRequestedHandler(object? s, bool enabled)
    {
        var editor = LiveEditor;
        if (editor != null) editor.IsColumnSelectionMode = enabled;
    }
    private void OnDuplicateLineRequestedHandler(object? s, EventArgs args) => LiveEditor?.DuplicateLine();
    private void OnMoveLineUpRequestedHandler(object? s, EventArgs args) => LiveEditor?.MoveLineUp();
    private void OnMoveLineDownRequestedHandler(object? s, EventArgs args) => LiveEditor?.MoveLineDown();
    private void OnDeleteLineRequestedHandler(object? s, EventArgs args) => LiveEditor?.DeleteLine();
    private void OnUndoRequestedHandler(object? s, EventArgs args) => LiveEditor?.Undo();
    private void OnRedoRequestedHandler(object? s, EventArgs args) => LiveEditor?.Redo();
    private void OnCutRequestedHandler(object? s, EventArgs args) => LiveEditor?.Cut();
    private void OnCopyRequestedHandler(object? s, EventArgs args) => LiveEditor?.Copy();
    private void OnPasteRequestedHandler(object? s, EventArgs args) => LiveEditor?.Paste();

    private void OnEditorGoToDefinition(object? s, EventArgs e) => _subscribedVm?.RequestGoToDefinition();
    private void OnEditorPeekDefinition(object? s, EventArgs e) => _subscribedVm?.RequestPeekDefinition();
    private void OnEditorFindAllReferences(object? s, EventArgs e) => _subscribedVm?.RequestFindAllReferences();
    private void OnEditorRenameSymbol(object? s, EventArgs e) => _subscribedVm?.RequestRenameSymbol();
    private void OnEditorCodeActions(object? s, EventArgs e) => _subscribedVm?.RequestCodeActions();
    private void OnEditorFormatDocument(object? s, EventArgs e) => _subscribedVm?.RequestFormatDocument();
    private void OnEditorCodeLensClicked(object? s, Editor.TextMarkers.CodeLensClickedEventArgs e) =>
        _subscribedVm?.OnCodeLensClicked(new CodeLensClickedInfo
        {
            Title = e.Title,
            CommandName = e.CommandName,
            CommandArguments = e.CommandArguments,
            Line = e.Line
        });
    private void OnEditorSignatureHelp(object? s, Editor.Controls.SignatureHelpRequestEventArgs e) =>
        _subscribedVm?.RequestSignatureHelp(e.Line, e.Column);
    private void OnEditorDocumentHighlight(object? s, Editor.Controls.DocumentHighlightRequestEventArgs e) =>
        _subscribedVm?.RequestDocumentHighlight(e.Line, e.Column);

    private void OnEditorDocumentLinkClicked(object? s, Editor.Controls.DocumentLinkClickedEventArgs e)
    {
        try
        {
            if (string.IsNullOrEmpty(e.Target)) return;

            var target = e.Target;

            // Convert file URI to path
            if (target.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            {
                target = Uri.UnescapeDataString(target.Substring(8));
                // Handle Windows paths (file:///C:/path -> C:\path)
                target = target.Replace('/', System.IO.Path.DirectorySeparatorChar);
            }
            else if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                // Open URLs in the default browser
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = target,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DocumentLink] Failed to open URL: {ex.Message}");
                }
                return;
            }

            // Open the file in the IDE - find the MainWindowViewModel to call OpenFileAsync
            if (System.IO.File.Exists(target))
            {
                // Navigate up the visual tree to find MainWindow and its DataContext
                var mainWindow = TopLevel.GetTopLevel(this) as Avalonia.Controls.Window;
                if (mainWindow?.DataContext is MainWindowViewModel mainVm)
                {
                    _ = mainVm.OpenFileFromLinkAsync(target);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DocumentLink] Error handling link: {ex.Message}");
        }
    }

    private void OnEditorFileDropped(object? s, Editor.Controls.FileDroppedEventArgs e)
    {
        try
        {
            if (string.IsNullOrEmpty(e.FilePath)) return;

            var mainWindow = TopLevel.GetTopLevel(this) as Avalonia.Controls.Window;
            if (mainWindow?.DataContext is MainWindowViewModel mainVm)
            {
                _ = mainVm.OpenFileFromLinkAsync(e.FilePath);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[FileDropped] Error opening file: {ex.Message}");
        }
    }

    private void OnEditorReady(object? s, EventArgs e)
    {
        if (_subscribedVm != null)
            InitializeBreakpointSupport(_subscribedVm);

        // ApplyEditorSettings already ran from OnDataContextChanged, but possibly BEFORE the inner
        // TextEditor existed: the imperative appliers (SetIndentation / SetHighlightCurrentLine /
        // SetWhitespaceVisible) silently no-op while _textEditor is null, and ConfigureEditor then
        // writes hardcoded defaults (IndentationSize=4, ConvertTabsToSpaces=true,
        // HighlightCurrentLine=true) — so a user with e.g. tabSize=2 would get 4 until an unrelated
        // settings event. Re-apply now that the editor is real so the user's values win. Safe to
        // run twice: the method only reads effective values and sets them (idempotent).
        ApplyEditorSettings();

        // A new view over a document that was already open starts at line 1; the document knows where the user was.
        // After layout, or there is nothing to scroll yet.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_subscribedVm is { } vm && (vm.CaretLine, vm.CaretColumn) != (1, 1))
                MainEditor?.SetCaretPosition(vm.CaretLine, vm.CaretColumn);
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Forwards editor focus loss to the ViewModel for auto-save (onFocusChange mode).
    /// LostFocus bubbles from the inner text area, so focus moves that stay inside
    /// the editor control (search panel, completion popup) are filtered out.
    /// </summary>
    private void OnEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        try
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (focused is Avalonia.Visual focusedVisual && MainEditor != null &&
                Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(MainEditor, focusedVisual))
            {
                return; // focus is still within the editor control
            }

            _subscribedVm?.NotifyEditorFocusLost();
        }
        catch
        {
            // Focus queries can fail during window teardown; never crash the editor.
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        try
        {
        // Unsubscribe from previous ViewModel
        if (_subscribedVm != null)
        {
            UnsubscribeFromViewModel(_subscribedVm);
            UnsubscribeFromEditor();
            _subscribedVm = null;
        }

        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            _subscribedVm = vm;

            vm.NavigationRequested += OnNavigationRequested;
            if (vm.TakePendingNavigation() is { } pending)
            {
                // A move asked for before this view existed (Back into a file that was not on screen, say): after layout,
                // once the editor has its document.
                _pendingNavigationInFlight = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () =>
                    {
                        _pendingNavigationInFlight = false;
                        if (ReferenceEquals(DataContext, vm))
                        {
                            OnNavigationRequested(vm, new NavigationRequestedEventArgs(pending.Line, pending.Column));
                        }
                    },
                    Avalonia.Threading.DispatcherPriority.Loaded);
            }
            vm.FindRequested += OnFindRequested;
            vm.ReplaceRequested += OnReplaceRequested;
            vm.ToggleCommentRequested += OnToggleCommentRequestedHandler;
            vm.ToggleWhitespaceRequested += OnToggleWhitespaceRequestedHandler;
            vm.ToggleMinimapRequested += OnToggleMinimapRequestedHandler;
            vm.ToggleColumnSelectionRequested += OnToggleColumnSelectionRequestedHandler;
            vm.DuplicateLineRequested += OnDuplicateLineRequestedHandler;
            vm.MoveLineUpRequested += OnMoveLineUpRequestedHandler;
            vm.MoveLineDownRequested += OnMoveLineDownRequestedHandler;
            vm.DeleteLineRequested += OnDeleteLineRequestedHandler;
            vm.UndoRequested += OnUndoRequestedHandler;
            vm.RedoRequested += OnRedoRequestedHandler;
            vm.CutRequested += OnCutRequestedHandler;
            vm.CopyRequested += OnCopyRequestedHandler;
            vm.PasteRequested += OnPasteRequestedHandler;

            // Wire up selection info callback for extract method
            vm.GetSelectionInfo = () =>
            {
                var selectionInfo = MainEditor?.GetSelectionInfo();
                if (selectionInfo == null) return null;

                return new SelectionInfoDto
                {
                    StartLine = selectionInfo.StartLine,
                    StartColumn = selectionInfo.StartColumn,
                    EndLine = selectionInfo.EndLine,
                    EndColumn = selectionInfo.EndColumn,
                    SelectedText = selectionInfo.SelectedText
                };
            };

            // Initialize bookmark margin if service is available
            if (vm.BookmarkService != null && MainEditor != null)
            {
                MainEditor.InitializeBookmarks(vm.BookmarkService, vm.FilePath);
            }

            // Wire up LSP-based folding ranges
            if (MainEditor != null)
            {
                MainEditor.SetLanguageService(vm.LanguageService, vm.FilePath);
            }

            // Inline color-swatch language gate for the split panes. Split view HIDES
            // MainEditor (IsVisible="{Binding !IsSplitView}"), so without this the four
            // split editors would sit at ColorLanguage.None and every swatch vanishes.
            // Deliberately SetColorGateFile, NOT SetLanguageService — the split panes
            // must not gain LSP behavior (folding/completion) from a rendering gate.
            this.FindControl<CodeEditorControl>("TopEditor")?.SetColorGateFile(vm.FilePath);
            this.FindControl<CodeEditorControl>("BottomEditor")?.SetColorGateFile(vm.FilePath);
            this.FindControl<CodeEditorControl>("LeftEditor")?.SetColorGateFile(vm.FilePath);
            this.FindControl<CodeEditorControl>("RightEditor")?.SetColorGateFile(vm.FilePath);

            // Initialize git gutter and load initial changes
            if (MainEditor != null && vm.GitService != null && vm.FilePath != null)
            {
                MainEditor.InitializeGitGutter();
                _ = LoadGitChangesAsync(vm);
            }

            // Wire up git gutter refresh on save
            vm.DirtyChanged += OnDirtyChangedForGitGutter;

            // Wire up diagnostics (error highlighting)
            vm.DiagnosticsUpdated += OnDiagnosticsUpdated;

            // Wire up code lens
            vm.CodeLensUpdated += OnCodeLensUpdated;

            // Wire up inline debug values
            vm.InlineDebugValuesUpdated += OnInlineDebugValuesUpdated;

            // Wire up execution line highlighting
            vm.ExecutionLineChanged += OnExecutionLineChanged;

            // Wire up breakpoint visual updates (verified/unverified state)
            vm.BreakpointVisualsUpdated += OnBreakpointVisualsUpdated;

            // Wire up semantic token highlighting
            vm.SemanticTokensUpdated += OnSemanticTokensUpdated;

            // A document moved into a new tab well (a style switch, Reset Layout) gets a new view: give it what the
            // language server already sent the old one.
            if (vm.LatestDiagnostics != null) OnDiagnosticsUpdated(vm, vm.LatestDiagnostics);
            if (vm.LatestCodeLenses != null) OnCodeLensUpdated(vm, vm.LatestCodeLenses);
            if (vm.LatestSemanticTokens != null) OnSemanticTokensUpdated(vm, vm.LatestSemanticTokens);

            // Wire up code completion
            if (MainEditor != null)
            {
                MainEditor.CompletionRequested += OnCompletionRequested;

                // Wire up keyboard shortcut events from editor
                MainEditor.GoToDefinitionRequested += OnEditorGoToDefinition;
                MainEditor.PeekDefinitionRequested += OnEditorPeekDefinition;
                MainEditor.FindAllReferencesRequested += OnEditorFindAllReferences;
                MainEditor.RenameSymbolRequested += OnEditorRenameSymbol;
                MainEditor.CodeActionsRequested += OnEditorCodeActions;
                MainEditor.FormatDocumentRequested += OnEditorFormatDocument;
                MainEditor.CodeLensClicked += OnEditorCodeLensClicked;

                // Wire up hover/data tip events
                MainEditor.DataTipRequested += OnDataTipRequested;

                MainEditor.SignatureHelpRequested += OnEditorSignatureHelp;
                MainEditor.DocumentHighlightRequested += OnEditorDocumentHighlight;
                MainEditor.DocumentLinkClicked += OnEditorDocumentLinkClicked;
                MainEditor.FileDropped += OnEditorFileDropped;

                // Auto-save (onFocusChange): forward editor focus loss to the ViewModel
                MainEditor.LostFocus += OnEditorLostFocus;

                _editorEventsWired = true;

                // Initialize breakpoints (and re-apply editor settings — see OnEditorReady) once
                // the editor is ready; the inner TextEditor may not exist yet at this point.
                if (MainEditor.IsReady)
                {
                    InitializeBreakpointSupport(vm);
                }
                else
                {
                    MainEditor.EditorReady += OnEditorReady;
                }
            }
            vm.CompletionReceived += OnCompletionReceived;

            // Wire up hover result display
            vm.HoverResultReceived += OnHoverResultReceived;

            vm.SignatureHelpResultReceived += OnSignatureHelpResultReceived;
            vm.DocumentHighlightResultReceived += OnDocumentHighlightResultReceived;
            vm.RenameResultReceived += OnRenameResultReceived;
            vm.SelectionRangeReceived += OnSelectionRangeReceived;

            // Wire up inline blame annotations
            vm.BlameAnnotationUpdated += OnBlameAnnotationUpdated;

            // Apply editor settings (font family, size, ligatures, etc.)
            ApplyEditorSettings();

            // Subscribe to settings changes so editors update live
            SettingsViewModel.SettingsChanged -= OnGlobalSettingsChanged;
            SettingsViewModel.SettingsChanged += OnGlobalSettingsChanged;
        }
        }
        catch (Exception ex)
        {
            try
            {
                var crashLogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "vgs_crash.log");
                var msg = $"[{DateTime.Now:HH:mm:ss}] [DataContextChanged] {ex.GetType().FullName}: {ex.Message}\n{ex.StackTrace}\n";
                System.IO.File.AppendAllText(crashLogPath, msg);
            }
            catch { }
        }
    }

    private void OnSignatureHelpResultReceived(object? sender, SignatureHelpResultEventArgs e)
    {
        if (e.Help == null || e.Help.Signatures.Count == 0)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => MainEditor?.DismissSignatureHelp());
            return;
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            // Pass ALL overloads with their parameter labels so the editor can
            // bold the active parameter inline and cycle overloads (Up/Down).
            var data = new SignatureHelpDisplayData
            {
                ActiveSignature = e.Help.ActiveSignature,
                ActiveParameter = e.Help.ActiveParameter
            };

            foreach (var sig in e.Help.Signatures)
            {
                var info = new SignatureDisplayInfo
                {
                    Label = sig.Label,
                    Documentation = sig.Documentation
                };
                foreach (var p in sig.Parameters)
                {
                    info.ParameterLabels.Add(p.Label);
                    info.ParameterDocumentation.Add(p.Documentation);
                }
                data.Signatures.Add(info);
            }

            MainEditor?.ShowSignatureHelp(data);
        });
    }

    private void OnDocumentHighlightResultReceived(object? sender, DocumentHighlightResultEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (e.Highlights.Count == 0)
            {
                MainEditor?.ClearDocumentHighlights();
                return;
            }

            MainEditor?.ShowDocumentHighlights(
                e.Highlights.Select(h => (h.StartLine, h.StartColumn, h.EndLine, h.EndColumn, h.IsWrite)));
        });
    }

    private void OnRenameResultReceived(object? sender, RenameResultEventArgs e)
    {
        // Rename results are handled by MainWindowViewModel which applies workspace edits
    }

    private void OnSelectionRangeReceived(object? sender, SelectionRangeResultEventArgs e)
    {
        if (e.Range == null) return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            MainEditor?.SetSelection(e.Range.StartLine, e.Range.StartColumn, e.Range.EndLine, e.Range.EndColumn);
        });
    }

    private void OnDiagnosticsUpdated(object? sender, IEnumerable<DiagnosticItem> diagnostics)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            MainEditor?.UpdateDiagnostics(diagnostics);
        });
    }

    private void OnCodeLensUpdated(object? sender, IEnumerable<CodeLensItemInfo> lenses)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var lensList = lenses.ToList();
            if (lensList.Count == 0)
            {
                MainEditor?.ClearCodeLenses();
            }
            else
            {
                MainEditor?.ShowCodeLenses(
                    lensList.Select(l => new VisualGameStudio.Editor.TextMarkers.CodeLensItem
                    {
                        Line = l.Line,
                        Title = l.Title,
                        CommandName = l.CommandName,
                        CommandArguments = l.CommandArguments
                    }));
            }
        });
    }

    private void OnInlineDebugValuesUpdated(object? sender, IEnumerable<InlineDebugValueInfo> values)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var valueList = values.ToList();
            if (valueList.Count == 0)
            {
                MainEditor?.ClearInlineDebugValues();
            }
            else
            {
                MainEditor?.ShowInlineDebugValues(
                    valueList.Select(v => new VisualGameStudio.Editor.TextMarkers.InlineDebugValue
                    {
                        Line = v.Line,
                        Name = v.Name,
                        Value = v.Value
                    }));
            }
        });
    }

    private void OnBlameAnnotationUpdated(object? sender, (int LineNumber, string AnnotationText) e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (string.IsNullOrEmpty(e.AnnotationText) || e.LineNumber < 1)
            {
                MainEditor?.ClearInlineBlame();
            }
            else
            {
                MainEditor?.ShowInlineBlame(e.LineNumber, e.AnnotationText);
            }
        });
    }

    private void OnExecutionLineChanged(object? sender, int? line)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            SetCurrentExecutionLine(line);
        });
    }

    private void OnBreakpointVisualsUpdated(object? sender, Dictionary<int, BreakpointVisualInfo> visuals)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            SyncBreakpointVisuals(visuals);
        });
    }

    private void OnSemanticTokensUpdated(object? sender, int[] encodedData)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (encodedData.Length == 0)
                MainEditor?.ClearSemanticTokens();
            else
                MainEditor?.UpdateSemanticTokens(encodedData);
        });
    }

    private void OnCompletionRequested(object? sender, CompletionRequestEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestCompletion(e.Line, e.Column);
        }
    }

    private void OnCompletionReceived(object? sender, IEnumerable<Core.Abstractions.Services.CompletionItem> completions)
    {
        if (MainEditor == null) return;

        // Order by the server-provided rank (SortText) instead of discarding it
        var ordered = Core.Utilities.CompletionItemOrdering.OrderByServerRank(completions);

        // Convert CompletionItem to CompletionData for AvaloniaEdit,
        // threading through documentation, snippet format, filter text and
        // preselect. Materialize immediately to avoid deferred execution.
        var completionDataList = new List<CompletionData>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var c = ordered[i];
            var data = new CompletionData(
                c.Label,
                CompletionData.BuildDescription(c.Detail, c.Documentation),
                ConvertCompletionKind(c.Kind),
                c.InsertText ?? c.Label,
                isSnippet: c.InsertTextFormat == Core.Abstractions.Services.InsertTextFormat.Snippet,
                filterText: c.FilterText,
                sortText: c.SortText,
                preselect: c.Preselect)
            {
                // AvaloniaEdit picks the HIGHEST Priority among equal-quality
                // matches — encode the server rank so its best match wins.
                Priority = ordered.Count - i,
                // Carry the LSP item (with the server's opaque resolve token) so the
                // selected row can be lazily enriched via completionItem/resolve.
                SourceItem = c
            };
            completionDataList.Add(data);
        }

        // Ensure we're on the UI thread
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            MainEditor?.ShowCompletion(completionDataList);
        });
    }

    /// <summary>
    /// Maps the LSP wire kind onto the editor's glyph kind. Both enums mirror LSP 3.x's 25
    /// kinds name-for-name, so this is an exhaustive identity map — pinned by
    /// <c>CompletionKindMapTests</c>, which fails by name for ANY kind that falls through to
    /// the default arm (the pre-Task-13 bug: 10 kinds silently demoted to the Text glyph,
    /// invisible with BasicLang but all over clangd's EnumMember/Operator/TypeParameter
    /// lists). Public static: the test project has no InternalsVisibleTo into Shell.
    /// The default arm survives only for out-of-range values a future server might send.
    /// </summary>
    public static Editor.Completion.CompletionItemKind ConvertCompletionKind(Core.Abstractions.Services.CompletionItemKind kind)
    {
        return kind switch
        {
            Core.Abstractions.Services.CompletionItemKind.Text => Editor.Completion.CompletionItemKind.Text,
            Core.Abstractions.Services.CompletionItemKind.Method => Editor.Completion.CompletionItemKind.Method,
            Core.Abstractions.Services.CompletionItemKind.Function => Editor.Completion.CompletionItemKind.Function,
            Core.Abstractions.Services.CompletionItemKind.Constructor => Editor.Completion.CompletionItemKind.Constructor,
            Core.Abstractions.Services.CompletionItemKind.Field => Editor.Completion.CompletionItemKind.Field,
            Core.Abstractions.Services.CompletionItemKind.Variable => Editor.Completion.CompletionItemKind.Variable,
            Core.Abstractions.Services.CompletionItemKind.Class => Editor.Completion.CompletionItemKind.Class,
            Core.Abstractions.Services.CompletionItemKind.Interface => Editor.Completion.CompletionItemKind.Interface,
            Core.Abstractions.Services.CompletionItemKind.Module => Editor.Completion.CompletionItemKind.Module,
            Core.Abstractions.Services.CompletionItemKind.Property => Editor.Completion.CompletionItemKind.Property,
            Core.Abstractions.Services.CompletionItemKind.Unit => Editor.Completion.CompletionItemKind.Unit,
            Core.Abstractions.Services.CompletionItemKind.Value => Editor.Completion.CompletionItemKind.Value,
            Core.Abstractions.Services.CompletionItemKind.Enum => Editor.Completion.CompletionItemKind.Enum,
            Core.Abstractions.Services.CompletionItemKind.Keyword => Editor.Completion.CompletionItemKind.Keyword,
            Core.Abstractions.Services.CompletionItemKind.Snippet => Editor.Completion.CompletionItemKind.Snippet,
            Core.Abstractions.Services.CompletionItemKind.Color => Editor.Completion.CompletionItemKind.Color,
            Core.Abstractions.Services.CompletionItemKind.File => Editor.Completion.CompletionItemKind.File,
            Core.Abstractions.Services.CompletionItemKind.Reference => Editor.Completion.CompletionItemKind.Reference,
            Core.Abstractions.Services.CompletionItemKind.Folder => Editor.Completion.CompletionItemKind.Folder,
            Core.Abstractions.Services.CompletionItemKind.EnumMember => Editor.Completion.CompletionItemKind.EnumMember,
            Core.Abstractions.Services.CompletionItemKind.Constant => Editor.Completion.CompletionItemKind.Constant,
            Core.Abstractions.Services.CompletionItemKind.Struct => Editor.Completion.CompletionItemKind.Struct,
            Core.Abstractions.Services.CompletionItemKind.Event => Editor.Completion.CompletionItemKind.Event,
            Core.Abstractions.Services.CompletionItemKind.Operator => Editor.Completion.CompletionItemKind.Operator,
            Core.Abstractions.Services.CompletionItemKind.TypeParameter => Editor.Completion.CompletionItemKind.TypeParameter,
            _ => Editor.Completion.CompletionItemKind.Text
        };
    }

    private HashSet<int> _breakpointLines = new();

    private void InitializeBreakpointSupport(CodeEditorDocumentViewModel vm)
    {
        if (MainEditor == null) return;

        MainEditor.InitializeBreakpoints(_breakpointLines, line =>
        {
            // Toggle breakpoint visually
            if (_breakpointLines.Contains(line))
            {
                _breakpointLines.Remove(line);
            }
            else
            {
                _breakpointLines.Add(line);
            }
            MainEditor.UpdateBreakpoints(_breakpointLines);

            // Notify the ViewModel so breakpoint is registered with debugger
            vm.OnBreakpointToggled(line);
        });

        // Wire gutter context menu events (named handlers so we can unsubscribe)
        MainEditor.ConditionalBreakpointRequested += OnEditorConditionalBreakpoint;
        MainEditor.LogpointRequested += OnEditorLogpoint;
        MainEditor.EditBreakpointRequested += OnEditorEditBreakpoint;
        MainEditor.RemoveBreakpointRequested += OnEditorRemoveBreakpoint;
        MainEditor.ToggleEnableBreakpointRequested += OnEditorToggleEnableBreakpoint;
    }

    private void OnEditorConditionalBreakpoint(object? s, int line)
        => _subscribedVm?.OnConditionalBreakpointRequested(line);
    private void OnEditorLogpoint(object? s, int line)
        => _subscribedVm?.OnLogpointRequested(line);
    private void OnEditorEditBreakpoint(object? s, int line)
        => _subscribedVm?.OnEditBreakpointRequested(line);
    private void OnEditorRemoveBreakpoint(object? s, int line)
        => _subscribedVm?.OnRemoveBreakpointRequested(line);
    private void OnEditorToggleEnableBreakpoint(object? s, int line)
        => _subscribedVm?.OnToggleEnableBreakpointRequested(line);

    /// <summary>
    /// Updates the visual breakpoints to match the debugger's state
    /// </summary>
    public void SyncBreakpoints(IEnumerable<int> lines)
    {
        _breakpointLines = new HashSet<int>(lines);
        MainEditor?.UpdateBreakpoints(_breakpointLines);
    }

    /// <summary>
    /// Updates breakpoint visuals with full info including verified/unverified state and kind.
    /// </summary>
    public void SyncBreakpointVisuals(Dictionary<int, BreakpointVisualInfo> visuals)
    {
        _breakpointLines = new HashSet<int>(visuals.Keys);
        MainEditor?.UpdateBreakpoints(visuals);
    }

    /// <summary>
    /// Sets the current execution line (during debugging)
    /// </summary>
    public void SetCurrentExecutionLine(int? line)
    {
        MainEditor?.SetCurrentExecutionLine(line);
    }

    /// <summary>
    /// Gets the breakpoint lines
    /// </summary>
    public HashSet<int> GetBreakpointLines() => _breakpointLines;

    /// <summary>
    /// Loads git line changes for the current file and updates the gutter.
    /// </summary>
    private async Task LoadGitChangesAsync(CodeEditorDocumentViewModel vm)
    {
        try
        {
            if (vm.GitService == null || string.IsNullOrEmpty(vm.FilePath) || !vm.GitService.IsGitRepository)
                return;

            var changes = await vm.GitService.GetLineChangesAsync(vm.FilePath);

            // Must update UI on the UI thread
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                MainEditor?.SetGitChanges(changes);
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[GitGutter] Error loading changes: {ex.Message}");
        }
    }

    private void OnDirtyChangedForGitGutter(object? sender, EventArgs e)
    {
        if (sender is CodeEditorDocumentViewModel vm && !vm.IsDirty)
        {
            // File was just saved - refresh git gutter
            _ = LoadGitChangesAsync(vm);
        }
    }

    private void OnViewKeyDown(object? sender, KeyEventArgs e)
    {
        // Handle F3 for find next/previous even when find bar is hidden
        if (e.Key == Key.F3 && FindReplaceBar.IsVisible)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                OnFindPrevious(this, EventArgs.Empty);
            }
            else
            {
                OnFindNext(this, EventArgs.Empty);
            }
            e.Handled = true;
        }
    }

    private void OnFindRequested(object? sender, EventArgs e)
    {
        ShowFindBar(showReplace: false);
    }

    private void OnReplaceRequested(object? sender, EventArgs e)
    {
        ShowFindBar(showReplace: true);
    }

    public void ShowFindBar(bool showReplace = false)
    {
        // Use the inline find/replace overlay embedded in the editor control
        if (MainEditor != null)
        {
            if (showReplace)
                MainEditor.ShowInlineFindReplace();
            else
                MainEditor.ShowInlineFind();
        }
    }

    public void HideFindBar()
    {
        MainEditor?.HideInlineFind();
    }

    private void OnDataTipRequested(object? sender, DataTipRequestEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            if (vm.IsDebugPaused)
            {
                // When paused, try debug evaluation first. The handler in
                // MainWindowViewModel will fall back to LSP hover if eval fails.
                vm.RequestDataTipEvaluation(e.Expression, e.ScreenX, e.ScreenY, e.Line, e.Column);
            }
            else
            {
                // Not debugging - request LSP hover info only
                if (e.Line > 0 && e.Column > 0)
                {
                    vm.RequestHover(e.Line, e.Column);
                }
            }
        }
    }

    private void OnHoverResultReceived(object? sender, HoverResultEventArgs e)
    {
        if (e.Hover == null || string.IsNullOrWhiteSpace(e.Hover.Contents)) return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            MainEditor?.ShowHoverTooltip(e.Hover.Contents);
        });
    }

    private bool _pendingNavigationInFlight;

    private void OnNavigationRequested(object? sender, NavigationRequestedEventArgs e)
    {
        MainEditor?.SetCaretPosition(e.Line, e.Column);
        MainEditor?.Focus();
    }

    private string _previousText = "";

    /// <summary>
    /// Trigger keywords that should invoke on-type formatting when typed at the end of a line.
    /// </summary>
    private static readonly string[] OnTypeFormattingTriggerKeywords = new[]
    {
        "End Sub", "End If", "End Function", "End While", "End Module", "End Class"
    };

    private void OnTextChanged(object? sender, EventArgs e)
    {
        // Since we're using Document binding, edits go directly to vm.TextDocument
        // We just need to sync vm.Text for dirty tracking and other features
        if (sender is CodeEditorControl editor && DataContext is CodeEditorDocumentViewModel vm)
        {
            // Get text from the shared document
            var currentText = vm.TextDocument?.Text ?? "";
            vm.UpdateTextFromEditor(currentText);

            // Check for on-type formatting triggers
            CheckOnTypeFormattingTrigger(editor, vm, currentText);

            _previousText = currentText;
        }
    }

    private void CheckOnTypeFormattingTrigger(CodeEditorControl editor, CodeEditorDocumentViewModel vm, string currentText)
    {
        var caretLine = editor.CaretLine;
        var caretColumn = editor.CaretColumn;
        if (caretLine < 1 || string.IsNullOrEmpty(currentText)) return;

        var lines = currentText.Split('\n');

        // Check if Enter was pressed (new line inserted)
        var prevLineCount = _previousText.Split('\n').Length;
        var currLineCount = lines.Length;
        if (currLineCount > prevLineCount && caretLine >= 2)
        {
            // Enter was pressed - trigger on-type formatting for the previous line
            vm.RequestOnTypeFormatting(caretLine, caretColumn, "\n");
            return;
        }

        // Check if current line ends with a trigger keyword (e.g., "End Sub")
        if (caretLine <= lines.Length)
        {
            var lineText = lines[caretLine - 1].TrimEnd('\r');
            var trimmedLine = lineText.Trim();
            foreach (var keyword in OnTypeFormattingTriggerKeywords)
            {
                if (trimmedLine.Equals(keyword, System.StringComparison.OrdinalIgnoreCase))
                {
                    vm.RequestOnTypeFormatting(caretLine, caretColumn, keyword);
                    return;
                }
            }
        }
    }

    private System.Timers.Timer? _highlightDebounceTimer;

    private void OnCaretPositionChanged(object? sender, EventArgs e)
    {
        // While a move asked for before this view existed is still on its way, the editor's own caret (line 1, as it
        // attaches) is not where the user is: the view model already holds the target. Passing line 1 on would put a
        // false step in Back/Forward history and cut off Forward (review of plan Task 5.4).
        if (_pendingNavigationInFlight) return;

        if (sender is CodeEditorControl editor && DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.UpdateCaretPosition(editor.CaretLine, editor.CaretColumn);
            UpdateBreadcrumb(editor.CaretLine);

            // Debounce document highlight requests (250ms delay like VS Code)
            if (_highlightDebounceTimer == null)
            {
                _highlightDebounceTimer = new System.Timers.Timer(250);
                _highlightDebounceTimer.AutoReset = false;
                _highlightDebounceTimer.Elapsed += (_, _) =>
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (_subscribedVm != null && MainEditor != null)
                            _subscribedVm.RequestDocumentHighlight(MainEditor.CaretLine, MainEditor.CaretColumn);
                    });
                };
            }
            _highlightDebounceTimer.Stop();
            _highlightDebounceTimer.Start();
        }
    }

    private void UpdateBreadcrumb(int line)
    {
        if (DataContext is not CodeEditorDocumentViewModel vm || BreadcrumbBar == null) return;

        var text = vm.Text;
        if (string.IsNullOrEmpty(text)) return;

        var lines = text.Split('\n');

        // Parse all symbols in the file for dropdown population
        var allSymbols = ParseAllSymbols(lines);

        // Find the containing symbols at the current caret line
        var containingSymbols = FindContainingSymbols(lines, line);

        // Determine project name (from the MainWindowViewModel)
        string? projectName = null;
        var mainWindow = TopLevel.GetTopLevel(this) as Avalonia.Controls.Window;
        if (mainWindow?.DataContext is MainWindowViewModel mainVm)
        {
            projectName = mainVm.ProjectName;
        }

        // Determine file name and sibling files
        var fileName = vm.FilePath != null ? Path.GetFileName(vm.FilePath) : null;
        var siblingFiles = GetSiblingFiles(vm.FilePath);

        // Build sibling symbols for the dropdown (peer symbols at the same nesting level)
        var siblingSymbols = BuildSiblingSymbols(allSymbols, containingSymbols);

        BreadcrumbBar.SetFullPath(
            projectName,
            fileName,
            vm.FilePath,
            containingSymbols,
            siblingFiles,
            siblingSymbols);
    }

    /// <summary>
    /// Parses all named symbols (modules, classes, interfaces, functions, subs, properties, enums) from the file.
    /// </summary>
    private static List<ParsedSymbol> ParseAllSymbols(string[] lines)
    {
        var symbols = new List<ParsedSymbol>();
        string? currentContainer = null;

        for (int i = 0; i < lines.Length; i++)
        {
            var lineText = lines[i].Trim();
            var lineNum = i + 1;

            if (lineText.StartsWith("Module ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractName(lineText, "Module ");
                if (!string.IsNullOrEmpty(name))
                {
                    symbols.Add(new ParsedSymbol(name, lineNum, "Module", null));
                    currentContainer = name;
                }
            }
            else if (lineText.StartsWith("End Module", StringComparison.OrdinalIgnoreCase))
            {
                currentContainer = null;
            }
            else if (lineText.StartsWith("Class ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Class ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractName(lineText, "Class ");
                if (!string.IsNullOrEmpty(name))
                {
                    symbols.Add(new ParsedSymbol(name, lineNum, "Class", currentContainer));
                    currentContainer = name;
                }
            }
            else if (lineText.StartsWith("End Class", StringComparison.OrdinalIgnoreCase))
            {
                currentContainer = null;
            }
            else if (lineText.StartsWith("Interface ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Interface ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractName(lineText, "Interface ");
                if (!string.IsNullOrEmpty(name))
                {
                    symbols.Add(new ParsedSymbol(name, lineNum, "Interface", currentContainer));
                    currentContainer = name;
                }
            }
            else if (lineText.StartsWith("End Interface", StringComparison.OrdinalIgnoreCase))
            {
                currentContainer = null;
            }
            else if (lineText.StartsWith("Sub ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Sub ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractMethodName(lineText, "Sub ");
                if (!string.IsNullOrEmpty(name))
                    symbols.Add(new ParsedSymbol(name, lineNum, "Sub", currentContainer));
            }
            else if (lineText.StartsWith("Function ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Function ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractMethodName(lineText, "Function ");
                if (!string.IsNullOrEmpty(name))
                    symbols.Add(new ParsedSymbol(name, lineNum, "Function", currentContainer));
            }
            else if (lineText.StartsWith("Property ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Property ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractName(lineText, "Property ");
                if (!string.IsNullOrEmpty(name))
                    symbols.Add(new ParsedSymbol(name, lineNum, "Property", currentContainer));
            }
            else if (lineText.StartsWith("Enum ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Enum ", StringComparison.OrdinalIgnoreCase))
            {
                var name = ExtractName(lineText, "Enum ");
                if (!string.IsNullOrEmpty(name))
                    symbols.Add(new ParsedSymbol(name, lineNum, "Enum", currentContainer));
            }
        }

        return symbols;
    }

    /// <summary>
    /// Finds the containing module/class/function at the given line.
    /// </summary>
    private static List<(string Name, int Line, string Kind)> FindContainingSymbols(string[] lines, int line)
    {
        string? currentModule = null;
        int moduleStartLine = 0;
        string? currentClass = null;
        int classStartLine = 0;
        string? currentMethod = null;
        int methodStartLine = 0;

        for (int i = 0; i < Math.Min(line, lines.Length); i++)
        {
            var lineText = lines[i].Trim();
            var lineNum = i + 1;

            if (lineText.StartsWith("Module ", StringComparison.OrdinalIgnoreCase))
            {
                currentModule = ExtractName(lineText, "Module ");
                moduleStartLine = lineNum;
                currentClass = null;
                currentMethod = null;
            }
            else if (lineText.StartsWith("End Module", StringComparison.OrdinalIgnoreCase))
            {
                if (line <= lineNum) break;
                currentModule = null;
            }
            else if (lineText.StartsWith("Class ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Class ", StringComparison.OrdinalIgnoreCase))
            {
                currentClass = ExtractName(lineText, "Class ");
                classStartLine = lineNum;
                currentMethod = null;
            }
            else if (lineText.StartsWith("End Class", StringComparison.OrdinalIgnoreCase))
            {
                if (line <= lineNum) break;
                currentClass = null;
            }
            else if (lineText.StartsWith("Sub ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Sub ", StringComparison.OrdinalIgnoreCase))
            {
                currentMethod = ExtractMethodName(lineText, "Sub ");
                methodStartLine = lineNum;
            }
            else if (lineText.StartsWith("Function ", StringComparison.OrdinalIgnoreCase) ||
                     lineText.Contains(" Function ", StringComparison.OrdinalIgnoreCase))
            {
                currentMethod = ExtractMethodName(lineText, "Function ");
                methodStartLine = lineNum;
            }
            else if (lineText.StartsWith("End Sub", StringComparison.OrdinalIgnoreCase) ||
                     lineText.StartsWith("End Function", StringComparison.OrdinalIgnoreCase))
            {
                if (line <= lineNum) break;
                currentMethod = null;
            }
        }

        var result = new List<(string Name, int Line, string Kind)>();
        if (!string.IsNullOrEmpty(currentModule))
            result.Add((currentModule!, moduleStartLine, "Module"));
        if (!string.IsNullOrEmpty(currentClass))
            result.Add((currentClass!, classStartLine, "Class"));
        if (!string.IsNullOrEmpty(currentMethod))
            result.Add((currentMethod!, methodStartLine, "Function"));
        return result;
    }

    /// <summary>
    /// Collects sibling files in the same directory (for the file segment dropdown).
    /// </summary>
    private static List<BreadcrumbSibling>? GetSiblingFiles(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return null;
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (dir == null || !Directory.Exists(dir)) return null;

            var siblings = new List<BreadcrumbSibling>();
            var extensions = new[] { ".bas", ".bl", ".blproj", ".cs", ".vb", ".cpp", ".h", ".json", ".xml", ".txt" };
            foreach (var file in Directory.GetFiles(dir)
                .Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
            {
                siblings.Add(new BreadcrumbSibling
                {
                    Name = Path.GetFileName(file),
                    FullPath = file,
                    Kind = "File"
                });
            }
            return siblings.Count > 0 ? siblings : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Builds sibling symbols for the dropdown based on the current container.
    /// Shows peer symbols at the same nesting level.
    /// </summary>
    private static List<BreadcrumbSibling>? BuildSiblingSymbols(
        List<ParsedSymbol> allSymbols,
        List<(string Name, int Line, string Kind)> containingSymbols)
    {
        var siblings = new List<BreadcrumbSibling>();

        if (containingSymbols.Count == 0)
        {
            // At top level: show all top-level symbols
            foreach (var sym in allSymbols.Where(s => s.Container == null))
            {
                siblings.Add(new BreadcrumbSibling
                {
                    Name = sym.Name,
                    Kind = sym.Kind,
                    Line = sym.Line
                });
            }
        }
        else
        {
            // Inside a container: show peer members of the innermost container
            var innermost = containingSymbols.Last();
            foreach (var sym in allSymbols.Where(s =>
                s.Container != null &&
                s.Container.Equals(innermost.Name, StringComparison.OrdinalIgnoreCase) &&
                (s.Kind == "Function" || s.Kind == "Sub" || s.Kind == "Property")))
            {
                siblings.Add(new BreadcrumbSibling
                {
                    Name = sym.Name,
                    Kind = sym.Kind,
                    Line = sym.Line
                });
            }
        }

        return siblings.Count > 0 ? siblings : null;
    }

    private static string ExtractName(string line, string keyword)
    {
        var idx = line.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "";
        var rest = line.Substring(idx + keyword.Length).Trim();
        var endIdx = rest.IndexOfAny(new[] { ' ', '(', '\r', '\n', ':' });
        return endIdx > 0 ? rest.Substring(0, endIdx) : rest;
    }

    private static string ExtractMethodName(string line, string keyword)
    {
        var idx = line.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return "";
        var rest = line.Substring(idx + keyword.Length).Trim();
        var endIdx = rest.IndexOf('(');
        if (endIdx < 0) endIdx = rest.IndexOfAny(new[] { ' ', '\r', '\n' });
        return endIdx > 0 ? rest.Substring(0, endIdx).Trim() : rest.Trim();
    }

    private void OnBreadcrumbItemClicked(object? sender, BreadcrumbItem item)
    {
        if (item.Line > 0)
        {
            MainEditor?.GoToLine(item.Line);
        }
    }

    private void OnBreadcrumbSiblingSelected(object? sender, BreadcrumbSiblingSelectedEventArgs e)
    {
        var sibling = e.Sibling;

        if (e.SourceType == BreadcrumbItemType.File && !string.IsNullOrEmpty(sibling.FullPath))
        {
            // Open sibling file via MainWindowViewModel
            var mainWindow = TopLevel.GetTopLevel(this) as Avalonia.Controls.Window;
            if (mainWindow?.DataContext is MainWindowViewModel mainVm)
            {
                _ = mainVm.OpenFileFromLinkAsync(sibling.FullPath);
            }
        }
        else if (e.SourceType == BreadcrumbItemType.Symbol && sibling.Line > 0)
        {
            // Navigate to the symbol in the current document
            MainEditor?.GoToLine(sibling.Line);
        }
    }

    /// <summary>
    /// Simple parsed symbol record for breadcrumb analysis.
    /// </summary>
    private record ParsedSymbol(string Name, int Line, string Kind, string? Container);

    private void OnCut(object? sender, RoutedEventArgs e)
    {
        MainEditor?.Cut();
    }

    private void OnCopy(object? sender, RoutedEventArgs e)
    {
        MainEditor?.Copy();
    }

    private void OnPaste(object? sender, RoutedEventArgs e)
    {
        MainEditor?.Paste();
    }

    private void OnAddToWatch(object? sender, RoutedEventArgs e)
    {
        MainEditor?.RequestAddToWatch();
    }

    private void OnAddToWatchRequested(object? sender, string expression)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestAddToWatch(expression);
        }
    }

    private void OnToggleComment(object? sender, RoutedEventArgs e)
    {
        MainEditor?.ToggleLineComment();
    }

    private void OnGoToDefinition(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestGoToDefinition();
        }
    }

    private void OnFindAllReferences(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestFindAllReferences();
        }
    }

    private void OnShowCallHierarchy(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestShowCallHierarchy();
        }
    }

    private void OnRenameSymbol(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestRenameSymbol();
        }
    }

    private void OnExtractMethod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestExtractMethod();
        }
    }

    private void OnInlineMethod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestInlineMethod();
        }
    }

    private void OnIntroduceVariable(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestIntroduceVariable();
        }
    }

    private void OnExtractConstant(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestExtractConstant();
        }
    }

    private void OnInlineConstant(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestInlineConstant();
        }
    }

    private void OnInlineVariable(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestInlineVariable();
        }
    }

    private void OnChangeSignature(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestChangeSignature();
        }
    }

    private void OnEncapsulateField(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestEncapsulateField();
        }
    }

    private void OnInlineField(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestInlineField();
        }
    }

    private void OnMoveTypeToFile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestMoveTypeToFile();
        }
    }

    private void OnExtractInterface(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestExtractInterface();
        }
    }

    private void OnGenerateConstructor(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestGenerateConstructor();
        }
    }

    private void OnImplementInterface(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestImplementInterface();
        }
    }

    private void OnOverrideMethod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestOverrideMethod();
        }
    }

    private void OnAddParameter(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestAddParameter();
        }
    }

    private void OnRemoveParameter(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestRemoveParameter();
        }
    }

    private void OnReorderParameters(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestReorderParameters();
        }
    }

    private void OnRenameParameter(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestRenameParameter();
        }
    }

    private void OnChangeParameterType(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestChangeParameterType();
        }
    }

    private void OnMakeParameterOptional(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestMakeParameterOptional();
        }
    }

    private void OnMakeParameterRequired(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestMakeParameterRequired();
        }
    }

    private void OnConvertToNamedArguments(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestConvertToNamedArguments();
        }
    }

    private void OnConvertToPositionalArguments(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestConvertToPositionalArguments();
        }
    }

    private void OnSafeDelete(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestSafeDelete();
        }
    }

    private void OnPullMembersUp(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestPullMembersUp();
        }
    }

    private void OnPushMembersDown(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestPushMembersDown();
        }
    }

    private void OnUseBaseType(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestUseBaseType();
        }
    }

    private void OnConvertToInterface(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestConvertToInterface();
        }
    }

    private void OnInvertIf(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestInvertIf();
        }
    }

    private void OnConvertToSelectCase(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestConvertToSelectCase();
        }
    }

    private void OnSplitDeclaration(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestSplitDeclaration();
        }
    }

    private void OnIntroduceField(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestIntroduceField();
        }
    }

    private void OnSurroundWith(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestSurroundWith();
        }
    }

    private void OnPeekDefinition(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm)
        {
            vm.RequestPeekDefinition();
        }
    }

    private async void OnShowFileHistory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CodeEditorDocumentViewModel vm && !string.IsNullOrEmpty(vm.FilePath))
        {
            try
            {
                var historyWindow = new Dialogs.FileHistoryWindow();
                var parentWindow = TopLevel.GetTopLevel(this) as Window;

                // Load history before showing the dialog
                await historyWindow.LoadHistoryAsync(vm.FilePath);

                if (parentWindow != null)
                {
                    await historyWindow.ShowDialog(parentWindow);
                }
                else
                {
                    historyWindow.Show();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to show file history: {ex.Message}");
            }
        }
    }

    #region Find/Replace

    private void OnFindNext(object? sender, EventArgs e)
    {
        if (MainEditor == null || string.IsNullOrEmpty(FindReplaceBar.SearchText))
            return;

        var found = MainEditor.Find(
            FindReplaceBar.SearchText,
            FindReplaceBar.MatchCase,
            FindReplaceBar.WholeWord,
            FindReplaceBar.UseRegex);

        if (found)
        {
            _currentMatchIndex++;
            if (_currentMatchIndex > _totalMatches)
                _currentMatchIndex = 1;
        }

        UpdateMatchCount();
    }

    private void OnFindPrevious(object? sender, EventArgs e)
    {
        if (MainEditor == null || string.IsNullOrEmpty(FindReplaceBar.SearchText))
            return;

        // For find previous, we need to search backwards
        // The editor's Find method searches forward, so we implement backward search here
        var found = FindPreviousMatch();

        if (found)
        {
            _currentMatchIndex--;
            if (_currentMatchIndex < 1)
                _currentMatchIndex = _totalMatches;
        }

        UpdateMatchCount();
    }

    private bool FindPreviousMatch()
    {
        if (MainEditor == null) return false;

        var text = MainEditor.Text;
        var searchText = FindReplaceBar.SearchText;
        var comparison = FindReplaceBar.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        // Start searching from before the current selection
        var startOffset = MainEditor.CaretOffset - 1;
        if (startOffset < 0) startOffset = text.Length - 1;

        if (FindReplaceBar.UseRegex)
        {
            try
            {
                var options = FindReplaceBar.MatchCase
                    ? System.Text.RegularExpressions.RegexOptions.None
                    : System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                var regex = new System.Text.RegularExpressions.Regex(searchText, options);

                // Find all matches and get the one before current position
                var matches = regex.Matches(text);
                System.Text.RegularExpressions.Match? lastMatch = null;

                foreach (System.Text.RegularExpressions.Match match in matches)
                {
                    if (match.Index < startOffset)
                        lastMatch = match;
                    else
                        break;
                }

                // If no match found before, wrap to end
                if (lastMatch == null && matches.Count > 0)
                    lastMatch = matches[matches.Count - 1];

                if (lastMatch != null)
                {
                    SelectInEditor(lastMatch.Index, lastMatch.Length);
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
            var foundIndex = text.LastIndexOf(searchText, startOffset, comparison);
            if (foundIndex < 0)
            {
                // Wrap to end
                foundIndex = text.LastIndexOf(searchText, comparison);
            }

            if (foundIndex >= 0)
            {
                if (FindReplaceBar.WholeWord && !IsWholeWord(text, foundIndex, searchText.Length))
                {
                    // Continue searching backwards
                    var searchStart = foundIndex - 1;
                    while (searchStart >= 0)
                    {
                        foundIndex = text.LastIndexOf(searchText, searchStart, comparison);
                        if (foundIndex < 0) break;
                        if (IsWholeWord(text, foundIndex, searchText.Length))
                        {
                            SelectInEditor(foundIndex, searchText.Length);
                            return true;
                        }
                        searchStart = foundIndex - 1;
                    }
                    return false;
                }

                SelectInEditor(foundIndex, searchText.Length);
                return true;
            }
        }

        return false;
    }

    private void SelectInEditor(int offset, int length)
    {
        if (MainEditor == null) return;

        MainEditor.SetSelection(offset, length);
    }

    private bool IsWholeWord(string text, int offset, int length)
    {
        var start = offset > 0 && char.IsLetterOrDigit(text[offset - 1]);
        var end = offset + length < text.Length && char.IsLetterOrDigit(text[offset + length]);
        return !start && !end;
    }

    private void OnReplace(object? sender, EventArgs e)
    {
        if (MainEditor == null || string.IsNullOrEmpty(FindReplaceBar.SearchText))
            return;

        MainEditor.Replace(
            FindReplaceBar.SearchText,
            FindReplaceBar.ReplaceText ?? "",
            FindReplaceBar.MatchCase,
            FindReplaceBar.WholeWord);

        UpdateMatchCount();
    }

    private void OnReplaceAll(object? sender, EventArgs e)
    {
        if (MainEditor == null || string.IsNullOrEmpty(FindReplaceBar.SearchText))
            return;

        var count = MainEditor.ReplaceAll(
            FindReplaceBar.SearchText,
            FindReplaceBar.ReplaceText ?? "",
            FindReplaceBar.MatchCase,
            FindReplaceBar.WholeWord,
            FindReplaceBar.UseRegex);

        FindReplaceBar.MatchCountText = $"{count} replaced";
        _totalMatches = 0;
        _currentMatchIndex = 0;
    }

    private void OnCloseFindReplace(object? sender, EventArgs e)
    {
        HideFindBar();
    }

    private void OnSearchTextChanged(object? sender, EventArgs e)
    {
        UpdateMatchCount();

        // Auto-find as you type (highlight first match)
        if (!string.IsNullOrEmpty(FindReplaceBar.SearchText) && MainEditor != null)
        {
            MainEditor.Find(
                FindReplaceBar.SearchText,
                FindReplaceBar.MatchCase,
                FindReplaceBar.WholeWord,
                FindReplaceBar.UseRegex);
        }
    }

    private void UpdateMatchCount()
    {
        if (MainEditor == null || string.IsNullOrEmpty(FindReplaceBar.SearchText))
        {
            FindReplaceBar.MatchCountText = "";
            _totalMatches = 0;
            _currentMatchIndex = 0;
            return;
        }

        var text = MainEditor.Text;
        var searchText = FindReplaceBar.SearchText;

        try
        {
            if (FindReplaceBar.UseRegex)
            {
                var options = FindReplaceBar.MatchCase
                    ? System.Text.RegularExpressions.RegexOptions.None
                    : System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                var regex = new System.Text.RegularExpressions.Regex(searchText, options);
                _totalMatches = regex.Matches(text).Count;
            }
            else
            {
                var comparison = FindReplaceBar.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                var count = 0;
                var index = 0;

                while ((index = text.IndexOf(searchText, index, comparison)) != -1)
                {
                    if (!FindReplaceBar.WholeWord || IsWholeWord(text, index, searchText.Length))
                    {
                        count++;
                    }
                    index += searchText.Length;
                }

                _totalMatches = count;
            }

            if (_totalMatches == 0)
            {
                FindReplaceBar.MatchCountText = "No results";
                _currentMatchIndex = 0;
            }
            else if (_currentMatchIndex == 0)
            {
                _currentMatchIndex = 1;
                FindReplaceBar.MatchCountText = $"1 of {_totalMatches}";
            }
            else
            {
                FindReplaceBar.MatchCountText = $"{_currentMatchIndex} of {_totalMatches}";
            }
        }
        catch
        {
            // Invalid regex
            FindReplaceBar.MatchCountText = "Invalid pattern";
            _totalMatches = 0;
        }
    }

    #endregion

    #region Settings Application

    private void OnGlobalSettingsChanged(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => ApplyEditorSettings());
    }

    /// <summary>
    /// Reads editor settings from the single store (<see cref="ISettingsService"/> effective
    /// values) and applies font family, font size, ligatures, line numbers, and word wrap to all
    /// editor instances in this view. Runs on construction and again whenever
    /// <see cref="SettingsViewModel.SettingsChanged"/> fires, so these settings are live (not
    /// OK-only) — the dialog's live edits write through the same service. Reading the retired
    /// legacy %APPDATA% file here is what made these settings apply on OK only and revert on
    /// restart.
    /// </summary>
    private void ApplyEditorSettings()
    {
        try
        {
            // Null-tolerant: this view can be constructed in unit tests / design mode before
            // App.Services is initialized. The inline defaults below only govern that
            // null-service path; in production the service resolves unset keys from its own
            // schema defaults (which these mirror).
            var settings = App.Services?.GetService(typeof(ISettingsService)) as ISettingsService;

            var fontFamily = settings?.Get<string>("editor.fontFamily", "Cascadia Code") ?? "Cascadia Code";
            var fontSize = settings?.Get<int>("editor.fontSize", 14) ?? 14;
            var fontLigatures = settings?.Get<bool>("editor.fontLigatures", false) ?? false;
            var showLineNumbers = (settings?.Get<string>("editor.lineNumbers", "on") ?? "on") != "off";
            var wordWrap = (settings?.Get<string>("editor.wordWrap", "off") ?? "off") != "off";

            // Task 2.1 — indentation / display / behavior settings, now live via this same re-apply.
            var tabSize = settings?.Get<int>("editor.tabSize", 4) ?? 4;
            var insertSpaces = settings?.Get<bool>("editor.insertSpaces", true) ?? true;
            var highlightCurrentLine = settings?.Get<bool>("editor.highlightCurrentLine", true) ?? true;
            var stickyScroll = settings?.Get<bool>("editor.stickyScroll.enabled", true) ?? true;
            var bracketColorization = settings?.Get<bool>("editor.bracketPairColorization", true) ?? true;
            // autoClosingBrackets persists as the VS Code enum string ("always"/"never").
            var autoCloseBrackets = (settings?.Get<string>("editor.autoClosingBrackets", "always") ?? "always") != "never";
            var smoothScrolling = settings?.Get<bool>("editor.smoothScrolling", true) ?? true;
            var minimapEnabled = settings?.Get<bool>("editor.minimap.enabled", true) ?? true;
            // renderWhitespace: any value other than "none" makes whitespace visible (boundary /
            // selection are treated as "all" — see D3: those choices were removed from the dialog).
            var renderWhitespace = (settings?.Get<string>("editor.renderWhitespace", "none") ?? "none") != "none";

            var editors = new[]
            {
                MainEditor,
                this.FindControl<CodeEditorControl>("TopEditor"),
                this.FindControl<CodeEditorControl>("BottomEditor"),
                this.FindControl<CodeEditorControl>("LeftEditor"),
                this.FindControl<CodeEditorControl>("RightEditor")
            };

            foreach (var editor in editors)
            {
                if (editor == null) continue;

                // Task 2.3 — hand each editor the live settings store so its IntelliSense gates
                // (intellisense.autoComplete / signatureHelp / delay) can read at point-of-use.
                editor.SetSettingsService(settings);

                if (!string.IsNullOrWhiteSpace(fontFamily))
                    editor.EditorFontFamily = fontFamily;

                if (fontSize > 0)
                    editor.EditorFontSize = fontSize;

                editor.EnableFontLigatures = fontLigatures;

                editor.ShowLineNumbers = showLineNumbers;
                editor.WordWrap = wordWrap;

                editor.SetIndentation(tabSize, insertSpaces);
                editor.SetHighlightCurrentLine(highlightCurrentLine);
                editor.StickyScrollEnabled = stickyScroll;
                editor.BracketPairColorization = bracketColorization;
                editor.AutoCloseBrackets = autoCloseBrackets;
                editor.SmoothScrolling = smoothScrolling;
                editor.SetMinimapVisible(minimapEnabled);
                editor.SetWhitespaceVisible(renderWhitespace);
            }
        }
        catch
        {
            // Settings application is non-critical
        }
    }

    #endregion

    #region Designer toolbox drag source

    // ⛔⛔ Without these three handlers the toolbox is a LIST, not a source. That was the state
    // this feature shipped in first: a toolbox naming ten control kinds, a canvas that drew and
    // selected, and no way whatsoever to put a control on a form except by typing XML in Code view.
    // "A generator with no caller" has a user-facing twin, and this is it.

    /// <summary>Where the press landed and what it was on, or null when no drag is pending.</summary>
    private Point? _toolboxDragOrigin;
    private string? _toolboxDragKind;
    private string? _toolboxDragClsid;

    private void OnToolboxPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // ⚠ The kind comes from the item under the POINTER, not from ListBox.SelectedItem: on a
        // press the selection has not moved yet, so using it would drag whatever was selected last
        // — the previous row, or nothing at all on the very first drag of a session.
        if ((e.Source as Control)?.DataContext is FormToolboxItem item)
        {
            _toolboxDragOrigin = e.GetPosition(this);
            _toolboxDragKind = item.Kind;
            _toolboxDragClsid = item.NewCom?.Clsid;
        }
    }

    private async void OnToolboxPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_toolboxDragOrigin is not { } origin || _toolboxDragKind is not { } kind)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _toolboxDragOrigin = null;
            return;
        }

        // ⚠ A threshold, so a plain click still selects the row instead of starting a drag nobody
        // asked for. Without it every click on the toolbox becomes a drag gesture and the list
        // stops behaving like a list.
        var moved = e.GetPosition(this) - origin;
        if (Math.Abs(moved.X) < 4 && Math.Abs(moved.Y) < 4)
        {
            return;
        }

        // Cleared BEFORE the await: DoDragDrop runs a nested loop until the drop, and a second
        // PointerMoved arriving in the meantime would start a second drag for the same press.
        var clsid = _toolboxDragClsid;
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;

        var data = new DataObject();
        data.Set(FormCanvasControl.ControlKindFormat, kind);
        if (clsid != null)
        {
            // Every installed NewCOM control is the same kind; this is which one.
            data.Set(FormCanvasControl.NewComClsidFormat, clsid);
        }

        try
        {
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy);
        }
        catch (Exception)
        {
            // A drag that the platform refuses to start is not worth taking the IDE down for. The
            // toolbox stays usable and the user can try again.
        }
    }

    private void OnToolboxPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;
    }

    #endregion
}
