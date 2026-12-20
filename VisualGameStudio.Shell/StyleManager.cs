using VisualGameStudio.Core.Abstractions.Services;
using VisualGameStudio.ProjectSystem.Services;

namespace VisualGameStudio.Shell;

/// <summary>
/// The current <see cref="IdeStyle"/>. Colours stay <see cref="ThemeManager"/>'s job; this class decides only
/// which skin they are drawn with and which classes every window carries.
/// </summary>
public static class StyleManager
{
    public const string SettingKey = "workbench.style";

    /// <summary>Set once the Start Page has offered the styles (Phase 8: they are offered once, on the first start).</summary>
    public const string OfferShownKey = "workbench.style.offerShown";

    /// <summary>Modern until <see cref="LoadFromSettings"/> runs; a new install then gets <see cref="IdeStyle.Default"/>.</summary>
    public static IdeStyle Current { get; private set; } = IdeStyle.Modern;

    /// <summary>Raised after a switch, once the theme and every open window have the new look.</summary>
    public static event EventHandler<IdeStyle>? StyleChanged;

    static StyleManager() => SettingsConsumerRegistry.RegisterConsumer(
        SettingKey, "StyleManager.LoadFromSettings → theme variant + window classes");

    /// <summary>Startup only: picks the style before the first theme is applied. Applies nothing itself.</summary>
    public static void LoadFromSettings(ISettingsService? service) => Current = Saved(service);

    /// <summary>
    /// The saved style. Always the user's own: a project's settings load after the style is needed. Settings with no
    /// style in them are a new install (<see cref="IdeStyle.Default"/>); no settings service at all is Modern, the look
    /// before anything is loaded.
    /// </summary>
    public static IdeStyle Saved(ISettingsService? service)
        => service == null ? IdeStyle.Modern : IdeStyle.FromId(service.Get<string>(SettingKey, IdeStyle.Default.Id, SettingsScope.User));

    /// <summary>Switches live. Re-applying the current theme is what picks the new variant and re-stamps windows.</summary>
    public static void Apply(IdeStyle style)
    {
        if (style == Current) return;
        Current = style;
        ThemeManager.Apply(ThemeManager.CurrentTheme);
        StyleChanged?.Invoke(null, style);
    }

    /// <summary>Stamps or removes the classes SkinStyles.axaml selects on. Idempotent in both directions.</summary>
    public static void ApplyStyleClasses(IList<string> classes, IdeStyle style, bool highContrast)
    {
        if (classes == null) return;
        Set(classes, "compact", style.IsCompact);
        Set(classes, "bevel", style.Skin == IdeSkin.Bevel && !highContrast);
        Set(classes, "flat", style.Skin == IdeSkin.Flat && !highContrast);
    }

    private static void Set(IList<string> classes, string name, bool wanted)
    {
        if (!wanted) classes.Remove(name);
        else if (!classes.Contains(name)) classes.Add(name);
    }
}
