using System;
using System.Runtime.InteropServices;

namespace Pill.Installer;

/// <summary>
/// The DWM calls behind the dark blurred installer card, same recipe the
/// main app applies to its windows.
/// </summary>
internal static class WindowEffects
{
    public static void Apply(IntPtr hwnd)
    {
        SetAttribute(hwnd, 19, 1);   // dark mode
        SetAttribute(hwnd, 33, 2);   // rounded corners
        SetAttribute(hwnd, 38, 3);   // system acrylic backdrop
        SetComposition(hwnd, 3, unchecked((int)0x99181414)); // strong blur
        SetComposition(hwnd, 4, unchecked((int)0x99181414)); // acrylic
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

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
}
