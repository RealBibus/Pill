using System;
using System.IO;
using System.Text.Json;

namespace Pill.Avalonia.Services;

public sealed class AppSettings
{
    public bool AmbientColorEnabled { get; set; }
    public bool AutoStart { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public string UpdateChannel { get; set; } = "beta";
    public bool AutoExpand { get; set; } = true;
    public int AutoHideMs { get; set; } = 180;
    public double EqualizerGain { get; set; } = 1.0;
    public double WaveformGain { get; set; } = 1.0;
    public long ListeningSeconds { get; set; }
    public string WeatherCity { get; set; } = "";
    public string WeatherCountry { get; set; } = "";
    public string WeatherUnit { get; set; } = "C";
    public bool UseDeviceLocation { get; set; }
    public bool HideInGames { get; set; } = true;
}

public static class SettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DirectoryPath => Path.Combine(DataDirectory, "Pill");

    public static string FilePath => Path.Combine(DirectoryPath, "settings.json");

    public static string DataDirectory
    {
        get
        {
            string? overridePath = Environment.GetEnvironmentVariable("PILL_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overridePath)) return overridePath;

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local)) return local;

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".local", "share");
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            string json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
        }
        catch { }
    }
}
