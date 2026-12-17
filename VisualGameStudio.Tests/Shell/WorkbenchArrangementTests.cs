using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Dock;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The real main window re-arranges when the style changes (plan Phase 4): Workbench 6 has its Workspace window and no
/// activity bar, and an edited file rides through the switch as the same document with its unsaved text.
/// </summary>
[TestFixture]
public class WorkbenchArrangementTests
{
    [AvaloniaTest]
    public async Task SwitchingStyle_ReArranges_KeepsTheEditedFile_AndOnlyModernHasTheActivityBar()
    {
        var dir = Directory.CreateTempSubdirectory("vgs-arrange-").FullName;
        using var rig = new MainWindowRig();
        try
        {
            var window = rig.ShowMainWindow();
            var path = Path.Combine(dir, "Game.bas");
            await File.WriteAllTextAsync(path, "on disk\n");
            var document = await rig.OpenAsync(path);
            document.TextDocument.Insert(0, "edited ");
            document.UpdateTextFromEditor(document.TextDocument.Text);

            bool ActivityBarShown()
            {
                MainWindowRig.Pump(window);
                return window.GetVisualDescendants().OfType<Border>()
                    .Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Activity Bar" && b.IsEffectivelyVisible);
            }

            string? HomeOfSearch() => Parent(rig.Shell.Layout!, "FindInFiles")?.Id;

            Assert.Multiple(() =>
            {
                Assert.That(ActivityBarShown(), Is.True, "Modern");
                Assert.That(HomeOfSearch(), Is.EqualTo("BottomLeftTools"), "Modern");
            });

            rig.Look("Dark", IdeStyle.Workbench6);
            Assert.Multiple(() =>
            {
                Assert.That(ActivityBarShown(), Is.False, "Workbench 6 has none");
                Assert.That(HomeOfSearch(), Is.EqualTo("LeftTools"), "Workbench 6's Workspace window");
                Assert.That(rig.OpenTabs, Is.EqualTo(new[] { document }), "the same document, not a reload");
                Assert.That(document.IsDirty && document.TextDocument.Text.StartsWith("edited "), "the unsaved edit survives");
            });

            rig.Look("Dark", IdeStyle.Modern);
            Assert.Multiple(() =>
            {
                Assert.That(ActivityBarShown(), Is.True, "back to Modern");
                Assert.That(HomeOfSearch(), Is.EqualTo("BottomLeftTools"), "back to Modern");
                Assert.That(rig.OpenTabs, Is.EqualTo(new[] { document }));
            });

            // ⚠ Undo the edit: with unsaved work the IDE holds the window open on close, and the rig would then strip the
            // app's styles off a live window (Avalonia trips re-templating it).
            document.TextDocument.Remove(0, "edited ".Length);
            document.UpdateTextFromEditor(document.TextDocument.Text);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    /// <summary>
    /// View ▸ Side Bar and Panel on the real window (plan Task 5.1): the region leaves the screen, its checkmark follows,
    /// and opening a window that lives in it brings it back.
    /// </summary>
    [AvaloniaTest]
    public void TheSideBarAndPanelToggles_HideAndShow_OnTheRealWindow()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();
        var changed = new System.Collections.Generic.List<string?>();
        rig.Shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        bool OnScreen(string toolTitle)
        {
            MainWindowRig.Pump(window);
            return window.GetVisualDescendants().OfType<TextBlock>()
                .Any(t => t.Text == toolTitle && t.IsEffectivelyVisible);
        }

        Assert.That(OnScreen("Solution Explorer") && OnScreen("Output"), "both regions start on screen");

        rig.Shell.ToggleSideBarCommand.Execute(null);
        rig.Shell.TogglePanelCommand.Execute(null);
        Assert.Multiple(() =>
        {
            Assert.That(rig.Shell.ShowSideBar || rig.Shell.ShowPanel, Is.False);
            Assert.That(changed, Does.Contain(nameof(rig.Shell.ShowSideBar)), "the menu checkmark is told");
            Assert.That(OnScreen("Solution Explorer"), Is.False);
            Assert.That(OnScreen("Output"), Is.False);
        });

        rig.Shell.ShowSolutionExplorerCommand.Execute(null);
        rig.Shell.TogglePanelCommand.Execute(null);
        Assert.Multiple(() =>
        {
            Assert.That(rig.Shell.ShowSideBar && rig.Shell.ShowPanel, "opening a window in the side bar shows it");
            Assert.That(OnScreen("Solution Explorer"), Is.True);
            Assert.That(OnScreen("Output"), Is.True);
        });
    }

    private static IDock? Parent(IDockable node, string id, IDock? parent = null)
    {
        if (node.Id == id) return parent;
        if (node is IDock { VisibleDockables: { } children } dock)
            foreach (var child in children)
                if (Parent(child, id, dock) is { } hit) return hit;
        return null;
    }
}
