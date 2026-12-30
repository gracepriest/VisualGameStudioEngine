using Avalonia.Controls;
using VisualGameStudio.Shell.ViewModels.Panels;

namespace VisualGameStudio.Shell.Views.Panels;

public partial class ExtensionsView : UserControl
{
    public ExtensionsView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as ExtensionsViewModel)?.OnShown();
    }
}
