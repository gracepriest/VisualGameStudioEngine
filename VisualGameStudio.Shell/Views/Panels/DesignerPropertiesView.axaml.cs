using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using VisualGameStudio.Shell.ViewModels.Designer;

namespace VisualGameStudio.Shell.Views.Panels;

/// <summary>The docked Properties window.</summary>
public partial class DesignerPropertiesView : UserControl
{
    private IDisposable? _shown;

    public DesignerPropertiesView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shown ??= DesignerDocking.Show(toolbox: false);
        // ⛔ Bound only while on screen. The tools view model outlives this view (a new view comes with every reopened
        // window), and the grid view subscribes to the grid it shows: a view left bound after it is gone would follow
        // every later form and revert its cells too.
        PropertyGridView.Bind(DataContextProperty, new Binding("Form.PropertyGrid"));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        PropertyGridView.DataContext = null; // a local null, so it does not inherit the tools view model instead
        _shown?.Dispose();
        _shown = null;
        base.OnDetachedFromVisualTree(e);
    }
}
