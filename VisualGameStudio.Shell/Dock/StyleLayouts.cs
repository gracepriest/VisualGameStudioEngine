using System.Collections.Generic;
using VisualGameStudio.Core.Models;

namespace VisualGameStudio.Shell.Dock;

/// <summary>
/// The current project's arrangement for each IDE style (spec §5.5). The live layout is kept here for the style
/// being left when the style changes, and the whole set goes into <see cref="WorkspaceStateModel"/> on save.
/// </summary>
public sealed class StyleLayouts
{
    private readonly Dictionary<string, DockNode> _byStyle = new(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>Replaces everything with <paramref name="state"/>'s. A file from before styles holds only Modern's.</summary>
    public void Load(WorkspaceStateModel? state)
    {
        _byStyle.Clear();
        if (state?.LayoutsByStyle != null)
        {
            foreach (var (id, node) in state.LayoutsByStyle)
            {
                if (node != null) _byStyle[id] = node;
            }
        }

        if (state?.DockLayout != null && !_byStyle.ContainsKey(IdeStyle.Modern.Id))
        {
            _byStyle[IdeStyle.Modern.Id] = state.DockLayout;
        }
    }

    public DockNode? For(IdeStyle style) => _byStyle.TryGetValue(style.Id, out var node) ? node : null;

    /// <summary>Keeps <paramref name="node"/> as <paramref name="style"/>'s; null forgets it (Reset Layout).</summary>
    public void Remember(IdeStyle style, DockNode? node)
    {
        if (node == null) _byStyle.Remove(style.Id);
        else _byStyle[style.Id] = node;
    }

    /// <summary>
    /// Re-arranges for a style change, in the spec's order: keep the arrangement being left, then build the new
    /// style's (its remembered one, else its default) and move the open tabs into it. The caller has already applied
    /// the style itself, so the new tree is built with the new classes on the window.
    /// </summary>
    public global::Dock.Model.Controls.IRootDock SwitchTo(DockFactory factory, IdeStyle from, IdeStyle to)
    {
        Remember(from, factory.SerializeCurrentLayout());
        factory.Preset = LayoutPreset.For(to);
        return factory.ArrangeKeepingDocuments(For(to));
    }

    public void WriteTo(WorkspaceStateModel state)
    {
        state.LayoutsByStyle = _byStyle.Count == 0 ? null : new Dictionary<string, DockNode>(_byStyle);
        state.DockLayout = For(IdeStyle.Modern);
    }
}