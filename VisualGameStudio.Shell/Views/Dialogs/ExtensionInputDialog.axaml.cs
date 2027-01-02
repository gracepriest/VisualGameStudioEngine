using Avalonia.Controls;
using Avalonia.Interactivity;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>Closes with the text, or with null.</summary>
public partial class ExtensionInputDialog : Window
{
    private readonly ExtensionInputViewModel? _input;

    public ExtensionInputDialog()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    public ExtensionInputDialog(ExtensionInputViewModel input) : this()
    {
        _input = input;
        DataContext = input;
    }

    private async void OnOk(object? sender, RoutedEventArgs e)
    {
        if (_input != null && await _input.CheckAsync()) Close(_input.Value);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
