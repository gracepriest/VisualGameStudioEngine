using Avalonia.Controls;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>The New Project dialog in the Visual Basic 6 style: a banner, tabs, large icons, the settings under them.</summary>
public partial class NewProjectVb6View : Window
{
    public NewProjectVb6View()
    {
        InitializeComponent();
    }

    public NewProjectVb6View(NewProjectDialogViewModel vm) : this()
    {
        NewProjectWindows.Wire(this, vm, TemplateList, ExistingList, RecentList);
        Opened += (_, _) => NameBox.Focus();
    }
}
