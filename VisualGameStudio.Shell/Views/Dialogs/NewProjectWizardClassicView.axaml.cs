using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Threading;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Shell.Views.Dialogs;

/// <summary>
/// The New Project window in the Classic finish, laid out like Code::Blocks': one window, two pages. Which page is on
/// screen is the view's own state; everything the user chooses lives in the shared <see cref="NewProjectDialogViewModel"/>.
/// </summary>
public partial class NewProjectWizardClassicView : Window
{
    // The kinds list, in order. The first three filter the templates; the last two are the Existing and Recent tabs.
    private static readonly string?[] KindFilter = { "All", "BasicLang", "C++", null, null };

    private readonly NewProjectDialogViewModel? _vm;

    public NewProjectWizardClassicView()
    {
        InitializeComponent();
    }

    public NewProjectWizardClassicView(NewProjectDialogViewModel vm) : this()
    {
        _vm = vm;
        NewProjectWindows.Wire(this, vm, ExistingList, RecentList);
        // On page 1 a double-click on a template is Go, not Create: the project has no name yet.
        TemplateList.DoubleTapped += (_, _) => Go();

        KindList.SelectedIndex = vm.SelectedTab switch
        {
            NewProjectDialogTab.Existing => 3,
            NewProjectDialogTab.Recent => 4,
            _ => System.Array.IndexOf(KindFilter, vm.SelectedKind) is var i and >= 0 ? i : 0
        };
        KindList.SelectionChanged += (_, _) => OnKindChosen();

        vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) => vm.PropertyChanged -= OnVmChanged;

        ShowPage(naming: false);
        Follow();
        Opened += (_, _) => TemplateList.Focus();
    }

    /// <summary>True while page 2 (the name and folder) is on screen.</summary>
    public bool IsNamingPage => NamePage.IsVisible;

    private void OnKindChosen()
    {
        if (_vm == null || KindList.SelectedIndex < 0) return;
        var index = KindList.SelectedIndex;
        _vm.SelectedTab = index switch { 3 => NewProjectDialogTab.Existing, 4 => NewProjectDialogTab.Recent, _ => NewProjectDialogTab.New };
        if (KindFilter[index] is { } kind) _vm.SelectedKind = kind;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NewProjectDialogViewModel.SelectedTab) or nameof(NewProjectDialogViewModel.ShowTemplatesAsList)
            or nameof(NewProjectDialogViewModel.SelectedTemplate) or nameof(NewProjectDialogViewModel.CanAccept) or null or "")
            Follow();
    }

    /// <summary>Puts page 1 in step with the view model: which list shows, how the templates are drawn, what Go does.</summary>
    private void Follow()
    {
        if (_vm == null) return;
        var onNew = _vm.SelectedTab == NewProjectDialogTab.New;
        TemplateList.IsVisible = onNew;
        CategoryRow.IsVisible = onNew;
        DescriptionText.IsVisible = onNew;
        ExistingPane.IsVisible = _vm.SelectedTab == NewProjectDialogTab.Existing;
        RecentList.IsVisible = _vm.SelectedTab == NewProjectDialogTab.Recent;
        ViewAsBox.IsEnabled = onNew;

        var asList = _vm.ShowTemplatesAsList;
        TemplateList.ItemTemplate = (IDataTemplate)Resources[asList ? "ListItem" : "IconItem"]!;
        TemplateList.ItemsPanel = (ITemplate<Panel?>)Resources[asList ? "ListPanel" : "IconPanel"]!;

        // Go moves on to the name for a template, and opens a picked project or solution straight away.
        GoButton.Content = onNew ? "Go" : "Open";
        GoButton.IsEnabled = onNew ? _vm.SelectedTemplate != null : _vm.CanAccept;
    }

    private void OnGo(object? sender, RoutedEventArgs e) => Go();

    private async void Go()
    {
        if (_vm == null || !GoButton.IsEnabled) return;
        if (_vm.SelectedTab == NewProjectDialogTab.New)
        {
            ShowPage(naming: true);
            FocusOnceShown(NameBox);
        }
        else if (_vm.CanAccept)
        {
            await _vm.AcceptCommand.ExecuteAsync(null);
        }
    }

    private void OnBack(object? sender, RoutedEventArgs e)
    {
        ShowPage(naming: false);
        FocusOnceShown(TemplateList);
    }

    /// <summary>⚠ A control on the page just made visible cannot take the focus until layout has run, so a Focus() in
    /// the same breath does nothing and the user's typing goes nowhere (measured).</summary>
    private static void FocusOnceShown(Control control) =>
        Dispatcher.UIThread.Post(() => control.Focus(), DispatcherPriority.Loaded);

    /// <summary>One page at a time, and only its buttons answer Enter and Esc.</summary>
    private void ShowPage(bool naming)
    {
        PickPage.IsVisible = !naming;
        NamePage.IsVisible = naming;
        GoButton.IsDefault = !naming;
        PickCancelButton.IsCancel = !naming;
        AcceptButton.IsDefault = naming;
        CancelButton.IsCancel = naming;
    }
}
