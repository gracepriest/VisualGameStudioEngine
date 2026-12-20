using System;
using System.Collections.Generic;
using System.Linq;

namespace VisualGameStudio.Shell.Dock;

/// <summary>
/// Where a style puts the tools: which ones each region starts with, in what order, and where a closed one goes back
/// to. A description, not code — <see cref="DockFactory"/> builds the tree from it (spec §5.4, plan Task 4.2).
/// The dock ids the code relies on (<c>LeftTools</c>, <c>BottomLeftTools</c>, <c>BottomRightTools</c>,
/// <c>DocumentDock</c>, <c>MainArea</c>) mean the same thing in every preset. A right-hand region
/// (<c>RightDock</c>: <c>RightTopTools</c> above <c>RightBottomTools</c>) exists only in a preset that starts tools
/// there, or once a tool whose home is there is opened.
/// </summary>
public sealed class LayoutPreset
{
    private readonly IReadOnlyDictionary<string, string> _homes;

    private LayoutPreset(string name, bool hasActivityBar, string[] leftTools, string[] bottomTools,
        IReadOnlyDictionary<string, string> homes, string[]? rightTopTools = null, string[]? rightBottomTools = null)
    {
        Name = name;
        HasActivityBar = hasActivityBar;
        LeftTools = leftTools;
        BottomTools = bottomTools;
        RightTopTools = rightTopTools ?? Array.Empty<string>();
        RightBottomTools = rightBottomTools ?? Array.Empty<string>();
        _homes = homes;
    }

    public string Name { get; }

    /// <summary>VS Code's icon strip at the far left. Workbench 6 has none: its Workspace tabs do that job.</summary>
    public bool HasActivityBar { get; }

    /// <summary>The tools <c>LeftTools</c> starts with, in tab order; the first is the active one.</summary>
    public IReadOnlyList<string> LeftTools { get; }

    /// <summary>The tools <c>BottomLeftTools</c> starts with, in tab order; the first is the active one.</summary>
    public IReadOnlyList<string> BottomTools { get; }

    /// <summary>The tools <c>RightTopTools</c> starts with. Empty: the preset starts with no right-hand region.</summary>
    public IReadOnlyList<string> RightTopTools { get; }

    /// <summary>The tools <c>RightBottomTools</c> starts with.</summary>
    public IReadOnlyList<string> RightBottomTools { get; }

    /// <summary>Opens the Toolbox and Properties windows while a form is active and puts them away after (Workbench 6,
    /// plan Task 4.3). Only the ones it opened: a window the user opened stays.</summary>
    public bool ShowsDesignerToolsWithAForm { get; private init; }

    /// <summary>The tool dock a closed tool reopens into, or null for a tool this preset does not know.</summary>
    public string? HomeOf(string toolId) => _homes.TryGetValue(toolId, out var home) ? home : null;

    /// <summary>The tools that live with the debugger, closed again when a debug session ends.</summary>
    public IEnumerable<string> DebugTools => _homes.Where(kv => kv.Value == "BottomRightTools").Select(kv => kv.Key);

    public override string ToString() => Name;

    /// <summary>Today's arrangement, exactly (pinned by <c>LayoutPresetTests.ModernsDefaultTree_IsTodaysTree</c>).</summary>
    public static LayoutPreset Modern { get; } = new(
        "Modern", hasActivityBar: true,
        new[] { "SolutionExplorer", "GitChanges", "GitBranches", "GitStash", "GitBlame", "Timeline", "DocumentOutline", "Bookmarks", "Extensions" },
        new[] { "Output", "ErrorList", "Problems", "Terminal", "FindInFiles", "CallHierarchy" },
        Homes());

    /// <summary>
    /// One Workspace window at the left whose tabs are VS Code's views: Files, Search, Git, Debug (Breakpoints, which
    /// outlives a debug session) and Add-ins. The run-time debug windows keep their place at the bottom right.
    /// </summary>
    public static LayoutPreset Workbench6 { get; } = new(
        "Workbench 6", hasActivityBar: false,
        new[] { "SolutionExplorer", "FindInFiles", "GitChanges", "Breakpoints", "Extensions" },
        new[] { "Output", "ErrorList", "Problems", "Terminal", "CallHierarchy" },
        Homes(("FindInFiles", "LeftTools"), ("Breakpoints", "LeftTools")))
    {
        ShowsDesignerToolsWithAForm = true
    };

    /// <summary>
    /// Visual Basic 6: the Toolbox at the left, the Project window above Properties at the right, output at the bottom.
    /// No activity bar and no side bar: Search, Git and Extensions are ordinary tool windows at the bottom (spec §3).
    /// </summary>
    public static LayoutPreset VisualBasic6 { get; } = new(
        "Visual Basic 6", hasActivityBar: false,
        new[] { "Toolbox" },
        new[] { "Output", "ErrorList", "Problems", "Terminal", "FindInFiles", "CallHierarchy" },
        Homes(("SolutionExplorer", "RightTopTools"), ("DocumentOutline", "RightTopTools"), ("Bookmarks", "RightTopTools"),
            ("GitChanges", "BottomLeftTools"), ("GitBranches", "BottomLeftTools"), ("GitStash", "BottomLeftTools"),
            ("GitBlame", "BottomLeftTools"), ("Timeline", "BottomLeftTools"), ("Extensions", "BottomLeftTools")),
        rightTopTools: new[] { "SolutionExplorer" },
        rightBottomTools: new[] { "Properties" });

    public static LayoutPreset For(IdeStyle style) =>
        style == IdeStyle.Workbench6 ? Workbench6 : style == IdeStyle.VisualBasic6 ? VisualBasic6 : Modern;

    /// <summary>Today's homes, with <paramref name="moves"/> applied.</summary>
    private static IReadOnlyDictionary<string, string> Homes(params (string Tool, string Home)[] moves)
    {
        var homes = new Dictionary<string, string>
        {
            // Left sidebar
            ["SolutionExplorer"] = "LeftTools",
            ["GitChanges"] = "LeftTools",
            ["GitBranches"] = "LeftTools",
            ["GitStash"] = "LeftTools",
            ["GitBlame"] = "LeftTools",
            ["Timeline"] = "LeftTools",
            ["DocumentOutline"] = "LeftTools",
            ["Bookmarks"] = "LeftTools",
            ["Extensions"] = "LeftTools",
            // The form designer's windows (plan Task 4.3), where Visual Studio and Visual Basic 6 keep them
            ["Toolbox"] = "LeftTools",
            ["Properties"] = "RightBottomTools",
            // Bottom-left group (general tools)
            ["Output"] = "BottomLeftTools",
            ["ErrorList"] = "BottomLeftTools",
            ["Problems"] = "BottomLeftTools",
            ["Terminal"] = "BottomLeftTools",
            ["FindInFiles"] = "BottomLeftTools",
            ["CallHierarchy"] = "BottomLeftTools",
            // Bottom-right group (debug tools)
            ["CallStack"] = "BottomRightTools",
            ["Variables"] = "BottomRightTools",
            ["Breakpoints"] = "BottomRightTools",
            ["Watch"] = "BottomRightTools",
            ["ImmediateWindow"] = "BottomRightTools",
            ["DebugConsole"] = "BottomRightTools",
            ["Threads"] = "BottomRightTools",
        };
        foreach (var (tool, home) in moves) homes[tool] = home;
        return homes;
    }
}
