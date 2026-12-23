using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace VisualGameStudio.Shell.Views.Controls;

/// <summary>
/// Puts <see cref="ClassicTitleBar"/> in the place of Windows' title bar, and back (plan Phase 9). It only answers
/// Windows' questions about the bar: what is under the pointer, and how big the client area is. Dragging, double-click,
/// snapping, the system menu and the snap menu are then Windows' own.
/// </summary>
/// <remarks>⚠ Never on off Windows: every answer here is a Win32 message.</remarks>
public sealed class ClassicTitleBarFrame
{
    private const uint WM_ACTIVATE = 0x0006, WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_NCMOUSEMOVE = 0x00A0,
        WM_NCLBUTTONDOWN = 0x00A1, WM_NCLBUTTONUP = 0x00A2, WM_NCLBUTTONDBLCLK = 0x00A3, WM_INITMENU = 0x0116, WM_NCMOUSELEAVE = 0x02A2;
    private const int HTCLIENT = 1, HTCAPTION = 2, HTSYSMENU = 3, HTMAXBUTTON = 9, HTBORDER = 18;

    private readonly Window _window;
    private readonly ClassicTitleBar _bar;
    private bool _on, _hot, _pressed;

    public ClassicTitleBarFrame(Window window, ClassicTitleBar bar)
    {
        _window = window;
        _bar = bar;
        _bar.IsVisible = false;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowBase.IsActiveProperty) _bar.IsWindowActive = window.IsActive;
            else if (e.Property == Window.WindowStateProperty)
            {
                ShowBar();
                KeepCloseEnabled();
            }
        };
        window.Opened += (_, _) =>
        {
            _bar.IsWindowActive = window.IsActive; // Windows may refuse to bring it to the front
            KeepCloseEnabled();
        };
        if (OperatingSystem.IsWindows()) Win32Properties.AddWndProcHookCallback(window, OnMessage);
    }

    /// <summary>Draws our bar instead of Windows' own. Live, in either direction.</summary>
    public void SetOn(bool on)
    {
        on &= OperatingSystem.IsWindows();
        if (on == _on) return;
        _on = on;
        Highlight(false, false);
        if (on)
        {
            _window.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
            _window.ExtendClientAreaTitleBarHeightHint = _bar.Height;
        }
        _window.ExtendClientAreaToDecorationsHint = on;
        ShowBar();
        KeepCloseEnabled();
    }

    // Full screen has no bar of either kind. The client area stays extended there: Windows is still told nothing, and
    // the frame does not change under a window that is already changing.
    private void ShowBar() => _bar.IsVisible = _on && _window.WindowState != WindowState.FullScreen;

    /// <summary>
    /// ⛔ Avalonia disables Close in the window's system menu when it draws no title bar (NoChrome), and with it Alt+F4
    /// and the taskbar's "Close window". Posted, because it does so after the property has changed.
    /// </summary>
    private void KeepCloseEnabled()
    {
        if (_on) Dispatcher.UIThread.Post(EnableClose);
    }

    private void EnableClose()
    {
        if (_on && _window.TryGetPlatformHandle() is { } handle)
            EnableMenuItem(GetSystemMenu(handle.Handle, false), SC_CLOSE, 0);
    }

    /// <summary>The window procedure's hook. Public for the tests, which have no Windows window to send messages to.</summary>
    public IntPtr OnMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is WM_ACTIVATE or WM_INITMENU) EnableClose();
        if (!_on || _window.WindowState == WindowState.FullScreen) return IntPtr.Zero;

        switch (msg)
        {
            // A maximised window hangs over the screen's edges by its frame, and Avalonia gives all of it to the client
            // area. That cuts off the content, and Windows no longer shows an auto-hidden taskbar over the window (tried).
            // (Avalonia's own OffScreenMargin is 1px short, measured at 100%.) So: exactly the work area.
            case WM_NCCALCSIZE when wParam != IntPtr.Zero && IsZoomed(hWnd):
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfoW(MonitorFromRect(lParam, MONITOR_DEFAULTTONEAREST), ref info)) return IntPtr.Zero;
                Marshal.StructureToPtr(info.rcWork, lParam, false); // the first of NCCALCSIZE_PARAMS' rectangles
                handled = true;
                return IntPtr.Zero;

            case WM_NCHITTEST:
                var answer = _bar.PartAt(_bar.PointToClient(PointOf(lParam)), _window.WindowState == WindowState.Normal) switch
                {
                    TitleBarPart.Caption => HTCAPTION,
                    TitleBarPart.Icon => HTSYSMENU,
                    TitleBarPart.Button => HTCLIENT,
                    TitleBarPart.Maximize => HTMAXBUTTON,
                    _ => 0
                };
                if (answer == 0) return IntPtr.Zero; // the resize edges and the content are Avalonia's to answer
                handled = true;
                return answer;

            case WM_NCMOUSEMOVE:
                Highlight(wParam == HTMAXBUTTON, _pressed);
                if (_hot) AskForMouseLeave(hWnd);
                break;

            case WM_NCMOUSELEAVE:
                Highlight(false, false);
                break;

            // Left to Windows, a press on HTMAXBUTTON draws a button from Windows 95 over ours.
            case WM_NCLBUTTONDOWN or WM_NCLBUTTONDBLCLK when wParam == HTMAXBUTTON:
                // Avalonia does not see a press we handle, so open menus and popups would stay open. A press on a border
                // means nothing to Windows, and Avalonia closes them for it.
                SendMessageW(hWnd, WM_NCLBUTTONDOWN, HTBORDER, lParam);
                Highlight(true, true);
                AskForMouseLeave(hWnd);
                handled = true;
                break;

            case WM_NCLBUTTONUP:
                var clicked = _pressed && wParam == HTMAXBUTTON;
                Highlight(false, false); // wherever it came up, the press is over; the next move lights the button again
                if (wParam != HTMAXBUTTON) break;
                handled = true;
                if (clicked) _bar.ToggleMaximized();
                break;
        }

        return IntPtr.Zero;
    }

    private void Highlight(bool hot, bool pressed)
    {
        if (hot == _hot && pressed == _pressed) return;
        _hot = hot;
        _pressed = pressed;
        _bar.ShowMaximizeState(hot, pressed);
    }

    /// <summary>Windows says that the pointer has left only when asked to, once per request.</summary>
    private static void AskForMouseLeave(IntPtr hWnd)
    {
        var request = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = TME_LEAVE | TME_NONCLIENT, hwndTrack = hWnd };
        TrackMouseEvent(ref request);
    }

    /// <summary>Screen coordinates, signed: a monitor to the left of or above the main one has negative ones.</summary>
    private static PixelPoint PointOf(IntPtr lParam)
    {
        var v = lParam.ToInt64();
        return new PixelPoint((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2, SC_CLOSE = 0xF060, TME_LEAVE = 0x02, TME_NONCLIENT = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }

    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(IntPtr rect, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT request);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool revert);
    [DllImport("user32.dll")] private static extern int EnableMenuItem(IntPtr menu, uint item, uint enable);
}
