using Corral.Desktop;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Fences;

internal sealed class FenceWindow : INativeWindow
{
    private const int LeftButtonDown = 0x0201;
    private const int LeftButtonUp = 0x0202;
    private const int MouseMove = 0x0200;
    private const int LeftButtonDouble = 0x0203;
    private const int RightButtonUp = 0x0205;
    private const int SetCursor = 0x0020;
    private const int MouseActivate = 0x0021;
    private const int NoActivate = 3;

    private readonly FenceDrag _drag = new();
    private readonly DesktopHost _host;
    private FenceModel _model;
    private FenceModel[] _tabs;
    private HWND _hwnd;
    private HWND _titleHwnd;
    private byte _bodyAlpha;
    private byte _titleAlpha;
    private PixelRect _screen;
    private int _title;
    private bool _visible = true;
    private bool _moving;
    private bool _layeredFailed;
    private bool _titleFailed;
    private bool _rested;
    private double? _thumbFraction;
    private int _drawnScroll = int.MinValue;
    private int _drawnVisible = int.MinValue;
    private int _drawnTotal = int.MinValue;
    private string _drawnLook = "";
    private FenceCorner _corner = FenceCorner.Round;

    public FenceWindow(DesktopHost host, FenceModel model)
    {
        _host = host;
        _model = model;
        _tabs = [model];
    }

    public string Id => _model.Id;
    public FenceModel Active => _model;
    public IReadOnlyList<FenceModel> Tabs => _tabs;
    public PixelRect DragScreen => _drag.Origin;
    internal bool Uses(FenceModel model) => ReferenceEquals(_model, model) || Array.Exists(_tabs, item => ReferenceEquals(item, model));
    internal bool Hosts(FenceModel model) => ReferenceEquals(_model, model);

    public void Bind(FenceModel active, IReadOnlyList<FenceModel> tabs)
    {
        var next = tabs.Count == 0 ? [active] : tabs.ToArray();
        bool same = ReferenceEquals(_model, active) && next.Length == _tabs.Length;
        if (same)
        {
            for (int index = 0; index < next.Length; index++)
            {
                if (ReferenceEquals(next[index], _tabs[index])) continue;
                same = false;
                break;
            }
        }

        _model = active;
        _tabs = next;
        if (!same) _drawnLook = "";
    }

    public bool IsAlive => !_hwnd.IsNull && PInvoke.IsWindow(_hwnd).Value != 0;
    public bool IsInteracting => _drag.Active;
    public bool IsRested => _rested;

    public bool Matches(PixelRect expanded, bool rolled)
    {
        if (_model.RolledUp != rolled) return false;
        if (_screen.X != expanded.X || _screen.Y != expanded.Y || _screen.Width != expanded.Width || _screen.Height != expanded.Height)
            return false;
        var window = WindowRect();
        int title = IconGrid.TitleHeight(Monitors.FromRect(expanded).Dpi);
        if (_title != title) return false;
        int expected = rolled ? title : expanded.Height;
        if (window.X != expanded.X || window.Y != expanded.Y || window.Width != expanded.Width || window.Height != expected)
            return false;
        // Размер окна не меняется, когда меняется только прокрутка.
        DrawnScroll(out int scroll, out int visible, out int total);
        if (scroll != _drawnScroll || visible != _drawnVisible || total != _drawnTotal)
            return false;
        // Цвет, непрозрачность, рамка, заголовок и углы не меняют размер окна.
        if (!string.Equals(_drawnLook, LookKey(), StringComparison.Ordinal)) return false;
        return TitleMatches(expanded, expected);
    }

    private string LookKey()
    {
        string opacity = _model.Opacity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        string tabs = _tabs.Length < 2
            ? ""
            : string.Join('\u001e', _tabs.Select(tab => tab.Id + tab.Title + (ReferenceEquals(tab, _model) ? "*" : "")));
        return string.Join('\u001f', _model.Color, opacity, _model.ShowBorder ? "1" : "0", _model.Title, ((int)_corner).ToString(System.Globalization.CultureInfo.InvariantCulture), _rested ? "1" : "0", tabs);
    }

    public event Action<PixelRect, bool>? BoundsChanged;
    public FenceMenu Menu { get; } = new();
    public event Action<int, PixelPoint>? DetachRequested;

    public void Open(PixelRect screen)
    {
        _screen = screen;
        _title = IconGrid.TitleHeight(Monitors.FromRect(screen).Dpi);
        int height = _model.RolledUp ? _title : screen.Height;
        unsafe
        {
            _hwnd = Windowing.Create(
                Windowing.FenceClass,
                WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                WINDOW_STYLE.WS_POPUP,
                screen.X,
                screen.Y,
                screen.Width,
                height,
                this);
        }

        if (_hwnd.IsNull)
        {
            Log.Error("Не удалось создать окно области.");
            return;
        }

        MakeChild(_hwnd);
        if (!_visible)
        {
            PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_HIDE);
            return;
        }

        Redraw(screen.WithSize(screen.Width, height));
    }

    public void Close()
    {
        Windowing.Destroy(_titleHwnd);
        Windowing.Destroy(_hwnd);
        _titleHwnd = HWND.Null;
        _hwnd = HWND.Null;
    }

    // Угол входит в LookKey. После смены оформления окно перерисует ShowAt.
    public void UseCorner(FenceCorner corner) => _corner = corner;

    public void ShowAt(PixelRect screen)
    {
        if (_hwnd.IsNull || IsInteracting) return;
        _screen = screen;
        _title = IconGrid.TitleHeight(Monitors.FromRect(screen).Dpi);
        int height = _model.RolledUp ? _title : screen.Height;
        var visual = screen.WithSize(screen.Width, height);
        Redraw(visual);
    }

    public void SetVisible(bool visible)
    {
        if (_visible == visible && !_hwnd.IsNull) return;
        _visible = visible;
        if (_hwnd.IsNull) return;
        var command = visible ? SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE : SHOW_WINDOW_CMD.SW_HIDE;
        PInvoke.ShowWindow(_hwnd, command);
        if (!_titleHwnd.IsNull) PInvoke.ShowWindow(_titleHwnd, command);
        if (visible) Redraw(Visual());
    }

    public FenceEdge HitAt(PixelPoint screen)
    {
        if (!_visible || !IsAlive) return FenceEdge.Miss;
        var visual = WindowRect();
        var client = new PixelPoint(screen.X - visual.X, screen.Y - visual.Y);
        if (client.X < 0 || client.Y < 0 || client.X >= visual.Width || client.Y >= visual.Height)
            return FenceEdge.Miss;
        if (_screen.Width > 0 && _screen.Height > 0)
            _screen = new PixelRect(visual.X, visual.Y, _screen.Width, _screen.Height);
        else
            _screen = visual;
        return HitTest(client);
    }

    public int TabAt(PixelPoint screen)
    {
        if (_tabs.Length < 2 || _title <= 0) return -1;
        var visual = Visual();
        return FencePainter.TabIndex(visual.Width, _title, _tabs.Length, screen.X - visual.X, screen.Y - visual.Y);
    }

    public bool CanScroll => !_model.RolledUp && _model.ScrollTotal > _model.ScrollVisible;

    public bool OverScroll(PixelPoint screen)
    {
        if (!CanScroll || !_visible || !IsAlive) return false;
        var visual = WindowRect();
        return FencePainter.OverScroll(visual.Width, visual.Height, _title, _model.ScrollVisible, _model.ScrollTotal, _model.Scroll, screen.X - visual.X, screen.Y - visual.Y);
    }

    public bool ScrollFraction(PixelPoint screen, out double fraction)
    {
        fraction = 0;
        if (!CanScroll) return false;
        var visual = WindowRect();
        if (!FencePainter.TryScrollBar(visual.Width, visual.Height, _title, _model.ScrollVisible, _model.ScrollTotal, _model.Scroll, out var bar))
            return false;
        fraction = FencePainter.ScrollFraction(bar, screen.Y - visual.Y);
        return true;
    }

    public void ShowScroll(double? fraction)
    {
        if (_thumbFraction == fraction && _drawnScroll == _model.Scroll) return;
        _thumbFraction = fraction;
        if (_hwnd.IsNull || IsInteracting) return;
        Redraw(Visual());
    }

    private PixelRect WindowRect()
    {
        if (!GetWindowRect(_hwnd, out var rect)) return Visual();
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return Visual();
        return new PixelRect(rect.Left, rect.Top, width, height);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(HWND hwnd, out NativeRect rect);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    public void DragBegin(FenceEdge edge, PixelPoint screen, bool fromDetach = false) =>
        _drag.Begin(edge, screen, Visual(), _screen, _tabs.Length, fromDetach);

    public void CancelDrag() => _drag.Cancel();

    public void DragMove(PixelPoint screen)
    {
        if (_moving || !IsInteracting) return;
        var bounds = _drag.Move(screen, _title, _model.RolledUp, _tabs.Length, out int detach);
        if (detach >= 0) DetachRequested?.Invoke(detach, screen);
        if (bounds is not { } next) return;
        var visual = Visual();
        if (next == visual) return;
        bool sizeChanged = next.Width != visual.Width || next.Height != visual.Height;
        _screen = _model.RolledUp ? next.WithSize(next.Width, _screen.Height) : next;
        _moving = true;
        try
        {
            BoundsChanged?.Invoke(_screen, false);
            DrawnScroll(out int scroll, out int visible, out int total);
            bool stale = scroll != _drawnScroll || visible != _drawnVisible || total != _drawnTotal;
            Redraw(next, sizeChanged || stale);
        }
        finally
        {
            _moving = false;
        }
    }

    public bool TakeTitleDrop(out PixelPoint point) => _drag.TakeTitleDrop(out point);

    public void DragEnd(PixelPoint point, bool commitDrop)
    {
        if (!IsInteracting) return;
        _drag.End(point, commitDrop);
        BoundsChanged?.Invoke(_screen, true);
    }

    public void RequestRollup()
    {
        _drag.Cancel();
        PInvoke.ReleaseCapture();
        Menu.Rollup();
    }

    public void ShowContextMenu(PixelPoint point) => Menu.Show(_model, point);

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        var target = new HWND(hwnd);
        switch (message)
        {
            case 0x000F:
                PaintFrame(target);
                return 0;
            case 0x0014:
                return 1;
            case MouseActivate:
                return NoActivate;
            case SetCursor:
                return 1;
            case LeftButtonDown:
            case MouseMove:
            case LeftButtonUp:
            case LeftButtonDouble:
            case RightButtonUp:
                return 0;
        }

        return PInvoke.DefWindowProc(target, message, wParam, lParam);
    }

    public bool SetRested(bool rested)
    {
        if (IsInteracting) rested = false;
        if (_rested == rested) return false;
        _rested = rested;
        _bodyAlpha = 0;
        _titleAlpha = 0;
        if (_visible) Redraw(Visual());
        return true;
    }

    private void Redraw(PixelRect visual, bool paint = true)
    {
        if (!_visible) return;
        _host.Place(_hwnd, visual);
        byte body = _rested ? FencePainter.RestedAlpha(_model.Opacity) : FencePainter.BodyAlpha(_model.Opacity);
        ApplyAlpha(_hwnd, body, ref _bodyAlpha);
        if (paint)
            PaintWindow(_hwnd);

        EnsureTitle(visual);
        if (_titleHwnd.IsNull) return;
        int cover = FencePainter.TitleCover(visual.Height, _title);
        _host.Place(_titleHwnd, new PixelRect(visual.X, visual.Y, visual.Width, cover));
        ApplyAlpha(_titleHwnd, FencePainter.TitleFrom(body), ref _titleAlpha);
        if (paint)
        {
            PaintWindow(_titleHwnd);
            _drawnLook = LookKey();
        }
    }

    private void ApplyAlpha(HWND hwnd, byte alpha, ref byte applied)
    {
        if (hwnd.IsNull || applied == alpha) return;
        var keyed = PInvoke.SetLayeredWindowAttributes(
            hwnd,
            (Windows.Win32.Foundation.COLORREF)0x00FF00FFu,
            alpha,
            LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_COLORKEY | LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        if (keyed.Value == 0)
        {
            if (!_layeredFailed)
            {
                _layeredFailed = true;
                Log.Error($"SetLayeredWindowAttributes: {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
            }

            return;
        }

        applied = alpha;
    }

    private void EnsureTitle(PixelRect visual)
    {
        if (!_titleHwnd.IsNull)
        {
            if (PInvoke.IsWindow(_titleHwnd).Value != 0) return;
            Windowing.Destroy(_titleHwnd);
            _titleHwnd = HWND.Null;
            _titleAlpha = 0;
        }
        unsafe
        {
            _titleHwnd = Windowing.Create(
                Windowing.FenceClass,
                WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                WINDOW_STYLE.WS_POPUP,
                visual.X,
                visual.Y,
                Math.Max(1, visual.Width),
                Math.Max(1, _title),
                this);
        }

        if (_titleHwnd.IsNull)
        {
            if (!_titleFailed)
            {
                _titleFailed = true;
                Log.Error("Не удалось создать заголовок области.");
            }

            return;
        }

        _titleFailed = false;
        MakeChild(_titleHwnd);
        _titleAlpha = 0;
    }

    private void PaintWindow(HWND hwnd)
    {
        if (hwnd.IsNull) return;
        PaintInto(hwnd, PInvoke.GetDC(hwnd), release: true);
        Windows.Win32.Foundation.RECT? entire = null;
        PInvoke.InvalidateRect(hwnd, entire, false);
    }

    private void PaintFrame(HWND hwnd)
    {
        var info = new PaintInfo();
        var dc = BeginPaint(hwnd, ref info);
        try
        {
            PaintInto(hwnd, (Windows.Win32.Graphics.Gdi.HDC)dc, release: false);
        }
        finally
        {
            EndPaint(hwnd, ref info);
        }
    }

    private void PaintInto(HWND hwnd, Windows.Win32.Graphics.Gdi.HDC dc, bool release)
    {
        if (dc.IsNull) return;
        var visual = Visual();
        try
        {
            using var graphics = System.Drawing.Graphics.FromHdc(dc);
            int visible = _model.RolledUp ? 0 : _model.ScrollVisible;
            int total = _model.RolledUp ? 0 : _model.ScrollTotal;
            var color = FencePainter.Parse(_model.Color);
            if (_rested) color = FencePainter.Lighten(color);
            IReadOnlyList<string>? tabs = _tabs.Length > 1 ? _tabs.Select(tab => tab.Title).ToArray() : null;
            int activeTab = Array.FindIndex(_tabs, tab => ReferenceEquals(tab, _model));
            FencePainter.Draw(graphics, visual.Width, visual.Height, color, _model.Title, _title, _corner, _model.ShowBorder, visible, total, _model.Scroll, _thumbFraction, tabs, Math.Max(0, activeTab));
            if (hwnd == _hwnd)
            {
                _drawnScroll = _model.RolledUp ? 0 : _model.Scroll;
                _drawnVisible = visible;
                _drawnTotal = total;
            }
        }
        finally
        {
            if (release) PInvoke.ReleaseDC(hwnd, dc);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint BeginPaint(Windows.Win32.Foundation.HWND hwnd, ref PaintInfo paint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int EndPaint(Windows.Win32.Foundation.HWND hwnd, ref PaintInfo paint);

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

    private void MakeChild(HWND hwnd)
    {
        int style = (int)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        int visible = _visible ? (int)WINDOW_STYLE.WS_VISIBLE : 0;
        style = (style & ~unchecked((int)WINDOW_STYLE.WS_POPUP) & ~unchecked((int)WINDOW_STYLE.WS_VISIBLE))
            | (int)WINDOW_STYLE.WS_CHILD | visible | (int)WINDOW_STYLE.WS_CLIPSIBLINGS;
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, style);
        int extended = (int)PInvoke.GetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        extended |= (int)WINDOW_EX_STYLE.WS_EX_LAYERED;
        PInvoke.SetWindowLongPtr(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, extended);
        PInvoke.SetParent(hwnd, _host.Progman);
    }

    private PixelRect Visual()
    {
        int height = _model.RolledUp ? _title : _screen.Height;
        return new PixelRect(_screen.X, _screen.Y, _screen.Width, height);
    }

    private void DrawnScroll(out int scroll, out int visible, out int total)
    {
        if (_model.RolledUp)
        {
            scroll = 0;
            visible = 0;
            total = 0;
            return;
        }

        scroll = _model.Scroll;
        visible = _model.ScrollVisible;
        total = _model.ScrollTotal;
    }

    private FenceEdge HitTest(PixelPoint client)
    {
        var visual = Visual();
        if (!_model.RolledUp && FencePainter.OverGrip(visual.Width, visual.Height, _title, _corner, client.X, client.Y))
            return FenceEdge.BottomRight;
        if (CanScroll && FencePainter.OverScroll(visual.Width, visual.Height, _title, _model.ScrollVisible,
            _model.ScrollTotal, _model.Scroll, client.X, client.Y)) return FenceEdge.Body;
        uint dpi = Monitors.FromRect(visual).Dpi;
        int grip = IconGrid.EdgeGrip(dpi);
        int topGrip = IconGrid.TopGrip(dpi);
        bool left = client.X < grip;
        bool right = client.X >= visual.Width - grip;
        bool top = !_model.RolledUp && client.Y < topGrip;
        bool bottom = !_model.RolledUp && client.Y >= visual.Height - grip;
        if (top && left) return FenceEdge.TopLeft;
        if (top && right) return FenceEdge.TopRight;
        if (bottom && left) return FenceEdge.BottomLeft;
        if (bottom && right) return FenceEdge.BottomRight;
        if (left) return FenceEdge.Left;
        if (right) return FenceEdge.Right;
        if (top) return FenceEdge.Top;
        if (bottom) return FenceEdge.Bottom;
        if (client.Y < _title) return FenceEdge.Title;
        return FenceEdge.Body;
    }

    private bool TitleMatches(PixelRect origin, int bodyHeight)
    {
        if (_titleHwnd.IsNull || PInvoke.IsWindow(_titleHwnd).Value == 0) return false;
        if (!GetWindowRect(_titleHwnd, out var rect)) return false;
        int cover = FencePainter.TitleCover(bodyHeight, _title > 0 ? _title : bodyHeight);
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        return rect.Left == origin.X && rect.Top == origin.Y && width == origin.Width && height == cover;
    }

    public static int CursorFor(FenceEdge hit) => hit switch
    {
        FenceEdge.Left or FenceEdge.Right => 32644,
        FenceEdge.Top or FenceEdge.Bottom => 32645,
        FenceEdge.TopLeft or FenceEdge.BottomRight => 32642,
        FenceEdge.TopRight or FenceEdge.BottomLeft => 32643,
        FenceEdge.Title => 32646,
        _ => 32512
    };

}

internal enum FenceEdge
{
    Miss,
    Body,
    Title,
    Left,
    Right,
    Top,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

internal readonly record struct FenceTarget(FenceWindow Window, FenceEdge Edge);
