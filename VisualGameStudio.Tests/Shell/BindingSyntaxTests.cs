using System.Text.RegularExpressions;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The Shell's bindings are resolved when they run, and a run-time binding cannot read a cast. Such a binding compiles and
/// then throws out of the layout pass, which ended the whole IDE at start-up.
/// </summary>
[TestFixture]
public class BindingSyntaxTests
{
    [Test]
    public void NoBinding_HasACastInIt()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "VisualGameStudio.Shell"))) root = root.Parent;
        if (root == null) Assert.Ignore("the Shell's source is not beside the tests");

        var shell = Path.Combine(root!.FullName, "VisualGameStudio.Shell");
        var views = Directory.GetFiles(shell, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(shell, f), @"^(obj|bin)[\\/]")).ToList();
        Assert.That(views, Is.Not.Empty);

        var casts = views.Where(f => Regex.IsMatch(File.ReadAllText(f), @"\{Binding[^}]*\(\(\w+:")).Select(Path.GetFileName);
        Assert.That(casts, Is.Empty, "write $parent[Window].DataContext.Name instead");
    }
}
