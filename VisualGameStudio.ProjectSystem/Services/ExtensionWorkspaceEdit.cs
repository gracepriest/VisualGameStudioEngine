using System.Text.Json;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

/// <summary>
/// Reads the wire form of a <c>vscode.WorkspaceEdit</c>, written by <c>WorkspaceEdit._toWire</c> in
/// <c>vscode-api/types.js</c>.
/// </summary>
public static class ExtensionWorkspaceEdit
{
    /// <exception cref="NotSupportedException">The edit holds something the IDE cannot do. Refuse all of it.</exception>
    public static List<ExtensionEditOperation> Parse(JsonElement edit)
    {
        var operations = new List<ExtensionEditOperation>();

        foreach (var op in edit.GetProperty("operations").EnumerateArray())
        {
            var kind = op.GetProperty("kind").GetString() switch
            {
                "text" => ExtensionEditKind.Text,
                "create" => ExtensionEditKind.Create,
                "delete" => ExtensionEditKind.Delete,
                "rename" => ExtensionEditKind.Rename,
                var other => throw new NotSupportedException($"a {other} is not supported")
            };

            operations.Add(new ExtensionEditOperation
            {
                Kind = kind,
                Path = ExtensionService.ToLocalDocumentPath(op.GetProperty("uri").GetString() ?? ""),
                NewPath = kind == ExtensionEditKind.Rename
                    ? ExtensionService.ToLocalDocumentPath(op.GetProperty("newUri").GetString() ?? "")
                    : "",
                Edits = kind == ExtensionEditKind.Text
                    ? op.GetProperty("edits").EnumerateArray().Select(ReadEdit).ToList()
                    : new List<TextEditInfo>(),
                Contents = kind == ExtensionEditKind.Create
                    ? Convert.FromBase64String(op.GetProperty("contents").GetString() ?? "")
                    : Array.Empty<byte>(),
                Overwrite = Flag(op, "overwrite"),
                IgnoreIfExists = Flag(op, "ignoreIfExists"),
                IgnoreIfNotExists = Flag(op, "ignoreIfNotExists"),
                Recursive = Flag(op, "recursive"),
            });
        }

        return operations;
    }

    private static TextEditInfo ReadEdit(JsonElement edit) => new()
    {
        StartLine = OneBased(edit, "startLine"),
        StartColumn = OneBased(edit, "startCharacter"),
        EndLine = OneBased(edit, "endLine"),
        EndColumn = OneBased(edit, "endCharacter"),
        NewText = edit.TryGetProperty("newText", out var text) ? text.GetString() ?? "" : ""
    };

    /// <summary>
    /// VS Code counts from 0 and the IDE from 1. Extensions say "to the end" with <c>Number.MAX_VALUE</c>, which no
    /// integer holds, or <c>Infinity</c>, which JSON turns into null.
    /// </summary>
    private static int OneBased(JsonElement edit, string name)
    {
        var value = edit.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number) return int.MaxValue;
        return (int)Math.Clamp(value.GetDouble() + 1, 1, int.MaxValue);
    }

    private static bool Flag(JsonElement op, string name) =>
        op.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
