using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Events;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Controls;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels.Designer;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.Views.Controls;
using VisualGameStudio.Shell.Views.Documents;
using VisualGameStudio.Shell.Views.Panels;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The docked Toolbox and Properties windows (plan Task 4.3). ⛔ They hold no selection of their own: they show the
/// ACTIVE form's toolbox and property grid, the same instances the form's own columns bind, so the document's one
/// selection store drives the canvas, the docked grid and the tray alike (spec §5.4).
/// </summary>
[TestFixture]
public class DockedDesignerToolsTests
{
    private const string FormDoc = """
        <Form Name="LoginForm" Version="1" Width="400" Height="300" Text="LoginForm">
          <Controls>
            <Button Id="btn" Text="Sign in" X="10" Y="10" Width="75" Height="23" TabIndex="0"/>
          </Controls>
          <Components/>
          <Resources/>
        </Form>
        """;

    private static CodeEditorDocumentViewModel Form(string path = "/proj/LoginForm.blform")
    {
        var vm = new CodeEditorDocumentViewModel(new Mock<IFileService>().Object, new Mock<IEventAggregator>().Object)
        {
            FilePath = path
        };
        vm.SetContent(FormDoc);
        Assert.That(vm.EnterDesignModeForFormDocument(), Is.True, "precondition: the designer opens");
        return vm;
    }

    private static CodeEditorDocumentViewModel Code()
    {
        var vm = new CodeEditorDocumentViewModel(new Mock<IFileService>().Object, new Mock<IEventAggregator>().Object)
        {
            FilePath = "/proj/Main.bas"
        };
        vm.SetContent("Sub Main()\nEnd Sub\n");
        return vm;
    }

    private static Window Host(Control content)
    {
        var window = new Window { Width = 1200, Height = 800, Content = content };
        window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        });
        window.Show();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Dock.Model.Core.IDockable? Find(Dock.Model.Core.IDockable node, string id)
    {
        if (node.Id == id) return node;
        if (node is Dock.Model.Core.IDock { VisibleDockables: { } children })
            foreach (var c in children)
                if (Find(c, id) is { } hit) return hit;
        return null;
    }

    private static FormPropertyGridViewModel DockedGrid(DesignerPropertiesView view) =>
        (FormPropertyGridViewModel)view.FindControl<FormPropertyGridView>("PropertyGridView")!.DataContext!;

    [AvaloniaTest]
    public void TheCanvas_TheDockedGrid_AndTheTray_AreDrivenByTheDocumentsOneSelectionStore()
    {
        var form = Form();
        form.PlaceControl("Timer", 0, 0);
        var tools = new DesignerToolsViewModel(() => form);
        tools.Refresh();

        var document = new CodeEditorDocumentView { DataContext = form };
        var docked = new DesignerPropertiesView { DataContext = tools };
        var panel = new DockPanel();
        DockPanel.SetDock(docked, Avalonia.Controls.Dock.Right);
        docked.Width = 300;
        panel.Children.Add(docked);
        panel.Children.Add(document);
        var window = Host(panel);
        try
        {
            var grid = DockedGrid(docked);
            Assert.That(grid, Is.SameAs(form.PropertyGrid), "the docked grid IS the form's grid, not a copy");

            // 1. Select on the canvas: what a click does, through the canvas's own Selection.
            var canvas = document.FindControl<FormCanvasControl>("DesignCanvas")!;
            var button = form.DesignDocument!.FindById("btn")!;
            canvas.Selection!.Set(button);
            Dispatcher.UIThread.RunJobs();
            Assert.That(grid.SelectedControl, Is.SameAs(button), "the docked grid shows what the canvas selected");

            // 2. Change a property in the docked grid: it reaches the document.
            grid.Rows.Single(r => r.Name == "Text").StringValue = "Log in";
            Dispatcher.UIThread.RunJobs();
            Assert.That(form.Text, Does.Contain("Text=\"Log in\""), "an edit in the docked grid is an edit of the form");

            // 3. Delete from the tray: the tray's Delete passes the grid's control, which is the docked one.
            form.Tray.Select(form.Tray.Items.Single(i => i.Id == "Timer1"));
            Assert.That(grid.SelectedControl?.Id, Is.EqualTo("Timer1"), "a tray click shows in the docked grid");
            form.DeleteControlCommand.Execute(grid.SelectedControl);
            Dispatcher.UIThread.RunJobs();

            Assert.Multiple(() =>
            {
                Assert.That(form.DesignDocument!.Components, Is.Empty, "the clicked component went");
                Assert.That(form.Selection.IsEmpty, Is.True);
                Assert.That(grid.SelectedControl, Is.Null, "nothing lingers in the docked grid");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Through the real dock: switching tabs is what moves the tools, nothing else has to tell them.</summary>
    [Test]
    public void WithTwoFormsOpen_TheToolsFollowTheActiveTab_AndWithNoFormTheyHaveNone()
    {
        var factory = new DockFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var docs = (Dock.Model.Core.IDock)Find(root, "DocumentDock")!;

        var a = Form("/proj/A.blform");
        var b = Form("/proj/B.blform");
        var code = Code();
        var tabA = new CodeEditorDocument { Id = "A", Title = "A", ViewModel = a };
        var tabB = new CodeEditorDocument { Id = "B", Title = "B", ViewModel = b };
        var tabCode = new CodeEditorDocument { Id = "C", Title = "C", ViewModel = code };
        foreach (var tab in new[] { tabA, tabB, tabCode }) factory.AddDockable(docs, tab);

        factory.SetActiveDockable(tabA);
        Assert.That(factory.DesignerTools.Form, Is.SameAs(a));

        factory.SetActiveDockable(tabB);
        Assert.That(factory.DesignerTools.Form, Is.SameAs(b), "the tools follow the active tab");

        factory.SetActiveDockable(tabCode);
        Assert.Multiple(() =>
        {
            Assert.That(factory.DesignerTools.Form, Is.Null, "a code file is not a form: never the last form shown");
            Assert.That(factory.DesignerTools.HasForm, Is.False);
        });

        factory.SetActiveDockable(tabA);
        a.ToggleDesignModeCommand.Execute(null);
        Assert.That(factory.DesignerTools.Form, Is.Null, "a form in Code view has nothing to place or select");
    }

    [AvaloniaTest]
    public void WithNoForm_TheDockedWindowsSaySo()
    {
        var tools = new DesignerToolsViewModel(() => null);
        tools.Refresh();
        var toolbox = new DesignerToolboxView { DataContext = tools };
        var properties = new DesignerPropertiesView { DataContext = tools };
        var stack = new StackPanel();
        stack.Children.Add(toolbox);
        stack.Children.Add(properties);
        var window = Host(stack);
        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(toolbox.FindControl<FormToolboxView>("ToolboxView")!.IsEffectivelyVisible, Is.False);
                Assert.That(toolbox.FindControl<TextBlock>("NoForm")!.IsEffectivelyVisible, Is.True);
                Assert.That(properties.FindControl<FormPropertyGridView>("PropertyGridView")!.IsEffectivelyVisible, Is.False);
                Assert.That(properties.FindControl<TextBlock>("NoForm")!.IsEffectivelyVisible, Is.True);
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A form never shows two toolboxes: while a docked one is on screen its own column steps aside.</summary>
    [AvaloniaTest]
    public void WhileADockedWindowIsOnScreen_TheFormHidesItsOwnColumn_AndShowsItAgainAfter()
    {
        var form = Form();
        var tools = new DesignerToolsViewModel(() => form);
        tools.Refresh();
        var document = new CodeEditorDocumentView { DataContext = form };
        var panel = new DockPanel();
        panel.Children.Add(document);
        var window = Host(panel);
        try
        {
            var ownToolbox = document.FindControl<Border>("OwnToolbox")!;
            var ownGrid = document.FindControl<FormPropertyGridView>("PropertyGridView")!;
            Assert.That(ownToolbox.IsVisible && ownGrid.IsVisible, "precondition: alone, the form shows both columns");

            var docked = new DesignerToolboxView { DataContext = tools };
            panel.Children.Insert(0, docked);
            Dispatcher.UIThread.RunJobs();
            Assert.Multiple(() =>
            {
                Assert.That(ownToolbox.IsVisible, Is.False, "the docked Toolbox is on screen");
                Assert.That(ownGrid.IsVisible, Is.True, "the Properties column stays: nothing docked replaces it");
            });

            panel.Children.Remove(docked);
            Dispatcher.UIThread.RunJobs();
            Assert.That(ownToolbox.IsVisible, Is.True, "the docked one went, so the form's own comes back");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTest]
    public void VisualBasic6_DrawsTheDockedToolbox_AsAGridOfTiles()
    {
        var form = Form();
        var tools = new DesignerToolsViewModel(() => form);
        tools.Refresh();
        var before = StyleManager.Current;
        StyleManager.Apply(IdeStyle.VisualBasic6);
        var toolbox = new DesignerToolboxView { DataContext = tools };
        var window = Host(toolbox);
        try
        {
            var list = toolbox.FindControl<FormToolboxView>("ToolboxView")!.FindControl<ListBox>("ToolboxList")!;
            Assert.That(list.ItemsPanelRoot, Is.InstanceOf<WrapPanel>(), "Visual Basic 6's toolbox is tiles");

            StyleManager.Apply(IdeStyle.Modern);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.That(list.ItemsPanelRoot, Is.Not.InstanceOf<WrapPanel>(), "a list again in the other styles");
        }
        finally
        {
            window.Close();
            StyleManager.Apply(before);
        }
    }

    /// <summary>Workbench 6 brings the windows out for a form and puts away again only the ones it brought out.</summary>
    [Test]
    public void Workbench6_ShowsTheWindowsForAForm_AndPutsThemAwayAfter()
    {
        var factory = new DockFactory { Preset = LayoutPreset.Workbench6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var docs = (Dock.Model.Core.IDock)Find(root, "DocumentDock")!;
        var tabForm = new CodeEditorDocument { Id = "F", Title = "F", ViewModel = Form() };
        var tabCode = new CodeEditorDocument { Id = "C", Title = "C", ViewModel = Code() };
        factory.AddDockable(docs, tabForm);
        factory.AddDockable(docs, tabCode);

        factory.SetActiveDockable(tabForm);
        Assert.Multiple(() =>
        {
            Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Not.Null, "the Toolbox came out for the form");
            Assert.That(Find(factory.RootDock!, "Properties"), Is.Not.Null);
        });

        factory.SetActiveDockable(tabCode);
        Assert.Multiple(() =>
        {
            Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Null, "and went away with it");
            Assert.That(Find(factory.RootDock!, "Properties"), Is.Null);
        });

        // One the user opens stays.
        factory.ActivateTool("Toolbox");
        factory.SetActiveDockable(tabForm);
        factory.SetActiveDockable(tabCode);
        Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Not.Null, "the user's own window is theirs");
    }

    private static (DockFactory Factory, CodeEditorDocument Form, CodeEditorDocument Code) Workbench6()
    {
        var factory = new DockFactory { Preset = LayoutPreset.Workbench6 };
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var docs = (Dock.Model.Core.IDock)Find(root, "DocumentDock")!;
        var tabForm = new CodeEditorDocument { Id = "F", Title = "F", ViewModel = Form() };
        var tabCode = new CodeEditorDocument { Id = "C", Title = "C", ViewModel = Code() };
        factory.AddDockable(docs, tabForm);
        factory.AddDockable(docs, tabCode);
        return (factory, tabForm, tabCode);
    }

    private static int Count(Dock.Model.Core.IDockable node, string id) =>
        (node.Id == id ? 1 : 0) + (node is Dock.Model.Core.IDock { VisibleDockables: { } children } ? children.Sum(c => Count(c, id)) : 0);

    /// <summary>The user closes the window the form brought out, then opens it from the View menu: it is theirs now.</summary>
    [Test]
    public void AWindowTheUserReopens_AfterClosingTheFormsOne_StaysWhenTheFormGoes()
    {
        var (factory, tabForm, tabCode) = Workbench6();
        factory.SetActiveDockable(tabForm);
        factory.CloseDockable(Find(factory.RootDock!, "Toolbox")!);
        factory.ActivateTool("Toolbox");

        factory.SetActiveDockable(tabCode);

        Assert.Multiple(() =>
        {
            Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Not.Null, "the user opened this one");
            Assert.That(Find(factory.RootDock!, "Properties"), Is.Null, "this one still came with the form");
        });
    }

    /// <summary>With the side bar hidden (Ctrl+B), a form neither brings it back nor builds a second one beside it.</summary>
    [Test]
    public void WithTheSideBarHidden_AFormLeavesItHidden_AndShowingItAgainGivesOneSideBar()
    {
        var (factory, tabForm, tabCode) = Workbench6();
        Assert.That(factory.ToggleSideBar(), Is.False, "precondition: the side bar is hidden");

        factory.SetActiveDockable(tabForm);
        Assert.That(Find(factory.RootDock!, "LeftDock"), Is.Null, "the form does not undo what the user hid");

        factory.SetActiveDockable(tabCode);
        factory.ToggleSideBar();
        Assert.Multiple(() =>
        {
            Assert.That(Count(factory.RootDock!, "LeftDock"), Is.EqualTo(1));
            Assert.That(Count(factory.RootDock!, "LeftTools"), Is.EqualTo(1));
        });
    }

    /// <summary>The form's windows are saved as the form's, so after a restart with no form they are put away; and
    /// Reset Layout forgets them, so one the user opens afterwards is theirs.</summary>
    [Test]
    public void TheFormsWindows_AreSavedAsTheForms_AndResetLayoutForgetsThem()
    {
        var (factory, tabForm, tabCode) = Workbench6();
        factory.SetActiveDockable(tabForm);
        var saved = factory.SerializeCurrentLayout();

        var restarted = new DockFactory { Preset = LayoutPreset.Workbench6 };
        Assert.That(restarted.TryApplyLayout(saved!), Is.Not.Null);
        Assert.That(Find(restarted.RootDock!, "Toolbox"), Is.Null, "no form after the restart, so the form's windows go");

        factory.ResetToDefaultLayout(); // the form is still the active tab: its windows come back for it
        Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Not.Null, "a rearrangement follows the form still active");
        factory.SetActiveDockable(tabCode);
        factory.ResetToDefaultLayout();
        factory.ActivateTool("Toolbox");
        factory.SetActiveDockable(tabForm);
        factory.SetActiveDockable(tabCode);
        Assert.That(Find(factory.RootDock!, "Toolbox"), Is.Not.Null, "opened by the user after the reset");
    }

    /// <summary>Opening Properties (F4) must not bring back a bottom panel the user hid: its home is the right column.</summary>
    [Test]
    public void OpeningProperties_LeavesAHiddenBottomPanelHidden()
    {
        var factory = new DockFactory { Preset = LayoutPreset.Modern };
        factory.InitLayout(factory.CreateLayout());
        Assert.That(factory.TogglePanel(), Is.False, "precondition: the panel is hidden");

        factory.ActivateTool("Properties");

        Assert.Multiple(() =>
        {
            Assert.That(Find(factory.RootDock!, "Properties"), Is.Not.Null);
            Assert.That(Find(factory.RootDock!, "BottomDock"), Is.Null, "the panel stays hidden");
        });
    }

    /// <summary>A docked Properties window that has gone off screen lets go of the form's grid.</summary>
    [AvaloniaTest]
    public void ADockedGridOffScreen_LetsGoOfTheForm()
    {
        var form = Form();
        var tools = new DesignerToolsViewModel(() => form);
        tools.Refresh();
        var properties = new DesignerPropertiesView { DataContext = tools };
        var window = Host(properties);
        var grid = properties.FindControl<FormPropertyGridView>("PropertyGridView")!;
        Assert.That(grid.DataContext, Is.SameAs(form.PropertyGrid), "precondition: on screen it shows the form's grid");

        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        Assert.That(grid.DataContext, Is.Null, "off screen it holds nothing");

        window.Content = properties;
        Dispatcher.UIThread.RunJobs();
        Assert.That(grid.DataContext, Is.SameAs(form.PropertyGrid), "and on screen again it follows");
        window.Close();
    }
}
