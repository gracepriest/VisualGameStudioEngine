using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Moq;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Events;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.ViewModels.Documents;
using DockControl = Dock.Avalonia.Controls.DockControl;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The REAL <see cref="MainWindowViewModel"/>, built through its own constructor, so a test drives the command a menu
/// binds and not a copy of it. Every service is a stub unless a test supplies a real one with <see cref="Use"/>; view
/// models and other concrete dependencies are constructed for real over those same stubs. Nothing reads or writes the
/// user's profile: settings, recents and workspace state are all stubs. Use it from an <c>[AvaloniaTest]</c>.
/// </summary>
internal sealed class MainWindowRig : IDisposable
{
    private readonly Dictionary<Type, object> _services = new();
    private readonly Dictionary<Type, Mock> _mocks = new();
    private readonly List<StyleInclude> _appStyles = new();
    private MainWindowViewModel? _shell;
    private VisualGameStudio.Shell.Views.MainWindow? _mainWindow;
    private string? _settingsFolder;
    private (bool Changed, Avalonia.Styling.ThemeVariant? Variant)? _themeBefore;

    public MainWindowRig()
    {
        Use<IEventAggregator>(new EventAggregator());

        // The four the container builds by hand (ServiceConfiguration). Constructing them starts nothing.
        Use(new OpenVsxClient());
        Use(new ClangdInstaller());
        Use(new LldbDapInstaller());
        Use(new WebPreviewServer());

        Mock<ISettingsService>().DefaultValue = DefaultValue.Empty;

        Mock<IFileService>().Setup(f => f.ReadFileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string path, CancellationToken _) => File.ReadAllTextAsync(path));
    }

    /// <summary>The stub behind <typeparamref name="T"/>, for setups and verifications.</summary>
    public Mock<T> Mock<T>() where T : class
    {
        if (!_mocks.TryGetValue(typeof(T), out var mock))
        {
            mock = new Mock<T> { DefaultValue = DefaultValue.Mock };
            _mocks[typeof(T)] = mock;
            _services[typeof(T)] = mock.Object;
        }

        return (Mock<T>)mock;
    }

    /// <summary>Supplies a real service instead of a stub. Call before <see cref="Shell"/> is first read.</summary>
    public void Use<T>(T service) where T : class => _services[typeof(T)] = service;

    public MainWindowViewModel Shell => _shell ??= (MainWindowViewModel)Resolve(typeof(MainWindowViewModel))!;

    public DockFactory Dock => (DockFactory)Resolve(typeof(DockFactory))!;

    /// <summary>The settings the shell reads: a stub, or after <see cref="ShowMainWindow"/> the real store in a temporary folder.</summary>
    public ISettingsService Settings => (ISettingsService)Resolve(typeof(ISettingsService))!;

    public WelcomeDocumentViewModel StartPage => (WelcomeDocumentViewModel)Resolve(typeof(WelcomeDocumentViewModel))!;

    public List<CodeEditorDocumentViewModel> OpenTabs =>
        Dock.GetAllDocuments().OfType<CodeEditorDocumentViewModel>().ToList();

    /// <summary>Opens a file through the shell's own file-open route.</summary>
    public async Task<CodeEditorDocumentViewModel> OpenAsync(string path)
    {
        var open = typeof(MainWindowViewModel).GetMethod("OpenFileAsync",
            BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(string) })!;
        await (Task)open.Invoke(Shell, new object[] { path })!;
        return OpenTabs.Single(d => string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The whole real main window, in the application's styles, over settings kept in a temporary folder.</summary>
    /// <param name="firstStart">The first start after the Phase 6 update: the "keys changed" notice has not been seen yet.</param>
    public VisualGameStudio.Shell.Views.MainWindow ShowMainWindow(bool firstStart = false)
    {
        _settingsFolder = Path.Combine(Path.GetTempPath(), "vgs-rig-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_settingsFolder);
        var settings = new SettingsService(_settingsFolder); // a stub's zoom level is 0, which draws nothing
        // As a returning user: the "keys changed" notice (Phase 6) would otherwise put a notification in every test's
        // status bar. The notice's own tests clear this.
        // Likewise the Start Page's one-time style offer (Phase 8).
        if (!firstStart)
        {
            settings.Set(VisualGameStudio.Shell.Services.Keymaps.NoticeShownKey, true, SettingsScope.User);
            settings.Set(StyleManager.OfferShownKey, true, SettingsScope.User);
        }
        Use<ISettingsService>(settings);
        // The rig's window is Modern unless Look() says otherwise. Since Phase 8 the default is Workbench 6, so a test
        // that saves or resets settings leaves Workbench 6 applied (as the IDE would), and the next window inherited it.
        if (StyleManager.Current != IdeStyle.Modern)
        {
            _themeBefore ??= (true, Avalonia.Application.Current!.RequestedThemeVariant);
            StyleManager.Apply(IdeStyle.Modern);
        }
        UseTheme();
        _mainWindow = new VisualGameStudio.Shell.Views.MainWindow { DataContext = Shell };
        _mainWindow.DataTemplates.Add(new ViewLocator());
        _mainWindow.Show();
        return _mainWindow;
    }

    /// <summary>Switches theme and style as the menus do. The headless app has no window list to sweep, so this window
    /// is stamped by hand.</summary>
    public void Look(string theme, IdeStyle style)
    {
        _themeBefore ??= (true, Avalonia.Application.Current!.RequestedThemeVariant);
        ThemeManager.Apply(theme);
        StyleManager.Apply(style);
        if (_mainWindow != null) ThemeManager.Register(_mainWindow);
    }

    /// <summary>The main window's document area: the real dock control over the shell's layout, with the real views.</summary>
    public Window ShowDock()
    {
        UseTheme();
        var control = new DockControl { DataContext = Shell };
        control.Bind(DockControl.LayoutProperty, new Avalonia.Data.Binding(nameof(MainWindowViewModel.Layout)));
        var window = new Window { Width = 1200, Height = 800, Content = control };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Pump(window);
        return window;
    }

    /// <summary>The application's styles. ⚠ Before a control is created: it looks its theme up once when it is attached,
    /// and keeps "none".</summary>
    public void UseTheme()
    {
        foreach (var source in new[]
                 {
                     "avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml",
                     "avares://Dock.Avalonia.Themes.Fluent/DockFluentTheme.axaml",
                     "avares://VisualGameStudio/Resources/Styles/AppStyles.axaml"
                 })
        {
            var style = new StyleInclude(new Uri(source)) { Source = new Uri(source) };
            Avalonia.Application.Current!.Styles.Add(style);
            _appStyles.Add(style);
        }
    }

    public static void Pump(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private object? Resolve(Type type)
    {
        if (_services.TryGetValue(type, out var known)) return known;

        if (type.IsInterface)
        {
            typeof(MainWindowRig).GetMethod(nameof(Mock))!.MakeGenericMethod(type).Invoke(this, null);
            return _services[type];
        }

        // As the container does: the constructor it can satisfy with the most parameters.
        var ctor = type.GetConstructors().Where(c => c.GetParameters().All(CanSupply)).OrderByDescending(c => c.GetParameters().Length).FirstOrDefault()
                   ?? throw new InvalidOperationException($"MainWindowRig cannot build {type.FullName}: supply it with Use.");
        var args = ctor.GetParameters()
            .Select(p => p.HasDefaultValue && !p.ParameterType.IsInterface ? p.DefaultValue : Resolve(p.ParameterType))
            .ToArray();
        return _services[type] = ctor.Invoke(args);
    }

    private bool CanSupply(System.Reflection.ParameterInfo p) =>
        p.HasDefaultValue || p.ParameterType.IsInterface || _services.ContainsKey(p.ParameterType) ||
        (p.ParameterType is { IsClass: true, IsAbstract: false } && p.ParameterType.Namespace!.StartsWith("VisualGameStudio"));

    public void Dispose()
    {
        // The headless application is shared by every [AvaloniaTest]; leave it as it was found.
        _mainWindow?.Close();
        if (_themeBefore is { } before)
        {
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply("Dark");
            Avalonia.Application.Current!.RequestedThemeVariant = before.Variant;
        }
        foreach (var style in _appStyles) Avalonia.Application.Current?.Styles.Remove(style);

        foreach (var service in _services.Values.OfType<IDisposable>())
        {
            try { service.Dispose(); } catch { /* a stub's or a half-used service's teardown is not under test */ }
        }

        if (_settingsFolder != null)
        {
            try { Directory.Delete(_settingsFolder, recursive: true); } catch (IOException) { /* a late save; it is in %TEMP% */ }
        }
    }
}
