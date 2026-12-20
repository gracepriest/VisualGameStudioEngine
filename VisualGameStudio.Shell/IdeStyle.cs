namespace VisualGameStudio.Shell;

/// <summary>How a style draws things. Independent of the colour theme.</summary>
public enum IdeSkin { Modern, Bevel, Flat }

/// <summary>Which New Project window a style opens (spec §3). <c>Views.Dialogs.NewProjectWindows</c> makes each one.</summary>
public enum NewProjectWindow
{
    /// <summary>Today's step-by-step wizard.</summary>
    Wizard,
    /// <summary>Visual C++ 6's File ▸ New: tabs, the list at the left, the settings at the right.</summary>
    VisualCpp6,
    /// <summary>Visual Basic 6's New Project: a banner, tabs, large icons, the settings under them.</summary>
    VisualBasic6,
    /// <summary>Code::Blocks': kinds, a category, large icons or a list, Go, then a second page.</summary>
    CodeBlocks
}

/// <summary>
/// One selectable look for the IDE. <see cref="All"/> is the only list of styles: Settings, the palette and
/// the tests read it, and IdeStyleMenuTests pins the View menu to it. A style is listed only once it is built.
/// </summary>
/// <param name="NewProject">Its New Project window. No default: a new style must say which one it opens.</param>
/// <param name="ToolboxAsIcons">The docked Toolbox is a grid of tiles, as Visual Basic 6's was, not a list.</param>
public sealed record IdeStyle(string Id, string DisplayName, IdeSkin Skin, bool IsCompact, NewProjectWindow NewProject,
    bool ToolboxAsIcons = false)
{
    public static readonly IdeStyle Modern = new("modern", "Modern", IdeSkin.Modern, IsCompact: false, NewProjectWindow.Wizard);
    public static readonly IdeStyle Workbench6 = new("workbench6", "Workbench 6", IdeSkin.Bevel, IsCompact: true, NewProjectWindow.VisualCpp6);
    public static readonly IdeStyle VisualBasic6 = new("vb6", "Visual Basic 6", IdeSkin.Bevel, IsCompact: true, NewProjectWindow.VisualBasic6,
        ToolboxAsIcons: true);
    /// <summary>Today's arrangement and activity bar, with the icon toolbar, small type and thin flat lines.</summary>
    public static readonly IdeStyle Classic = new("classic", "Classic finish", IdeSkin.Flat, IsCompact: true, NewProjectWindow.CodeBlocks);

    // ⚠ Must stay below the fields it lists: static fields initialize in text order.
    public static IReadOnlyList<IdeStyle> All { get; } = new[] { Modern, Workbench6, VisualBasic6, Classic };

    /// <summary>What a new install shows: no style saved yet (Phase 8). A user who chose one keeps it.</summary>
    public static IdeStyle Default => Workbench6;

    /// <summary>
    /// No id at all is a new install, which gets <see cref="Default"/>. ⛔ An id this build does not know (a newer
    /// build's style, a typo in settings.json) still falls back to Modern, never to the new default.
    /// </summary>
    public static IdeStyle FromId(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? Default
            : All.FirstOrDefault(s => string.Equals(s.Id, id.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Modern;
}
