using System.Runtime.InteropServices;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Corral.Desktop;

internal sealed record MonitorInfo(string Device, PixelRect Bounds, PixelRect Work, uint Dpi, bool Primary);

internal static class Monitors
{
    private static List<MonitorInfo> _all = [];
    private static PixelRect _virtualBounds;

    public static IReadOnlyList<MonitorInfo> All => _all;

    public static MonitorInfo Primary => _all.FirstOrDefault(m => m.Primary) ?? _all.FirstOrDefault()
        ?? new MonitorInfo("primary", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, true);

    public static PixelRect VirtualBounds
    {
        get
        {
            if (_all.Count == 0) Refresh();
            return _virtualBounds;
        }
    }

    public static void Refresh()
    {
        var list = new List<MonitorInfo>();
        unsafe
        {
            RECT? clip = null;
            PInvoke.EnumDisplayMonitors(default, clip, (monitor, _, _, _) =>
            {
                list.Add(Read(monitor));
                return new BOOL(1);
            }, default);
        }

        _all = list.Count > 0 ? list : [PrimaryFallback()];
        int left = _all.Min(m => m.Bounds.X);
        int top = _all.Min(m => m.Bounds.Y);
        _virtualBounds = new PixelRect(left, top, _all.Max(m => m.Bounds.Right) - left, _all.Max(m => m.Bounds.Bottom) - top);
    }

    public static MonitorInfo FromPoint(PixelPoint point)
    {
        if (_all.Count == 0) Refresh();
        var found = _all.FirstOrDefault(m => m.Work.Contains(point) || m.Bounds.Contains(point));
        if (found != null) return found;
        unsafe
        {
            var monitor = PInvoke.MonitorFromPoint(new System.Drawing.Point(point.X, point.Y), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
            if (!monitor.IsNull) return Read(monitor);
        }

        return Primary;
    }

    public static MonitorInfo FromRect(PixelRect rect)
    {
        var center = new PixelPoint(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        return FromPoint(center);
    }

    public static MonitorInfo ByDevice(string? device)
    {
        if (_all.Count == 0) Refresh();
        return _all.FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase)) ?? Primary;
    }

    public static bool IsOffScreen(PixelPoint point)
    {
        if (_all.Count == 0) Refresh();
        var probe = new PixelPoint(point.X + 8, point.Y + 8);
        foreach (var monitor in _all)
            if (monitor.Bounds.Contains(probe)) return false;
        return true;
    }

    public static PixelPoint Park(int index)
    {
        var bounds = VirtualBounds;
        // Координаты списка передаются как два 16-битных числа со знаком.
        return new PixelPoint(bounds.X - 12000 - index / 1024 * 8, bounds.Y - 12000 - index % 1024 * 8);
    }

    public static PixelPoint Recovery(int index)
    {
        var work = Primary.Work;
        int columns = Math.Max(1, work.Width / 90);
        int rows = Math.Max(1, work.Height / 100);
        return new PixelPoint(work.X + 24 + index % columns * 90, work.Y + 24 + index / columns % rows * 100);
    }

    public static PixelRect Clamp(PixelRect rect, PixelRect work, int minWidth, int minHeight)
    {
        int width = Math.Clamp(rect.Width, Math.Min(minWidth, work.Width), work.Width);
        int height = Math.Clamp(rect.Height, Math.Min(minHeight, work.Height), work.Height);
        int x = Math.Clamp(rect.X, work.X, Math.Max(work.X, work.Right - width));
        int y = Math.Clamp(rect.Y, work.Y, Math.Max(work.Y, work.Bottom - height));
        return new PixelRect(x, y, width, height);
    }

    private static MonitorInfo Read(HMONITOR monitor)
    {
        var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
        if (!GetMonitorInfo(monitor, ref info))
            return PrimaryFallback();

        uint dpi = 96;
        unsafe
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(10) &&
                PInvoke.GetDpiForMonitor(monitor, Windows.Win32.UI.HiDpi.MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var x, out _).Succeeded)
                dpi = x == 0 ? 96 : x;
        }

        var bounds = ToRect(info.rcMonitor);
        var work = ToRect(info.rcWork);
        if (work.Width <= 0 || work.Height <= 0) work = bounds;
        return new MonitorInfo(info.szDevice, bounds, work, dpi, (info.dwFlags & 1) != 0);
    }

    private static MonitorInfo PrimaryFallback() =>
        new("primary", new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, true);

    private static PixelRect ToRect(NativeRect rect) =>
        new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(HMONITOR monitor, ref MonitorInfoEx info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }
}
