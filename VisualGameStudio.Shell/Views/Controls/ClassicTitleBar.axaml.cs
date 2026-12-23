using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace VisualGameStudio.Shell.Views.Controls;

/// <summary>What a point on the title bar is, for <see cref="ClassicTitleBarFrame"/> to tell Windows.</summary>
public enum TitleBarPart
{
    /// <summary>Not the bar's business: outside it, or on an edge that resizes the window.</summary>
    None,
    Caption,
    Icon,
    /// <summary>Minimize or Close: ordinary buttons that take their own clicks.</summary>
    Button,
    /// <summary>Its own part because Windows must know it: that is what opens Windows 11's snap menu.</summary>
    Maximize
}

/// <summary>The drawn 6.0 title bar: gradient, icon, title and three raised buttons. Grey while the window is inactive.</summary>
public partial class ClassicTitleBar : UserControl
{
    /// <summary>How far in from the window's edge the pointer resizes instead of dragging.</summary>
    private const double ResizeEdge = 4;

    private Window? _window;
    private bool _isWindowActive = true;

    public ClassicTitleBar() => InitializeComponent();

    /// <summary>Set by the frame from the window's own state.</summary>
    public bool IsWindowActive
    {
        get => _isWindowActive;
        set
        {
            _isWindowActive = value;
            Caption.Classes.Set("inactive", !value);
        }
    }

    /// <summary>The Maximize button gets no pointer events of its own (Windows has them), so the frame says how it looks.</summary>
    public void ShowMaximizeState(bool hot, bool pressed)
    {
        MaximizeButton.Classes.Set("hot", hot);
        MaximizeButton.Classes.Set("down", hot && pressed);
    }

    /// <summary>What is at <paramref name="p"/> (in this control's coordinates)?</summary>
    /// <param name="resizable">The window's edges resize it: it is neither maximised nor full screen.</param>
    public TitleBarPart PartAt(Point p, bool resizable)
    {
        if (!new Rect(Bounds.Size).Contains(p)) return TitleBarPart.None;
        if (resizable && (p.Y < ResizeEdge || p.X < ResizeEdge || p.X >= Bounds.Width - ResizeEdge)) return TitleBarPart.None;
        if (Over(MaximizeButton, p)) return TitleBarPart.Maximize;
        if (Over(MinimizeButton, p) || Over(CloseButton, p)) return TitleBarPart.Button;
        return Over(SystemIcon, p) ? TitleBarPart.Icon : TitleBarPart.Caption;
    }

    private bool Over(Control part, Point p) =>
        this.TranslatePoint(p, part) is { } local && new Rect(part.Bounds.Size).Contains(local);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window == null) return;
        _window.PropertyChanged += OnWindowPropertyChanged;
        TitleText.Text = _window.Title;
        ShowWindowState(_window.WindowState);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window != null) _window.PropertyChanged -= OnWindowPropertyChanged;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.TitleProperty) TitleText.Text = _window!.Title;
        else if (e.Property == Window.WindowStateProperty) ShowWindowState(_window!.WindowState);
    }

    private void ShowWindowState(WindowState state)
    {
        if (state == WindowState.Minimized) return; // keep what it will be restored to
        var maximized = state == WindowState.Maximized;
        MaximizeGlyph.IsVisible = !maximized;
        RestoreGlyph.IsVisible = maximized;
        var name = maximized ? "Restore" : "Maximize";
        ToolTip.SetTip(MaximizeButton, name);
        AutomationProperties.SetName(MaximizeButton, name);
    }

    /// <summary>What the Maximize button does, for its own click and for the frame's.</summary>
    public void ToggleMaximized()
    {
        if (_window != null)
            _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (_window != null) _window.WindowState = WindowState.Minimized;
    }

    private void OnMaximize(object? sender, RoutedEventArgs e) => ToggleMaximized();

    // Close() goes through MainWindow.OnClosing, which asks about unsaved work.
    private void OnClose(object? sender, RoutedEventArgs e) => _window?.Close();
}
