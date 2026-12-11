#if WINDOWS
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Pill.Avalonia.Platform;

public sealed class WindowsMediaBackend : IMediaBackend
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _disposed;
    private string? _coverKey;

    public event Action? Changed;

    public async Task ConnectAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (_disposed) return;

            _manager.CurrentSessionChanged += OnManagerChanged;
            _manager.SessionsChanged += OnManagerChanged;
            Attach(_manager.GetCurrentSession());
        }
        catch { }
    }

    private void OnManagerChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        if (_disposed || _manager is null) return;
        Attach(_manager.GetCurrentSession());
        Changed?.Invoke();
    }

    private void Attach(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(_session, session)) return;

        Detach();
        _session = session;
        _coverKey = null;

        if (session is not null)
        {
            session.MediaPropertiesChanged += OnSessionChanged;
            session.PlaybackInfoChanged += OnSessionChanged;
            session.TimelinePropertiesChanged += OnTimelineChanged;
        }
    }

    private void Detach()
    {
        if (_session is null) return;
        _session.MediaPropertiesChanged -= OnSessionChanged;
        _session.PlaybackInfoChanged -= OnSessionChanged;
        _session.TimelinePropertiesChanged -= OnTimelineChanged;
        _session = null;
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        if (!_disposed) Changed?.Invoke();
    }

    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        if (!_disposed) Changed?.Invoke();
    }

    public async Task<MediaSnapshot> ReadAsync()
    {
        GlobalSystemMediaTransportControlsSession? session = _session;
        if (_disposed || session is null) return Empty();

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (_disposed) return Empty();

            string title = string.IsNullOrWhiteSpace(props.Title) ? "Unknown track" : props.Title.Trim();
            string artist = string.IsNullOrWhiteSpace(props.Artist)
                ? (string.IsNullOrWhiteSpace(props.Subtitle) ? "Unknown artist" : props.Subtitle.Trim())
                : props.Artist.Trim();
            string album = props.AlbumTitle ?? "";
            string source = FriendlySource(session.SourceAppUserModelId);

            string? coverKey = null;
            byte[]? coverBytes = null;
            string key = source + "|" + title + "|" + artist + "|" + album;
            if (!string.Equals(_coverKey, key, StringComparison.Ordinal))
            {
                byte[]? bytes = await LoadCoverAsync(props.Thumbnail);
                if (_disposed) return Empty();
                if (bytes is not null)
                {
                    _coverKey = key;
                    coverKey = key;
                    coverBytes = bytes;
                }
            }

            bool playing = false;
            bool canPlay = true, canPause = true, canNext = true, canPrevious = true;
            try
            {
                var info = session.GetPlaybackInfo();
                playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                canPlay = info.Controls.IsPlayEnabled;
                canPause = info.Controls.IsPauseEnabled;
                canNext = info.Controls.IsNextEnabled;
                canPrevious = info.Controls.IsPreviousEnabled;
            }
            catch { }

            TimeSpan position = TimeSpan.Zero;
            TimeSpan duration = TimeSpan.Zero;
            try
            {
                var timeline = session.GetTimelineProperties();
                position = timeline.Position;
                duration = timeline.EndTime - timeline.StartTime;
                if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
            }
            catch { }

            return new MediaSnapshot(title, artist, album, source, playing,
                canPlay, canPause, canNext, canPrevious, position, duration, coverKey, coverBytes);
        }
        catch
        {
            return Empty();
        }
    }

    private static MediaSnapshot Empty() => new(
        "Nothing playing", "Start Spotify, a browser or Yandex Music", "", "SYSTEM PLAYER",
        false, true, true, true, true, TimeSpan.Zero, TimeSpan.Zero, null, null);

    private static async Task<byte[]?> LoadCoverAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null) return null;
        try
        {
            using var stream = await reference.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.AsStream().CopyToAsync(memory);
            return memory.Length == 0 ? null : memory.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static string FriendlySource(string? appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return "SYSTEM PLAYER";
        string id = appUserModelId.ToLowerInvariant();
        if (id.Contains("spotify")) return "SPOTIFY";
        if (id.Contains("yandex")) return "YANDEX MUSIC";
        if (id.Contains("chrome")) return "CHROME";
        if (id.Contains("msedge") || id.Contains("edge")) return "EDGE";
        if (id.Contains("firefox")) return "FIREFOX";
        if (id.Contains("opera")) return "OPERA";
        if (id.Contains("vlc")) return "VLC";
        if (id.Contains("itunes") || id.Contains("apple")) return "iTUNES";
        if (id.Contains("foo_bar") || id.Contains("foobar")) return "FOOBAR2000";
        return "SYSTEM PLAYER";
    }

    public async Task TogglePlayPauseAsync()
    {
        var session = _session;
        if (session is not null)
        {
            try
            {
                if (await session.TryTogglePlayPauseAsync()) return;
            }
            catch { }
        }
        SendMediaKey(0xB3);
    }

    public async Task NextAsync()
    {
        var session = _session;
        if (session is not null)
        {
            try
            {
                if (await session.TrySkipNextAsync()) return;
            }
            catch { }
        }
        SendMediaKey(0xB0);
    }

    public async Task PreviousAsync()
    {
        var session = _session;
        if (session is not null)
        {
            try
            {
                if (await session.TrySkipPreviousAsync()) return;
            }
            catch { }
        }
        SendMediaKey(0xB1);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private static void SendMediaKey(byte virtualKey)
    {
        keybd_event(virtualKey, 0, 0, UIntPtr.Zero);
        keybd_event(virtualKey, 0, 2, UIntPtr.Zero);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnManagerChanged;
            _manager.SessionsChanged -= OnManagerChanged;
        }
        Detach();
    }
}
#endif
