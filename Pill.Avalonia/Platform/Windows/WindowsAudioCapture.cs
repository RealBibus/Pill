#if WINDOWS
using System;
using System.Collections.Generic;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Pill.Avalonia.Platform;

public sealed class WindowsAudioCapture : IAudioCapture
{
    private WasapiLoopbackCapture? _capture;
    private MMDeviceEnumerator? _enumerator;
    private bool _running;
    private string _deviceName = "";

    public event Action<float[], int>? SamplesAvailable;

    public bool IsRunning => _running;
    public string DeviceName => _deviceName;

    public bool Start()
    {
        if (_running) return true;
        try
        {
            _enumerator ??= new MMDeviceEnumerator();
            var candidates = new List<MMDevice>();

            try
            {
                candidates.Add(_enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia));
            }
            catch { }

            foreach (MMDevice device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                bool exists = false;
                foreach (MMDevice candidate in candidates)
                {
                    if (string.Equals(candidate.ID, device.ID, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) candidates.Add(device);
            }

            foreach (MMDevice device in candidates)
            {
                try
                {
                    var capture = new WasapiLoopbackCapture(device);
                    capture.DataAvailable += OnDataAvailable;
                    capture.StartRecording();
                    _capture = capture;
                    _deviceName = device.FriendlyName ?? "Output device";
                    _running = true;
                    return true;
                }
                catch { }
            }
        }
        catch { }

        _running = false;
        return false;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        WasapiLoopbackCapture? capture = _capture;
        if (capture is null || e.BytesRecorded <= 0) return;

        WaveFormat format = capture.WaveFormat;
        int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
        int frameSize = bytesPerSample * Math.Max(1, format.Channels);
        bool isFloat = format.BitsPerSample == 32 && format.Encoding == WaveFormatEncoding.IeeeFloat;
        int limit = Math.Min(e.BytesRecorded, e.Buffer.Length);
        if (frameSize <= 0) return;

        int frames = limit / frameSize;
        if (frames <= 0) return;
        var mono = new float[frames];

        for (int frame = 0; frame < frames; frame++)
        {
            int offset = frame * frameSize;
            double sum = 0;
            for (int channel = 0; channel < format.Channels; channel++)
                sum += ReadSample(e.Buffer, offset + channel * bytesPerSample, bytesPerSample, isFloat);
            mono[frame] = (float)(sum / Math.Max(1, format.Channels));
        }

        SamplesAvailable?.Invoke(mono, format.SampleRate);
    }

    private static double ReadSample(byte[] buffer, int offset, int bytesPerSample, bool isFloat)
    {
        if (isFloat && offset + 4 <= buffer.Length)
            return BitConverter.ToSingle(buffer, offset);

        return bytesPerSample switch
        {
            1 => offset < buffer.Length ? (buffer[offset] - 128) / 128d : 0d,
            2 => offset + 2 <= buffer.Length ? BitConverter.ToInt16(buffer, offset) / 32768d : 0d,
            3 => offset + 3 <= buffer.Length ? Read24(buffer, offset) : 0d,
            4 => offset + 4 <= buffer.Length ? BitConverter.ToInt32(buffer, offset) / 2147483648d : 0d,
            _ => 0d
        };
    }

    private static double Read24(byte[] buffer, int offset)
    {
        int value = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
        if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
        return value / 8388608d;
    }

    public void Stop()
    {
        var capture = _capture;
        _capture = null;
        if (capture is not null)
        {
            try
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.StopRecording();
                capture.Dispose();
            }
            catch { }
        }
        _running = false;
    }

    public void Dispose()
    {
        Stop();
        _enumerator?.Dispose();
        _enumerator = null;
    }
}
#endif
