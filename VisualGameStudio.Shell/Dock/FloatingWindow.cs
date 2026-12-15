using Avalonia.Controls;
using Dock.Avalonia.Controls;

namespace VisualGameStudio.Shell.Dock;

/// <summary>
/// The window a torn-off tab lives in. Closing it closes what is inside, so unsaved files are asked about before the dock
/// library takes the layout apart: its own hook runs on the way out of <see cref="OnClosing"/>.
/// </summary>
internal sealed class FloatingWindow : HostWindow
{
    private readonly DockFactory _factory;

    public FloatingWindow(DockFactory factory) => _factory = factory;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_factory.MayClose(this, withItsOwner: e.CloseReason == WindowCloseReason.OwnerWindowClosing))
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }
}
