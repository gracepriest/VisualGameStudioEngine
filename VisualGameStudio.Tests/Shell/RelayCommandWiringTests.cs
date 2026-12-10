using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The repo's #1 documented AI-failure mode is a command nobody binds: the toolkit generates an
/// <c>XxxCommand</c> property from a <c>[RelayCommand]</c> method and nothing in a shipping build
/// consumes it — a menu item that cannot exist, a button that can never fire, all green builds
/// throughout (CLAUDE.md: "A thing with no caller is the failure mode here"). This fixture pins
/// both halves of that failure:
///
/// <list type="number">
/// <item><b>Adjacency</b> — a doc comment between <c>[RelayCommand]</c> and the method it was
/// written for re-targets the attribute to the NEXT declaration (an intervening doc comment is
/// trivia). The intended method then has no command and another method has a command named after
/// the wrong thing, and the only symptom is a menu item that cannot exist.</item>
/// <item><b>Binding</b> — every generated <c>XxxCommand</c> must be consumed by a view (AXAML or
/// code-behind) or a documented allowlist entry. A command that appears nowhere is unreachable in
/// a shipping build.</item>
/// </list>
/// </summary>
[TestFixture]
public class RelayCommandWiringTests
{
    private static readonly string[] AllowlistedCommands =
    {
        // Commands wired by code, not markup. Each entry must say WHY it is code-only.
        // None yet — the list starts empty and grows only with a written justification.
    };

    /// <summary>
    /// Dead commands found by <see cref="EveryRelayCommand_IsBoundSomewhereInAShippingView"/> on
    /// 2026-12-10 when the gate was introduced. Each name appears in NO markup, code-behind or
    /// ViewModel source under VisualGameStudio.Shell — unreachable in a shipping build.
    /// They are pinned here (not silently ignored) so wiring one (or deleting it) is a one-line
    /// allowlist removal that re-gates the rest. Known clusters: TabStripControl's split-editor
    /// buttons are literal `// TODO` stubs; the diff view binds only CanStageHunks/CanUnstageHunks
    /// visibility (no stage/unstage/revert control); GitChangesViewModel's whole action surface is
    /// unwired; the main window's View menu lost SideBar/Panel/layout/navigation bindings.
    /// </summary>
    private static readonly string[] DeadCommandsPinnedUntilWired =
    {
        // MainWindowViewModel — menu/toolbar actions with no binding in MainWindow.axaml.
        "CompareActiveFileWithCommand",
        "CompareWithClipboardCommand",
        "CompareWithSavedCommand",
        "ToggleSideBarCommand",
        "TogglePanelCommand",
        "SplitEditorRightCommand",
        "SplitEditorDownCommand",
        "SingleEditorLayoutCommand",
        "TwoColumnsLayoutCommand",
        "GridLayoutCommand",
        "NavigateBackCommand",
        "NavigateForwardCommand",
        // TabManagerViewModel — tab-strip shortcuts (TabStripControl has TODO stub handlers).
        "NextTabCommand",
        "PreviousTabCommand",
        "SwitchToTabByPositionCommand",
        // CodeEditorDocumentViewModel — designer multi-selection toolbar actions.
        "ArrangeCommand",
        "BringToFrontCommand",
        "SendToBackCommand",
        "ToggleSplitViewCommand",
        // StatusBar pickers.
        "ClosePickersCommand",
        // New-project wizard: selection commands (list selection is handled by events).
        "SelectSolutionTypeCommand",
        "SelectTemplateCommand",
        // Diff viewer: no stage/unstage/revert control in DiffViewerView.
        "StageHunkCommand",
        "UnstageHunkCommand",
        "RevertHunkCommand",
        // Exception settings dialog.
        "AddCustomExceptionCommand",
        "RemoveCustomExceptionCommand",
        // FindReplaceViewModel: the view binds FindNextMatchCommand instead.
        "FindNextCommand",
        // Settings: workspace overrides list.
        "RemoveWorkspaceOverrideCommand",
        // Bookmarks panel.
        "RefreshBookmarksCommand",
        // Problems panel — the toolbar toggles bind two-way to ShowErrors/ShowWarnings/
        // ShowInfo/IsGroupedByFile/IsFilterByCurrentFile (with the partial On*Changed refresh
        // hooks), so their duplicate [RelayCommand]s were DELETED 2026-12-10. These remain
        // unwired actions with no UI home yet (no row context menu):
        "ClearProblemsCommand",
        "CopyMessageCommand",
        "NavigateToProblemCommand",
        "ShowAllFilesCommand",
        "FilterByCurrentFileCommand",
        // Solution explorer — inline item creation / history / filter surface.
        "AddExistingProjectAsync_SolutionCommand",
        "CancelNewItemCommand",
        "ConfirmNewItemCommand",
        "FindInFolderCommand",
        "OpenToSideCommand",
        "ShowFileHistoryCommand",
        "StartInlineNewFileCommand",
        "StartInlineNewFolderCommand",
        "SwitchToEditorCommand",
        "ToggleFilterCommand",
        // Git changes — the whole action surface.
        "ApplyCommitPrefixCommand",
        "CheckoutBranchCommand",
        "CloseLogViewerCommand",
        "DiscardAllChangesCommand",
        "ShowGitLogCommand",
        "ShowGitLogForFileCommand",
        "ToggleAmendModeCommand",
        "ToggleCommitPrefixMenuCommand",
        "UndoLastCommitCommand",
        // Call hierarchy / type hierarchy / outline / find-in-files / terminal / timeline / watch / blame.
        "NavigateToCallSiteCommand",
        "ExpandItemCommand",
        "ToggleSortCommand",
        "NavigateToMatchCommand",
        "ToggleRegexCommand",
        "ToggleCaseCommand",
        "ToggleWholeWordCommand",
        "TogglePreserveCaseCommand",
        "LoadBlameCommand",
        "SetFocusedPaneCommand",
        "LoadTimelineCommand",
        "SwitchToSubtypesCommand",
        "SwitchToSupertypesCommand",
        "CommitEditCommand",
    };

    [Test]
    public void EveryRelayCommand_SitsDirectlyOnItsMethod()
    {
        var violations = new List<string>();
        foreach (var file in ShellSourceFiles())
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (!line.StartsWith("[RelayCommand", StringComparison.Ordinal)) continue;

                // The method (or another attribute) must be the next non-blank line. A
                // comment in between re-targets the attribute to a different declaration.
                for (int j = i + 1; j < lines.Length; j++)
                {
                    var next = lines[j].Trim();
                    if (next.Length == 0) continue;
                    if (next.StartsWith("///", StringComparison.Ordinal)
                        || next.StartsWith("//", StringComparison.Ordinal)
                        || next.StartsWith("'''", StringComparison.Ordinal))
                    {
                        violations.Add($"{Path.GetFileName(file)}:{j + 1}: {next.TrimStart('/', ' ')}");
                    }
                    break;
                }
            }
        }

        Assert.That(violations, Is.Empty,
            "[RelayCommand] must sit directly on its method (a comment between the attribute and "
            + "the declaration re-targets the attribute):\n" + string.Join("\n", violations));
    }

    [Test]
    public void EveryRelayCommand_IsBoundSomewhereInAShippingView()
    {
        var shell = FindRepoRoot();
        Assert.That(shell, Is.Not.Null, "repo root not found from the test base directory");
        var shellDir = Path.Combine(shell!, "VisualGameStudio.Shell");
        Assert.That(Directory.Exists(shellDir), Is.True);

        // Every AXAML, code-behind and ViewModel source under Shell — the whole search space a
        // binding can live in (views AND user controls; panels live under Controls/).
        var bindableFiles = Directory.EnumerateFiles(shellDir, "*.axaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(shellDir, "*.axaml.cs", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(shellDir, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)
            .ToList();
        var haystack = string.Join("\n", bindableFiles);

        var dead = new List<string>();
        foreach (var file in Directory.EnumerateFiles(shellDir, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (!line.StartsWith("[RelayCommand", StringComparison.Ordinal)) continue;

                // The command name comes from the method the attribute is actually on.
                var methodName = MethodNameAfter(lines, i);
                if (methodName == null) continue;
                // CommunityToolkit.Mvvm strips a trailing "Async" when generating the
                // command property name: StartDebuggingAsync -> StartDebuggingCommand.
                var commandName = (methodName.EndsWith("Async", StringComparison.Ordinal)
                        && methodName.Length > 5 ? methodName[..^5] : methodName)
                    + "Command";

                if (AllowlistedCommands.Contains(commandName)) continue;
                if (DeadCommandsPinnedUntilWired.Contains(commandName)) continue;
                // The attribute's own file does not contain the generated property name
                // (it is source-generated), so a hit must come from a consumer.
                if (haystack.Replace(File.ReadAllText(file), "").Contains(commandName)) continue;

                dead.Add($"{Path.GetFileName(file)}:{i + 1} {commandName}");
            }
        }

        Assert.That(dead, Is.Empty,
            "these [RelayCommand]s generate commands no AXAML or code-behind binds (unreachable in "
            + "a shipping build — bind them or justify them in RelayCommandWiringTests.AllowlistedCommands):\n"
            + string.Join("\n", dead));
    }

    /// <summary>The method the attribute after <paramref name="attributeLine"/> is on, or null.</summary>
    private static string? MethodNameAfter(string[] lines, int attributeLine)
    {
        for (int j = attributeLine + 1; j < lines.Length; j++)
        {
            var next = lines[j].Trim();
            if (next.Length == 0) continue;
            if (next.StartsWith("//", StringComparison.Ordinal)
                || next.StartsWith("'''", StringComparison.Ordinal)) continue;
            if (next.StartsWith("[", StringComparison.Ordinal)) continue; // stacked attributes

            // A method declaration: the LAST identifier before the FIRST '(' (the name — not
            // the return type, modifiers, or a lambda body after `=>`).
            var paren = next.IndexOf('(');
            var head = paren >= 0 ? next[..paren] : next;
            var matches = Regex.Matches(head, @"\b[A-Za-z_][A-Za-z0-9_]*\s*$");
            if (matches.Count == 0) return null;
            return matches[^1].Value.Trim();
        }
        return null;
    }

    private static IEnumerable<string> ShellSourceFiles()
    {
        var root = FindRepoRoot();
        if (root == null) return Enumerable.Empty<string>();
        return Directory.EnumerateFiles(
            Path.Combine(root, "VisualGameStudio.Shell"), "*.cs", SearchOption.AllDirectories);
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "VisualGameStudio.Shell"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }
}
