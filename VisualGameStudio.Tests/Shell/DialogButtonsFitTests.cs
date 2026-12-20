using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Every dialog shows its buttons (plan Task 8.2). Six refactoring dialogs docked their buttons LAST in a DockPanel inside
/// a fixed-height window: a DockPanel hands out space in child order, so once the content filled the window the buttons
/// were arranged with no height, and the dialog had no OK or Cancel. Nothing failed; a render of every dialog found it.
/// </summary>
[TestFixture]
public class DialogButtonsFitTests
{
    [AvaloniaTest]
    public void EveryDialogsButtons_AreInsideItsWindow_InTheCompactStyle()
    {
        var dialogs = typeof(StyleManager).Assembly.GetTypes()
            .Where(t => typeof(Window).IsAssignableFrom(t) && !t.IsAbstract
                        && t.Namespace == "VisualGameStudio.Shell.Views.Dialogs"
                        && t.GetConstructor(Type.EmptyTypes) != null)
            .OrderBy(t => t.Name).ToList();
        Assert.That(dialogs, Has.Count.GreaterThan(40), "the dialogs were found");

        var cut = new List<string>();
        var built = new List<string>();
        foreach (var type in dialogs)
        {
            Window window;
            try { window = (Window)Activator.CreateInstance(type)!; }
            catch (System.Reflection.TargetInvocationException) { continue; } // needs real services to exist at all
            built.Add(type.Name);
            window.Styles.Add(new StyleInclude(new Uri("avares://VisualGameStudio/"))
            {
                Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
            });
            StyleManager.ApplyStyleClasses(window.Classes, IdeStyle.Workbench6, highContrast: false);
            if (double.IsNaN(window.Width)) window.Width = 700;
            if (double.IsNaN(window.Height)) window.Height = 500;
            window.Show();
            try
            {
                for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
                foreach (var button in window.GetVisualDescendants().OfType<Button>())
                {
                    // A button in a scroller can be scrolled to; one on a page not shown yet is not cut off.
                    if (!button.IsEffectivelyVisible || button.FindAncestorOfType<ScrollViewer>() != null) continue;
                    var at = button.TranslatePoint(new Point(0, 0), window);
                    var fits = at is { } p && button.Bounds.Height >= 4
                               && p.Y + button.Bounds.Height <= window.ClientSize.Height + 0.5
                               && p.X + button.Bounds.Width <= window.ClientSize.Width + 0.5;
                    if (!fits) cut.Add($"{type.Name}: '{button.Content}' at {at}, {button.Bounds.Size}, in {window.ClientSize}");
                }
            }
            finally { window.Close(); }
        }

        Assert.Multiple(() =>
        {
            Assert.That(built, Has.Count.GreaterThan(40), "most dialogs could be built with no services");
            Assert.That(built, Is.SupersetOf(new[] { "InlineVariableDialog", "InlineFieldDialog", "InlineConstantDialog",
                "PullMembersUpDialog", "PushMembersDownDialog", "UseBaseTypeDialog" }), "the six that had lost their buttons were looked at");
            Assert.That(cut, Is.Empty, string.Join(Environment.NewLine, cut));
        });
    }
}
