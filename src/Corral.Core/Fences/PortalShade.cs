using Corral.Desktop;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Fences;

internal sealed class PortalShade : INativeWindow
{
    private const int PaintMessage = 0x000F;
    private const int MouseActivate = 0x0021;
    private const int HitTest = 0x0084;
    private const int NoActivate = 3;
    private const int TransparentHit = -1;

    private HWND _hwnd;
    private nint _owner;
    private System.Drawing.Color _color;
    private string _caption = "";
    private int _width = 1;
    private int _barHeight;
    private byte _alpha;
    private bool _failed;
    private PixelPoint? _position;

    public void Show(nint owner, int x, int y, int width, int height, System.Drawing.Color color, string caption)
    {
        if (width <= 0 || height <= 0)
        {
            Hide();
            return;
        }

        var position = new PixelPoint(x, y);
        if (_position == position && _width == width && _barHeight == height && _caption == caption &&
            _color == color && _owner == owner && PInvoke.IsWindow(_hwnd).Value != 0) return;
        _position = position;
        _owner = owner;
        _color = color;
        _caption = caption;
        _width = Math.Max(1, width);
        _barHeight = Math.Max(1, height);
        Ensure(x, y);
        Apply(FencePainter.TitleFrom(FencePainter.RestedFrom(255)));
        Paint();
    }

    public void Hide()
    {
        _position = null;
        if (_hwnd.IsNull || PInvoke.IsWindow(_hwnd).Value == 0) return;
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
    }

    public void Close()
    {
        _position = null;
        var hwnd = _hwnd;
        _hwnd = default;
        _alpha = 0;
        _owner = 0;
        Windowing.Destroy(hwnd);
    }

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (message == HitTest) return TransparentHit;
        if (message == MouseActivate) return NoActivate;
        if (message == PaintMessage)
        {
            PaintFrame(new HWND(hwnd));
            return 0;
        }

        return PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);
    }

    private void Ensure(int x, int y)
    {
        bool created = _hwnd.IsNull || PInvoke.IsWindow(_hwnd).Value == 0;
        if (created)
        {
            _hwnd = Windowing.Create(
                Windowing.PeekClass,
                WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                WINDOW_STYLE.WS_POPUP,
                x,
                y,
                _width,
                _barHeight,
                this,
                new HWND(_owner));
            _alpha = 0;
        }

        if (_hwnd.IsNull) return;
        PInvoke.SetWindowPos(
            _hwnd,
            HWND.Null,
            x,
            y,
            _width,
            _barHeight,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    private void Apply(byte alpha)
    {
        if (_hwnd.IsNull || _alpha == alpha) return;
        var keyed = PInvoke.SetLayeredWindowAttributes(
            _hwnd,
            (COLORREF)0x00FF00FFu,
            alpha,
            LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_COLORKEY | LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        if (keyed.Value != 0)
            _alpha = alpha;
        else if (!_failed)
        {
            _failed = true;
            Log.Error("Заголовку окна папки не удалось задать плотность.");
        }
    }

    private void Paint()
    {
        if (_hwnd.IsNull) return;
        var dc = PInvoke.GetDC(_hwnd);
        try
        {
            Draw(dc);
        }
        finally
        {
            if (!dc.IsNull) PInvoke.ReleaseDC(_hwnd, dc);
        }
    }

    private void PaintFrame(HWND hwnd)
    {
        var info = new PaintInfo();
        var dc = BeginPaint(hwnd, ref info);
        try
        {
            Draw((HDC)dc);
        }
        finally
        {
            EndPaint(hwnd, ref info);
        }
    }

    private void Draw(HDC dc)
    {
        if (dc.IsNull || _barHeight <= 0 || _width <= 0) return;
        using var graphics = System.Drawing.Graphics.FromHdc(dc);
        FencePainter.Draw(graphics, _width, _barHeight, _color, _caption, _barHeight, FenceCorner.Square, false, 0, 0, 0, null);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint BeginPaint(HWND hwnd, ref PaintInfo paint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int EndPaint(HWND hwnd, ref PaintInfo paint);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PaintInfo
    {
        public nint Hdc;
        public int Erase;
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Restore;
        public int IncUpdate;
        public long Reserved0;
        public long Reserved1;
        public long Reserved2;
        public long Reserved3;
    }
}
