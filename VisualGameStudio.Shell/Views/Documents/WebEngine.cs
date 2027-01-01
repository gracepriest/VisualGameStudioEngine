using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;

namespace VisualGameStudio.Shell.Views.Documents;

/// <summary>The browser the IDE draws extensions' pages with: Edge WebView2, which comes with Windows.</summary>
public static class WebEngine
{
    private static readonly Lazy<string?> Found = new(Look);

    /// <summary>Why pages cannot be drawn here, or null when they can.</summary>
    public static string? Problem =>
        // A test has no desktop to put a browser window on.
        Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime
            ? "There is no desktop to show this page on."
            : Found.Value;

    private static string? Look()
    {
        if (!OperatingSystem.IsWindows()) return "Extension pages can be shown only on Windows.";
        var engine = WebViewAdapterInfo.GetAdapterInfo(WebViewAdapterType.WebView2);
        if (engine.IsInstalled) return null;
        return "This page needs the Microsoft Edge WebView2 Runtime, which is not installed.";
    }

    public static void Configure(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        // Its default is beside the program, where an installed IDE may not write.
        if (e is WindowsWebView2EnvironmentRequestedEventArgs windows)
        {
            windows.UserDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VisualGameStudio", "WebView2");
        }
    }
}

/// <summary>Gives a page the IDE's colours under the names VS Code pages use.</summary>
public static class WebViewTheme
{
    private static readonly (string Variable, string Resource)[] Colours =
    {
        ("foreground", "IdeFg"),
        ("descriptionForeground", "IdeFgMuted"),
        ("disabledForeground", "IdeFgSubtle"),
        ("errorForeground", "IdeErrorFg"),
        ("focusBorder", "IdeAccent"),
        ("editor-background", "IdeEditorBg"),
        ("editor-foreground", "IdeFg"),
        ("editor-selectionBackground", "IdeSelectionBg"),
        ("editorWidget-background", "IdePanelBg"),
        ("editorWidget-border", "IdeBorder"),
        ("sideBar-background", "IdePanelBg"),
        ("sideBar-foreground", "IdeFg"),
        ("sideBarSectionHeader-background", "IdeHeaderBg"),
        ("panel-background", "IdePanelBg"),
        ("panel-border", "IdeBorder"),
        ("widget-border", "IdeBorder"),
        ("button-background", "IdeAccent"),
        ("button-hoverBackground", "IdeAccent"),
        ("button-secondaryBackground", "IdeSecondaryBg"),
        ("button-secondaryForeground", "IdeSecondaryFg"),
        ("button-secondaryHoverBackground", "IdeSecondaryHover"),
        ("input-background", "IdeInputBg"),
        ("input-foreground", "IdeFg"),
        ("input-border", "IdeInputBorder"),
        ("input-placeholderForeground", "IdeFgSubtle"),
        ("dropdown-background", "IdeInputBg"),
        ("dropdown-foreground", "IdeFg"),
        ("dropdown-border", "IdeInputBorder"),
        ("checkbox-background", "IdeInputBg"),
        ("checkbox-border", "IdeInputBorder"),
        ("list-hoverBackground", "IdeListHover"),
        ("list-activeSelectionBackground", "IdeListSelected"),
        ("list-activeSelectionForeground", "IdeFg"),
        ("textLink-foreground", "IdeAccent"),
        ("textLink-activeForeground", "IdeAccent"),
        ("textCodeBlock-background", "IdePanelBg"),
        ("textPreformat-foreground", "IdeCodeString"),
        ("textBlockQuote-background", "IdePanelBg"),
        ("textBlockQuote-border", "IdeBorder"),
        ("badge-background", "IdeAccent"),
        ("scrollbarSlider-background", "IdeThumbBg"),
        ("scrollbarSlider-hoverBackground", "IdeThumbHover"),
        ("charts-red", "IdeErrorFg"),
        ("charts-yellow", "IdeWarningFg"),
        ("charts-green", "IdeSuccessFg"),
        ("charts-blue", "IdeAccent")
    };

    /// <summary>The colours by their page names, from whatever theme the control is in.</summary>
    public static Dictionary<string, string> Variables(Control control)
    {
        var variables = new Dictionary<string, string>
        {
            ["--vscode-font-family"] = "\"Segoe WPC\", \"Segoe UI\", sans-serif",
            ["--vscode-font-size"] = "13px",
            ["--vscode-font-weight"] = "normal",
            ["--vscode-editor-font-family"] = "Consolas, \"Courier New\", monospace",
            ["--vscode-editor-font-size"] = "14px"
        };
        foreach (var (variable, resource) in Colours)
        {
            if (control.TryFindResource(resource, control.ActualThemeVariant, out var found) && found is ISolidColorBrush brush)
                variables["--vscode-" + variable] = Css(brush.Color);
        }
        if (control.TryFindResource("IdeAccent", control.ActualThemeVariant, out var accent) && accent is ISolidColorBrush button)
        {
            variables["--vscode-button-foreground"] = variables["--vscode-badge-foreground"] = Css(ReadableOn(button.Color));
        }
        return variables;
    }

    public static string Script(Control control)
    {
        var kind = ThemeManager.IsHighContrast ? "vscode-high-contrast" : ThemeManager.IsDark ? "vscode-dark" : "vscode-light";
        return $$"""
            (function (variables, kind) {
                var root = document.documentElement;
                for (var name in variables) root.style.setProperty(name, variables[name]);
                root.style.backgroundColor = variables['--vscode-editor-background'] || '';
                root.style.colorScheme = {{(ThemeManager.IsDark ? "'dark'" : "'light'")}};
                document.body.classList.remove('vscode-dark', 'vscode-light', 'vscode-high-contrast');
                document.body.classList.add(kind);
                document.body.dataset.vscodeThemeKind = kind;
            })({{JsonSerializer.Serialize(Variables(control))}}, '{{kind}}')
            """;
    }

    private static string Css(Color c) =>
        c.A == 255 ? $"#{c.R:x2}{c.G:x2}{c.B:x2}" : $"#{c.R:x2}{c.G:x2}{c.B:x2}{c.A:x2}";

    private static Color ReadableOn(Color c) =>
        0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 150 ? Avalonia.Media.Colors.Black : Avalonia.Media.Colors.White;
}
