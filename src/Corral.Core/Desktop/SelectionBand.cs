using System.Runtime.InteropServices;
using Corral.Fences;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal sealed class SelectionBand : INativeWindow, IDisposable
{
    private const int MinGesture = 48;
    private HWND _band;
    private PixelPoint _start;
    private PixelPoint _corner;
    private PixelPoint _release;
    private bool _dragging;
    private bool _cancelled;

    public event Action<PixelRect>? FenceDrawn;
    public bool Active { get; private set; }
    public bool Finishing { get; private set; }

    public void Begin(PixelPoint point)
    {
        _start = _corner = point;
        _dragging = _cancelled = false;
        Active = true;
    }

    public bool Move(PixelPoint point)
    {
        if (!_dragging && _start.DistanceTo(point) <= DesktopGestures.ClickSlop) return false;
        _dragging = true;
        _corner = point;
        return true;
    }

    public void End(PixelPoint point, bool cancel = false)
    {
        if (!_dragging) Move(point);
        _release = point;
        _cancelled = cancel;
        Active = false;
        Finishing = true;
    }

    public void Flush()
    {
        if (Active && _dragging)
            ShowBand(_start, _corner);
        if (!Finishing) return;
        Finishing = false;
        HideBand();
        if (_cancelled) return;

        var rect = Normalize(_start, FartherCorner(_start, _corner, _release));
        if (_dragging && rect.Width >= MinGesture && rect.Height >= MinGesture)
        {
            Log.Info($"Жест области: {rect.X},{rect.Y} {rect.Width}×{rect.Height}");
            FenceDrawn?.Invoke(rect);
        }
        else
            ReplayRightClick();
    }

    public void Cancel()
    {
        Active = Finishing = false;
        HideBand();
    }

    public void Dispose()
    {
        if (!_band.IsNull) Windowing.Destroy(_band);
        _band = default;
    }

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam) =>
        PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);

    private void ShowBand(PixelPoint a, PixelPoint b)
    {
        var rect = Normalize(a, b);
        if (rect.Width > 8000 || rect.Height > 4000 || rect.Width < 1 || rect.Height < 1) return;
        if (_band.IsNull)
        {
            unsafe
            {
                _band = Windowing.Create(
                    Windowing.RubberClass,
                    WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                    WINDOW_STYLE.WS_POPUP,
                    rect.X,
                    rect.Y,
                    rect.Width,
                    rect.Height,
                    this);
            }
        }

        var pixels = FencePainter.Rubber(rect.Width, rect.Height);
        Windowing.Present(_band, pixels, rect.Width, rect.Height, rect.X, rect.Y);
        PInvoke.SetWindowPos(_band, (HWND)new IntPtr(-1), rect.X, rect.Y, rect.Width, rect.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    private void HideBand()
    {
        if (!_band.IsNull) PInvoke.ShowWindow(_band, SHOW_WINDOW_CMD.SW_HIDE);
    }

    private static unsafe void ReplayRightClick()
    {
        var input = stackalloc InputPacket[2];
        input[0] = default;
        input[0].Mouse.Flags = MouseRightDown;
        input[0].Mouse.Extra = ReplayStamp;
        input[1] = default;
        input[1].Mouse.Flags = MouseRightUp;
        input[1].Mouse.Extra = ReplayStamp;
        if (SendInput(2, input, sizeof(InputPacket)) == 2) return;
        Log.Error($"Меню стола не открылось: {Marshal.GetLastWin32Error()}");
    }

    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    internal const nuint ReplayStamp = 0xC011A1;

    [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
    private static extern unsafe uint SendInput(uint count, InputPacket* inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInputData
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint Extra;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct InputPacket
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public MouseInputData Mouse;
    }

    private static PixelRect Normalize(PixelPoint a, PixelPoint b)
    {
        int x = Math.Min(a.X, b.X);
        int y = Math.Min(a.Y, b.Y);
        return new PixelRect(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    private static PixelPoint FartherCorner(PixelPoint origin, PixelPoint band, PixelPoint up)
    {
        int x = Math.Abs(band.X - origin.X) > Math.Abs(up.X - origin.X) ? band.X : up.X;
        int y = Math.Abs(band.Y - origin.Y) > Math.Abs(up.Y - origin.Y) ? band.Y : up.Y;
        return new PixelPoint(x, y);
    }
}
