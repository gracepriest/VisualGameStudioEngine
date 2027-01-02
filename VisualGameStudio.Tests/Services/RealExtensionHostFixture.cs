using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Tests.Services;

/// <summary>Runs a real extension in the real Node host.</summary>
public abstract class RealExtensionHostFixture
{
    protected string _folder = null!;

    protected string ExtensionFolder => Path.Combine(_folder, "ext");

    private string AnswerFile => Path.Combine(_folder, "answer.txt");

    [SetUp]
    public void CreateFolder()
    {
        if (BasicLang.Runtime.NodeLocator.Find() == null) Assert.Ignore("Node.js is not installed.");
        _folder = Path.Combine(Path.GetTempPath(), "vgs-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void DeleteFolder()
    {
        if (_folder == null) return;
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { /* in %TEMP% */ }
    }

    protected static string HostScript()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var script = Path.Combine(dir.FullName, "VisualGameStudio.ProjectSystem", "Services", "ExtensionHost", "main.js");
            if (File.Exists(script)) return script;
        }
        Assert.Ignore("The extension host's JavaScript was not found.");
        return "";
    }

    protected static string Js(object value) => JsonSerializer.Serialize(value);

    /// <summary>
    /// Activates an extension whose <c>activate</c> is <paramref name="body"/>; returns what it passed to <c>answer</c>.
    /// </summary>
    protected async Task<string> RunExtension(ExtensionHost host, string body, string contributes = "{}")
    {
        Directory.CreateDirectory(ExtensionFolder);
        File.WriteAllText(Path.Combine(ExtensionFolder, "package.json"), $$"""
            { "name": "probe", "publisher": "acme", "version": "1.0.0", "main": "./main.js",
              "engines": { "vscode": "^1.75.0" }, "contributes": {{contributes}} }
            """);
        File.WriteAllText(Path.Combine(ExtensionFolder, "main.js"), $$"""
            const vscode = require('vscode');
            const answer = v => {
                require('fs').writeFileSync({{Js(AnswerFile + ".part")}}, String(v));
                require('fs').renameSync({{Js(AnswerFile + ".part")}}, {{Js(AnswerFile)}});
            };
            exports.activate = async context => {
                try { {{body}} } catch (e) { answer('threw: ' + e.stack); }
            };
            """);

        await host.StartAsync();
        Assert.That(host.IsRunning, Is.True);
        Assert.That(await host.ActivateExtensionAsync("acme.probe", ExtensionFolder, "./main.js"), Is.True);
        return await NextAnswer();
    }

    /// <summary>Waits for the next call to <c>answer</c>.</summary>
    protected async Task<string> NextAnswer()
    {
        for (var i = 0; i < 100 && !File.Exists(AnswerFile); i++) await Task.Delay(50);
        if (!File.Exists(AnswerFile)) return "no answer";
        var text = File.ReadAllText(AnswerFile);
        File.Delete(AnswerFile);
        return text;
    }
}
