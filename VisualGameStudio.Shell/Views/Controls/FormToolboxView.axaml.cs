using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using VisualGameStudio.Shell.Controls;
using VisualGameStudio.Shell.ViewModels.Designer;

namespace VisualGameStudio.Shell.Views.Controls;

/// <summary>
/// The form designer's toolbox, a drag source for the canvas. Hosted beside the canvas and by the docked Toolbox window
/// (plan Task 4.3); its <see cref="DataControl.DataContext"/> is the document's <see cref="FormToolboxViewModel"/>.
/// </summary>
public partial class FormToolboxView : UserControl
{
    /// <summary>Draws the controls as a grid of tiles, as Visual Basic 6's toolbox did, instead of a list.</summary>
    public static readonly StyledProperty<bool> ShowAsIconsProperty =
        AvaloniaProperty.Register<FormToolboxView, bool>(nameof(ShowAsIcons));

    public bool ShowAsIcons
    {
        get => GetValue(ShowAsIconsProperty);
        set => SetValue(ShowAsIconsProperty, value);
    }

    public FormToolboxView()
    {
        InitializeComponent();
        ShowAs(ShowAsIcons);

        // ⛔⛔ PointerPressed on the toolbox CANNOT be wired as a XAML attribute. ListBox marks the
        // press HANDLED while updating selection, and `PointerPressed="..."` subscribes without
        // handledEventsToo — so the handler never ran, _toolboxDragKind stayed null, and every
        // OnToolboxPointerMoved returned at its first line. The row highlighted and nothing could
        // ever be dragged onto the canvas.
        //
        // MEASURED (Avalonia 11.3.13, headless): pressing a ListBox row fires the XAML-style
        // handler False / a handledEventsToo handler True with e.Handled ALREADY true.
        // PointerMoved and PointerReleased are NOT handled — they stay as XAML attributes, and
        // moving this one alone is the whole fix.
        ToolboxList.AddHandler(
            InputElement.PointerPressedEvent,
            OnToolboxPointerPressed,
            RoutingStrategies.Bubble,
            handledEventsToo: true);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowAsIconsProperty) ShowAs(change.GetNewValue<bool>());
    }

    private void ShowAs(bool icons)
    {
        ToolboxList.ItemTemplate = (IDataTemplate)Resources[icons ? "IconItem" : "ListItem"]!;
        ToolboxList.ItemsPanel = (ITemplate<Panel?>)Resources[icons ? "IconPanel" : "ListPanel"]!;
    }

    // ⛔⛔ Without these three handlers the toolbox is a LIST, not a source. That was the state
    // this feature shipped in first: a toolbox naming ten control kinds, a canvas that drew and
    // selected, and no way whatsoever to put a control on a form except by typing XML in Code view.
    // "A generator with no caller" has a user-facing twin, and this is it.

    /// <summary>Where the press landed and what it was on, or null when no drag is pending.</summary>
    private Point? _toolboxDragOrigin;
    private string? _toolboxDragKind;
    private string? _toolboxDragClsid;

    private void OnToolboxPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // ⚠ The kind comes from the item under the POINTER, not from ListBox.SelectedItem: on a
        // press the selection has not moved yet, so using it would drag whatever was selected last
        // — the previous row, or nothing at all on the very first drag of a session.
        if ((e.Source as Control)?.DataContext is FormToolboxItem item)
        {
            _toolboxDragOrigin = e.GetPosition(this);
            _toolboxDragKind = item.Kind;
            _toolboxDragClsid = item.NewCom?.Clsid;
        }
    }

    private async void OnToolboxPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_toolboxDragOrigin is not { } origin || _toolboxDragKind is not { } kind)
        {
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _toolboxDragOrigin = null;
            return;
        }

        // ⚠ A threshold, so a plain click still selects the row instead of starting a drag nobody
        // asked for. Without it every click on the toolbox becomes a drag gesture and the list
        // stops behaving like a list.
        var moved = e.GetPosition(this) - origin;
        if (Math.Abs(moved.X) < 4 && Math.Abs(moved.Y) < 4)
        {
            return;
        }

        // Cleared BEFORE the await: DoDragDrop runs a nested loop until the drop, and a second
        // PointerMoved arriving in the meantime would start a second drag for the same press.
        var clsid = _toolboxDragClsid;
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;

        var data = new DataObject();
        data.Set(FormCanvasControl.ControlKindFormat, kind);
        if (clsid != null)
        {
            // Every installed NewCOM control is the same kind; this is which one.
            data.Set(FormCanvasControl.NewComClsidFormat, clsid);
        }

        try
        {
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy);
        }
        catch (Exception)
        {
            // A drag that the platform refuses to start is not worth taking the IDE down for. The
            // toolbox stays usable and the user can try again.
        }
    }

    private void OnToolboxPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _toolboxDragOrigin = null;
        _toolboxDragKind = null;
        _toolboxDragClsid = null;
    }
}
