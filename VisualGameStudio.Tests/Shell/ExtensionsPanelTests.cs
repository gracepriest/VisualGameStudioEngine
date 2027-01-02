using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.Core.Models;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell.ViewModels.Panels;
using VisualGameStudio.Shell.Views.Panels;
using VisualGameStudio.Tests.Services;

namespace VisualGameStudio.Tests.Shell;

/// <summary>The Extensions panel over the real client, installer and service, against a registry on loopback.</summary>
[TestFixture]
public class ExtensionsPanelTests
{
    private string _root = null!;
    private FakeRegistry _registry = null!;
    private OpenVsxClient _client = null!;
    private ExtensionService _service = null!;
    private ExtensionsViewModel _panel = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "vgs-panel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "extensions"));
        _registry = new FakeRegistry();
        _client = new OpenVsxClient(_registry.Url);
        _service = new ExtensionService(Mock.Of<IOutputService>(), extensionsRoot: _root,
            vsixInstaller: new VsixInstaller(_client, Path.Combine(_root, "extensions")));
    }

    [TearDown]
    public void TearDown()
    {
        _panel?.Dispose();
        _service.Dispose();
        _client.Dispose();
        _registry.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* in %TEMP% */ }
    }

    // Not in SetUp: that runs outside the UI thread, and the panel's timer and events belong to it.
    private void OpenPanel()
    {
        _panel = new ExtensionsViewModel(_client);
        _panel.SetExtensionService(_service);
        _panel.OnExtensionsLoaded();
    }

    private static async Task Until(Func<bool> done, string what)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Assert.That(done(), Is.True, what);
    }

    private async Task<ExtensionItemViewModel> FindOnRegistry(string name, string version)
    {
        // The search's own link is wrong on purpose: it is whichever platform's build the registry lists first.
        _registry.Answer("/api/-/search", $$"""
            { "totalSize": 1, "extensions": [ { "name": "{{name}}", "namespace": "acme", "version": "{{version}}",
              "files": { "download": "{{_registry.Url}}/files/wrong-platform.vsix" } } ] }
            """);
        _panel.SetFilterCommand.Execute("Popular");
        await Until(() => !_panel.IsSearching, "the search ends");
        return _panel.SearchResults.Single();
    }

    [AvaloniaTest]
    public async Task Install_Update_Disable_Uninstall_AsTheUserSeesThem()
    {
        OpenPanel();
        _registry.Publish("a", "1.0.0");
        var found = await FindOnRegistry("a", "1.0.0");
        Assert.That((found.IsInstalled, found.CanEnable, found.CanDisable), Is.EqualTo((false, false, false)));

        await _panel.InstallCommand.ExecuteAsync(found);
        Assert.That(_panel.StatusMessage, Is.EqualTo("a installed."));
        Assert.That((found.IsInstalled, found.CanDisable), Is.EqualTo((true, true)));
        var item = _panel.InstalledExtensions.Single();

        _registry.Publish("a", "1.1.0");
        await _panel.RefreshCommand.ExecuteAsync(null);
        Assert.That((_panel.StatusMessage, item.AvailableVersion), Is.EqualTo(("1 update available.", "1.1.0")));

        await _panel.UpdateCommand.ExecuteAsync(item);
        Assert.That(_panel.InstalledExtensions.Single(), Is.SameAs(item), "a selected item stays selected");
        Assert.That((item.Version, item.HasUpdate), Is.EqualTo(("1.1.0", false)));

        await _panel.DisableCommand.ExecuteAsync(item);
        Assert.That((item.CanEnable, item.Status), Is.EqualTo((true, "Disabled")));
        await _panel.EnableCommand.ExecuteAsync(item);
        Assert.That((item.CanDisable, item.Status), Is.EqualTo((true, "")));

        await _panel.UninstallCommand.ExecuteAsync(item);
        Assert.That(_panel.InstalledExtensions, Is.Empty);
        Assert.That(found.IsInstalled, Is.False, "the search result offers Install again");
    }

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [AvaloniaTest]
    public async Task Icons_ComeFromTheRegistry_AndFromTheInstalledFolder_AndABadOneIsNoError()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "extensions", "acme.a-1.0.0")).FullName;
        File.WriteAllText(Path.Combine(folder, "package.json"), FakeRegistry.Manifest("a", "1.0.0", """ "icon": "art/icon.png", """));
        Directory.CreateDirectory(Path.Combine(folder, "art"));
        File.WriteAllBytes(Path.Combine(folder, "art", "icon.png"), Png);
        await _service.DiscoverExtensionsAsync();
        OpenPanel();
        _registry.Answer("/good.png", Png);
        _registry.Answer("/bad.png", "not a picture");
        _registry.Answer("/api/-/search", $$"""
            { "totalSize": 3, "extensions": [
              { "name": "good", "namespace": "acme", "version": "1", "files": { "icon": "{{_registry.Url}}/good.png" } },
              { "name": "bad", "namespace": "acme", "version": "1", "files": { "icon": "{{_registry.Url}}/bad.png" } },
              { "name": "none", "namespace": "acme", "version": "1", "files": { } } ] }
            """);

        _panel.SetFilterCommand.Execute("Popular");

        await Until(() => _panel.SearchResults.Count == 3 && _panel.SearchResults[0].Icon != null, "the registry's icon");
        await Until(() => _panel.InstalledExtensions.Single().Icon != null, "the installed extension's icon");
        Assert.That(_panel.SearchResults.Skip(1).Select(r => r.Icon), Is.All.Null);
        Assert.That(_panel.StatusMessage, Is.EqualTo("Found 3 extension(s)"));
    }

    [AvaloniaTest]
    public async Task Install_WithNoBuildForThisComputer_SaysSo()
    {
        OpenPanel();
        _registry.Answer("/api/acme/a", """{ "name": "a", "namespace": "acme", "version": "1", "downloads": { "alpine-riscv": "x" } }""");

        await _panel.InstallCommand.ExecuteAsync(await FindOnRegistry("a", "1"));

        Assert.That(_panel.StatusMessage, Does.Contain("no version for this computer"));
        Assert.That(_panel.InstalledExtensions, Is.Empty);
    }

    [AvaloniaTest]
    public async Task AnUninstallThatFails_IsNotShownAsDone()
    {
        var service = new Mock<IExtensionService>();
        service.Setup(s => s.InstalledExtensions).Returns(new[] { new Extension { Id = "acme.a", Name = "A", InstallPath = _root } });
        service.Setup(s => s.UninstallAsync("acme.a")).ReturnsAsync(false);
        _panel = new ExtensionsViewModel(_client);
        _panel.SetExtensionService(service.Object);

        await _panel.UninstallCommand.ExecuteAsync(_panel.InstalledExtensions.Single());

        Assert.That(_panel.StatusMessage, Does.StartWith("Could not uninstall A"));
        Assert.That(_panel.InstalledExtensions.Single().IsInstalled, Is.True);
        Assert.That(Directory.Exists(_root), Is.True, "the panel deletes nothing itself");
    }

    [AvaloniaTest]
    public async Task OnlyAFinishedSearchSaysNothingWasFound()
    {
        OpenPanel();
        _registry.Answer("/api/-/search", "", 500);
        _panel.SetFilterCommand.Execute("Recommended");
        await Until(() => !_panel.IsSearching, "the search ends");
        Assert.That(_panel.FoundNothing, Is.False);
        Assert.That(_panel.StatusMessage, Does.StartWith("Search failed"));

        _registry.Answer("/api/-/search", """{ "totalSize": 0, "extensions": [] }""");
        _panel.SetFilterCommand.Execute("Recommended");
        await Until(() => _panel.FoundNothing, "nothing matched");

        _panel.SetFilterCommand.Execute("Installed");
        Assert.That(_panel.FoundNothing, Is.False, "it is not said over the installed list");
    }

    [AvaloniaTest]
    public async Task Details_ShowReadmeAndChangelog_AsText()
    {
        OpenPanel();
        _registry.Publish("a", "1.0.0", $"\"deprecated\": true, \"files\": {{ \"readme\": \"{_registry.Url}/r\", \"changelog\": \"{_registry.Url}/c\" }},");
        _registry.Answer("/r", "# Hello\n[![badge](b.svg)](x)\n<p align=\"center\">Use **this** [guide](http://g)</p>");
        _registry.Answer("/c", "## 1.0.0\n- First");
        var item = await FindOnRegistry("a", "1.0.0");

        _panel.SelectedExtension = item;
        await Until(() => item.Readme != "Loading...", "the details load");

        Assert.That(item.Readme, Is.EqualTo("Hello\n\nUse this guide"));
        Assert.That(item.Changelog, Is.EqualTo("1.0.0\n- First"));
        Assert.That(item.Status, Is.EqualTo("No longer maintained"));
    }

    /// <summary>The real view. It asks for updates by itself, once, and shows the button on the row that has one.</summary>
    [AvaloniaTest]
    public async Task TheView_ChecksOnceWhenShown_AndOffersTheUpdate()
    {
        var vsix = Path.Combine(_root, "a.vsix");
        File.WriteAllBytes(vsix, FakeRegistry.Vsix(FakeRegistry.Manifest("a", "1.0.0")));
        await _service.InstallFromFileAsync(vsix);
        _registry.Publish("a", "2.0.0");
        OpenPanel();
        Assert.That(_registry.Requests, Is.Empty, "nothing is asked before somebody looks");

        using var rig = new MainWindowRig();
        rig.UseTheme();
        var view = new ExtensionsView { DataContext = _panel };
        var window = new Window { Width = 500, Height = 600, Content = view };
        window.Show();
        MainWindowRig.Pump(window);
        await Until(() => _panel.InstalledExtensions.Single().HasUpdate, "the check finds the update");
        MainWindowRig.Pump(window);

        var update = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Update");
        Assert.That(update.IsEffectivelyVisible, Is.True);
        Assert.That(update.Command, Is.SameAs(_panel.UpdateCommand));
        Assert.That((update.Background as Avalonia.Media.ISolidColorBrush)?.Color, Is.EqualTo(Avalonia.Media.Color.Parse("#388A34")));

        window.Content = null;
        window.Content = view;
        MainWindowRig.Pump(window);
        await Task.Delay(100);
        Assert.That(_registry.Requests, Has.Count.EqualTo(1));
        window.Close();
    }

    // ------------------------------------------------------------------ what the window tells extensions

    [AvaloniaTest]
    public void OpeningAndClosingAProject_TellsExtensionsWhichFolderIsOpen()
    {
        using var rig = new MainWindowRig();
        var told = new List<string>();
        rig.Mock<IExtensionService>().Setup(s => s.SetWorkspaceFoldersAsync(It.IsAny<IReadOnlyList<string>>()))
            .Callback((IReadOnlyList<string> f) => told.Add(string.Join("+", f))).Returns(Task.CompletedTask);
        rig.Mock<IWorkspaceService>().Setup(w => w.Folders).Returns(new List<WorkspaceFolder>());
        _ = rig.Shell;
        var project = new BasicLangProject { Name = "P", FilePath = Path.Combine(_root, "P.blproj") };

        rig.Mock<IProjectService>().Raise(p => p.ProjectOpened += null, new ProjectEventArgs(project));
        rig.Mock<IWorkspaceService>().Setup(w => w.Folders).Returns(new List<WorkspaceFolder> { new() { Path = "extra" } });
        rig.Mock<IWorkspaceService>().Raise(w => w.WorkspaceChanged += null, EventArgs.Empty);
        rig.Mock<IProjectService>().Raise(p => p.ProjectClosed += null, new ProjectEventArgs(project));

        Assert.That(told, Is.EqualTo(new[] { _root, _root + "+extra", "extra" }));
    }

    [AvaloniaTest]
    public async Task AHostThatHasJustStarted_IsToldOfTheOpenFiles_AsTheyAreNow()
    {
        var path = Path.Combine(_root, "a.json");
        File.WriteAllText(path, "{}");
        using var rig = new MainWindowRig();
        rig.Use<IFileService>(new FileService());
        var tab = await rig.OpenAsync(path);
        tab.TextDocument.Insert(1, "\"typed\": 1");

        rig.Mock<IExtensionService>().Raise(s => s.ExtensionHostStateChanged += null, rig, true);

        rig.Mock<IExtensionService>().Verify(s => s.NotifyDocumentOpenedAsync(
            path, "json", 1, "{\"typed\": 1}", It.IsAny<System.Threading.CancellationToken>()), Times.Once);
    }
}
