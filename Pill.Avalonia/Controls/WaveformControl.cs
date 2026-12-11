using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Pill.Avalonia.Services;

namespace Pill.Avalonia.Controls;

public sealed class WaveformControl : Control
{
    public static readonly StyledProperty<AudioEqualizer?> AudioSourceProperty =
        AvaloniaProperty.Register<WaveformControl, AudioEqualizer?>(nameof(AudioSource));

    public static readonly StyledProperty<bool> RenderEnabledProperty =
        AvaloniaProperty.Register<WaveformControl, bool>(nameof(RenderEnabled));

    private readonly float[] _buffer = new float[AudioEqualizer.WaveformLength];
    private readonly Point[] _points = new Point[AudioEqualizer.WaveformLength];
    private readonly DispatcherTimer _timer;
    private readonly Pen _linePen;
    private double _visiblePeak = 0.06;
    private double _frameMs = 16.7;

    static WaveformControl()
    {
        AffectsRender<WaveformControl>(AudioSourceProperty, RenderEnabledProperty);
    }

    public WaveformControl()
    {
        ClipToBounds = true;
        _linePen = new Pen(new SolidColorBrush(Color.FromArgb(235, 232, 238, 245)), 1.4)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => InvalidateVisual();
        AttachedToVisualTree += (_, _) => UpdateTimer();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    public AudioEqualizer? AudioSource
    {
        get => GetValue(AudioSourceProperty);
        set => SetValue(AudioSourceProperty, value);
    }

    public bool RenderEnabled
    {
        get => GetValue(RenderEnabledProperty);
        set => SetValue(RenderEnabledProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RenderEnabledProperty || change.Property == IsVisibleProperty)
            UpdateTimer();
    }

    private void UpdateTimer()
    {
        if (RenderEnabled && IsVisible && VisualRoot is not null) _timer.Start();
        else _timer.Stop();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        AudioEqualizer? audio = AudioSource;
        double width = Bounds.Width;
        double height = Bounds.Height;
        if (audio is null || width <= 0 || height <= 0) return;

        audio.CopyWaveform(_buffer);

        float max = 0;
        for (int i = 0; i < _buffer.Length; i++)
            max = Math.Max(max, Math.Abs(_buffer[i]));

        _visiblePeak = Math.Max(max, _visiblePeak * Math.Pow(0.965, _frameMs / 16.7));
        double scale = height * 0.42 / Math.Max(_visiblePeak, 0.02);
        double center = height / 2;

        for (int i = 0; i < _buffer.Length; i++)
        {
            double x = (double)i / (_buffer.Length - 1) * width;
            _points[i] = new Point(x, center - _buffer[i] * scale);
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext geometryContext = geometry.Open())
        {
            geometryContext.BeginFigure(_points[0], false);
            for (int i = 1; i < _points.Length; i++)
                geometryContext.LineTo(_points[i]);
            geometryContext.EndFigure(false);
        }

        context.DrawGeometry(null, _linePen, geometry);
    }
}
