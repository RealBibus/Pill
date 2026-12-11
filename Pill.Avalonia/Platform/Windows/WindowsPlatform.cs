#if WINDOWS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Microsoft.Win32;

namespace Pill.Avalonia.Platform;

public sealed class WindowsPlatform : IPlatform
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExLayered = 0x00080000;
    private const uint LwaAlpha = 2;
    private const uint SwpNosize = 0x0001;
    private const uint SwpNomove = 0x0002;
    private const uint SwpNozorder = 0x0004;
    private const uint SwpFramechanged = 0x0020;

    private const int GwlWndProc = -4;
    private const uint WmNcHitTest = 0x0084;
    private const int HtTransparent = -1;

    private const int GwlStyle = -16;
    private const int WsCaption = 0x00C00000;
    private const int WsSysMenu = 0x00080000;
    private const uint MonitorDefaultToNearest = 2;

    private static readonly Guid BatteryProperty = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5");
    private static readonly Guid DeviceProperties = new("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    private static readonly Guid MouseClass = new("4D36E96F-E325-11CE-BFC1-08002BE10318");
    private static readonly Guid HidClass = new("745A17A0-74D3-11D0-B6FE-00A0C90F57DA");
    private static readonly Guid MediaClass = new("4D36E96C-E325-11CE-BFC1-08002BE10318");
    private static readonly Guid AudioEndpointClass = new("C6CB1C63-822B-4A05-80DC-9A2CDBA9E5C7");
    private const uint BatteryPropertyId = 2;
    private const uint DevPropTypeByte = 3;
    private const uint DevPropTypeUint32 = 7;
    private const uint DevPropTypeString = 18;
    private const int SpdrpFriendlyName = 0x0C;
    private const uint DigcfAllClasses = 0x4;
    private const uint CmLocatePhantom = 0x1;
    private const uint CrSuccess = 0;
    private const uint DnHasProblem = 0x400;
    private const uint DnDeviceDisconnected = 0x02000000;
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

    public string Name => "windows";
    public bool SupportsDeviceLocation => true;
    public bool SupportsClickThrough => true;
    public bool SupportsForegroundDetection => true;

    public void ApplyWindowEffects(Window window)
    {
        IntPtr hwnd = Handle(window);
        if (hwnd == IntPtr.Zero) return;
        SetAttribute(hwnd, 19, 1);
        SetAttribute(hwnd, 33, 2);
        SetComposition(hwnd, 3, unchecked((int)0x99181414));
        SetComposition(hwnd, 4, unchecked((int)0x99181414));
    }

    public void SetClickThrough(Window window, bool enabled)
    {
        IntPtr hwnd = Handle(window);
        if (hwnd == IntPtr.Zero) return;

        EnsureSubclass(hwnd);
        lock (SubclassLock)
        {
            if (Subclasses.TryGetValue(hwnd, out SubclassState? state)) state.ClickThrough = enabled;
        }

        bool ownsLayered;
        lock (SubclassLock)
        {
            ownsLayered = !Subclasses.TryGetValue(hwnd, out SubclassState? state) || !state.HadLayeredStyle;
            if (state is not null) state.ClickThrough = enabled;
        }

        // WS_EX_TRANSPARENT alone is only honoured for windows of the same
        // thread, so the click never left Pill. Layered + transparent is the
        // pair the system skips for mouse input from every process; the layer
        // is given full opacity right after, otherwise it would draw nothing.
        long value = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        if (enabled)
        {
            value |= WsExTransparent;
            if (ownsLayered) value |= WsExLayered;
        }
        else
        {
            value &= ~WsExTransparent;
            if (ownsLayered) value &= ~WsExLayered;
        }
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(value));
        if (enabled && ownsLayered) SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SwpNosize | SwpNomove | SwpNozorder | SwpFramechanged);
    }

    /// <summary>
    /// Avalonia answers WM_NCHITTEST itself, so WS_EX_TRANSPARENT alone never
    /// makes the capsule click-through: the window keeps swallowing the mouse.
    /// A window procedure subclass that answers HTTRANSPARENT hands the click
    /// to the window underneath while the capsule is collapsed.
    /// </summary>
    private static void EnsureSubclass(IntPtr hwnd)
    {
        lock (SubclassLock)
        {
            if (Subclasses.ContainsKey(hwnd)) return;

            IntPtr original = GetWindowLongPtr(hwnd, GwlWndProc);
            if (original == IntPtr.Zero) return;

            long exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
            var state = new SubclassState
            {
                HadLayeredStyle = (exStyle & WsExLayered) != 0
            };
            state.Original = original;
            state.Hook = (h, msg, wParam, lParam) => WndProc(state, h, msg, wParam, lParam);
            Subclasses[hwnd] = state;
            SetWindowLongPtr(hwnd, GwlWndProc, Marshal.GetFunctionPointerForDelegate(state.Hook));
        }
    }

    private static IntPtr WndProc(SubclassState state, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == WmNcHitTest && state.ClickThrough) return new IntPtr(HtTransparent);
            return CallWindowProc(state.Original, hwnd, msg, wParam, lParam);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    public Point? GetCursorPosition()
        => GetCursorPos(out NativePoint point) ? new Point(point.X, point.Y) : null;

    public bool IsPointerButtonDown()
    {
        short left = GetAsyncKeyState(0x01);
        short right = GetAsyncKeyState(0x02);
        return (left & 0x8000) != 0 || (left & 0x0001) != 0 ||
               (right & 0x8000) != 0 || (right & 0x0001) != 0;
    }

    public bool IsForegroundFullscreen(Window window)
    {
        IntPtr ownWindow = Handle(window);
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero || foreground == ownWindow) return false;

        if (!GetWindowRect(foreground, out NativeRect rect)) return false;
        IntPtr monitor = MonitorFromWindow(foreground, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;

        NativeRect screen = info.Monitor;
        const int tolerance = 4;
        bool covers =
            Math.Abs(rect.Left - screen.Left) <= tolerance &&
            Math.Abs(rect.Top - screen.Top) <= tolerance &&
            Math.Abs(rect.Right - screen.Right) <= tolerance &&
            Math.Abs(rect.Bottom - screen.Bottom) <= tolerance;
        if (!covers) return false;

        long style = GetWindowLongPtr(foreground, GwlStyle).ToInt64();
        if ((style & (WsCaption | WsSysMenu)) != 0) return false;

        var className = new StringBuilder(128);
        GetClassName(foreground, className, className.Capacity);
        string cls = className.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow") return false;

        GetWindowThreadProcessId(foreground, out int processId);
        if (processId == 0) return false;

        try
        {
            using Process process = Process.GetProcessById(processId);
            string name = process.ProcessName;
            if (name is "explorer" or "ShellExperienceHost" or "dwm" or "SearchHost") return false;
        }
        catch
        {
        }

        return true;
    }

    public void SetAutoStart(bool enabled)
    {
        const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string approvedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string valueName = "Pill";
        try
        {
            using (RegistryKey? key = Registry.CurrentUser.CreateSubKey(runKey, true))
            {
                if (key != null)
                {
                    if (enabled) key.SetValue(valueName, "\"" + (Environment.ProcessPath ?? "") + "\"", RegistryValueKind.String);
                    else key.DeleteValue(valueName, false);
                }
            }
            using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(approvedKey, true);
            approved?.DeleteValue(valueName, false);
        }
        catch { }
    }

    public DeviceStatus ReadDeviceStatus()
    {
        List<BatteryDevice> devices = ReadBatteries();
        ReadCustomNames(out string[] customMouse, out string[] customHeadphones);

        BatteryDevice? mouse = Pick(devices, device => IsMouse(device, customMouse), null, d => !IsPhoneLike(d));
        BatteryDevice? headphones = Pick(devices, device => IsHeadphones(device, customHeadphones), mouse, d => !IsPhoneLike(d));

        return new DeviceStatus(
            mouse is null ? "—" : mouse.Level + "%",
            headphones is null ? "—" : headphones.Level + "%",
            ReadNetworkBars());
    }

    public IAudioCapture CreateAudioCapture() => new WindowsAudioCapture();

    public IMediaBackend CreateMediaBackend() => new WindowsMediaBackend();

    public Bitmap? GetFileIcon(string path) => null;

    private static IntPtr Handle(Window window)
        => window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    private delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private sealed class SubclassState
    {
        public IntPtr Original = IntPtr.Zero;
        public WindowProc Hook = null!;
        public volatile bool ClickThrough;
        public bool HadLayeredStyle;
    }

    private static readonly object SubclassLock = new();
    private static readonly Dictionary<IntPtr, SubclassState> Subclasses = new();

    private static void ReadCustomNames(out string[] mouse, out string[] headphones)
    {
        mouse = Array.Empty<string>();
        headphones = Array.Empty<string>();
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Pill\BatteryNames");
            if (key is null) return;
            if (key.GetValue("Mouse") is string mouseText)
                mouse = mouseText.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (key.GetValue("Headphones") is string headphonesText)
                headphones = headphonesText.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch { }
    }

    private static BatteryDevice? Pick(List<BatteryDevice> devices,
        Func<BatteryDevice, bool> preferred, BatteryDevice? exclude, Func<BatteryDevice, bool> allowed)
    {
        foreach (BatteryDevice device in devices)
        {
            if (ReferenceEquals(device, exclude) || !allowed(device)) continue;
            if (preferred(device)) return device;
        }
        foreach (BatteryDevice device in devices)
        {
            if (ReferenceEquals(device, exclude) || !allowed(device)) continue;
            return device;
        }
        return null;
    }

    private static bool IsPhoneLike(BatteryDevice device) => Matches(device.Name, PhoneKeywords);

    private static bool IsMouse(BatteryDevice device, string[] custom)
    {
        if (device.ClassGuid == MouseClass || device.ClassGuid == HidClass) return true;
        return Matches(device.Name, custom) || Matches(device.Name, MouseKeywords);
    }

    private static bool IsHeadphones(BatteryDevice device, string[] custom)
    {
        if (IsPhoneLike(device) && !Matches(device.Name, custom)) return false;
        if (device.ClassGuid == MediaClass || device.ClassGuid == AudioEndpointClass) return true;
        return Matches(device.Name, custom) || Matches(device.Name, HeadphonesKeywords);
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
        if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return 0;

        var active = new List<System.Net.NetworkInformation.NetworkInterface>();
        foreach (System.Net.NetworkInformation.NetworkInterface nic in
                 System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up ||
                nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
            active.Add(nic);
        }
        if (active.Count == 0) return 0;

        uint destination = BitConverter.ToUInt32(new byte[] { 8, 8, 8, 8 }, 0);
        if (GetBestInterface(destination, out uint routeIndex) == CrSuccess && routeIndex != 0)
        {
            string? adapterName = FindAdapterName(routeIndex);
            if (adapterName is not null)
            {
                foreach (System.Net.NetworkInformation.NetworkInterface nic in active)
                {
                    string id = nic.Id.Trim('{', '}');
                    if (string.Equals(id, adapterName.Trim('{', '}'), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(nic.Description, adapterName, StringComparison.OrdinalIgnoreCase))
                        return BarsFor(nic);
                }
            }
        }

        foreach (System.Net.NetworkInformation.NetworkInterface nic in active)
        {
            if (nic.GetIPProperties().GatewayAddresses.Count > 0 &&
                nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211)
                return BarsFor(nic);
        }
        foreach (System.Net.NetworkInformation.NetworkInterface nic in active)
        {
            if (nic.GetIPProperties().GatewayAddresses.Count > 0) return BarsFor(nic);
        }
        return 0;
    }

    private static int BarsFor(System.Net.NetworkInformation.NetworkInterface nic)
    {
        if (nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) return 4;
        double mbps = nic.Speed / 1_000_000d;
        if (mbps >= 100) return 4;
        if (mbps >= 20) return 3;
        if (mbps >= 5) return 2;
        return 1;
    }

    private static string? FindAdapterName(uint index)
    {
        int size = 16384;
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            uint result = GetAdaptersInfo(buffer, ref size);
            if (result != CrSuccess) return null;

            IntPtr cursor = buffer;
            while (cursor != IntPtr.Zero)
            {
                IpAdapterInfo info = Marshal.PtrToStructure<IpAdapterInfo>(cursor);
                if (info.Index == index) return info.AdapterName;
                cursor = info.Next;
            }
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static List<BatteryDevice> ReadBatteries()
    {
        var result = new List<BatteryDevice>();
        IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DigcfAllClasses);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;

        try
        {
            var key = new DevPropKey { FormatId = BatteryProperty, PropertyId = BatteryPropertyId };
            for (uint index = 0; ; index++)
            {
                var device = new DevInfoData { Size = (uint)Marshal.SizeOf(typeof(DevInfoData)) };
                if (!SetupDiEnumDeviceInfo(set, index, ref device)) break;

                string instanceId = InstanceId(set, ref device);
                if (instanceId.Length == 0) continue;
                if (CmLocateDevNode(out uint node, instanceId, CmLocatePhantom) != CrSuccess) continue;

                if (CmGetDevNodeStatus(out uint status, out _, node, 0) != CrSuccess) continue;
                if ((status & (DnDeviceDisconnected | DnHasProblem)) != 0) continue;

                var buffer = new byte[8];
                uint size = (uint)buffer.Length;
                if (CmGetDevNodeProperty(node, ref key, out uint type, buffer, ref size, 0) != CrSuccess) continue;

                int level;
                if (type == DevPropTypeByte)
                    level = buffer[0];
                else if (type == DevPropTypeUint32 && size >= 4)
                    level = (int)BitConverter.ToUInt32(buffer, 0);
                else
                    continue;

                if (level < 0 || level > 100) continue;

                string name = FriendlyName(node, set, ref device);
                if (name.Length > 0) result.Add(new BatteryDevice(name, instanceId, device.ClassGuid, level));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    private static string InstanceId(IntPtr set, ref DevInfoData device)
    {
        SetupDiGetDeviceInstanceId(set, ref device, null, 0, out uint required);
        if (required == 0 || required > 4096) return string.Empty;

        var buffer = new StringBuilder((int)required + 1);
        if (!SetupDiGetDeviceInstanceId(set, ref device, buffer, required + 1, out _))
            return string.Empty;
        return buffer.ToString();
    }

    private static string FriendlyName(uint node, IntPtr set, ref DevInfoData device)
    {
        string name = ReadStringProperty(node, DeviceProperties, 14);
        if (name.Length > 0) return name;

        SetupDiGetDeviceRegistryProperty(set, ref device, SpdrpFriendlyName,
            out _, null, 0, out uint required);
        if (required == 0 || required > 2048) return string.Empty;

        var buffer = new byte[required];
        if (!SetupDiGetDeviceRegistryProperty(set, ref device, SpdrpFriendlyName,
                out _, buffer, required, out _))
            return string.Empty;
        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }

    private static string ReadStringProperty(uint node, Guid formatId, uint propertyId)
    {
        var key = new DevPropKey { FormatId = formatId, PropertyId = propertyId };
        uint size = 0;
        CmGetDevNodeProperty(node, ref key, out _, null, ref size, 0);
        if (size == 0 || size > 2048) return string.Empty;

        var buffer = new byte[size];
        if (CmGetDevNodeProperty(node, ref key, out uint type,
                buffer, ref size, 0) != CrSuccess || type != DevPropTypeString)
            return string.Empty;

        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }

    private static void SetAttribute(IntPtr hwnd, int attribute, int value)
    {
        try
        {
            int local = value;
            DwmSetWindowAttribute(hwnd, attribute, ref local, sizeof(int));
        }
        catch { }
    }

    private static void SetComposition(IntPtr hwnd, int state, int color)
    {
        try
        {
            var policy = new AccentPolicy
            {
                AccentState = state,
                AccentFlags = 2,
                GradientColor = color,
                AnimationId = 0
            };
            IntPtr data = Marshal.AllocHGlobal(Marshal.SizeOf(policy));
            try
            {
                Marshal.StructureToPtr(policy, data, false);
                var attribute = new WindowCompositionAttributeData
                {
                    Attribute = 19,
                    Data = data,
                    SizeOfData = Marshal.SizeOf(policy)
                };
                SetWindowCompositionAttribute(hwnd, ref attribute);
            }
            finally
            {
                Marshal.FreeHGlobal(data);
            }
        }
        catch { }
    }

    private sealed record BatteryDevice(string Name, string InstanceId, Guid ClassGuid, int Level);

    [StructLayout(LayoutKind.Sequential)]
    private struct DevInfoData
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct IpAddrString
    {
        public IntPtr Next;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)] public string IpAddress;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)] public string Mask;
        public uint Context;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct IpAdapterInfo
    {
        public IntPtr Next;
        public uint ComboIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string AdapterName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 132)] public string Description;
        public uint AddressLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public byte[] Address;
        public uint Index;
        public uint Type;
        public uint DhcpEnabled;
        public IntPtr CurrentIpAddress;
        public IpAddrString IpAddressList;
        public IpAddrString GatewayList;
        public IpAddrString DhcpServer;
        [MarshalAs(UnmanagedType.Bool)] public bool HaveWins;
        public IpAddrString PrimaryWinsServer;
        public IpAddrString SecondaryWinsServer;
        public uint LeaseObtained;
        public uint LeaseExpires;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect WorkArea;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern IntPtr GetWindowLong32(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProc(IntPtr previousWndFunc, IntPtr hWnd, uint msg,
        IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLong64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern IntPtr SetWindowLong32(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLong64(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y,
        int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator,
        IntPtr parent, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DevInfoData device);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref DevInfoData device,
        StringBuilder? buffer, uint size, out uint required);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref DevInfoData device,
        uint property, out uint regType, byte[]? buffer, uint size, out uint required);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Locate_DevNodeW", CharSet = CharSet.Unicode)]
    private static extern uint CmLocateDevNode(out uint devNode, string deviceInstanceId, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_Status")]
    private static extern uint CmGetDevNodeStatus(out uint status, out uint problemNumber,
        uint devNode, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW", CharSet = CharSet.Unicode)]
    private static extern uint CmGetDevNodeProperty(uint devNode, ref DevPropKey key,
        out uint propertyType, byte[]? buffer, ref uint size, uint flags);

    [DllImport("iphlpapi.dll")]
    private static extern uint GetBestInterface(uint destination, out uint bestInterfaceIndex);

    [DllImport("iphlpapi.dll", CharSet = CharSet.Ansi)]
    private static extern uint GetAdaptersInfo(IntPtr adapterInfo, ref int size);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
        => IntPtr.Size == 8 ? GetWindowLong64(hWnd, index) : GetWindowLong32(hWnd, index);

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)
        => IntPtr.Size == 8 ? SetWindowLong64(hWnd, index, value) : SetWindowLong32(hWnd, index, value);
}
#endif
