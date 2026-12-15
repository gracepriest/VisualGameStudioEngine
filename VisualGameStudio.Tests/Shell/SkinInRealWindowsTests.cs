using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.Views.Dialogs;

namespace VisualGameStudio.Tests.Shell;

/// <summary>The 6.0 style on the windows it really meets: dialogs with their own colours, and the docking library's helpers.</summary>
[TestFixture]
public class SkinInRealWindowsTests
{
    private StyleInclude[] _styles = null!;
    private string _theme = null!;
    private Avalonia.Styling.ThemeVariant? _variant;

    private void UseWorkbench6(string theme)
    {
        // On the application, as App.axaml does: a window looks its own theme up when it is created.
        _styles = new[]
        {
            "avares://Dock.Avalonia.Themes.Fluent/DockFluentTheme.axaml",
            "avares://VisualGameStudio/Resources/Styles/AppStyles.axaml"
        }.Select(source => new StyleInclude(new Uri(source)) { Source = new Uri(source) }).ToArray();
        _variant = Application.Current!.RequestedThemeVariant;
        _theme = ThemeManager.CurrentTheme;
        Application.Current.Styles.AddRange(_styles);
        StyleManager.Apply(IdeStyle.Workbench6);
        ThemeManager.Apply(theme);
    }

    private void PutTheLookBack()
    {
        StyleManager.Apply(IdeStyle.Modern);
        ThemeManager.Apply(_theme);
        Application.Current!.Styles.RemoveAll(_styles);
        Application.Current.RequestedThemeVariant = _variant;
    }

    private void Show(Window window, Action body)
    {
        ThemeManager.Register(window);
        try
        {
            window.Show();
            using (FramePixels.Capture(window)) { }
            body();
        }
        finally
        {
            window.Close();
            PutTheLookBack();
        }
    }

    private static double ContrastOf(Button button)
    {
        var face = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
        return SkinPalette.Contrast(((ISolidColorBrush)face.Foreground!).Color, ((ISolidColorBrush)face.Background!).Color);
    }

    /// <summary>While a tab is dragged, Dock covers the drop target with a see-through window that holds the arrows.</summary>
    [AvaloniaTest]
    public void TheDropTargetOverlay_StaysSeeThrough()
    {
        UseWorkbench6("Light");
        var overlay = new DockAdornerWindow { Width = 200, Height = 100 };
        Show(overlay, () => Assert.That(overlay.Background, Is.Null));
    }

    [AvaloniaTest]
    public void BreakpointDialogs_HaveReadableButtons([Values("Light", "Dark")] string theme, [Values] bool function)
    {
        UseWorkbench6(theme);
        Window dialog = function
            ? new FunctionBreakpointDialog(new FunctionBreakpointDialogViewModel { FunctionName = "Main" })
            : new BreakpointConditionDialog(new BreakpointConditionDialogViewModel("Main.bas:1", "x > 1", null, null));
        Show(dialog, () =>
        {
            var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.GetType() == typeof(Button) && b.Content is string).ToList();
            Assert.That(buttons, Has.Count.GreaterThanOrEqualTo(2));
            foreach (var button in buttons)
            {
                Assert.That(button.IsEffectivelyEnabled, Is.True, $"precondition: {button.Content}");
                Assert.That(ContrastOf(button), Is.GreaterThanOrEqualTo(4.5), button.Content!.ToString());
            }
        });
    }

    [AvaloniaTest]
    public void TheMainButton_StaysReadable_UnderTheMouse([Values("Light", "Dark")] string theme, [Values("accent", "primary", "secondary", "")] string kind)
    {
        UseWorkbench6(theme);
        var button = new Button { Content = "OK", Width = 80, Height = 30 };
        if (kind != "") button.Classes.Add(kind);
        var window = new Window { Width = 120, Height = 60, Content = button };
        Show(window, () =>
        {
            window.MouseMove(new Point(60, 30));
            using (FramePixels.Capture(window)) { }
            Assert.That(button.IsPointerOver, Is.True, "precondition");
            Assert.That(ContrastOf(button), Is.GreaterThanOrEqualTo(kind == "accent" ? 4 : 4.5)); // Fluent's own blue is just under 4.5
        });
    }

    /// <summary>The compact style hides a panel's <c>panelTitle</c>, because Dock's caption already says it. A second one says something else.</summary>
    [Test]
    public void APanel_HasAtMostOneTitleToHide()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var panels = Path.Combine(dir.FullName, "VisualGameStudio.Shell", "Views", "Panels");
            if (!Directory.Exists(panels)) continue;
            foreach (var file in Directory.GetFiles(panels, "*.axaml"))
                Assert.That(XDocument.Load(file).Descendants().Count(e => e.Attribute("Classes")?.Value == "panelTitle"),
                    Is.LessThanOrEqualTo(1), Path.GetFileName(file));
            return;
        }
        Assert.Ignore("The panel views were not found from the test base directory.");
    }

    [AvaloniaTest]
    public void TheViewMenuCommand_AppliesAndSavesTheStyle_AndMovesTheCheckMark()
    {
        var home = Path.Combine(Path.GetTempPath(), $"StyleCommand_{Guid.NewGuid():N}");
        Directory.CreateDirectory(home);
        var settings = new SettingsService(home);
        UseWorkbench6("Dark");
        StyleManager.Apply(IdeStyle.Modern);
        using var rig = new MainWindowRig();
        rig.Use<ISettingsService>(settings);
        try
        {
            var checkMoved = 0;
            rig.Shell.PropertyChanged += (_, e) => checkMoved += e.PropertyName == nameof(MainWindowViewModel.IdeStyleId) ? 1 : 0;

            rig.Shell.SetIdeStyleCommand.Execute("workbench6");

            Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
            Assert.That(settings.Get<string>(StyleManager.SettingKey, "(none)", SettingsScope.User), Is.EqualTo("workbench6"));
            Assert.That(rig.Shell.IdeStyleId, Is.EqualTo("workbench6"));
            Assert.That(checkMoved, Is.EqualTo(1));
        }
        finally
        {
            PutTheLookBack();
            settings.Dispose();
            try { Directory.Delete(home, recursive: true); } catch (IOException) { }
        }
    }
}
