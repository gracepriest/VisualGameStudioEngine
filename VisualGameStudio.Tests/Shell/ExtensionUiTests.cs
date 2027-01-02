using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Threading;
using Dock.Model.Core;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Utilities;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.Dock;
using VisualGameStudio.Shell.Services;
using VisualGameStudio.Shell.ViewModels;
using VisualGameStudio.Shell.ViewModels.Dialogs;
using VisualGameStudio.Shell.ViewModels.Panels;
using VisualGameStudio.Shell.Views.Dialogs;
using VisualGameStudio.Shell.Views.Documents;
using VisualGameStudio.Shell.Views.Panels;

namespace VisualGameStudio.Tests.Shell;

/// <summary>What the IDE does with the requests of extensions, in the real docks, windows and controls.</summary>
[TestFixture]
public class ExtensionUiTests
{
    private readonly Mock<IExtensionService> _extensions = new();
    private readonly Mock<IExtensionUiWindow> _window = new();
    private readonly Mock<ISettingsService> _settings = new();
    private StatusBarViewModel _statusBar = null!;
    private DockFactory _dock = null!;
    private ExtensionUi _ui = null!;

    private void Create()
    {
        _extensions.Reset();
        _window.Reset();
        _settings.Reset();
        _statusBar = new StatusBarViewModel();
        _dock = new DockFactory();
        _dock.InitLayout(_dock.CreateLayout());
        _ui = new ExtensionUi(
            _extensions.Object, _dock, Mock.Of<IDialogService>(), _settings.Object, _statusBar, _window.Object) { Owner = () => null };
    }

    private static void Settle() => Dispatcher.UIThread.RunJobs();

    private List<IDockable> Everything()
    {
        var all = new List<IDockable>();
        void Add(IDockable d)
        {
            all.Add(d);
            if (d is IDock { VisibleDockables: { } children }) foreach (var c in children) Add(c);
        }
        Add(_dock.DocumentGroups()[0].Owner is { } o ? Root(o) : _dock.DocumentGroups()[0]);
        return all;
        static IDockable Root(IDockable d) => d.Owner is { } up ? Root(up) : d;
    }

    private static JsonElement Rows(params object[] rows) => JsonSerializer.SerializeToElement(rows);

    #region Web pages

    [AvaloniaTest]
    public void APage_OpensAsATab_AndTellsItsExtensionWhenTheUserClosesIt()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        _ui.SetWebViewTitle("1", "Renamed");
        Settle();

        var tab = Everything().OfType<WebViewDocument>().Single();
        Assert.That(tab.Title, Is.EqualTo("Renamed"));
        Assert.That(_dock.ActiveGroup!.ActiveDockable, Is.SameAs(tab));

        _dock.CloseDockable(tab);
        _extensions.Verify(e => e.NotifyWebViewClosedAsync("1"), Times.Once);
    }

    [AvaloniaTest]
    public void APage_ItsExtensionCloses_IsNotReportedBack()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        _ui.CloseWebView("1");
        Settle();

        Assert.That(Everything().OfType<WebViewDocument>(), Is.Empty);
        _extensions.Verify(e => e.NotifyWebViewClosedAsync(It.IsAny<string>()), Times.Never);
    }

    [AvaloniaTest]
    public async Task Messages_WaitForThePageToLoad_AndKeepTheirOrder()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        Settle();
        var page = Everything().OfType<WebViewDocument>().Single().ViewModel!;

        var first = page.PostAsync("1");
        var second = page.PostAsync("2");
        Assert.That(first.IsCompleted, Is.False);

        var got = new List<string>();
        await page.SetPageReadyAsync(json => { got.Add(json); return Task.CompletedTask; });
        Assert.That(got, Is.EqualTo(new[] { "1", "2" }));
        Assert.That(await first && await second, Is.True);

        page.PageIsAway();
        Assert.That(await page.PostAsync("3"), Is.False, "a page behind another tab is not running");
        page.PageLoads();
        var lost = page.PostAsync("4");
        Assert.That(lost.IsCompleted, Is.False, "it starts again");
        page.MarkClosed();
        Assert.That(await lost, Is.False);
        Assert.That(got, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public void PagesAndTrees_AreStillThere_AfterAProjectsLayoutReplacedTheOldOne()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        var page = Everything().OfType<WebViewDocument>().Single().ViewModel;

        _dock.InitLayout(_dock.CreateLayout());
        Assert.That(Everything().Where(d => d is WebViewDocument or ExtensionTreeTool), Is.Empty);
        _ui.RestoreIntoNewLayout();
        _ui.RestoreIntoNewLayout();

        Assert.That(Everything().OfType<WebViewDocument>().Single().ViewModel, Is.SameAs(page));
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Has.One.Items);
        _extensions.Verify(e => e.NotifyWebViewClosedAsync(It.IsAny<string>()), Times.Never);
    }

    [AvaloniaTest]
    public void ARequestThatFails_IsReported_AndDoesNotEndTheIde()
    {
        Create();
        var problems = new List<string>();
        _ui.ReportProblem = problems.Add;
        _ui.UpdateStatusBarItem(null!);

        Assert.DoesNotThrow(Settle);
        Assert.That(problems, Has.One.Items);
    }

    [AvaloniaTest]
    public void APageThatCannotBeDrawn_ShowsItsSource()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        _ui.SetWebViewPage("1", "<h1>Hello</h1>", "http://127.0.0.1:1/x/page?1");
        Settle();
        var view = new WebViewDocumentView { DataContext = Everything().OfType<WebViewDocument>().Single().ViewModel };
        var window = new Window { Content = view };
        window.Show();
        Settle();

        Assert.That(view.FindControl<Control>("SourceView")!.IsVisible, Is.True);
        Assert.That(view.FindControl<TextBlock>("SourceReason")!.Text, Does.Contain("source"));
        _extensions.Verify(e => e.NotifyWebViewStateAsync("1", true, true));
        window.Close();
    }

    [TestCase("http://127.0.0.1:5/a/page?2", true, Description = "the page after its HTML changed")]
    [TestCase("about:blank", true)]
    [TestCase("http://127.0.0.1:5/b/page?1", false)]
    [TestCase("https://example.com/", false)]
    [TestCase("file:///C:/x.html", false)]
    public void OnlyThePageItself_StaysInTheTab(string target, bool own) =>
        Assert.That(WebViewDocumentView.IsOwnPage(new Uri(target), "http://127.0.0.1:5/a/page?1"), Is.EqualTo(own));

    [AvaloniaTest]
    public void APage_GetsTheColoursOfTheTheme()
    {
        var window = new Window();
        var source = new Uri("avares://VisualGameStudio/Resources/Styles/AppStyles.axaml");
        window.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(source) { Source = source });
        window.Show();
        var variables = WebViewTheme.Variables(window);

        foreach (var name in new[] { "foreground", "editor-background", "button-background", "button-foreground", "input-background", "textLink-foreground" })
            Assert.That(variables, Contains.Key("--vscode-" + name));
        Assert.That(variables["--vscode-foreground"], Does.Match("^#[0-9a-f]{6}([0-9a-f]{2})?$"));
        window.Close();
    }

    #endregion

    #region Trees

    private static object Row(string id, string label, int state = 0, bool hasCommand = false) =>
        new { id, label, description = "", tooltip = (string?)null, collapsibleState = state, hasCommand, themeIcon = "folder" };

    [AvaloniaTest]
    public async Task ATree_IsDockedBehindWhatIsInFront_LoadsWhenShown_AndRunsItsCommands()
    {
        Create();
        _extensions.Setup(e => e.RequestTreeChildrenAsync("v", null, default)).ReturnsAsync(Rows(Row("a", "Apples", 1), Row("b", "Bread", 0, true)));
        _extensions.Setup(e => e.RequestTreeChildrenAsync("v", "a", default)).ReturnsAsync(Rows(Row("a1", "Green")));
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();

        var tool = Everything().OfType<ExtensionTreeTool>().Single();
        var explorer = Everything().OfType<SolutionExplorerTool>().Single();
        Assert.That(tool.Title, Is.EqualTo("Shop"));
        Assert.That(tool.Owner, Is.SameAs(explorer.Owner));
        Assert.That(((IDock)tool.Owner!).ActiveDockable, Is.Not.SameAs(tool));

        var panel = new TreeViewPanel { DataContext = tool.ViewModel };
        var window = new Window { Content = panel };
        window.Show();
        Settle();
        var tree = tool.ViewModel!;
        Assert.That(tree.RootItems.Select(r => r.Label), Is.EqualTo(new[] { "Apples", "Bread" }));
        _extensions.Verify(e => e.NotifyTreeViewChangedAsync("v", "visibility", null, true));

        tree.RootItems[0].IsExpanded = true;
        Settle();
        Assert.That(tree.RootItems[0].Children.Single().Label, Is.EqualTo("Green"));
        _extensions.Verify(e => e.NotifyTreeViewChangedAsync("v", "expand", "a", true));

        await tree.ItemClickedCommand.ExecuteAsync(tree.RootItems[0]);
        await tree.ItemClickedCommand.ExecuteAsync(tree.RootItems[1]);
        _extensions.Verify(e => e.RunTreeItemAsync("v", "a"), Times.Never);
        _extensions.Verify(e => e.RunTreeItemAsync("v", "b"), Times.Once);
        window.Close();
    }

    [AvaloniaTest]
    public async Task ARefreshedTree_KeepsItsOpenRowsAndItsSelection()
    {
        Create();
        _extensions.Setup(e => e.RequestTreeChildrenAsync("v", null, default)).ReturnsAsync(Rows(Row("a", "Apples", 1)));
        _extensions.Setup(e => e.RequestTreeChildrenAsync("v", "a", default)).ReturnsAsync(Rows(Row("a1", "Green")));
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        var tree = _ui.Trees.Single();

        await tree.RevealAsync(new[] { "a", "a1" }, select: true, expand: false);
        Assert.That(tree.SelectedItem!.Id, Is.EqualTo("a1"));
        _extensions.Setup(e => e.RequestTreeChildrenAsync("v", "a", default)).ReturnsAsync(Rows(Row("a1", "Red"), Row("a2", "New")));
        _ui.RefreshTreeView("v", null);
        Settle();

        Assert.That(tree.RootItems.Single().IsExpanded, Is.True);
        Assert.That(tree.RootItems.Single().Children.Select(c => c.Label), Is.EqualTo(new[] { "Red", "New" }));
        Assert.That(tree.SelectedItem!.Label, Is.EqualTo("Red"));
    }

    [AvaloniaTest]
    public void ATree_ComesBackAfterALayoutReset_UnlessTheUserClosedIt()
    {
        Create();
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        _dock.ResetToDefaultLayout();
        var tool = Everything().OfType<ExtensionTreeTool>().Single();

        _dock.CloseDockable(tool);
        _dock.ResetToDefaultLayout();
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Is.Empty);

        _ui.ShowTree(_ui.Trees.Single());
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Has.One.Items);
    }

    [AvaloniaTest]
    public void ATree_MadeWhileTheSideBarIsHidden_WaitsInIt()
    {
        Create();
        _dock.ToggleSideBar();
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Is.Empty);

        _ui.ShowTree(_ui.Trees.Single());
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Has.One.Items);
        Assert.That(Everything().Where(d => d.Id == "LeftDock"), Has.One.Items);
    }

    [AvaloniaTest]
    public void AFloatingTree_IsNotDockedASecondTime_AndGoesWithItsExtension()
    {
        Create();
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        _dock.FloatDockable(Everything().OfType<ExtensionTreeTool>().Single());
        Settle();

        _ui.CreateTreeView("w", "ext", "Other");
        Settle();
        _ui.ShowTree(_ui.Trees[0]);
        Assert.That(Everything().OfType<ExtensionTreeTool>().Select(t => t.Title), Is.EqualTo(new[] { "Other" }));

        _ui.CloseTreeView("v");
        Settle();
        Assert.That(_dock.RootDock!.Windows, Is.Null.Or.Empty);
    }

    #endregion

    #region Status bar and the host stopping

    [AvaloniaTest]
    public void StatusBarItems_AreOrderedByPriority_AndAClickReachesTheExtension()
    {
        Create();
        ExtensionStatusBarItem Item(string id, int priority, bool right = false) =>
            new() { Id = id, Text = "$(check) " + id, Priority = priority, OnRight = right, HasCommand = true };
        _ui.UpdateStatusBarItem(Item("low", 1));
        _ui.UpdateStatusBarItem(Item("high", 9));
        _ui.UpdateStatusBarItem(Item("right", 5, right: true));
        _ui.UpdateStatusBarItem(Item("low", 1));
        Settle();

        Assert.That(_statusBar.ExtensionItemsLeft.Select(i => i.Text), Is.EqualTo(new[] { "high", "low" }));
        Assert.That(_statusBar.ExtensionItemsRight.Select(i => i.Id), Is.EqualTo(new[] { "right" }));
        _statusBar.RunExtensionItemCommand.Execute("high");
        _extensions.Verify(e => e.RunStatusBarItemAsync("high"), Times.Once);
    }

    [AvaloniaTest]
    public void WhenTheHostStops_NothingOfItStaysOnTheScreen()
    {
        Create();
        _ui.CreateWebView("1", "ext", "type", "First", false);
        _ui.CreateTreeView("v", "ext", "Shop");
        _ui.UpdateStatusBarItem(new ExtensionStatusBarItem { Id = "s", Text = "s" });
        _ui.HostStopped();
        Settle();

        Assert.That(Everything().Where(d => d is WebViewDocument or ExtensionTreeTool), Is.Empty);
        Assert.That(_ui.Trees, Is.Empty);
        Assert.That(_statusBar.ExtensionItemsLeft, Is.Empty);

        // The next host makes the same tree again, and it is there.
        _ui.CreateTreeView("v", "ext", "Shop");
        Settle();
        Assert.That(Everything().OfType<ExtensionTreeTool>(), Has.One.Items);
    }

    #endregion

    #region Questions

    private static readonly ExtensionPick Fruit = new()
    {
        Items =
        {
            new ExtensionPickItem { Label = "Sweet", IsSeparator = true },
            new ExtensionPickItem { Label = "$(star) Apple" },
            new ExtensionPickItem { Label = "Banana", Description = "yellow" },
            new ExtensionPickItem { Label = "Cherry" }
        }
    };

    private async Task<T> AnswerIn<T, TDialog>(Task<T> question, Window owner, Action<TDialog> answer) where TDialog : Window
    {
        Settle();
        var dialog = owner.OwnedWindows.OfType<TDialog>().Single();
        answer(dialog);
        for (var i = 0; i < 100 && !question.IsCompleted; i++) { Settle(); await Task.Delay(10); }
        Assert.That(question.IsCompleted, Is.True, "the dialog must have closed");
        return await question;
    }

    [AvaloniaTest]
    public async Task APick_IsNarrowedByTyping_AndAnswersThePlaceInTheWholeList()
    {
        Create();
        var owner = new Window();
        owner.Show();
        _ui.Owner = () => owner;

        var answer = await AnswerIn<IReadOnlyList<int>?, ExtensionPickDialog>(_ui.PickAsync(Fruit, default), owner, dialog =>
        {
            var model = (ExtensionPickViewModel)dialog.DataContext!;
            Assert.That(model.Selected!.Label, Is.EqualTo("Apple"), "the first row that can be picked, without its icon name");
            dialog.KeyTextInput("an");
            Settle();
            dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        });
        Assert.That(answer, Is.EqualTo(new[] { 2 }));
        owner.Close();
    }

    [AvaloniaTest]
    public async Task AQuestion_TheExtensionTakesBack_Closes()
    {
        Create();
        var owner = new Window();
        owner.Show();
        _ui.Owner = () => owner;
        using var withdrawn = new CancellationTokenSource();

        var answer = await AnswerIn<IReadOnlyList<int>?, ExtensionPickDialog>(
            _ui.PickAsync(Fruit, withdrawn.Token), owner, _ => withdrawn.Cancel());
        Assert.That(answer, Is.Null);
        owner.Close();
    }

    [AvaloniaTest]
    public async Task AText_TheExtensionRefuses_KeepsTheBoxOpen()
    {
        Create();
        var owner = new Window();
        owner.Show();
        _ui.Owner = () => owner;
        Task<string?> Check(string text) => Task.FromResult(text.Length < 3 ? "too short" : null);

        var answer = await AnswerIn<string?, ExtensionInputDialog>(
            _ui.AskTextAsync(new ExtensionInput { Value = "ab" }, Check, default), owner, dialog =>
            {
                var model = (ExtensionInputViewModel)dialog.DataContext!;
                dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                Settle();
                Assert.That(dialog.IsVisible, Is.True);
                Assert.That(model.Problem, Is.EqualTo("too short"));
                model.Value = "abc";
                dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            });
        Assert.That(answer, Is.EqualTo("abc"));
        owner.Close();
    }

    #endregion

    #region Settings, languages and launching

    [AvaloniaTest]
    public void ASetting_IsWritten_AndOneForAMissingWorkspaceIsRefused()
    {
        Create();
        var value = JsonSerializer.SerializeToElement(4);
        var write = _ui.UpdateSettingAsync("a.b", value, false);
        var remove = _ui.UpdateSettingAsync("a.b", null, false);
        var refused = _ui.UpdateSettingAsync("a.b", value, true);
        Settle();

        var set = _settings.Invocations.Single(i => i.Method.Name == nameof(ISettingsService.Set));
        Assert.That(set.Arguments, Is.EqualTo(new object[] { "a.b", 4, SettingsScope.User }));
        _settings.Verify(s => s.Remove("a.b", SettingsScope.User));
        Assert.That(write.IsCompletedSuccessfully && remove.IsCompletedSuccessfully, Is.True);
        Assert.ThrowsAsync<InvalidOperationException>(() => refused);
    }

    [TestCase("file:///C:/Windows/System32/calc.exe")]
    [TestCase("ms-settings:")]
    [TestCase("calc.exe")]
    public async Task OnlyAddresses_AreOpenedOutsideTheIde(string target)
    {
        Create();
        Assert.That(await _ui.OpenExternalAsync(target), Is.False);
    }

    [Test]
    public void EveryLanguageOffered_HasAFileEndingThatLeadsBackToIt()
    {
        foreach (var id in LanguageFileTypes.EditorLanguageIds.Where(l => l != "plaintext"))
            Assert.That(LanguageFileTypes.GetEditorLanguageId("x" + LanguageFileTypes.ExtensionForEditorLanguage(id)), Is.EqualTo(id));
        Assert.That(LanguageFileTypes.ExtensionForEditorLanguage("klingon"), Is.Null);
    }

    [Test]
    public void ALaunchConfiguration_IsRead_AndAForeignDebuggerIsRefused()
    {
        var entry = MainWindowViewModel.ReadLaunchEntry(JsonSerializer.SerializeToElement(new
        {
            type = "basiclang", name = "Mine", cwd = "${workspaceFolder}/out", args = new[] { "a", "b" },
            env = new { X = "1" }, stopOnEntry = true
        }), "C:/p");
        Assert.That((entry.Name, entry.Cwd, string.Join(",", entry.Args), entry.Env["X"], entry.StopOnEntry),
            Is.EqualTo(("Mine", "C:/p/out", "a,b", "1", true)));

        var foreign = JsonSerializer.SerializeToElement(new { type = "python", name = "x" });
        Assert.That(() => MainWindowViewModel.ReadLaunchEntry(foreign, "C:/p"),
            Throws.InvalidOperationException.With.Message.Contains("python"));
    }

    [TestCase("plain", "plain")]
    [TestCase("two words", "\"two words\"")]
    [TestCase("", "\"\"")]
    [TestCase("a\"b", "\"a\\\"b\"")]
    [TestCase("C:\\My Dir\\", "\"C:\\My Dir\\\\\"")]
    [TestCase("R&D", "R&D")]
    public void ATaskArgument_IsQuotedWhenItMustBe(string argument, string quoted) =>
        Assert.That(TaskRunnerService.QuoteArgument(argument, shell: false), Is.EqualTo(quoted));

    [Test, Platform(Include = "Win", Reason = "secrets are saved only on Windows")]
    public void Secrets_OfTwoOpenIdes_DoNotEraseEachOther()
    {
        var folder = Directory.CreateTempSubdirectory("vgs-secrets-").FullName;
        try
        {
            var file = Path.Combine(folder, "secrets.json");
            var first = new ExtensionSecretStore(file);
            var second = new ExtensionSecretStore(file);
            first.Set("ext", "a", "1");
            second.Set("ext", "b", "2");
            first.Remove("ext", "none");
            Assert.That((first.Get("ext", "b"), second.Get("ext", "a")), Is.EqualTo(("2", "1")));

            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.DoesNotThrow(() => _ = new ExtensionSecretStore(file));
                Assert.That(() => first.Set("ext", "c", "3"), Throws.InstanceOf<IOException>());
            }
            Assert.That(first.Get("ext", "a"), Is.EqualTo("1"), "what could not be read was not replaced");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    #endregion
}
