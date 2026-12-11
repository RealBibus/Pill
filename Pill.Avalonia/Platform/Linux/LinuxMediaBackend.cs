using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Pill.Avalonia.Platform;

public sealed class LinuxMediaBackend : IMediaBackend
{
    private const string MprisPrefix = "org.mpris.MediaPlayer2.";
    private const string ObjectPath = "/org/mpris/MediaPlayer2";
    private const string PlayerInterface = "org.mpris.MediaPlayer2.Player";

    private static readonly Regex NameRegex = new("['\"]([^'\"]+)['\"]", RegexOptions.Compiled);
    private static readonly Regex TitleRegex = new(@"'xesam:title':\s*<'(.*?)'>", RegexOptions.Compiled);
    private static readonly Regex ArtistRegex = new(@"'xesam:artist':\s*<\[(.*?)\]>", RegexOptions.Compiled);
    private static readonly Regex AlbumRegex = new(@"'xesam:album':\s*<'(.*?)'>", RegexOptions.Compiled);
    private static readonly Regex ArtRegex = new(@"'mpris:artUrl':\s*<'(.*?)'>", RegexOptions.Compiled);
    private static readonly Regex LengthRegex = new(@"'mpris:length':\s*<int64\s+(\d+)>", RegexOptions.Compiled);
    private static readonly Regex StringRegex = new("['\"](.*?)['\"]", RegexOptions.Compiled);
    private static readonly Regex StatusRegex = new("'([A-Za-z]+)'", RegexOptions.Compiled);
    private static readonly Regex Int64Regex = new(@"int64\s+(\d+)", RegexOptions.Compiled);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private string? _player;
    private string? _coverKey;

    public event Action? Changed;

    public LinuxMediaBackend()
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Pill/1.0");
    }

    public Task ConnectAsync() => Task.CompletedTask;

    public async Task<MediaSnapshot> ReadAsync()
    {
        try
        {
            string? player = await ResolvePlayerAsync();
            if (player is null) return Empty();

            string? status = await GetPropertyAsync(player, "PlaybackStatus");
            bool playing = status is not null &&
                           status.IndexOf("Playing", StringComparison.OrdinalIgnoreCase) >= 0;

            string? metadata = await GetPropertyAsync(player, "Metadata");
            if (metadata is null) return Empty();
            string positionText = await GetPropertyAsync(player, "Position") ?? "";
            Match positionMatch = Int64Regex.Match(positionText);
            TimeSpan position = positionMatch.Success
                ? TimeSpan.FromMilliseconds(long.Parse(positionMatch.Groups[1].Value) / 1000d)
                : TimeSpan.Zero;

            string title = Unescape(MatchGroup(TitleRegex, metadata)) ?? "";
            string artist = Unescape(FirstString(ArtistRegex, metadata)) ?? "";
            string album = Unescape(MatchGroup(AlbumRegex, metadata)) ?? "";
            string artUrl = Unescape(MatchGroup(ArtRegex, metadata)) ?? "";

            TimeSpan duration = TimeSpan.Zero;
            Match lengthMatch = LengthRegex.Match(metadata);
            if (lengthMatch.Success && long.TryParse(lengthMatch.Groups[1].Value, out long microseconds))
                duration = TimeSpan.FromMilliseconds(microseconds / 1000d);

            if (position > duration && duration > TimeSpan.Zero) position = duration;
            if (string.IsNullOrWhiteSpace(title)) title = "Unknown track";
            if (string.IsNullOrWhiteSpace(artist)) artist = "Unknown artist";

            string? coverKey = null;
            byte[]? coverBytes = null;
            string key = player + "|" + title + "|" + artist + "|" + artUrl;
            if (!string.Equals(_coverKey, key, StringComparison.Ordinal))
            {
                byte[]? bytes = await LoadCoverAsync(artUrl);
                if (bytes is not null)
                {
                    _coverKey = key;
                    coverKey = key;
                    coverBytes = bytes;
                }
            }

            return new MediaSnapshot(title, artist, album, FriendlySource(player), playing,
                true, true, true, true, position, duration, coverKey, coverBytes);
        }
        catch
        {
            return Empty();
        }
    }

    private static MediaSnapshot Empty() => new(
        "Nothing playing", "Start Spotify, a browser or Yandex Music", "", "SYSTEM PLAYER",
        false, true, true, true, true, TimeSpan.Zero, TimeSpan.Zero, null, null);

    private async Task<string?> ResolvePlayerAsync()
    {
        if (_player is not null)
        {
            string? status = await GetPropertyAsync(_player, "PlaybackStatus");
            if (status is not null) return _player;
            _player = null;
        }

        string? list = await RunAsync("gdbus",
            "call --session --dest org.freedesktop.DBus --object-path /org/freedesktop/DBus " +
            "--method org.freedesktop.DBus.ListNames");
        if (string.IsNullOrWhiteSpace(list)) return null;

        var players = new List<string>();
        foreach (Match match in NameRegex.Matches(list))
        {
            string name = match.Groups[1].Value;
            if (name.StartsWith(MprisPrefix, StringComparison.Ordinal)) players.Add(name);
        }
        if (players.Count == 0) return null;

        string? best = null;
        foreach (string player in players)
        {
            string? status = await GetPropertyAsync(player, "PlaybackStatus");
            if (status is null) continue;
            if (best is null) best = player;
            if (status.IndexOf("Playing", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                best = player;
                break;
            }
        }

        _player = best;
        return _player;
    }

    private Task<string?> GetPropertyAsync(string player, string property)
        => RunAsync("gdbus",
            "call --session --dest " + player + " --object-path " + ObjectPath +
            " --method org.freedesktop.DBus.Properties.Get " + PlayerInterface + " " + property);

    private Task<string?> CallAsync(string method)
    {
        string player = _player ?? "";
        if (string.IsNullOrWhiteSpace(player)) return Task.FromResult<string?>(null);
        return RunAsync("gdbus",
            "call --session --dest " + player + " --object-path " + ObjectPath +
            " --method " + method);
    }

    private static async Task<string?> RunAsync(string file, string arguments)
    {
        try
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using Process? process = Process.Start(info);
            if (process is null) return null;

            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch
            {
                try { process.Kill(true); } catch { }
                return null;
            }

            string text = await output.ConfigureAwait(false);
            await error.ConfigureAwait(false);
            return process.ExitCode == 0 ? text : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<byte[]?> LoadCoverAsync(string artUrl)
    {
        if (string.IsNullOrWhiteSpace(artUrl)) return null;
        try
        {
            if (artUrl.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                string path = new Uri(artUrl).LocalPath;
                return File.Exists(path) ? await File.ReadAllBytesAsync(path).ConfigureAwait(false) : null;
            }
            if (artUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                artUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return await _http.GetByteArrayAsync(artUrl).ConfigureAwait(false);
            }
        }
        catch { }
        return null;
    }

    private static string? MatchGroup(Regex regex, string text)
    {
        Match match = regex.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? FirstString(Regex regex, string text)
    {
        string? group = MatchGroup(regex, text);
        if (group is null) return null;
        Match match = StringRegex.Match(group);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? Unescape(string? value)
        => value?.Replace("\\'", "'").Replace("\\\\", "\\");

    private static string FriendlySource(string player)
    {
        string name = player.StartsWith(MprisPrefix, StringComparison.Ordinal)
            ? player.Substring(MprisPrefix.Length)
            : player;
        int dot = name.IndexOf('.');
        if (dot > 0) name = name.Substring(0, dot);
        name = name.ToLowerInvariant();

        if (name.Contains("spotify")) return "SPOTIFY";
        if (name.Contains("yandex")) return "YANDEX MUSIC";
        if (name.Contains("firefox")) return "FIREFOX";
        if (name.Contains("chromium") || name.Contains("chrome")) return "CHROME";
        if (name.Contains("vlc")) return "VLC";
        if (name.Contains("mpv")) return "MPV";
        if (name.Contains("rhythmbox")) return "RHYTHMBOX";
        if (name.Contains("amberol")) return "AMBEROL";
        if (name.Contains("elisa")) return "ELISA";
        if (name.Contains("strawberry")) return "STRAWBERRY";
        if (name.Contains("audacious")) return "AUDACIOUS";
        return name.Length == 0 ? "SYSTEM PLAYER" : name.ToUpperInvariant();
    }

    public async Task TogglePlayPauseAsync()
    {
        await CallAsync(PlayerInterface + ".PlayPause").ConfigureAwait(false);
        Changed?.Invoke();
    }

    public async Task NextAsync()
    {
        await CallAsync(PlayerInterface + ".Next").ConfigureAwait(false);
        Changed?.Invoke();
    }

    public async Task PreviousAsync()
    {
        await CallAsync(PlayerInterface + ".Previous").ConfigureAwait(false);
        Changed?.Invoke();
    }

    public void Dispose() => _http.Dispose();
}
