using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal interface INativeWindow
{
    nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam);
}

internal static class Windowing
{
    public const string FenceClass = "CorralFence";
    public const string RubberClass = "CorralRubber";
    public const string MessageClass = "CorralMessage";
    public const string PeekClass = "CorralPeek";

    private static readonly Dictionary<nint, INativeWindow> Windows = new();
    private static WNDPROC? _procedure;
    private static bool _registered;

    public static void EnsureClasses()
    {
        if (_registered) return;
        _procedure = Dispatch;
        Register(FenceClass);
        Register(RubberClass);
        Register(MessageClass);
        Register(PeekClass);
        _registered = true;
    }

    public static unsafe HWND Create(
        string className,
        WINDOW_EX_STYLE exStyle,
        WINDOW_STYLE style,
        int x,
        int y,
        int width,
        int height,
        INativeWindow owner,
        HWND ownerWindow = default)
    {
        EnsureClasses();
        var hwnd = PInvoke.CreateWindowEx(
            exStyle,
            className,
            string.Empty,
            style,
            x,
            y,
            Math.Max(1, width),
            Math.Max(1, height),
            ownerWindow,
            null!,
            null!,
            null);
        if (!hwnd.IsNull)
            Windows[(nint)hwnd] = owner;
        return hwnd;
    }

    public static void Destroy(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        Windows.Remove((nint)hwnd);
        PInvoke.DestroyWindow(hwnd);
    }

    public static unsafe bool Present(HWND hwnd, byte[] pixels, int width, int height, int screenX, int screenY, bool screenPosition = true)
    {
        if (hwnd.IsNull || width <= 0 || height <= 0 || pixels.Length < width * height * 4)
            return false;

        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = width,
            biHeight = -height,
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0
        };
        var info = new BITMAPINFO { bmiHeader = header };
        var screen = PInvoke.GetDC(HWND.Null);
        var memory = PInvoke.CreateCompatibleDC(screen);
        void* bits;
        DeleteObjectSafeHandle? bitmap = null;
        try
        {
            bitmap = PInvoke.CreateDIBSection(screen, &info, DIB_USAGE.DIB_RGB_COLORS, out bits, null!, 0);
            if (bits == null || bitmap.IsInvalid) return false;
            Marshal.Copy(pixels, 0, (nint)bits, width * height * 4);
            var previous = PInvoke.SelectObject(memory, new HGDIOBJ(bitmap.DangerousGetHandle()));
            System.Drawing.Point? destination = screenPosition ? new System.Drawing.Point(screenX, screenY) : null;
            var source = new System.Drawing.Point(0, 0);
            var size = new SIZE(width, height);
            var blend = new BLENDFUNCTION
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = 1
            };
            var ok = PInvoke.UpdateLayeredWindow(
                hwnd,
                default,
                destination,
                size,
                memory,
                source,
                default,
                blend,
                UPDATE_LAYERED_WINDOW_FLAGS.ULW_ALPHA);
            PInvoke.SelectObject(memory, previous);
            if (ok.Value == 0)
                Log.Error($"UpdateLayeredWindow: {Marshal.GetLastWin32Error()}");
            return ok.Value != 0;
        }
        finally
        {
            bitmap?.Dispose();
            PInvoke.DeleteDC(memory);
            PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    public static string ClassNameOf(HWND hwnd)
    {
        unsafe
        {
            Span<char> buffer = stackalloc char[256];
            int length = PInvoke.GetClassName(hwnd, buffer);
            return length <= 0 ? string.Empty : new string(buffer[..length]);
        }
    }

    public static void SetCursor(int cursorId)
    {
        var cursor = LoadCursor(0, cursorId);
        if (cursor != 0) SetCursorNative(cursor);
    }

    private static unsafe void Register(string name)
    {
        fixed (char* className = name)
        {
            var info = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _procedure!,
                hCursor = default,
                lpszClassName = className
            };
            PInvoke.RegisterClassEx(in info);
        }
    }

    private static LRESULT Dispatch(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (Windows.TryGetValue((nint)hwnd, out var window))
            return new LRESULT(window.HandleMessage((nint)hwnd, message, wParam, lParam));
        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }

    [DllImport("user32.dll", EntryPoint = "LoadCursorW")]
    private static extern nint LoadCursor(nint instance, nint cursor);

    [DllImport("user32.dll", EntryPoint = "SetCursor")]
    private static extern nint SetCursorNative(nint cursor);
}
