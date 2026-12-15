using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace VisualGameStudio.Tests.Shell;

/// <summary>Reads single pixels out of a rendered headless window.</summary>
internal static class FramePixels
{
    public static WriteableBitmap Capture(Window window)
    {
        // A few ticks, not one: styles applied by a class settle on the pass after the one that adds it.
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        return window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("No rendered frame: Skia is required to render pixels.");
    }

    public static Color At(WriteableBitmap frame, int x, int y)
    {
        using var data = frame.Lock();
        var bytes = new byte[4];
        Marshal.Copy(data.Address + y * data.RowBytes + x * 4, bytes, 0, 4);
        return data.Format == PixelFormat.Bgra8888
            ? Color.FromRgb(bytes[2], bytes[1], bytes[0])
            : Color.FromRgb(bytes[0], bytes[1], bytes[2]);
    }
}
