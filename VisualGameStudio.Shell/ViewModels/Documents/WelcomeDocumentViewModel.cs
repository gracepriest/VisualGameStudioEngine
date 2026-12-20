using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Abstractions.ViewModels;

namespace VisualGameStudio.Shell.ViewModels.Documents;

public partial class WelcomeDocumentViewModel : ViewModelBase
{
    private readonly IRecentProjectsService _recentProjectsService;
    private readonly ISettingsService? _settingsService;
    // Guards the settings write-back while we seed the checkbox from the stored value in the ctor.
    private bool _suppressStartupEditorWrite;
    private Action<string>? _openProject;
    private Action? _newProject;
    private Action? _openFile;
    private Action? _openFolder;
    private Action? _cloneRepository;

    [ObservableProperty]
    private ObservableCollection<RecentProjectItem> _recentProjects = new();

    [ObservableProperty]
    private bool _showWelcomeOnStartup = true;

    [ObservableProperty]
    private string _versionText = "Version 1.0";

    /// <summary>
    /// Walkthrough checklist items for Getting Started.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<WalkthroughItem> _walkthroughItems = new();

    /// <summary>
    /// Learn/help links.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<LearnLink> _learnLinks = new();

    /// <summary>
    /// The styles, offered once on the first start after Workbench 6 became the default (Phase 8): a new user sees
    /// what else there is, and a returning one who never chose a style sees why the IDE looks different.
    /// </summary>
    [ObservableProperty]
    private bool _showStyleOffer;

    /// <summary>Every style, the one in use marked when the offer is shown. Read from <see cref="IdeStyle.All"/>, never
    /// a list of its own.</summary>
    [ObservableProperty]
    private IReadOnlyList<StyleChoice> _styleChoices = Array.Empty<StyleChoice>();

    /// <summary>
    /// DI-friendly constructor. Only the services are required; action callbacks can be set later
    /// via SetCallbacks(). The settings service is optional so headless tests can construct the VM
    /// without one; the DI container supplies it.
    /// </summary>
    public WelcomeDocumentViewModel(IRecentProjectsService recentProjectsService, ISettingsService? settingsService = null)
        : this(recentProjectsService, null, null, null, null, null, settingsService)
    {
    }

    public WelcomeDocumentViewModel(
        IRecentProjectsService recentProjectsService,
        Action<string>? openProject,
        Action? newProject,
        Action? openFile,
        Action? openFolder,
        Action? cloneRepository,
        ISettingsService? settingsService = null)
    {
        _recentProjectsService = recentProjectsService;
        _settingsService = settingsService;
        _openProject = openProject;
        _newProject = newProject;
        _openFile = openFile;
        _openFolder = openFolder;
        _cloneRepository = cloneRepository;

        _recentProjectsService.RecentProjectsChanged += (_, _) => LoadRecentProjects();

        // Wire the "Show welcome page on startup" checkbox to workbench.startupEditor (checked iff the
        // saved value is "welcomePage"). Previously the checkbox was dead — nothing read or persisted it.
        if (_settingsService != null)
        {
            SettingsConsumerRegistry.RegisterConsumer(
                "workbench.startupEditor",
                "WelcomeDocumentView 'Show welcome page on startup' checkbox");

            _suppressStartupEditorWrite = true;
            ShowWelcomeOnStartup = string.Equals(
                _settingsService.Get<string>("workbench.startupEditor", "welcomePage"),
                "welcomePage",
                StringComparison.Ordinal);
            _suppressStartupEditorWrite = false;
        }

        InitializeWalkthroughItems();
        InitializeLearnLinks();
        LoadRecentProjects();

        // Try loading version from assembly
        try
        {
            var asm = System.Reflection.Assembly.GetEntryAssembly();
            if (asm != null)
            {
                var ver = asm.GetName().Version;
                if (ver != null)
                {
                    VersionText = $"Version {ver.Major}.{ver.Minor}.{ver.Build}";
                }
            }
        }
        catch { /* ignore */ }
    }

    /// <summary>
    /// Persists the "Show welcome page on startup" checkbox to workbench.startupEditor: checked keeps
    /// the Start Page (welcomePage), unchecked switches to none. (Both round-trip through the same
    /// single store the Settings dialog and DockFactory read.) Suppressed while the ctor seeds the box.
    /// </summary>
    partial void OnShowWelcomeOnStartupChanged(bool value)
    {
        if (_suppressStartupEditorWrite || _settingsService == null) return;
        _settingsService.Set("workbench.startupEditor", value ? "welcomePage" : "none", SettingsScope.User);
    }

    /// <summary>
    /// Attach the action callbacks after DI construction. The container
    /// builds this view model with the 1-arg constructor, so without this
    /// call every start-page button (New Project, Open Project, ...) is a
    /// silent no-op.
    /// </summary>
    public void SetCallbacks(
        Action<string>? openProject,
        Action? newProject,
        Action? openFile,
        Action? openFolder,
        Action? cloneRepository)
    {
        _openProject = openProject;
        _newProject = newProject;
        _openFile = openFile;
        _openFolder = openFolder;
        _cloneRepository = cloneRepository;
    }

    private void InitializeWalkthroughItems()
    {
        WalkthroughItems = new ObservableCollection<WalkthroughItem>
        {
            new() { Title = "Create a new project", Description = "Use Ctrl+Shift+N to create your first BasicLang project", IsCompleted = false },
            new() { Title = "Write some code", Description = "Open a .bas file and start writing BasicLang code with IntelliSense", IsCompleted = false },
            new() { Title = "Build your project", Description = "Press Ctrl+Shift+B to compile your code", IsCompleted = false },
            new() { Title = "Debug your code", Description = "Press F5 to start debugging with breakpoints", IsCompleted = false },
        };
    }

    private void InitializeLearnLinks()
    {
        // These are the actual published documents. The old /wiki links do not exist for this
        // repository and GitHub redirects them to the repository home, so they looked alive but
        // took the user nowhere useful.
        LearnLinks = new ObservableCollection<LearnLink>
        {
            new() { Title = "Documentation", Description = "Browse the BasicLang language reference", Icon = "?", Url = "https://github.com/gracepriest/VisualGameStudioEngine/blob/master/docs/BasicLang-Reference.md" },
            new() { Title = "Tutorials", Description = "Step-by-step guides to get started", Icon = "T", Url = "https://github.com/gracepriest/VisualGameStudioEngine/blob/master/docs/GETTING_STARTED.md" },
            new() { Title = "Release Notes", Description = "See what's new in this version", Icon = "R", Url = "https://github.com/gracepriest/VisualGameStudioEngine/releases" },
            new() { Title = "Report an Issue", Description = "Found a bug? Let us know", Icon = "!", Url = "https://github.com/gracepriest/VisualGameStudioEngine/issues" },
        };
    }

    private void LoadRecentProjects()
    {
        RecentProjects.Clear();
        var recents = _recentProjectsService.GetRecentProjects();

        foreach (var project in recents.Take(20))
        {
            RecentProjects.Add(new RecentProjectItem
            {
                Name = project.Name,
                FilePath = project.Path,
                DirectoryPath = project.DirectoryName,
                LastOpened = project.LastOpened,
                LastOpenedText = project.TimeAgo,
                IsPinned = project.IsPinned,
                Exists = project.Exists
            });
        }
    }

    [RelayCommand]
    private void OpenRecentProject(RecentProjectItem? item)
    {
        if (item != null && !string.IsNullOrEmpty(item.FilePath))
        {
            _openProject?.Invoke(item.FilePath);
        }
    }

    [RelayCommand]
    private void RemoveRecentProject(RecentProjectItem? item)
    {
        if (item != null)
        {
            _recentProjectsService.RemoveRecentProject(item.FilePath);
            // LoadRecentProjects() is called by the event handler
        }
    }

    [RelayCommand]
    private void ClearRecentProjects()
    {
        _recentProjectsService.ClearRecentProjects();
    }

    [RelayCommand]
    private void PinProject(RecentProjectItem? item)
    {
        if (item != null)
        {
            if (item.IsPinned)
                _recentProjectsService.UnpinProject(item.FilePath);
            else
                _recentProjectsService.PinProject(item.FilePath);
        }
    }

    [RelayCommand]
    private void CopyPath(RecentProjectItem? item)
    {
        // This will be handled in the view code-behind using clipboard
        if (item != null)
        {
            CopyPathRequested?.Invoke(this, item.FilePath);
        }
    }

    [RelayCommand]
    private void NewProject()
    {
        _newProject?.Invoke();
    }

    [RelayCommand]
    private void OpenProject()
    {
        _openProject?.Invoke("");
    }

    [RelayCommand]
    private void OpenFile()
    {
        _openFile?.Invoke();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        _openFolder?.Invoke();
    }

    [RelayCommand]
    private void CloneRepository()
    {
        _cloneRepository?.Invoke();
    }

    /// <summary>
    /// Called by the view once it is on screen. The offer is remembered HERE, not when this view model is built: it is
    /// a singleton built on every launch, including the ones that restore a project and show no Start Page, and
    /// remembering it there spent the offer unseen. An offer not yet answered stays up until it is, this session.
    /// </summary>
    public void OnStartPageShown()
    {
        if (_settingsService == null || ShowStyleOffer) return;
        if (_settingsService.Get(StyleManager.OfferShownKey, false, SettingsScope.User)) return;
        StyleChoices = IdeStyle.All.Select(s => new StyleChoice(s.Id, s.DisplayName, s == StyleManager.Current)).ToList();
        ShowStyleOffer = true;
        _settingsService.Set(StyleManager.OfferShownKey, true, SettingsScope.User);
    }

    /// <summary>Switches to the style picked on the offer, saves it as the user's, and puts the offer away.</summary>
    [RelayCommand]
    private void ChooseStyle(string? id)
    {
        var style = IdeStyle.FromId(id);
        StyleManager.Apply(style);
        _settingsService?.Set(StyleManager.SettingKey, style.Id, SettingsScope.User);
        ShowStyleOffer = false;
    }

    /// <summary>Keeps the style in use and puts the offer away.</summary>
    [RelayCommand]
    private void DismissStyleOffer() => ShowStyleOffer = false;

    [RelayCommand]
    private void OpenLearnLink(LearnLink? link)
    {
        if (link?.Url != null)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = link.Url,
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Refreshes the recent projects list from the service.
    /// </summary>
    public void Refresh()
    {
        LoadRecentProjects();
    }

    /// <summary>
    /// Raised when the user requests to copy a project path to clipboard.
    /// Handled in the view code-behind.
    /// </summary>
    public event EventHandler<string>? CopyPathRequested;

}

public class RecentProjectItem
{
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string DirectoryPath { get; set; } = "";
    public DateTime LastOpened { get; set; }
    public string LastOpenedText { get; set; } = "";
    public bool IsPinned { get; set; }
    public bool Exists { get; set; } = true;

    /// <summary>Legacy: alias for DirectoryPath.</summary>
    public string Directory => DirectoryPath;
}

public class WalkthroughItem
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsCompleted { get; set; }
}

/// <summary>One style on the Start Page's offer.</summary>
public sealed record StyleChoice(string Id, string DisplayName, bool IsCurrent);

public class LearnLink
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "";
    public string? Url { get; set; }
}
