using System;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Pill.Avalonia.Models;
using Pill.Avalonia.Platform;

namespace Pill.Avalonia.Services;

public sealed class MediaService : ObservableObject, IDisposable
{
    private readonly IMediaBackend _backend;
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _timelineTimer;
    private bool _disposed;
    private bool _paused;
    private int _version;

    private TimeSpan _position;
    private TimeSpan _duration;
    private TimeSpan _reported;
    private DateTime _stamp = DateTime.UtcNow;
    private bool _primed;
    private string? _coverKey;

    private string _title = "Nothing playing";
    private string _artist = "Hover or click the island";
    private string _album = "";
    private string _source = "SYSTEM PLAYER";
    private Bitmap? _cover;
    private bool _isPlaying;
    private bool _canPlay = true;
    private bool _canPause = true;
    private bool _canNext = true;
    private bool _canPrevious = true;

    public string Title { get => _title; private set => Set(ref _title, value); }
    public string Artist { get => _artist; private set => Set(ref _artist, value); }
    public string Album { get => _album; private set => Set(ref _album, value); }
    public string Source { get => _source; private set => Set(ref _source, value); }
    public Bitmap? Cover { get => _cover; private set => Set(ref _cover, value); }
    public bool IsPlaying { get => _isPlaying; private set => Set(ref _isPlaying, value); }
    public bool CanPlay { get => _canPlay; private set => Set(ref _canPlay, value); }
    public bool CanPause { get => _canPause; private set => Set(ref _canPause, value); }
    public bool CanNext { get => _canNext; private set => Set(ref _canNext, value); }
    public bool CanPrevious { get => _canPrevious; private set => Set(ref _canPrevious, value); }

    public double Progress => _duration > TimeSpan.Zero
        ? Math.Clamp(_position.TotalSeconds / _duration.TotalSeconds, 0d, 1d)
        : 0d;
    public string PositionText => FormatTime(_position);
    public string DurationText => FormatTime(_duration);

    public MediaService(IMediaBackend backend)
    {
        _backend = backend;
        _backend.Changed += OnBackendChanged;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pollTimer.Tick += (_, _) => Refresh();

        _timelineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timelineTimer.Tick += (_, _) => UpdateTimeline();
    }

    private void OnBackendChanged()
    {
        if (!_paused && !_disposed) Refresh();
    }

    public async Task StartAsync()
    {
        await _backend.ConnectAsync().ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_disposed) return;
            _pollTimer.Start();
            _timelineTimer.Start();
            Refresh();
        });
    }

    public void SetPaused(bool paused)
    {
        if (_disposed || _paused == paused) return;
        _paused = paused;
        if (paused)
        {
            _pollTimer.Stop();
            _timelineTimer.Stop();
        }
        else
        {
            _pollTimer.Start();
            _timelineTimer.Start();
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_disposed || _paused) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_disposed || _paused) return;
        int version = ++_version;
        MediaSnapshot snapshot;
        try
        {
            snapshot = await _backend.ReadAsync().ConfigureAwait(false);
        }
        catch
        {
            return;
        }

        if (_disposed || version != _version) return;
        await Dispatcher.UIThread.InvokeAsync(() => Apply(snapshot));
    }

    private void Apply(MediaSnapshot snapshot)
    {
        if (_disposed) return;

        if (!string.Equals(Title, snapshot.Title, StringComparison.Ordinal))
        {
            _primed = false;
        }

        Title = snapshot.Title;
        Artist = snapshot.Artist;
        Album = snapshot.Album;
        Source = snapshot.Source;
        IsPlaying = snapshot.IsPlaying;
        CanPlay = snapshot.CanPlay;
        CanPause = snapshot.CanPause;
        CanNext = snapshot.CanNext;
        CanPrevious = snapshot.CanPrevious;

        if (snapshot.CoverKey is not null &&
            !string.Equals(snapshot.CoverKey, _coverKey, StringComparison.Ordinal) &&
            snapshot.CoverBytes is not null)
        {
            _coverKey = snapshot.CoverKey;
            Bitmap? decoded = ImageUtil.Decode(snapshot.CoverBytes);
            if (decoded is not null) Cover = decoded;
        }
        else if (string.Equals(snapshot.Title, "Nothing playing", StringComparison.Ordinal))
        {
            _coverKey = null;
            Cover = null;
        }

        _reported = snapshot.Position;
        _stamp = DateTime.UtcNow;
        _duration = snapshot.Duration;
        if (!_primed)
        {
            _position = snapshot.Position;
            _primed = true;
        }
        else
        {
            _position = Clamp(snapshot.Position);
        }

        RaiseProgress();
    }

    private void UpdateTimeline()
    {
        if (_disposed || _paused) return;
        TimeSpan expected = _reported + (IsPlaying ? DateTime.UtcNow - _stamp : TimeSpan.Zero);
        _position = Clamp(expected);
        RaiseProgress();
    }

    private TimeSpan Clamp(TimeSpan value)
    {
        if (value < TimeSpan.Zero) return TimeSpan.Zero;
        if (_duration > TimeSpan.Zero && value > _duration) return _duration;
        return value;
    }

    private void RaiseProgress()
    {
        Raise(nameof(Progress));
        Raise(nameof(PositionText));
        Raise(nameof(DurationText));
    }

    private static string FormatTime(TimeSpan value) => value.TotalHours >= 1
        ? $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}"
        : $"{value.Minutes}:{value.Seconds:00}";

    public async Task TogglePlayPauseAsync()
    {
        try { await _backend.TogglePlayPauseAsync().ConfigureAwait(false); } catch { }
        Refresh();
    }

    public async Task NextAsync()
    {
        try { await _backend.NextAsync().ConfigureAwait(false); } catch { }
        Refresh();
    }

    public async Task PreviousAsync()
    {
        try { await _backend.PreviousAsync().ConfigureAwait(false); } catch { }
        Refresh();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _version++;
        _pollTimer.Stop();
        _timelineTimer.Stop();
        _backend.Changed -= OnBackendChanged;
        _backend.Dispose();
        Cover?.Dispose();
        Cover = null;
    }
}
