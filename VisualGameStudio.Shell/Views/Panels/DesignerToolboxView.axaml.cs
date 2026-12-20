using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using VisualGameStudio.Shell.ViewModels.Designer;

namespace VisualGameStudio.Shell.Views.Panels;

/// <summary>The docked Toolbox window. Visual Basic 6 draws it as a grid of tiles.</summary>
public partial class DesignerToolboxView : UserControl
{
    private IDisposable? _shown;

    public DesignerToolboxView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shown ??= DesignerDocking.Show(toolbox: true);
        // Bound only while on screen, as the Properties window is (see DesignerPropertiesView).
        ToolboxView.Bind(DataContextProperty, new Binding("Form.Toolbox"));
        StyleManager.StyleChanged += OnStyleChanged;
        FollowStyle();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StyleManager.StyleChanged -= OnStyleChanged;
        ToolboxView.DataContext = null;
        _shown?.Dispose();
        _shown = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnStyleChanged(object? sender, IdeStyle style) => FollowStyle();

    private void FollowStyle() => ToolboxView.ShowAsIcons = StyleManager.Current.ToolboxAsIcons;
}
