using System.Runtime.InteropServices;
using MirrorDeck.Core;

namespace MirrorDeck.Platform.Windows;

/// <summary>
/// Enumerates physical Win32 monitors with their native pixel bounds, work area, and refresh rate.
/// </summary>
public static class MonitorEnumerator
{
    private const uint MonitorDefaultToNearest = 2;
    private const int EnumCurrentSettings = -1;
    private const uint MonitorInfoPrimary = 1;

    public static IReadOnlyList<MonitorDescriptor> Enumerate()
    {
        var list = new List<MonitorDescriptor>();
        try
        {
            EnumDisplayMonitors(0, 0, (hMonitor, _, _, _) =>
            {
                if (TryDescribe(hMonitor, list.Count + 1) is { } desc)
                    list.Add(desc);
                return true;
            }, 0);
        }
        catch
        {
        }
        return list;
    }

    public static MonitorDescriptor? GetMonitorForWindow(nint hwnd)
    {
        try
        {
            if (hwnd == 0) return FindOrPrimary(null);
            nint hMonitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (hMonitor == 0) return FindOrPrimary(null);
            var info = new MonitorInfoEx { Size = (uint)Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfoW(hMonitor, ref info)) return FindOrPrimary(null);
            string id = (info.Device ?? string.Empty).TrimEnd('\0');
            return Enumerate().FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? TryDescribe(hMonitor, 1);
        }
        catch
        {
            return FindOrPrimary(null);
        }
    }

    public static MonitorDescriptor? FindOrPrimary(string? id)
    {
        var all = Enumerate();
        if (all.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(id))
        {
            var match = all.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return all.FirstOrDefault(m => m.IsPrimary) ?? all[0];
    }

    private static MonitorDescriptor? TryDescribe(nint hMonitor, int index)
    {
        var info = new MonitorInfoEx { Size = (uint)Marshal.SizeOf<MonitorInfoEx>() };
        if (!GetMonitorInfoW(hMonitor, ref info)) return null;

        string device = (info.Device ?? string.Empty).TrimEnd('\0');
        int width = Math.Max(0, info.Monitor.Right - info.Monitor.Left);
        int height = Math.Max(0, info.Monitor.Bottom - info.Monitor.Top);
        int refresh = 60;

        var mode = new DevMode { Size = (ushort)Marshal.SizeOf<DevMode>() };
        if (!string.IsNullOrEmpty(device) && EnumDisplaySettingsW(device, EnumCurrentSettings, ref mode))
        {
            if (mode.PelsWidth > 0) width = (int)mode.PelsWidth;
            if (mode.PelsHeight > 0) height = (int)mode.PelsHeight;
            if (mode.DisplayFrequency > 1) refresh = (int)mode.DisplayFrequency;
        }

        bool primary = (info.Flags & MonitorInfoPrimary) != 0;
        string label = $"Display {index}: {width}×{height} @ {refresh} Hz" + (primary ? " (Primary)" : string.Empty);
        return new MonitorDescriptor(
            device,
            label,
            info.Monitor.Left,
            info.Monitor.Top,
            width,
            height,
            info.Work.Left,
            info.Work.Top,
            Math.Max(0, info.Work.Right - info.Work.Left),
            Math.Max(0, info.Work.Bottom - info.Work.Top),
            refresh,
            primary);
    }

    private delegate bool MonitorEnumProc(nint hMonitor, nint hdc, nint lprcMonitor, nint dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(nint hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DevMode lpDevMode);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        public ushort SpecVersion;
        public ushort DriverVersion;
        public ushort Size;
        public ushort DriverExtra;
        public uint Fields;
        public int PositionX;
        public int PositionY;
        public uint DisplayOrientation;
        public uint DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel;
        public uint PelsWidth;
        public uint PelsHeight;
        public uint DisplayFlags;
        public uint DisplayFrequency;
        public uint IcmMethod;
        public uint IcmIntent;
        public uint MediaType;
        public uint DitherType;
        public uint Reserved1;
        public uint Reserved2;
        public uint PanningWidth;
        public uint PanningHeight;
    }
}
