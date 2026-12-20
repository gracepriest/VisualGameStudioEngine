using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.ViewModels.Dialogs;

namespace VisualGameStudio.Tests.Shell;

/// <summary>The IDE Style setting in the Settings dialog: it applies live, and everything that undoes a setting undoes it.</summary>
[TestFixture]
public class StyleSettingTests
{
    private string _home = null!;
    private SettingsService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _home = Path.Combine(Path.GetTempPath(), $"StyleSetting_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_home);
        _service = new SettingsService(_home);
    }

    [TearDown]
    public void TearDown()
    {
        StyleManager.LoadFromSettings(null);
        _service.Dispose();
        try { Directory.Delete(_home, recursive: true); } catch (IOException) { }
    }

    private string SavedStyle => _service.Get<string>(StyleManager.SettingKey, "(none)", SettingsScope.User);

    private static void Pick(SettingsViewModel vm, IdeStyle style)
    {
        vm.SearchText = StyleManager.SettingKey;
        vm.FilteredSettings.Single(i => i.Key == StyleManager.SettingKey).StringValue = style.Id;
    }

    /// <summary>Runs a test body, then puts the application's look back for the tests after it.</summary>
    private static async Task KeepingTheLook(Func<Task> body)
    {
        var variant = Application.Current!.RequestedThemeVariant;
        var theme = ThemeManager.CurrentTheme;
        try { await body(); }
        finally
        {
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply(theme);
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    /// <summary>The settings project cannot see <see cref="IdeStyle"/>, so it repeats the ids.</summary>
    [Test]
    public void TheSchema_ListsEveryStyle()
    {
        var setting = _service.GetSchemas().SelectMany(c => c.Properties).Single(p => p.Key == StyleManager.SettingKey);
        Assert.That(setting.Enum, Is.EqualTo(IdeStyle.All.Select(s => s.Id)));
        Assert.That(setting.Default, Is.EqualTo(IdeStyle.Default.Id));
        Assert.That(IdeStyle.Default, Is.SameAs(IdeStyle.Workbench6), "Phase 8: a new install shows Workbench 6");
    }

    [AvaloniaTest]
    public Task PickingAStyle_AppliesAndSavesIt_AndCancelUndoesBoth() => KeepingTheLook(() =>
    {
        var vm = new SettingsViewModel(_service);
        Pick(vm, IdeStyle.Workbench6);
        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
        Assert.That(SavedStyle, Is.EqualTo("workbench6"));

        vm.CancelCommand.Execute(null);

        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Modern));
        Assert.That(SavedStyle, Is.EqualTo("(none)"));
        return Task.CompletedTask;
    });

    [AvaloniaTest]
    public Task Ok_KeepsTheStyle() => KeepingTheLook(() =>
    {
        var vm = new SettingsViewModel(_service);
        Pick(vm, IdeStyle.Workbench6);

        vm.SaveCommand.Execute(null);
        vm.RevertToSnapshot(); // the window closing

        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
        Assert.That(SavedStyle, Is.EqualTo("workbench6"));
        return Task.CompletedTask;
    });

    [AvaloniaTest]
    public Task EditingTheJson_AppliesTheStyle() => KeepingTheLook(async () =>
    {
        var vm = new SettingsViewModel(_service);
        vm.JsonEditorContent = "{ \"workbench.style\": \"workbench6\" }";

        await vm.SaveJsonEditorCommand.ExecuteAsync(null);

        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
        Assert.That(vm.SelectedStyle, Is.EqualTo("workbench6"));
    });

    [AvaloniaTest]
    /// <summary>Phase 8: the default is Workbench 6, so resetting returns there.</summary>
    public Task ResettingTheSettings_ReturnsToTheDefault_Workbench6() => KeepingTheLook(async () =>
    {
        _service.Set(StyleManager.SettingKey, "modern", SettingsScope.User);
        StyleManager.LoadFromSettings(_service);
        var vm = new SettingsViewModel(_service);
        vm.ConfirmResetInteraction = (_, _) => Task.FromResult(true);
        vm.LegacyResetPath = Path.Combine(_home, "none.json");
        Assert.That(vm.SelectedStyle, Is.EqualTo("modern"));

        await vm.ResetToDefaultsCommand.ExecuteAsync(null);

        Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.Workbench6));
        Assert.That(vm.SelectedStyle, Is.EqualTo("workbench6"));
    });

    /// <summary>The style is the user's, not the project's: a project opens after the style is chosen, so a saved one would not apply.</summary>
    [AvaloniaTest]
    public Task PickedOnTheWorkspaceTab_ItIsStillSavedForTheUser() => KeepingTheLook(() =>
    {
        var project = Path.Combine(_home, "project");
        Directory.CreateDirectory(project);
        _service.SetWorkspacePath(project);
        var vm = new SettingsViewModel(_service) { ActiveScope = SettingsScope.Workspace };

        Pick(vm, IdeStyle.Workbench6);

        Assert.That(SavedStyle, Is.EqualTo("workbench6"));
        Assert.That(_service.Has(StyleManager.SettingKey, SettingsScope.Workspace), Is.False);
        return Task.CompletedTask;
    });
}
