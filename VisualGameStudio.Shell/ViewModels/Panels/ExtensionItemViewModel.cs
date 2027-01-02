using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace VisualGameStudio.Shell.ViewModels.Panels;

/// <summary>
/// Represents a single extension in the Extensions panel.
/// Used for both installed extensions and marketplace search results.
/// </summary>
public partial class ExtensionItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _displayName = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private string _version = "";

    [ObservableProperty]
    private string _publisher = "";

    /// <summary>The extension's picture; null while it loads, and for an extension without one.</summary>
    [ObservableProperty]
    private IImage? _icon;

    /// <summary>The file or address <see cref="Icon"/> was asked from.</summary>
    internal string? IconSource { get; set; }

    [ObservableProperty]
    private int _installCount;

    [ObservableProperty]
    private double _rating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnable), nameof(CanDisable))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnable), nameof(CanDisable))]
    private bool _isEnabled = true;

    public bool CanEnable => IsInstalled && !IsEnabled;

    public bool CanDisable => IsInstalled && IsEnabled;

    /// <summary>The newer version on Open VSX, or null when none is known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate))]
    private string? _availableVersion;

    public bool HasUpdate => AvailableVersion != null;

    [ObservableProperty]
    private ObservableCollection<string> _categories = new();

    [ObservableProperty]
    private string _status = "";

    /// <summary>The readme, as text to read.</summary>
    [ObservableProperty]
    private string _readme = "";

    /// <summary>The changelog, as text to read.</summary>
    [ObservableProperty]
    private string _changelog = "";

    /// <summary>The version whose readme and changelog these are; null until they have loaded.</summary>
    internal string? DetailsVersion { get; set; }

    /// <summary>
    /// The namespace (publisher.name) used to identify the extension in the registry.
    /// </summary>
    [ObservableProperty]
    private string _namespace = "";

    /// <summary>
    /// Local install path (for installed extensions).
    /// </summary>
    [ObservableProperty]
    private string? _installPath;

    partial void OnInstallCountChanged(int value)
    {
        OnPropertyChanged(nameof(FormattedInstallCount));
    }

    /// <summary>
    /// Formatted install count for display (e.g., "1.2M", "45K").
    /// </summary>
    public string FormattedInstallCount
    {
        get
        {
            if (InstallCount >= 1_000_000)
                return $"{InstallCount / 1_000_000.0:0.#}M";
            if (InstallCount >= 1_000)
                return $"{InstallCount / 1_000.0:0.#}K";
            return InstallCount.ToString();
        }
    }

    /// <summary>
    /// Star rating display string (e.g., "4.5").
    /// </summary>
    public string FormattedRating => Rating > 0 ? Rating.ToString("0.0") : "";

    /// <summary>
    /// Whether this extension has a rating to display.
    /// </summary>
    public bool HasRating => Rating > 0;
}
