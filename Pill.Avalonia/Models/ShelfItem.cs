using System;
using System.IO;
using Avalonia.Media.Imaging;

namespace Pill.Avalonia.Models;

public sealed class ShelfItem
{
    public ShelfItem(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path) ?? path;
        SizeText = GetSizeText(path);
        IsFolder = Directory.Exists(path);
    }

    public string Path { get; }
    public string Name { get; }
    public string SizeText { get; }
    public bool IsFolder { get; }
    public Bitmap? Icon { get; }

    private static string GetSizeText(string path)
    {
        try
        {
            if (Directory.Exists(path)) return "folder";
            var info = new FileInfo(path);
            return info.Exists ? FormatSize(info.Length) : "file";
        }
        catch
        {
            return "file";
        }
    }

    private static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        int i = 0;
        while (value >= 1024 && i < units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        return i == 0 ? $"{bytes} {units[i]}" : $"{value:0.#} {units[i]}";
    }
}
