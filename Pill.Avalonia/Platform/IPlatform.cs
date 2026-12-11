using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Pill.Avalonia.Platform;

public sealed record DeviceStatus(string MouseBattery, string HeadphonesBattery, int NetworkBars);

public interface IAudioCapture : IDisposable
{
    event Action<float[], int>? SamplesAvailable;
    bool IsRunning { get; }
    string DeviceName { get; }
    bool Start();
    void Stop();
}

public sealed record MediaSnapshot(
    string Title,
    string Artist,
    string Album,
    string Source,
    bool IsPlaying,
    bool CanPlay,
    bool CanPause,
    bool CanNext,
    bool CanPrevious,
    TimeSpan Position,
    TimeSpan Duration,
    string? CoverKey,
    byte[]? CoverBytes);

public interface IMediaBackend : IDisposable
{
    event Action? Changed;
    Task ConnectAsync();
    Task<MediaSnapshot> ReadAsync();
    Task TogglePlayPauseAsync();
    Task NextAsync();
    Task PreviousAsync();
}

public interface IPlatform
{
    string Name { get; }
    bool SupportsDeviceLocation { get; }
    bool SupportsClickThrough { get; }
    bool SupportsForegroundDetection { get; }

    void ApplyWindowEffects(Window window);
    void SetClickThrough(Window window, bool enabled);
    Point? GetCursorPosition();
    bool IsPointerButtonDown();
    bool IsForegroundFullscreen(Window window);

    void SetAutoStart(bool enabled);
    DeviceStatus ReadDeviceStatus();
    IAudioCapture CreateAudioCapture();
    IMediaBackend CreateMediaBackend();
    Bitmap? GetFileIcon(string path);
}
