using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using Pill.Avalonia.Models;
using Pill.Avalonia.Platform;

namespace Pill.Avalonia.Services;

public sealed class StatusService : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _deviceTimer;
    private readonly Action<long>? _persist;
    private bool _disposed;
    private volatile bool _paused;
    private volatile bool _refreshing;
    private bool _mediaPlaying;
    private DateTime _lastPlayingSignal = DateTime.MinValue;
    private long _lastPersistedSeconds;

    private string _clockText = DateTime.Now.ToString("HH:mm");
    private string _mouseBattery = "—";
    private string _headphonesBattery = "—";
    private string _listeningText = "00:00:00";
    private int _networkBars;

    private long _listeningSeconds;

    public string ClockText { get => _clockText; private set => Set(ref _clockText, value); }
    public string MouseBattery { get => _mouseBattery; private set => Set(ref _mouseBattery, value); }
    public string HeadphonesBattery { get => _headphonesBattery; private set => Set(ref _headphonesBattery, value); }
    public string ListeningText { get => _listeningText; private set => Set(ref _listeningText, value); }
    public int NetworkBars { get => _networkBars; private set => Set(ref _networkBars, value); }

    public StatusService(long initialSeconds = 0, Action<long>? persist = null)
    {
        _persist = persist;
        _listeningSeconds = Math.Max(0, initialSeconds);
        _listeningText = FormatDuration(_listeningSeconds);
        _lastPersistedSeconds = _listeningSeconds;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += OnClockTick;

        _deviceTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _deviceTimer.Tick += (_, _) => RefreshDevicesAsync();
    }

    public void Start()
    {
        if (_disposed || _paused) return;
        ClockText = DateTime.Now.ToString("HH:mm");
        RefreshDevicesAsync();
        _clockTimer.Start();
        _deviceTimer.Start();
    }

    public void SetSuspended(bool suspended)
    {
        if (_disposed || _paused == suspended) return;
        _paused = suspended;
        if (suspended)
        {
            Persist();
            _deviceTimer.Stop();
        }
        else
        {
            RefreshDevicesAsync();
            _deviceTimer.Start();
        }
    }

    private void RefreshDevicesAsync()
    {
        if (_refreshing || _paused) return;
        _refreshing = true;
        _ = Task.Run(() =>
        {
            try
            {
                DeviceStatus status = PlatformServices.Current.ReadDeviceStatus();
                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed) return;
                    MouseBattery = status.MouseBattery;
                    HeadphonesBattery = status.HeadphonesBattery;
                    NetworkBars = status.NetworkBars;
                });
            }
            catch { }
            finally { _refreshing = false; }
        });
    }

    public void UpdateMedia(bool isPlaying, string title)
    {
        if (_disposed) return;
        _mediaPlaying = isPlaying
            && !string.IsNullOrWhiteSpace(title)
            && !string.Equals(title, "Nothing playing", StringComparison.Ordinal);
        if (_mediaPlaying) _lastPlayingSignal = DateTime.UtcNow;
    }

    private void OnClockTick(object? sender, EventArgs e)
    {
        ClockText = DateTime.Now.ToString("HH:mm");
        bool counting = _mediaPlaying ||
                        DateTime.UtcNow - _lastPlayingSignal <= TimeSpan.FromSeconds(8);
        if (!counting) return;

        _listeningSeconds++;
        UpdateListeningText();
        if (_listeningSeconds - _lastPersistedSeconds >= 30) Persist();
    }

    private void UpdateListeningText() => ListeningText = FormatDuration(_listeningSeconds);

    private static string FormatDuration(long seconds)
    {
        TimeSpan value = TimeSpan.FromSeconds(seconds);
        return $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";
    }

    private void Persist()
    {
        if (_listeningSeconds == _lastPersistedSeconds) return;
        _lastPersistedSeconds = _listeningSeconds;
        _persist?.Invoke(_listeningSeconds);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Persist();
        _clockTimer.Stop();
        _deviceTimer.Stop();
    }
}
