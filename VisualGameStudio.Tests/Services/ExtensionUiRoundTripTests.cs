using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Tests.Services;

/// <summary>What a real extension gets when it asks for the IDE's windows, and what the IDE is asked for.</summary>
[TestFixture, Category("Integration")]
public class ExtensionUiRoundTripTests : RealExtensionHostFixture
{
    private readonly Mock<IExtensionUi> _ui = new();
    private ExtensionHost _host = null!;

    [SetUp]
    public void CreateHost()
    {
        _ui.Reset();
        _host = new ExtensionHost(Mock.Of<IOutputService>(), HostScript()) { Ui = _ui.Object };
    }

    [TearDown]
    public void DisposeHost() => _host?.Dispose();

    private static async Task Until(Func<bool> done, string what)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
        Assert.That(done(), Is.True, what);
    }

    #region Questions

    [Test]
    public async Task QuickPick_GivesTheExtensionItsOwnItemsBack()
    {
        ExtensionPick? asked = null;
        _ui.Setup(u => u.PickAsync(It.IsAny<ExtensionPick>(), It.IsAny<CancellationToken>()))
            .Callback<ExtensionPick, CancellationToken>((p, _) => asked = p)
            .ReturnsAsync(() => asked!.CanPickMany ? new[] { 0, 2 } : new[] { 2 });

        var answer = await RunExtension(_host, """
            const items = Promise.resolve([{ label: 'a', run: () => 1 }, { label: 's', kind: -1 }, { label: 'b', detail: 'd', run: () => 7 }]);
            const one = await vscode.window.showQuickPick(items, { placeHolder: 'Which?' });
            const many = await vscode.window.showQuickPick(items, { canPickMany: true });
            const text = await vscode.window.showQuickPick(['x', 'y', 'z']);
            answer([one.run(), many.map(i => i.label), text].join());
            """);

        Assert.That(answer, Is.EqualTo("7,a,b,z"));
        Assert.That(asked!.Items.Select(i => i.Label), Is.EqualTo(new[] { "x", "y", "z" }));
    }

    [Test]
    public async Task QuestionsTheUserCloses_AnswerUndefined()
    {
        var answer = await RunExtension(_host, """
            const w = vscode.window;
            answer(JSON.stringify([await w.showQuickPick(['x']), await w.showInputBox(), await w.showOpenDialog(), await w.showSaveDialog()]
                .map(v => v === undefined)));
            """);

        Assert.That(answer, Is.EqualTo("[true,true,true,true]"));
    }

    [Test]
    public async Task InputBox_ChecksTheTextWithTheExtension()
    {
        var problems = new List<string?>();
        _ui.Setup(u => u.AskTextAsync(
                It.Is<ExtensionInput>(i => i.Prompt == "Name" && i.Password), It.IsAny<Func<string, Task<string?>>>(), It.IsAny<CancellationToken>()))
            .Returns<ExtensionInput, Func<string, Task<string?>>, CancellationToken>(async (_, validate, _) =>
            {
                problems.Add(await validate(""));
                problems.Add(await validate("ok"));
                return "ok";
            });

        var answer = await RunExtension(_host, """
            answer(await vscode.window.showInputBox({
                prompt: 'Name', password: true, validateInput: async v => v ? undefined : { message: 'Empty', severity: 3 } }));
            """);

        Assert.That(answer, Is.EqualTo("ok"));
        Assert.That(problems, Is.EqualTo(new[] { "Empty", null }));
    }

    [Test]
    public async Task AQuestionTheExtensionTakesBack_IsClosed()
    {
        _ui.Setup(u => u.PickAsync(It.IsAny<ExtensionPick>(), It.IsAny<CancellationToken>()))
            .Returns<ExtensionPick, CancellationToken>(async (_, withdrawn) =>
            {
                try { await Task.Delay(Timeout.Infinite, withdrawn); } catch (OperationCanceledException) { }
                return null;
            });

        var answer = await RunExtension(_host, """
            const source = new vscode.CancellationTokenSource();
            setTimeout(() => source.cancel(), 50);
            answer(String(await vscode.window.showQuickPick(['x'], {}, source.token)));
            """);

        Assert.That(answer, Is.EqualTo("undefined"));
    }

    [Test]
    public async Task FileDialogs_AnswerWithUris()
    {
        var file = Path.Combine(_folder, "a b#.txt");
        ExtensionFileDialog? asked = null;
        _ui.Setup(u => u.ChooseFilesAsync(It.IsAny<ExtensionFileDialog>()))
            .Callback<ExtensionFileDialog>(d => asked = d).ReturnsAsync(new[] { file });
        _ui.Setup(u => u.ChooseSaveFileAsync(It.IsAny<ExtensionFileDialog>())).ReturnsAsync(file);

        var answer = await RunExtension(_host, $$"""
            const open = await vscode.window.showOpenDialog({
                canSelectFolders: true, canSelectMany: true, filters: { Text: ['txt'] }, defaultUri: vscode.Uri.file({{Js(_folder)}}) });
            const save = await vscode.window.showSaveDialog({});
            answer(open[0].fsPath + '|' + save.fsPath);
            """);

        Assert.That(answer, Is.EqualTo($"{file}|{file}").IgnoreCase);
        Assert.Multiple(() =>
        {
            Assert.That(asked!.Folders && asked.Many, Is.True);
            Assert.That(asked!.DefaultPath, Is.EqualTo(_folder).IgnoreCase);
            Assert.That(asked.Filters.Single().Extensions, Is.EqualTo(new[] { "txt" }));
        });
    }

    #endregion

    #region Editor, settings and commands

    [Test]
    public async Task ShowTextDocument_GivesAnEditorThatCanEdit()
    {
        var file = Path.Combine(_folder, "a.txt");
        File.WriteAllText(file, "one\ntwo");
        ExtensionDocumentOptions? options = null;
        _ui.Setup(u => u.ShowDocumentAsync(It.IsAny<string>(), It.IsAny<ExtensionDocumentOptions>()))
            .Callback<string, ExtensionDocumentOptions>((_, o) => options = o).ReturnsAsync(true);
        ExtensionEditOperation? edit = null;
        _host.ApplyEditRequested += (_, e) => { edit = e.Operations.Single(); e.Completion.TrySetResult(true); };

        var answer = await RunExtension(_host, $$"""
            const editor = await vscode.window.showTextDocument(vscode.Uri.file({{Js(file)}}), { selection: new vscode.Range(1, 0, 1, 2) });
            const done = await editor.edit(b => b.replace(editor.selection, 'x'));
            answer([done, editor.document.lineCount, editor.selection.active.line].join());
            """);

        Assert.That(answer, Is.EqualTo("true,2,1"));
        Assert.That(options!.Selection, Is.EqualTo(new ExtensionSelection { AnchorLine = 1, ActiveLine = 1, ActiveCharacter = 2 }));
        Assert.That((edit!.Edits[0].StartLine, edit.Edits[0].EndColumn, edit.Edits[0].NewText), Is.EqualTo((2, 3, "x")));
    }

    [Test]
    public async Task TheEditorInFront_ReachesExtensions_WithItsSelection()
    {
        _host.ApplyEditRequested += (_, e) => e.Completion.TrySetResult(true);
        await RunExtension(_host, """
            vscode.window.onDidChangeActiveTextEditor(e => answer(e ? e.document.getText(e.selection) : 'none'));
            vscode.window.onDidChangeTextEditorSelection(e => answer('moved to ' + e.textEditor.document.getText(e.selections[0])));
            vscode.commands.registerTextEditorCommand('probe.edit', (editor, edit) => answer('edit ' + typeof edit.insert));
            answer(String(vscode.window.activeTextEditor));
            """);
        var file = Path.Combine(_folder, "front.txt");
        var uri = ExtensionHost.ToDocumentUri(file);
        object Selected(int from, int to) =>
            new { anchor = new { line = 0, character = from }, active = new { line = 0, character = to } };

        await _host.NotifyDocumentOpenedAsync(file, "plaintext", 1, "abcdef");
        await _host.NotifyAsync("activeEditor/didChange", new { uri, selection = Selected(1, 3) });
        Assert.That(await NextAnswer(), Is.EqualTo("bc"));

        await _host.NotifyAsync("activeEditor/didChangeSelection", new { uri, selection = Selected(3, 5) });
        Assert.That(await NextAnswer(), Is.EqualTo("moved to de"));

        await _host.ExecuteCommandAsync("probe.edit");
        Assert.That(await NextAnswer(), Is.EqualTo("edit function"));

        await _host.NotifyAsync("activeEditor/didChange", new { uri = (string?)null, selection = (object?)null });
        Assert.That(await NextAnswer(), Is.EqualTo("none"));
    }

    [Test]
    public async Task Settings_AreReadOverTheExtensionsOwnDefaults_AndReadBackAfterAnUpdate()
    {
        var settings = new Dictionary<string, object?> { ["probe.size"] = 4, ["files.exclude"] = new Dictionary<string, bool> { ["a.b"] = true } };
        await _host.SetSettingsAsync(settings);
        (string Key, string? Value, bool Workspace)? update = null;
        _ui.Setup(u => u.UpdateSettingAsync(It.IsAny<string>(), It.IsAny<JsonElement?>(), It.IsAny<bool>()))
            .Returns<string, JsonElement?, bool>((key, value, workspace) =>
            {
                update = (key, value?.GetRawText(), workspace);
                settings[key] = value;
                return Task.CompletedTask;
            });

        var answer = await RunExtension(_host, """
            const c = vscode.workspace.getConfiguration('probe');
            const first = [c.get('size'), c.size, c.get('color'), c.get('on'), c.get('none', 'd'), c.inspect('color').defaultValue,
                JSON.stringify(vscode.workspace.getConfiguration('files').get('exclude'))];
            let affected = '';
            vscode.workspace.onDidChangeConfiguration(e => affected = [e.affectsConfiguration('probe'), e.affectsConfiguration('other')].join());
            await c.update('color', { r: 1 }, vscode.ConfigurationTarget.Global);
            answer([...first, vscode.workspace.getConfiguration('probe').get('color').r, affected].join(' '));
            """, """
            { "configuration": [{ "properties": { "probe.size": { "default": 1 }, "probe.color": { "default": "red" }, "probe.on": { "type": "boolean" } } }] }
            """);

        Assert.That(answer, Is.EqualTo("4 4 red false d red {\"a.b\":true} 1 true,false"));
        Assert.That(update, Is.EqualTo(("probe.color", "{\"r\":1}", false)));
    }

    [Test]
    public async Task ClipboardLanguagesAndLinks()
    {
        _ui.Setup(u => u.ReadClipboardAsync()).ReturnsAsync("copied");
        _ui.Setup(u => u.GetLanguagesAsync()).ReturnsAsync(new[] { "basiclang", "json" });
        _ui.Setup(u => u.OpenExternalAsync("https://example.com/")).ReturnsAsync(true);
        _ui.Setup(u => u.SetLanguageAsync(It.IsAny<string>(), "json")).ReturnsAsync(true);

        var answer = await RunExtension(_host, """
            await vscode.env.clipboard.writeText('mine');
            const doc = await vscode.workspace.openTextDocument({ content: '{}' });
            const changed = await vscode.languages.setTextDocumentLanguage(doc, 'json');
            const refused = await vscode.languages.setTextDocumentLanguage(doc, 'nope').catch(e => 'refused');
            answer([await vscode.env.clipboard.readText(), (await vscode.languages.getLanguages()).length,
                await vscode.env.openExternal(vscode.Uri.parse('https://example.com/')), changed === doc, doc.languageId, refused].join());
            """);

        Assert.That(answer, Is.EqualTo("copied,2,true,true,json,refused"));
        _ui.Verify(u => u.WriteClipboardAsync("mine"));
    }

    [Test]
    public async Task Commands_RunHereFirst_ThenInTheIde()
    {
        string? arguments = null;
        _ui.Setup(u => u.ExecuteCommandAsync("ide.command", It.IsAny<JsonElement>()))
            .Returns<string, JsonElement>((_, a) => { arguments = a.GetRawText(); return Task.CompletedTask; });
        _ui.Setup(u => u.ExecuteCommandAsync("nobody.has", It.IsAny<JsonElement>()))
            .ThrowsAsync(new InvalidOperationException("command 'nobody.has' not found"));
        _ui.Setup(u => u.GetCommandsAsync()).ReturnsAsync(new[] { "ide.command", "_hidden" });

        var answer = await RunExtension(_host, """
            const c = vscode.commands;
            c.registerCommand('own.command', (a, b) => a + b);
            await c.executeCommand('setContext', 'x', true);
            await c.executeCommand('ide.command', 1, null);
            const failed = await c.executeCommand('nobody.has').catch(e => e.message.includes('not found'));
            const all = await c.getCommands(true);
            answer([await c.executeCommand('own.command', 2, 3), failed, all.includes('own.command'), all.includes('ide.command'), all.includes('_hidden')].join());
            """);

        Assert.That(answer, Is.EqualTo("5,true,true,true,false"));
        Assert.That(arguments, Is.EqualTo("[1,null]"));
    }

    [Test]
    public async Task SecretsAndState_AreKept_ForTheNextStart()
    {
        _host.StorageFolder = Path.Combine(_folder, "storage");
        var file = Path.Combine(_folder, "storage", "secrets.json");
        _host.Secrets = new ExtensionSecretStore(file);
        const string body = """
            const before = [await context.secrets.get('token'), context.globalState.get('count', 0)];
            await context.secrets.store('token', 'hunter2');
            await context.globalState.update('count', before[1] + 1);
            answer(before.join());
            """;

        Assert.That(await RunExtension(_host, body), Is.EqualTo(",0"));
        _host.Dispose();
        _host = new ExtensionHost(Mock.Of<IOutputService>(), HostScript())
        {
            StorageFolder = Path.Combine(_folder, "storage"), Secrets = new ExtensionSecretStore(file)
        };

        Assert.That(await RunExtension(_host, body), Is.EqualTo(OperatingSystem.IsWindows() ? "hunter2,1" : ",1"));
        if (OperatingSystem.IsWindows()) Assert.That(File.ReadAllText(file), Does.Not.Contain("hunter2"));
    }

    #endregion

    #region Running things

    [Test]
    public async Task ATask_Starts_AndTheExtensionHearsHowItEnded()
    {
        ExtensionTask? run = null;
        _ui.Setup(u => u.RunTaskAsync(It.IsAny<ExtensionTask>(), It.IsAny<CancellationToken>()))
            .Callback<ExtensionTask, CancellationToken>((t, _) => run = t).ReturnsAsync(3);

        var answer = await RunExtension(_host, """
            const task = new vscode.Task({ type: 'shell' }, 1, 'build', 'probe', new vscode.ShellExecution('make', ['all'], { cwd: 'x', env: { A: '1' } }));
            vscode.tasks.onDidEndTaskProcess(e => answer([e.execution.task === task, e.exitCode, vscode.tasks.taskExecutions.length].join()));
            await vscode.tasks.executeTask(task);
            """);

        Assert.That(answer, Is.EqualTo("true,3,0"));
        Assert.That((run!.Command, run.IsShell, run.Args.Single(), run.Cwd, run.Env!["A"]), Is.EqualTo(("make", true, "all", "x", "1")));
    }

    [Test]
    public async Task Debugging_StartsByNameOrByConfiguration()
    {
        var asked = new List<string>();
        _ui.Setup(u => u.StartDebuggingAsync(It.IsAny<string?>(), It.IsAny<JsonElement?>(), It.IsAny<bool>()))
            .Returns<string?, JsonElement?, bool>((name, configuration, noDebug) =>
            {
                asked.Add($"{name} {configuration?.GetRawText()} {noDebug}");
                return Task.FromResult(true);
            });

        var answer = await RunExtension(_host, """
            await vscode.debug.startDebugging(undefined, 'Main', { noDebug: true });
            const ok = await vscode.debug.startDebugging(undefined, { type: 'basiclang', name: 'Mine', request: 'launch' });
            await vscode.debug.stopDebugging();
            answer(ok);
            """);

        Assert.That(answer, Is.EqualTo("true"));
        Assert.That(asked, Is.EqualTo(new[]
            { "Main  True", """Mine {"type":"basiclang","name":"Mine","request":"launch"} False""" }));
        _ui.Verify(u => u.StopDebuggingAsync());
    }

    #endregion

    #region Trees and status bar

    [Test]
    public async Task ATree_ServesItsRows_KeepsTheirHandles_AndRunsTheirCommands()
    {
        string[]? path = null;
        _ui.Setup(u => u.RevealTreeItemAsync("v", It.IsAny<IReadOnlyList<string>>(), true, false, false))
            .Callback<string, IReadOnlyList<string>, bool, bool, bool>((_, p, _, _, _) => path = p.ToArray())
            .Returns(Task.CompletedTask);

        var answer = await RunExtension(_host, """
            const child = { name: 'child' }, parent = { name: 'parent', children: [child] };
            const changed = new vscode.EventEmitter();
            vscode.commands.registerCommand('probe.open', (...a) => answer('opened ' + (a[0] === child)));
            const view = vscode.window.createTreeView('v', { treeDataProvider: {
                onDidChangeTreeData: changed.event,
                getChildren: e => e ? e.children : [parent, { name: 'parent' }],
                getParent: e => e === child ? parent : undefined,
                getTreeItem: e => {
                    const item = new vscode.TreeItem(e.name, e.children ? 1 : 0);
                    item.tooltip = new vscode.MarkdownString('**tip**');
                    item.iconPath = new vscode.ThemeIcon('folder');
                    if (e === child) item.command = { command: 'probe.open', title: '', arguments: [child] };
                    return item;
                },
            } });
            view.onDidChangeSelection(e => answer('selected ' + (e.selection[0] === parent)));
            await view.reveal(child);
            changed.fire(parent);
            view.title = 'New';
            answer('ready');
            """, """{ "views": { "explorer": [{ "id": "v", "name": "Things" }] } }""");
        Assert.That(answer, Is.EqualTo("ready"));

        var rows = (await _host.RequestTreeChildrenAsync("v", null))!.Value.EnumerateArray().ToList();
        var handle = rows[0].GetProperty("id").GetString()!;
        var children = (await _host.RequestTreeChildrenAsync("v", handle))!.Value.EnumerateArray().ToList();
        var childHandle = children.Single().GetProperty("id").GetString()!;

        Assert.Multiple(() =>
        {
            Assert.That(rows.Select(r => r.GetProperty("id").GetString()).Distinct().Count(), Is.EqualTo(2), "two rows with one name");
            Assert.That(rows[0].GetProperty("tooltip").GetString(), Is.EqualTo("**tip**"));
            Assert.That(rows[0].GetProperty("themeIcon").GetString(), Is.EqualTo("folder"));
            Assert.That(path, Is.EqualTo(new[] { handle, childHandle }));
        });
        _ui.Verify(u => u.CreateTreeView("v", "acme.probe", "Things"));
        await Until(() => _ui.Invocations.Any(i => i.Method.Name == nameof(IExtensionUi.UpdateTreeView)), "the new title arrives");
        _ui.Verify(u => u.RefreshTreeView("v", handle));
        _ui.Verify(u => u.UpdateTreeView("v", "New", "", ""));

        await _host.NotifyAsync("treeView/didChange", new { viewId = "v", kind = "select", element = handle, visible = true });
        Assert.That(await NextAnswer(), Is.EqualTo("selected true"));
        await _host.NotifyAsync("treeView/run", new { viewId = "v", element = childHandle });
        Assert.That(await NextAnswer(), Is.EqualTo("opened true"));
    }

    [Test]
    public async Task AStatusBarItem_WithATooltipAndACommandThatAreObjects_StillArrives()
    {
        await RunExtension(_host, """
            vscode.commands.registerCommand('probe.click', a => answer('clicked ' + a));
            const item = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Right, 10);
            item.text = '$(sync) 3';
            item.tooltip = new vscode.MarkdownString('tip');
            item.backgroundColor = new vscode.ThemeColor('statusBarItem.errorBackground');
            item.command = { command: 'probe.click', title: 't', arguments: [5] };
            item.show();
            answer('');
            """);

        ExtensionStatusBarItem? item = null;
        await Until(() =>
        {
            var call = _ui.Invocations.LastOrDefault(i => i.Method.Name == nameof(IExtensionUi.UpdateStatusBarItem));
            item = (ExtensionStatusBarItem?)call?.Arguments[0];
            return item != null;
        }, "the item arrives");
        Assert.That(item, Is.EqualTo(new ExtensionStatusBarItem
            { Id = item!.Id, Text = "$(sync) 3", Tooltip = "tip", HasCommand = true, OnRight = true, Priority = 10 }));

        await _host.NotifyAsync("statusBar/run", new { id = item.Id });
        Assert.That(await NextAnswer(), Is.EqualTo("clicked 5"));
    }

    #endregion

    #region Web pages

    [Test]
    public async Task AWebPage_IsServedWithItsFiles_AndTalksBothWays()
    {
        Directory.CreateDirectory(ExtensionFolder);
        File.WriteAllText(Path.Combine(ExtensionFolder, "a b.js"), "run();");
        File.WriteAllText(Path.Combine(_folder, "secret.txt"), "no");
        string id = "", address = "";
        var calls = new List<string>();
        _ui.Setup(u => u.CreateWebView(It.IsAny<string>(), "acme.probe", "probe.page", "Page", false))
            .Callback<string, string, string, string, bool>((i, _, _, _, _) => { id = i; calls.Add("create"); });
        _ui.Setup(u => u.SetWebViewPage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback<string, string, string>((_, _, a) => { address = a; calls.Add("page"); });
        _ui.Setup(u => u.PostToWebViewAsync(It.IsAny<string>(), """{"hello":1}""")).ReturnsAsync(true);

        var files = (await RunExtension(_host, $$"""
            const panel = vscode.window.createWebviewPanel('probe.page', 'Page', 1, { enableScripts: true, enableCommandUris: ['probe.link'] });
            const own = panel.webview.asWebviewUri(vscode.Uri.joinPath(context.extensionUri, 'a b.js'));
            const other = panel.webview.asWebviewUri(vscode.Uri.file({{Js(Path.Combine(_folder, "secret.txt"))}}));
            panel.webview.html = `<html><head><meta http-equiv="Content-Security-Policy" content="script-src ${panel.webview.cspSource}"></head><body>hi</body></html>`;
            panel.webview.onDidReceiveMessage(m => answer('got ' + m.n));
            panel.onDidDispose(() => answer('closed'));
            vscode.commands.registerCommand('probe.link', a => answer('link ' + a));
            await panel.webview.postMessage({ hello: 1 });
            answer(own + '\n' + other + '\n' + panel.webview.cspSource);
            """)).Split('\n');
        Assert.That(files, Has.Length.EqualTo(3), files[0]);

        using var http = new HttpClient();
        var page = await http.GetStringAsync(address);
        Assert.Multiple(async () =>
        {
            Assert.That(calls, Is.EqualTo(new[] { "create", "page" }));
            Assert.That(page.IndexOf("acquireVsCodeApi", StringComparison.Ordinal),
                Is.InRange(0, page.IndexOf("Content-Security-Policy", StringComparison.Ordinal)), "before the policy that would block it");
            Assert.That(address, Does.StartWith(files[2] + "/"), "the page's own origin is its content source");
            Assert.That(await http.GetStringAsync(files[0]), Is.EqualTo("run();"));
            Assert.That((await http.GetAsync(files[1])).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "outside the allowed folders");
            Assert.That((await http.GetAsync(files[2] + "/0000/page")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
        var renamed = new HttpRequestMessage(HttpMethod.Get, address) { Headers = { Host = "evil.example" } };
        Assert.That((await http.SendAsync(renamed)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        Task Page(object envelope) =>
            _host.NotifyAsync("webview/didReceiveMessage", new { webviewId = id, body = JsonSerializer.Serialize(envelope) });
        await Page(new { kind = "message", message = new { n = 4 } });
        Assert.That(await NextAnswer(), Is.EqualTo("got 4"));
        await Page(new { kind = "command", href = "command:probe.link?%5B9%5D" });
        Assert.That(await NextAnswer(), Is.EqualTo("link 9"));
        await Page(new { kind = "state", state = new { open = "</script>" } });
        await Until(() => http.GetStringAsync(address).Result.Contains("""var state = {"open":"\u003c/script>"}"""), "the state is in the next page");

        await _host.NotifyAsync("webview/didClose", new { webviewId = id });
        Assert.That(await NextAnswer(), Is.EqualTo("closed"));
        Assert.That((await http.GetAsync(address)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    #endregion

    [Test]
    public async Task AnExtensionThatIsStopped_TakesEverythingItShowedWithIt()
    {
        await RunExtension(_host, """
            vscode.window.createWebviewPanel('p', 'Page', 1, {}).webview.html = 'x';
            vscode.window.registerTreeDataProvider('v', { getChildren: () => [], getTreeItem: e => e });
            const item = vscode.window.createStatusBarItem('probe.item', vscode.StatusBarAlignment.Left, Number.MIN_SAFE_INTEGER);
            item.text = 'x';
            item.show();
            vscode.window.createStatusBarItem('probe.last', vscode.StatusBarAlignment.Left, -Infinity).show();
            answer('');
            """);
        bool Called(string method) => _ui.Invocations.Any(i => i.Method.Name == method);
        await Until(() => _ui.Invocations.Count(i => i.Method.Name == nameof(IExtensionUi.UpdateStatusBarItem)) >= 2,
            "items with the lowest priorities arrive");

        Assert.That(await _host.DeactivateExtensionAsync("acme.probe"), Is.True);
        await Until(() => Called(nameof(IExtensionUi.CloseWebView)) && Called(nameof(IExtensionUi.CloseTreeView)) &&
                          _ui.Invocations.Count(i => i.Method.Name == nameof(IExtensionUi.RemoveStatusBarItem)) >= 2, "all of it goes");
    }

    [Test]
    public async Task AnErrorNobodyCatches_DoesNotStopTheHost()
    {
        await RunExtension(_host, """
            vscode.commands.registerCommand('probe.alive', () => answer('alive'));
            Promise.reject(new Error('lost'));
            setTimeout(() => { throw new Error('late'); }, 1);
            answer('');
            """);
        await Task.Delay(300);

        Assert.That(_host.IsRunning, Is.True);
        await _host.ExecuteCommandAsync("probe.alive");
        Assert.That(await NextAnswer(), Is.EqualTo("alive"));
    }

    [Test]
    public async Task WhenTheHostEnds_ItsTasksAndQuestionsEndToo()
    {
        CancellationToken task = default, question = default;
        _ui.Setup(u => u.RunTaskAsync(It.IsAny<ExtensionTask>(), It.IsAny<CancellationToken>()))
            .Returns<ExtensionTask, CancellationToken>(async (_, stop) => { task = stop; await Task.Delay(Timeout.Infinite, stop); return 0; });
        _ui.Setup(u => u.PickAsync(It.IsAny<ExtensionPick>(), It.IsAny<CancellationToken>()))
            .Returns<ExtensionPick, CancellationToken>(async (_, stop) =>
            {
                question = stop;
                await Task.Delay(Timeout.Infinite, stop);
                return null;
            });
        await RunExtension(_host, """
            await vscode.tasks.executeTask(new vscode.Task({ type: 'shell' }, 1, 'watch', 'probe', new vscode.ShellExecution('x')));
            vscode.window.showQuickPick(['x']);
            answer('');
            """);
        await Until(() => task.CanBeCanceled && question.CanBeCanceled, "both are running");

        _host.Dispose();
        Assert.That(task.IsCancellationRequested && question.IsCancellationRequested, Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TheArgumentsOfATask_ReachTheProgramAsTheyAre(bool shell)
    {
        var script = Path.Combine(_folder, "show args.js");
        var seen = Path.Combine(_folder, "seen.json");
        File.WriteAllText(script, $"require('fs').writeFileSync({Js(seen)}, JSON.stringify(process.argv.slice(2)));");
        var arguments = new[] { "plain", "two words", @"C:\R&D\x", @"C:\My Dir\", "say \"a & b\" now", "", "a|b>c", "it's", "--x=1,2" };

        var exit = await new TaskRunnerService(Mock.Of<IOutputService>()).RunTaskAsync(new VisualGameStudio.Core.Models.TaskDefinition
        {
            Label = "args",
            Type = shell ? "shell" : "process",
            Command = shell ? TaskRunnerService.QuoteArgument(BasicLang.Runtime.NodeLocator.Find()!, true) : BasicLang.Runtime.NodeLocator.Find()!,
            Args = arguments.Prepend(script).Select(a => TaskRunnerService.QuoteArgument(a, shell)).ToArray()
        }, _folder);

        Assert.That(exit, Is.EqualTo(0));
        Assert.That(JsonSerializer.Deserialize<string[]>(File.ReadAllText(seen)), Is.EqualTo(arguments));
    }

    [Test]
    public async Task WithoutAWindow_ARequestIsRefused_NotLeftHanging()
    {
        _host.Ui = null;
        Assert.That(await RunExtension(_host, "await vscode.window.showQuickPick(['x']); answer('answered');"), Does.StartWith("threw:"));
    }
}
