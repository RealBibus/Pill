using System;
using Avalonia;
using Pill.Avalonia.Platform;

namespace Pill.Avalonia;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .AfterSetup(_ => RenderRateLimiter.Install())
            .LogToTrace();
}
