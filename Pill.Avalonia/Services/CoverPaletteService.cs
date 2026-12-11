using System;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Pill.Avalonia.Services;

public static class ImageUtil
{
    public static WriteableBitmap? Decode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            return WriteableBitmap.Decode(stream);
        }
        catch
        {
            return null;
        }
    }
}

public static class CoverPaletteService
{
    private const int SampleSize = 64;
    private const int HueBins = 36;
    private const double TwoPi = Math.PI * 2;

    public static Color FromCover(Bitmap? cover)
    {
        if (cover is null || cover.PixelSize.Width < 8 || cover.PixelSize.Height < 8)
            return AmbientColorService.BaseAccent;

        if (cover is not WriteableBitmap writeable) return AmbientColorService.BaseAccent;

        try
        {
            using var locked = writeable.Lock();
            int width = locked.Size.Width;
            int height = locked.Size.Height;
            int stride = locked.RowBytes;
            int stepX = Math.Max(1, width / SampleSize);
            int stepY = Math.Max(1, height / SampleSize);
            bool bgra = locked.Format == PixelFormat.Bgra8888;
            bool rgba = locked.Format == PixelFormat.Rgba8888;
            if (!bgra && !rgba) return AmbientColorService.BaseAccent;

            var weight = new double[HueBins];
            var sinSum = new double[HueBins];
            var cosSum = new double[HueBins];
            var saturationSum = new double[HueBins];
            var count = new int[HueBins];

            int samples = 0;
            int blackish = 0;
            int colored = 0;
            double brightnessSum = 0;

            unsafe
            {
                byte* basePtr = (byte*)locked.Address;
                for (int y = 0; y < height; y += stepY)
                {
                    byte* row = basePtr + y * stride;
                    for (int x = 0; x < width; x += stepX)
                    {
                        byte* pixel = row + x * 4;
                        byte blue = bgra ? pixel[0] : pixel[2];
                        byte green = pixel[1];
                        byte red = bgra ? pixel[2] : pixel[0];
                        byte alpha = pixel[3];
                        if (alpha < 128) continue;

                        samples++;
                        double maxChannel = Math.Max(Math.Max(red, green), blue) / 255.0;
                        if (maxChannel < 0.16)
                        {
                            blackish++;
                            continue;
                        }

                        ToHsl(red, green, blue, out double hue, out double saturation, out double lightness);
                        if (lightness < 0.08 || lightness > 0.94 || saturation < 0.10) continue;

                        colored++;
                        brightnessSum += maxChannel;

                        int bin = (int)(hue * HueBins) % HueBins;
                        double value = Math.Pow(saturation, 1.4) * (0.55 + lightness * 0.45);
                        double angle = hue * TwoPi;

                        weight[bin] += value;
                        sinSum[bin] += Math.Sin(angle) * value;
                        cosSum[bin] += Math.Cos(angle) * value;
                        saturationSum[bin] += saturation;
                        count[bin]++;
                    }
                }
            }

            if (samples == 0 || colored == 0) return AmbientColorService.BaseAccent;

            // A dark or black cover carries no real colour: the few dim tinted
            // pixels that survive the filter are compression noise and would
            // win the histogram, producing a random accent on a black cover.
            if (colored < samples * 0.12 || blackish > samples * 0.75) return AmbientColorService.BaseAccent;
            if (brightnessSum / colored < 0.18) return AmbientColorService.BaseAccent;

            var smoothed = new double[HueBins];
            for (int i = 0; i < HueBins; i++)
            {
                smoothed[i] =
                    weight[(i - 2 + HueBins) % HueBins] * 0.10 +
                    weight[(i - 1 + HueBins) % HueBins] * 0.22 +
                    weight[i] * 0.36 +
                    weight[(i + 1) % HueBins] * 0.22 +
                    weight[(i + 2) % HueBins] * 0.10;
            }

            int dominant = 0;
            for (int i = 1; i < HueBins; i++)
                if (smoothed[i] > smoothed[dominant]) dominant = i;

            double sin = 0;
            double cos = 0;
            double saturationTotal = 0;
            int mixedCount = 0;

            for (int offset = -12; offset <= 12; offset++)
            {
                int bin = (dominant + offset + HueBins) % HueBins;
                sin += sinSum[bin];
                cos += cosSum[bin];
                saturationTotal += saturationSum[bin];
                mixedCount += count[bin];
            }

            if (mixedCount == 0 || Math.Sqrt(sin * sin + cos * cos) < 0.0001)
                return AmbientColorService.BaseAccent;

            double mixedHue = Math.Atan2(sin, cos) / TwoPi;
            if (mixedHue < 0) mixedHue += 1;

            double averageSaturation = saturationTotal / mixedCount;
            double finalSaturation = Math.Clamp(Math.Max(averageSaturation * 1.08, 0.62), 0.62, 0.88);
            return AmbientColorService.FromHsl(mixedHue, finalSaturation, 0.52);
        }
        catch
        {
            return AmbientColorService.BaseAccent;
        }
    }

    private static void ToHsl(byte r8, byte g8, byte b8,
        out double hue, out double saturation, out double lightness)
    {
        double r = r8 / 255.0;
        double g = g8 / 255.0;
        double b = b8 / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        lightness = (max + min) / 2;

        if (delta <= 0)
        {
            hue = 0;
            saturation = 0;
            return;
        }

        saturation = lightness <= 0.5
            ? delta / (max + min)
            : delta / (2 - max - min);

        if (max == r)
            hue = ((g - b) / delta + (g < b ? 6 : 0)) / 6;
        else if (max == g)
            hue = ((b - r) / delta + 2) / 6;
        else
            hue = ((r - g) / delta + 4) / 6;
    }
}
