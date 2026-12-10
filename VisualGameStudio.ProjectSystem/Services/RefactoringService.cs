using System.Text;
using System.Text.RegularExpressions;
using VisualGameStudio.Core.Abstractions.Services;

namespace VisualGameStudio.ProjectSystem.Services;

public partial class RefactoringService : IRefactoringService
{
    private readonly IProjectService _projectService;
    private readonly IFileService _fileService;

    public RefactoringService(IProjectService projectService, IFileService fileService)
    {
        _projectService = projectService;
        _fileService = fileService;
    }

    public async Task<RenameResult> RenameSymbolAsync(string filePath, int line, int column, string newName, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n');

            if (line < 1 || line > lines.Length)
            {
                return new RenameResult { Success = false, ErrorMessage = "Invalid line number" };
            }

            var lineText = lines[line - 1];
            var symbol = ExtractSymbolAtPosition(lineText, column);

            if (string.IsNullOrEmpty(symbol))
            {
                return new RenameResult { Success = false, ErrorMessage = "No symbol found at position" };
            }

            // Validate new name
            if (!IsValidIdentifier(newName))
            {
                return new RenameResult { Success = false, ErrorMessage = "Invalid identifier name" };
            }

            // Find all references in the project
            var references = await FindAllReferencesAsync(filePath, line, column, cancellationToken);

            // Group by file
            var fileEdits = new List<FileEdit>();
            var fileGroups = references.GroupBy(r => r.FilePath);

            foreach (var group in fileGroups)
            {
                var edits = group.Select(r => new TextEdit
                {
                    StartLine = r.Line,
                    StartColumn = r.Column,
                    EndLine = r.EndLine,
                    EndColumn = r.EndColumn,
                    NewText = newName
                }).OrderByDescending(e => e.StartLine).ThenByDescending(e => e.StartColumn).ToList();

                fileEdits.Add(new FileEdit
                {
                    FilePath = group.Key,
                    Edits = edits
                });
            }

            return new RenameResult
            {
                Success = true,
                FileEdits = fileEdits
            };
        }
        catch (Exception ex)
        {
            return new RenameResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<IReadOnlyList<SymbolLocation>> FindAllReferencesAsync(string filePath, int line, int column, CancellationToken cancellationToken = default)
    {
        var results = new List<SymbolLocation>();

        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n');

            if (line < 1 || line > lines.Length)
                return results;

            var lineText = lines[line - 1];
            var symbol = ExtractSymbolAtPosition(lineText, column);

            if (string.IsNullOrEmpty(symbol))
                return results;

            // Search in current file first
            await SearchFileForSymbol(filePath, symbol, results, cancellationToken);

            // Search in all project files
            if (_projectService.CurrentProject != null)
            {
                var sourceFiles = _projectService.CurrentProject.GetSourceFiles();
                foreach (var file in sourceFiles)
                {
                    var fullPath = Path.Combine(_projectService.CurrentProject.ProjectDirectory, file.Include);
                    if (fullPath != filePath && File.Exists(fullPath))
                    {
                        await SearchFileForSymbol(fullPath, symbol, results, cancellationToken);
                    }
                }
            }
        }
        catch
        {
            // Ignore errors
        }

        return results;
    }

    private async Task SearchFileForSymbol(string filePath, string symbol, List<SymbolLocation> results, CancellationToken cancellationToken)
    {
        var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
        var lines = content.Split('\n');

        // Pattern to match whole word
        var pattern = $@"\b{Regex.Escape(symbol)}\b";
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);

        for (var i = 0; i < lines.Length; i++)
        {
            var lineText = lines[i];
            var matches = regex.Matches(lineText);

            foreach (Match match in matches)
            {
                var locationType = DetermineLocationType(lineText, match.Index, symbol);
                results.Add(new SymbolLocation
                {
                    FilePath = filePath,
                    Line = i + 1,
                    Column = match.Index + 1,
                    EndLine = i + 1,
                    EndColumn = match.Index + match.Length + 1,
                    Text = lineText.Trim(),
                    Type = locationType
                });
            }
        }
    }

    private SymbolLocationType DetermineLocationType(string lineText, int position, string symbol)
    {
        var trimmed = lineText.TrimStart();

        // Check if it's a definition
        if (trimmed.StartsWith("Sub ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Function ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Class ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Module ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Property ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Dim ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Public ", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("Private ", StringComparison.OrdinalIgnoreCase))
        {
            // Check if symbol appears after the keyword
            var keywordMatch = Regex.Match(trimmed, @"^(Sub|Function|Class|Module|Property|Dim|Public|Private)\s+", RegexOptions.IgnoreCase);
            if (keywordMatch.Success)
            {
                var afterKeyword = trimmed.Substring(keywordMatch.Length);
                if (afterKeyword.StartsWith(symbol, StringComparison.OrdinalIgnoreCase))
                {
                    return SymbolLocationType.Definition;
                }
            }
        }

        return SymbolLocationType.Reference;
    }

    public async Task<ExtractMethodResult> ExtractMethodAsync(string filePath, int startLine, int startColumn, int endLine, int endColumn, string methodName, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n').ToList();

            if (startLine < 1 || endLine > lines.Count)
            {
                return new ExtractMethodResult { Success = false, ErrorMessage = "Invalid selection range" };
            }

            // Extract selected lines
            var selectedLines = new List<string>();
            for (var i = startLine - 1; i < endLine; i++)
            {
                selectedLines.Add(lines[i]);
            }

            var selectedCode = string.Join("\n", selectedLines);

            // Detect indentation
            var indent = new string(' ', 4);
            if (selectedLines.Any())
            {
                var firstNonEmpty = selectedLines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
                if (firstNonEmpty != null)
                {
                    var leadingSpaces = firstNonEmpty.TakeWhile(char.IsWhiteSpace).Count();
                    indent = new string(' ', leadingSpaces);
                }
            }

            // Determine which in-scope variables the selection uses that are declared OUTSIDE it
            // (the enclosing method's parameters + locals declared before the selection). Pass
            // them ByRef so both reads and writes flow correctly and the extracted method
            // compiles — the previous behavior always emitted a parameterless Sub, which failed
            // to compile whenever the selected code touched a local.
            var (methodStart, _) = FindCurrentMethodBounds(lines, endLine);
            var parameters = DetermineExtractedParameters(lines, methodStart, startLine, selectedCode);
            var paramList = string.Join(", ", parameters.Select(p => $"ByRef {p.Name} As {p.Type}"));
            var argList = string.Join(", ", parameters.Select(p => p.Name));

            // Create new method
            var newMethod = $"\n{indent}Private Sub {methodName}({paramList})\n";
            foreach (var line in selectedLines)
            {
                newMethod += $"{indent}    {line.TrimStart()}\n";
            }
            newMethod += $"{indent}End Sub\n";

            // Create edits
            var edits = new List<TextEdit>
            {
                // Replace selection with method call
                new TextEdit
                {
                    StartLine = startLine,
                    StartColumn = 1,
                    EndLine = endLine,
                    EndColumn = lines[endLine - 1].Length + 1,
                    NewText = $"{indent}{methodName}({argList})"
                }
            };

            // Find End Sub/End Function to insert new method after
            var insertLine = FindEndOfCurrentMethod(lines, endLine);
            if (insertLine > 0)
            {
                edits.Add(new TextEdit
                {
                    StartLine = insertLine + 1,
                    StartColumn = 1,
                    EndLine = insertLine + 1,
                    EndColumn = 1,
                    NewText = newMethod
                });
            }

            return new ExtractMethodResult
            {
                Success = true,
                FileEdit = new FileEdit
                {
                    FilePath = filePath,
                    Edits = edits
                }
            };
        }
        catch (Exception ex)
        {
            return new ExtractMethodResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    /// <summary>
    /// Determines the parameters an extracted method needs: the enclosing method's parameters
    /// plus locals declared (Dim) before the selection, restricted to those the selected code
    /// references. Returned in declaration order (parameters first). Types come from the
    /// declarations, falling back to Object. Erring toward inclusion is safe — an unused ByRef
    /// parameter still compiles, whereas a missing one does not.
    /// </summary>
    private List<(string Name, string Type)> DetermineExtractedParameters(
        List<string> lines, int methodStart, int selectionStartLine, string selectedCode)
    {
        var candidates = new List<(string Name, string Type)>();

        // Enclosing method's own parameters.
        if (methodStart >= 0 && methodStart < lines.Count)
        {
            var sig = lines[methodStart];
            var open = sig.IndexOf('(');
            var close = sig.LastIndexOf(')');
            if (open >= 0 && close > open)
            {
                foreach (var raw in ParseParameters(sig.Substring(open + 1, close - open - 1)))
                {
                    var (name, type) = ParseParamNameType(raw);
                    if (name != null) candidates.Add((name, type));
                }
            }
        }

        // Locals declared before the selection start.
        for (var i = methodStart + 1; i < selectionStartLine - 1 && i < lines.Count; i++)
        {
            var m = Regex.Match(lines[i], @"^\s*Dim\s+(\w+)(?:\s+As\s+([\w.]+))?", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                candidates.Add((m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : "Object"));
            }
        }

        var result = new List<(string Name, string Type)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in candidates)
        {
            if (seen.Contains(c.Name)) continue;
            if (Regex.IsMatch(selectedCode, $@"\b{Regex.Escape(c.Name)}\b", RegexOptions.IgnoreCase))
            {
                result.Add(c);
                seen.Add(c.Name);
            }
        }
        return result;
    }

    /// <summary>Parses a "[ByVal|ByRef|Optional|ParamArray] name [As Type]" parameter into (name, type).</summary>
    private (string? Name, string Type) ParseParamNameType(string param)
    {
        var cleaned = param.Trim();
        while (true)
        {
            var stripped = Regex.Replace(cleaned, @"^(ByVal|ByRef|Optional|ParamArray)\s+", "", RegexOptions.IgnoreCase);
            if (stripped == cleaned) break;
            cleaned = stripped;
        }

        var m = Regex.Match(cleaned, @"^(\w+)(?:\s+As\s+([\w.]+))?", RegexOptions.IgnoreCase);
        if (!m.Success) return (null, "Object");
        return (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : "Object");
    }

    private int FindEndOfCurrentMethod(List<string> lines, int currentLine)
    {
        for (var i = currentLine; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("End Sub", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("End Function", StringComparison.OrdinalIgnoreCase))
            {
                return i + 1;
            }
        }
        return lines.Count;
    }

    public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(string filePath, int line, int column, CancellationToken cancellationToken = default)
    {
        var actions = new List<CodeAction>
        {
            new CodeAction
            {
                Id = "rename",
                Title = "Rename Symbol",
                Kind = CodeActionKind.Refactor
            },
            new CodeAction
            {
                Id = "extract-method",
                Title = "Extract Method",
                Kind = CodeActionKind.RefactorExtract
            },
            new CodeAction
            {
                Id = "generate-sub",
                Title = "Generate Sub",
                Kind = CodeActionKind.QuickFix
            }
        };

        return Task.FromResult<IReadOnlyList<CodeAction>>(actions);
    }

    public async Task<TextEdit[]> ApplyCodeActionAsync(CodeAction action, CancellationToken cancellationToken = default)
    {
        // Extract context from action.Data if available
        if (action.Data is not CodeActionContext context)
        {
            return Array.Empty<TextEdit>();
        }

        var edits = new List<TextEdit>();

        switch (action.Id)
        {
            case "rename":
                if (!string.IsNullOrEmpty(context.NewName))
                {
                    var result = await RenameSymbolAsync(
                        context.FilePath,
                        context.Line,
                        context.Column,
                        context.NewName,
                        cancellationToken);

                    if (result.Success && result.FileEdits.Count > 0)
                    {
                        foreach (var fileEdit in result.FileEdits.Where(f => f.FilePath == context.FilePath))
                        {
                            edits.AddRange(fileEdit.Edits);
                        }
                    }
                }
                break;

            case "extract-method":
                if (!string.IsNullOrEmpty(context.MethodName))
                {
                    var result = await ExtractMethodAsync(
                        context.FilePath,
                        context.StartLine,
                        context.StartColumn,
                        context.EndLine,
                        context.EndColumn,
                        context.MethodName,
                        cancellationToken);

                    if (result.Success && result.FileEdit != null)
                    {
                        edits.AddRange(result.FileEdit.Edits);
                    }
                }
                break;

            case "inline-method":
                var inlineResult = await InlineMethodAsync(
                    context.FilePath,
                    context.Line,
                    context.Column,
                    context.RemoveDefinition,
                    cancellationToken);

                if (inlineResult.Success && inlineResult.FileEdits.Count > 0)
                {
                    foreach (var fileEdit in inlineResult.FileEdits.Where(f => f.FilePath == context.FilePath))
                    {
                        edits.AddRange(fileEdit.Edits);
                    }
                }
                break;

            case "introduce-variable":
                if (!string.IsNullOrEmpty(context.VariableName))
                {
                    var result = await IntroduceVariableAsync(
                        context.FilePath,
                        context.StartLine,
                        context.StartColumn,
                        context.EndLine,
                        context.EndColumn,
                        context.VariableName,
                        context.VariableType,
                        context.ReplaceAll,
                        cancellationToken);

                    if (result.Success && result.FileEdit != null)
                    {
                        edits.AddRange(result.FileEdit.Edits);
                    }
                }
                break;

            case "generate-sub":
                // Generate a stub subroutine at the current location
                if (!string.IsNullOrEmpty(context.MethodName))
                {
                    edits.Add(new TextEdit
                    {
                        StartLine = context.Line + 1,
                        StartColumn = 0,
                        EndLine = context.Line + 1,
                        EndColumn = 0,
                        NewText = $"\n    Sub {context.MethodName}()\n        ' TODO: Implement\n    End Sub\n"
                    });
                }
                break;

            case "generate-function":
                if (!string.IsNullOrEmpty(context.MethodName))
                {
                    var returnType = context.VariableType ?? "Object";
                    edits.Add(new TextEdit
                    {
                        StartLine = context.Line + 1,
                        StartColumn = 0,
                        EndLine = context.Line + 1,
                        EndColumn = 0,
                        NewText = $"\n    Function {context.MethodName}() As {returnType}\n        ' TODO: Implement\n        Return Nothing\n    End Function\n"
                    });
                }
                break;

            default:
                // Unknown action - return empty
                break;
        }

        return edits.ToArray();
    }

    /// <summary>
    /// Context data for code actions containing position and refactoring parameters
    /// </summary>
    public class CodeActionContext
    {
        public string FilePath { get; set; } = "";
        public int Line { get; set; }
        public int Column { get; set; }
        public int StartLine { get; set; }
        public int StartColumn { get; set; }
        public int EndLine { get; set; }
        public int EndColumn { get; set; }
        public string? NewName { get; set; }
        public string? MethodName { get; set; }
        public string? VariableName { get; set; }
        public string? VariableType { get; set; }
        public bool ReplaceAll { get; set; }
        public bool RemoveDefinition { get; set; }
    }

    public async Task<MethodInfo?> GetMethodInfoAsync(string filePath, int line, int column, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n');

            if (line < 1 || line > lines.Length)
                return null;

            var lineText = lines[line - 1];
            var symbol = ExtractSymbolAtPosition(lineText, column);

            if (string.IsNullOrEmpty(symbol))
                return null;

            // Find the method definition
            var methodDef = await FindMethodDefinitionAsync(filePath, symbol, cancellationToken);
            if (methodDef == null)
                return null;

            // Find all call sites
            var references = await FindAllReferencesAsync(filePath, line, column, cancellationToken);
            var callSites = references.Where(r => r.Type == SymbolLocationType.Reference).ToList();

            return new MethodInfo
            {
                Name = methodDef.Name,
                FilePath = methodDef.FilePath,
                DefinitionLine = methodDef.DefinitionLine,
                DefinitionEndLine = methodDef.DefinitionEndLine,
                Body = methodDef.Body,
                Parameters = methodDef.Parameters,
                IsFunction = methodDef.IsFunction,
                ReturnType = methodDef.ReturnType,
                CallSiteCount = callSites.Count,
                CallSites = callSites
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<MethodInfo?> FindMethodDefinitionAsync(string filePath, string methodName, CancellationToken cancellationToken)
    {
        var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
        var lines = content.Split('\n');

        // Pattern to match Sub or Function definition
        var subPattern = new Regex($@"^\s*(Private|Public|Protected)?\s*(Sub|Function)\s+{Regex.Escape(methodName)}\s*\(([^)]*)\)(\s+As\s+(\w+))?", RegexOptions.IgnoreCase);

        for (var i = 0; i < lines.Length; i++)
        {
            var match = subPattern.Match(lines[i]);
            if (match.Success)
            {
                var isFunction = match.Groups[2].Value.Equals("Function", StringComparison.OrdinalIgnoreCase);
                var parameters = ParseParameters(match.Groups[3].Value);
                var returnType = match.Groups[5].Success ? match.Groups[5].Value : null;

                // Find the end of the method
                var endLine = FindEndOfMethod(lines, i, isFunction);

                // Extract the body (lines between definition and End Sub/Function)
                var bodyLines = new List<string>();
                for (var j = i + 1; j < endLine; j++)
                {
                    bodyLines.Add(lines[j]);
                }

                return new MethodInfo
                {
                    Name = methodName,
                    FilePath = filePath,
                    DefinitionLine = i + 1,
                    DefinitionEndLine = endLine + 1,
                    Body = string.Join("\n", bodyLines),
                    Parameters = parameters,
                    IsFunction = isFunction,
                    ReturnType = returnType
                };
            }
        }

        // Search in project files if not found in current file
        if (_projectService.CurrentProject != null)
        {
            var sourceFiles = _projectService.CurrentProject.GetSourceFiles();
            foreach (var file in sourceFiles)
            {
                var fullPath = Path.Combine(_projectService.CurrentProject.ProjectDirectory, file.Include);
                if (fullPath != filePath && File.Exists(fullPath))
                {
                    var result = await FindMethodDefinitionInFileAsync(fullPath, methodName, cancellationToken);
                    if (result != null)
                        return result;
                }
            }
        }

        return null;
    }

    private async Task<MethodInfo?> FindMethodDefinitionInFileAsync(string filePath, string methodName, CancellationToken cancellationToken)
    {
        var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
        var lines = content.Split('\n');

        var subPattern = new Regex($@"^\s*(Private|Public|Protected)?\s*(Sub|Function)\s+{Regex.Escape(methodName)}\s*\(([^)]*)\)(\s+As\s+(\w+))?", RegexOptions.IgnoreCase);

        for (var i = 0; i < lines.Length; i++)
        {
            var match = subPattern.Match(lines[i]);
            if (match.Success)
            {
                var isFunction = match.Groups[2].Value.Equals("Function", StringComparison.OrdinalIgnoreCase);
                var parameters = ParseParameters(match.Groups[3].Value);
                var returnType = match.Groups[5].Success ? match.Groups[5].Value : null;

                var endLine = FindEndOfMethod(lines, i, isFunction);

                var bodyLines = new List<string>();
                for (var j = i + 1; j < endLine; j++)
                {
                    bodyLines.Add(lines[j]);
                }

                return new MethodInfo
                {
                    Name = methodName,
                    FilePath = filePath,
                    DefinitionLine = i + 1,
                    DefinitionEndLine = endLine + 1,
                    Body = string.Join("\n", bodyLines),
                    Parameters = parameters,
                    IsFunction = isFunction,
                    ReturnType = returnType
                };
            }
        }

        return null;
    }

    private string[] ParseParameters(string paramString)
    {
        if (string.IsNullOrWhiteSpace(paramString))
            return Array.Empty<string>();

        return paramString.Split(',')
            .Select(p => p.Trim())
            .Where(p => !string.IsNullOrEmpty(p))
            .ToArray();
    }

    private int FindEndOfMethod(string[] lines, int startLine, bool isFunction)
    {
        var endKeyword = isFunction ? "End Function" : "End Sub";
        for (var i = startLine + 1; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith(endKeyword, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return lines.Length - 1;
    }

    public async Task<InlineMethodResult> InlineMethodAsync(string filePath, int line, int column, bool removeDefinition = false, CancellationToken cancellationToken = default)
    {
        try
        {
            // Get method info
            var methodInfo = await GetMethodInfoAsync(filePath, line, column, cancellationToken);
            if (methodInfo == null)
            {
                return new InlineMethodResult { Success = false, ErrorMessage = "Could not find method definition" };
            }

            if (methodInfo.CallSiteCount == 0)
            {
                return new InlineMethodResult { Success = false, ErrorMessage = "No call sites found for this method" };
            }

            // Check if method has parameters - if so, we need to handle argument substitution
            if (methodInfo.Parameters.Length > 0)
            {
                return new InlineMethodResult { Success = false, ErrorMessage = "Inline method with parameters is not yet supported" };
            }

            // Check if it's a function with return value
            if (methodInfo.IsFunction)
            {
                return new InlineMethodResult { Success = false, ErrorMessage = "Inline function is not yet supported" };
            }

            var fileEdits = new Dictionary<string, List<TextEdit>>();

            // Process each call site
            foreach (var callSite in methodInfo.CallSites)
            {
                var callSiteContent = await _fileService.ReadFileAsync(callSite.FilePath, cancellationToken);
                var callSiteLines = callSiteContent.Split('\n');

                // Get the line with the call
                var callLine = callSiteLines[callSite.Line - 1];

                // Get the indentation of the call
                var indent = new string(' ', callLine.TakeWhile(char.IsWhiteSpace).Count());

                // Prepare the inlined body with proper indentation
                var bodyLines = methodInfo.Body.Split('\n');
                var inlinedCode = string.Join("\n", bodyLines.Select(l =>
                {
                    var trimmed = l.TrimStart();
                    return string.IsNullOrWhiteSpace(trimmed) ? "" : indent + trimmed;
                }));

                // Check if the call is a complete statement (e.g., "MethodName()")
                var callPattern = new Regex($@"^\s*{Regex.Escape(methodInfo.Name)}\s*\(\s*\)\s*$", RegexOptions.IgnoreCase);
                if (callPattern.IsMatch(callLine))
                {
                    // Replace the entire line with the inlined body
                    if (!fileEdits.ContainsKey(callSite.FilePath))
                        fileEdits[callSite.FilePath] = new List<TextEdit>();

                    fileEdits[callSite.FilePath].Add(new TextEdit
                    {
                        StartLine = callSite.Line,
                        StartColumn = 1,
                        EndLine = callSite.Line,
                        EndColumn = callLine.Length + 1,
                        NewText = inlinedCode.TrimEnd()
                    });
                }
            }

            // Remove the method definition if requested
            if (removeDefinition && methodInfo.CallSiteCount > 0)
            {
                if (!fileEdits.ContainsKey(methodInfo.FilePath))
                    fileEdits[methodInfo.FilePath] = new List<TextEdit>();

                fileEdits[methodInfo.FilePath].Add(new TextEdit
                {
                    StartLine = methodInfo.DefinitionLine,
                    StartColumn = 1,
                    EndLine = methodInfo.DefinitionEndLine,
                    EndColumn = 1,
                    NewText = ""
                });
            }

            // Convert to FileEdit list
            var result = fileEdits.Select(kvp => new FileEdit
            {
                FilePath = kvp.Key,
                Edits = kvp.Value.OrderByDescending(e => e.StartLine).ThenByDescending(e => e.StartColumn).ToList()
            }).ToList();

            return new InlineMethodResult
            {
                Success = true,
                FileEdits = result,
                CallSitesInlined = methodInfo.CallSiteCount,
                DefinitionRemoved = removeDefinition
            };
        }
        catch (Exception ex)
        {
            return new InlineMethodResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<IntroduceVariableResult> IntroduceVariableAsync(string filePath, int startLine, int startColumn, int endLine, int endColumn, string variableName, string? variableType = null, bool replaceAll = false, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n').ToList();

            if (startLine < 1 || endLine > lines.Count)
            {
                return new IntroduceVariableResult { Success = false, ErrorMessage = "Invalid selection range" };
            }

            // Validate variable name
            if (!IsValidIdentifier(variableName))
            {
                return new IntroduceVariableResult { Success = false, ErrorMessage = "Invalid variable name" };
            }

            // Extract the selected expression
            string selectedExpression;
            if (startLine == endLine)
            {
                var line = lines[startLine - 1];
                var start = Math.Min(startColumn - 1, line.Length);
                var end = Math.Min(endColumn - 1, line.Length);
                selectedExpression = line.Substring(start, end - start);
            }
            else
            {
                // Multi-line selection
                var sb = new System.Text.StringBuilder();
                for (var i = startLine - 1; i < endLine; i++)
                {
                    if (i == startLine - 1)
                        sb.Append(lines[i].Substring(Math.Min(startColumn - 1, lines[i].Length)));
                    else if (i == endLine - 1)
                        sb.Append(lines[i].Substring(0, Math.Min(endColumn - 1, lines[i].Length)));
                    else
                        sb.Append(lines[i]);

                    if (i < endLine - 1)
                        sb.Append('\n');
                }
                selectedExpression = sb.ToString();
            }

            if (string.IsNullOrWhiteSpace(selectedExpression))
            {
                return new IntroduceVariableResult { Success = false, ErrorMessage = "No expression selected" };
            }

            // Infer type from expression if not provided
            var inferredType = variableType ?? InferTypeFromExpression(selectedExpression);

            // Get the indentation of the current line
            var currentLine = lines[startLine - 1];
            var indent = new string(' ', currentLine.TakeWhile(char.IsWhiteSpace).Count());

            // Create the variable declaration
            var declaration = inferredType != null
                ? $"{indent}Dim {variableName} As {inferredType} = {selectedExpression.Trim()}"
                : $"{indent}Dim {variableName} = {selectedExpression.Trim()}";

            var edits = new List<TextEdit>();
            var occurrencesReplaced = 0;

            if (replaceAll)
            {
                // Find all occurrences of the expression in the current method
                var methodBounds = FindCurrentMethodBounds(lines, startLine);
                var expressionPattern = Regex.Escape(selectedExpression.Trim());

                for (var i = methodBounds.Start; i <= methodBounds.End && i < lines.Count; i++)
                {
                    var lineText = lines[i];
                    var matches = Regex.Matches(lineText, expressionPattern);

                    foreach (Match match in matches.Cast<Match>().Reverse())
                    {
                        // Skip if this is the declaration line we're about to add
                        if (i == startLine - 1 && match.Index == startColumn - 1)
                        {
                            // This is the original selection - replace it
                            edits.Add(new TextEdit
                            {
                                StartLine = i + 1,
                                StartColumn = match.Index + 1,
                                EndLine = i + 1,
                                EndColumn = match.Index + match.Length + 1,
                                NewText = variableName
                            });
                            occurrencesReplaced++;
                        }
                        else if (i > startLine - 1 || (i == startLine - 1 && match.Index > startColumn - 1))
                        {
                            // Replace other occurrences after the declaration point
                            edits.Add(new TextEdit
                            {
                                StartLine = i + 1,
                                StartColumn = match.Index + 1,
                                EndLine = i + 1,
                                EndColumn = match.Index + match.Length + 1,
                                NewText = variableName
                            });
                            occurrencesReplaced++;
                        }
                    }
                }
            }
            else
            {
                // Just replace the selected expression
                edits.Add(new TextEdit
                {
                    StartLine = startLine,
                    StartColumn = startColumn,
                    EndLine = endLine,
                    EndColumn = endColumn,
                    NewText = variableName
                });
                occurrencesReplaced = 1;
            }

            // Add the variable declaration before the current statement
            // Find the start of the current statement (the line where selection starts)
            edits.Add(new TextEdit
            {
                StartLine = startLine,
                StartColumn = 1,
                EndLine = startLine,
                EndColumn = 1,
                NewText = declaration + "\n"
            });

            // Sort edits in reverse order for proper application
            edits = edits.OrderByDescending(e => e.StartLine).ThenByDescending(e => e.StartColumn).ToList();

            return new IntroduceVariableResult
            {
                Success = true,
                FileEdit = new FileEdit
                {
                    FilePath = filePath,
                    Edits = edits
                },
                OccurrencesReplaced = occurrencesReplaced,
                VariableName = variableName,
                InferredType = inferredType
            };
        }
        catch (Exception ex)
        {
            return new IntroduceVariableResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public async Task<MethodSignatureInfo?> GetSignatureInfoAsync(string filePath, int line, int column, CancellationToken cancellationToken = default)
    {
        try
        {
            var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
            var lines = content.Split('\n');

            if (line < 1 || line > lines.Length)
                return null;

            var lineText = lines[line - 1];
            var symbol = ExtractSymbolAtPosition(lineText, column);

            if (string.IsNullOrEmpty(symbol))
                return null;

            // Find the method definition
            var signatureInfo = await FindSignatureDefinitionAsync(filePath, symbol, cancellationToken);
            if (signatureInfo == null)
                return null;

            // Find all call sites
            var references = await FindAllReferencesAsync(filePath, line, column, cancellationToken);
            var callSites = references.Where(r => r.Type == SymbolLocationType.Reference).ToList();

            signatureInfo.CallSiteCount = callSites.Count;
            signatureInfo.CallSites = callSites;

            return signatureInfo;
        }
        catch
        {
            return null;
        }
    }

    private async Task<MethodSignatureInfo?> FindSignatureDefinitionAsync(string filePath, string methodName, CancellationToken cancellationToken)
    {
        var content = await _fileService.ReadFileAsync(filePath, cancellationToken);
        var lines = content.Split('\n');

        var result = ParseSignatureFromLines(lines, methodName, filePath);
        if (result != null)
            return result;

        // Search in project files if not found in current file
        if (_projectService.CurrentProject != null)
        {
            var sourceFiles = _projectService.CurrentProject.GetSourceFiles();
            foreach (var file in sourceFiles)
            {
                var fullPath = Path.Combine(_projectService.CurrentProject.ProjectDirectory, file.Include);
                if (fullPath != filePath && File.Exists(fullPath))
                {
                    var fileContent = await _fileService.ReadFileAsync(fullPath, cancellationToken);
                    var fileLines = fileContent.Split('\n');
                    result = ParseSignatureFromLines(fileLines, methodName, fullPath);
                    if (result != null)
                        return result;
                }
            }
        }

        return null;
    }

    private MethodSignatureInfo? ParseSignatureFromLines(string[] lines, string methodName, string filePath)
    {
        // Pattern to match Sub or Function definition with detailed parameter parsing
        var subPattern = new Regex($@"^\s*(Private|Public|Protected)?\s*(Shared\s+)?(Sub|Function)\s+{Regex.Escape(methodName)}\s*\(([^)]*)\)(\s+As\s+(\w+))?", RegexOptions.IgnoreCase);

        for (var i = 0; i < lines.Length; i++)
        {
            var match = subPattern.Match(lines[i]);
            if (match.Success)
            {
                var isFunction = match.Groups[3].Value.Equals("Function", StringComparison.OrdinalIgnoreCase);
                var parameters = ParseDetailedParameters(match.Groups[4].Value);
                var returnType = match.Groups[6].Success ? match.Groups[6].Value : null;

                // Find the end of the method
                var endLine = FindEndOfMethod(lines, i, isFunction);

                return new MethodSignatureInfo
                {
                    Name = methodName,
                    FilePath = filePath,
                    DefinitionLine = i + 1,
                    DefinitionEndLine = endLine + 1,
                    IsFunction = isFunction,
                    ReturnType = returnType,
                    Parameters = parameters
                };
            }
        }

        return null;
    }

    private List<MethodParameterInfo> ParseDetailedParameters(string paramString)
    {
        var parameters = new List<MethodParameterInfo>();

        if (string.IsNullOrWhiteSpace(paramString))
            return parameters;

        var paramParts = SplitParameters(paramString);

        for (var i = 0; i < paramParts.Count; i++)
        {
            var param = paramParts[i].Trim();
            if (string.IsNullOrEmpty(param))
                continue;

            var paramInfo = new MethodParameterInfo { OriginalIndex = i };

            // Check for ByRef/ByVal
            if (param.StartsWith("ByRef ", StringComparison.OrdinalIgnoreCase))
            {
                paramInfo.IsByRef = true;
                param = param.Substring(6).Trim();
            }
            else if (param.StartsWith("ByVal ", StringComparison.OrdinalIgnoreCase))
            {
                param = param.Substring(6).Trim();
            }

            // Check for Optional
            if (param.StartsWith("Optional ", StringComparison.OrdinalIgnoreCase))
            {
                paramInfo.IsOptional = true;
                param = param.Substring(9).Trim();
            }

            // Parse name, type, and default value
            // Format: name As Type = defaultValue
            var defaultMatch = Regex.Match(param, @"^(\w+)\s+As\s+(\w+)\s*=\s*(.+)$", RegexOptions.IgnoreCase);
            if (defaultMatch.Success)
            {
                paramInfo.Name = defaultMatch.Groups[1].Value;
                paramInfo.Type = defaultMatch.Groups[2].Value;
                paramInfo.DefaultValue = defaultMatch.Groups[3].Value.Trim();
                paramInfo.IsOptional = true;
            }
            else
            {
                // Format: name As Type
                var typeMatch = Regex.Match(param, @"^(\w+)\s+As\s+(\w+)$", RegexOptions.IgnoreCase);
                if (typeMatch.Success)
                {
                    paramInfo.Name = typeMatch.Groups[1].Value;
                    paramInfo.Type = typeMatch.Groups[2].Value;
                }
                else
                {
                    // Just name
                    paramInfo.Name = param.Split(' ')[0];
                }
            }

            parameters.Add(paramInfo);
        }

        return parameters;
    }

    private List<string> SplitParameters(string paramString)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var parenDepth = 0;

        foreach (var c in paramString)
        {
            if (c == '(')
                parenDepth++;
            else if (c == ')')
                parenDepth--;
            else if (c == ',' && parenDepth == 0)
            {
                result.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0)
            result.Add(current.ToString());

        return result;
    }

    public async Task<ChangeSignatureResult> ChangeSignatureAsync(string filePath, int line, int column, SignatureChange change, CancellationToken cancellationToken = default)
    {
        try
        {
            // Get signature info
            var signatureInfo = await GetSignatureInfoAsync(filePath, line, column, cancellationToken);
            if (signatureInfo == null)
            {
                return new ChangeSignatureResult { Success = false, ErrorMessage = "Could not find method definition" };
            }

            var fileEdits = new Dictionary<string, List<TextEdit>>();

            // Update the method definition
            await UpdateMethodDefinitionAsync(signatureInfo, change, fileEdits, cancellationToken);

            // Update all call sites
            var callSitesUpdated = await UpdateCallSitesAsync(signatureInfo, change, fileEdits, cancellationToken);

            // Convert to FileEdit list
            var result = fileEdits.Select(kvp => new FileEdit
            {
                FilePath = kvp.Key,
                Edits = kvp.Value.OrderByDescending(e => e.StartLine).ThenByDescending(e => e.StartColumn).ToList()
            }).ToList();

            return new ChangeSignatureResult
            {
                Success = true,
                FileEdits = result,
                CallSitesUpdated = callSitesUpdated
            };
        }
        catch (Exception ex)
        {
            return new ChangeSignatureResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    private async Task UpdateMethodDefinitionAsync(MethodSignatureInfo signatureInfo, SignatureChange change, Dictionary<string, List<TextEdit>> fileEdits, CancellationToken cancellationToken)
    {
        var content = await _fileService.ReadFileAsync(signatureInfo.FilePath, cancellationToken);
        var lines = content.Split('\n');
        var definitionLine = lines[signatureInfo.DefinitionLine - 1];

        // Build new parameter list
        var newParams = BuildNewParameterList(signatureInfo.Parameters, change.Parameters);
        var newParamString = string.Join(", ", newParams);

        // Determine method name (use new name if provided)
        var methodName = change.NewName ?? signatureInfo.Name;

        // Build the new signature line
        var indent = new string(' ', definitionLine.TakeWhile(char.IsWhiteSpace).Count());
        var accessModifier = ExtractAccessModifier(definitionLine);
        var sharedKeyword = definitionLine.Contains("Shared", StringComparison.OrdinalIgnoreCase) ? "Shared " : "";
        var methodKeyword = signatureInfo.IsFunction ? "Function" : "Sub";

        string newDefinition;
        if (signatureInfo.IsFunction)
        {
            var returnType = change.NewReturnType ?? signatureInfo.ReturnType ?? "Object";
            newDefinition = $"{indent}{accessModifier}{sharedKeyword}{methodKeyword} {methodName}({newParamString}) As {returnType}";
        }
        else
        {
            newDefinition = $"{indent}{accessModifier}{sharedKeyword}{methodKeyword} {methodName}({newParamString})";
        }

        if (!fileEdits.ContainsKey(signatureInfo.FilePath))
            fileEdits[signatureInfo.FilePath] = new List<TextEdit>();

        fileEdits[signatureInfo.FilePath].Add(new TextEdit
        {
            StartLine = signatureInfo.DefinitionLine,
            StartColumn = 1,
            EndLine = signatureInfo.DefinitionLine,
            EndColumn = definitionLine.Length + 1,
            NewText = newDefinition
        });

        // If method name changed, also update End Sub/Function
        if (change.NewName != null && change.NewName != signatureInfo.Name)
        {
            // Find and update the End Sub/Function line if it includes the method name
            // (BasicLang typically doesn't include method name in End Sub, but we check anyway)
        }
    }

    private string ExtractAccessModifier(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("Private ", StringComparison.OrdinalIgnoreCase))
            return "Private ";
        if (trimmed.StartsWith("Public ", StringComparison.OrdinalIgnoreCase))
            return "Public ";
        if (trimmed.StartsWith("Protected ", StringComparison.OrdinalIgnoreCase))
            return "Protected ";
        return "";
    }

    private List<string> BuildNewParameterList(List<MethodParameterInfo> originalParams, List<ParameterChange> changes)
    {
        var result = new List<string>();

        // Process parameters according to changes
        foreach (var change in changes.OrderBy(c => c.NewIndex))
        {
            if (change.Kind == ParameterChangeKind.Remove)
                continue;

            var paramStr = new System.Text.StringBuilder();

            if (change.IsByRef)
                paramStr.Append("ByRef ");
            else if (change.Kind != ParameterChangeKind.Add && originalParams.Any(p => p.OriginalIndex == change.OriginalIndex && !p.IsByRef))
                paramStr.Append("ByVal ");

            if (change.IsOptional)
                paramStr.Append("Optional ");

            paramStr.Append(change.Name);

            if (!string.IsNullOrEmpty(change.Type))
                paramStr.Append($" As {change.Type}");

            if (!string.IsNullOrEmpty(change.DefaultValue))
                paramStr.Append($" = {change.DefaultValue}");

            result.Add(paramStr.ToString());
        }

        return result;
    }

    private async Task<int> UpdateCallSitesAsync(MethodSignatureInfo signatureInfo, SignatureChange change, Dictionary<string, List<TextEdit>> fileEdits, CancellationToken cancellationToken)
    {
        var callSitesUpdated = 0;
        var oldName = signatureInfo.Name;
        var newName = change.NewName ?? oldName;

        foreach (var callSite in signatureInfo.CallSites)
        {
            var content = await _fileService.ReadFileAsync(callSite.FilePath, cancellationToken);
            var lines = content.Split('\n');

            if (callSite.Line < 1 || callSite.Line > lines.Length)
                continue;

            var callLine = lines[callSite.Line - 1];

            // Find the call and its arguments
            var callMatch = Regex.Match(callLine, $@"\b{Regex.Escape(oldName)}\s*\(([^)]*)\)", RegexOptions.IgnoreCase);
            if (!callMatch.Success)
                continue;

            var argsString = callMatch.Groups[1].Value;
            var originalArgs = SplitParameters(argsString);

            // Build new arguments list
            var newArgs = BuildNewArgumentsList(originalArgs, signatureInfo.Parameters, change.Parameters);
            var newArgsString = string.Join(", ", newArgs);

            // Build the new call
            var newCall = $"{newName}({newArgsString})";

            // Calculate the position of the call in the line
            var callStart = callMatch.Index;
            var callEnd = callMatch.Index + callMatch.Length;

            if (!fileEdits.ContainsKey(callSite.FilePath))
                fileEdits[callSite.FilePath] = new List<TextEdit>();

            fileEdits[callSite.FilePath].Add(new TextEdit
            {
                StartLine = callSite.Line,
                StartColumn = callStart + 1,
                EndLine = callSite.Line,
                EndColumn = callEnd + 1,
                NewText = newCall
            });

            callSitesUpdated++;
        }

        return callSitesUpdated;
    }

    private List<string> BuildNewArgumentsList(List<string> originalArgs, List<MethodParameterInfo> originalParams, List<ParameterChange> changes)
    {
        var result = new List<string>();

        foreach (var change in changes.OrderBy(c => c.NewIndex))
        {
            if (change.Kind == ParameterChangeKind.Remove)
                continue;

            if (change.Kind == ParameterChangeKind.Add)
            {
                // Use the default value for new parameters
                result.Add(change.DefaultValue ?? GetDefaultValueForType(change.Type));
            }
            else
            {
                // Keep or Modify - use the original argument at the original index
                if (change.OriginalIndex >= 0 && change.OriginalIndex < originalArgs.Count)
                {
                    result.Add(originalArgs[change.OriginalIndex].Trim());
                }
                else
                {
                    // Parameter was added or index is invalid
                    result.Add(change.DefaultValue ?? GetDefaultValueForType(change.Type));
                }
            }
        }

        return result;
    }

    private string GetDefaultValueForType(string? type)
    {
        if (string.IsNullOrEmpty(type))
            return "Nothing";

        return type.ToLowerInvariant() switch
        {
            "integer" or "int" or "long" or "short" or "byte" => "0",
            "single" or "double" or "decimal" => "0.0",
            "string" => "\"\"",
            "boolean" or "bool" => "False",
            "char" => "\"\"c",
            _ => "Nothing"
        };
    }

    private string? InferTypeFromExpression(string expression)
    {
        expression = expression.Trim();

        // String literals
        if (expression.StartsWith("\"") && expression.EndsWith("\""))
            return "String";

        // Integer literals
        if (int.TryParse(expression, out _))
            return "Integer";

        // Long literals
        if (expression.EndsWith("L", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(expression.TrimEnd('L', 'l'), out _))
            return "Long";

        // Double/Single literals
        if (expression.Contains('.') && double.TryParse(expression.TrimEnd('D', 'd', 'F', 'f'), out _))
        {
            if (expression.EndsWith("F", StringComparison.OrdinalIgnoreCase))
                return "Single";
            return "Double";
        }

        // Boolean literals
        if (expression.Equals("True", StringComparison.OrdinalIgnoreCase) ||
            expression.Equals("False", StringComparison.OrdinalIgnoreCase))
            return "Boolean";

        // Function calls - try to infer from common patterns
        if (expression.Contains("("))
        {
            var funcName = expression.Split('(')[0].Trim();
            switch (funcName.ToLowerInvariant())
            {
                case "len":
                case "instr":
                case "val":
                case "cint":
                case "abs":
                    return "Integer";
                case "mid":
                case "left":
                case "right":
                case "trim":
                case "ltrim":
                case "rtrim":
                case "ucase":
                case "lcase":
                case "str":
                case "cstr":
                    return "String";
                case "cdbl":
                case "sqrt":
                case "sin":
                case "cos":
                case "tan":
                    return "Double";
                case "cbool":
                    return "Boolean";
            }
        }

        // Cannot infer type
        return null;
    }

    private (int Start, int End) FindCurrentMethodBounds(List<string> lines, int currentLine)
    {
        var start = 0;
        var end = lines.Count - 1;

        // Find method start (Sub or Function declaration)
        for (var i = currentLine - 1; i >= 0; i--)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("Sub ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Function ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Private Sub ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Private Function ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Public Sub ", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Public Function ", StringComparison.OrdinalIgnoreCase))
            {
                start = i;
                break;
            }
        }

        // Find method end
        for (var i = currentLine - 1; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("End Sub", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("End Function", StringComparison.OrdinalIgnoreCase))
            {
                end = i;
                break;
            }
        }

        return (start, end);
    }

    private string ExtractSymbolAtPosition(string lineText, int column)
    {
        if (column < 1 || column > lineText.Length + 1)
            return "";

        var pos = column - 1;
        if (pos >= lineText.Length)
            pos = lineText.Length - 1;

        if (pos < 0 || !IsIdentifierChar(lineText[pos]))
            return "";

        // Find start of symbol
        var start = pos;
        while (start > 0 && IsIdentifierChar(lineText[start - 1]))
            start--;

        // Find end of symbol
        var end = pos;
        while (end < lineText.Length - 1 && IsIdentifierChar(lineText[end + 1]))
            end++;

        return lineText.Substring(start, end - start + 1);
    }

    private bool IsIdentifierChar(char c)
    {
        return char.IsLetterOrDigit(c) || c == '_';
    }

    private bool IsValidIdentifier(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        if (!char.IsLetter(name[0]) && name[0] != '_')
            return false;

        return name.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

}
