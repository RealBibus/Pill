using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using NAudio.Dsp;
using Pill.Avalonia.Models;
using Pill.Avalonia.Platform;

namespace Pill.Avalonia.Services;

public sealed class AudioEqualizer : ObservableObject, IDisposable
{
    public const int BandCount = 7;
    public const int WaveformLength = 128;

    private const int FftPower = 10;
    private const int FftSize = 1 << FftPower;
    private const int FrameMs = 50;
    private static readonly double[] BandEdges = { 30, 90, 220, 500, 1200, 3000, 7000, 16000 };

    private readonly object _sync = new();
    private readonly DispatcherTimer _frameTimer;
    private readonly DispatcherTimer _retryTimer;
    private readonly float[] _raw = new float[BandCount];
    private readonly float[] _smooth = new float[BandCount];
    private readonly float[] _waveform = new float[WaveformLength];
    private readonly float[] _samples = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly float[] _window = new float[FftSize];

    private IAudioCapture? _capture;
    private int _sampleCount;
    private int _waveIndex;
    private int _frameCounter;
    private int _sampleRate = 44100;
    private double _phase;
    private float _peak = 0.05f;
    private volatile float _signalPeak;
    private bool _disposed;
    private bool _isActive;
    private bool _paused;
    private bool _renderingEnabled;
    private string _status = "WAITING FOR AUDIO";
    private string _deviceName = "";

    public double Sensitivity { get; set; } = 1d;
    public double WaveformGain { get; set; } = 1d;

    public ObservableCollection<double> Levels { get; } = new(Enumerable.Repeat(0.04d, BandCount));

    public bool IsActive { get => _isActive; private set => Set(ref _isActive, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string DeviceName { get => _deviceName; private set => Set(ref _deviceName, value); }

    public AudioEqualizer()
    {
        for (int i = 0; i < FftSize; i++)
            _window[i] = 0.5f * (1f - (float)Math.Cos(2 * Math.PI * i / (FftSize - 1)));

        _frameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FrameMs) };
        _frameTimer.Tick += (_, _) => UpdateLevels();

        _retryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _retryTimer.Tick += (_, _) => { if (!_paused && !IsActive) Start(); };
    }

    public void SetRenderingEnabled(bool enabled)
    {
        if (_disposed || _renderingEnabled == enabled) return;
        _renderingEnabled = enabled;
        if (enabled)
        {
            _frameTimer.Start();
            if (!_paused) Start();
        }
        else
        {
            _frameTimer.Stop();
            _retryTimer.Stop();
            if (!_paused)
            {
                StopCapture();
                Status = "IDLE";
            }
        }
    }

    public void SetPaused(bool paused)
    {
        if (_disposed || _paused == paused) return;
        _paused = paused;
        if (paused)
        {
            _retryTimer.Stop();
            StopCapture();
            Status = "PAUSED";
        }
        else
        {
            Status = "WAITING FOR AUDIO";
            if (_renderingEnabled && !IsActive) Start();
        }
    }

    public void Start()
    {
        if (_disposed || _paused || !_renderingEnabled || IsActive) return;

        try
        {
            _capture ??= PlatformServices.Current.CreateAudioCapture();
            _capture.SamplesAvailable -= OnSamples;
            _capture.SamplesAvailable += OnSamples;

            if (_capture.Start())
            {
                _retryTimer.Stop();
                DeviceName = _capture.DeviceName;
                Status = "LIVE";
                IsActive = true;
                return;
            }

            Status = "NO OUTPUT DEVICE";
        }
        catch
        {
            Status = "CAPTURE UNAVAILABLE";
        }

        IsActive = false;
        _retryTimer.Start();
    }

    private void StopCapture()
    {
        IAudioCapture? capture = _capture;
        if (capture is null) return;
        try
        {
            capture.SamplesAvailable -= OnSamples;
            capture.Stop();
        }
        catch { }
        IsActive = false;
    }

    private void OnSamples(float[] samples, int sampleRate)
    {
        if (_disposed || samples.Length == 0) return;
        _sampleRate = Math.Max(8000, sampleRate);
        int downsample = Math.Max(1, _sampleRate / 20000);
        float framePeak = 0;

        for (int i = 0; i < samples.Length; i++)
        {
            float sample = samples[i];
            float abs = Math.Abs(sample);
            if (abs > framePeak) framePeak = abs;

            _samples[_sampleCount++] = sample;
            if (_sampleCount == FftSize)
            {
                Analyze(_sampleRate);
                _sampleCount = 0;
            }

            if (_frameCounter++ % downsample == 0)
            {
                lock (_sync)
                {
                    _waveIndex = (_waveIndex + 1) % WaveformLength;
                    _waveform[_waveIndex] = sample;
                }
            }
        }

        _signalPeak = Math.Max(_signalPeak * 0.97f, framePeak);
    }

    private void Analyze(int sampleRate)
    {
        for (int i = 0; i < FftSize; i++)
        {
            _fft[i].X = _samples[i] * _window[i];
            _fft[i].Y = 0;
        }

        FastFourierTransform.FFT(true, FftPower, _fft);

        double hzPerBin = (double)sampleRate / FftSize;
        int maxBin = FftSize / 2;

        lock (_sync)
        {
            for (int band = 0; band < BandCount; band++)
            {
                int from = Math.Max(1, (int)(BandEdges[band] / hzPerBin));
                int to = Math.Min(maxBin, Math.Max(from + 1, (int)(BandEdges[band + 1] / hzPerBin)));
                double peakInBand = 0;

                for (int bin = from; bin < to; bin++)
                {
                    double magnitude = Math.Sqrt(_fft[bin].X * _fft[bin].X + _fft[bin].Y * _fft[bin].Y);
                    if (magnitude > peakInBand) peakInBand = magnitude;
                }

                _peak = Math.Max(_peak * 0.997f, (float)peakInBand);
                float level = (float)Math.Clamp(peakInBand / Math.Max(_peak, 0.008d) * Sensitivity, 0d, 1d);
                _raw[band] = Math.Max(level, _raw[band] * 0.9f);
            }
        }
    }

    private void UpdateLevels()
    {
        if (_disposed || !_renderingEnabled) return;

        _phase += FrameMs / 16.7;
        double decay = Math.Pow(0.975, FrameMs / 24d);
        double attack = 1d - Math.Pow(1d - 0.45, FrameMs / 24d);
        double release = 1d - Math.Pow(1d - 0.14, FrameMs / 24d);

        lock (_sync)
        {
            bool quiet = !IsActive || _signalPeak < 0.003f;
            _signalPeak *= 0.92f;
            for (int i = 0; i < BandCount; i++)
            {
                double target;
                if (!IsActive)
                    target = 0.05 + 0.03 * Math.Sin(_phase * 0.1 + i * 0.8);
                else if (quiet)
                    target = Math.Max(_raw[i], 0.04 + 0.02 * (0.5 + 0.5 * Math.Sin(_phase * 0.07 + i * 0.7)));
                else
                    target = _raw[i];

                if (IsActive) _raw[i] *= (float)decay;

                float k = (float)(target > _smooth[i] ? attack : release);
                _smooth[i] += (float)(target - _smooth[i]) * k;
                Levels[i] = Math.Clamp(_smooth[i], 0.035d, 1d);
            }
        }
    }

    public void CopyWaveform(float[] destination)
    {
        if (destination.Length < WaveformLength) return;
        bool quiet = !IsActive || _signalPeak < 0.003f;
        float idle = !IsActive
            ? (float)(0.035 + 0.02 * (0.5 + 0.5 * Math.Sin(_phase * 0.08)))
            : 0.014f;

        lock (_sync)
        {
            for (int i = 0; i < WaveformLength; i++)
            {
                float value = quiet
                    ? (float)(idle * Math.Sin(i * 0.22 + _phase * 0.09))
                    : _waveform[(_waveIndex + 1 + i) % WaveformLength];
                destination[i] = (float)Math.Clamp(value * WaveformGain, -1f, 1f);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _frameTimer.Stop();
        _retryTimer.Stop();
        StopCapture();
        _capture?.Dispose();
        _capture = null;
        IsActive = false;
    }
}
