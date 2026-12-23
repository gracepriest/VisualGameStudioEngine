using System;
using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

[assembly: AvaloniaTestApplication(typeof(VisualGameStudio.Tests.Shell.DesignerHeadlessApp))]

namespace VisualGameStudio.Tests.Shell;

/// <summary>
/// The Avalonia application <c>[AvaloniaTest]</c> methods run inside.
///
/// <para>⛔ Why this exists at all: the designer canvas and the toolbox drag are VIEW code, and
/// view code is where every unreachable piece of this feature hid. <c>FormCanvasControl</c> still
/// carries a "not visually verified" note saying the canvas is checked by running the IDE and
/// nothing else. That was true when it was written and is not true now — headless Avalonia drives
/// the real control, and with Skia it renders real pixels.</para>
///
/// <para>⚠ <b>Skia is required, not optional.</b> <c>UseHeadlessDrawing = true</c> is the default
/// and makes <c>CaptureRenderedFrame</c> throw — a renderless headless platform draws nothing, so a
/// pixel comparison has nothing to compare. <c>UseSkia()</c> plus
/// <c>UseHeadlessDrawing = false</c> is the combination that renders.</para>
///
/// <para>⚠ FluentTheme is needed for templated controls (a bare <c>ListBox</c> realises no item
/// containers without it), and costs nothing for the canvas, which is drawn directly.</para>
/// </summary>
public static class DesignerHeadlessApp
{
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<Application>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .AfterSetup(_ => Application.Current!.Styles.Add(new FluentTheme()));
        var setUpPlatform = builder.WindowingSubsystemInitializer!;
        return builder.UseWindowingSubsystem(() => { GiveTheDispatcherItsLoop(); setUpPlatform(); }, builder.WindowingSubsystemName!);
    }

    /// <summary>
    /// ⛔ Avalonia clears <see cref="Dispatcher.UIThread"/> before each test, and the headless platform registers the loop
    /// for a new one a few milliseconds later. A thread left over from an earlier test (the Git panel's refresh timer, the
    /// delayed layout save, the editor's timers) that uses <c>Dispatcher.UIThread</c> in between creates one without a
    /// loop, and it stays: whichever test is starting then fails, usually with PlatformNotSupportedException from
    /// <c>PushFrame</c>. So register a loop first and only then clear what may already be there: from that moment any
    /// thread gets a working dispatcher. ⚠ Before the platform is set up, not after: its renderer keeps the dispatcher.
    /// </summary>
    /// <remarks>By reflection, because Avalonia hides these from its reference assemblies.</remarks>
    private static void GiveTheDispatcherItsLoop()
    {
        var avalonia = typeof(Dispatcher).Assembly;
        var loopInterface = avalonia.GetType("Avalonia.Threading.IDispatcherImpl", throwOnError: true)!;
        var loop = Activator.CreateInstance(
            typeof(Application).Assembly.GetType("Avalonia.Controls.Platform.ManagedDispatcherImpl", throwOnError: true)!, new object?[] { null });

        var locatorType = avalonia.GetType("Avalonia.AvaloniaLocator", throwOnError: true)!;
        var locator = locatorType.GetProperty("CurrentMutable")!.GetValue(null);
        var binding = locatorType.GetMethod("Bind")!.MakeGenericMethod(loopInterface).Invoke(locator, null)!;
        binding.GetType().GetMethod("ToConstant")!.MakeGenericMethod(loopInterface).Invoke(binding, new[] { loop });

        typeof(Dispatcher).GetMethod("ResetBeforeUnitTests", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        _ = Dispatcher.UIThread; // now, so that no other thread is creating one while the platform is set up
    }
}
