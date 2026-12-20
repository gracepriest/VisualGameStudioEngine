using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.Views.Dialogs;

namespace VisualGameStudio.Tests.Dialogs;

/// <summary>
/// Every style's own New Project window, hosted for real with the IDE's own styles (plan Tasks 3.5, 7.3, 7.4). The
/// windows come from <see cref="IdeStyle.All"/>: a style with a window of its own runs every test here, so a style
/// whose window does not work fails, and nobody has to remember to add it.
/// </summary>
[TestFixture]
public class NewProjectWindowTests
{
    public static IEnumerable<IdeStyle> StylesWithAWindow => IdeStyle.All.Where(NewProjectFlow.HasOwnDialog);

    private sealed class Rig : IDisposable
    {
        public required Window Window { get; init; }
        public required NewProjectDialogViewModel Vm { get; init; }
        public required NewProjectDialogViewModelTests.FakeTemplateService Service { get; init; }
        public T Get<T>(string name) where T : Control => Window.FindControl<T>(name) ?? throw new InvalidOperationException(name);

        /// <summary>Gets to the project's name. One page in most windows; in the Code::Blocks one, Go first.</summary>
        public void ReachTheName()
        {
            if (Window is NewProjectWizardClassicView { IsNamingPage: false } classic)
            {
                Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump(Window);
                Assert.That(classic.IsNamingPage, "Enter on the first page is Go");
            }
        }

        public void Dispose() { if (Window.IsVisible) Window.Close(); }
    }

    private static Rig Open(IdeStyle style, ToolchainAvailability? toolchains = null, BasicLangSolution? open = null,
        double fontSize = 0, bool atStartup = false)
    {
        var service = new NewProjectDialogViewModelTests.FakeTemplateService();
        var probe = new NewProjectDialogViewModelTests.FakeProbe(toolchains ?? new(true, true, true));
        var vm = new NewProjectDialogViewModel(service, probe, null, open) { OpenedAtStartup = atStartup };
        probe.Answer();
        // ⛔ Never block on the probe here: it finishes on this (the UI) thread, so waiting for it would wait forever.
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Wizard.ToolchainProbeTask.IsCompleted && DateTime.UtcNow < until) Dispatcher.UIThread.RunJobs();
        Assert.That(vm.Wizard.ToolchainProbeTask.IsCompleted, "the toolchain probe never answered");
        var window = NewProjectWindows.Create(style, vm);
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        StyleManager.ApplyStyleClasses(window.Classes, style, highContrast: false);
        if (fontSize > 0) window.FontSize = fontSize;
        window.Show();
        Pump(window);
        return new Rig { Window = window, Vm = vm, Service = service };
    }

    private static void Pump(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    // ----- Every style names its window -----

    /// <summary>Every style says which New Project window it opens, and no two share one: two styles sharing a window by
    /// accident is a style whose dialog was never built.</summary>
    [Test]
    public void EveryStyle_NamesItsNewProjectWindow_AndEachWindowIsItsOwn()
    {
        var kinds = IdeStyle.All.Select(s => s.NewProject).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(kinds.All(k => Enum.IsDefined(k)), "every style names a real window");
            Assert.That(kinds, Is.Unique, "each style its own New Project window");
            Assert.That(IdeStyle.Modern.NewProject, Is.EqualTo(NewProjectWindow.Wizard), "Modern keeps today's wizard");
        });
    }

    [AvaloniaTest]
    public void EveryWindowKind_ExceptTheWizard_IsBuilt_AndOpenedBySomeStyle()
    {
        foreach (var style in StylesWithAWindow)
        {
            using var rig = Open(style);
            Assert.That(rig.Window.GetType().Name, Does.StartWith("NewProject"), style.Id);
        }
        Assert.That(StylesWithAWindow.Select(s => s.NewProject),
            Is.EquivalentTo(Enum.GetValues<NewProjectWindow>().Where(k => k != NewProjectWindow.Wizard)),
            "a window kind no style opens is dead code");
    }

    // ----- The same tests over every window (Task 3.5's, now for all of them) -----

    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void WithTheKeyboardAlone_TypeAName_AndEnterCreates(IdeStyle style)
    {
        using var rig = Open(style);
        rig.ReachTheName();
        Assert.That(rig.Window.FocusManager?.GetFocusedElement(), Is.SameAs(rig.Get<TextBox>("NameBox")), "the name box has the focus");

        rig.Window.KeyTextInput("Game1");
        rig.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Service.LastOptions?.Name, Is.EqualTo("Game1"));
            Assert.That(rig.Vm.Outcome.Kind, Is.EqualTo(NewProjectOutcomeKind.Created));
            Assert.That(rig.Window.IsVisible, Is.False, "closed");
        });
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void Escape_Cancels_AndCreatesNothing(IdeStyle style)
    {
        using var rig = Open(style);
        rig.ReachTheName();
        rig.Window.KeyTextInput("Game1");
        rig.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Service.Calls, Is.Empty);
            Assert.That(rig.Vm.Outcome.Kind, Is.EqualTo(NewProjectOutcomeKind.Cancelled));
            Assert.That(rig.Window.IsVisible, Is.False);
        });
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void AToolchainThatIsNotInstalled_IsGreyedInTheList(IdeStyle style)
    {
        using var rig = Open(style, new ToolchainAvailability(Llvm: true, Gcc: true, Msvc: false));
        rig.Vm.SelectedTemplate = rig.Vm.VisibleTemplates.Single(t => t.Template == ProjectTemplates.CppConsoleApp);
        Pump(rig.Window);
        rig.ReachTheName();
        var box = rig.Get<ComboBox>("TargetBox");
        box.IsDropDownOpen = true;
        Pump(rig.Window);

        var msvc = box.ContainerFromItem(rig.Vm.Targets.Single(t => t.ToolchainId == "msvc"));
        var gcc = box.ContainerFromItem(rig.Vm.Targets.Single(t => t.ToolchainId == "gcc"));
        Assert.Multiple(() =>
        {
            Assert.That(msvc?.IsEnabled, Is.False);
            Assert.That(gcc?.IsEnabled, Is.True);
        });
    }

    /// <summary>Filtering clears the bound list, which pushes "nothing selected" back. That must not cost the target.</summary>
    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void ChangingTheFilter_KeepsTheTemplateAndTheTarget(IdeStyle style)
    {
        using var rig = Open(style);
        rig.Vm.SelectedTemplate = rig.Vm.VisibleTemplates.Single(t => t.Template == ProjectTemplates.ClassLibrary);
        rig.Vm.SelectedTarget = rig.Vm.Targets.Single(t => t.Name == "MSIL");
        Pump(rig.Window);

        // The kind filter as each window offers it: a drop-down, or the Code::Blocks kinds list.
        if (rig.Window.FindControl<ComboBox>("KindBox") is { } kindBox) kindBox.SelectedItem = "BasicLang";
        else rig.Get<ListBox>("KindList").SelectedItem = "BasicLang";
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.SelectedKind, Is.EqualTo("BasicLang"), "precondition: the filter moved");
            Assert.That(rig.Vm.SelectedTemplate?.Template, Is.SameAs(ProjectTemplates.ClassLibrary));
            Assert.That(rig.Vm.SelectedTarget?.Name, Is.EqualTo("MSIL"));
            Assert.That(rig.Vm.BuildCreateOptions().SolutionType.Id, Is.EqualTo(SolutionTypes.Msil.Id));
        });
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void AddingToTheOpenSolution_LocksTheFolder_AndHidesGit(IdeStyle style)
    {
        var open = new BasicLangSolution { FilePath = @"C:\Games\Arcade\Arcade.blsln", SolutionName = "Arcade" };
        using var rig = Open(style, open: open);
        rig.ReachTheName();
        rig.Get<RadioButton>("OpenSolution").IsChecked = true;
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.Destination, Is.EqualTo(NewProjectDestination.OpenSolution));
            Assert.That(rig.Get<TextBox>("FolderBox").IsReadOnly);
            Assert.That(rig.Get<TextBox>("FolderBox").Text, Is.EqualTo(open.SolutionDirectory));
            Assert.That(rig.Window.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible)
                .Select(c => c.Content as string), Does.Not.Contain("Create a Git repository"));
        });
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void WithNoSolutionOpen_ItCannotBeChosen(IdeStyle style)
    {
        using var rig = Open(style);
        Assert.That(rig.Get<RadioButton>("OpenSolution").IsEnabled, Is.False);
    }

    /// <summary>At 125% text and the smallest size, every button is still whole and inside the window, on every page.</summary>
    [AvaloniaTest]
    [TestCaseSource(nameof(StylesWithAWindow))]
    public void AtLargerText_TheButtonsStayInsideTheWindow(IdeStyle style)
    {
        using var rig = Open(style, fontSize: 14 * 1.25);
        rig.Window.Width = rig.Window.MinWidth;
        rig.Window.Height = rig.Window.MinHeight;
        Pump(rig.Window);

        void Check(params string[] names)
        {
            foreach (var name in names)
            {
                var button = rig.Get<Button>(name);
                var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), rig.Window);
                Assert.That(corner, Is.Not.Null, name);
                Assert.That(corner!.Value.X <= rig.Window.ClientSize.Width && corner.Value.Y <= rig.Window.ClientSize.Height, name + " is cut off");
                Assert.That(button.Bounds.Height, Is.GreaterThanOrEqualTo(button.DesiredSize.Height - 0.5), name + " is squashed");
            }
        }

        if (rig.Window is NewProjectWizardClassicView)
        {
            Check("GoButton", "PickCancelButton");
            rig.ReachTheName();
            Check("BackButton", "AcceptButton", "CancelButton");
        }
        else
        {
            Check("AcceptButton", "CancelButton");
        }
    }

    // ----- Visual Basic 6 -----

    /// <summary>Visual Basic 6 showed "Don't show this dialog" every time, not only at startup.</summary>
    [AvaloniaTest]
    public void VisualBasic6_ShowsTheStartupBox_FromTheMenuToo()
    {
        using var rig = Open(IdeStyle.VisualBasic6, atStartup: false);
        Assert.That(rig.Get<CheckBox>("StartupBox").IsEffectivelyVisible, Is.True);
    }

    // ----- Code::Blocks -----

    [AvaloniaTest]
    public void CodeBlocks_GoesToTheSecondPage_AndBackKeepsWhatWasChosen()
    {
        using var rig = Open(IdeStyle.Classic);
        var window = (NewProjectWizardClassicView)rig.Window;
        rig.Vm.SelectedTemplate = rig.Vm.VisibleTemplates.Single(t => t.Template == ProjectTemplates.ClassLibrary);
        Pump(window);

        rig.ReachTheName();
        rig.Window.KeyTextInput("Lib1");
        rig.Get<Button>("BackButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(window);

        Assert.Multiple(() =>
        {
            Assert.That(window.IsNamingPage, Is.False, "Back is the first page again, in the same window");
            Assert.That(rig.Vm.SelectedTemplate?.Template, Is.SameAs(ProjectTemplates.ClassLibrary), "the template is kept");
            Assert.That(rig.Vm.Wizard.ProjectName, Is.EqualTo("Lib1"), "and so is the name");
            Assert.That(rig.Service.Calls, Is.Empty, "nothing made yet");
        });
    }

    [AvaloniaTest]
    public void CodeBlocks_ExistingIsAKindInTheList_AndGoOpensThePickedOne()
    {
        using var rig = Open(IdeStyle.Classic);
        rig.Get<ListBox>("KindList").SelectedItem = "Existing";
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.SelectedTab, Is.EqualTo(NewProjectDialogTab.Existing));
            Assert.That(rig.Get<ListBox>("ExistingList").IsEffectivelyVisible, Is.True);
            Assert.That(rig.Get<ListBox>("TemplateList").IsEffectivelyVisible, Is.False);
            Assert.That(rig.Get<Button>("GoButton").Content, Is.EqualTo("Open"));
            Assert.That(rig.Get<Button>("GoButton").IsEnabled, Is.False, "nothing picked yet");
        });

        rig.Vm.PickedPath = @"C:\Games\Pong\Pong.blproj";
        Pump(rig.Window);
        rig.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.Outcome.Kind, Is.EqualTo(NewProjectOutcomeKind.Open));
            Assert.That(rig.Vm.Outcome.Path, Is.EqualTo(@"C:\Games\Pong\Pong.blproj"));
        });
    }

    [AvaloniaTest]
    public void CodeBlocks_LargeIconsOrAList_FollowsTheChoice()
    {
        using var rig = Open(IdeStyle.Classic);
        var list = rig.Get<ListBox>("TemplateList");
        Assert.That(list.ItemsPanelRoot, Is.InstanceOf<WrapPanel>(), "large icons first");

        rig.Get<RadioButton>("ListChoice").IsChecked = true;
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.ShowTemplatesAsList, Is.True, "the choice is the view model's, so the flow can remember it");
            Assert.That(list.ItemsPanelRoot, Is.Not.InstanceOf<WrapPanel>());
        });

        // And back: "Large icons" is bound one way, so the way back is the radio group unchecking "List".
        rig.Get<RadioButton>("LargeIconsChoice").IsChecked = true;
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.ShowTemplatesAsList, Is.False);
            Assert.That(list.ItemsPanelRoot, Is.InstanceOf<WrapPanel>());
        });
    }
}
