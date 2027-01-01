using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using VisualGameStudio.Shell.ViewModels.Panels;

namespace VisualGameStudio.Shell.Views.Panels;

public partial class TreeViewPanel : UserControl
{
    private TreeViewPanelViewModel? _shown;

    public TreeViewPanel()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Show(this.IsAttachedToVisualTree() ? DataContext as TreeViewPanelViewModel : null);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Show(DataContext as TreeViewPanelViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Show(null);
    }

    private void Show(TreeViewPanelViewModel? tree)
    {
        if (tree == _shown) return;
        _ = _shown?.SetVisibleAsync(false);
        _shown = tree;
        if (tree == null) return;

        _ = tree.SetVisibleAsync(true);
        if (!tree.WasLoaded) _ = tree.LoadRootItemsAsync();
    }

    /// <summary>One click runs a row's command, as in VS Code. A click on the arrow only opens the row.</summary>
    private void OnTreeViewTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestorOfType<ToggleButton>(includeSelf: true) != null) return;
        if (source is StyledElement { DataContext: TreeViewItemViewModel item }) _shown?.ItemClickedCommand.Execute(item);
    }
}
