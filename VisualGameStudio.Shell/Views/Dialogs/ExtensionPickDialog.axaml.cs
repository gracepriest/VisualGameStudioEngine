using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>Closes with the places picked, or with null.</summary>
public partial class ExtensionPickDialog : Window
{
    private readonly ExtensionPickViewModel? _pick;

    public ExtensionPickDialog()
    {
        InitializeComponent();
        // Before the text box, which would take the arrow keys for itself.
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Opened += (_, _) => FilterBox.Focus();
    }

    public ExtensionPickDialog(ExtensionPickViewModel pick) : this()
    {
        _pick = pick;
        DataContext = pick;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down: _pick?.Move(1); break;
            case Key.Up: _pick?.Move(-1); break;
            case Key.Enter: Accept(); break;
            case Key.Escape: Close(null); break;
            case Key.Space when e.Source is not TextBox && _pick is { CanPickMany: true, Selected.CanCheck: true }:
                _pick.Selected.IsChecked = !_pick.Selected.IsChecked;
                break;
            default: return;
        }
        if (_pick?.Selected is { } row) List.ScrollIntoView(row);
        e.Handled = true;
    }

    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is not ExtensionPickRow row) return;
        if (row.Item.IsSeparator) return;

        if (!row.CanCheck) Accept();
        else if ((e.Source as Visual)?.FindAncestorOfType<CheckBox>(includeSelf: true) == null) row.IsChecked = !row.IsChecked;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Accept();

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    private void Accept()
    {
        if (_pick?.Answer() is { } answer) Close(answer);
    }
}
