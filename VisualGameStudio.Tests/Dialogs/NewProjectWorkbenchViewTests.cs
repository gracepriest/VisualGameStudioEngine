using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.Views.Dialogs;

namespace VisualGameStudio.Tests.Dialogs;

/// <summary>The Workbench 6 New Project window, hosted for real with the IDE's own styles.</summary>
[TestFixture]
public class NewProjectWorkbenchViewTests
{
    private sealed class Rig : IDisposable
    {
        public required NewProjectWorkbenchView Window { get; init; }
        public required NewProjectDialogViewModel Vm { get; init; }
        public required NewProjectDialogViewModelTests.FakeTemplateService Service { get; init; }
        public T Get<T>(string name) where T : Control => Window.FindControl<T>(name) ?? throw new InvalidOperationException(name);
        public void Dispose() { if (Window.IsVisible) Window.Close(); }
    }

    private static Rig Open(ToolchainAvailability? toolchains = null, BasicLangSolution? open = null, double fontSize = 0)
    {
        var service = new NewProjectDialogViewModelTests.FakeTemplateService();
        var probe = new NewProjectDialogViewModelTests.FakeProbe(toolchains ?? new(true, true, true));
        var vm = new NewProjectDialogViewModel(service, probe, null, open);
        probe.Answer();
        // ⛔ Never block on the probe here: it finishes on this (the UI) thread, so waiting for it would wait forever.
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!vm.Wizard.ToolchainProbeTask.IsCompleted && DateTime.UtcNow < until) Dispatcher.UIThread.RunJobs();
        Assert.That(vm.Wizard.ToolchainProbeTask.IsCompleted, "the toolchain probe never answered");
        var window = new NewProjectWorkbenchView(vm);
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        StyleManager.ApplyStyleClasses(window.Classes, IdeStyle.Workbench6, highContrast: false);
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

    [AvaloniaTest]
    public void WithTheKeyboardAlone_TypeAName_AndEnterCreates()
    {
        using var rig = Open();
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
    public void Escape_Cancels_AndCreatesNothing()
    {
        using var rig = Open();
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
    public void AToolchainThatIsNotInstalled_IsGreyedInTheList()
    {
        using var rig = Open(new ToolchainAvailability(Llvm: true, Gcc: true, Msvc: false));
        rig.Vm.SelectedTemplate = rig.Vm.VisibleTemplates.Single(t => t.Template == ProjectTemplates.CppConsoleApp);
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
    public void ChangingTheFilter_KeepsTheTemplateAndTheTarget()
    {
        using var rig = Open();
        rig.Vm.SelectedTemplate = rig.Vm.VisibleTemplates.Single(t => t.Template == ProjectTemplates.ClassLibrary);
        rig.Vm.SelectedTarget = rig.Vm.Targets.Single(t => t.Name == "MSIL");
        Pump(rig.Window);

        rig.Get<ComboBox>("KindBox").SelectedItem = "BasicLang";
        Pump(rig.Window);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Vm.SelectedTemplate?.Template, Is.SameAs(ProjectTemplates.ClassLibrary));
            Assert.That(rig.Vm.SelectedTarget?.Name, Is.EqualTo("MSIL"));
            Assert.That(rig.Vm.BuildCreateOptions().SolutionType.Id, Is.EqualTo(SolutionTypes.Msil.Id));
        });
    }

    [AvaloniaTest]
    public void AddingToTheOpenSolution_LocksTheFolder_AndHidesGit()
    {
        var open = new BasicLangSolution { FilePath = @"C:\Games\Arcade\Arcade.blsln", SolutionName = "Arcade" };
        using var rig = Open(open: open);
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
    public void WithNoSolutionOpen_ItCannotBeChosen()
    {
        using var rig = Open();
        Assert.That(rig.Get<RadioButton>("OpenSolution").IsEnabled, Is.False);
    }

    /// <summary>At 125% text and the smallest size, OK and Cancel are still whole and inside the window.</summary>
    [AvaloniaTest]
    public void AtLargerText_TheButtonsStayInsideTheWindow()
    {
        using var rig = Open(fontSize: 14 * 1.25);
        rig.Window.Width = rig.Window.MinWidth;
        rig.Window.Height = rig.Window.MinHeight;
        Pump(rig.Window);

        foreach (var name in new[] { "AcceptButton", "CancelButton" })
        {
            var button = rig.Get<Button>(name);
            var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), rig.Window);
            Assert.That(corner, Is.Not.Null, name);
            Assert.That(corner!.Value.X <= rig.Window.ClientSize.Width && corner.Value.Y <= rig.Window.ClientSize.Height, name + " is cut off");
            Assert.That(button.Bounds.Height, Is.GreaterThanOrEqualTo(button.DesiredSize.Height - 0.5), name + " is squashed");
        }
    }
}
