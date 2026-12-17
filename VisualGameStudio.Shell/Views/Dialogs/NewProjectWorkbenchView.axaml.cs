using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>The New Project dialog in Workbench 6: one window, laid out like Visual C++ 6's File ▸ New.</summary>
public partial class NewProjectWorkbenchView : Window
{
    private readonly NewProjectDialogViewModel? _vm;

    public NewProjectWorkbenchView()
    {
        InitializeComponent();
    }

    public NewProjectWorkbenchView(NewProjectDialogViewModel vm) : this()
    {
        _vm = vm;
        DataContext = vm;
        vm.PickFolder = PickFolderAsync;
        vm.CloseRequested += OnCloseRequested;

        // A double-click is OK, as it was in Visual C++ 6.
        foreach (var list in new[] { TemplateList, ExistingList, RecentList })
            list.DoubleTapped += OnDoubleTapped;

        Opened += (_, _) => NameBox.Focus();
    }

    private async void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm != null && _vm.CanAccept) await _vm.AcceptCommand.ExecuteAsync(null);
    }

    private async Task<string?> PickFolderAsync(string start)
    {
        var options = new FolderPickerOpenOptions { Title = "Choose a folder", AllowMultiple = false };
        if (!string.IsNullOrEmpty(start))
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start);
        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        if (_vm != null) _vm.CloseRequested -= OnCloseRequested;
        base.OnClosed(e);
    }
}
