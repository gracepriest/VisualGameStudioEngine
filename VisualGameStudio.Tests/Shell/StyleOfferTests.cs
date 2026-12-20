using Avalonia;
using Avalonia.Headless.NUnit;
using Moq;
using NUnit.Framework;
using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;
using VisualGameStudio.Shell;
using VisualGameStudio.Shell.ViewModels.Documents;

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// Phase 8 made Workbench 6 the default, the one change every user sees without asking for it. So the Start Page
/// offers the styles once: a new user learns there are others, and a returning one who never chose sees why.
/// </summary>
[TestFixture]
[NonParallelizable]
public class StyleOfferTests
{
    private string _home = null!;
    private SettingsService _settings = null!;

    [SetUp]
    public void SetUp()
    {
        _home = Path.Combine(Path.GetTempPath(), $"StyleOffer_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_home);
        _settings = new SettingsService(_home);
    }

    [TearDown]
    public void TearDown()
    {
        _settings.Dispose();
        try { Directory.Delete(_home, recursive: true); } catch (IOException) { }
    }

    private WelcomeDocumentViewModel StartPage()
    {
        var recent = new Mock<IRecentProjectsService>();
        recent.Setup(r => r.GetRecentProjects()).Returns(Array.Empty<RecentProjectInfo>());
        return new(recent.Object, _settings);
    }

    /// <summary>The view model is a singleton built on EVERY launch, whether or not the Start Page is shown (a restored
    /// project, or another startup editor, shows none). Remembering the offer there spent it unseen.</summary>
    [Test]
    public void BuildingTheStartPage_WithoutShowingIt_DoesNotSpendTheOffer()
    {
        var page = StartPage();

        Assert.Multiple(() =>
        {
            Assert.That(page.ShowStyleOffer, Is.False, "nothing is offered before the page is on screen");
            Assert.That(_settings.Get(StyleManager.OfferShownKey, false, SettingsScope.User), Is.False, "not remembered unseen");
        });
    }

    [Test]
    public void TheFirstStartPageShown_OffersTheStyles_AndOnlyTheFirst()
    {
        var first = StartPage();
        first.OnStartPageShown();
        var second = StartPage();
        second.OnStartPageShown();

        Assert.Multiple(() =>
        {
            Assert.That(first.ShowStyleOffer, Is.True);
            Assert.That(_settings.Get(StyleManager.OfferShownKey, false, SettingsScope.User), Is.True, "remembered once shown");
            Assert.That(second.ShowStyleOffer, Is.False, "never again on a later start");
        });
    }

    [Test]
    public void TheOffer_ListsEveryStyle_FromTheOneList_WithTheCurrentOneMarked()
    {
        var page = StartPage();
        page.OnStartPageShown();

        Assert.That(page.StyleChoices.Select(c => c.Id), Is.EqualTo(IdeStyle.All.Select(s => s.Id)));
        Assert.That(page.StyleChoices.Where(c => c.IsCurrent).Select(c => c.Id), Is.EqualTo(new[] { StyleManager.Current.Id }));
    }

    [AvaloniaTest]
    public void ChoosingAStyle_AppliesIt_SavesIt_AndPutsTheOfferAway()
    {
        var variant = Application.Current!.RequestedThemeVariant;
        var theme = ThemeManager.CurrentTheme;
        try
        {
            var page = StartPage();
            page.OnStartPageShown();

            page.ChooseStyleCommand.Execute(IdeStyle.VisualBasic6.Id);

            Assert.Multiple(() =>
            {
                Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.VisualBasic6));
                Assert.That(_settings.Get(StyleManager.SettingKey, "(none)", SettingsScope.User), Is.EqualTo("vb6"));
                Assert.That(page.ShowStyleOffer, Is.False);
            });
        }
        finally
        {
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply(theme);
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    /// <summary>The real Start Page: the band appears once it is on screen, lists every style, and a style's button
    /// reaches the command through its <c>$parent[UserControl]</c> binding (a reflection binding: a mistake there fails
    /// silently, with a button that does nothing).</summary>
    [AvaloniaTest]
    public void TheStartPageOnScreen_ShowsTheBand_AndItsButtonsChooseAStyle()
    {
        var variant = Application.Current!.RequestedThemeVariant;
        var theme = ThemeManager.CurrentTheme;
        var page = StartPage();
        var view = new VisualGameStudio.Shell.Views.Documents.WelcomeDocumentView { DataContext = page };
        var window = new Avalonia.Controls.Window { Content = view, Width = 900, Height = 700 };
        try
        {
            window.Show();
            for (var i = 0; i < 3; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

            var band = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Border>(view, "StyleOffer")!;
            var choices = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(band)
                .OfType<Avalonia.Controls.Button>().Where(b => b.Classes.Contains("styleChoice")).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(band.IsEffectivelyVisible, "shown once the page is on screen");
                Assert.That(_settings.Get(StyleManager.OfferShownKey, false, SettingsScope.User), Is.True);
                Assert.That(choices, Has.Count.EqualTo(IdeStyle.All.Count()), "one button per style");
                Assert.That(choices.All(b => b.Command != null), "every button reached ChooseStyleCommand");
            });

            var vb6 = choices.Single(b => Equals(b.CommandParameter, IdeStyle.VisualBasic6.Id));
            vb6.Command!.Execute(vb6.CommandParameter);
            for (var i = 0; i < 3; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

            Assert.Multiple(() =>
            {
                Assert.That(StyleManager.Current, Is.SameAs(IdeStyle.VisualBasic6));
                Assert.That(band.IsEffectivelyVisible, Is.False, "put away once chosen");
            });
        }
        finally
        {
            window.Close();
            StyleManager.Apply(IdeStyle.Modern);
            ThemeManager.Apply(theme);
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    [Test]
    public void KeepingTheStyle_PutsTheOfferAway_AndSavesNoStyle()
    {
        var page = StartPage();
        page.OnStartPageShown();

        page.DismissStyleOfferCommand.Execute(null);

        Assert.That(page.ShowStyleOffer, Is.False);
        Assert.That(_settings.Get(StyleManager.SettingKey, "(none)", SettingsScope.User), Is.EqualTo("(none)"),
            "keeping the default writes nothing, so a later change of default still reaches this user");
    }

    [Test]
    public void AReturningUser_WhoHasSeenIt_IsNotOfferedItAgain()
    {
        _settings.Set(StyleManager.OfferShownKey, true, SettingsScope.User);
        var page = StartPage();
        page.OnStartPageShown();

        Assert.That(page.ShowStyleOffer, Is.False);
    }
}
