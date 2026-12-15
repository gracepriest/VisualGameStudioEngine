namespace VisualGameStudio.Shell;

/// <summary>How a style draws things. Independent of the colour theme.</summary>
public enum IdeSkin { Modern, Bevel, Flat }

/// <summary>
/// One selectable look for the IDE. <see cref="All"/> is the only list of styles: Settings, the palette and
/// the tests read it, and IdeStyleMenuTests pins the View menu to it. A style is listed only once it is built.
/// </summary>
public sealed record IdeStyle(string Id, string DisplayName, IdeSkin Skin, bool IsCompact)
{
    public static readonly IdeStyle Modern = new("modern", "Modern", IdeSkin.Modern, IsCompact: false);
    public static readonly IdeStyle Workbench6 = new("workbench6", "Workbench 6", IdeSkin.Bevel, IsCompact: true);

    // ⚠ Must stay below the fields it lists: static fields initialize in text order.
    public static IReadOnlyList<IdeStyle> All { get; } = new[] { Modern, Workbench6 };

    /// <summary>Unknown ids (an older build, a typo in settings.json) fall back to Modern.</summary>
    public static IdeStyle FromId(string? id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Modern;
}
