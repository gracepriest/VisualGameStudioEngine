using Avalonia.Controls;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>The New Project dialog in Workbench 6: one window, laid out like Visual C++ 6's File ▸ New.</summary>
public partial class NewProjectWorkbenchView : Window
{
    public NewProjectWorkbenchView()
    {
        InitializeComponent();
    }

    public NewProjectWorkbenchView(NewProjectDialogViewModel vm) : this()
    {
        // A double-click is OK, as it was in Visual C++ 6.
        NewProjectWindows.Wire(this, vm, TemplateList, ExistingList, RecentList);
        Opened += (_, _) => NameBox.Focus();
    }
}
