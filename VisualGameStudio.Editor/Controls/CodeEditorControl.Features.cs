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
    #region Multi-Cursor Support

    /// <summary>
    /// Gets whether multi-cursor mode is active
    /// </summary>
    public bool IsMultiCursorActive => _multiCursorManager?.IsEnabled ?? false;

    /// <summary>
    /// Gets the number of active cursors (including main cursor)
    /// </summary>
    public int CursorCount => _multiCursorManager?.CursorCount ?? 1;

    /// <summary>
    /// Adds a cursor at the specified offset
    /// </summary>
    public void AddCursorAt(int offset)
    {
        _multiCursorManager?.AddCursor(offset);
    }

    /// <summary>
    /// Adds a cursor above the current line
    /// </summary>
    public void AddCursorAbove()
    {
        _multiCursorManager?.AddCursorAbove();
    }

    /// <summary>
    /// Adds a cursor below the current line
    /// </summary>
    public void AddCursorBelow()
    {
        _multiCursorManager?.AddCursorBelow();
    }

    /// <summary>
    /// Adds the next occurrence of the selected word as a new cursor
    /// </summary>
    public void AddNextOccurrence()
    {
        _multiCursorManager?.AddNextOccurrence();
    }

    /// <summary>
    /// Selects all occurrences of the current word or selection
    /// </summary>
    public void SelectAllOccurrences()
    {
        _multiCursorManager?.SelectAllOccurrences();
    }

    /// <summary>
    /// Clears all additional cursors and exits multi-cursor mode
    /// </summary>
    public void ClearMultiCursors()
    {
        _multiCursorManager?.Disable();
    }

    #endregion

    #region Data Tips / Hover Evaluation

    private void OnTextAreaPointerMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(_textEditor.TextArea.TextView);

        // Get the offset under the mouse
        var offset = GetOffsetFromPoint(point);
        var word = offset >= 0 ? GetWordAtOffset(offset) : null;

        // Keep the visible tooltip open while the pointer stays within the
        // word it belongs to — small movements inside a word must not
        // dismiss it (VS Code behavior).
        if (_errorTooltip?.IsOpen == true && !string.IsNullOrWhiteSpace(word) && word == _tooltipWord)
        {
            _lastHoverPosition = point;
            _lastHoverOffset = offset;
            return;
        }

        // Pointer left the tooltip's word (or no tooltip): reset and restart
        _hoverTimer?.Stop();
        HideErrorTooltip();

        _lastHoverPosition = point;
        _lastHoverOffset = offset;

        if (offset >= 0)
        {
            // Check for error markers first
            var markers = _textMarkerService?.GetMarkersAtOffset(offset);
            if (markers != null && markers.Any())
            {
                _lastHoverWord = word;
                _hoverTimer?.Start();
                return;
            }

            // Otherwise check for word hover (for data tips). The timer is
            // restarted even when the word is unchanged so re-hovering the
            // same word re-shows its tooltip.
            if (!string.IsNullOrWhiteSpace(word))
            {
                _lastHoverWord = word;
                _hoverTimer?.Start();
            }
            else
            {
                _lastHoverWord = null;
            }
        }
        else
        {
            _lastHoverWord = null;
        }
    }

    private void OnTextAreaPointerExited(object? sender, PointerEventArgs e)
    {
        _hoverTimer?.Stop();
        _lastHoverWord = null;
        HideErrorTooltip();
    }

    private void OnHoverTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            // Check for error markers first
            if (_lastHoverOffset >= 0 && _textMarkerService != null)
            {
                var markers = _textMarkerService.GetMarkersAtOffset(_lastHoverOffset);
                var markerWithMessage = markers.FirstOrDefault(m => !string.IsNullOrEmpty(m.Message));
                if (markerWithMessage != null)
                {
                    ShowErrorTooltip(markerWithMessage.Message!, _lastHoverPosition);
                    return;
                }
            }

            // Otherwise show data tip for word hover
            if (!string.IsNullOrWhiteSpace(_lastHoverWord) && _textEditor?.TextArea?.TextView != null)
            {
                // Get screen position for the tooltip
                var textView = _textEditor.TextArea.TextView;
                var screenPoint = textView.PointToScreen(_lastHoverPosition);

                // Get line/column from hover offset for LSP hover requests
                int hoverLine = 0, hoverColumn = 0;
                if (_lastHoverOffset >= 0 && _lastHoverOffset <= _textEditor.Document.TextLength)
                {
                    var location = _textEditor.Document.GetLocation(_lastHoverOffset);
                    hoverLine = location.Line;
                    hoverColumn = location.Column;
                }

                DataTipRequested?.Invoke(this, new DataTipRequestEventArgs(
                    _lastHoverWord,
                    screenPoint.X,
                    screenPoint.Y + 20, // Offset below cursor
                    hoverLine,
                    hoverColumn
                ));
            }
        });
    }

    private int GetOffsetFromPoint(Point point)
    {
        if (_textEditor?.TextArea?.TextView == null) return -1;

        var textView = _textEditor.TextArea.TextView;
        var visualLine = textView.GetVisualLineFromVisualTop(point.Y + textView.ScrollOffset.Y);

        if (visualLine == null) return -1;

        var textLine = visualLine.GetTextLineByVisualYPosition(point.Y + textView.ScrollOffset.Y);
        if (textLine == null) return -1;

        var xPos = point.X + textView.ScrollOffset.X;

        // Get visual column from x position using the Point-based method
        var visualColumn = visualLine.GetVisualColumn(new Point(xPos, point.Y + textView.ScrollOffset.Y - visualLine.VisualTop));
        var docOffset = visualLine.FirstDocumentLine.Offset + visualColumn;

        if (docOffset < 0 || docOffset > _textEditor.Document.TextLength)
            return -1;

        return docOffset;
    }

    /// <summary>
    /// Roots a code-created popup in the editor's visual root (the top-level window),
    /// mirroring AvaloniaEdit's CompletionWindowBase. Without a logical parent a Popup
    /// cannot resolve its PlacementTarget-relative position and falls to the bottom of
    /// the window regardless of Placement/offsets.
    /// </summary>
    private void RootPopup(Avalonia.Controls.Primitives.Popup popup)
    {
        // A code-created Popup must live in the visual tree to resolve its
        // PlacementTarget; otherwise it falls to the bottom of the window regardless of
        // Placement/offsets. Adding it to this control's root panel roots it — a Popup
        // renders in its own host, not inline, so it does not affect layout.
        if (this.Content is Avalonia.Controls.Panel panel && !panel.Children.Contains(popup))
            panel.Children.Add(popup);
    }

    /// <summary>Removes a popup previously rooted by <see cref="RootPopup"/> (for
    /// per-use popups that are recreated each time, so they do not accumulate).</summary>
    private void UnrootPopup(Avalonia.Controls.Primitives.Popup popup)
    {
        if (this.Content is Avalonia.Controls.Panel panel)
            panel.Children.Remove(popup);
    }

    /// <summary>
    /// Ensures the shared tooltip popup exists and returns its Border child,
    /// whose content is swapped between error text and hover content.
    /// </summary>
    private Border EnsureTooltipPopup()
    {
        if (_errorTooltip == null)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#2D2D30")),
                BorderBrush = new SolidColorBrush(Color.Parse("#3F3F46")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3)
            };

            _errorTooltip = new Avalonia.Controls.Primitives.Popup
            {
                Child = border,
                // Anchor to the hover point within the TextView (viewport coords from
                // e.GetPosition(TextView)); AnchorAndGravity/TopLeft measures the offsets
                // (set in ShowErrorTooltip/ShowHoverTooltip) from the TextView's top-left.
                // The default PlacementMode.Bottom anchored at the TextArea's bottom edge,
                // dropping the tooltip to the bottom of the window.
                PlacementTarget = _textEditor.TextArea.TextView,
                Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity,
                PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
                PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight
            };

            RootPopup(_errorTooltip);
        }

        return (Border)_errorTooltip.Child!;
    }

    /// <summary>
    /// Shows an error tooltip at the specified position
    /// </summary>
    private void ShowErrorTooltip(string message, Point position)
    {
        if (_textEditor == null) return;

        var border = EnsureTooltipPopup();

        _errorTooltipText ??= new TextBlock
        {
            Padding = new Thickness(8, 4),
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxWidth = 400
        };

        _errorTooltipText.Text = message;
        _errorTooltipText.Foreground = new SolidColorBrush(Color.Parse("#F48771")); // Error color
        border.Child = _errorTooltipText;

        _tooltipWord = _lastHoverWord;
        _errorTooltip!.HorizontalOffset = position.X;
        _errorTooltip.VerticalOffset = position.Y + 20;
        _errorTooltip.IsOpen = true;
    }

    /// <summary>
    /// Shows a hover tooltip with LSP hover info at the current hover position.
    /// The (markdown) contents are rendered minimally: ``` fenced blocks become
    /// monospace code sections and **bold** becomes bold text — raw markers
    /// are never displayed.
    /// </summary>
    public void ShowHoverTooltip(string contents)
    {
        if (_textEditor == null || string.IsNullOrWhiteSpace(contents)) return;

        var border = EnsureTooltipPopup();
        border.Child = BuildHoverContent(contents);

        // Remember which word this tooltip belongs to so pointer movement
        // within the word keeps it open
        _tooltipWord = _lastHoverWord;

        _errorTooltip!.HorizontalOffset = _lastHoverPosition.X;
        _errorTooltip.VerticalOffset = _lastHoverPosition.Y + 20;
        _errorTooltip.IsOpen = true;
    }

    /// <summary>
    /// Builds the visual tree for hover contents from minimal markdown.
    /// </summary>
    private static Control BuildHoverContent(string contents)
    {
        var monospace = new FontFamily("Cascadia Code, Consolas, monospace");
        var textBrush = new SolidColorBrush(Color.Parse("#D4D4D4"));

        var panel = new StackPanel
        {
            Spacing = 4,
            MaxWidth = 420,
            Margin = new Thickness(8, 4)
        };

        foreach (var block in Utils.MarkdownLite.ParseBlocks(contents))
        {
            if (block.IsCode)
            {
                panel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1E1E1E")),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(6, 4),
                    Child = new TextBlock
                    {
                        Text = block.Text,
                        FontFamily = monospace,
                        FontSize = 12,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Foreground = textBrush
                    }
                });
            }
            else
            {
                var textBlock = new TextBlock
                {
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Foreground = textBrush
                };

                foreach (var segment in Utils.MarkdownLite.ParseInlines(block.Text))
                {
                    var run = new Avalonia.Controls.Documents.Run(segment.Text);
                    if (segment.IsBold)
                    {
                        run.FontWeight = FontWeight.Bold;
                    }
                    if (segment.IsCode)
                    {
                        run.FontFamily = monospace;
                    }
                    textBlock.Inlines!.Add(run);
                }

                panel.Children.Add(textBlock);
            }
        }

        return panel;
    }

    /// <summary>
    /// Hides the error tooltip
    /// </summary>
    private void HideErrorTooltip()
    {
        if (_errorTooltip != null)
        {
            _errorTooltip.IsOpen = false;
        }
        _tooltipWord = null;
    }

    /// <summary>
    /// Hides the current data tip (if any)
    /// </summary>
    public void HideDataTip()
    {
        _hoverTimer?.Stop();
        _lastHoverWord = null;
    }

    #endregion

    #region Code Completion

    /// <summary>
    /// Shows completion results for the active session. If the window is
    /// already open the items are updated IN PLACE (never Close()+recreate,
    /// which would flicker and reset selection). A new window is only created
    /// when the active session requested one — stale responses arriving after
    /// Escape/commit/caret-escape are dropped and can never reopen the popup.
    /// </summary>
    public void ShowCompletion(IEnumerable<CompletionData> completionItems)
    {
        if (_textEditor == null) return;

        var itemsList = completionItems.ToList();

        // Matching built-in statement snippets accompany word/invoked
        // sessions in BasicLang documents only. The SESSION'S recorded
        // trigger kind decides — never the arrival-time text: the user may
        // have typed a word during the LSP round trip of a '.' session, and
        // statement snippets are meaningless in a member-access list.
        var currentPrefix = GetCurrentWordPrefix() ?? "";
        var includeEditorSnippets =
            _completionSession.TriggerKind != CompletionSession.CompletionTriggerKind.MemberAccess
            && IsBasicLangDocument();
        var matchingSnippets = includeEditorSnippets && !string.IsNullOrEmpty(currentPrefix)
            ? SnippetProvider.FindByPrefix(currentPrefix).ToList()
            : new List<SnippetDefinition>();

        if (itemsList.Count == 0 && matchingSnippets.Count == 0)
        {
            // The LATEST session's response is empty: show nothing. With one
            // request per session, a window still open here belongs to an
            // OLDER session whose list is now wrong-context (e.g. a stale
            // pre-dot word list sitting at a member-access position) — close
            // it rather than leave it refiltering stale items.
            _completionWindow?.Close();
            _completionSession.End();
            return;
        }

        // Window already open for this session: update the list in place
        if (_completionWindow != null)
        {
            try
            {
                var list = _completionWindow.CompletionList;
                list.CompletionData.Clear();
                foreach (var snippet in matchingSnippets)
                {
                    list.CompletionData.Add(new SnippetCompletionData(snippet));
                }
                foreach (var item in itemsList)
                {
                    list.CompletionData.Add(item);
                }
                if (!string.IsNullOrEmpty(currentPrefix))
                {
                    list.SelectItem(currentPrefix);
                }
            }
            catch (Exception)
            {
                // Never crash the editor over completion UI updates
            }
            return;
        }

        // No window open: only the session that requested these results may
        // open one, and only when the caret movement since the trigger is
        // consistent with continued typing (same line, forward, identifier
        // chars only) — never at a position the user navigated to.
        if (!_completionSession.ShouldOpenWindow(_textEditor.CaretOffset, CaretLine, GetTextSinceSessionTrigger()))
        {
            _completionSession.End();
            return;
        }

        _completionWindow = new CompletionWindow(_textEditor.TextArea);

        // Lazy-docs hook: resolve the selected row in the background and repaint the
        // window's description tooltip when the reply lands. Subscribed once per window
        // (the in-place update path above reuses both window and subscription); it dies
        // with the window. NOT routed through _completionSession's pending-request gate —
        // that gate suppresses new completion REQUESTS, and holding it per selection move
        // would starve typing.
        var selectionWindow = _completionWindow;
        selectionWindow.CompletionList.SelectionChanged +=
            (_, _) => OnCompletionSelectionChanged(selectionWindow);

        // Calculate the start offset for text replacement
        // Find the start of the current word/identifier being typed
        var caretOffset = _textEditor.CaretOffset;
        var document = _textEditor.Document;
        var startOffset = caretOffset;

        // Move back to find the start of the identifier
        while (startOffset > 0)
        {
            var prevChar = document.GetCharAt(startOffset - 1);
            if (char.IsLetterOrDigit(prevChar) || prevChar == '_')
            {
                startOffset--;
            }
            else
            {
                break;
            }
        }

        // Set the start offset so the completion replaces the typed text
        _completionWindow.StartOffset = startOffset;

        var data = _completionWindow.CompletionList.CompletionData;

        // Add matching snippet completions first (they get a snippet icon)
        foreach (var snippet in matchingSnippets)
        {
            data.Add(new SnippetCompletionData(snippet));
        }

        foreach (var item in itemsList)
        {
            data.Add(item);
        }

        try
        {
            // Set minimum size to ensure visibility
            _completionWindow.MinWidth = 200;
            _completionWindow.MinHeight = 100;
            _completionWindow.Width = 400;
            _completionWindow.MaxHeight = 300;

            _completionWindow.Show();
            _completionSession.WindowOpened();

            // Defer selection to after the visual tree is built
            var wordToSelect = currentPrefix;
            var completionWindow = _completionWindow;
            var preselectItem = string.IsNullOrEmpty(wordToSelect)
                ? itemsList.FirstOrDefault(i => i.Preselect)
                : null;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (completionWindow == null || !completionWindow.IsVisible) return;

                // Use SelectItem to filter and select best match
                if (!string.IsNullOrEmpty(wordToSelect))
                {
                    completionWindow.CompletionList.SelectItem(wordToSelect);
                }
                else if (preselectItem != null)
                {
                    // Honor the server's preselect hint when nothing is typed
                    completionWindow.CompletionList.SelectedItem = preselectItem;
                }

                // Now try to access ListBox
                var listBox = completionWindow.CompletionList.ListBox;
                if (listBox != null)
                {
                    if (listBox.ItemCount > 0 && listBox.SelectedIndex < 0)
                    {
                        listBox.SelectedIndex = 0;
                    }
                }
                else
                {
                    // Try setting SelectedItem directly on CompletionList
                    var data = completionWindow.CompletionList.CompletionData;
                    if (data != null && data.Count > 0 && completionWindow.CompletionList.SelectedItem == null)
                    {
                        completionWindow.CompletionList.SelectedItem = data[0];
                    }
                }
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception)
        {
            // Silently ignore completion window errors
        }
        var openedWindow = _completionWindow;
        openedWindow.Closed += (s, e) =>
        {
            // Ownership guard: only clean up after the window THIS session
            // opened. If the Closed event is dispatched late — after a
            // typed-char commit already closed this window and a '.' began a
            // NEW member session — it must not null a newer window or kill
            // the newer (Requested) session.
            if (_completionWindow == openedWindow)
            {
                _completionWindow = null;
                // A resolve reply for a list nobody can see must never be applied. Inside
                // the ownership guard on purpose: a LATE Closed event from a replaced
                // window must not cancel the newer window's in-flight resolve.
                _completionSelectionResolver.Cancel();
            }
            if (_completionSession.State == CompletionSession.SessionState.Open)
            {
                // Escape/commit/caret-escape all end the displayed session; a
                // late response must never reopen the popup.
                _completionSession.End();
            }
        };
    }

    /// <summary>
    /// Fires the lazy completionItem/resolve for the newly selected completion row,
    /// fire-and-forget so selection movement and typing are never blocked.
    /// _languageService is the document's ALREADY-ROUTED server (SetLanguageService hands
    /// this control the registry's GetFor(filePath) result — BasicLang for .bas, clangd for
    /// .cpp), and ResolveCompletionAsync gates itself off for servers that never advertised
    /// resolveProvider, so the C++ path today short-circuits for free (S0.3). Stale replies
    /// are dropped by <see cref="CompletionSelectionResolver"/>; snippet rows and other
    /// non-CompletionData items pass through as null, which cancels any in-flight resolve.
    /// </summary>
    private void OnCompletionSelectionChanged(CompletionWindow window)
    {
        if (window != _completionWindow) return;

        var selected = window.CompletionList.SelectedItem as CompletionData;
        var languageService = _languageService;
        _ = _completionSelectionResolver.OnSelectionChanged(
            selected,
            languageService == null ? null : languageService.ResolveCompletionAsync,
            data => Dispatcher.UIThread.Post(() => RefreshCompletionTooltip(window, data)));
    }

    /// <summary>
    /// Makes a LATE description update visible on the CURRENTLY-selected completion row.
    ///
    /// Why a refire, verified against the AvaloniaEdit 11.3.0 source (the package this
    /// project references — not vendored): CompletionWindow.CompletionList_SelectionChanged
    /// reads ICompletionData.Description exactly ONCE per selection change into its PRIVATE
    /// tooltip popup (_toolTipContent.Content = item?.Description) and closes that popup when
    /// Description is null. Nothing observes later Description changes, so an enriched
    /// description arriving after selection would stay invisible — and for a row whose
    /// description started null the tooltip would stay closed. Re-raising the routed
    /// SelectionChanged event on the CompletionList (the same SelectingItemsControl event its
    /// CompletionList.SelectionChanged accessor maps onto) makes the window's own handler
    /// re-read Description, re-set the tooltip content and re-open it if needed — public API
    /// only, and the handler ignores the event args, re-reading SelectedItem itself.
    ///
    /// The refire also re-enters OnCompletionSelectionChanged for the same row; the
    /// resolver's same-selection no-op breaks that loop (pinned by
    /// SelectionResolve_ReselectingTheSameRow_DoesNotReResolve).
    ///
    /// SMOKE-VERIFIED, NOT HEADLESS-VERIFIED: the suite cannot open a CompletionWindow, so
    /// this repaint is proven by Task 14's user smoke (step 6), not by a unit test.
    /// </summary>
    private void RefreshCompletionTooltip(CompletionWindow window, CompletionData data)
    {
        if (window != _completionWindow) return;
        if (!ReferenceEquals(window.CompletionList.SelectedItem, data)) return;

        try
        {
            // Added/removed lists deliberately empty: every known handler (the window's
            // tooltip handler and OnCompletionSelectionChanged) ignores the args and
            // re-reads SelectedItem itself.
            window.CompletionList.RaiseEvent(new SelectionChangedEventArgs(
                Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent,
                Array.Empty<object>(),
                Array.Empty<object>()));
        }
        catch
        {
            // The tooltip repaint is cosmetic — never let it take down the editor.
        }
    }

    /// <summary>
    /// Starts a new completion session and fires its single LSP request at
    /// the current caret position (Ctrl+Space / programmatic — see the
    /// trigger-kind overload for '.' and word triggers).
    /// </summary>
    public void TriggerCompletion()
    {
        TriggerCompletion(CompletionSession.CompletionTriggerKind.Invoked);
    }

    /// <summary>
    /// Starts a new completion session of the given kind and fires its single
    /// LSP request at the current caret position. The kind is recorded on the
    /// session so the response is composed for the context that REQUESTED it
    /// (member-access lists never get statement snippets prepended, even when
    /// the user typed a word during the round trip).
    /// </summary>
    private void TriggerCompletion(CompletionSession.CompletionTriggerKind triggerKind)
    {
        System.Diagnostics.Debug.WriteLine($"[Editor] TriggerCompletion called at line {CaretLine}, col {CaretColumn}");
        if (_textEditor == null) return;

        // intellisense.autoComplete gates AUTO triggers (word / member-access). Explicit Invoked
        // (Ctrl+Space) is never gated. Read at use so the toggle takes effect live.
        if (triggerKind != CompletionSession.CompletionTriggerKind.Invoked
            && !IsAutoCompleteEnabled(_settingsService))
        {
            return;
        }

        CancelCompletionDebounce();
        _completionSession.Begin(_textEditor.CaretOffset, CaretLine, triggerKind);

        var args = new CompletionRequestEventArgs(
            CaretLine,
            CaretColumn,
            CaretOffset);

        CompletionRequested?.Invoke(this, args);
    }

    /// <summary>
    /// Returns true if a completion window is currently shown
    /// </summary>
    public bool IsCompletionWindowOpen => _completionWindow != null;

    /// <summary>
    /// True when the current document should get BasicLang completion UI
    /// (statement snippets etc.). Editors without a file path (new/unsaved)
    /// count as BasicLang, matching the highlighting default.
    /// </summary>
    private bool IsBasicLangDocument()
    {
        return string.IsNullOrEmpty(_documentFilePath)
               || Core.Utilities.BasicLangFileTypes.IsBasicLangSourceFile(_documentFilePath);
    }

    /// <summary>
    /// The identifier word a typed-character commit ('.'/'(') would insert
    /// for the currently selected completion item, or null when the item has
    /// no identifier-like word (then a typed char must not commit at all).
    /// </summary>
    private string? GetSelectedCompletionCommitWord()
    {
        var selected = _completionWindow?.CompletionList?.SelectedItem;
        return selected switch
        {
            CompletionData data => CompletionCommitRules.GetCommitWord(data.Label, data.Text),
            SnippetCompletionData snippet => CompletionCommitRules.GetCommitWord(snippet.Text, null),
            _ => null
        };
    }

    /// <summary>
    /// Word-only commit for typed commit characters: replaces the completion
    /// window's segment with the given identifier and closes the window. The
    /// snippet body / full InsertText is deliberately NOT used — expanding a
    /// block snippet from a typed '(' or '.' corrupts the line; full snippet
    /// commit stays reserved for Enter/Tab.
    /// </summary>
    private void CommitCompletionWord(string word)
    {
        var window = _completionWindow;
        if (window == null || _textEditor?.Document == null) return;

        try
        {
            var document = _textEditor.Document;
            var start = Math.Clamp(window.StartOffset, 0, document.TextLength);
            var end = Math.Clamp(window.EndOffset, start, document.TextLength);

            document.Replace(start, end - start, word);
            _textEditor.CaretOffset = start + word.Length;
        }
        catch (Exception)
        {
            // Never corrupt typing over completion UI bookkeeping
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Tries to expand a snippet at the current caret position.
    /// Looks at the word immediately before the caret and checks if it matches
    /// a snippet prefix exactly. If so, replaces the prefix with an AvaloniaEdit
    /// Snippet that supports Tab/Shift+Tab cycling between placeholder positions.
    /// </summary>
    private bool TryExpandSnippet()
    {
        if (_textEditor?.Document == null) return false;

        var prefix = GetCurrentWordPrefix();
        if (string.IsNullOrEmpty(prefix)) return false;

        var snippetDef = SnippetProvider.FindExactMatch(prefix);
        if (snippetDef == null) return false;

        var document = _textEditor.Document;
        var caretOffset = _textEditor.CaretOffset;
        var prefixStart = caretOffset - prefix.Length;

        // Remove the typed prefix text
        document.Remove(prefixStart, prefix.Length);
        _textEditor.CaretOffset = prefixStart;

        // Build and insert the AvaloniaEdit Snippet with interactive tab-stops.
        // Tab/Shift+Tab cycles between placeholders; Escape/Enter exits snippet
        // mode. Continuation-line indentation is applied by AvaloniaEdit's
        // InsertionContext on insert, so the snippet itself carries none.
        var snippet = snippetDef.BuildSnippet();
        snippet.Insert(_textEditor.TextArea);

        return true;
    }

    #endregion

    #region Signature Help

    private Avalonia.Controls.Primitives.Popup? _signatureHelpPopup;
    private StackPanel? _signatureHelpPanel;
    private TextBlock? _signatureLabel;
    private TextBlock? _overloadCounterLabel;
    private TextBlock? _parameterLabel;
    private TextBlock? _signatureDocLabel;
    private int _signatureHelpActiveParam;
    private SignatureHelpDisplayData? _signatureHelpData;
    private int _signatureHelpActiveSignature;
    private int _signatureHelpCaretLine;

    /// <summary>
    /// Triggers signature help request at the current caret position
    /// </summary>
    public void TriggerSignatureHelp()
    {
        if (_textEditor == null) return;

        // intellisense.signatureHelp gates the ( / , trigger (and the caret-move re-trigger). Read
        // at use so the toggle is live.
        if (!IsSignatureHelpEnabled(_settingsService)) return;

        SignatureHelpRequested?.Invoke(this, new SignatureHelpRequestEventArgs(CaretLine, CaretColumn));
    }

    /// <summary>
    /// Shows signature help with full overload/parameter data: the active
    /// parameter is bolded inline in the signature, an "n of N" counter with
    /// Up/Down cycling appears for multiple overloads.
    /// </summary>
    public void ShowSignatureHelp(SignatureHelpDisplayData data)
    {
        if (_textEditor == null || data == null || data.Signatures.Count == 0) return;

        _signatureHelpData = data;
        _signatureHelpActiveSignature = Math.Clamp(data.ActiveSignature, 0, data.Signatures.Count - 1);
        _signatureHelpActiveParam = data.ActiveParameter;
        _signatureHelpCaretLine = CaretLine;

        RenderSignatureHelp();
        OpenSignatureHelpPopup();
    }

    /// <summary>
    /// Legacy single-signature entry point (kept for compatibility).
    /// </summary>
    public void ShowSignatureHelp(string signature, string? activeParameterName, string? documentation, int activeParameter, int signatureCount)
    {
        var data = new SignatureHelpDisplayData
        {
            ActiveSignature = 0,
            ActiveParameter = activeParameter
        };
        var info = new SignatureDisplayInfo { Label = signature, Documentation = documentation };
        if (!string.IsNullOrEmpty(activeParameterName))
        {
            for (var i = 0; i < activeParameter; i++)
            {
                info.ParameterLabels.Add("");
                info.ParameterDocumentation.Add(null);
            }
            info.ParameterLabels.Add(activeParameterName!);
            info.ParameterDocumentation.Add(null);
        }
        data.Signatures.Add(info);
        ShowSignatureHelp(data);
    }

    /// <summary>
    /// Renders the currently selected overload into the popup content.
    /// </summary>
    private void RenderSignatureHelp()
    {
        EnsureSignatureHelpPopup();

        var data = _signatureHelpData;
        if (data == null || data.Signatures.Count == 0) return;

        var sig = data.Signatures[Math.Clamp(_signatureHelpActiveSignature, 0, data.Signatures.Count - 1)];
        var activeParam = _signatureHelpActiveParam;

        // Overload counter with cycling hint ("1 of 3")
        if (_overloadCounterLabel != null)
        {
            var showCounter = data.Signatures.Count > 1;
            _overloadCounterLabel.IsVisible = showCounter;
            _overloadCounterLabel.Text = showCounter
                ? $"{_signatureHelpActiveSignature + 1} of {data.Signatures.Count} ▲▼"
                : "";
        }

        // Signature label with the ACTIVE PARAMETER bolded inline
        if (_signatureLabel != null)
        {
            _signatureLabel.Inlines?.Clear();
            var range = SignatureHelpFormatter.GetActiveParameterRange(sig.Label, sig.ParameterLabels, activeParam);
            if (range is { } r && _signatureLabel.Inlines != null)
            {
                if (r.Start > 0)
                {
                    _signatureLabel.Inlines.Add(new Avalonia.Controls.Documents.Run(sig.Label.Substring(0, r.Start)));
                }
                _signatureLabel.Inlines.Add(new Avalonia.Controls.Documents.Run(sig.Label.Substring(r.Start, r.Length))
                {
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(86, 156, 214))
                });
                var afterStart = r.Start + r.Length;
                if (afterStart < sig.Label.Length)
                {
                    _signatureLabel.Inlines.Add(new Avalonia.Controls.Documents.Run(sig.Label.Substring(afterStart)));
                }
            }
            else
            {
                _signatureLabel.Text = sig.Label;
            }
        }

        // Parameter doc line (falls back to signature documentation)
        var activeParamName = activeParam >= 0 && activeParam < sig.ParameterLabels.Count
            ? sig.ParameterLabels[activeParam]
            : null;
        var activeParamDoc = activeParam >= 0 && activeParam < sig.ParameterDocumentation.Count
            ? sig.ParameterDocumentation[activeParam]
            : null;

        if (_parameterLabel != null)
        {
            _parameterLabel.Text = !string.IsNullOrEmpty(activeParamName)
                ? $"Parameter: {activeParamName}"
                : "";
            _parameterLabel.IsVisible = !string.IsNullOrEmpty(activeParamName);
        }

        if (_signatureDocLabel != null)
        {
            var doc = activeParamDoc ?? sig.Documentation;
            _signatureDocLabel.Text = doc ?? "";
            _signatureDocLabel.IsVisible = !string.IsNullOrEmpty(doc);
        }
    }

    private void OpenSignatureHelpPopup()
    {
        if (_signatureHelpPopup == null || _textEditor == null) return;

        // Anchor to the caret's visual position, matching AvaloniaEdit's
        // CompletionWindow. CalculateCaretRectangle returns document coordinates, so
        // subtract the TextView scroll offset to get the viewport point the popup
        // (anchored to the TextView's top-left) is offset from. Bottom = line bottom,
        // so the popup sits just under the current line.
        var textView = _textEditor.TextArea.TextView;
        var caretRect = _textEditor.TextArea.Caret.CalculateCaretRectangle();
        var caretPos = new Point(caretRect.X, caretRect.Bottom) - textView.ScrollOffset;

        _signatureHelpPopup.HorizontalOffset = caretPos.X;
        _signatureHelpPopup.VerticalOffset = caretPos.Y;

        _signatureHelpPopup.IsOpen = true;
    }

    /// <summary>
    /// Dismisses the signature help popup
    /// </summary>
    public void DismissSignatureHelp()
    {
        if (_signatureHelpPopup != null)
            _signatureHelpPopup.IsOpen = false;
        _signatureHelpData = null;
    }

    /// <summary>
    /// Keeps signature help in sync with caret movement while the popup is
    /// open: leaving the line dismisses it; moving within the line re-queries
    /// the server so the active parameter updates (not only on '('/',').
    /// </summary>
    private void OnCaretPositionChangedForSignatureHelp(object? sender, EventArgs e)
    {
        if (_signatureHelpPopup?.IsOpen != true || _textEditor == null) return;

        if (CaretLine != _signatureHelpCaretLine)
        {
            DismissSignatureHelp();
            return;
        }

        // Same line: recompute the active parameter server-side. An empty
        // result (caret left the argument list) dismisses via the handler.
        TriggerSignatureHelp();
    }

    private void EnsureSignatureHelpPopup()
    {
        if (_signatureHelpPopup != null) return;

        _overloadCounterLabel = new TextBlock
        {
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(140, 140, 140)),
            IsVisible = false
        };

        _signatureLabel = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = 12,
            Foreground = Brushes.White,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxWidth = 500
        };

        _parameterLabel = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(86, 156, 214)),
            Margin = new Thickness(0, 2, 0, 0)
        };

        _signatureDocLabel = new TextBlock
        {
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 180, 180)),
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxWidth = 500,
            Margin = new Thickness(0, 4, 0, 0),
            IsVisible = false
        };

        _signatureHelpPanel = new StackPanel
        {
            Background = new SolidColorBrush(Color.FromRgb(37, 37, 38)),
            Children = { _overloadCounterLabel, _signatureLabel, _parameterLabel, _signatureDocLabel },
            Margin = new Thickness(8, 4, 8, 4)
        };

        var border = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(69, 69, 69)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Child = _signatureHelpPanel
        };

        _signatureHelpPopup = new Avalonia.Controls.Primitives.Popup
        {
            // Anchor to the caret's visual position within the TextView, matching how
            // AvaloniaEdit's own CompletionWindow positions itself (offsets set in
            // OpenSignatureHelpPopup). The default PlacementMode.Bottom instead anchored
            // at the BOTTOM of the full-height TextArea and then added the caret offset,
            // dropping the popup to the bottom of the window.
            PlacementTarget = _textEditor.TextArea.TextView,
            Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
            Child = border,
            IsLightDismissEnabled = true
        };

        RootPopup(_signatureHelpPopup);
    }

    #endregion

    #region Document Highlight

    private List<TextMarkers.TextMarker>? _highlightMarkers;

    /// <summary>
    /// Shows document highlights (matching symbol occurrences)
    /// </summary>
    public void ShowDocumentHighlights(IEnumerable<(int startLine, int startCol, int endLine, int endCol, bool isWrite)> highlights)
    {
        ClearDocumentHighlights();
        if (_textMarkerService == null || _textEditor == null) return;

        _highlightMarkers = new List<TextMarkers.TextMarker>();

        foreach (var (startLine, startCol, endLine, endCol, isWrite) in highlights)
        {
            try
            {
                var line = _textEditor.Document.GetLineByNumber(
                    Math.Clamp(startLine, 1, _textEditor.Document.LineCount));
                var startOffset = line.Offset + Math.Min(startCol - 1, line.Length);

                var eLine = _textEditor.Document.GetLineByNumber(
                    Math.Clamp(endLine, 1, _textEditor.Document.LineCount));
                var endOffset = eLine.Offset + Math.Min(endCol - 1, eLine.Length);

                var length = Math.Max(1, endOffset - startOffset);

                var color = isWrite
                    ? Color.FromArgb(60, 255, 200, 100)  // Write: yellowish
                    : Color.FromArgb(40, 87, 166, 230);   // Read: bluish

                var marker = _textMarkerService.Create(startOffset, length, TextMarkers.TextMarkerType.Highlight);
                marker.BackgroundColor = color;
                _highlightMarkers.Add(marker);
            }
            catch { }
        }

        _textEditor.TextArea.TextView.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Selection);
    }

    /// <summary>
    /// Clears document highlight markers
    /// </summary>
    public void ClearDocumentHighlights()
    {
        if (_highlightMarkers != null && _textMarkerService != null)
        {
            foreach (var marker in _highlightMarkers)
            {
                _textMarkerService.Remove(marker);
            }
            _highlightMarkers.Clear();
        }
    }

    #endregion

    #region Inlay Hints

    private TextMarkers.InlayHintRenderer? _inlayHintRenderer;

    /// <summary>
    /// Shows inlay hints in the editor
    /// </summary>
    public void ShowInlayHints(IEnumerable<TextMarkers.InlayHintItem> hints)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        if (_inlayHintRenderer == null)
        {
            _inlayHintRenderer = new TextMarkers.InlayHintRenderer(_textEditor);
            _textEditor.TextArea.TextView.BackgroundRenderers.Add(_inlayHintRenderer);
        }

        _inlayHintRenderer.SetHints(hints);
    }

    /// <summary>
    /// Clears all inlay hints
    /// </summary>
    public void ClearInlayHints()
    {
        _inlayHintRenderer?.Clear();
    }

    #endregion

    #region Execution Line Highlight

    private TextMarkers.ExecutionLineRenderer? _executionLineRenderer;

    #endregion

    #region Inline Debug Values

    private TextMarkers.InlineDebugValueRenderer? _inlineDebugValueRenderer;

    /// <summary>
    /// Shows inline debug variable values next to code lines during debugging.
    /// </summary>
    public void ShowInlineDebugValues(IEnumerable<TextMarkers.InlineDebugValue> values)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        if (_inlineDebugValueRenderer == null)
        {
            _inlineDebugValueRenderer = new TextMarkers.InlineDebugValueRenderer(_textEditor);
            _textEditor.TextArea.TextView.BackgroundRenderers.Add(_inlineDebugValueRenderer);
        }

        _inlineDebugValueRenderer.SetValues(values);
    }

    /// <summary>
    /// Clears all inline debug values.
    /// </summary>
    public void ClearInlineDebugValues()
    {
        _inlineDebugValueRenderer?.Clear();
    }

    #endregion

    #region Inline Blame Annotations

    private TextMarkers.InlineBlameRenderer? _inlineBlameRenderer;

    /// <summary>
    /// Shows an inline git blame annotation after the end of the specified line.
    /// </summary>
    public void ShowInlineBlame(int lineNumber, string annotationText)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        if (_inlineBlameRenderer == null)
        {
            _inlineBlameRenderer = new TextMarkers.InlineBlameRenderer(_textEditor);
            _textEditor.TextArea.TextView.BackgroundRenderers.Add(_inlineBlameRenderer);
        }

        _inlineBlameRenderer.SetAnnotation(lineNumber, annotationText);
    }

    /// <summary>
    /// Clears the inline blame annotation.
    /// </summary>
    public void ClearInlineBlame()
    {
        _inlineBlameRenderer?.Clear();
    }

    #endregion

    #region Code Lens

    private CodeLensManager? _codeLensManager;
    private CodeLensElementGenerator? _codeLensElementGenerator;

    /// <summary>
    /// Fired when a code lens item is clicked.
    /// </summary>
    public event EventHandler<TextMarkers.CodeLensClickedEventArgs>? CodeLensClicked;

    /// <summary>
    /// Ensures the CodeLensManager and CodeLensElementGenerator are initialised and
    /// registered with the text view.  Called lazily on first use.
    /// </summary>
    private void EnsureCodeLensInitialized()
    {
        if (_codeLensManager != null) return;
        if (_textEditor?.TextArea?.TextView == null) return;

        _codeLensManager = new CodeLensManager();
        _codeLensElementGenerator = new CodeLensElementGenerator(_textEditor, _codeLensManager);
        _codeLensElementGenerator.CodeLensClicked += (s, e) => CodeLensClicked?.Invoke(this, e);
        _textEditor.TextArea.TextView.ElementGenerators.Add(_codeLensElementGenerator);
    }

    /// <summary>
    /// Shows code lens annotations above function/class lines.
    /// </summary>
    public void ShowCodeLenses(IEnumerable<TextMarkers.CodeLensItem> lenses)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        EnsureCodeLensInitialized();
        _codeLensManager!.SetCodeLens(lenses);
    }

    /// <summary>
    /// Clears all code lens annotations.
    /// </summary>
    public void ClearCodeLenses()
    {
        _codeLensManager?.ClearCodeLens();
    }

    #endregion

    #region Inline Color Picker

    /// <summary>
    /// Handles a click on an inline color swatch: opens the color picker popup
    /// positioned near the swatch and pre-loaded with the current color values.
    /// </summary>
    private void OnColorSwatchClicked(object? sender, ColorSwatchClickedEventArgs e)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        // Create or reuse the picker control
        _colorPickerControl = new ColorPickerPopup(e.R, e.G, e.B, e.A);
        _colorPickerControl.Line = e.Line;
        _colorPickerControl.ColorTextStartOffset = e.ColorTextStartOffset;
        _colorPickerControl.ColorTextEndOffset = e.ColorTextEndOffset;
        _colorPickerControl.Kind = e.Kind;
        _colorPickerControl.ColorPicked += OnColorPicked;
        _colorPickerControl.Cancelled += OnColorPickerCancelled;

        // Create the popup. Anchor to the swatch within the TextView and root it in
        // the visual tree (RootPopup) — an unrooted Popup can't resolve its
        // PlacementTarget and falls to the bottom of the window.
        _colorPickerPopup = new Avalonia.Controls.Primitives.Popup
        {
            PlacementTarget = _textEditor.TextArea.TextView,
            Placement = Avalonia.Controls.PlacementMode.AnchorAndGravity,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
            Child = _colorPickerControl,
            IsLightDismissEnabled = true
        };

        // Position below the swatch (SwatchBounds is in TextView viewport coords).
        _colorPickerPopup.HorizontalOffset = e.SwatchBounds.X;
        _colorPickerPopup.VerticalOffset = e.SwatchBounds.Bottom + 4;

        RootPopup(_colorPickerPopup);
        var pickerPopup = _colorPickerPopup;

        // Close any previously open popup
        _colorPickerPopup.Closed += (_, _) =>
        {
            if (_colorPickerControl != null)
            {
                _colorPickerControl.ColorPicked -= OnColorPicked;
                _colorPickerControl.Cancelled -= OnColorPickerCancelled;
            }
            _colorPickerControl = null;
            UnrootPopup(pickerPopup);   // this popup is recreated per click
        };

        _colorPickerPopup.IsOpen = true;
    }

    /// <summary>
    /// Handles the user confirming a new color in the picker: replaces the color
    /// values in the document text.
    /// </summary>
    private void OnColorPicked(object? sender, ColorPickedEventArgs e)
    {
        if (_textEditor?.Document == null) return;

        try
        {
            var document = _textEditor.Document;
            int startOffset = e.ColorTextStartOffset;
            int endOffset = e.ColorTextEndOffset;

            // Validate offsets
            if (startOffset < 0 || endOffset > document.TextLength || startOffset >= endOffset)
                return;

            var oldText = document.GetText(startOffset, endOffset - startOffset);

            // The rewrite rules live in the pure ColorTextRewriter, dispatched on
            // the match kind that rode along from the swatch click.
            var newText = ColorTextRewriter.Rewrite(
                e.Kind, oldText, (byte)e.R, (byte)e.G, (byte)e.B, (byte)e.A);

            document.Replace(startOffset, endOffset - startOffset, newText);

            // Invalidate the renderer so swatches redraw
            _textEditor.TextArea.TextView.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Selection);
        }
        catch
        {
            // Silently handle replacement errors
        }

        // Close the popup
        if (_colorPickerPopup != null)
            _colorPickerPopup.IsOpen = false;
    }

    /// <summary>
    /// Handles the user cancelling the color picker.
    /// </summary>
    private void OnColorPickerCancelled(object? sender, EventArgs e)
    {
        if (_colorPickerPopup != null)
            _colorPickerPopup.IsOpen = false;
    }

    /// <summary>
    /// Gets or sets whether inline color swatches are displayed.
    /// </summary>
    public bool InlineColorSwatchesEnabled
    {
        get => _inlineColorRenderer?.IsEnabled ?? true;
        set
        {
            if (_inlineColorRenderer != null)
                _inlineColorRenderer.IsEnabled = value;
        }
    }

    #endregion

    #region Document Links

    /// <summary>
    /// Store document links returned by the LSP server.
    /// Links are rendered as underlined text and can be Ctrl+Clicked to navigate.
    /// </summary>
    public void ShowDocumentLinks(IReadOnlyList<DocumentLinkInfo> links)
    {
        _documentLinks = links;
    }

    /// <summary>
    /// Clear stored document links.
    /// </summary>
    public void ClearDocumentLinks()
    {
        _documentLinks = null;
    }

    /// <summary>
    /// Find a document link at the given 1-based line and column.
    /// </summary>
    private DocumentLinkInfo? GetDocumentLinkAt(int line, int column)
    {
        if (_documentLinks == null) return null;

        foreach (var link in _documentLinks)
        {
            if (line < link.StartLine || line > link.EndLine) continue;
            if (line == link.StartLine && column < link.StartColumn) continue;
            if (line == link.EndLine && column > link.EndColumn) continue;
            return link;
        }
        return null;
    }

    #endregion

    #region Semantic Token Highlighting

    private Highlighting.SemanticTokenHighlighter? _semanticTokenHighlighter;
    private System.Timers.Timer? _semanticTokenTimer;
    private CancellationTokenSource? _semanticTokenCts;

    /// <summary>
    /// Event raised when semantic tokens need to be refreshed (after debounce).
    /// The ViewModel/View should subscribe to this and call the LSP server.
    /// </summary>
    public event EventHandler? SemanticTokensRefreshNeeded;

    /// <summary>
    /// Updates the semantic token highlighting from LSP-provided encoded data.
    /// Must be called on the UI thread.
    /// </summary>
    /// <param name="encodedData">Raw LSP semantic token data: [deltaLine, deltaStartChar, length, tokenType, tokenModifiers] * N</param>
    public void UpdateSemanticTokens(int[] encodedData)
    {
        if (_textEditor?.TextArea?.TextView == null) return;

        if (_semanticTokenHighlighter == null)
        {
            _semanticTokenHighlighter = new Highlighting.SemanticTokenHighlighter();
            // Insert at position 0 so that lexer-based highlighting runs after and can be overridden
            // Actually, we want semantic tokens to override lexer, so add at end (last transformer wins)
            _textEditor.TextArea.TextView.LineTransformers.Add(_semanticTokenHighlighter);
        }

        _semanticTokenHighlighter.Update(encodedData, _textEditor.Document.LineCount);
        _textEditor.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Clears all semantic token highlighting.
    /// </summary>
    public void ClearSemanticTokens()
    {
        _semanticTokenHighlighter?.Clear();
        _textEditor?.TextArea?.TextView?.Redraw();
    }

    /// <summary>
    /// Starts the debounced semantic token refresh timer.
    /// Called internally when the document text changes.
    /// </summary>
    private void RequestSemanticTokenRefresh()
    {
        // Cancel any pending request
        _semanticTokenCts?.Cancel();
        _semanticTokenCts = new CancellationTokenSource();

        if (_semanticTokenTimer == null)
        {
            _semanticTokenTimer = new System.Timers.Timer(500);
            _semanticTokenTimer.AutoReset = false;
            _semanticTokenTimer.Elapsed += (s, e) =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    SemanticTokensRefreshNeeded?.Invoke(this, EventArgs.Empty);
                });
            };
        }

        _semanticTokenTimer.Stop();
        _semanticTokenTimer.Start();
    }

    #endregion

    #region Diagnostics / Error Markers

    /// <summary>
    /// Updates the diagnostic markers in the editor
    /// </summary>
    public void UpdateDiagnostics(IEnumerable<DiagnosticItem> diagnostics)
    {
        if (_textMarkerService == null || _textEditor == null) return;

        // Materialize the enumerable so we can iterate twice (squiggles + gutter icons)
        var diagnosticList = diagnostics as IList<DiagnosticItem> ?? diagnostics.ToList();

        // Clear existing markers
        _textMarkerService.Clear();

        foreach (var diagnostic in diagnosticList)
        {
            try
            {
                // Convert line/column to offset
                var line = _textEditor.Document.GetLineByNumber(
                    Math.Min(diagnostic.Line, _textEditor.Document.LineCount));
                var startOffset = line.Offset + Math.Min(diagnostic.Column - 1, line.Length);

                // Calculate length - use end position if available, otherwise highlight to end of line
                int length;
                if (diagnostic.EndLine > 0 && diagnostic.EndColumn > 0)
                {
                    var endLine = _textEditor.Document.GetLineByNumber(
                        Math.Min(diagnostic.EndLine, _textEditor.Document.LineCount));
                    var endOffset = endLine.Offset + Math.Min(diagnostic.EndColumn - 1, endLine.Length);
                    length = Math.Max(1, endOffset - startOffset);
                }
                else
                {
                    // Default to highlighting the word at this position or rest of line
                    length = Math.Min(10, line.EndOffset - startOffset);
                    if (length < 1) length = 1;
                }

                var markerType = diagnostic.Severity switch
                {
                    DiagnosticSeverity.Error => TextMarkerType.Error,
                    DiagnosticSeverity.Warning => TextMarkerType.Warning,
                    DiagnosticSeverity.Info => TextMarkerType.Info,
                    _ => TextMarkerType.Hint
                };

                _textMarkerService.Create(startOffset, length, markerType, diagnostic.Message);
            }
            catch
            {
                // Ignore invalid diagnostics
            }
        }

        // Update diagnostic gutter margin icons
        _diagnosticMargin?.UpdateDiagnostics(diagnosticList);

        _textEditor.TextArea.TextView.Redraw();
    }

    #endregion

    #region Auto-Close Brackets & Line Insert

    private void OnTextAreaTextEntered(object? sender, TextInputEventArgs e)
    {
        if (_textEditor?.Document == null || string.IsNullOrEmpty(e.Text) || e.Text.Length != 1) return;

        var typed = e.Text[0];
        var isCpp = Core.Utilities.LanguageFileTypes.IsCppSourceFile(_documentFilePath);

        // C-style: typing '}' on an otherwise-blank line snaps it back one indent level so it
        // aligns under its opener. Runs regardless of the auto-close setting; '}' is never an
        // auto-close opener so there is nothing further to do for it below.
        if (isCpp && typed == '}')
            DedentClosingBrace();

        if (!_autoCloseBrackets) return;
        if (!AutoClosePairs.TryGetValue(typed, out var closing)) return;

        // C++ uses ' for character literals ('a'), not string quoting — auto-closing it fights
        // normal typing, so skip it for C/C++ files.
        if (isCpp && typed == '\'') return;

        var offset = _textEditor.CaretOffset;

        // For quotes, don't auto-close if inside a string or comment
        if (typed == '"' || typed == '\'')
        {
            if (IsCaretInsideStringOrComment(offset - 1)) return;
            // Don't auto-close single quote if it looks like an apostrophe in text
            if (typed == '\'' && offset > 1)
            {
                var prevChar = _textEditor.Document.GetCharAt(offset - 2);
                if (char.IsLetterOrDigit(prevChar)) return; // e.g., "don't"
            }
        }

        // Don't auto-close if the next character is a letter/digit (likely editing mid-word)
        if (offset < _textEditor.Document.TextLength)
        {
            var nextChar = _textEditor.Document.GetCharAt(offset);
            if (char.IsLetterOrDigit(nextChar)) return;
        }

        // Insert closing character
        _textEditor.Document.Insert(offset, closing.ToString());
        // Keep caret between the pair
        _textEditor.CaretOffset = offset;
    }

    /// <summary>
    /// C-style helper: when the caret's line contains nothing but a single '}' (leading
    /// whitespace + the brace the user just typed), re-indent that line one level shallower
    /// so the closer lines up under its block opener.
    /// </summary>
    private void DedentClosingBrace()
    {
        if (_textEditor?.Document == null) return;

        var doc = _textEditor.Document;
        var line = doc.GetLineByOffset(_textEditor.CaretOffset);
        var lineText = doc.GetText(line.Offset, line.Length);
        if (lineText.Trim() != "}") return; // other code on the line — leave it alone

        var currentIndent = Completion.CStyleIndentation.GetLineIndent(lineText);
        var newIndent = Completion.CStyleIndentation.GetDedentedIndent(
            currentIndent, _textEditor.Options.IndentationSize, !_textEditor.Options.ConvertTabsToSpaces);

        if (newIndent == currentIndent) return;
        doc.Replace(line.Offset, currentIndent.Length, newIndent,
            AvaloniaEdit.Document.OffsetChangeMappingType.RemoveAndInsert);
    }

    private bool IsCaretInsideStringOrComment(int offset)
    {
        if (_textEditor?.Document == null || offset < 0) return false;

        var doc = _textEditor.Document;
        var line = doc.GetLineByOffset(Math.Min(offset, doc.TextLength));
        var lineText = doc.GetText(line.Offset, Math.Min(offset - line.Offset, line.Length));

        bool inString = false;
        foreach (var c in lineText)
        {
            if (c == '\'') return true; // Rest of line is comment
            if (c == '"') inString = !inString;
        }
        return inString;
    }

    private bool DeleteEmptyPair()
    {
        if (_textEditor?.Document == null) return false;

        var offset = _textEditor.CaretOffset;
        if (offset <= 0 || offset >= _textEditor.Document.TextLength) return false;

        var before = _textEditor.Document.GetCharAt(offset - 1);
        var after = _textEditor.Document.GetCharAt(offset);

        if (AutoClosePairs.TryGetValue(before, out var expected) && after == expected)
        {
            _textEditor.Document.Remove(offset - 1, 2);
            _textEditor.CaretOffset = offset - 1;
            return true;
        }
        return false;
    }

    private void InsertLineBelow()
    {
        if (_textEditor?.Document == null) return;

        var doc = _textEditor.Document;
        var line = doc.GetLineByNumber(_textEditor.TextArea.Caret.Line);
        var lineText = doc.GetText(line.Offset, line.Length);

        // Get indentation of current line
        var indent = "";
        foreach (var c in lineText)
        {
            if (c == ' ' || c == '\t') indent += c;
            else break;
        }

        doc.Insert(line.EndOffset, Environment.NewLine + indent);
        _textEditor.TextArea.Caret.Line = line.LineNumber + 1;
        _textEditor.TextArea.Caret.Column = indent.Length + 1;
    }

    private void InsertLineAbove()
    {
        if (_textEditor?.Document == null) return;

        var doc = _textEditor.Document;
        var line = doc.GetLineByNumber(_textEditor.TextArea.Caret.Line);
        var lineText = doc.GetText(line.Offset, line.Length);

        // Get indentation of current line
        var indent = "";
        foreach (var c in lineText)
        {
            if (c == ' ' || c == '\t') indent += c;
            else break;
        }

        doc.Insert(line.Offset, indent + Environment.NewLine);
        _textEditor.TextArea.Caret.Line = line.LineNumber;
        _textEditor.TextArea.Caret.Column = indent.Length + 1;
    }

    /// <summary>
    /// C-style Enter handling: when the caret sits directly between an opening <c>{</c> and a
    /// closing <c>}</c>, replace the default newline with an indented body line and push the
    /// closer down (VS Code behavior). Returns true when it handled the key. The caller only
    /// invokes this for C/C++ files.
    /// </summary>
    private bool TryExpandBraceBlock()
    {
        if (_textEditor?.Document == null) return false;

        // Only for a single, empty caret — never over a selection, an open completion list,
        // or an active snippet (stacked input handler owns the caret then).
        if (!_textEditor.TextArea.Selection.IsEmpty) return false;
        if (_completionWindow != null) return false;
        if (!_textEditor.TextArea.StackedInputHandlers.IsEmpty) return false;

        var doc = _textEditor.Document;
        var offset = _textEditor.CaretOffset;
        if (offset <= 0 || offset >= doc.TextLength) return false;

        // Caret must be exactly between "{" and "}".
        if (doc.GetCharAt(offset - 1) != '{' || doc.GetCharAt(offset) != '}') return false;

        var caretLine = doc.GetLineByOffset(offset);
        var lineText = doc.GetText(caretLine.Offset, caretLine.Length);
        var baseIndent = Completion.CStyleIndentation.GetLineIndent(lineText);
        var newLine = AvaloniaEdit.Document.TextUtilities.GetNewLineFromDocument(doc, caretLine.LineNumber);

        var indentSize = _textEditor.Options.IndentationSize;
        var useTabs = !_textEditor.Options.ConvertTabsToSpaces;
        var (text, caretInText) = Completion.CStyleIndentation.BuildBraceExpansion(baseIndent, newLine, indentSize, useTabs);

        doc.Insert(offset, text);
        _textEditor.CaretOffset = offset + caretInText;
        return true;
    }

    /// <summary>
    /// Auto-inserts the corresponding End block (End Sub, End Function, etc.) when Enter is pressed
    /// after a block-opening keyword. The cursor stays on the blank indented line between the opener and closer.
    /// </summary>
    private void TryAutoInsertEndBlock()
    {
        if (_textEditor?.Document == null) return;

        var doc = _textEditor.Document;
        var caretLine = _textEditor.TextArea.Caret.Line;
        if (caretLine < 2) return;

        // The line ABOVE the cursor is the one the user just pressed Enter on
        var prevDocLine = doc.GetLineByNumber(caretLine - 1);
        var prevLineText = doc.GetText(prevDocLine.Offset, prevDocLine.Length);
        var trimmedPrev = prevLineText.TrimStart();

        // Determine if the previous line opens a block that needs an End
        var endKeyword = GetAutoEndKeyword(trimmedPrev);
        if (endKeyword == null) return;

        // Check if the end block already exists on the next line (avoid duplicates)
        if (caretLine < doc.LineCount)
        {
            var nextDocLine = doc.GetLineByNumber(caretLine + 1);
            var nextLineText = doc.GetText(nextDocLine.Offset, nextDocLine.Length).TrimStart();
            if (nextLineText.StartsWith(endKeyword, StringComparison.OrdinalIgnoreCase))
                return;
        }
        // Also check the current line (caret might be on a non-empty line)
        var currentDocLine = doc.GetLineByNumber(caretLine);
        var currentLineText = doc.GetText(currentDocLine.Offset, currentDocLine.Length).TrimStart();
        if (currentLineText.StartsWith(endKeyword, StringComparison.OrdinalIgnoreCase))
            return;

        // Get the indentation of the opening line
        var openIndent = Completion.SmartIndentHandler.GetLineIndent(prevLineText);

        // Save the current caret position
        var savedOffset = _textEditor.CaretOffset;

        // Insert a new line with the End keyword at the same indent level as the opener
        var endLine = Environment.NewLine + openIndent + endKeyword;
        doc.Insert(currentDocLine.EndOffset, endLine);

        // Restore caret to the blank indented line between opener and closer
        _textEditor.CaretOffset = savedOffset;
    }

    /// <summary>
    /// Returns the End keyword to auto-insert for the given line, or null if no auto-insert is needed.
    /// </summary>
    private static string? GetAutoEndKeyword(string trimmedLine)
    {
        var lower = trimmedLine.ToLowerInvariant();

        // Remove access modifiers for matching
        var stripped = System.Text.RegularExpressions.Regex.Replace(lower,
            @"^(public|private|protected|friend|shared|overridable|overrides|mustoverride|notoverridable|static)\s+", "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Strip again in case there were two (e.g., "Public Shared")
        stripped = System.Text.RegularExpressions.Regex.Replace(stripped,
            @"^(public|private|protected|friend|shared|overridable|overrides|mustoverride|notoverridable|static)\s+", "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        if (stripped.StartsWith("sub ") || stripped == "sub")
            return "End Sub";
        if (stripped.StartsWith("function ") || stripped == "function")
            return "End Function";
        if (stripped.StartsWith("class ") || stripped == "class")
            return "End Class";
        if (stripped.StartsWith("module ") || stripped == "module")
            return "End Module";
        if (stripped.StartsWith("namespace ") || stripped == "namespace")
            return "End Namespace";
        if (stripped.StartsWith("structure ") || stripped == "structure")
            return "End Structure";
        if (stripped.StartsWith("interface ") || stripped == "interface")
            return "End Interface";
        if (stripped.StartsWith("enum ") || stripped == "enum")
            return "End Enum";
        if (stripped.StartsWith("property ") || stripped == "property")
            return "End Property";
        if (stripped.StartsWith("type ") || stripped == "type")
            return "End Type";
        if (stripped.StartsWith("select "))
            return "End Select";
        if (stripped.StartsWith("try"))
            return "End Try";
        if (stripped.StartsWith("with ") || stripped == "with")
            return "End With";

        // If...Then (multi-line only - not single-line If)
        if (stripped.StartsWith("if ") && stripped.EndsWith("then") && !HasCodeAfterThen(trimmedLine))
            return "End If";

        // For loops
        if (stripped.StartsWith("for each ") || stripped.StartsWith("for "))
            return "Next";

        // While loops
        if (stripped.StartsWith("while ") || stripped == "while")
            return "End While";

        // Do loops
        if (stripped.StartsWith("do ") || stripped == "do")
            return "Loop";

        return null;
    }

    /// <summary>
    /// Returns true if there is code after "Then" on the same line (single-line If).
    /// </summary>
    private static bool HasCodeAfterThen(string line)
    {
        var thenIndex = line.LastIndexOf("Then", StringComparison.OrdinalIgnoreCase);
        if (thenIndex < 0) return false;
        var afterThen = line.Substring(thenIndex + 4).TrimStart();
        return !string.IsNullOrEmpty(afterThen) && !afterThen.StartsWith("'");
    }

    #endregion

    #region Breakpoints

    /// <summary>
    /// Initializes breakpoint margin support
    /// </summary>
    public void InitializeBreakpoints(HashSet<int> breakpointLines, Action<int> onBreakpointToggled)
    {
        if (_textEditor == null || _breakpointMargin != null) return;

        _breakpointMargin = new BreakpointMargin(_textEditor, breakpointLines);
        _breakpointMargin.BreakpointToggled += (s, line) =>
        {
            onBreakpointToggled(line);
            BreakpointToggled?.Invoke(this, line);
        };
        _breakpointMargin.ConditionalBreakpointRequested += (s, line) =>
            ConditionalBreakpointRequested?.Invoke(this, line);
        _breakpointMargin.LogpointRequested += (s, line) =>
            LogpointRequested?.Invoke(this, line);
        _breakpointMargin.EditBreakpointRequested += (s, line) =>
            EditBreakpointRequested?.Invoke(this, line);
        _breakpointMargin.RemoveBreakpointRequested += (s, line) =>
            RemoveBreakpointRequested?.Invoke(this, line);
        _breakpointMargin.ToggleEnableBreakpointRequested += (s, line) =>
            ToggleEnableBreakpointRequested?.Invoke(this, line);

        // Insert after bookmark margin (if present) but before line numbers
        var insertIndex = _bookmarkMargin != null ? 1 : 0;
        _textEditor.TextArea.LeftMargins.Insert(insertIndex, _breakpointMargin);
    }

    /// <summary>
    /// Updates which lines have breakpoints
    /// </summary>
    public void UpdateBreakpoints(HashSet<int> breakpointLines)
    {
        _breakpointMargin?.UpdateBreakpoints(breakpointLines);
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Updates breakpoints with full visual info (kind, enabled state).
    /// </summary>
    public void UpdateBreakpoints(Dictionary<int, BreakpointVisualInfo> breakpoints)
    {
        _breakpointMargin?.UpdateBreakpoints(breakpoints);
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Highlights the current execution line (during debugging)
    /// </summary>
    public void SetCurrentExecutionLine(int? line)
    {
        _breakpointMargin?.SetCurrentLine(line);

        // Highlight the execution line background (yellow overlay)
        if (_textEditor?.TextArea?.TextView != null)
        {
            if (_executionLineRenderer == null)
            {
                _executionLineRenderer = new TextMarkers.ExecutionLineRenderer(_textEditor);
                _textEditor.TextArea.TextView.BackgroundRenderers.Add(_executionLineRenderer);
            }
            _executionLineRenderer.SetExecutionLine(line);
        }

        _textEditor?.TextArea.TextView.Redraw();

        // Also scroll to the line if set
        if (line.HasValue && _textEditor != null)
        {
            _textEditor.TextArea.Caret.Line = line.Value;
            _textEditor.ScrollToLine(line.Value);
        }
    }

    /// <summary>
    /// Navigates to a specific line in the editor
    /// </summary>
    public void GoToLine(int line)
    {
        if (_textEditor == null) return;
        _textEditor.TextArea.Caret.Line = line;
        _textEditor.TextArea.Caret.Column = 1;
        _textEditor.ScrollToLine(line);
        _textEditor.Focus();
    }

    /// <summary>
    /// Handles click on a sticky scroll header line to navigate to that line.
    /// </summary>
    private void OnStickyScrollLineClicked(object? sender, int lineNumber)
    {
        GoToLine(lineNumber);
    }

    #endregion

    #region Git Gutter

    /// <summary>
    /// Initializes the git gutter margin (narrow colored bar showing added/modified/deleted lines).
    /// Should be called once when the editor is ready.
    /// </summary>
    public void InitializeGitGutter()
    {
        if (_textEditor == null || _gitGutterMargin != null) return;

        _gitGutterMargin = new GitGutterMargin(_textEditor);

        // Insert at position 0 (leftmost, before bookmarks and breakpoints)
        _textEditor.TextArea.LeftMargins.Insert(0, _gitGutterMargin);
    }

    /// <summary>
    /// Updates the git gutter with the given line changes.
    /// </summary>
    public void SetGitChanges(IReadOnlyList<GitLineChange> changes)
    {
        if (_gitGutterMargin == null)
            InitializeGitGutter();

        _gitGutterMargin?.SetChanges(changes);
        _textEditor?.TextArea.TextView.Redraw();
    }

    /// <summary>
    /// Clears all git gutter indicators.
    /// </summary>
    public void ClearGitChanges()
    {
        _gitGutterMargin?.ClearChanges();
        _textEditor?.TextArea.TextView.Redraw();
    }

    #endregion

    #region Drag and Drop

    /// <summary>
    /// Handles DragOver to provide visual feedback for text and file drops.
    /// </summary>
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.Contains(DataFormats.Files))
            {
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
            }
            else if (e.Data.Contains(DataFormats.Text))
            {
                // Move caret to the position under the mouse to show drop target
                var pos = GetDropPosition(e);
                if (pos >= 0 && _textEditor != null)
                {
                    _textEditor.CaretOffset = pos;
                    e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Control)
                        ? DragDropEffects.Copy
                        : DragDropEffects.Move;
                    e.Handled = true;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"DragOver error: {ex.Message}");
        }
    }

    /// <summary>
    /// Handles Drop for text movement and file opens.
    /// </summary>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        try
        {
            // Handle file drops (from Solution Explorer or file system)
            if (e.Data.Contains(DataFormats.Files))
            {
                var files = e.Data.GetFiles();
                if (files != null)
                {
                    foreach (var item in files)
                    {
                        var path = item.Path?.LocalPath;
                        if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                        {
                            FileDropped?.Invoke(this, new FileDroppedEventArgs(path));
                        }
                    }
                }
                e.Handled = true;
                return;
            }

            // Handle text drops (drag-and-drop text movement within editor)
            if (e.Data.Contains(DataFormats.Text) && _textEditor != null)
            {
                var text = e.Data.GetText();
                if (string.IsNullOrEmpty(text)) return;

                var dropOffset = GetDropPosition(e);
                if (dropOffset < 0) return;

                bool isCopy = e.KeyModifiers.HasFlag(KeyModifiers.Control);
                var document = _textEditor.Document;

                // Get the current selection (source of the drag)
                var selection = _textEditor.TextArea.Selection;
                var hasSelection = !selection.IsEmpty;
                var selSegment = hasSelection ? selection.SurroundingSegment : null;

                if (hasSelection && selSegment != null && !isCopy)
                {
                    // Move operation: remove from source, insert at target
                    // Adjust drop offset if it falls after the removed text
                    int removeOffset = selSegment.Offset;
                    int removeLength = selSegment.Length;

                    // Don't drop inside the selection itself
                    if (dropOffset >= removeOffset && dropOffset <= removeOffset + removeLength)
                    {
                        e.Handled = true;
                        return;
                    }

                    document.BeginUpdate();
                    try
                    {
                        // If dropping after the selection, adjust for removal
                        if (dropOffset > removeOffset)
                        {
                            document.Remove(removeOffset, removeLength);
                            dropOffset -= removeLength;
                            document.Insert(dropOffset, text);
                        }
                        else
                        {
                            document.Insert(dropOffset, text);
                            document.Remove(removeOffset + text.Length, removeLength);
                        }

                        // Select the moved text at its new location
                        _textEditor.Select(dropOffset, text.Length);
                    }
                    finally
                    {
                        document.EndUpdate();
                    }
                }
                else
                {
                    // Copy operation or external text: just insert
                    document.Insert(dropOffset, text);
                    _textEditor.Select(dropOffset, text.Length);
                }

                _textEditor.Focus();
                e.Handled = true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Drop error: {ex.Message}");
        }
    }

    /// <summary>
    /// Gets the document offset at the mouse position during a drag-drop operation.
    /// </summary>
    private int GetDropPosition(DragEventArgs e)
    {
        if (_textEditor == null) return -1;

        try
        {
            var textView = _textEditor.TextArea.TextView;
            var pos = e.GetPosition(textView);
            var textPos = textView.GetPositionFloor(pos + textView.ScrollOffset);
            if (textPos.HasValue)
            {
                return _textEditor.Document.GetOffset(textPos.Value.Location);
            }
        }
        catch (Exception)
        {
            // Position may be outside document bounds
        }
        return -1;
    }

    #endregion

    #region Smooth Scrolling

    /// <summary>
    /// Handles mouse wheel events on the editor. When smooth scrolling is enabled,
    /// the event is intercepted and an animated scroll is performed instead of the
    /// default instant jump.
    /// </summary>
    private void OnEditorPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!_smoothScrollingEnabled || _textEditor?.TextArea?.TextView == null)
            return;

        var textView = _textEditor.TextArea.TextView;
        var lineHeight = textView.DefaultLineHeight;

        // Standard scroll: 3 lines per wheel notch
        double deltaY = -e.Delta.Y * lineHeight * 3;
        double deltaX = -e.Delta.X * lineHeight * 3;

        if (deltaY == 0 && deltaX == 0)
            return;

        // If not currently animating, sync targets from current actual position
        if (!_isSmoothScrolling)
        {
            _scrollCurrentY = textView.ScrollOffset.Y;
            _scrollCurrentX = textView.ScrollOffset.X;
            _scrollTargetY = _scrollCurrentY;
            _scrollTargetX = _scrollCurrentX;
        }

        // Accumulate target (allows quick successive scrolls to chain smoothly)
        _scrollTargetY += deltaY;
        _scrollTargetX += deltaX;

        // Clamp targets to valid scroll range
        var scrollViewer = _textEditor.FindDescendantOfType<ScrollViewer>();
        if (scrollViewer != null)
        {
            var maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
            var maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
            _scrollTargetY = Math.Clamp(_scrollTargetY, 0, maxY);
            _scrollTargetX = Math.Clamp(_scrollTargetX, 0, maxX);
        }

        // Start animation if not already running
        if (!_isSmoothScrolling)
        {
            _isSmoothScrolling = true;
            _smoothScrollTimer?.Start();
        }

        // Mark handled to prevent default scroll behavior
        e.Handled = true;
    }

    /// <summary>
    /// Timer tick that interpolates the scroll offset toward the target using
    /// an ease-out curve for a natural deceleration feel.
    /// </summary>
    private void OnSmoothScrollTick(object? sender, EventArgs e)
    {
        if (_textEditor?.TextArea?.TextView == null)
        {
            _smoothScrollTimer?.Stop();
            _isSmoothScrolling = false;
            return;
        }

        // Ease-out interpolation factor: lerp 25% of remaining distance each tick
        // This gives a fast start that decelerates smoothly
        const double lerpFactor = 0.25;

        _scrollCurrentY += (_scrollTargetY - _scrollCurrentY) * lerpFactor;
        _scrollCurrentX += (_scrollTargetX - _scrollCurrentX) * lerpFactor;

        // Snap to target when close enough to avoid endless tiny adjustments
        if (Math.Abs(_scrollTargetY - _scrollCurrentY) < SmoothScrollEpsilon)
            _scrollCurrentY = _scrollTargetY;
        if (Math.Abs(_scrollTargetX - _scrollCurrentX) < SmoothScrollEpsilon)
            _scrollCurrentX = _scrollTargetX;

        // Apply the interpolated offset
        var scrollViewer = _textEditor.FindDescendantOfType<ScrollViewer>();
        if (scrollViewer != null)
            scrollViewer.Offset = new Vector(_scrollCurrentX, _scrollCurrentY);

        // Stop the timer once we've reached the target
        if (Math.Abs(_scrollTargetY - _scrollCurrentY) < SmoothScrollEpsilon &&
            Math.Abs(_scrollTargetX - _scrollCurrentX) < SmoothScrollEpsilon)
        {
            _smoothScrollTimer?.Stop();
            _isSmoothScrolling = false;
        }
    }

    #endregion

    #region Cursor Fade Animation

    /// <summary>
    /// A background renderer that draws a smooth-fading cursor overlay on the caret position.
    /// Instead of the default hard on/off blink, the cursor opacity oscillates using a sine wave
    /// for a gentle fade-in/fade-out effect (similar to VS Code's "smooth" cursor blink).
    /// </summary>
    private class CursorFadeRenderer : IBackgroundRenderer
    {
        private readonly TextEditor _editor;
        private readonly DispatcherTimer _fadeTimer;
        private double _phase; // 0..2*PI oscillation phase
        private const double FadeCycleDuration = 1200.0; // full blink cycle in ms
        private const double FadeTimerInterval = 16.0;   // ~60fps
        private const double MinOpacity = 0.0;
        private const double MaxOpacity = 1.0;
        private DateTime _lastCaretMove;
        private const double HoldVisibleMs = 600.0; // hold cursor fully visible after movement

        public KnownLayer Layer => KnownLayer.Caret;

        public CursorFadeRenderer(TextEditor editor)
        {
            _editor = editor;
            _phase = 0;
            _lastCaretMove = DateTime.UtcNow;

            // Track caret movement to reset the blink cycle
            editor.TextArea.Caret.PositionChanged += (_, _) =>
            {
                _phase = 0; // reset to fully visible
                _lastCaretMove = DateTime.UtcNow;
            };

            _fadeTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(FadeTimerInterval)
            };
            _fadeTimer.Tick += (_, _) =>
            {
                // Advance phase only after the hold-visible period
                var elapsed = (DateTime.UtcNow - _lastCaretMove).TotalMilliseconds;
                if (elapsed > HoldVisibleMs)
                {
                    _phase += (2 * Math.PI * FadeTimerInterval) / FadeCycleDuration;
                    if (_phase > 2 * Math.PI)
                        _phase -= 2 * Math.PI;
                }
                else
                {
                    _phase = 0;
                }

                // Request a redraw of the caret area
                editor.TextArea.TextView.InvalidateLayer(KnownLayer.Caret);
            };
            _fadeTimer.Start();

            // Hide the built-in caret so our fade renderer replaces it
            editor.TextArea.Caret.CaretBrush = Brushes.Transparent;
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!textView.VisualLinesValid) return;

            try
            {
                var caret = _editor.TextArea.Caret;
                var caretOffset = _editor.Document.GetOffset(caret.Location);

                // Find the visual line containing the caret
                var visualLine = textView.GetVisualLine(caret.Line);
                if (visualLine == null) return;

                // Get position using relative offset from line start (same pattern as MultiCursorRenderer)
                var relativeOffset = caretOffset - visualLine.FirstDocumentLine.Offset;
                var pos = visualLine.GetVisualPosition(relativeOffset, VisualYPosition.LineTop);

                // Calculate opacity from sine wave: cos gives 1 at phase=0 (fully visible)
                double opacity = MinOpacity + (MaxOpacity - MinOpacity) *
                                 (0.5 + 0.5 * Math.Cos(_phase));

                // Draw the caret line (2px wide vertical bar)
                var caretColor = EditorTheme.Foreground;
                var brush = new SolidColorBrush(caretColor, opacity);

                var rect = new Rect(
                    pos.X - textView.ScrollOffset.X,
                    pos.Y - textView.ScrollOffset.Y,
                    2, // cursor width
                    visualLine.Height
                );

                drawingContext.FillRectangle(brush, rect);
            }
            catch (Exception)
            {
                // Ignore rendering errors (e.g., during document changes)
            }
        }

        public void Stop()
        {
            _fadeTimer.Stop();
        }

        /// <summary>
        /// Resumes the fade animation after <see cref="Stop"/>. Called when the
        /// editor is re-attached to the visual tree; safe to call when already
        /// running. Resets the phase so the caret starts fully visible.
        /// </summary>
        public void Start()
        {
            _phase = 0;
            _lastCaretMove = DateTime.UtcNow;
            _fadeTimer.Start();
        }
    }

    #endregion
}
