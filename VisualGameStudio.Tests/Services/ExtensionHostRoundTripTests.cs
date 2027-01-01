using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Tests.Services;

/// <summary>A real extension, in the real Node host, talking to the real <see cref="ExtensionHost"/>.</summary>
[TestFixture, Category("Integration")]
public class ExtensionHostRoundTripTests : RealExtensionHostFixture
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task ApplyEdit_ReachesTheIdeWhole_AndTheExtensionHearsTheTruth(bool applied)
    {
        using var host = new ExtensionHost(Mock.Of<IOutputService>(), HostScript());
        IReadOnlyList<ExtensionEditOperation>? got = null;
        host.ApplyEditRequested += (_, e) => { got = e.Operations; e.Completion.TrySetResult(applied); };

        var file = Path.Combine(_folder, "C# files", "100% a.txt");
        var made = Path.Combine(_folder, "made.txt");
        var answer = await RunExtension(host, $$"""
            const file = vscode.Uri.file({{System.Text.Json.JsonSerializer.Serialize(file)}});
            const made = vscode.Uri.file({{System.Text.Json.JsonSerializer.Serialize(made)}});
            const edit = new vscode.WorkspaceEdit();
            edit.replace(file, new vscode.Range(0, 1, 2, 3), 'new');
            edit.insert(file, new vscode.Position(4, 0), 'line\n');
            edit.createFile(made, { overwrite: true, contents: Buffer.from('hé') });
            edit.renameFile(made, vscode.Uri.file({{System.Text.Json.JsonSerializer.Serialize(made + "2")}}));
            answer(await vscode.workspace.applyEdit(edit));
            """);

        Assert.That(answer, Is.EqualTo(applied ? "true" : "false"));
        Assert.That(got!.Select(o => o.Kind), Is.EqualTo(new[]
            { ExtensionEditKind.Text, ExtensionEditKind.Create, ExtensionEditKind.Rename }));
        Assert.That(got![0].Path, Is.EqualTo(file).IgnoreCase, "a space, '#' and '%' in a path survive");
        Assert.That(got[0].Edits.Select(e => (e.StartLine, e.StartColumn, e.EndLine, e.EndColumn, e.NewText)),
            Is.EqualTo(new[] { (1, 2, 3, 4, "new"), (5, 1, 5, 1, "line\n") }));
        Assert.That(Encoding.UTF8.GetString(got[1].Contents), Is.EqualTo("hé"));
        Assert.That(got[1].Overwrite, Is.True);
        Assert.That(got[2].NewPath, Is.EqualTo(made + "2").IgnoreCase);
    }

    [Test]
    public async Task ApplyEdit_ThatNobodyHandles_IsNotReportedAsDone()
    {
        using var service = new ExtensionHost(Mock.Of<IOutputService>(), HostScript());
        service.ApplyEditRequested += (_, _) => throw new InvalidOperationException("no");

        var answer = await RunExtension(service, """
            const edit = new vscode.WorkspaceEdit();
            edit.insert(vscode.Uri.file('/x.txt'), new vscode.Position(0, 0), 'x');
            answer(await vscode.workspace.applyEdit(edit));
            """);

        Assert.That(answer, Is.Not.EqualTo("true"));
    }
}
