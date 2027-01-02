using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using NUnit.Framework;
using VisualGameStudio.Editor.Controls;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels.Panels;
using VisualGameStudio.Shell.Views.Panels;

namespace VisualGameStudio.Tests.Shell;

/// <summary>What code draws by itself (the minimap, the terminal, the breadcrumb's list) had Dark's colours in every theme.</summary>
[TestFixture]
[NonParallelizable]
public class DrawnColoursFollowTheThemeTests
{
    private static void WithThemes(Action test)
    {
        var app = Application.Current!;
        var (theme, variant) = (ThemeManager.CurrentTheme, app.RequestedThemeVariant);
        var styles = new StyleInclude(new Uri("avares://VisualGameStudio/"))
        {
            Source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml")
        };
        app.Styles.Add(styles);
        try { test(); }
        finally
        {
            app.Styles.Remove(styles);
            ThemeManager.Apply(theme);
            app.RequestedThemeVariant = variant;
        }
    }

    private static HashSet<Color> ColoursOf(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var found = new HashSet<Color>();
        for (var y = 0; y < pixels.Size.Height; y++)
            for (var x = 0; x < pixels.Size.Width; x++)
            {
                var p = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + x * 4);
                byte a = (byte)p, b = (byte)(p >> 8), c = (byte)(p >> 16);
                found.Add(pixels.Format == PixelFormat.Rgba8888 ? Color.FromRgb(a, b, c) : Color.FromRgb(c, b, a));
            }
        return found;
    }

    [AvaloniaTest]
    public void TheMinimap_DrawsCodeInTheEditorsColours_AlsoAfterASwitch() => WithThemes(() =>
    {
        ThemeManager.Apply("Light");
        var editor = new TextEditor { Text = "Dim a\n\n\n\n\n\n' " + new string('x', 40) };
        var minimap = new MinimapControl();
        minimap.AttachEditor(editor);
        var window = new Window { Width = 300, Height = 200, Content = new DockPanel { Children = { minimap, editor } } };
        window.Show();
        try
        {
            minimap.ShowSlider = false;
            Assert.That(ColoursOf(window), Does.Contain(Color.Parse("#008000")), "a comment in Light");

            ThemeManager.Apply("High Contrast");
            Assert.That(ColoursOf(window), Does.Contain(Color.Parse("#7CCD7C")).And.Not.Contain(Color.Parse("#008000")));
        }
        finally { window.Close(); }
    });

    [AvaloniaTest]
    public void TheTerminal_ShowsColouredTextToBeReadOnItsBackground_AlsoAfterASwitch() => WithThemes(() =>
    {
        ThemeManager.Apply("Dark");
        var model = new TerminalViewModel { OutputText = "plain \u001b[33myellow\u001b[0m" };
        var view = new TerminalView { DataContext = model };
        var window = new Window { Width = 600, Height = 300, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var output = view.FindControl<SelectableTextBlock>("OutputTextBlock")!;
            Color Yellow() => ((ISolidColorBrush)output.Inlines!.OfType<Run>().Single(r => r.Text == "yellow").Foreground!).Color;
            Color Behind() => ((ISolidColorBrush)view.FindControl<ScrollViewer>("OutputScroller")!.Background!).Color;
            Assert.That(Yellow(), Is.EqualTo(Color.Parse("#E5E510")));

            foreach (var theme in new[] { "Light", "High Contrast" })
            {
                ThemeManager.Apply(theme);
                Dispatcher.UIThread.RunJobs();
                Assert.That(SkinPalette.Contrast(Yellow(), Behind()), Is.GreaterThanOrEqualTo(4.5), theme);
                Assert.That(SkinPalette.Contrast(((ISolidColorBrush)output.Foreground!).Color, Behind()), Is.GreaterThanOrEqualTo(4.5), theme);
            }
        }
        finally
        {
            window.Close();
            model.Dispose();
        }
    });

    /// <summary>A docked panel is loaded again each time it is moved or shown, and hooked up its events again.</summary>
    [AvaloniaTest]
    public void ATerminalThatIsShownAgain_PrintsEachNewLineOnce() => WithThemes(() =>
    {
        var model = new TerminalViewModel { OutputText = "first " };
        var view = new TerminalView { DataContext = model };
        var window = new Window { Width = 600, Height = 300, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.Content = null;
            Dispatcher.UIThread.RunJobs();
            window.Content = view;
            Dispatcher.UIThread.RunJobs();

            var appended = typeof(TerminalViewModel).GetField("OutputAppended",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            ((Action<string>)appended.GetValue(model)!)("second");
            var output = view.FindControl<SelectableTextBlock>("OutputTextBlock")!;
            Assert.That(string.Concat(output.Inlines!.OfType<Run>().Select(r => r.Text)), Is.EqualTo("first second"));
        }
        finally
        {
            window.Close();
            model.Dispose();
        }
    });

    [Test]
    public void EveryTerminalColourForALightBackground_CanBeReadOnWhite() =>
        Assert.That(new AnsiParser { OnLightBackground = true }
            .Parse(string.Concat(Enumerable.Range(30, 8).Concat(Enumerable.Range(90, 8)).Select(code => $"\u001b[{code}mx")))
            .Select(s => SkinPalette.Contrast(((ISolidColorBrush)s.Foreground!).Color, Colors.White)), Has.Exactly(16).GreaterThanOrEqualTo(4.5));
}
