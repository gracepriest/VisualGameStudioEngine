using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.Views.Controls;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests.Shell;

[TestFixture]
public class ToolbarTests
{
    private static XDocument Markup(string toolbar)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "VisualGameStudio.Shell", "Views", "Controls", toolbar + ".axaml");
            if (File.Exists(file)) return XDocument.Load(file);
        }
        Assert.Ignore($"{toolbar}.axaml not found from the test base directory.");
        return new();
    }

    private static List<string> Commands(string toolbar) => Markup(toolbar).Descendants()
        .Select(e => e.Attribute("Command")?.Value).OfType<string>()
        .Select(v => Regex.Match(v, @"^\{Binding (\w+Command)\}$"))
        .Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();

    /// <summary>A binding to a command that does not exist draws a button that does nothing.</summary>
    [TestCase("ModernToolbar"), TestCase("ClassicToolbar")]
    public void AToolbar_BindsOnlyCommandsThatExist(string toolbar)
    {
        Assert.That(Commands(toolbar), Is.Not.Empty);
        Assert.That(Commands(toolbar).Where(c => !typeof(ICommand).IsAssignableFrom(
            typeof(MainWindowViewModel).GetProperty(c)?.PropertyType)), Is.Empty);
    }

    [Test]
    public void EveryCommandOnTheModernToolbar_IsOnTheClassicOne() =>
        Assert.That(Commands("ModernToolbar").Except(Commands("ClassicToolbar")), Is.Empty);

    /// <summary>An icon has no words, so the words have to be in the tooltip and the screen reader's name.</summary>
    [Test]
    public void EveryClassicButton_SaysWhatItDoes() =>
        Assert.That(Markup("ClassicToolbar").Descendants().Where(e => e.Name.LocalName == "Button")
            .Where(e => string.IsNullOrEmpty(e.Attribute("ToolTip.Tip")?.Value)
                        || string.IsNullOrEmpty(e.Attribute("AutomationProperties.Name")?.Value))
            .Select(e => e.ToString()), Is.Empty);

    /// <summary>Buttons that appear and vanish move the ones beside them; here they stay put and grey out.</summary>
    [AvaloniaTest]
    public void TheClassicDebugButtons_KeepTheirPlace_AndAreGreyWhenTheyCannotBeUsed()
    {
        using var rig = new MainWindowRig();
        rig.UseTheme();
        var toolbar = new ClassicToolbar { DataContext = rig.Shell };
        var window = new Window { Width = 1400, Height = 80, Content = toolbar };
        window.Show();

        (string Enabled, List<double> Places) Look(bool debugging, bool paused)
        {
            rig.Shell.IsDebugging = debugging;
            rig.Shell.IsPaused = paused;
            FramePixels.Capture(window);
            var buttons = toolbar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            var commands = new Dictionary<string, ICommand>
            {
                ["start"] = rig.Shell.StartDebuggingCommand, ["continue"] = rig.Shell.ContinueCommand,
                ["pause"] = rig.Shell.PauseCommand, ["stop"] = rig.Shell.StopDebuggingCommand,
                ["restart"] = rig.Shell.RestartDebuggingCommand, ["into"] = rig.Shell.StepIntoCommand,
                ["over"] = rig.Shell.StepOverCommand, ["out"] = rig.Shell.StepOutCommand
            };
            return (string.Join(' ', commands.Where(c => buttons.Any(b => b.Command == c.Value && b.IsEffectivelyEnabled)).Select(c => c.Key)),
                buttons.Select(b => b.TranslatePoint(default, toolbar)!.Value.X).ToList());
        }

        var idle = Look(false, false);
        var running = Look(true, false);
        var paused = Look(true, true);
        window.Close();

        Assert.Multiple(() =>
        {
            Assert.That(idle.Enabled, Is.EqualTo("start"));
            Assert.That(running.Enabled, Is.EqualTo("pause stop restart"));
            Assert.That(paused.Enabled, Is.EqualTo("continue stop restart into over out"));
            Assert.That(running.Places, Is.EqualTo(idle.Places));
            Assert.That(paused.Places, Is.EqualTo(idle.Places));
        });
    }

    /// <summary>In a narrow window the bars wrap; starting to debug must not wrap them differently.</summary>
    [AvaloniaTest]
    public void StartingToDebug_DoesNotWrapTheClassicToolbarDifferently()
    {
        using var rig = new MainWindowRig();
        rig.UseTheme();
        var toolbar = new ClassicToolbar { DataContext = rig.Shell, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        var window = new Window { Height = 120, Content = toolbar };
        window.Show();

        double Height(double width, bool debugging, string text)
        {
            window.Width = width;
            rig.Shell.IsDebugging = debugging;
            rig.Shell.DebugStatusText = text;
            MainWindowRig.Pump(window);
            return toolbar.Bounds.Height;
        }

        var moved = Enumerable.Range(0, 45).Select(i => 500 + i * 20.0)
            .Where(w => Height(w, false, "") is var idle
                        && (Height(w, true, "Running: A Rather Long Game Name.exe") != idle || Height(w, true, "Paused") != idle)).ToList();
        window.Close();
        Assert.That(moved, Is.Empty, "window widths where the toolbar changes height");
    }

    /// <summary>Paste and go on typing: the button must not take the keyboard.</summary>
    [AvaloniaTest]
    public void ClickingAClassicToolbarButton_LeavesTheKeyboardWhereItWas()
    {
        using var rig = new MainWindowRig();
        rig.UseTheme();
        var toolbar = new ClassicToolbar { DataContext = rig.Shell };
        var editor = new TextBox();
        var window = new Window { Width = 1000, Height = 120, Content = new StackPanel { Children = { toolbar, editor } } };
        window.Show();
        MainWindowRig.Pump(window);
        editor.Focus();

        var stolen = new List<string?>();
        foreach (var name in new[] { "Cut", "Copy", "Paste", "Undo", "Redo" })
        {
            var button = toolbar.GetVisualDescendants().OfType<Button>().Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
            var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            if (!editor.IsFocused) stolen.Add(name);
            editor.Focus();
        }
        window.Close();
        Assert.That(stolen, Is.Empty);
    }

    /// <summary>
    /// A tooltip that names a key nothing listens to. The tooltip is fixed text, so the key has to do the same thing in
    /// EVERY keymap (plan Phase 6). Keys the editor owns (Ctrl+Z …) count: they are rows of the table too.
    /// </summary>
    [TestCase("ModernToolbar", KeymapKind.VSCode), TestCase("ClassicToolbar", KeymapKind.VSCode)]
    [TestCase("ModernToolbar", KeymapKind.Original), TestCase("ClassicToolbar", KeymapKind.Original)]
    public void EveryShortcutAToolbarNames_Works(string toolbar, KeymapKind keymap)
    {
        var real = KeyboardShortcutRegistry.For(keymap).SelectMany(s => s.DisplayGesture.Split(", ")).ToHashSet();
        var named = Markup(toolbar).Descendants().Select(e => e.Attribute("ToolTip.Tip")?.Value).OfType<string>()
            .SelectMany(t => Regex.Matches(t, @"\(([^)]+)\)")).Select(m => m.Groups[1].Value).ToList();
        Assert.That(named, Is.Not.Empty);
        Assert.That(named.Except(real), Is.Empty);
    }

    [AvaloniaTest]
    public void TheMainWindow_ShowsOneToolbar_ByStyle_AndNoneInZenMode()
    {
        using var rig = new MainWindowRig();
        var window = rig.ShowMainWindow();

        string Shown()
        {
            FramePixels.Capture(window);
            return string.Join('+', window.GetVisualDescendants()
                .Where(v => v is ModernToolbar or ClassicToolbar && v.IsEffectivelyVisible).Select(v => v.GetType().Name));
        }

        Assert.That(Shown(), Is.EqualTo(nameof(ModernToolbar)));
        rig.Look("Dark", IdeStyle.Workbench6);
        Assert.That(Shown(), Is.EqualTo(nameof(ClassicToolbar)));
        rig.Shell.IsZenMode = true;
        Assert.That(Shown(), Is.Empty);
        rig.Shell.IsZenMode = false;
        rig.Look("Dark", IdeStyle.Modern);
        Assert.That(Shown(), Is.EqualTo(nameof(ModernToolbar)));
    }
}
