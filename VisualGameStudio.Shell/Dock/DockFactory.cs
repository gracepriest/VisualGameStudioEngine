using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Shell.ViewModels.Documents;
using VisualGameStudio.Shell.ViewModels.Panels;

namespace VisualGameStudio.Shell.Dock;

/// <summary>
/// Which editor <see cref="DockFactory.CreateLayout"/> seeds the initial document area with when
/// there is no restored per-project session (fresh start / no project). Mirrors VS Code's
/// <c>workbench.startupEditor</c>. <see cref="NewUntitledFile"/> can't be materialized inside
/// CreateLayout (it needs the editor view-model machinery in MainWindowViewModel), so CreateLayout
/// treats it the same as <see cref="None"/> — an empty document dock — and MainWindowViewModel
/// creates the untitled file after InitLayout.
/// </summary>
public enum StartupEditorMode
{
    WelcomePage,
    None,
    NewUntitledFile,

    /// <summary>The Start Page, with the New Project dialog over it (MainWindowViewModel.ShowStartupNewProjectAsync).</summary>
    NewProjectDialog
}

/// <summary>View ▸ Editor Layout's arrangements of editor groups (plan Task 5.3).</summary>
public enum EditorGroupLayout
{
    Single,
    TwoColumns,
    Grid
}

public class DockFactory : Factory
{
    public event EventHandler<string>? DocumentClosed;

    // Optional so headless dock tests can keep using `new DockFactory()`; the DI container injects
    // the real service (registered in ServiceConfiguration). Reads workbench.startupEditor /
    // workbench.sideBar.location at CreateLayout time.
    private readonly ISettingsService? _settingsService;

    public DockFactory(ISettingsService? settingsService = null)
    {
        _settingsService = settingsService;
        DesignerTools = new ViewModels.Designer.DesignerToolsViewModel(GetActiveDocument);
        DesignerTools.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModels.Designer.DesignerToolsViewModel.Form)) FollowDesignerForm();
        };

        // Name the workbench-layout consumers so the Phase 3 contract test knows these dialog
        // settings are live. startupEditor is also (co-)consumed by MainWindowViewModel (the
        // newUntitledFile branch) and the Welcome page's "Show welcome on startup" checkbox.
        SettingsConsumerRegistry.RegisterConsumer(
            "workbench.startupEditor",
            "DockFactory.CreateLayout → initial document (welcomePage vs empty)");
        SettingsConsumerRegistry.RegisterConsumer(
            "workbench.sideBar.location",
            "DockFactory.CreateLayout → root child order (left/right)");
    }

    /// <summary>
    /// Resolves <c>workbench.startupEditor</c> to a <see cref="StartupEditorMode"/>. Pure (no
    /// Avalonia / dock state) so the startup-editor decision is unit-testable. A null service or an
    /// unrecognized value resolves to <see cref="StartupEditorMode.WelcomePage"/> (the schema default).
    /// </summary>
    public static StartupEditorMode ResolveStartupEditorMode(ISettingsService? settings)
    {
        var value = settings?.Get<string>("workbench.startupEditor", "welcomePage") ?? "welcomePage";
        return value switch
        {
            "none" => StartupEditorMode.None,
            "newUntitledFile" => StartupEditorMode.NewUntitledFile,
            "newProjectDialog" => StartupEditorMode.NewProjectDialog,
            _ => StartupEditorMode.WelcomePage
        };
    }

    /// <summary>
    /// True when <c>workbench.sideBar.location</c> is <c>right</c>. Pure so the sidebar-placement
    /// decision is unit-testable. Restart-scoped: only <see cref="CreateLayout"/> reads it, so a live
    /// change takes effect on the next layout build (fresh start / reset), not immediately.
    /// </summary>
    public static bool IsSideBarOnRight(ISettingsService? settings)
        => string.Equals(
            settings?.Get<string>("workbench.sideBar.location", "left"),
            "right",
            StringComparison.OrdinalIgnoreCase);

    private SolutionExplorerViewModel? _solutionExplorer;
    private OutputPanelViewModel? _outputPanel;
    private ErrorListViewModel? _errorList;
    private CallStackViewModel? _callStack;
    private VariablesViewModel? _variables;
    private BreakpointsViewModel? _breakpoints;
    private FindInFilesViewModel? _findInFiles;
    private TerminalViewModel? _terminal;
    private GitChangesViewModel? _gitChanges;
    private GitBranchesViewModel? _gitBranches;
    private GitStashViewModel? _gitStash;
    private GitBlameViewModel? _gitBlame;
    private WatchViewModel? _watch;
    private ImmediateWindowViewModel? _immediateWindow;
    private DocumentOutlineViewModel? _documentOutline;
    private BookmarksViewModel? _bookmarks;
    private ExtensionsViewModel? _extensions;
    private ProblemsViewModel? _problems;
    private DebugConsoleViewModel? _debugConsole;
    private ThreadsViewModel? _threads;
    private TimelineViewModel? _timeline;
    private CallHierarchyViewModel? _callHierarchy;
    private DocumentDock? _documentDock;
    private IRootDock? _rootDock;
    private ProportionalDock? _leftDock;
    private ProportionalDock? _mainArea;
    private ProportionalDock? _bottomDock;

    /// <summary>What the docked Toolbox and Properties windows show: the active form's own (plan Task 4.3).</summary>
    public ViewModels.Designer.DesignerToolsViewModel DesignerTools { get; }

    // Saved proportions for maximize/restore
    private double _savedLeftProportion;
    private double _savedDocumentProportion;
    private double _savedBottomProportion;
    private double _savedMainAreaProportion;
    private bool _isBottomPanelMaximized;

    public void SetViewModels(
        SolutionExplorerViewModel solutionExplorer,
        OutputPanelViewModel outputPanel,
        ErrorListViewModel errorList,
        CallStackViewModel? callStack = null,
        VariablesViewModel? variables = null,
        BreakpointsViewModel? breakpoints = null,
        FindInFilesViewModel? findInFiles = null,
        TerminalViewModel? terminal = null,
        GitChangesViewModel? gitChanges = null,
        GitBranchesViewModel? gitBranches = null,
        GitStashViewModel? gitStash = null,
        GitBlameViewModel? gitBlame = null,
        WatchViewModel? watch = null,
        ImmediateWindowViewModel? immediateWindow = null,
        DocumentOutlineViewModel? documentOutline = null,
        BookmarksViewModel? bookmarks = null,
        ExtensionsViewModel? extensions = null,
        ProblemsViewModel? problems = null,
        DebugConsoleViewModel? debugConsole = null,
        ThreadsViewModel? threads = null,
        TimelineViewModel? timeline = null,
        CallHierarchyViewModel? callHierarchy = null)
    {
        _solutionExplorer = solutionExplorer;
        _outputPanel = outputPanel;
        _errorList = errorList;
        _callStack = callStack;
        _variables = variables;
        _breakpoints = breakpoints;
        _findInFiles = findInFiles;
        _terminal = terminal;
        _gitChanges = gitChanges;
        _gitBranches = gitBranches;
        _gitStash = gitStash;
        _gitBlame = gitBlame;
        _watch = watch;
        _immediateWindow = immediateWindow;
        _documentOutline = documentOutline;
        _bookmarks = bookmarks;
        _extensions = extensions;
        _problems = problems;
        _debugConsole = debugConsole;
        _threads = threads;
        _timeline = timeline;
        _callHierarchy = callHierarchy;
    }

    public override IRootDock CreateLayout()
    {
        // workbench.startupEditor governs the initial document area only when there is no restored
        // per-project session (fresh start / no project). Per-project layout restore
        // (RestoreWorkspaceStateAsync → TryApplyLayout) fully replaces this layout, so restore always
        // takes precedence. WelcomePage seeds the Start Page here; None / NewUntitledFile start with an
        // empty document dock (MainWindowViewModel materializes the untitled file after InitLayout).
        var startupMode = ResolveStartupEditorMode(_settingsService);
        ForgetHiddenRegions(); // a new tree shows both regions
        _activeGroup = null;

        // Every tool is made by the one factory map; the preset says which ones each region starts with and in what
        // order (plan Task 4.2). Modern's preset is pinned to today's tree by LayoutPresetTests.
        var make = GetToolFactoryMap();

        // Welcome document
        var welcomeDocument = new WelcomeDocument
        {
            Id = "Welcome",
            Title = "Start Page"
        };

        // Left tool dock: Modern's side bar, Workbench 6's Workspace window.
        var leftTools = Preset.LeftTools.Select(id => make[id]()).ToArray();
        _leftDock = new ProportionalDock
        {
            Id = "LeftDock",
            Proportion = 0.2,
            Orientation = Orientation.Vertical,
            VisibleDockables = CreateList<IDockable>(
                new ToolDock
                {
                    Id = "LeftTools",
                    VisibleDockables = CreateList<IDockable>(leftTools),
                    ActiveDockable = leftTools.FirstOrDefault(),
                    Alignment = Alignment.Left,
                    GripMode = GripMode.Visible
                }
            )
        };
        var leftDock = _leftDock;

        // Document area. Seed the Welcome document only for the welcomePage startup mode; None and
        // NewUntitledFile start empty (see startupMode note at the top of CreateLayout).
        // The New Project dialog opens over the Start Page, which is still there if the dialog is cancelled.
        var seedWelcome = startupMode is StartupEditorMode.WelcomePage or StartupEditorMode.NewProjectDialog;
        _documentDock = new DocumentDock
        {
            Id = "DocumentDock",
            Title = "Documents",
            Proportion = 0.6,
            VisibleDockables = seedWelcome
                ? CreateList<IDockable>(welcomeDocument)
                : CreateList<IDockable>(),
            ActiveDockable = seedWelcome ? welcomeDocument : null,
            CanCreateDocument = false,
            IsCollapsable = false
        };

        // The seven debug tool windows (Call Stack, Variables, Breakpoints, Watch, Immediate,
        // Debug Console, Threads) are intentionally NOT seeded into the default layout's bottom bar: a fresh IDE
        // opens without them so the bottom bar isn't cluttered before you debug. They are created on
        // demand by ActivateTool (View ▸ Debug Windows menu, via GetToolFactoryMap), which rebuilds
        // their BottomRightTools group in the bottom region. See DockStartupLayoutTests. (Workbench 6 keeps
        // Breakpoints in its Workspace window as the Debug tab.)
        //
        // Bottom tool dock: the general tool group only. The debug tools' BottomRightTools group is no longer seeded
        // here — it's rebuilt on demand when a debug window is opened (ActivateTool → EnsureBottomRegion),
        // so a fresh IDE shows a clean bottom bar.
        var bottomTools = Preset.BottomTools.Select(id => make[id]()).ToArray();
        var bottomLeftTools = new ToolDock
        {
            Id = "BottomLeftTools",
            Title = "Output",
            Proportion = 0.5,
            VisibleDockables = CreateList<IDockable>(bottomTools),
            ActiveDockable = bottomTools.FirstOrDefault(),
            Alignment = Alignment.Bottom,
            GripMode = GripMode.Visible
        };

        // Single child until a debug window is opened; the ProportionalDock lets the general group
        // fill the bar, and EnsureBottomRegion adds the BottomRightTools group + splitter on demand.
        _bottomDock = new ProportionalDock
        {
            Id = "BottomDock",
            Proportion = 0.35,
            Orientation = Orientation.Horizontal,
            VisibleDockables = CreateList<IDockable>(
                bottomLeftTools
            )
        };
        var bottomDock = _bottomDock;

        // Main content area (documents + bottom tools)
        _mainArea = new ProportionalDock
        {
            Id = "MainArea",
            Orientation = Orientation.Vertical,
            VisibleDockables = CreateList<IDockable>(
                _documentDock,
                new ProportionalDockSplitter(),
                bottomDock
            )
        };
        var mainArea = _mainArea;

        // Root layout. workbench.sideBar.location flips the CHILD ORDER only — the sidebar keeps its
        // Id "LeftDock" (and inner "LeftTools") so the reopen-resilience helpers (FindHomeToolDock /
        // EnsureLeftRegion) and per-project layout restore keep working unchanged; only the geometry
        // moves. Restart-scoped: this is read once per layout build.
        var rootLayout = new ProportionalDock
        {
            Orientation = Orientation.Horizontal,
            VisibleDockables = IsSideBarOnRight(_settingsService)
                ? CreateList<IDockable>(
                    mainArea,
                    new ProportionalDockSplitter(),
                    leftDock)
                : CreateList<IDockable>(
                    leftDock,
                    new ProportionalDockSplitter(),
                    mainArea)
        };

        // Visual Basic 6's Project and Properties column. Presets that start nothing there get no right-hand region.
        if (Preset.RightTopTools.Count + Preset.RightBottomTools.Count > 0)
        {
            var right = NewRightRegion();
            foreach (var (id, tools) in new[] { ("RightTopTools", Preset.RightTopTools), ("RightBottomTools", Preset.RightBottomTools) })
            {
                if (tools.Count == 0) continue;
                var made = tools.Select(t => make[t]()).ToArray();
                if (right.VisibleDockables!.Count > 0) right.VisibleDockables.Add(new ProportionalDockSplitter());
                right.VisibleDockables.Add(new ToolDock
                {
                    Id = id,
                    Proportion = id == "RightTopTools" ? 0.4 : double.NaN,
                    VisibleDockables = CreateList<IDockable>(made),
                    ActiveDockable = made.FirstOrDefault(),
                    Alignment = Alignment.Right,
                    GripMode = GripMode.Visible
                });
            }
            rootLayout.VisibleDockables!.Add(new ProportionalDockSplitter());
            rootLayout.VisibleDockables.Add(right);
        }

        _rootDock = CreateRootDock();
        _rootDock.Id = "Root";
        _rootDock.Title = "Root";
        _rootDock.ActiveDockable = rootLayout;
        _rootDock.DefaultDockable = rootLayout;
        _rootDock.VisibleDockables = CreateList<IDockable>(rootLayout);

        return _rootDock;
    }

    public override void InitLayout(IDockable layout)
    {
        ContextLocator = new Dictionary<string, Func<object?>>
        {
            ["SolutionExplorer"] = () => _solutionExplorer,
            ["Output"] = () => _outputPanel,
            ["ErrorList"] = () => _errorList,
            ["CallStack"] = () => _callStack,
            ["Variables"] = () => _variables,
            ["Breakpoints"] = () => _breakpoints,
            ["FindInFiles"] = () => _findInFiles,
            ["Terminal"] = () => _terminal,
            ["GitChanges"] = () => _gitChanges,
            ["GitBranches"] = () => _gitBranches,
            ["GitStash"] = () => _gitStash,
            ["GitBlame"] = () => _gitBlame,
            ["Watch"] = () => _watch,
            ["DocumentOutline"] = () => _documentOutline,
            ["Bookmarks"] = () => _bookmarks,
            ["Extensions"] = () => _extensions,
            ["Problems"] = () => _problems,
            ["DebugConsole"] = () => _debugConsole,
            ["Threads"] = () => _threads,
            ["Timeline"] = () => _timeline,
            ["CallHierarchy"] = () => _callHierarchy,
            ["Toolbox"] = () => DesignerTools,
            ["Properties"] = () => DesignerTools
        };

        DockableLocator = new Dictionary<string, Func<IDockable?>>
        {
            ["Root"] = () => _rootDock,
            ["DocumentDock"] = () => _documentDock
        };

        HostWindowLocator = new Dictionary<string, Func<IHostWindow?>>
        {
            // Real Avalonia floating-window host so a panel can be popped out into its own window and
            // dragged back / re-docked. (The old no-op stub extracted the panel into a non-presenting
            // window, making it vanish — that's the bug we hit before.) Docking works via the dock
            // adorner arrows; floating is the drop-onto-empty-space path.
            // Register with ThemeManager so a floated panel inherits the High-Contrast class before it
            // renders (the global Loaded hook also covers it, but this stamps it at creation time).
            [nameof(IDockWindow)] = () =>
            {
                var hostWindow = new FloatingWindow(this);
                ThemeManager.Register(hostWindow);
                return hostWindow;
            }
        };

        base.InitLayout(layout);

        // base.InitLayout wires Owner on every nested dockable but leaves their Factory null.
        // Dock's drag/drop executes each move through sourceDockableOwner.Factory / targetDock.Factory,
        // so a null Factory makes every drop a silent no-op — panels can't be moved or repositioned.
        // Assign the factory across the whole tree so docking works.
        WireFactory(layout);
    }

    /// <summary>
    /// Sets <see cref="IDockable.Factory"/> to this factory on every dockable in the tree. Required
    /// for drag/drop reposition to work (see <see cref="InitLayout"/>).
    /// </summary>
    private void WireFactory(IDockable dockable)
    {
        dockable.Factory = this;
        if (dockable is IDock dock && dock.VisibleDockables != null)
        {
            foreach (var child in dock.VisibleDockables)
            {
                WireFactory(child);
            }
        }
    }

    /// <summary>
    /// Toggles the bottom panel between maximized (fills entire content area) and normal layout.
    /// When maximized, the left sidebar and document area are collapsed; the bottom panel fills the space.
    /// </summary>
    /// <returns>True if the bottom panel is now maximized, false if restored.</returns>
    public bool ToggleBottomPanelMaximize()
    {
        ShowPanel(); // maximizing a hidden panel shows it first
        if (_leftDock == null || _documentDock == null || _bottomDock == null || _mainArea == null)
            return false;

        if (_isBottomPanelMaximized)
        {
            // Restore saved proportions
            _leftDock.Proportion = _savedLeftProportion;
            if (_savedDocumentArea != null) _savedDocumentArea.Proportion = _savedDocumentProportion;
            _bottomDock.Proportion = _savedBottomProportion;
            _isBottomPanelMaximized = false;
        }
        else
        {
            // With editor groups the main group sits inside a split: the documents' share of MainArea is that split's.
            _savedDocumentArea = DocumentArea();

            // Save current proportions
            _savedLeftProportion = _leftDock.Proportion;
            _savedDocumentProportion = _savedDocumentArea.Proportion;
            _savedBottomProportion = _bottomDock.Proportion;

            // Maximize: collapse sidebar and documents, expand bottom panel
            _leftDock.Proportion = 0.001;
            _savedDocumentArea.Proportion = 0.001;
            _bottomDock.Proportion = 0.998;
            _isBottomPanelMaximized = true;
        }

        return _isBottomPanelMaximized;
    }

    private IDock? _savedDocumentArea;

    /// <summary>The child of MainArea that holds the editor groups: the main group itself, or the split it is in.</summary>
    private IDock DocumentArea()
    {
        for (IDockable? d = _documentDock; d != null; d = d.Owner)
        {
            if (d.Owner == _mainArea && d is IDock area) return area;
        }
        return _documentDock!;
    }

    /// <summary>
    /// Gets whether the bottom panel is currently maximized.
    /// </summary>
    public bool IsBottomPanelMaximized => _isBottomPanelMaximized;

    /// <summary>
    /// Restores the bottom panel from maximized state if it is currently maximized.
    /// </summary>
    public void RestoreBottomPanelIfMaximized()
    {
        if (_isBottomPanelMaximized)
        {
            ToggleBottomPanelMaximize();
        }
    }

    /// <summary>
    /// A region taken out of the tree by a toggle (plan Task 5.1). The SAME dock object is kept, so it comes back with
    /// its windows, its active tab and its size; <see cref="WasFirst"/> says which side of its parent it was on.
    /// </summary>
    private sealed record HiddenRegion(ProportionalDock Region, bool WasFirst);

    private HiddenRegion? _hiddenSideBar;
    private HiddenRegion? _hiddenPanel;

    /// <summary>Raised when the side bar or the panel is hidden or shown, by a toggle, by opening a window in it, or by a new arrangement.</summary>
    public event EventHandler? RegionVisibilityChanged;

    private void ForgetHiddenRegions()
    {
        if (_hiddenSideBar == null && _hiddenPanel == null) return;
        _hiddenSideBar = _hiddenPanel = null;
        RegionVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>False while View ▸ Side Bar has the side bar put away.</summary>
    public bool IsSideBarVisible => _hiddenSideBar == null;

    /// <summary>False while View ▸ Panel has the bottom panel put away.</summary>
    public bool IsPanelVisible => _hiddenPanel == null;

    /// <summary>Hides the side bar, or brings it back as it was. Returns whether it is now shown.</summary>
    public bool ToggleSideBar()
    {
        if (_hiddenSideBar != null)
        {
            ShowSideBar();
            return true;
        }

        _hiddenSideBar = Hide("LeftDock");
        if (_hiddenSideBar != null) RegionVisibilityChanged?.Invoke(this, EventArgs.Empty);
        return _hiddenSideBar == null;
    }

    /// <summary>Hides the bottom panel, debug windows and all, or brings it back as it was. Returns whether it is now shown.</summary>
    public bool TogglePanel()
    {
        if (_hiddenPanel != null)
        {
            ShowPanel();
            return true;
        }

        _hiddenPanel = Hide("BottomDock");
        if (_hiddenPanel != null) RegionVisibilityChanged?.Invoke(this, EventArgs.Empty);
        return _hiddenPanel == null;
    }

    private HiddenRegion? Hide(string regionId)
    {
        if (_rootDock == null) return null;
        RestoreBottomPanelIfMaximized(); // maximize keeps sizes for the regions; it must not keep a hidden one's

        if (FindDockableWithParent(_rootDock, regionId, null) is not (ProportionalDock region, IDock { VisibleDockables: { } siblings } parent))
            return null; // the user has already closed everything in it: nothing to hide

        var wasFirst = siblings.IndexOf(region) == 0;
        RemoveDockable(region, collapse: false);
        RemoveStraySplitters(parent);
        return new HiddenRegion(region, wasFirst);
    }

    private void ShowSideBar()
    {
        if (_hiddenSideBar is not { } hidden) return;
        _hiddenSideBar = null;
        PutBack(hidden, RootLayout());
        _leftDock = hidden.Region;
        RegionVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowPanel()
    {
        if (_hiddenPanel is not { } hidden) return;
        _hiddenPanel = null;
        PutBack(hidden, EnsureMainArea());
        _bottomDock = hidden.Region;
        RegionVisibilityChanged?.Invoke(this, EventArgs.Empty);
    }

    private void PutBack(HiddenRegion hidden, ProportionalDock parent)
    {
        if (hidden.WasFirst && parent.VisibleDockables is { Count: > 0 })
        {
            InsertDockable(parent, hidden.Region, 0);
            InsertDockable(parent, new ProportionalDockSplitter(), 1);
        }
        else
        {
            if (parent.VisibleDockables is { Count: > 0 })
                AddDockable(parent, new ProportionalDockSplitter());
            AddDockable(parent, hidden.Region);
        }
    }

    /// <summary>A splitter belongs between two docks: one left at either end, or beside another, goes.</summary>
    private void RemoveStraySplitters(IDock parent)
    {
        if (parent.VisibleDockables is not { } children) return;
        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (children[i] is not IProportionalDockSplitter) continue;
            var atAnEnd = i == 0 || i == children.Count - 1;
            var besideAnother = i > 0 && children[i - 1] is IProportionalDockSplitter;
            if (atAnEnd || besideAnother) RemoveDockable(children[i], collapse: false);
        }
    }

    /// <summary>
    /// Opening a window that lives in a hidden region shows the region, as VS Code does. Without it the reopen helpers
    /// would find no region and build a second one beside the hidden one.
    /// </summary>
    private void RevealRegionFor(string toolId)
    {
        var openNow = _rootDock != null && FindDockableById(_rootDock, toolId) != null;
        var home = HomeOf(toolId);
        var homeIsLeft = home == "LeftTools";
        // ⚠ Not "anything not left": the right-hand column (Visual Basic 6, the designer's windows) is neither, and opening
        // Properties must not bring back a bottom panel the user hid.
        var homeIsBottom = home is "BottomLeftTools" or "BottomRightTools";

        if (_hiddenSideBar != null && (FindDockableById(_hiddenSideBar.Region, toolId) != null || (!openNow && homeIsLeft)))
            ShowSideBar();
        if (_hiddenPanel != null && (FindDockableById(_hiddenPanel.Region, toolId) != null || (!openNow && homeIsBottom)))
            ShowPanel();
    }

    /// <summary>The hidden regions, so a search for a window can look in them too.</summary>
    private IEnumerable<IDockable> HiddenRegions()
    {
        if (_hiddenSideBar != null) yield return _hiddenSideBar.Region;
        if (_hiddenPanel != null) yield return _hiddenPanel.Region;
    }

    /// <summary>
    /// Asks about unsaved documents that are about to close. True lets them close, saved or not. Without it nothing asks.
    /// </summary>
    public Func<IReadOnlyList<CodeEditorDocumentViewModel>, Task<bool>>? ConfirmClose { get; set; }

    /// <summary>True while a close that has already been answered runs: nothing may ask a second time.</summary>
    public bool CloseIsConfirmed { get; private set; }

    private readonly List<(object Closing, CodeEditorDocumentViewModel[] Unsaved, Action Close)> _closeRequests = new();
    private bool _asking;

    /// <summary>Runs a close the user has already answered for.</summary>
    public void CloseWithoutAsking(Action close)
    {
        var outer = CloseIsConfirmed;
        CloseIsConfirmed = true;
        try
        {
            close();
        }
        finally
        {
            CloseIsConfirmed = outer;
        }
    }

    /// <summary>
    /// Holds a close back when it would take unsaved documents with it, and runs <paramref name="close"/> later if the
    /// user agrees. Requests made by one gesture share one question: the tab menu's Close All closes tab by tab.
    /// </summary>
    private bool MustAskFirst(object closing, IEnumerable<IDockable?> contents, Action close)
    {
        if (CloseIsConfirmed || ConfirmClose == null) return false;

        var unsaved = contents.SelectMany(c => DocumentTabs(c, withStartPage: false)).OfType<CodeEditorDocument>()
            .Select(tab => tab.ViewModel).OfType<CodeEditorDocumentViewModel>()
            .Where(document => document.IsDirty).ToArray();
        if (unsaved.Length == 0) return false;

        if (_closeRequests.All(request => request.Closing != closing))
        {
            _closeRequests.Add((closing, unsaved, close));
            if (!_asking) _ = AskAndCloseAsync();
        }

        return true;
    }

    private async Task AskAndCloseAsync()
    {
        _asking = true;
        try
        {
            // Let the gesture finish first: it may reach more tabs.
            await Task.Yield();

            while (_closeRequests.Count > 0)
            {
                var asked = _closeRequests.ToArray();
                var agreed = await ConfirmClose!(asked.SelectMany(request => request.Unsaved).Distinct().ToList());
                _closeRequests.RemoveAll(request => asked.Any(a => a.Closing == request.Closing));
                if (!agreed) continue;

                CloseWithoutAsking(() =>
                {
                    foreach (var request in asked) request.Close();
                });
            }
        }
        finally
        {
            _closeRequests.Clear();
            _asking = false;
        }
    }

    /// <summary>
    /// Whether a floating window may close now. A window torn off another one closes with it and is asked first, so it
    /// answers for both.
    /// </summary>
    internal bool MayClose(FloatingWindow window, bool withItsOwner)
    {
        if (withItsOwner && window.Owner is FloatingWindow owner) window = owner;

        return !MustAskFirst(window, Contents(window), window.Close);

        static IEnumerable<IDockable?> Contents(FloatingWindow w) =>
            w.OwnedWindows.OfType<FloatingWindow>().SelectMany(Contents).Prepend(w.Window?.Layout);
    }

    public override void CloseDockable(IDockable dockable)
    {
        if (MustAskFirst(dockable, new[] { dockable }, () => CloseDockable(dockable))) return;

        // Fire DocumentClosed event before closing if it's a code editor document
        if (dockable is CodeEditorDocument editorDoc && editorDoc.ViewModel?.FilePath != null)
        {
            DocumentClosed?.Invoke(this, editorDoc.ViewModel.FilePath);
        }

        base.CloseDockable(dockable);
        // A designer window the user closes is no longer one the IDE opened: a later reopen is theirs.
        if (!_followingForm && dockable.Id is { } closedId) _shownForForm.Remove(closedId);
        if (dockable is ExtensionTreeTool { Id: { } treeId }) _closedExtensionTrees.Add(treeId);
        TidyGroups();
        DesignerTools.Refresh();
    }

    // ── Editor groups (plan Phase 5, Task 5.2) ──────────────────────────────────────────────────────────────────────
    // ⛔ Every question about documents is answered from the TREE: a tab dragged into a second group, or into a floating
    // window, is as much an open document as one in the main group. _documentDock is only "the group that never closes".

    private IDocumentDock? _activeGroup;
    private bool _arranging;
    private bool _tidying;

    /// <summary>Every editor group, the main window's first (in tree order), then the floating windows'.</summary>
    public IReadOnlyList<IDocumentDock> DocumentGroups()
    {
        var groups = new List<IDocumentDock>();
        if (_rootDock == null) return groups;

        Collect(_rootDock);
        foreach (var window in _rootDock.Windows ?? Enumerable.Empty<IDockWindow>())
        {
            if (window.Layout != null) Collect(window.Layout);
        }
        return groups;

        void Collect(IDockable dockable)
        {
            if (dockable is IDocumentDock group) groups.Add(group);
            else if (dockable is IDock { VisibleDockables: { } children })
                foreach (var child in children) Collect(child);
        }
    }

    /// <summary>The group last focused, while it is still open; otherwise the main one. New files open here.</summary>
    public IDocumentDock? ActiveGroup
    {
        get
        {
            var groups = DocumentGroups();
            if (_activeGroup != null && groups.Contains(_activeGroup)) return _activeGroup;
            // The main group, if it is still in the tree; never a detached dock no one can see.
            return _documentDock != null && groups.Contains(_documentDock) ? _documentDock : groups.FirstOrDefault() ?? _documentDock;
        }
    }

    /// <summary>
    /// ⚠ Floating a tab copies its group's id onto the new window's group, so a file floated out of the main group sits in
    /// a second "DocumentDock" (measured). Only the main group may carry that id: a session would put the floated file
    /// back in the main group, and the heir rule in <see cref="TidyGroups"/> could not tell the two apart.
    /// </summary>
    private void GiveEveryGroupItsOwnId()
    {
        var seen = new HashSet<string>();
        if (_documentDock?.Id is { Length: > 0 } mainId && DocumentGroups().Contains(_documentDock)) seen.Add(mainId);
        foreach (var group in DocumentGroups())
        {
            if (ReferenceEquals(group, _documentDock)) continue;
            if (string.IsNullOrEmpty(group.Id) || !seen.Add(group.Id))
            {
                group.Id = $"DocumentGroup-{Guid.NewGuid():N}"[..22];
                seen.Add(group.Id);
            }
        }
    }

    public override void OnWindowAdded(IDockWindow? window)
    {
        base.OnWindowAdded(window);
        GiveEveryGroupItsOwnId();
    }

    private bool InMainWindow(IDockable dockable)
    {
        for (IDockable? d = dockable; d != null; d = d.Owner)
        {
            if (ReferenceEquals(d, _rootDock)) return true;
        }
        return false;
    }

    private IEnumerable<IDockable> AllDocumentTabs() =>
        DocumentGroups().SelectMany(g => g.VisibleDockables ?? Enumerable.Empty<IDockable>());

    /// <summary>A group made by a drag or a Move command gets an id of its own; Dock leaves it empty.</summary>
    public override IDocumentDock CreateDocumentDock()
    {
        var group = base.CreateDocumentDock();
        if (string.IsNullOrEmpty(group.Id)) group.Id = $"DocumentGroup-{Guid.NewGuid():N}"[..22];
        group.CanCreateDocument = false;
        return group;
    }

    public override void OnFocusedDockableChanged(IDockable? dockable)
    {
        NoteGroup(dockable);
        base.OnFocusedDockableChanged(dockable);
        DesignerTools.Refresh();
    }

    public override void OnActiveDockableChanged(IDockable? dockable)
    {
        NoteGroup(dockable);
        base.OnActiveDockableChanged(dockable);
        DesignerTools.Refresh();
    }

    /// <summary>A tool taking focus leaves the last document group active, as VS Code does.</summary>
    private void NoteGroup(IDockable? dockable)
    {
        if ((dockable as IDocumentDock ?? dockable?.Owner as IDocumentDock) is { } group) _activeGroup = group;
    }

    public override void OnDockableMoved(IDockable? dockable)
    {
        base.OnDockableMoved(dockable);
        TidyGroupsSoon();
    }

    public override void OnDockableRemoved(IDockable? dockable)
    {
        base.OnDockableRemoved(dockable);
        TidyGroupsSoon();
    }

    /// <summary>
    /// After a drag, once Dock has finished re-shaping the tree: never in the middle of its own move, where a group can
    /// be briefly out of the tree or briefly empty.
    /// </summary>
    private void TidyGroupsSoon()
    {
        if (_arranging || _tidying) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(TidyGroups, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// An emptied group closes, unless it is the only one (spec §5.6). Dock already closes an emptied extra group; the
    /// main group cannot close itself, so when it empties while another group has files, that group takes over its id and
    /// becomes the one that never closes. A restored group whose files are gone closes too.
    /// </summary>
    public void TidyGroups()
    {
        if (_arranging || _tidying || _holdingGroups > 0) return;
        _tidying = true;
        try
        {
            GiveEveryGroupItsOwnId();
            var groups = DocumentGroups();
            if (groups.Count < 2) return;

            var empty = groups.Where(g => g.VisibleDockables is not { Count: > 0 }).ToList();
            var keep = groups.Except(empty).ToList();
            if (empty.Count == 0) return;
            if (keep.Count == 0)
            {
                // Nothing has files: the main group stays, as it does when there is only one.
                var stay = _documentDock != null && empty.Contains(_documentDock) ? _documentDock : empty[0];
                empty.Remove(stay);
                keep.Add(stay);
            }

            if (_documentDock == null || empty.Contains(_documentDock))
            {
                // ⛔ Only a group in the MAIN window may inherit: a floating window can close, and the main window must
                // always keep an editor area (EnsureMainArea and the panel rely on DocumentDock living there). With every
                // file in floating windows, the main group stays, empty.
                var mainTree = groups.Where(InMainWindow).ToHashSet();
                var heir = keep.FirstOrDefault(g => mainTree.Contains(g));
                if (heir == null)
                {
                    if (_documentDock != null) empty.Remove(_documentDock);
                }
                else
                {
                    if (_documentDock != null) _documentDock.Id = "";
                    heir.Id = "DocumentDock";
                    heir.IsCollapsable = false;
                    _documentDock = heir as DocumentDock ?? _documentDock;
                }
            }

            foreach (var group in empty)
            {
                if (group.Owner is IDock owner)
                {
                    RemoveDockable(group, collapse: true);
                    RemoveStraySplitters(owner);
                }
            }
        }
        finally
        {
            _tidying = false;
        }
    }

    // ── Move and split (plan Task 5.3) ──

    /// <summary>
    /// Moves <paramref name="document"/> into a new group on <paramref name="side"/> of the group it is in (VS Code's Move
    /// Editor into Right/Below Group). False, and nothing moves, when it is the only tab there: the old group would close
    /// and leave the file where it was.
    /// </summary>
    public bool MoveToNewGroup(CodeEditorDocumentViewModel document, DockOperation side)
    {
        var tab = AllDocumentTabs().OfType<CodeEditorDocument>().FirstOrDefault(d => d.ViewModel == document);
        if (tab?.Owner is not IDocumentDock from || from.VisibleDockables is not { Count: > 1 }) return false;

        MoveIntoNewGroup(tab, from, side);
        return true;
    }

    /// <summary>What Dock does for a tab dropped on a group's edge: a new group beside <paramref name="beside"/>, holding the tab.</summary>
    private IDocumentDock MoveIntoNewGroup(IDockable tab, IDock beside, DockOperation side)
    {
        var group = CreateDocumentDock();
        group.VisibleDockables = CreateList<IDockable>();
        group.Factory = this;
        if (tab.Owner is IDock from) MoveDockable(from, group, tab, null);
        SplitToDock(beside, group, side);
        SetActiveDockable(tab);
        SetFocusedDockable(group, tab);
        _activeGroup = group;
        return group;
    }

    /// <summary>
    /// View ▸ Editor Layout. Single puts every file back in one group. Two Columns and Grid start from that and move files
    /// out: there are no empty groups here, so a grid holds as many groups as there are files to put in them, up to four.
    /// </summary>
    public void ArrangeEditorGroups(EditorGroupLayout layout)
    {
        var active = ActiveGroup?.ActiveDockable;

        // Everything back into the main group, in group order.
        var main = _documentDock;
        if (main == null) return;
        foreach (var group in DocumentGroups().Where(g => g != main).ToList())
        {
            foreach (var tab in group.VisibleDockables!.ToList())
            {
                MoveDockable(group, main, tab, null);
            }
        }
        TidyGroups();

        var tabs = main.VisibleDockables?.Where(t => t is CodeEditorDocument or WebViewDocument or WelcomeDocument).ToList() ?? new();
        switch (layout)
        {
            case EditorGroupLayout.TwoColumns when tabs.Count > 1:
                var moved = active != null && tabs.Contains(active) ? active : tabs[^1];
                MoveIntoNewGroup(moved, main, DockOperation.Right);
                break;

            case EditorGroupLayout.Grid when tabs.Count > 1:
                // The main group keeps the first file (top left); the next three fill top right, bottom left, bottom right.
                var topRight = MoveIntoNewGroup(tabs[1], main, DockOperation.Right);
                if (tabs.Count > 2) MoveIntoNewGroup(tabs[2], main, DockOperation.Bottom);
                if (tabs.Count > 3) MoveIntoNewGroup(tabs[3], topRight, DockOperation.Bottom);
                break;
        }

        if (active?.Owner is IDock owner)
        {
            SetActiveDockable(active);
            SetFocusedDockable(owner, active);
            _activeGroup = owner as IDocumentDock;
        }
    }

    /// <summary>Focus First/Second/Third Editor Group: the groups in tree order. False when there is no such group.</summary>
    public bool FocusGroupAt(int index)
    {
        var groups = DocumentGroups();
        if (index < 0 || index >= groups.Count) return false;

        var group = groups[index];
        _activeGroup = group;
        if (group.ActiveDockable is { } tab)
        {
            SetActiveDockable(tab);
            SetFocusedDockable(group, tab);
        }
        return true;
    }

    private int _holdingGroups;

    /// <summary>
    /// Keeps empty groups open until disposed, then tidies once. A session restore builds its groups empty and fills them
    /// file by file across awaits; a tidy in between (one queued by a drag, say) would close them before their files came.
    /// </summary>
    public IDisposable KeepEmptyGroups()
    {
        _holdingGroups++;
        return new Release(this);
    }

    private sealed class Release(DockFactory factory) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            factory._holdingGroups--;
            factory.TidyGroups();
        }
    }

    /// <summary>The id of the group <paramref name="document"/> is in, for session restore; null when it is not open.</summary>
    public string? GroupIdOf(CodeEditorDocumentViewModel document) =>
        AllDocumentTabs().OfType<CodeEditorDocument>().FirstOrDefault(d => d.ViewModel == document)?.Owner?.Id;

    /// <summary>Makes the group with <paramref name="groupId"/> the active one, so the next file opens there. Unknown ids are ignored.</summary>
    public void FocusGroup(string? groupId)
    {
        if (groupId != null && DocumentGroups().FirstOrDefault(g => g.Id == groupId) is { } group) _activeGroup = group;
    }

    public void AddDocument(CodeEditorDocumentViewModel document)
    {
        if (ActiveGroup is not { } group) return;

        var editorDocument = new CodeEditorDocument
        {
            Id = document.Id,
            Title = document.Title,
            ViewModel = document
        };

        AddDockable(group, editorDocument);
        SetActiveDockable(editorDocument);
        SetFocusedDockable(group, editorDocument);
    }

    public void ActivateDocument(CodeEditorDocumentViewModel document)
    {
        var existingDoc = AllDocumentTabs()
            .OfType<CodeEditorDocument>()
            .FirstOrDefault(d => d.ViewModel == document);

        if (existingDoc?.Owner is IDock group)
        {
            SetActiveDockable(existingDoc);
            SetFocusedDockable(group, existingDoc);
        }
    }

    /// <summary>
    /// Shows the Start Page, recreating it if the user closed the tab. "Help → Welcome" used to
    /// only raise a notification, so it was a menu entry that visibly did nothing.
    /// </summary>
    public void ShowWelcomeDocument()
    {
        var welcome = AllDocumentTabs().OfType<WelcomeDocument>().FirstOrDefault();

        if (welcome == null)
        {
            if (ActiveGroup is not { } group) return;
            welcome = new WelcomeDocument { Id = "Welcome", Title = "Start Page" };
            AddDockable(group, welcome);
        }

        SetActiveDockable(welcome);
        if (welcome.Owner is IDock owner) SetFocusedDockable(owner, welcome);
    }

    public void AddWebViewDocument(WebViewDocumentViewModel viewModel, bool preserveFocus = false)
    {
        if (ActiveGroup is not { } group) return;

        var webViewDocument = new WebViewDocument
        {
            Id = viewModel.Id,
            Title = viewModel.Title,
            ViewModel = viewModel
        };
        viewModel.TitleChanged += (_, _) => webViewDocument.Title = viewModel.Title;

        AddDockable(group, webViewDocument);
        SetActiveDockable(webViewDocument);
        if (!preserveFocus) SetFocusedDockable(group, webViewDocument);
    }

    /// <summary>Whether a page is the tab its group shows. Null when it is in no group.</summary>
    public bool? IsInFront(WebViewDocumentViewModel viewModel)
    {
        var tab = AllDocumentTabs().OfType<WebViewDocument>().FirstOrDefault(d => d.ViewModel == viewModel);
        return tab?.Owner is IDock group ? group.ActiveDockable == tab : null;
    }

    public void CloseWebViewDocument(WebViewDocumentViewModel viewModel)
    {
        var tab = AllDocumentTabs().OfType<WebViewDocument>().FirstOrDefault(d => d.ViewModel == viewModel);
        if (tab != null) CloseDockable(tab);
    }

    // ── Trees extensions make ─────────────────────────────────────────────────────────────────────────────────────

    private readonly Dictionary<string, TreeViewPanelViewModel> _extensionTrees = new();
    private readonly HashSet<string> _closedExtensionTrees = new();

    public static string ToolIdOf(TreeViewPanelViewModel tree) => "ExtensionTree:" + tree.ViewId;

    /// <summary>Docks a new tree beside the Solution Explorer, behind whatever is in front there.</summary>
    public void AddExtensionTree(TreeViewPanelViewModel tree)
    {
        _extensionTrees[ToolIdOf(tree)] = tree;
        DockExtensionTrees();
    }

    public void RemoveExtensionTree(TreeViewPanelViewModel tree)
    {
        var id = ToolIdOf(tree);
        _extensionTrees.Remove(id);
        if (_rootDock != null && (FindDockableById(_rootDock, id) ?? FindToolElsewhere(id)) is { } tool) CloseDockable(tool);
        _closedExtensionTrees.Remove(id);
    }

    /// <summary>Docks the trees the layout lacks: a saved arrangement knows nothing of a tree that came after it. One the
    /// user closed stays closed.</summary>
    public void DockExtensionTrees()
    {
        if (_rootDock == null) return;
        foreach (var id in _extensionTrees.Keys)
        {
            if (_closedExtensionTrees.Contains(id)) continue;
            if ((FindDockableById(_rootDock, id) ?? FindToolElsewhere(id)) != null) continue;
            // ⛔ Also in a region the user hid: FindHomeToolDock would build a second one beside it.
            var home = HiddenRegions().Prepend(_rootDock)
                           .Select(r => (FindDockableById(r, "SolutionExplorer")?.Owner ?? FindDockableById(r, HomeOf(id)!)) as IDock)
                           .FirstOrDefault(d => d != null)
                       ?? FindHomeToolDock(id);
            var front = home.ActiveDockable;
            AddDockable(home, GetToolFactoryMap()[id]());
            if (front != null) home.ActiveDockable = front;
        }
    }

    public void ActivateWebViewDocument(WebViewDocumentViewModel viewModel, bool preserveFocus = false)
    {
        var existingDoc = AllDocumentTabs()
            .OfType<WebViewDocument>()
            .FirstOrDefault(d => d.ViewModel == viewModel);

        if (existingDoc?.Owner is IDock group)
        {
            SetActiveDockable(existingDoc);
            if (!preserveFocus) SetFocusedDockable(group, existingDoc);
        }
    }

    public object? GetActiveDocument()
    {
        return (ActiveGroup?.ActiveDockable as CodeEditorDocument)?.ViewModel;
    }

    public void CloseDocument(CodeEditorDocumentViewModel document)
    {
        var tab = AllDocumentTabs().OfType<CodeEditorDocument>().FirstOrDefault(d => d.ViewModel == document);
        if (tab != null) CloseDockable(tab);
    }

    public void CloseActiveDocument()
    {
        var activeDockable = ActiveGroup?.ActiveDockable;
        if (activeDockable != null)
        {
            CloseDockable(activeDockable);
        }
    }

    /// <summary>Every open editor, group by group in tree order, each group in tab order.</summary>
    public IEnumerable<object> GetAllDocuments()
    {
        return AllDocumentTabs()
            .OfType<CodeEditorDocument>()
            .Select(d => d.ViewModel)
            .Where(vm => vm != null)
            .ToList()!;
    }

    /// <summary>
    /// Where the tools go: which ones each region starts with and the dock a closed tool reopens into. Set before
    /// <see cref="CreateLayout"/>; changing it takes effect at the next build (<see cref="ArrangeKeepingDocuments"/>).
    /// </summary>
    public LayoutPreset Preset { get; set; } = LayoutPreset.Modern;

    /// <summary>
    /// Closes any of the debug tool windows (Call Stack, Variables, Breakpoints, Watch, Immediate,
    /// Debug Console, Threads) that are currently open, returning the workbench to its clean,
    /// no-debug-windows state. Called when a debug session ends — the symmetric counterpart to their
    /// absence at startup (see <see cref="CreateLayout"/>). Windows the user never opened are absent
    /// and skipped; safe to call when none are open (no-op).
    /// </summary>
    public void CloseDebugPanels()
    {
        if (_rootDock == null) return;
        foreach (var id in Preset.DebugTools)
        {
            // A hidden panel still holds the debug windows it had (Task 5.1), and they close with the session too.
            var tool = HiddenRegions().Prepend(_rootDock).Select(r => FindDockableById(r, id)).FirstOrDefault(t => t != null);
            if (tool != null)
                CloseDockable(tool);
        }
    }

    public void ActivateTool(string toolId)
    {
        if (_rootDock == null) return;

        // Never let a panel activation take down the IDE: restored per-project layouts can arrive
        // in shapes the rebuild helpers haven't seen (this happened — a post-collapse restore made
        // every build crash via ShowBuildOutput). A failed activation degrades to a no-op the user
        // can recover from with View → Reset Layout; a throw here kills the whole app.
        try
        {
            _shownForForm.Remove(toolId); // the user asked for it: theirs now, never put away with the form
            _closedExtensionTrees.Remove(toolId);
            RevealRegionFor(toolId);
            var (tool, parent) = FindDockableWithParent(_rootDock, toolId, null);

            // If the tool isn't in the layout, the user closed it — recreate and re-dock it so the
            // menu command actually reopens the panel instead of silently doing nothing.
            if (tool == null && FindToolElsewhere(toolId) is { Owner: IDock floating } there)
            {
                (tool, parent) = (there, floating); // in a window of its own: one is enough
            }
            if (tool == null)
            {
                (tool, parent) = ReopenClosedTool(toolId);
                if (tool == null) return;
            }

            // Set as active in parent dock first (this switches the tab)
            if (parent is IDock parentDock)
            {
                parentDock.ActiveDockable = tool;
            }
            SetActiveDockable(tool);
            SetFocusedDockable(_rootDock, tool);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DockFactory] ActivateTool('{toolId}') failed: {ex}");
        }
    }

    // ── The designer's windows follow the active form (plan Task 4.3) ─────────────────────────────────────────────

    /// <summary>The designer windows this factory opened for a form, and so may put away again.</summary>
    private readonly HashSet<string> _shownForForm = new();
    private bool _followingForm;

    private static readonly string[] DesignerToolIds = { "Toolbox", "Properties" };

    /// <summary>
    /// In a preset that asks for it (Workbench 6), a form becoming active brings the Toolbox and Properties windows
    /// forward and its going puts away the ones that came that way. Focus stays in the form: the tabs come to the front
    /// of their own docks, nothing more.
    /// </summary>
    private void FollowDesignerForm()
    {
        if (_followingForm || _rootDock == null || !Preset.ShowsDesignerToolsWithAForm) return;
        _followingForm = true;
        try
        {
            if (DesignerTools.HasForm)
            {
                foreach (var id in DesignerToolIds)
                {
                    var (tool, parent) = FindDockableWithParent(_rootDock, id, null);
                    // ⛔ Open somewhere else already (a region the user hid, a floating window): leave it there. Reopening
                    // would dock a second one with the same id, or build a second region beside the hidden one.
                    if (tool == null && FindToolElsewhere(id) != null) continue;
                    if (tool == null)
                    {
                        if (HomeIsHidden(id)) continue; // the user hid that side; a form does not undo it
                        (tool, parent) = ReopenClosedTool(id);
                        if (tool == null) continue;
                        _shownForForm.Add(id);
                    }
                    if (parent is IDock dock) dock.ActiveDockable = tool;
                }
            }
            else
            {
                foreach (var id in _shownForForm.ToList())
                {
                    var tool = FindDockableById(_rootDock, id) ?? FindToolElsewhere(id);
                    if (tool != null) CloseDockable(tool);
                    _shownForForm.Remove(id);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DockFactory] following the active form failed: {ex}");
        }
        finally
        {
            _followingForm = false;
        }
    }

    /// <summary>A tool outside the main tree: in a hidden region or a floating window.</summary>
    private IDockable? FindToolElsewhere(string id) =>
        HiddenRegions()
            .Concat((_rootDock?.Windows ?? Enumerable.Empty<IDockWindow>()).Select(w => w.Layout).OfType<IDockable>())
            .Select(r => FindDockableById(r, id)).FirstOrDefault(t => t != null);

    private bool HomeIsHidden(string id) => Preset.HomeOf(id) switch
    {
        "LeftTools" => _hiddenSideBar != null,
        "BottomLeftTools" or "BottomRightTools" => _hiddenPanel != null,
        _ => false
    };

    /// <summary>
    /// Recreates a previously-closed tool from the factory map and docks it into its home
    /// <see cref="ToolDock"/> (rebuilding the home region if the user had closed it away). Returns
    /// the new tool and its parent dock, or (null, null) if the tool id is unknown.
    /// </summary>
    private (IDockable?, IDock?) ReopenClosedTool(string toolId)
    {
        if (_rootDock == null) return (null, null);
        if (!GetToolFactoryMap().TryGetValue(toolId, out var make)) return (null, null);

        var host = FindHomeToolDock(toolId);
        var tool = make();
        AddDockable(host, tool);
        return (tool, host);
    }

    /// <summary>
    /// Returns the <see cref="ToolDock"/> a reopened tool should go into: its mapped home dock if it
    /// still exists, otherwise the home dock and its parent region are recreated. Repeatedly closing
    /// panels empties and removes their ToolDocks — then their parent ProportionalDocks — so a reopen
    /// has to rebuild the missing region, or panels "disappear and won't come back".
    /// </summary>
    private IToolDock FindHomeToolDock(string toolId)
    {
        var homeId = HomeOf(toolId) ?? "BottomLeftTools";

        if (FindDockableById(_rootDock!, homeId) is IToolDock existing)
            return existing;

        return homeId switch
        {
            "LeftTools" => CreateToolDockIn(EnsureLeftRegion(), homeId, Alignment.Left, insertFirst: false),
            "RightTopTools" or "RightBottomTools" =>
                CreateToolDockIn(EnsureRightRegion(), homeId, Alignment.Right, insertFirst: homeId == "RightTopTools"),
            _ => CreateToolDockIn(EnsureBottomRegion(), homeId, Alignment.Bottom, insertFirst: homeId == "BottomLeftTools")
        };
    }

    /// <summary>The dock a tool starts in. The trees of extensions live where the Solution Explorer does.</summary>
    private string? HomeOf(string toolId) => Preset.HomeOf(_extensionTrees.ContainsKey(toolId) ? "SolutionExplorer" : toolId);

    private ProportionalDock NewRightRegion() => new()
    {
        Id = "RightDock",
        Proportion = 0.2,
        Orientation = Orientation.Vertical,
        VisibleDockables = CreateList<IDockable>()
    };

    /// <summary>The right-hand column (Visual Basic 6's Project and Properties), made at the far right when missing.</summary>
    private ProportionalDock EnsureRightRegion()
    {
        if (FindDockableById(_rootDock!, "RightDock") is ProportionalDock live)
            return live;

        var right = NewRightRegion();
        var rootLayout = RootLayout();
        AddDockable(rootLayout, new ProportionalDockSplitter());
        AddDockable(rootLayout, right);
        return right;
    }

    /// <summary>The single ProportionalDock directly under the root (the horizontal Left|Main split).</summary>
    private ProportionalDock RootLayout()
    {
        if (_rootDock?.VisibleDockables != null)
        {
            foreach (var d in _rootDock.VisibleDockables)
                if (d is ProportionalDock p)
                    return p;
        }
        throw new InvalidOperationException("Root layout ProportionalDock is missing.");
    }

    /// <summary>Returns the left sidebar container, recreating and re-attaching it to the root if it was removed.</summary>
    private ProportionalDock EnsureLeftRegion()
    {
        if (FindDockableById(_rootDock!, "LeftDock") is ProportionalDock live)
            return _leftDock = live;

        var leftDock = new ProportionalDock
        {
            Id = "LeftDock",
            Proportion = 0.2,
            Orientation = Orientation.Vertical,
            VisibleDockables = CreateList<IDockable>()
        };
        _leftDock = leftDock;

        var rootLayout = RootLayout();
        // Rebuild the sidebar on the same side workbench.sideBar.location put it (matches CreateLayout's
        // child order). Default left mode keeps the original insert-at-0 behavior, so the reopen tests
        // that construct the factory without a settings service are unaffected.
        if (IsSideBarOnRight(_settingsService))
        {
            AddDockable(rootLayout, new ProportionalDockSplitter());
            AddDockable(rootLayout, leftDock);
        }
        else
        {
            InsertDockable(rootLayout, leftDock, 0);
            InsertDockable(rootLayout, new ProportionalDockSplitter(), 1);
        }
        return leftDock;
    }

    /// <summary>Returns the bottom panel container, recreating and re-attaching it to the main area if it was removed.</summary>
    private ProportionalDock EnsureBottomRegion()
    {
        if (FindDockableById(_rootDock!, "BottomDock") is ProportionalDock live)
            return _bottomDock = live;

        var bottomDock = new ProportionalDock
        {
            Id = "BottomDock",
            Proportion = 0.35,
            Orientation = Orientation.Horizontal,
            VisibleDockables = CreateList<IDockable>()
        };
        _bottomDock = bottomDock;

        var mainArea = EnsureMainArea();
        AddDockable(mainArea, new ProportionalDockSplitter());
        AddDockable(mainArea, bottomDock);
        return bottomDock;
    }

    /// <summary>
    /// Returns the live MainArea, rebuilding it if the dock collapse removed it. Dock 11.3 collapses
    /// empty docks more aggressively than 11.1: after every panel is closed even MainArea is flattened
    /// away and the (non-collapsable) DocumentDock is hoisted into the root layout. The old fallback
    /// to the stale <c>_mainArea</c> field then added the rebuilt region to a DETACHED dock — invisible.
    /// Instead, rebuild MainArea around the DocumentDock: wrap the live DocumentDock back in a fresh
    /// vertical MainArea in the same slot of its current parent.
    /// </summary>
    private ProportionalDock EnsureMainArea()
    {
        if (FindDockableById(_rootDock!, "MainArea") is ProportionalDock live)
            return _mainArea = live;

        // DocumentDock is IsCollapsable=false, so it always survives somewhere in the live tree.
        var (docDockable, parent) = FindDockableWithParent(_rootDock!, "DocumentDock", null);
        if (docDockable is not DocumentDock documentDock || parent is not IDock parentDock || parentDock.VisibleDockables == null)
            throw new InvalidOperationException("DocumentDock is missing from the layout tree.");

        var mainArea = new ProportionalDock
        {
            Id = "MainArea",
            Orientation = Orientation.Vertical,
            Proportion = documentDock.Proportion,
            VisibleDockables = CreateList<IDockable>()
        };
        mainArea.Factory = this;
        _mainArea = mainArea;

        // Swap MainArea into the DocumentDock's slot, then re-nest the DocumentDock inside it.
        // The index MUST be re-clamped after the removal: Dock 11.3's RemoveDockable also strips
        // the now-orphaned adjacent splitter, so when the DocumentDock was the LAST child the
        // captured slot exceeds the shrunken collection and Collection.Insert throws — which killed
        // the IDE on every build with a restored post-collapse layout (ShowBuildOutput → here).
        var index = parentDock.VisibleDockables.IndexOf(documentDock);
        RemoveDockable(documentDock, false);
        InsertDockable(parentDock, mainArea, Math.Clamp(index, 0, parentDock.VisibleDockables.Count));
        AddDockable(mainArea, documentDock);
        documentDock.Proportion = 0.6; // its share within MainArea, as in CreateLayout
        return mainArea;
    }

    /// <summary>Creates a fresh empty ToolDock with the given id and adds it into <paramref name="parent"/>.</summary>
    private IToolDock CreateToolDockIn(ProportionalDock parent, string id, Alignment alignment, bool insertFirst)
    {
        var toolDock = new ToolDock
        {
            Id = id,
            Alignment = alignment,
            Proportion = alignment == Alignment.Bottom ? 0.5 : double.NaN,
            GripMode = GripMode.Visible,
            VisibleDockables = CreateList<IDockable>()
        };

        var hasSiblings = parent.VisibleDockables is { Count: > 0 };
        if (insertFirst && hasSiblings)
        {
            InsertDockable(parent, toolDock, 0);
            InsertDockable(parent, new ProportionalDockSplitter(), 1);
        }
        else
        {
            if (hasSiblings)
                AddDockable(parent, new ProportionalDockSplitter());
            AddDockable(parent, toolDock);
        }
        return toolDock;
    }

    private (IDockable?, IDock?) FindDockableWithParent(IDockable dockable, string id, IDock? parent)
    {
        if (dockable.Id == id) return (dockable, parent);

        if (dockable is IDock dock && dock.VisibleDockables != null)
        {
            foreach (var child in dock.VisibleDockables)
            {
                var (found, foundParent) = FindDockableWithParent(child, id, dock);
                if (found != null) return (found, foundParent);
            }
        }

        return (null, null);
    }

    private IDockable? FindDockableById(IDockable dockable, string id)
    {
        if (dockable.Id == id) return dockable;

        if (dockable is IDock dock && dock.VisibleDockables != null)
        {
            foreach (var child in dock.VisibleDockables)
            {
                var found = FindDockableById(child, id);
                if (found != null) return found;
            }
        }

        return null;
    }

    /// <summary>The current root layout (for capturing/persisting state).</summary>
    public IRootDock? RootDock => _rootDock;

    /// <summary>
    /// Single source of truth mapping each tool's stable Id to a constructor that wires its
    /// view-model. Used both to rebuild a persisted layout (restoring each panel as its correct
    /// concrete subclass) and, indirectly, to keep restore in sync with CreateLayout's tool set.
    /// Keep this list aligned with the tools created in <see cref="CreateLayout"/>.
    /// </summary>
    public IReadOnlyDictionary<string, Func<IDockable>> GetToolFactoryMap()
    {
        var tools = new Dictionary<string, Func<IDockable>>
        {
            ["SolutionExplorer"] = () => new SolutionExplorerTool { Id = "SolutionExplorer", Title = "Solution Explorer", ViewModel = _solutionExplorer },
            ["Output"] = () => new OutputTool { Id = "Output", Title = "Output", ViewModel = _outputPanel },
            ["ErrorList"] = () => new ErrorListTool { Id = "ErrorList", Title = "Error List", ViewModel = _errorList },
            ["GitChanges"] = () => new GitChangesTool { Id = "GitChanges", Title = "Git Changes", ViewModel = _gitChanges },
            ["GitBranches"] = () => new GitBranchesTool { Id = "GitBranches", Title = "Branches", ViewModel = _gitBranches },
            ["GitStash"] = () => new GitStashTool { Id = "GitStash", Title = "Stash", ViewModel = _gitStash },
            ["GitBlame"] = () => new GitBlameTool { Id = "GitBlame", Title = "Blame", ViewModel = _gitBlame },
            ["DocumentOutline"] = () => new DocumentOutlineTool { Id = "DocumentOutline", Title = "Outline", ViewModel = _documentOutline },
            ["Bookmarks"] = () => new BookmarksTool { Id = "Bookmarks", Title = "Bookmarks", ViewModel = _bookmarks },
            ["Extensions"] = () => new ExtensionsTool { Id = "Extensions", Title = "Extensions", ViewModel = _extensions },
            ["Timeline"] = () => new TimelineTool { Id = "Timeline", Title = "Timeline", ViewModel = _timeline },
            ["CallStack"] = () => new CallStackTool { Id = "CallStack", Title = "Call Stack", ViewModel = _callStack },
            ["Variables"] = () => new VariablesTool { Id = "Variables", Title = "Variables", ViewModel = _variables },
            ["Breakpoints"] = () => new BreakpointsTool { Id = "Breakpoints", Title = "Breakpoints", ViewModel = _breakpoints },
            ["FindInFiles"] = () => new FindInFilesTool { Id = "FindInFiles", Title = "Find in Files", ViewModel = _findInFiles },
            ["Terminal"] = () => new TerminalTool { Id = "Terminal", Title = "Terminal", ViewModel = _terminal },
            ["Watch"] = () => new WatchTool { Id = "Watch", Title = "Watch", ViewModel = _watch },
            ["ImmediateWindow"] = () => new ImmediateWindowTool { Id = "ImmediateWindow", Title = "Immediate", ViewModel = _immediateWindow },
            ["Problems"] = () => new ProblemsTool { Id = "Problems", Title = "Problems", ViewModel = _problems },
            ["DebugConsole"] = () => new DebugConsoleTool { Id = "DebugConsole", Title = "Debug Console", ViewModel = _debugConsole },
            ["Threads"] = () => new ThreadsTool { Id = "Threads", Title = "Threads", ViewModel = _threads },
            ["CallHierarchy"] = () => new CallHierarchyTool { Id = "CallHierarchy", Title = "Call Hierarchy", ViewModel = _callHierarchy },
            ["Toolbox"] = () => new ToolboxTool { Id = "Toolbox", Title = "Toolbox", ViewModel = DesignerTools },
            ["Properties"] = () => new PropertiesTool { Id = "Properties", Title = "Properties", ViewModel = DesignerTools }
        };
        foreach (var (id, tree) in _extensionTrees)
        {
            tools[id] = () => new ExtensionTreeTool { Id = id, Title = tree.Title, ViewModel = tree };
        }
        return tools;
    }

    /// <summary>
    /// Builds the default layout again and moves the open document tabs into it, wherever they are now: the main tab
    /// well, a split, or a floating window. The tabs are MOVED, never closed and reopened, so a document keeps its unsaved
    /// text and undo history, and nothing raises <see cref="DocumentClosed"/>.
    /// </summary>
    public IRootDock ResetToDefaultLayout() => ArrangeKeepingDocuments(saved: null, keepStartPageAsItWas: false);

    /// <summary>
    /// Builds <see cref="Preset"/>'s arrangement — <paramref name="saved"/> if it rebuilds, else the preset's default —
    /// and moves the open document tabs into it, like <see cref="ResetToDefaultLayout"/>. Switching style goes through
    /// here (spec §5.5): the tabs are the same instances afterwards, so nothing is reloaded from disk.
    /// </summary>
    /// <param name="keepStartPageAsItWas">A style switch shows the Start Page only if it was open; Reset Layout opens
    /// it as a fresh start would.</param>
    public IRootDock ArrangeKeepingDocuments(Core.Models.DockNode? saved, bool keepStartPageAsItWas = true)
    {
        // ⚠ Every tab goes into the new arrangement's main group: editor groups are not carried across a style switch or a
        // reset. Groups the saved arrangement had are emptied, and close once the tabs are in.
        _arranging = true;
        // A new arrangement starts with nothing opened for a form; a saved one says what it had (TryApplyLayout).
        _shownForForm.Clear();
        IRootDock root;
        try
        {
            root = ArrangeKeepingDocumentsCore(saved, keepStartPageAsItWas);
        }
        finally
        {
            _arranging = false;
            _activeGroup = null;
            TidyGroups();
        }
        DockExtensionTrees();

        // The same form may still be active, so no change of form would bring its windows: follow it now.
        DesignerTools.Refresh();
        FollowDesignerForm();
        return root;
    }

    private IRootDock ArrangeKeepingDocumentsCore(Core.Models.DockNode? saved, bool keepStartPageAsItWas)
    {
        var active = ActiveGroup?.ActiveDockable;
        var windows = _rootDock?.Windows?.ToList() ?? new List<IDockWindow>();
        var tabs = DocumentTabs(_rootDock, keepStartPageAsItWas)
            .Concat(windows.SelectMany(w => DocumentTabs(w.Layout, keepStartPageAsItWas))).Distinct().ToList();

        // ⛔ Out of the old tree before anything in it closes: closing a floating window closes what is still inside it.
        foreach (var tab in tabs)
        {
            RemoveDockable(tab, collapse: false);
        }

        foreach (var window in windows)
        {
            RemoveWindow(window);
        }

        _isBottomPanelMaximized = false;
        // ⛔ The tabs are in no tree from here until they are added back below: a saved arrangement that fails to rebuild
        // falls back to the default rather than throwing past them.
        IRootDock? root = null;
        if (saved != null)
        {
            try { root = TryApplyLayout(saved); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[DockFactory] saved arrangement refused: {ex.Message}"); }
        }
        root ??= BuildDefault();

        // A switch moves the Start Page with the other tabs (or leaves it closed), so drop the one the new tree made.
        if (keepStartPageAsItWas && FindDockableById(root, "Welcome") is { } freshStartPage && !tabs.Contains(freshStartPage))
        {
            RemoveDockable(freshStartPage, collapse: false);
        }

        foreach (var tab in tabs)
        {
            AddDockable(_documentDock!, tab);
        }

        if (active == null || !tabs.Contains(active))
        {
            active = _documentDock!.ActiveDockable ?? tabs.LastOrDefault();
        }

        if (active != null)
        {
            SetActiveDockable(active);
            SetFocusedDockable(_documentDock!, active);
        }

        return root;
    }

    private IRootDock BuildDefault()
    {
        var root = CreateLayout();
        InitLayout(root);
        return root;
    }

    /// <summary>The editor and web view tabs under <paramref name="dockable"/>, in tab order, and the Start Page when
    /// <paramref name="withStartPage"/> (otherwise <see cref="CreateLayout"/> makes its own).</summary>
    private static IEnumerable<IDockable> DocumentTabs(IDockable? dockable, bool withStartPage) => dockable switch
    {
        CodeEditorDocument or WebViewDocument => new[] { dockable },
        WelcomeDocument when withStartPage => new[] { dockable },
        IDock { VisibleDockables: { } children } => children.SelectMany(c => DocumentTabs(c, withStartPage)),
        _ => Enumerable.Empty<IDockable>()
    };

    /// <summary>Captures the current layout tree as a serializable DTO (documents excluded).</summary>
    public Core.Models.DockNode? SerializeCurrentLayout()
    {
        var serializer = new DockLayoutSerializer();
        var node = serializer.Capture(_rootDock);
        if (node == null) return null;

        // ⛔ A hidden region is still the user's arrangement (Task 5.1): saved without it, the next start would lose its
        // windows. It goes back into the saved tree where it came from; the live tree stays as it is.
        if (_hiddenSideBar != null && node.Children.FirstOrDefault(c => c.Kind == Core.Models.DockNodeKind.Proportional) is { } rootLayout)
            Splice(rootLayout, _hiddenSideBar);
        if (_hiddenPanel != null && FindNode(node, "MainArea") is { } mainArea)
            Splice(mainArea, _hiddenPanel);
        // Windows opened for a form are saved as such, so a restart or a style switch can still put them away.
        foreach (var id in _shownForForm)
        {
            if (FindNode(node, id) is { Kind: Core.Models.DockNodeKind.Tool } tool) tool.ShownForForm = true;
        }
        return node;

        void Splice(Core.Models.DockNode parent, HiddenRegion hidden)
        {
            if (serializer.CaptureDetached(hidden.Region) is not { } region) return;
            var splitter = new Core.Models.DockNode { Kind = Core.Models.DockNodeKind.Splitter };
            if (parent.Children.Count == 0) parent.Children.Add(region);
            else if (hidden.WasFirst) parent.Children.InsertRange(0, new[] { region, splitter });
            else parent.Children.AddRange(new[] { splitter, region });
        }

        static Core.Models.DockNode? FindNode(Core.Models.DockNode n, string id) =>
            n.Id == id ? n : n.Children.Select(c => FindNode(c, id)).FirstOrDefault(f => f != null);
    }

    /// <summary>
    /// Rebuilds the layout from a persisted DTO and swaps it in, re-wiring the internal dock
    /// references the rest of the factory depends on. Returns the new root, or null if the DTO
    /// couldn't be reconstructed (caller keeps the default layout).
    /// </summary>
    public IRootDock? TryApplyLayout(Core.Models.DockNode node)
    {
        var root = new DockLayoutSerializer().Rebuild(node, GetToolFactoryMap());
        if (root == null) return null;

        // A restored tree must contain the document area, or documents can't be opened.
        var documentDock = FindDockableById(root, "DocumentDock") as DocumentDock;
        if (documentDock == null) return null;

        _rootDock = root;
        _documentDock = documentDock;
        _leftDock = FindDockableById(root, "LeftDock") as ProportionalDock;
        _mainArea = FindDockableById(root, "MainArea") as ProportionalDock;
        _bottomDock = FindDockableById(root, "BottomDock") as ProportionalDock;
        _isBottomPanelMaximized = false;
        _activeGroup = null;
        ForgetHiddenRegions();
        _shownForForm.Clear();
        _shownForForm.UnionWith(ShownForFormIn(node));

        InitLayout(root);
        // A style switch follows once its tabs are back in (ArrangeKeepingDocuments); a restore on its own follows now.
        if (!_arranging) FollowDesignerForm();
        return root;

        static IEnumerable<string> ShownForFormIn(Core.Models.DockNode n) =>
            (n is { Kind: Core.Models.DockNodeKind.Tool, ShownForForm: true, Id: { } id } ? new[] { id } : Enumerable.Empty<string>())
            .Concat(n.Children.SelectMany(ShownForFormIn));
    }
}

// Tool and Document wrapper classes

/// <summary>The form designer's Toolbox as a tool window (plan Task 4.3).</summary>
public class ToolboxTool : Tool
{
    public ViewModels.Designer.DesignerToolsViewModel? ViewModel { get; set; }
}

/// <summary>The form designer's property grid as a tool window (plan Task 4.3).</summary>
public class PropertiesTool : Tool
{
    public ViewModels.Designer.DesignerToolsViewModel? ViewModel { get; set; }
}

public class SolutionExplorerTool : Tool
{
    public SolutionExplorerViewModel? ViewModel { get; set; }
}

public class OutputTool : Tool
{
    public OutputPanelViewModel? ViewModel { get; set; }
}

public class ErrorListTool : Tool
{
    public ErrorListViewModel? ViewModel { get; set; }
}

public class CodeEditorDocument : Document
{
    public CodeEditorDocumentViewModel? ViewModel { get; set; }
}

public class WelcomeDocument : Document
{
}

public class WebViewDocument : Document
{
    public WebViewDocumentViewModel? ViewModel { get; set; }
}

public class CallStackTool : Tool
{
    public CallStackViewModel? ViewModel { get; set; }
}

public class VariablesTool : Tool
{
    public VariablesViewModel? ViewModel { get; set; }
}

public class BreakpointsTool : Tool
{
    public BreakpointsViewModel? ViewModel { get; set; }
}

public class FindInFilesTool : Tool
{
    public FindInFilesViewModel? ViewModel { get; set; }
}

public class TerminalTool : Tool
{
    public TerminalViewModel? ViewModel { get; set; }
}

public class GitChangesTool : Tool
{
    public GitChangesViewModel? ViewModel { get; set; }
}

public class GitBranchesTool : Tool
{
    public GitBranchesViewModel? ViewModel { get; set; }
}

public class GitStashTool : Tool
{
    public GitStashViewModel? ViewModel { get; set; }
}

public class GitBlameTool : Tool
{
    public GitBlameViewModel? ViewModel { get; set; }
}

public class WatchTool : Tool
{
    public WatchViewModel? ViewModel { get; set; }
}

public class DocumentOutlineTool : Tool
{
    public DocumentOutlineViewModel? ViewModel { get; set; }
}

public class BookmarksTool : Tool
{
    public BookmarksViewModel? ViewModel { get; set; }
}

public class ImmediateWindowTool : Tool
{
    public ImmediateWindowViewModel? ViewModel { get; set; }
}

/// <summary>A tree an extension made.</summary>
public class ExtensionTreeTool : Tool
{
    public TreeViewPanelViewModel? ViewModel { get; set; }
}

public class ExtensionsTool : Tool
{
    public ExtensionsViewModel? ViewModel { get; set; }
}

public class ProblemsTool : Tool
{
    public ProblemsViewModel? ViewModel { get; set; }
}

public class DebugConsoleTool : Tool
{
    public DebugConsoleViewModel? ViewModel { get; set; }
}

public class ThreadsTool : Tool
{
    public ThreadsViewModel? ViewModel { get; set; }
}

public class TimelineTool : Tool
{
    public TimelineViewModel? ViewModel { get; set; }
}

public class CallHierarchyTool : Tool
{
    public CallHierarchyViewModel? ViewModel { get; set; }
}

