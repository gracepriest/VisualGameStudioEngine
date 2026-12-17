using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace VisualGameStudio.Shell.Views.Controls;

/// <summary>
/// The icon on a Workspace tab (Workbench 6, plan Task 4.4). Dock gives each tool tab an icon slot whose content is the
/// tool; SkinStyles.axaml fills it with this control, which knows the five Workspace views. A tool without an icon (the
/// output tabs) shows nothing and keeps its name. A tab with an icon is marked <c>iconTab</c>, and the style shows the
/// name only on the chosen one, as Visual C++ 6 did.
/// </summary>
public sealed class ToolTabIcon : Image
{
    public const string TabClass = "iconTab";

    /// <summary>Tool id → icon resource: Files, Search, Git, Debug, Add-ins. The same drawings as the activity bar.</summary>
    public static IReadOnlyDictionary<string, string> Icons { get; } = new Dictionary<string, string>
    {
        ["SolutionExplorer"] = "IconFolder",
        ["FindInFiles"] = "IconSearch",
        ["GitChanges"] = "IconGit",
        ["Breakpoints"] = "IconDebug",
        ["Extensions"] = "IconExtensions",
    };

    public ToolTabIcon()
    {
        Width = 16;
        Height = 16;
        // Resources can arrive after this control does (a theme change re-merges them).
        ResourcesChanged += (_, _) => Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Image);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The tab may be re-used for another tool, or keep living without this icon (another style's template).
        Tab()?.Classes.Remove(TabClass);
        base.OnDetachedFromVisualTree(e);
    }

    private void Refresh()
    {
        Source = DataContext is IDockable { Id: { } id } && Icons.TryGetValue(id, out var key)
            && this.TryFindResource(key, out var found) ? found as IImage : null;
        IsVisible = Source != null;
        Tab()?.Classes.Set(TabClass, Source != null);
    }

    private ToolTabStripItem? Tab() => this.FindAncestorOfType<ToolTabStripItem>();
}