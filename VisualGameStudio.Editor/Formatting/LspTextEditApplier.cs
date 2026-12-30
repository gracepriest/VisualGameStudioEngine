using System;
using System.Collections.Generic;
using System.Linq;
using AvaloniaEdit.Document;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.Editor.Formatting;

/// <summary>
/// Applies LSP <see cref="TextEditInfo"/> edits (formatting, on-type formatting, refactors)
/// to a live <see cref="TextDocument"/> at their real character offsets, in reverse document
/// order, inside a single update.
///
/// This exists specifically to preserve the caret. The previous approach rebuilt the whole
/// buffer and called <c>TextDocument.Replace(0, TextLength, wholeNewText)</c>; AvaloniaEdit
/// maps a caret that sits inside a fully-replaced range to the END of the new text, so any
/// on-type-format (e.g. clangd re-indenting after Enter) yanked the caret to just past the
/// last brace. Targeted replaces only shift the caret when the edit is at or before it, which
/// is exactly how a caret should behave — AvaloniaEdit's <c>Caret</c> tracks each change via
/// <c>GetNewOffset(..., AnchorMovementType.Default)</c>.
/// </summary>
public static class LspTextEditApplier
{
    /// <summary>
    /// Applies <paramref name="edits"/> to <paramref name="document"/>. Edits are applied
    /// bottom-to-top so earlier offsets stay valid; grouped into one undo unit.
    /// A position past the end means the end, as in VS Code: "replace everything" is commonly sent as
    /// (0,0)–(lineCount,0). Inverted edits are skipped.
    /// </summary>
    public static void Apply(TextDocument document, IReadOnlyList<TextEditInfo> edits)
    {
        if (document == null || edits == null || edits.Count == 0) return;

        // Every offset is read before anything changes: they all refer to the original text.
        var ordered = Resolve(document, edits).Where(e => e.End >= e.Start).Reverse().ToList();

        document.BeginUpdate();
        try
        {
            foreach (var (start, end, text) in ordered)
            {
                document.Replace(start, end - start, text);
            }
        }
        finally
        {
            document.EndUpdate();
        }
    }

    /// <summary>False when edits overlap or run backwards: there is no right answer, so do not guess one.</summary>
    public static bool CanApply(TextDocument document, IReadOnlyList<TextEditInfo> edits)
    {
        var previousEnd = 0;
        foreach (var (start, end, _) in Resolve(document, edits))
        {
            if (end < start || start < previousEnd) return false;
            previousEnd = end;
        }

        return true;
    }

    /// <summary>
    /// In document order. Edits at one position keep the order they were given in, and an insert there comes before a
    /// replacement that starts there.
    /// </summary>
    private static IEnumerable<(int Start, int End, string Text)> Resolve(TextDocument document, IReadOnlyList<TextEditInfo> edits)
    {
        var newLine = document.LineCount > 1 ? TextUtilities.GetNewLineFromDocument(document, 1) : null;

        return edits
            .Select(e => (Start: OffsetOf(document, e.StartLine, e.StartColumn),
                          End: OffsetOf(document, e.EndLine, e.EndColumn),
                          Text: InTheDocumentsLineEndings(e.NewText ?? string.Empty, newLine)))
            .OrderBy(e => e.Start)
            .ThenBy(e => e.End); // stable, so equal positions keep their order
    }

    /// <summary>A server or extension writes "\n"; a CRLF file must not end up with both.</summary>
    private static string InTheDocumentsLineEndings(string text, string? newLine) =>
        newLine == null ? text : text.Replace("\r\n", "\n").Replace("\n", newLine);

    /// <summary>Converts a 1-based (line, column) position to an offset, clamped into the line and the document.</summary>
    private static int OffsetOf(TextDocument document, int line1, int column1)
    {
        if (line1 > document.LineCount) return document.TextLength;

        var line = document.GetLineByNumber(Math.Max(1, line1));
        return line.Offset + Math.Min(Math.Max(1, column1) - 1, line.Length);
    }
}
