using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.Services;

namespace VisualGameStudio.Tests.Services;

/// <summary>
/// Which window File ▸ New Project, New Solution and Add New Project open. Workbench 6 has its own dialog; Modern keeps
/// the wizard. The commands live in a view model too large to host here, so their routing is read from the source,
/// the way <see cref="NewProjectWizardSwapGuardTests"/> reads the wizard's.
/// </summary>
[TestFixture]
public class NewProjectRoutingTests
{
    [Test]
    public void EveryStyleButModern_HasItsOwnDialog()
    {
        Assert.Multiple(() =>
        {
            Assert.That(NewProjectFlow.HasOwnDialog(IdeStyle.Workbench6));
            Assert.That(NewProjectFlow.HasOwnDialog(IdeStyle.VisualBasic6));
            Assert.That(NewProjectFlow.HasOwnDialog(IdeStyle.Classic));
            Assert.That(NewProjectFlow.HasOwnDialog(IdeStyle.Modern), Is.False);
        });
    }

    [TestCase("MainWindowViewModel.cs", "NewProjectAsync", "OwnSolution")]
    [TestCase("MainWindowViewModel.Commands.cs", "NewSolutionAsync", "NewSolution")]
    [TestCase("MainWindowViewModel.Commands.cs", "AddNewProjectToSolutionAsync", "OpenSolution")]
    public void EachMenuCommand_OpensTheDialog_WhereItsMenuItemSays(string file, string method, string destination)
    {
        var body = MethodBody(file, method);
        var route = body.IndexOf("NewProjectFlow.HasOwnDialog(StyleManager.Current)", StringComparison.Ordinal);
        var wizard = body.IndexOf("new ViewModels.Dialogs.NewProjectWizardViewModel", StringComparison.Ordinal);
        Assert.Multiple(() =>
        {
            Assert.That(route, Is.GreaterThanOrEqualTo(0), $"{method} never asks the style");
            Assert.That(route, Is.LessThan(wizard), $"{method} must ask before it builds the wizard");
            Assert.That(body, Does.Contain($"RunNewProjectDialogAsync(ViewModels.Dialogs.NewProjectDestination.{destination})"));
        });
    }

    /// <summary>Add New Project used to save the solution before opening the wizard. With the dialog, the save waits until
    /// the user has chosen to add to it, so it must come AFTER the route.</summary>
    [Test]
    public void AddNewProject_DoesNotSaveTheSolution_BeforeTheDialogOpens()
    {
        var body = MethodBody("MainWindowViewModel.Commands.cs", "AddNewProjectToSolutionAsync");
        Assert.That(body.IndexOf("RunNewProjectDialogAsync", StringComparison.Ordinal),
            Is.LessThan(body.IndexOf("_solutionService.SaveSolutionAsync()", StringComparison.Ordinal)));
    }

    /// <summary>"Show the New Project dialog at startup" needs a caller in a shipping build: the main window, once open.</summary>
    [Test]
    public void TheMainWindow_AsksForTheStartupDialog_OnceItIsOpen()
    {
        var path = FindRepoFile("VisualGameStudio.Shell", "Views", "MainWindow.axaml.cs")
                   ?? throw new IgnoreException("MainWindow.axaml.cs not found from the test base directory");
        var src = File.ReadAllText(path);
        var opened = src.IndexOf("Opened +=", StringComparison.Ordinal);
        Assert.That(opened, Is.GreaterThanOrEqualTo(0), "no Opened handler");
        Assert.That(src.IndexOf("ShowStartupNewProjectAsync()", opened, StringComparison.Ordinal), Is.GreaterThan(opened));
    }

    private static string MethodBody(string file, string method)
    {
        var path = FindRepoFile("VisualGameStudio.Shell", "ViewModels", file)
                   ?? throw new IgnoreException($"{file} not found from the test base directory");
        var src = File.ReadAllText(path);
        var start = src.IndexOf($"private async Task {method}()", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"{method} not found in {file}");
        var end = src.IndexOf("[RelayCommand]", start, StringComparison.Ordinal);
        return end < 0 ? src[start..] : src[start..end];
    }

    private static string? FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
