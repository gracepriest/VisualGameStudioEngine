using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>
/// The one place that turns a style's <see cref="NewProjectWindow"/> into a window, and the wiring every one of those
/// windows shares. They all drive the same <see cref="NewProjectDialogViewModel"/>; only the layout differs.
/// </summary>
public static class NewProjectWindows
{
    /// <summary>The style's own New Project window. Throws for the wizard, which is not one of these.</summary>
    public static Window Create(IdeStyle style, NewProjectDialogViewModel vm) => style.NewProject switch
    {
        NewProjectWindow.VisualCpp6 => new NewProjectWorkbenchView(vm),
        NewProjectWindow.VisualBasic6 => new NewProjectVb6View(vm),
        NewProjectWindow.CodeBlocks => new NewProjectWizardClassicView(vm),
        _ => throw new ArgumentOutOfRangeException(nameof(style), style.NewProject,
            $"{style.DisplayName} uses the wizard, not a New Project window of its own.")
    };

    /// <summary>
    /// What every New Project window does with its view model: its folder picker, closing when the dialog is done,
    /// and a double-click in any of <paramref name="lists"/> as OK.
    /// </summary>
    internal static void Wire(Window window, NewProjectDialogViewModel vm, params ListBox[] lists)
    {
        window.DataContext = vm;
        vm.PickFolder = start => PickFolderAsync(window, start);

        void Close(object? sender, EventArgs e) => window.Close();
        vm.CloseRequested += Close;
        window.Closed += (_, _) => vm.CloseRequested -= Close;

        async void Accept(object? sender, TappedEventArgs e)
        {
            if (vm.CanAccept) await vm.AcceptCommand.ExecuteAsync(null);
        }
        foreach (var list in lists) list.DoubleTapped += Accept;
    }

    private static async Task<string?> PickFolderAsync(Window window, string start)
    {
        var options = new FolderPickerOpenOptions { Title = "Choose a folder", AllowMultiple = false };
        if (!string.IsNullOrEmpty(start))
            options.SuggestedStartLocation = await window.StorageProvider.TryGetFolderFromPathAsync(start);
        var folders = await window.StorageProvider.OpenFolderPickerAsync(options);
        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }
}
