using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Pill.Avalonia.Converters;

public sealed class BoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (parameter is string text && text.Equals("invert", StringComparison.OrdinalIgnoreCase))
            flag = !flag;
        return flag;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && !(parameter is string text && text.Equals("invert", StringComparison.OrdinalIgnoreCase)) == b;
}

public sealed class LevelToHeightConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double level = value is double d ? d : 0d;
        double max = 18d;
        if (parameter is double maxParam) max = maxParam;
        else if (parameter is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            max = parsed;
        return 2.5d + Math.Clamp(level, 0d, 1d) * max;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => global::Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class LevelToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        int level = value is int number ? number : 0;
        int bar = 1;
        if (parameter is string text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            bar = parsed;
        return level >= bar;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => global::Avalonia.Data.BindingOperations.DoNothing;
}

public sealed class ColorToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Color color ? new SolidColorBrush(color) : Brushes.Transparent;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => global::Avalonia.Data.BindingOperations.DoNothing;
}

