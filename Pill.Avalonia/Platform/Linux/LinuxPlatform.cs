using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Pill.Avalonia.Platform;

public sealed class LinuxPlatform : IPlatform
{
    private const int ShapeInput = 2;
    private const int ShapeSet = 0;
    private const int Unsorted = 0;
    private const uint AnyPropertyType = 0;
    private const int Button1Mask = 1 << 8;
    private const int Button3Mask = 1 << 10;

    private static readonly string[] PhoneKeywords =
        { "phone", "redmi", "iphone", "samsung", "pixel", "huawei", "xiaomi", "телефон" };
    private static readonly string[] MouseKeywords =
    {
        "mouse", "мыш", "trackpad", "touchpad", "mchose", "a7 ultra",
        "logitech", "mx master", "razer", "steelseries", "deathadder"
    };
    private static readonly string[] HeadphonesKeywords =
    {
        "headphone", "headset", "наушник", "гарнитур", "earbud", "buds",
        "airpods", "audio", "hands-free", "handsfree", "mic", "микрофон"
    };

    private readonly bool _x11;
    private IntPtr _display;

    public LinuxPlatform()
    {
        _x11 = TryOpenDisplay();
    }

    public string Name => "linux";
    public bool SupportsDeviceLocation => false;
    public bool SupportsClickThrough => _x11;
    public bool SupportsForegroundDetection => _x11;

    private bool TryOpenDisplay()
    {
        try
        {
            _display = XOpenDisplay(null);
            return _display != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    public void ApplyWindowEffects(Window window)
    {
    }

    public void SetClickThrough(Window window, bool enabled)
    {
        if (!_x11 || _display == IntPtr.Zero) return;
        IntPtr handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        try
        {
            if (enabled)
            {
                XShapeCombineRectangles(_display, handle, ShapeInput, 0, 0,
                    Array.Empty<XRectangle>(), 0, ShapeSet, Unsorted);
            }
            else
            {
                int width = Math.Max(1, (int)(window.ClientSize.Width * window.RenderScaling));
                int height = Math.Max(1, (int)(window.ClientSize.Height * window.RenderScaling));
                var rect = new XRectangle
                {
                    X = 0,
                    Y = 0,
                    Width = (ushort)Math.Min(width, ushort.MaxValue),
                    Height = (ushort)Math.Min(height, ushort.MaxValue)
                };
                XShapeCombineRectangles(_display, handle, ShapeInput, 0, 0,
                    new[] { rect }, 1, ShapeSet, Unsorted);
            }
            XFlush(_display);
        }
        catch { }
    }

    public Point? GetCursorPosition()
    {
        if (!_x11 || _display == IntPtr.Zero) return null;
        try
        {
            IntPtr root = XDefaultRootWindow(_display);
            if (XQueryPointer(_display, root, out _, out _, out int rootX, out int rootY,
                    out _, out _, out _) == 0)
                return null;
            return new Point(rootX, rootY);
        }
        catch
        {
            return null;
        }
    }

    public bool IsPointerButtonDown()
    {
        if (!_x11 || _display == IntPtr.Zero) return false;
        try
        {
            IntPtr root = XDefaultRootWindow(_display);
            if (XQueryPointer(_display, root, out _, out _, out _, out _,
                    out _, out _, out uint mask) == 0)
                return false;
            return (mask & (Button1Mask | Button3Mask)) != 0;
        }
        catch
        {
            return false;
        }
    }

    public bool IsForegroundFullscreen(Window window)
    {
        if (!_x11 || _display == IntPtr.Zero) return false;
        try
        {
            IntPtr root = XDefaultRootWindow(_display);
            IntPtr activeAtom = XInternAtom(_display, "_NET_ACTIVE_WINDOW", false);
            if (activeAtom == IntPtr.Zero) return false;

            IntPtr active = IntPtr.Zero;
            if (XGetWindowProperty(_display, root, activeAtom, 0, 1, false, AnyPropertyType,
                    out _, out _, out IntPtr count, out _, out IntPtr data) == 0 &&
                data != IntPtr.Zero && count != IntPtr.Zero)
            {
                active = Marshal.ReadIntPtr(data);
                XFree(data);
            }

            if (active == IntPtr.Zero) return false;
            if (XGetGeometry(_display, active, out _, out _, out _, out uint width, out uint height,
                    out _, out _) == 0)
                return false;

            int screenWidth = XDisplayWidth(_display, 0);
            int screenHeight = XDisplayHeight(_display, 0);
            if (width < screenWidth - 4 || height < screenHeight - 4) return false;

            IntPtr stateAtom = XInternAtom(_display, "_NET_WM_STATE", false);
            IntPtr fullscreenAtom = XInternAtom(_display, "_NET_WM_STATE_FULLSCREEN", false);
            if (stateAtom == IntPtr.Zero || fullscreenAtom == IntPtr.Zero) return true;

            if (XGetWindowProperty(_display, active, stateAtom, 0, 32, false, AnyPropertyType,
                    out _, out _, out IntPtr stateCount, out _, out IntPtr stateData) != 0 ||
                stateData == IntPtr.Zero)
                return true;

            bool fullscreen = false;
            long atoms = stateCount.ToInt64();
            for (long i = 0; i < atoms; i++)
            {
                if (Marshal.ReadIntPtr(stateData, (int)i * IntPtr.Size) == fullscreenAtom)
                {
                    fullscreen = true;
                    break;
                }
            }
            XFree(stateData);

            return fullscreen;
        }
        catch
        {
            return false;
        }
    }

    public void SetAutoStart(bool enabled)
    {
        try
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dir = Path.Combine(home, ".config", "autostart");
            string path = Path.Combine(dir, "Pill.desktop");
            if (!enabled)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            string executable = ResolveLauncher(home);
            if (string.IsNullOrWhiteSpace(executable)) return;
            string icon = Path.Combine(home, ".local", "share", "Pill", "app", "pill-tray.png");
            string iconLine = File.Exists(icon) ? "Icon=" + icon + "\n" : "";
            Directory.CreateDirectory(dir);
            File.WriteAllText(path,
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Name=Pill\n" +
                "Comment=Dynamic Island\n" +
                "Exec=\"" + executable + "\"\n" +
                iconLine +
                "Terminal=false\n" +
                "Categories=Utility;\n" +
                "StartupNotify=false\n" +
                "X-GNOME-Autostart-enabled=true\n");
        }
        catch { }
    }

    /// <summary>
    /// Prefers the stable launcher in the user bin folder, so the autostart
    /// entry keeps working after an update moved the app into a new folder.
    /// </summary>
    private static string ResolveLauncher(string home)
    {
        string bin = Path.Combine(home, ".local", "bin", "Pill");
        if (File.Exists(bin)) return bin;

        string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? "";
        if (string.IsNullOrWhiteSpace(dataHome))
            dataHome = Path.Combine(home, ".local", "share");

        string link = Path.Combine(dataHome, "Pill", "Pill");
        if (File.Exists(link)) return link;

        return Environment.ProcessPath ?? "";
    }

    public DeviceStatus ReadDeviceStatus()
    {
        string mouse = ReadBatteryLevel(MouseKeywords, false);
        string headphones = ReadBatteryLevel(HeadphonesKeywords, true);
        return new DeviceStatus(mouse, headphones, ReadNetworkBars());
    }

    private static string ReadBatteryLevel(string[] keywords, bool headphones)
    {
        try
        {
            const string root = "/sys/class/power_supply";
            if (!Directory.Exists(root)) return "—";

            foreach (string dir in Directory.GetDirectories(root))
            {
                string type = ReadText(Path.Combine(dir, "type")).Trim();
                if (!string.Equals(type, "Battery", StringComparison.OrdinalIgnoreCase)) continue;

                string capacity = ReadText(Path.Combine(dir, "capacity")).Trim();
                if (!int.TryParse(capacity, out int level) || level < 0 || level > 100) continue;

                string scope = ReadText(Path.Combine(dir, "scope")).Trim();
                string name = FirstNonEmpty(
                    ReadText(Path.Combine(dir, "model_name")),
                    ReadText(Path.Combine(dir, "device", "name")),
                    ReadText(Path.Combine(dir, "manufacturer")),
                    Path.GetFileName(dir));

                if (string.IsNullOrWhiteSpace(name)) continue;
                if (Matches(name, PhoneKeywords)) continue;
                if (string.Equals(scope, "System", StringComparison.OrdinalIgnoreCase)) continue;

                bool match = Matches(name, keywords);
                if (!match && !string.IsNullOrWhiteSpace(scope)) continue;
                if (!match && headphones) continue;

                return level + "%";
            }
        }
        catch { }
        return "—";
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        return "";
    }

    private static string ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).TrimEnd('\n', '\r') : ""; }
        catch { return ""; }
    }

    private static bool Matches(string name, IEnumerable<string> keywords)
    {
        foreach (string keyword in keywords)
        {
            if (keyword.Length > 0 && name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static int ReadNetworkBars()
    {
        try
        {
            if (!NetworkInterface.GetIsNetworkAvailable()) return 0;

            NetworkInterface? selected = null;
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (nic.GetIPProperties().GatewayAddresses.Count == 0) continue;
                if (selected is null ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    selected = nic;
            }

            if (selected is null) return 0;
            bool wireless = selected.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                            Directory.Exists("/sys/class/net/" + selected.Id + "/wireless");
            if (!wireless) return 4;

            double mbps = selected.Speed / 1_000_000d;
            if (mbps >= 100) return 4;
            if (mbps >= 20) return 3;
            if (mbps >= 5) return 2;
            return 1;
        }
        catch
        {
            return 0;
        }
    }

    public IAudioCapture CreateAudioCapture() => new LinuxAudioCapture();

    public IMediaBackend CreateMediaBackend() => new LinuxMediaBackend();

    public Bitmap? GetFileIcon(string path) => null;

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle
    {
        public short X;
        public short Y;
        public ushort Width;
        public ushort Height;
    }

    [DllImport("libX11")]
    private static extern IntPtr XOpenDisplay(string? name);

    [DllImport("libX11")]
    private static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport("libX11")]
    private static extern int XFlush(IntPtr display);

    [DllImport("libX11")]
    private static extern IntPtr XInternAtom(IntPtr display, string atomName, bool onlyIfExists);

    [DllImport("libX11")]
    private static extern int XGetWindowProperty(IntPtr display, IntPtr window, IntPtr atom,
        long longOffset, long longLength, bool delete, uint requiredType,
        out IntPtr actualType, out int actualFormat, out IntPtr items, out IntPtr bytesAfter,
        out IntPtr property);

    [DllImport("libX11")]
    private static extern int XGetGeometry(IntPtr display, IntPtr window, out IntPtr root,
        out int x, out int y, out uint width, out uint height, out uint borderWidth, out uint depth);

    [DllImport("libX11")]
    private static extern int XDisplayWidth(IntPtr display, int screen);

    [DllImport("libX11")]
    private static extern int XDisplayHeight(IntPtr display, int screen);

    [DllImport("libX11")]
    private static extern int XFree(IntPtr data);

    [DllImport("libX11")]
    private static extern int XQueryPointer(IntPtr display, IntPtr window, out IntPtr root,
        out IntPtr child, out int rootX, out int rootY, out int winX, out int winY, out uint mask);

    [DllImport("libXext")]
    private static extern void XShapeCombineRectangles(IntPtr display, IntPtr window, int destKind,
        int xOffset, int yOffset, XRectangle[] rectangles, int count, int operation, int ordering);
}
