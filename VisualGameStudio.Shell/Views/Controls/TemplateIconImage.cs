using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace VisualGameStudio.Shell.Views.Controls;

/// <summary>
/// A New Project template's icon, found by its <c>ProjectTemplate.Icon</c> key in <c>TemplateIcons.axaml</c>
/// (resource <c>TemplateIcon_&lt;key&gt;</c>). A key with no drawing, such as a user template's, shows the blank page.
/// </summary>
public sealed class TemplateIconImage : Image
{
    public const string ResourcePrefix = "TemplateIcon_";
    public const string Fallback = "empty";

    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<TemplateIconImage, string?>(nameof(IconKey));

    public TemplateIconImage()
    {
        // Resources can arrive after this control does (a dictionary merged later, or a theme change).
        ResourcesChanged += (_, _) => Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Image);

    public string? IconKey
    {
        get => GetValue(IconKeyProperty);
        set => SetValue(IconKeyProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconKeyProperty) Refresh();
    }

    protected override void OnAttachedToLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        Refresh();
    }

    private void Refresh() =>
        Source = Find(IconKey) ?? Find(Fallback);

    private IImage? Find(string? key) =>
        key != null && this.TryFindResource(ResourcePrefix + key, out var found) ? found as IImage : null;
}
