namespace VisualGameStudio.Shell;

/// <summary>
/// The code editor in the classic (bevelled) look: navy keywords and green comments on white, and a charcoal
/// counterpart. Spelled as a VS Code theme, because that is what <see cref="VisualGameStudio.Editor.EditorTheme"/> takes.
/// </summary>
public static class ClassicEditorColors
{
    public static void Apply(bool isDark)
    {
        var c = isDark
            ? new Palette(Page: "#1F2023", Text: "#E4E4E4", Keyword: "#7AA7FF", Comment: "#7FB56F", String: "#E0A07A",
                Type: "#6FC8C0", Gutter: "#292A2E", GutterText: "#8B8D93", Line: "#2A2C32", Selection: "#2C5A9E")
            : new Palette(Page: "#FFFFFF", Text: "#000000", Keyword: "#00007F", Comment: "#007F00", String: "#8B1A1A",
                Type: "#1C6E7A", Gutter: "#E9E6DF", GutterText: "#77736A", Line: "#FFFBE0", Selection: "#A9BCE0");

        // ⚠ "keyword" also colours control keywords. Numbers, names and operators are plain text, as they were in VB6.
        VisualGameStudio.Editor.EditorTheme.ApplyCustomColors(
            new Dictionary<string, string>
            {
                ["editor.background"] = c.Page,
                ["editor.foreground"] = c.Text,
                ["editorLineNumber.foreground"] = c.GutterText,
                ["editorGutter.background"] = c.Gutter,
                ["editor.lineHighlightBackground"] = c.Line,
                ["editor.selectionBackground"] = c.Selection
            },
            new Dictionary<string, (string? foreground, bool bold, bool italic)>
            {
                ["keyword"] = (c.Keyword, false, false),
                ["comment"] = (c.Comment, false, false),
                ["string"] = (c.String, false, false),
                ["entity.name.type"] = (c.Type, false, false),
                ["constant.language"] = (c.Keyword, false, false),
                ["constant.numeric"] = (c.Text, false, false),
                ["entity.name.function"] = (c.Text, false, false),
                ["keyword.operator"] = (c.Text, false, false)
            },
            isDark);
    }

    private sealed record Palette(string Page, string Text, string Keyword, string Comment, string String, string Type,
        string Gutter, string GutterText, string Line, string Selection);
}
