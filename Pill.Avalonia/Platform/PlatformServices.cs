using System;
using Avalonia.Media.Imaging;

namespace Pill.Avalonia.Platform;

public static class PlatformServices
{
    public static IPlatform Current { get; } = CreatePlatform();

    private static IPlatform CreatePlatform()
    {
#if WINDOWS
        if (OperatingSystem.IsWindows()) return new WindowsPlatform();
#endif
        return new LinuxPlatform();
    }

    public static Bitmap? GetFileIcon(string path) => Current.GetFileIcon(path);
}
