namespace VisualGameStudio.Shell.Services;

/// <summary>
/// Tracks cursor position history across files for Back/Forward navigation (Alt+Left/Right).
/// Coalesces nearby positions within 5 lines to avoid polluting the history.
/// </summary>
public class NavigationHistoryService
{
    private readonly List<NavigationPosition> _history = new();
    private int _currentIndex = -1;
    private const int MaxHistory = 50;
    private const int CoalesceLineThreshold = 5;

    /// <summary>
    /// Record a navigation position. Coalesces with the current position if within 5 lines in the same file.
    /// </summary>
    /// <param name="anchor">Where the position is in the open document's text, so edits above it carry it along (plan Task
    /// 5.4). Optional: a position without one is used as its line and column.</param>
    public void RecordPosition(string filePath, int line, int column, AvaloniaEdit.Document.TextAnchor? anchor = null)
    {
        if (string.IsNullOrEmpty(filePath)) return;
        var before = (CanGoBack, CanGoForward);
        try
        {
            Record(filePath, line, column, anchor);
        }
        finally
        {
            RaiseIfChanged(before);
        }
    }

    private void Record(string filePath, int line, int column, AvaloniaEdit.Document.TextAnchor? anchor)
    {
        var newPos = new NavigationPosition(filePath, line, column) { Anchor = anchor };

        // Check if we should coalesce with the current position
        if (_currentIndex >= 0 && _currentIndex < _history.Count)
        {
            var current = _history[_currentIndex];
            var currentLine = current.Anchor is { IsDeleted: false } anchorNow ? anchorNow.Line : current.Line;
            if (string.Equals(current.FilePath, filePath, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(currentLine - line) <= CoalesceLineThreshold)
            {
                // Update current position in-place instead of adding a new entry
                _history[_currentIndex] = newPos;
                return;
            }
        }

        // Remove any forward history when we navigate to a new position
        if (_currentIndex < _history.Count - 1)
        {
            _history.RemoveRange(_currentIndex + 1, _history.Count - _currentIndex - 1);
        }

        _history.Add(newPos);
        _currentIndex = _history.Count - 1;

        // Trim old history if we exceed the maximum
        if (_history.Count > MaxHistory)
        {
            var excess = _history.Count - MaxHistory;
            _history.RemoveRange(0, excess);
            _currentIndex -= excess;
            if (_currentIndex < 0) _currentIndex = 0;
        }
    }

    /// <summary>
    /// Navigate back in history. Returns the previous position, or null if at the beginning.
    /// </summary>
    public NavigationPosition? GoBack()
    {
        if (_currentIndex <= 0) return null;
        var before = (CanGoBack, CanGoForward);
        _currentIndex--;
        RaiseIfChanged(before);
        return _history[_currentIndex];
    }

    /// <summary>
    /// Navigate forward in history. Returns the next position, or null if at the end.
    /// </summary>
    public NavigationPosition? GoForward()
    {
        if (_currentIndex >= _history.Count - 1) return null;
        var before = (CanGoBack, CanGoForward);
        _currentIndex++;
        RaiseIfChanged(before);
        return _history[_currentIndex];
    }

    /// <summary>
    /// Drops the current entry, which led nowhere (its file is gone). The index lands so that the next step in the same
    /// direction is the entry beyond the dropped one, not a skip past it.
    /// </summary>
    public void DropCurrent(bool walkingBack)
    {
        if (_currentIndex < 0 || _currentIndex >= _history.Count) return;
        var before = (CanGoBack, CanGoForward);
        _history.RemoveAt(_currentIndex);
        if (!walkingBack) _currentIndex--;
        _currentIndex = Math.Clamp(_currentIndex, _history.Count == 0 ? -1 : 0, _history.Count - 1);
        RaiseIfChanged(before);
    }

    /// <summary>
    /// <paramref name="filePath"/>'s document is closing: each of its steps keeps the line its anchor had reached, and lets
    /// the anchor (and with it the whole closed document) go. A reopened file is a new document the old anchor knows nothing of.
    /// </summary>
    public void ForgetAnchors(string filePath)
    {
        for (var i = 0; i < _history.Count; i++)
        {
            var step = _history[i];
            if (step.Anchor == null || !string.Equals(step.FilePath, filePath, StringComparison.OrdinalIgnoreCase)) continue;
            _history[i] = step.Anchor.IsDeleted
                ? step with { Anchor = null }
                : step with { Line = step.Anchor.Line, Column = step.Anchor.Column, Anchor = null };
        }
    }

    // ⚠ Nothing raised StateChanged before plan Task 5.4, so Back and Forward would have stayed grey forever.
    private void RaiseIfChanged((bool Back, bool Forward) before)
    {
        if (before != (CanGoBack, CanGoForward)) RaiseStateChanged();
    }

    /// <summary>True when there is a previous position to go back to.</summary>
    public bool CanGoBack => _currentIndex > 0;

    /// <summary>True when there is a next position to go forward to.</summary>
    public bool CanGoForward => _currentIndex < _history.Count - 1;

    /// <summary>
    /// Raised when CanGoBack or CanGoForward changes.
    /// </summary>
    public event EventHandler? StateChanged;

    internal void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// A recorded cursor position for navigation history.
/// </summary>
public record NavigationPosition(string FilePath, int Line, int Column)
{
    /// <summary>The place in the document's text when it was recorded, which moves with edits above it.</summary>
    public AvaloniaEdit.Document.TextAnchor? Anchor { get; init; }
}
