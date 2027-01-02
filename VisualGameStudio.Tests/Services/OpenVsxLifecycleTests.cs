using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Tests.Services;

/// <summary>An Open VSX on loopback: it answers what a test puts in it, and 404 to the rest.</summary>
internal sealed class FakeRegistry : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, (int Status, byte[] Body)> _answers = new();

    public string Url { get; }
    public List<string> Requests { get; } = new();

    public FakeRegistry()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); } catch { return; }
                try
                {
                    lock (Requests) Requests.Add(context.Request.Url!.PathAndQuery);
                    var (status, body) = _answers.GetValueOrDefault(context.Request.Url!.AbsolutePath, (404, Array.Empty<byte>()));
                    context.Response.StatusCode = status;
                    context.Response.ContentLength64 = body.Length;
                    context.Response.OutputStream.Write(body);
                    context.Response.Close();
                }
                catch { /* the client went away */ }
            }
        });
    }

    public void Answer(string path, string body, int status = 200) => Answer(path, Encoding.UTF8.GetBytes(body), status);

    public void Answer(string path, byte[] body, int status = 200) => _answers[path] = (status, body);

    /// <summary>Lists acme.<paramref name="name"/> at <paramref name="version"/>, with a package that installs.</summary>
    public void Publish(string name, string version, string more = "")
    {
        var file = $"/files/{name}-{version}.vsix";
        Answer(file, Vsix(Manifest(name, version)));
        Answer($"/api/acme/{name}", $$"""
            { "name": "{{name}}", "namespace": "acme", "version": "{{version}}", {{more}}
              "downloads": { "universal": "{{Url}}{{file}}" } }
            """);
    }

    public static string Manifest(string name, string version, string more = "") => $$"""
        { "name": "{{name}}", "publisher": "acme", "version": "{{version}}", "displayName": "{{name}}", {{more}}
          "engines": { "vscode": "^1.75.0" },
          "contributes": { "commands": [ { "command": "{{name}}.run", "title": "Run" } ],
                           "keybindings": [ { "command": "{{name}}.run", "key": "ctrl+alt+r" } ] } }
        """;

    public static byte[] Vsix(string manifest, params (string Name, string Text)[] files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create))
        {
            foreach (var (name, text) in files.Prepend(("package.json", manifest)))
            {
                using var writer = new StreamWriter(zip.CreateEntry("extension/" + name).Open());
                writer.Write(text);
            }
        }
        return memory.ToArray();
    }

    public void Dispose() => _listener.Close();
}

/// <summary>Installing, updating, switching off and removing extensions, against the real client, installer and service.</summary>
[TestFixture]
public class OpenVsxLifecycleTests
{
    private string _root = null!;
    private string _extensions = null!;
    private FakeRegistry _registry = null!;
    private OpenVsxClient _client = null!;
    private ExtensionService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "vgs-openvsx-" + Guid.NewGuid().ToString("N"));
        _extensions = Path.Combine(_root, "extensions");
        Directory.CreateDirectory(_extensions);
        _registry = new FakeRegistry();
        _client = new OpenVsxClient(_registry.Url);
        _service = NewService();
    }

    [TearDown]
    public void TearDown()
    {
        _service.Dispose();
        _client.Dispose();
        _registry.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* in %TEMP% */ }
    }

    private ExtensionService NewService() =>
        new(Mock.Of<IOutputService>(), extensionsRoot: _root, vsixInstaller: new VsixInstaller(_client, _extensions));

    private async Task Install(string name, string version)
    {
        var vsix = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".vsix");
        File.WriteAllBytes(vsix, FakeRegistry.Vsix(FakeRegistry.Manifest(name, version), ("data.txt", version)));
        var result = await _service.InstallFromFileAsync(vsix);
        Assert.That(result.Success, Is.True, result.Error);
    }

    private string[] Folders() => Directory.GetDirectories(_extensions).Select(d => Path.GetFileName(d)!).OrderBy(d => d).ToArray();

    // ------------------------------------------------------------------ the registry

    [TestCase("""{ "downloads": { "alpine-arm64": "a", "win32-x64": "w", "universal": "u" }, "files": { "download": "a" } }""", "w")]
    [TestCase("""{ "downloads": { "alpine-arm64": "a", "universal": "u" }, "files": { "download": "a" } }""", "u")]
    [TestCase("""{ "downloads": { "alpine-arm64": "a" }, "files": { "download": "a" } }""", null)]
    [TestCase("""{ "files": { "download": "f" } }""", "f")]
    [TestCase("""{ "targetPlatform": "alpine-arm64", "files": { "download": "a" } }""", null)]
    public async Task TheDownloadIsTheBuildForThisComputer_OrNone(string detail, string? expected)
    {
        _registry.Answer("/api/acme/native", detail);

        var got = await _client.GetExtensionAsync("acme", "native");

        Assert.That(got!.DownloadUrlFor("win32-x64"), Is.EqualTo(expected));
    }

    [Test]
    public async Task NotThere_IsNull_ButAFailureIsAnError()
    {
        _registry.Answer("/api/acme/broken", "", 500);

        Assert.That(await _client.GetExtensionAsync("acme", "missing"), Is.Null);
        Assert.ThrowsAsync<HttpRequestException>(() => _client.GetExtensionAsync("acme", "broken"));
    }

    [Test]
    public async Task TopRated_SortsByAFieldTheRegistryKnows()
    {
        await _client.GetTopRatedAsync();

        Assert.That(_registry.Requests.Single(), Does.Contain("sortBy=rating"), "averageRating is answered with a 400");
    }

    [TestCase("1.10.0", "1.9.0", true)]
    [TestCase("1.9.0", "1.10.0", false)]
    [TestCase("1.0.0", "1.0.0", false)]
    [TestCase("1.0", "1.0.0", false)]
    [TestCase("2.0.0", "2.0.0-beta", true)]
    [TestCase("2.0.0-beta", "2.0.0", false)]
    [TestCase("2.0.0-beta.10", "2.0.0-beta.9", true)]
    [TestCase("1.0.0+build2", "1.0.0+build1", false)]
    public void VersionsAreComparedAsVersions(string candidate, string installed, bool newer) =>
        Assert.That(VsixInstaller.IsNewer(candidate, installed), Is.EqualTo(newer));

    // ------------------------------------------------------------------ updates

    [Test]
    public async Task CheckForUpdates_OffersOnlyWhatIsNewer()
    {
        await Install("old", "1.9.0");
        await Install("current", "2.0.0");
        await Install("ahead", "3.0.0");
        await Install("private", "1.0.0");
        _registry.Publish("old", "1.10.0");
        _registry.Publish("current", "2.0.0");
        _registry.Publish("ahead", "2.9.0");

        var updates = await _service.CheckForUpdatesAsync();

        Assert.That(updates.Select(u => (u.Extension.Id, u.CurrentVersion, u.NewVersion)),
            Is.EqualTo(new[] { ("acme.old", "1.9.0", "1.10.0") }));
    }

    [Test]
    public async Task CheckForUpdates_ThatCannotAsk_SaysSo()
    {
        await Install("a", "1.0.0");
        _registry.Answer("/api/acme/a", "", 503);

        Assert.ThrowsAsync<InvalidOperationException>(() => _service.CheckForUpdatesAsync());
    }

    [Test]
    public async Task Update_ReplacesTheOldVersion_WithoutDoublingWhatItContributes()
    {
        await Install("a", "1.0.0");
        _registry.Publish("a", "1.1.0");

        var result = await _service.UpdateAsync("acme.a");

        Assert.That(result.Success, Is.True, result.Error);
        Assert.That(_service.InstalledExtensions.Single().Version, Is.EqualTo("1.1.0"));
        Assert.That(Folders(), Is.EqualTo(new[] { "acme.a-1.1.0" }), "neither the old version nor a staging folder is left");
        Assert.That(_service.GetContributedCommands(), Has.Count.EqualTo(1));
        Assert.That(_service.GetContributedKeybindings(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Update_OfADisabledExtension_LeavesItDisabled_AlsoAfterARestart()
    {
        await Install("a", "1.0.0");
        await _service.DisableAsync("acme.a");
        _registry.Publish("a", "1.1.0");

        await _service.UpdateAsync("acme.a");

        Assert.That(_service.GetExtension("acme.a")!.IsEnabled, Is.False);
        Assert.That(_service.GetContributedCommands(), Is.Empty);

        using var next = NewService();
        await next.DiscoverExtensionsAsync();
        Assert.That(next.GetExtension("acme.a")!.IsEnabled, Is.False);
    }

    [Test]
    public async Task AnUpdateOrUninstall_LeavesAnExtensionWithASimilarNameAlone()
    {
        await Install("foo", "1.0.0");
        await Install("foo-bar", "1.0.0");

        await Install("foo", "1.1.0");
        Assert.That(Folders(), Is.EqualTo(new[] { "acme.foo-1.1.0", "acme.foo-bar-1.0.0" }));

        Assert.That(await _service.UninstallAsync("acme.foo"), Is.True);
        Assert.That(Folders(), Is.EqualTo(new[] { "acme.foo-bar-1.0.0" }));
    }

    [Test, Platform(Include = "Win", Reason = "Only Windows refuses to move a file in use.")]
    public async Task AFileInUse_FailsTheChange_AndLeavesTheExtensionWhole()
    {
        await Install("a", "1.0.0");
        var folder = Path.Combine(_extensions, "acme.a-1.0.0");
        var vsix = Path.Combine(_root, "again.vsix");
        File.WriteAllBytes(vsix, FakeRegistry.Vsix(FakeRegistry.Manifest("a", "1.0.0"), ("data.txt", "again")));

        using (new FileStream(Path.Combine(folder, "data.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.That((await _service.InstallFromFileAsync(vsix)).Success, Is.False);
            Assert.That(await _service.UninstallAsync("acme.a"), Is.False);
        }

        Assert.That(File.ReadAllText(Path.Combine(folder, "data.txt")), Is.EqualTo("1.0.0"));
        Assert.That(File.Exists(Path.Combine(folder, "package.json")), Is.True);
        Assert.That(Folders(), Is.EqualTo(new[] { "acme.a-1.0.0" }));
        Assert.That(_service.GetExtension("acme.a")!.IsActive, Is.True, "still installed, so still working");
        Assert.That(_service.GetContributedCommands(), Has.Count.EqualTo(1));
    }

    [TestCase("1/../../precious")]
    [TestCase("1\\\\..\\\\..\\\\precious")]
    public async Task AVersionThatIsAPath_InstallsNothing_AndDeletesNothing(string version)
    {
        var precious = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "precious")).FullName, "work.txt");
        File.WriteAllText(precious, "mine");
        var vsix = Path.Combine(_root, "bad.vsix");
        File.WriteAllBytes(vsix, FakeRegistry.Vsix(FakeRegistry.Manifest("a", version)));

        var result = await _service.InstallFromFileAsync(vsix);

        Assert.That(result.Success, Is.False);
        Assert.That(result.Error, Does.Contain("cannot be used"));
        Assert.That(File.ReadAllText(precious), Is.EqualTo("mine"));
        Assert.That(Folders(), Is.Empty);
    }

    [Test, Platform(Include = "Win", Reason = "Only Windows refuses to move a file in use.")]
    public async Task AnUninstallThatFailsHalfway_PutsBackTheVersionsAlreadyMoved()
    {
        await Install("a", "1.10.0");
        var stale = Directory.CreateDirectory(Path.Combine(_extensions, "acme.a-1.9.0")).FullName;
        File.WriteAllText(Path.Combine(stale, "package.json"), FakeRegistry.Manifest("a", "1.9.0"));
        File.WriteAllText(Path.Combine(stale, "data.txt"), "");

        using (new FileStream(Path.Combine(stale, "data.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.That(await _service.UninstallAsync("acme.a"), Is.False);
        }

        Assert.That(File.ReadAllText(Path.Combine(_extensions, "acme.a-1.10.0", "data.txt")), Is.EqualTo("1.10.0"));
        Assert.That(Folders(), Is.EqualTo(new[] { "acme.a-1.10.0", "acme.a-1.9.0" }));
    }

    // ------------------------------------------------------------------ after a crash

    private void Leave(string folder, string name, string version = "1.0.0")
    {
        var path = Directory.CreateDirectory(Path.Combine(_extensions, folder)).FullName;
        File.WriteAllText(Path.Combine(path, "data.txt"), folder);
        File.WriteAllText(Path.Combine(path, "package.json"), FakeRegistry.Manifest(name, version));
    }

    [Test]
    public void ACrashedInstallOrUninstall_GivesBackWhatItHadMoved_AndLeavesNothingElse()
    {
        Leave(".staging-1/old", "replaced");
        Leave(".staging-1/new", "halfcopied");
        Leave(".staging-2/0", "a");
        Leave(".staging-2/1", "a", "1.1.0");
        Leave(".staging-3/old", "again");
        Leave("acme.again-1.0.0", "again");
        Leave(".staging-4/old", "b", "1/../../precious");
        Leave(".deleted-5/0", "removed");

        using var installer = new VsixInstaller(_client, _extensions);

        Assert.That(Folders(), Is.EquivalentTo(new[] { "acme.replaced-1.0.0", "acme.a-1.0.0", "acme.a-1.1.0", "acme.again-1.0.0" }));
        Assert.That(File.ReadAllText(Path.Combine(_extensions, "acme.again-1.0.0", "data.txt")), Is.EqualTo("acme.again-1.0.0"),
            "the copy that was put in place stays");
        Assert.That(Directory.GetFiles(_extensions, "*.lock"), Is.Empty);
    }

    [Test]
    public void AnInstallInAnotherWindow_IsLeftAlone()
    {
        Leave(".staging-1/old", "a");
        using (new FileStream(Path.Combine(_extensions, ".staging-1.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            using var installer = new VsixInstaller(_client, _extensions);
            Assert.That(Folders(), Is.EqualTo(new[] { ".staging-1" }));
        }
    }

    [Test]
    public async Task AnInstallAndAnUninstall_LeaveNothingBehind()
    {
        await Install("a", "1.0.0");
        Assert.That(Directory.GetFileSystemEntries(_extensions, ".*"), Is.Empty);
        await _service.UninstallAsync("acme.a");
        Assert.That(Directory.GetFileSystemEntries(_extensions, ".*"), Is.Empty);
    }

    // ------------------------------------------------------------------ on, off, gone

    [Test]
    public async Task Disable_TakesBackItsCommandsAndKeys_AndEnableReturnsThemOnce()
    {
        await Install("a", "1.0.0");

        Assert.That(await _service.DisableAsync("ACME.A"), Is.True, "ids are the same in any case");
        Assert.That(_service.GetContributedCommands(), Is.Empty);
        Assert.That(_service.GetContributedKeybindings(), Is.Empty);

        Assert.That(await _service.EnableAsync("acme.a"), Is.True);
        Assert.That(_service.GetContributedCommands(), Has.Count.EqualTo(1));
        Assert.That(_service.GetContributedKeybindings(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Uninstall_OfSomethingNotInstalled_IsNotReportedAsDone() =>
        Assert.That(await _service.UninstallAsync("acme.none"), Is.False);

    [Test]
    public async Task Discovery_OfTwoVersions_TakesTheNewer()
    {
        foreach (var version in new[] { "1.9.0", "1.10.0" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(_extensions, "acme.a-" + version));
            File.WriteAllText(Path.Combine(folder.FullName, "package.json"), FakeRegistry.Manifest("a", version));
        }

        await _service.DiscoverExtensionsAsync();

        Assert.That(_service.InstalledExtensions.Single().Version, Is.EqualTo("1.10.0"));
        Assert.That(_service.GetContributedCommands(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ANameKeptInTheLanguageFile_IsShown()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_extensions, "acme.a-1.0.0"));
        File.WriteAllText(Path.Combine(folder.FullName, "package.json"),
            FakeRegistry.Manifest("a", "1.0.0").Replace("\"displayName\": \"a\"", "\"displayName\": \"%name%\""));
        File.WriteAllText(Path.Combine(folder.FullName, "package.nls.json"), """{ "name": "A \"nice\" one" }""");

        await _service.DiscoverExtensionsAsync();

        Assert.That(_service.InstalledExtensions.Single().Name, Is.EqualTo("A \"nice\" one"));
    }

    // ------------------------------------------------------------------ folders

    [TestCase("project.json", true)]
    [TestCase("**/project.json", true)]
    [TestCase("src/*.vb", true)]
    [TestCase("src", true)]
    [TestCase("*.vb", false)]
    [TestCase("**/*.py", false)]
    public void WorkspaceContains_MatchesAsVsCodeDoes(string pattern, bool expected)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "work", "src")).Parent!.FullName;
        File.WriteAllText(Path.Combine(folder, "project.json"), "");
        File.WriteAllText(Path.Combine(folder, "src", "a.vb"), "");

        Assert.That(ExtensionWorkspace.Contains(folder, pattern), Is.EqualTo(expected));
    }

    /// <summary>With real Node: an extension waiting for a kind of folder starts when one is open, whichever of the two
    /// came first, and is told where it is.</summary>
    [TestCase(true), TestCase(false), Category("Integration")]
    public async Task AnExtensionWaitingForAFolder_StartsWhenItIsOpen(bool folderFirst)
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");

        var work = Directory.CreateDirectory(Path.Combine(_root, "C# work")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        File.WriteAllText(Path.Combine(work, "thing.acme"), "");
        var answer = Path.Combine(_root, "answer.txt");
        var folder = Directory.CreateDirectory(Path.Combine(_extensions, "acme.a-1.0.0"));
        File.WriteAllText(Path.Combine(folder.FullName, "package.json"), FakeRegistry.Manifest("a", "1.0.0",
            "\"main\": \"./main.js\", \"activationEvents\": [\"workspaceContains:**/*.acme\"],"));
        File.WriteAllText(Path.Combine(folder.FullName, "main.js"), $$"""
            const vscode = require('vscode');
            exports.activate = async () => {
                const found = await vscode.workspace.findFiles('**/*.acme');
                const text = [vscode.workspace.workspaceFolders.map(f => f.name + '=' + f.uri.fsPath).join('+'),
                              vscode.workspace.asRelativePath(found[0])].join('|');
                require('fs').writeFileSync({{System.Text.Json.JsonSerializer.Serialize(answer)}}, text);
            };
            """);

        if (folderFirst) await _service.SetWorkspaceFoldersAsync(new[] { work });
        await _service.ActivateStaticContributionsAsync();
        if (!folderFirst)
        {
            await _service.SetWorkspaceFoldersAsync(new[] { other });
            Assert.That(_service.GetExtension("acme.a")!.IsActive, Is.False, "this folder is not one it waits for");
            await _service.SetWorkspaceFoldersAsync(new[] { work });
        }

        Assert.That(_service.GetExtension("acme.a")!.Status, Is.EqualTo(ExtensionStatus.Active));
        Assert.That(File.ReadAllText(answer), Is.EqualTo($"C# work={work}|thing.acme").IgnoreCase);
    }

    private string Answer => Path.Combine(_root, "answer.txt");

    private string Said => File.Exists(Answer) ? File.ReadAllText(Answer) : "";

    /// <summary>Installs an extension that starts at once, with <c>say(text)</c> to report to the test.</summary>
    private async Task InstallCode(string name, string version, string code)
    {
        var vsix = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".vsix");
        File.WriteAllBytes(vsix, FakeRegistry.Vsix(
            FakeRegistry.Manifest(name, version, "\"main\": \"./main.js\", \"activationEvents\": [\"*\"],"),
            ("main.js", $"const say = t => require('fs').appendFileSync({System.Text.Json.JsonSerializer.Serialize(Answer)}, t + ' ');\n{code}")));
        var result = await _service.InstallFromFileAsync(vsix);
        Assert.That(result.Success, Is.True, result.Error);
    }

    private async Task UntilSaid(string text)
    {
        for (var i = 0; i < 1000 && !Said.Contains(text); i++) await Task.Delay(20);
        Assert.That(Said, Does.Contain(text));
    }

    /// <summary>With real Node: one that never leaves activate() holds up no other, and once disabled or replaced it does
    /// not come alive when its wait ends.</summary>
    [Test, Category("Integration"), CancelAfter(120000)]
    public async Task AnExtensionStillStarting_HoldsUpNoOther_AndStaysStoppedOnceStopped()
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");

        var go = Path.Combine(_root, "go");
        var waits = $$"""
            const fs = require('fs');
            exports.activate = async context => {
                say('waiting');
                while (!fs.existsSync({{System.Text.Json.JsonSerializer.Serialize(go)}})) await new Promise(r => setTimeout(r, 50));
                context.subscriptions.push({ dispose: () => say('disposed') });
                say('late');
            };
            exports.deactivate = () => say('stopped');
            """;
        // Installed but not started: nothing has happened yet for "*" to answer.
        await InstallCode("a", "1.0.0", waits);
        await InstallCode("b", "1.0.0", "const vscode = require('vscode'); exports.activate = () => { require('vscode').commands.registerCommand('b.go', () => {}); say('b'); };");

        var startup = _service.ActivateStaticContributionsAsync();
        await UntilSaid("waiting");
        await UntilSaid("b ");
        Assert.That(File.Exists(go), Is.False, "b started while a was waiting");
        await startup;

        // The new version runs although the old one is still waiting.
        await InstallCode("a", "2.0.0", "exports.activate = () => say('new');");
        await UntilSaid("new");
        File.WriteAllText(go, "");
        await UntilSaid("disposed");

        Assert.That(Said, Does.Contain("late stopped disposed"));
        Assert.That(_service.GetExtension("acme.a")!.Version, Is.EqualTo("2.0.0"));
        Assert.That(_service.GetExtension("acme.a")!.Status, Is.EqualTo(ExtensionStatus.Active));
    }

    /// <summary>With real Node: a disable that came while the extension was starting is not undone by the start.</summary>
    [Test, Category("Integration"), CancelAfter(120000)]
    public async Task DisabledWhileStarting_StaysDisabled()
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");

        await InstallCode("a", "1.0.0", """
            exports.activate = async () => { say('waiting'); await new Promise(r => setTimeout(r, 9000)); say('late'); };
            exports.deactivate = () => say('stopped');
            """);
        var startup = _service.ActivateStaticContributionsAsync();
        await UntilSaid("waiting");

        await _service.DisableAsync("acme.a");
        await UntilSaid("late stopped");
        await startup;

        Assert.That(_service.GetExtension("acme.a")!.Status, Is.EqualTo(ExtensionStatus.Disabled));
        Assert.That(_service.GetExtension("acme.a")!.IsActive, Is.False);
    }

    /// <summary>With real Node: neither a deactivate() that never ends nor one that keeps the host busy for ever hangs the
    /// IDE.</summary>
    [TestCase("exports.deactivate = () => new Promise(() => {});")]
    [TestCase("exports.deactivate = () => { while (true) { } };")]
    [Category("Integration"), CancelAfter(120000)]
    public async Task ADeactivateThatNeverEnds_DoesNotHoldUpTheUninstall(string deactivate)
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");

        await InstallCode("a", "1.0.0", "exports.activate = () => say('on');\n" + deactivate);
        await _service.ActivateStaticContributionsAsync();
        Assert.That(Said, Is.EqualTo("on "));

        Assert.That(await _service.UninstallAsync("acme.a").WaitAsync(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(Folders(), Is.Empty);
        await _service.StopExtensionHostAsync().WaitAsync(TimeSpan.FromSeconds(20));
    }

    /// <summary>With real Node: after an update it is the new version's code that runs.</summary>
    [Test, Category("Integration")]
    public async Task AnUpdatedExtension_RunsItsNewCode()
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");

        var answer = Path.Combine(_root, "answer.txt");
        string Code(string text) => $$"""
            const say = t => require('fs').appendFileSync({{System.Text.Json.JsonSerializer.Serialize(answer)}}, t + ' ');
            exports.activate = () => say('{{text}}');
            exports.deactivate = () => { say('stop'); throw new Error('deactivate failed'); };
            """;
        async Task InstallCode(string text)
        {
            var vsix = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".vsix");
            // The same version, so the same folder: Node would answer require() with the old file.
            File.WriteAllBytes(vsix, FakeRegistry.Vsix(
                FakeRegistry.Manifest("a", "1.0.0", "\"main\": \"./main.js\", \"activationEvents\": [\"*\"],"),
                ("main.js", Code(text))));
            var result = await _service.InstallFromFileAsync(vsix);
            Assert.That(result.Success, Is.True, result.Error);
        }

        await _service.ActivateStaticContributionsAsync();
        await InstallCode("one");
        await InstallCode("two");
        await _service.DisableAsync("acme.a");

        Assert.That(File.ReadAllText(answer), Is.EqualTo("one stop two stop "));
    }
}
