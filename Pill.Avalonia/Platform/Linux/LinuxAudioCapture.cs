using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Pill.Avalonia.Platform;

/// <summary>
/// Captures the system output (monitor of the default sink) on Linux.
/// PulseAudio's <c>parec</c> is used first because PipeWire exposes the same
/// pulse protocol, so a single command covers both stacks. PipeWire's native
/// <c>pw-record</c> is the fallback and writes a WAV stream, so its header is
/// skipped before the samples are handed to the analyser.
/// </summary>
public sealed class LinuxAudioCapture : IAudioCapture
{
    private const int SampleRate = 44100;

    private Process? _process;
    private CancellationTokenSource? _cts;
    private bool _running;
    private string _deviceName = "";

    public event Action<float[], int>? SamplesAvailable;

    public bool IsRunning => _running;
    public string DeviceName => _deviceName;

    public bool Start()
    {
        if (_running) return true;

        foreach ((string File, string Arguments) candidate in BuildCandidates())
        {
            Process? process = TryLaunch(candidate.File, candidate.Arguments);
            if (process is null) continue;

            _process = process;
            _deviceName = candidate.File;
            _running = true;
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ReadLoop(process, _cts.Token));
            return true;
        }

        _running = false;
        return false;
    }

    private static IEnumerable<(string File, string Arguments)> BuildCandidates()
    {
        yield return ("parec", "--device=@DEFAULT_MONITOR@ --format=s16le --rate=" + SampleRate +
                            " --channels=1 --latency-msec=40 --client-name=Pill");

        string? sink = ReadDefaultSink();
        if (!string.IsNullOrWhiteSpace(sink))
        {
            yield return ("pw-record", "--playback --target=" + sink + " --format s16 --rate " + SampleRate +
                                " --channels 1 --name Pill -");
        }

        yield return ("parec", "--format=s16le --rate=" + SampleRate +
                            " --channels=1 --latency-msec=40 --client-name=Pill");
    }

    private static string? ReadDefaultSink()
    {
        try
        {
            var info = new ProcessStartInfo("pactl", "get-default-sink")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using Process? process = Process.Start(info);
            if (process is null) return null;

            string text = process.StandardOutput.ReadToEnd().Trim();
            if (!process.WaitForExit(2000)) return null;
            return process.ExitCode == 0 && text.Length > 0 ? text : null;
        }
        catch
        {
            return null;
        }
    }

    private static Process? TryLaunch(string file, string arguments)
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
            return Process.Start(info);
        }
        catch
        {
            return null;
        }
    }

    private async Task ReadLoop(Process process, CancellationToken token)
    {
        try
        {
            Stream stream = process.StandardOutput.BaseStream;
            var buffer = new byte[8192];
            var samples = new float[4096];
            bool headerChecked = false;

            while (!token.IsCancellationRequested)
            {
                int read = await stream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                if (read <= 0) break;

                int offset = 0;
                if (!headerChecked)
                {
                    offset = SkipHeader(buffer, read);
                    headerChecked = true;
                    if (offset >= read) continue;
                }

                int frames = (read - offset) / 2;
                if (frames <= 0) continue;
                if (frames > samples.Length) samples = new float[frames];
                for (int i = 0; i < frames; i++)
                {
                    short value = BitConverter.ToInt16(buffer, offset + i * 2);
                    samples[i] = value / 32768f;
                }
                SamplesAvailable?.Invoke(samples, SampleRate);
            }
        }
        catch
        {
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>
    /// Skips the canonical 44 byte WAV header written by pw-record and returns
    /// the offset of the first raw sample in the buffer.
    /// </summary>
    private static int SkipHeader(byte[] buffer, int length)
    {
        if (length < 12) return 0;
        if (buffer[0] != 'R' || buffer[1] != 'I' || buffer[2] != 'F' || buffer[3] != 'F') return 0;

        int dataOffset = 12;
        while (dataOffset + 8 <= length)
        {
            string id = "" + (char)buffer[dataOffset] + (char)buffer[dataOffset + 1] +
                         (char)buffer[dataOffset + 2] + (char)buffer[dataOffset + 3];
            int size = buffer[dataOffset + 4] | (buffer[dataOffset + 5] << 8) |
                       (buffer[dataOffset + 6] << 16) | (buffer[dataOffset + 7] << 24);
            if (id == "data") return Math.Min(dataOffset + 8, length);
            dataOffset += 8 + size + (size & 1);
        }

        return Math.Min(44, length);
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _cts?.Dispose();
        _cts = null;

        Process? process = _process;
        _process = null;
        if (process is not null)
        {
            try
            {
                if (!process.HasExited) process.Kill(true);
            }
            catch { }
            process.Dispose();
        }
        _running = false;
    }

    public void Dispose() => Stop();
}
