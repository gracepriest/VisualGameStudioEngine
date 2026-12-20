using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Shell.ViewModels.Dialogs;

/// <summary>Where a new project goes. The File menu item only picks the starting value.</summary>
public enum NewProjectDestination { OwnSolution, NewSolution, OpenSolution }

public enum NewProjectDialogTab { New, Existing, Recent }

public enum NewProjectOutcomeKind { Cancelled, Created, Open }

/// <summary>How the dialog ended. <see cref="Destination"/> is the one chosen when it ended, which decides what
/// happens next (open the project, load the new solution, or reload the open one).</summary>
public sealed record NewProjectOutcome(NewProjectOutcomeKind Kind, NewProjectDestination Destination, ProjectCreationResult? Result, string? Path)
{
    public static readonly NewProjectOutcome Cancelled = new(NewProjectOutcomeKind.Cancelled, NewProjectDestination.OwnSolution, null, null);
}

/// <summary>One template in the list. A template only C++ can build carries the C++ badge.</summary>
public sealed class TemplateEntry
{
    public TemplateEntry(ProjectTemplate template) => Template = template;
    public ProjectTemplate Template { get; }
    public string Name => Template.Name;
    public string Description => Template.ShortDescription is { Length: > 0 } s ? s : Template.Description;
    public bool IsCppOnly => Template.SupportedSolutionTypes.All(id => id == SolutionTypes.Cpp.Id);
    public bool IsCpp => Template.SupportedSolutionTypes.Contains(SolutionTypes.Cpp.Id);
    public bool IsBasicLang => Template.SupportedSolutionTypes.Any(id => id != SolutionTypes.Cpp.Id);
    public override string ToString() => Name;
}

/// <summary>
/// The template-first New Project dialog (one window, the Visual C++ 6 layout in Workbench 6). It holds what the
/// dialog shows and DRIVES a <see cref="NewProjectWizardViewModel"/> for everything that creates a project, so the
/// two cannot disagree about what a choice means. Its name and folder rules for a new solution are
/// <see cref="NewSolutionViewModel"/>'s, held, not copied.
/// </summary>
public partial class NewProjectDialogViewModel : ObservableObject
{
    // The order targets are offered in, by solution type.
    private static readonly string[] TargetOrder =
        { SolutionTypes.DotNet.Id, SolutionTypes.Msil.Id, SolutionTypes.Native.Id, SolutionTypes.JavaScript.Id, SolutionTypes.Llvm.Id, SolutionTypes.Cpp.Id };

    private readonly IProjectTemplateService _templateService;
    private readonly IRecentProjectsService? _recent;
    private readonly BasicLangSolution? _openSolution;
    private readonly Func<Task>? _saveOpenSolution;
    private readonly List<TemplateEntry> _allTemplates;
    private bool _driving;

    public NewProjectDialogViewModel(IProjectTemplateService templateService, ICppToolchainProbe toolchainProbe,
        IRecentProjectsService? recent = null, BasicLangSolution? openSolution = null, Func<Task>? saveOpenSolution = null,
        NewProjectDestination start = NewProjectDestination.OwnSolution)
    {
        _templateService = templateService;
        _recent = recent;
        _openSolution = openSolution;
        _saveOpenSolution = saveOpenSolution;

        Wizard = new NewProjectWizardViewModel(templateService, toolchainProbe);
        Solution = new NewSolutionViewModel();
        _folder = Wizard.Location;
        Solution.Location = _folder;
        _existingFolder = _folder;
        _destination = start == NewProjectDestination.OpenSolution && openSolution == null ? NewProjectDestination.OwnSolution : start;

        _allTemplates = templateService.GetAllProjectTemplates()
            .OrderBy(t => t.SupportedSolutionTypes.All(id => id == SolutionTypes.Cpp.Id)).ThenBy(t => t.Order)
            .Select(t => new TemplateEntry(t)).ToList();
        Categories = new[] { "All" }.Concat(_allTemplates.Select(t => t.Template.Category).Distinct().OrderBy(c => c)).ToList();

        Wizard.PropertyChanged += OnWizardChanged;
        Solution.PropertyChanged += (_, _) => Changed(nameof(CanCreate), nameof(DestinationProblem), nameof(PathPreview));
        RefreshTemplates();
        RefreshExisting();
    }

    /// <summary>The wizard this dialog drives. The view binds its name, framework, standard, namespace, git and
    /// folder options and its warnings straight to it.</summary>
    public NewProjectWizardViewModel Wizard { get; }

    /// <summary>The new solution's name and its rules.</summary>
    public NewSolutionViewModel Solution { get; }

    public NewProjectOutcome Outcome { get; private set; } = NewProjectOutcome.Cancelled;

    /// <summary>Raised when the dialog is done: created, an existing project picked, or cancelled.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Set by the view: a folder picker. Returns null when the user cancels.</summary>
    public Func<string, Task<string?>>? PickFolder { get; set; }

    /// <summary>True when this dialog opened by itself as the IDE started; it then offers to stop doing that.</summary>
    [ObservableProperty] private bool _openedAtStartup;
    [ObservableProperty] private bool _dontShowAtStartup;

    /// <summary>The templates as a list instead of large icons. Only the Classic finish's window offers the choice;
    /// <see cref="Services.NewProjectFlow"/> remembers it between openings.</summary>
    [ObservableProperty] private bool _showTemplatesAsList;

    // ----- New tab: templates -----

    public IReadOnlyList<string> Kinds { get; } = new[] { "All", "BasicLang", "C++" };
    public IReadOnlyList<string> Categories { get; }
    [ObservableProperty] private string _selectedKind = "All";
    [ObservableProperty] private string _selectedCategory = "All";
    public ObservableCollection<TemplateEntry> VisibleTemplates { get; } = new();
    [ObservableProperty] private TemplateEntry? _selectedTemplate;

    /// <summary>What the selected template can be compiled to: one per BasicLang backend it supports, and one per
    /// toolchain when it supports C++. MSIL and LLVM included, on purpose.</summary>
    public ObservableCollection<BackendOption> Targets { get; } = new();
    [ObservableProperty] private BackendOption? _selectedTarget;

    partial void OnSelectedKindChanged(string value) => RefreshTemplates();
    partial void OnSelectedCategoryChanged(string value) => RefreshTemplates();

    private void RefreshTemplates()
    {
        var shown = _allTemplates.Where(t => SelectedKind switch
            {
                "BasicLang" => t.IsBasicLang,
                "C++" => t.IsCpp,
                _ => true
            })
            .Where(t => SelectedCategory is "All" or null || t.Template.Category == SelectedCategory).ToList();
        // ⚠ A list bound to VisibleTemplates pushes "nothing selected" back while it is cleared. Ignore that, or the
        // filter costs the user their template and target.
        var keep = SelectedTemplate;
        _refreshing = true;
        try
        {
            VisibleTemplates.Clear();
            foreach (var t in shown) VisibleTemplates.Add(t);
        }
        finally { _refreshing = false; }
        SelectedTemplate = keep != null && VisibleTemplates.Contains(keep) ? keep : VisibleTemplates.FirstOrDefault();
    }

    private bool _refreshing;

    partial void OnSelectedTemplateChanged(TemplateEntry? value)
    {
        if (_refreshing) return;
        var kept = SelectedTarget;
        Targets.Clear();
        if (value != null)
        {
            foreach (var id in TargetOrder.Where(value.Template.SupportedSolutionTypes.Contains))
            {
                var language = id == SolutionTypes.Cpp.Id ? ProjectLanguage.Cpp : ProjectLanguage.BasicLang;
                foreach (var backend in NewProjectWizardViewModel.BackendsFor(language).Where(b => b.SolutionType.Id == id))
                    Targets.Add(backend);
            }
        }
        ApplyAvailability();
        SelectedTarget = Targets.FirstOrDefault(t => t.IsEnabled && Same(t, kept))
                         ?? Targets.FirstOrDefault(t => t.IsEnabled)
                         ?? Targets.FirstOrDefault();
        Changed(nameof(CanCreate));
    }

    partial void OnSelectedTargetChanged(BackendOption? value)
    {
        Drive();
        Changed(nameof(CanCreate));
    }

    private static bool Same(BackendOption a, BackendOption? b) =>
        b != null && a.SolutionType.Id == b.SolutionType.Id && a.ToolchainId == b.ToolchainId;

    /// <summary>Puts the wizard in the state this dialog shows. Order matters: the language rebuilds the backends, the
    /// backend rebuilds the templates (and may drop the template), so the template is set last.</summary>
    private void Drive()
    {
        if (_driving || SelectedTemplate == null || SelectedTarget == null) return;
        _driving = true;
        try
        {
            var language = SelectedTarget.ToolchainId != null ? ProjectLanguage.Cpp : ProjectLanguage.BasicLang;
            Wizard.SelectedLanguageOption = Wizard.Languages.First(l => l.Value == language);
            Wizard.SelectedBackend = Wizard.Backends.First(b => Same(b, SelectedTarget));
            Wizard.SelectedTemplate = SelectedTemplate.Template;
        }
        finally { _driving = false; }
    }

    private void OnWizardChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NewProjectWizardViewModel.Availability):
                ApplyAvailability();
                break;
            // ⚠ The probe moves the wizard off a toolchain it did not find. Follow it, or the dialog shows one target
            // and creates another.
            case nameof(NewProjectWizardViewModel.SelectedBackend) when !_driving && Wizard.SelectedBackend is { } moved:
                var match = Targets.FirstOrDefault(t => Same(t, moved));
                if (match != null && match != SelectedTarget)
                {
                    _driving = true;
                    try { SelectedTarget = match; }
                    finally { _driving = false; }
                }
                break;
            case nameof(NewProjectWizardViewModel.ProjectName):
            case nameof(NewProjectWizardViewModel.CreateSolutionFolder):
                Changed(nameof(PathPreview));
                break;
        }
        if (e.PropertyName is nameof(NewProjectWizardViewModel.CanCreate)) Changed(nameof(CanCreate));
    }

    private void ApplyAvailability()
    {
        if (Wizard.Availability is not { } found) return;
        foreach (var target in Targets.Where(t => t.ToolchainId != null))
        {
            var installed = target.ToolchainId switch
            {
                "llvm" => found.Llvm,
                "gcc" => found.Gcc,
                "msvc" => found.Msvc,
                _ => true
            };
            target.IsEnabled = installed;
            target.AvailabilityHint = installed ? null : "(not installed)";
        }
        if (SelectedTarget is { IsEnabled: false } && Targets.FirstOrDefault(t => t.IsEnabled && t.SolutionType.Id == SelectedTarget.SolutionType.Id) is { } next)
            SelectedTarget = next;
    }

    // ----- Where it goes -----

    [ObservableProperty] private NewProjectDestination _destination;

    /// <summary>The folder the user chose. Kept while the open solution's folder is shown instead.</summary>
    [ObservableProperty] private string _folder;

    public bool CanAddToOpenSolution => _openSolution != null;
    public string? OpenSolutionName => _openSolution?.SolutionName;
    public string AddToOpenSolutionText => _openSolution == null ? "Add to the open solution" : $"Add to the open solution ({_openSolution.SolutionName})";

    public bool IsOwnSolution { get => Destination == NewProjectDestination.OwnSolution; set { if (value) Destination = NewProjectDestination.OwnSolution; } }
    public bool IsNewSolution { get => Destination == NewProjectDestination.NewSolution; set { if (value) Destination = NewProjectDestination.NewSolution; } }
    public bool IsOpenSolution { get => Destination == NewProjectDestination.OpenSolution; set { if (value && CanAddToOpenSolution) Destination = NewProjectDestination.OpenSolution; } }

    public bool IsFolderLocked => Destination == NewProjectDestination.OpenSolution;
    public bool ShowGitOption => Destination != NewProjectDestination.OpenSolution;

    /// <summary>The folder box: the open solution's while adding to it, the user's otherwise.</summary>
    public string ShownFolder
    {
        get => IsFolderLocked ? _openSolution!.SolutionDirectory : Folder;
        set { if (!IsFolderLocked) Folder = value; }
    }

    partial void OnDestinationChanged(NewProjectDestination value) => Changed(nameof(IsOwnSolution), nameof(IsNewSolution),
        nameof(IsOpenSolution), nameof(IsFolderLocked), nameof(ShowGitOption), nameof(ShownFolder), nameof(PathPreview),
        nameof(DestinationProblem), nameof(CanCreate));

    partial void OnFolderChanged(string value)
    {
        Solution.Location = value;
        Changed(nameof(ShownFolder), nameof(PathPreview), nameof(CanCreate));
    }

    /// <summary>The folder the project itself will be created in, as the template service lays it out.</summary>
    public string PathPreview
    {
        get
        {
            var name = Wizard.ProjectName;
            if (string.IsNullOrWhiteSpace(name)) return "";
            return Destination switch
            {
                NewProjectDestination.OpenSolution => Path.Combine(_openSolution!.SolutionDirectory, name),
                NewProjectDestination.NewSolution => string.IsNullOrWhiteSpace(Solution.SolutionName) ? "" : Path.Combine(Folder, Solution.SolutionName, name),
                _ => Wizard.CreateSolutionFolder ? Path.Combine(Folder, name, name) : Path.Combine(Folder, name)
            };
        }
    }

    /// <summary>Why the chosen destination cannot be used yet; null when it can.</summary>
    public string? DestinationProblem => Destination == NewProjectDestination.NewSolution && Solution.ErrorMessage is { Length: > 0 } e ? e : null;

    public bool CanCreate =>
        !string.IsNullOrWhiteSpace(Wizard.ProjectName) && !string.IsNullOrWhiteSpace(Folder)
        && SelectedTemplate != null && SelectedTarget != null && !Wizard.IsCreating
        && (Destination != NewProjectDestination.NewSolution || Solution.CanConfirm)
        && (Destination != NewProjectDestination.OpenSolution || CanAddToOpenSolution);

    /// <summary>What creating now would pass to the template service.</summary>
    public CreateProjectOptions BuildCreateOptions()
    {
        Drive();
        Wizard.Location = Destination switch
        {
            NewProjectDestination.OpenSolution => _openSolution!.SolutionDirectory,
            NewProjectDestination.NewSolution => Path.Combine(Folder, Solution.SolutionName),
            _ => Folder
        };
        return Wizard.BuildCreateOptions();
    }

    // ----- Existing and Recent tabs: they only pick a path -----

    [ObservableProperty] private NewProjectDialogTab _selectedTab;
    [ObservableProperty] private string _existingFolder;
    public ObservableCollection<string> ExistingItems { get; } = new();
    public IReadOnlyList<RecentProjectInfo> RecentItems => _recent?.GetRecentProjects() ?? Array.Empty<RecentProjectInfo>();
    [ObservableProperty] private string? _pickedPath;

    public string AcceptText => SelectedTab == NewProjectDialogTab.New ? "OK" : "Open";

    /// <summary>The tab strip's index; the tabs are in <see cref="NewProjectDialogTab"/> order.</summary>
    public int SelectedTabIndex
    {
        get => (int)SelectedTab;
        set => SelectedTab = (NewProjectDialogTab)value;
    }

    /// <summary>OK creates on the New tab and opens the picked path on the others.</summary>
    public bool CanAccept => SelectedTab == NewProjectDialogTab.New ? CanCreate : !string.IsNullOrEmpty(PickedPath);

    [ObservableProperty] private RecentProjectInfo? _selectedRecent;

    partial void OnSelectedRecentChanged(RecentProjectInfo? value)
    {
        if (value != null) PickedPath = value.Path;
    }

    partial void OnSelectedTabChanged(NewProjectDialogTab value)
    {
        PickedPath = null;
        SelectedRecent = null;
        Changed(nameof(AcceptText), nameof(SelectedTabIndex));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(CanCreate) or nameof(PickedPath) or nameof(SelectedTab))
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(CanAccept)));
    }

    partial void OnExistingFolderChanged(string value) => RefreshExisting();

    private void RefreshExisting()
    {
        ExistingItems.Clear();
        if (!Directory.Exists(ExistingFolder)) return;
        try
        {
            // The folder and one level down, where a project usually sits. ⚠ An exact extension check: on Windows
            // "*.blproj" would also match "x.blprojx".
            foreach (var file in Directory.EnumerateFiles(ExistingFolder)
                         .Concat(Directory.EnumerateDirectories(ExistingFolder).SelectMany(d => Directory.EnumerateFiles(d)))
                         .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".blsln" or ".blproj")
                         .OrderBy(f => Path.GetExtension(f) != ".blsln").ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
                ExistingItems.Add(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder we cannot read lists nothing.
        }
    }

    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        if (PickFolder == null || IsFolderLocked) return;
        if (await PickFolder(Folder) is { Length: > 0 } picked) Folder = picked;
    }

    [RelayCommand]
    private async Task BrowseExistingAsync()
    {
        if (PickFolder == null) return;
        if (await PickFolder(ExistingFolder) is { Length: > 0 } picked) ExistingFolder = picked;
    }

    // ----- Ending -----

    /// <summary>OK on the New tab creates; Open on the others opens the picked path.</summary>
    [RelayCommand]
    private async Task AcceptAsync()
    {
        if (SelectedTab != NewProjectDialogTab.New)
        {
            if (string.IsNullOrEmpty(PickedPath)) return;
            Finish(new NewProjectOutcome(NewProjectOutcomeKind.Open, Destination, null, PickedPath));
            return;
        }

        if (!CanCreate) return;
        var destination = Destination;
        var solutionName = Solution.SolutionName;
        var folder = Folder;
        var open = _openSolution;
        BuildCreateOptions();
        Wizard.FinishAction = destination switch
        {
            NewProjectDestination.NewSolution => async first => SolutionWizardMapper.ToProjectResult(await _templateService.CreateSolutionAsync(
                SolutionWizardMapper.BuildSolutionOptions(solutionName, folder, Wizard.CreateGitRepository, first))),
            NewProjectDestination.OpenSolution => async options =>
            {
                // ⛔ Here, not before the dialog: the user can choose this destination after it opens.
                if (_saveOpenSolution != null) await _saveOpenSolution();
                return await _templateService.CreateProjectAsync(SolutionWizardMapper.BuildAddToSolutionOptions(options, open!));
            },
            _ => options => _templateService.CreateProjectAsync(options)
        };

        ProjectCreationResult? created = null;
        void OnCreated(object? sender, ProjectCreationResult result) => created = result;
        Wizard.ProjectCreated += OnCreated;
        try { await Wizard.CreateProjectCommand.ExecuteAsync(null); }
        finally { Wizard.ProjectCreated -= OnCreated; }

        // A failure is in Wizard.ErrorMessage, and the dialog stays open.
        if (created != null) Finish(new NewProjectOutcome(NewProjectOutcomeKind.Created, destination, created, null));
    }

    [RelayCommand]
    private void Cancel() => Finish(NewProjectOutcome.Cancelled);

    private void Finish(NewProjectOutcome outcome)
    {
        Outcome = outcome;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Changed(params string[] names)
    {
        foreach (var name in names) OnPropertyChanged(name);
    }
}
