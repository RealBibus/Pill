using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Pill.Avalonia.Platform;

namespace Pill.Avalonia.Services;

public static class InstallerService
{
    private const string AppName = "Pill";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Pill";

    public static string RootDirectory => UpdateConfig.RootDir;

    public static string InstalledExecutable
    {
        get
        {
            CurrentState? state = UpdateManager.Service.ReadCurrent();
            string dir = string.IsNullOrWhiteSpace(state?.Dir) ? "app" : state!.Dir;
            return Path.Combine(RootDirectory, dir, UpdateConfig.ExecutableName);
        }
    }

    public static bool IsInstalled => File.Exists(Path.Combine(RootDirectory, "current.json"));

    public static string CurrentExecutable => Environment.ProcessPath ?? InstalledExecutable;

    /// <summary>
    /// Root of the installation on Linux. The updater derives the same path from
    /// the location of current.json, so both stay in sync.
    /// </summary>
    public static string LinuxRootDirectory
    {
        get
        {
            string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? "";
            if (string.IsNullOrWhiteSpace(dataHome))
                dataHome = Path.Combine(UserHome, ".local", "share");
            return Path.Combine(dataHome, AppName);
        }
    }

    private static string UserHome
        => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static void Install()
    {
        if (!OperatingSystem.IsWindows())
        {
            InstallLinux();
            return;
        }

        string installer = FindInstaller();
        if (File.Exists(installer))
        {
            Launch(installer, "--install");
            return;
        }

        InstallFallback();
    }

    public static void Uninstall()
    {
        if (!OperatingSystem.IsWindows())
        {
            UninstallLinux();
            return;
        }

        string installer = FindInstaller();
        if (File.Exists(installer))
        {
            Launch(installer, "--uninstall");
            return;
        }

        UninstallFallback();
    }

    public static void LaunchInstaller(bool uninstall)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (uninstall) UninstallLinux();
            else InstallLinux();
            return;
        }

        string installer = FindInstaller();
        if (!File.Exists(installer)) return;
        Launch(installer, uninstall ? "--uninstall" : "--install");
    }

    private static string InstallerName()
        => OperatingSystem.IsWindows() ? "Pill.Installer.exe" : "Pill.Installer";

    private static string FindInstaller()
    {
        string local = Path.Combine(AppContext.BaseDirectory, InstallerName());
        if (File.Exists(local)) return local;

        CurrentState? state = UpdateManager.Service.ReadCurrent();
        string dir = string.IsNullOrWhiteSpace(state?.Dir) ? "app" : state!.Dir;
        return Path.Combine(RootDirectory, dir, InstallerName());
    }

    private static void Launch(string installer, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(installer)
            {
                Arguments = arguments,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(installer) ?? AppContext.BaseDirectory
            });
            UpdateManager.ShutdownApp();
        }
        catch { }
    }

    private static void InstallFallback()
    {
        string source = Path.GetDirectoryName(CurrentExecutable) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source)) return;

        string appDir = Path.Combine(RootDirectory, "app");
        Directory.CreateDirectory(appDir);
        CopyTree(source, appDir);

        UpdateManager.Service.WriteCurrent(new CurrentState
        {
            Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0",
            Dir = "app"
        });
        PlatformServices.Current.SetAutoStart(true);
    }

    private static void UninstallFallback()
    {
        PlatformServices.Current.SetAutoStart(false);
        RemoveShortcut();
        RemoveUninstallEntry();

        if (OperatingSystem.IsWindows())
        {
            string batch = Path.Combine(Path.GetTempPath(), "pill-uninstall-" + Guid.NewGuid().ToString("N") + ".cmd");
            File.WriteAllText(batch,
                "@echo off\r\n" +
                "ping -n 4 127.0.0.1 >nul\r\n" +
                "rmdir /s /q \"" + Path.Combine(RootDirectory, "app") + "\" >nul 2>&1\r\n" +
                "del \"" + Path.Combine(RootDirectory, "current.json") + "\" >nul 2>&1\r\n" +
                "del \"" + Path.Combine(RootDirectory, "device.json") + "\" >nul 2>&1\r\n" +
                "del \"%~f0\"\r\n");
            Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" /min \"" + batch + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        else
        {
            try
            {
                if (Directory.Exists(Path.Combine(RootDirectory, "app")))
                    Directory.Delete(Path.Combine(RootDirectory, "app"), true);
                string current = Path.Combine(RootDirectory, "current.json");
                if (File.Exists(current)) File.Delete(current);
                string device = Path.Combine(RootDirectory, "device.json");
                if (File.Exists(device)) File.Delete(device);
            }
            catch { }
        }
    }

    /// <summary>
    /// Installs the app into the XDG data directory, links it into the user bin
    /// folder and registers a desktop entry, so Pill behaves like a native
    /// Linux application.
    /// </summary>
    public static void InstallLinux()
    {
        try
        {
            string source = Path.GetDirectoryName(CurrentExecutable) ?? AppContext.BaseDirectory;
            string root = LinuxRootDirectory;
            string appDir = Path.Combine(root, "app");

            Directory.CreateDirectory(appDir);
            CopyTree(source, appDir);

            string executable = Path.Combine(appDir, UpdateConfig.ExecutableName);
            MakeExecutable(executable);

            WriteCurrent(root, Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");

            CreateSymlink(Path.Combine(root, UpdateConfig.ExecutableName), executable);
            CreateSymlink(Path.Combine(UserHome, ".local", "bin", UpdateConfig.ExecutableName), executable);
            WriteDesktopEntry();
            PlatformServices.Current.SetAutoStart(true);
        }
        catch { }
    }

    public static void UninstallLinux()
    {
        try
        {
            PlatformServices.Current.SetAutoStart(false);

            string autostart = Path.Combine(UserHome, ".config", "autostart", AppName + ".desktop");
            if (File.Exists(autostart)) File.Delete(autostart);

            string menu = Path.Combine(UserHome, ".local", "share", "applications", AppName + ".desktop");
            if (File.Exists(menu)) File.Delete(menu);

            string binLink = Path.Combine(UserHome, ".local", "bin", UpdateConfig.ExecutableName);
            if (File.Exists(binLink) || Directory.Exists(binLink)) File.Delete(binLink);

            string root = LinuxRootDirectory;
            if (Directory.Exists(Path.Combine(root, "app"))) Directory.Delete(Path.Combine(root, "app"), true);
            foreach (string marker in new[] { "current.json", "device.json", "healthy.ok" })
            {
                string path = Path.Combine(root, marker);
                if (File.Exists(path)) File.Delete(path);
            }
        }
        catch { }
    }

    private static void CopyTree(string source, string destination)
    {
        if (!Directory.Exists(source)) return;

        string[] files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            if (!ShouldInstall(name)) continue;

            string relative = Path.GetRelativePath(source, file);
            string target = Path.Combine(destination, relative);
            string? directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.Copy(file, target, true);
        }
    }

    private static bool ShouldInstall(string name)
    {
        if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("current.json", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("device.json", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("healthy.ok", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("staged.ok", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Equals("manifest.sig", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.EndsWith(".dl", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            if (!File.Exists(path)) return;
            File.SetUnixFileMode(path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        catch { }
    }

    private static void CreateSymlink(string link, string target)
    {
        try
        {
            if (!File.Exists(target)) return;
            string? directory = Path.GetDirectoryName(link);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            if (File.Exists(link) || Directory.Exists(link)) File.Delete(link);
            File.CreateSymbolicLink(link, target);
        }
        catch { }
    }

    private static void WriteDesktopEntry()
    {
        string launcher = Path.Combine(UserHome, ".local", "bin", UpdateConfig.ExecutableName);
        string exec = File.Exists(launcher) ? launcher : Path.Combine(LinuxRootDirectory, "app", UpdateConfig.ExecutableName);
        string icon = Path.Combine(LinuxRootDirectory, "app", "pill-tray.png");
        string iconLine = File.Exists(icon) ? "Icon=" + icon + "\n" : "";

        string entry =
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Name=Pill\n" +
            "Comment=Dynamic Island\n" +
            "Exec=" + exec + "\n" +
            iconLine +
            "Terminal=false\n" +
            "Categories=Utility;\n" +
            "StartupNotify=false\n" +
            "X-GNOME-Autostart-enabled=true\n";

        try
        {
            string menu = Path.Combine(UserHome, ".local", "share", "applications", AppName + ".desktop");
            Directory.CreateDirectory(Path.GetDirectoryName(menu)!);
            File.WriteAllText(menu, entry);
        }
        catch { }

        try
        {
            string autostart = Path.Combine(UserHome, ".config", "autostart", AppName + ".desktop");
            Directory.CreateDirectory(Path.GetDirectoryName(autostart)!);
            File.WriteAllText(autostart, entry);
        }
        catch { }
    }

    /// <summary>
    /// Writes current.json straight into the given root, so a first install from
    /// a tarball points the updater at the XDG directory instead of the folder
    /// the installer was started from.
    /// </summary>
    private static void WriteCurrent(string root, string version)
    {
        try
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "current.json");
            string json = "{\"version\":\"" + version + "\",\"dir\":\"app\",\"previous\":null}";
            File.WriteAllText(path, json);
        }
        catch { }
    }

    public static void SetAutoStart(bool enabled) => PlatformServices.Current.SetAutoStart(enabled);

    private static void RemoveShortcut()
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return;
            string shortcut = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs", AppName + ".lnk");
            if (File.Exists(shortcut)) File.Delete(shortcut);
        }
        catch { }
    }

    private static void RemoveUninstallEntry()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }
        catch { }
    }
}
