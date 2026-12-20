using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Shell.Views.Documents;

public partial class WelcomeDocumentView : UserControl
{
    public WelcomeDocumentView()
    {
        InitializeComponent();

        // Resolve ViewModel from DI if not already set
        if (DataContext == null)
        {
            try
            {
                DataContext = App.Services?.GetService<WelcomeDocumentViewModel>();
            }
            catch
            {
                // Design-time or service not available
            }
        }
    }

    /// <summary>The page is on screen: only now may the one-time style offer be shown and remembered.</summary>
    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        (DataContext as WelcomeDocumentViewModel)?.OnStartPageShown();
    }
}
