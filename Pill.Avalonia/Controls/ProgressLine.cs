using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Pill.Avalonia.Controls;

public sealed class ProgressLine : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ProgressLine, double>(nameof(Value));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<ProgressLine, IBrush?>(nameof(TrackBrush), new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)));

    public static readonly StyledProperty<IBrush?> FillBrushProperty =
        AvaloniaProperty.Register<ProgressLine, IBrush?>(nameof(FillBrush), Brushes.White);

    static ProgressLine()
    {
        AffectsRender<ProgressLine>(ValueProperty, TrackBrushProperty, FillBrushProperty);
    }

    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public IBrush? FillBrush
    {
        get => GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        double radius = Math.Min(height / 2, 2);
        context.DrawRectangle(TrackBrush, null, new Rect(0, 0, width, height), radius, radius);

        double fill = Math.Clamp(Value, 0d, 1d) * width;
        if (fill <= 0) return;
        context.DrawRectangle(FillBrush, null, new Rect(0, 0, fill, height), radius, radius);
    }
}
