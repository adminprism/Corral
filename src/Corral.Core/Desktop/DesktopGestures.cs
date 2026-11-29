using System.Runtime.InteropServices;
using Corral.Fences;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal sealed class DesktopGestures : INativeWindow, IDisposable
{
    private const int MouseMove = 0x0200;
    private const int LeftButtonDown = 0x0201;
    private const int LeftButtonUp = 0x0202;
    private const int RightButtonDown = 0x0204;
    private const int RightButtonUp = 0x0205;
    private const int MouseWheel = 0x020A;

    private const int ClickSlop = 8;
    private const int DoubleClickSlop = 6;
    private const int MinGesture = 48;

    private readonly LayoutEngine _layout;
    private readonly Func<IReadOnlyList<DesktopIcon>> _icons;
    private HOOKPROC? _procedure;
    private HHOOK _hook;
    private HWND _band;
    private bool _rightDown;
    private bool _dragging;
    private PixelPoint _start;
    private uint _lastLeftUp;
    private PixelPoint _lastLeftPoint;
    private bool _chromeDown;
    private FenceWindow? _chromeWindow;
    private bool _pointerActive;
    private FenceWindow? _pointerWindow;
    private FenceEdge _pointerEdge;
    private PixelPoint _pointerStart;
    private uint _titleClickTime;
    private PixelPoint _titleClickPoint;
    private PixelPoint _lastMove;
    private bool _hasMove;
    private bool _applyPosted;
    private bool _flushing;
    private bool _flushAgain;
    private PixelPoint _movePoint;
    private bool _moveReady;
    private PixelPoint _leftUpPoint;
    private uint _leftUpTime;
    private bool _leftUpReady;
    private PixelPoint _bandPoint;
    private bool _bandReady;
    private PixelPoint _hoverPoint;
    private bool _hoverReady;
    private bool _captureDown;
    private bool _gripWanted;
    private FenceEdge _cursorEdge = FenceEdge.Miss;
    private bool _gripReady;
    private volatile bool _gripPosted;
    private System.Threading.Timer? _gripTimer;
    private PixelPoint _rightUpPoint;
    private bool _rightUpReady;
    private bool _replayRightClick;
    private FenceWindow? _menuWindow;
    private PixelPoint _menuPoint;
    private bool _menuReady;
    private bool _scrollDrag;
    private bool _scrollReady;
    private bool _scrollEnd;
    private FenceWindow? _scrollWindow;
    private PixelPoint _scrollPoint;
    private bool _wheelReady;
    private FenceWindow? _wheelWindow;
    private int _wheelSteps;

    public DesktopGestures(LayoutEngine layout, Func<IReadOnlyList<DesktopIcon>> icons)
    {
        _layout = layout;
        _icons = icons;
    }

    private string? _pressedIcon;
    private PixelPoint _pressedIconAt;
    private PixelPoint _pressedIconPos;

    public event Action<PixelRect>? FenceDrawn;
    public event Action? QuickHideToggle;
    public event Action<FenceWindow>? Rollup;
    public event Action<FenceWindow, PixelPoint>? MenuRequested;
    public event Action<FenceWindow, int>? TabChosen;

    public event Action<string, PixelPoint, PixelPoint>? IconDropped;

    public event Action? DragPressed;

    public event Action<FenceWindow, PixelPoint, bool>? ScrollTo;

    public event Action<FenceWindow, int>? Wheel;

    public Func<PixelPoint, string?>? IconAt { get; set; }

    public Func<string, PixelPoint?>? IconPosition { get; set; }

    public Func<PixelPoint, FenceTarget?>? HitFence { get; set; }

    public Action<Action>? Later { get; set; }

    public Action<PixelPoint>? Hover { get; set; }

    public bool IsIconDrag(PixelPoint point) =>
        _pressedIcon != null && _pressedIconAt.DistanceTo(point) >= LayoutEngine.DragThreshold;

    public void Retarget(FenceWindow window)
    {
        _pointerWindow = window;
        _pointerEdge = FenceEdge.Title;
        _pointerActive = true;
    }

    public void Install() => Reinstall();

    public void Reinstall()
    {
        if (_rightDown || _pointerActive || _chromeDown || MouseButtonHeld()) return;
        if (!_hook.IsNull)
        {
            PInvoke.UnhookWindowsHookEx(_hook);
            _hook = default;
        }

        _procedure = Hook;
        unsafe
        {
            _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, _procedure, HINSTANCE.Null, 0);
        }

        if (_hook.IsNull) Log.Error("Не удалось поставить хук мыши для жестов стола.");
    }

    private static bool MouseButtonHeld() =>
        (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0 || (PInvoke.GetAsyncKeyState(0x02) & 0x8000) != 0;

    public void Dispose()
    {
        if (!_hook.IsNull)
        {
            PInvoke.UnhookWindowsHookEx(_hook);
            _hook = default;
        }

        if (!_band.IsNull) Windowing.Destroy(_band);
        _gripTimer?.Dispose();
    }

    public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam) =>
        PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);

    private LRESULT Hook(int code, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            return HookCore(code, wParam, lParam);
        }
        catch (Exception exception)
        {
            Log.Error("Хук мыши прерван.", exception);
            CancelPointer();
            unsafe
            {
                return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
            }
        }
    }

    private LRESULT HookCore(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<MouseHook>(lParam);
            if ((info.Flags & Injected) != 0 || info.Extra == ReplayStamp)
            {
                unsafe
                {
                    return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
                }
            }

            var point = new PixelPoint(info.X, info.Y);
            int message = (int)wParam.Value;
            if (message == MouseWheel && !_pointerActive && !_rightDown && !_scrollDrag)
            {
                int delta = (short)(info.MouseData >> 16);
                if (delta != 0 && TryWheel(point, delta))
                    return new LRESULT(1);
            }

            if (message == MouseMove && _scrollDrag)
            {
                _scrollPoint = point;
                _scrollReady = true;
                PostApply();
            }

            if (message == MouseMove && !_pointerActive && !_rightDown)
            {
                _hoverPoint = point;
                _hoverReady = true;
                PostApply();
                NoteGrip(point);
            }
            if (message == RightButtonDown && _pointerActive)
            {
                _leftUpPoint = _hasMove ? _lastMove : point;
                _leftUpTime = info.Time;
                _leftUpReady = true;
                _pointerActive = false;
                PostApply();
            }

            if (message == LeftButtonDown && _rightDown)
            {
                _rightDown = false;
                _dragging = false;
                _bandReady = false;
                _replayRightClick = false;
                _rightUpReady = true;
                _rightUpPoint = point;
                PostApply();
            }

            if (message == LeftButtonDown && !_leftUpReady)
            {
                _pressedIcon = null;
                if (TryChrome(point, out var chrome))
                {
                    _pointerWindow = chrome.Window;
                    _pointerEdge = chrome.Edge;
                    _pointerStart = point;
                    _lastMove = point;
                    _hasMove = false;
                    _moveReady = false;
                    _pointerActive = true;
                    chrome.Window.DragBegin(chrome.Edge, point);
                    Windowing.SetCursor(FenceWindow.CursorFor(chrome.Edge));
                    return new LRESULT(1);
                }

                if (TryScrollBar(point, out var scrolled))
                {
                    _scrollWindow = scrolled;
                    _scrollDrag = true;
                    _scrollPoint = point;
                    _scrollReady = true;
                    PostApply();
                    return new LRESULT(1);
                }

                _pressedIcon = IconAt?.Invoke(point);
                _pressedIconAt = point;
                _pressedIconPos = point;
                if (_pressedIcon != null && IconPosition?.Invoke(_pressedIcon) is PixelPoint iconPos)
                    _pressedIconPos = iconPos;
                if (!OnDesktop(point))
                    _pressedIcon = null;
                else
                {
                    _captureDown = true;
                    PostApply();
                }
            }

            if (message == MouseMove && _pointerActive && _pointerWindow != null)
            {
                Windowing.SetCursor(FenceWindow.CursorFor(_pointerEdge));
                _movePoint = point;
                _lastMove = point;
                _hasMove = true;
                _moveReady = true;
                PostApply();
            }

            if (message == LeftButtonUp && _scrollDrag)
            {
                _scrollPoint = point;
                _scrollReady = true;
                _scrollEnd = true;
                _scrollDrag = false;
                PostApply();
                return new LRESULT(1);
            }

            if (message == LeftButtonUp && _pointerActive)
            {
                _leftUpPoint = point;
                _leftUpTime = info.Time;
                _leftUpReady = true;
                _pointerActive = false;
                PostApply();
                return new LRESULT(1);
            }

            if (message == RightButtonDown && !_rightUpReady && TryChrome(point, out var menu))
            {
                _chromeDown = true;
                _chromeWindow = menu.Window;
                _start = point;
                return new LRESULT(1);
            }

            if (message == RightButtonUp && _chromeDown)
            {
                _chromeDown = false;
                var window = _chromeWindow;
                _chromeWindow = null;
                if (window != null && _start.DistanceTo(point) < ClickSlop)
                {
                    _menuWindow = window;
                    _menuPoint = _start;
                    _menuReady = true;
                    PostApply();
                }

                return new LRESULT(1);
            }

            if (message == RightButtonDown && !_rightUpReady && IsEmptyDesktop(point))
            {
                _rightDown = true;
                _dragging = false;
                _bandReady = false;
                _start = point;
                _bandPoint = point;
                return new LRESULT(1);
            }

            if (message == MouseMove && _rightDown)
            {
                if (!_dragging && _start.DistanceTo(point) > ClickSlop)
                    _dragging = true;
                if (_dragging)
                {
                    _bandPoint = point;
                    _bandReady = true;
                    PostApply();
                }
            }

            if (message == RightButtonUp && _rightDown)
            {
                if (!_dragging && _start.DistanceTo(point) > ClickSlop)
                {
                    _dragging = true;
                    _bandPoint = point;
                }

                _rightUpPoint = point;
                _rightUpReady = true;
                _rightDown = false;
                _replayRightClick = !_dragging;
                PostApply();
                return new LRESULT(1);
            }
            else if (message == LeftButtonUp)
            {
                uint now = info.Time;
                if (now - _lastLeftUp < PInvoke.GetDoubleClickTime()
                    && _lastLeftPoint.DistanceTo(point) < DoubleClickSlop
                    && IsEmptyDesktop(point))
                {
                    QuickHideToggle?.Invoke();
                }

                _lastLeftUp = now;
                _lastLeftPoint = point;
                if (_pressedIcon != null && _pressedIconAt.DistanceTo(point) >= LayoutEngine.DragThreshold && OnDesktop(point))
                {
                    var key = _pressedIcon;
                    var at = point;
                    var estimated = _pressedIconPos + (point - _pressedIconAt);
                    if (Later == null)
                        IconDropped?.Invoke(key, at, estimated);
                    else
                        Later(() => IconDropped?.Invoke(key, at, estimated));
                }

                _pressedIcon = null;
            }
        }

        unsafe
        {
            return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
        }
    }

    private void PostApply()
    {
        if (_flushing)
        {
            _flushAgain = true;
            return;
        }

        if (_applyPosted) return;
        _applyPosted = true;
        if (Later == null)
            Flush();
        else
            Later(Flush);
    }

    private void Flush()
    {
        if (_flushing)
        {
            _flushAgain = true;
            return;
        }

        _flushing = true;
        try
        {
            do
            {
                _flushAgain = false;
                _applyPosted = false;
                try
                {
                    ApplyPending();
                }
                catch (Exception exception)
                {
                    Log.Error("Жест стола прерван.", exception);
                    CancelGesture();
                    break;
                }
            }
            while (_flushAgain);
        }
        finally
        {
            _flushing = false;
            if (_flushAgain)
                PostApply();
        }
    }

    private void ApplyPending()
    {
        if (_captureDown)
        {
            _captureDown = false;
            DragPressed?.Invoke();
        }

        if (_hoverReady)
        {
            _hoverReady = false;
            Hover?.Invoke(_hoverPoint);
        }

        if (_scrollReady && _scrollWindow != null)
        {
            _scrollReady = false;
            var window = _scrollWindow;
            var at = _scrollPoint;
            bool ended = _scrollEnd;
            if (_scrollEnd)
            {
                _scrollEnd = false;
                _scrollWindow = null;
            }

            ScrollTo?.Invoke(window, at, ended);
        }

        if (_wheelReady && _wheelWindow != null)
        {
            _wheelReady = false;
            var window = _wheelWindow;
            int steps = _wheelSteps;
            _wheelWindow = null;
            Wheel?.Invoke(window, steps);
        }

        if (_gripReady)
        {
            _gripReady = false;
            if (_gripWanted)
            {
                Windowing.SetCursor(FenceWindow.CursorFor(_cursorEdge));
                _gripTimer ??= new System.Threading.Timer(_ =>
                {
                    if (_gripPosted) return;
                    _gripPosted = true;
                    Later?.Invoke(ReassertGrip);
                }, null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
                _gripTimer.Change(16, 16);
            }
            else
            {
                _gripTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            }
        }

        if (_moveReady && _pointerWindow != null)
        {
            _moveReady = false;
            _pointerWindow.DragMove(_movePoint);
        }

        if (_leftUpReady)
        {
            _leftUpReady = false;
            var point = ReleasePoint(_leftUpPoint);
            _pointerWindow?.DragMove(point);
            FinishPointer(point, _leftUpTime);
        }

        if (_bandReady && _dragging && !_rightUpReady)
        {
            _bandReady = false;
            ShowBand(_start, _bandPoint);
        }

        if (_rightUpReady)
        {
            _rightUpReady = false;
            _bandReady = false;
            bool replay = _replayRightClick;
            _replayRightClick = false;
            HideBand();
            if (_dragging)
            {
                _dragging = false;
                var end = FartherCorner(_start, _bandPoint, _rightUpPoint);
                var rect = Normalize(_start, end);
                if (rect.Width >= MinGesture && rect.Height >= MinGesture)
                {
                    Log.Info($"Жест области: {rect.X},{rect.Y} {rect.Width}×{rect.Height}");
                    FenceDrawn?.Invoke(rect);
                }
                else
                {
                    ReplayRightClick();
                }
            }
            else if (replay)
            {
                ReplayRightClick();
            }
        }

        if (_menuReady)
        {
            _menuReady = false;
            var window = _menuWindow;
            _menuWindow = null;
            if (window != null)
                MenuRequested?.Invoke(window, _menuPoint);
        }
    }

    private void CancelGesture()
    {
        _moveReady = false;
        _leftUpReady = false;
        _bandReady = false;
        _rightUpReady = false;
        _replayRightClick = false;
        _menuReady = false;
        _rightDown = false;
        _dragging = false;
        _chromeDown = false;
        HideBand();
        CancelPointer();
    }

    private PixelPoint ReleasePoint(PixelPoint up)
    {
        // A swallowed drag can report the button-up at the original press point.
        if (_hasMove
            && _pointerStart.DistanceTo(up) < ClickSlop
            && _pointerStart.DistanceTo(_lastMove) > 24)
            return _lastMove;
        return up;
    }

    private void FinishPointer(PixelPoint point, uint time)
    {
        var window = _pointerWindow;
        var edge = _pointerEdge;
        var start = _pointerStart;
        _pointerActive = false;
        _pointerWindow = null;
        window?.DragEnd(point, commitDrop: true);
        if (window != null && edge == FenceEdge.Title && start.DistanceTo(point) < ClickSlop)
        {
            int tab = window.TabAt(start);
            if (tab >= 0)
                TabChosen?.Invoke(window, tab);
        }

        if (window == null || edge != FenceEdge.Title || start.DistanceTo(point) >= DoubleClickSlop) return;
        if (time - _titleClickTime < PInvoke.GetDoubleClickTime() && _titleClickPoint.DistanceTo(point) < DoubleClickSlop)
        {
            _titleClickTime = 0;
            Rollup?.Invoke(window);
            return;
        }

        _titleClickTime = time;
        _titleClickPoint = point;
    }

    private void CancelPointer()
    {
        if (!_pointerActive) return;
        _pointerActive = false;
        var window = _pointerWindow;
        _pointerWindow = null;
        try
        {
            window?.DragEnd(default, commitDrop: false);
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось завершить перетаскивание области.", exception);
        }
    }

    private void NoteGrip(PixelPoint point)
    {
        var edge = CursorEdge(point);
        if (edge != FenceEdge.Miss)
            Windowing.SetCursor(FenceWindow.CursorFor(edge));
        else if (_cursorEdge != FenceEdge.Miss && OnDesktop(point))
            Windowing.SetCursor(FenceWindow.CursorFor(FenceEdge.Miss));
        if (edge == _cursorEdge) return;
        _cursorEdge = edge;
        _gripWanted = edge != FenceEdge.Miss;
        _gripReady = true;
        PostApply();
    }

    private FenceEdge CursorEdge(PixelPoint point)
    {
        var found = HitFence?.Invoke(point);
        if (found == null) return FenceEdge.Miss;
        var edge = found.Value.Edge;
        if (edge is FenceEdge.Miss or FenceEdge.Body) return FenceEdge.Miss;
        if (IconAt?.Invoke(point) != null || !OnDesktop(point)) return FenceEdge.Miss;
        return edge;
    }

    private void ReassertGrip()
    {
        _gripPosted = false;
        if (_cursorEdge == FenceEdge.Miss || _pointerActive || _rightDown)
        {
            _gripTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            return;
        }

        PInvoke.GetCursorPos(out var pos);
        var edge = CursorEdge(new PixelPoint(pos.X, pos.Y));
        if (edge == FenceEdge.Miss)
        {
            _cursorEdge = FenceEdge.Miss;
            _gripWanted = false;
            _gripTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            return;
        }

        _cursorEdge = edge;
        Windowing.SetCursor(FenceWindow.CursorFor(edge));
    }

    private bool TryWheel(PixelPoint point, int delta)
    {
        if (!OnDesktop(point)) return false;
        var found = HitFence?.Invoke(point);
        if (found == null || !found.Value.Window.CanScroll) return false;
        int steps = -(delta / 120);
        if (steps == 0) steps = delta > 0 ? -1 : 1;
        _wheelWindow = found.Value.Window;
        _wheelSteps = steps;
        _wheelReady = true;
        PostApply();
        return true;
    }

    private bool TryScrollBar(PixelPoint point, out FenceWindow window)
    {
        window = null!;
        if (!OnDesktop(point) || IconAt?.Invoke(point) != null) return false;
        var found = HitFence?.Invoke(point);
        if (found == null || !found.Value.Window.OverScroll(point)) return false;
        window = found.Value.Window;
        return true;
    }

    private bool TryChrome(PixelPoint point, out FenceTarget hit)
    {
        hit = default;
        if (!OnDesktop(point) || IconAt?.Invoke(point) != null) return false;
        var found = HitFence?.Invoke(point);
        if (found == null || found.Value.Edge is FenceEdge.Miss or FenceEdge.Body) return false;
        hit = found.Value;
        return true;
    }

    private static bool OnDesktop(PixelPoint point)
    {
        var window = PInvoke.WindowFromPoint(new System.Drawing.Point(point.X, point.Y));
        return BelongsToDesktop(window);
    }

    private bool IsEmptyDesktop(PixelPoint point)
    {
        if (_layout.HitsIcon(point, _icons())) return false;
        var overFence = HitFence?.Invoke(point);
        if (overFence is { } target && target.Edge != FenceEdge.Miss) return false;
        var window = PInvoke.WindowFromPoint(new System.Drawing.Point(point.X, point.Y));
        if (window.IsNull) return false;
        var name = Windowing.ClassNameOf(window);
        if (name is Windowing.FenceClass or Windowing.RubberClass) return false;
        return BelongsToDesktop(window);
    }

    private static bool BelongsToDesktop(HWND window)
    {
        if (window.IsNull) return false;
        var name = Windowing.ClassNameOf(window);
        if (name is Windowing.FenceClass or "Progman" or "WorkerW") return true;
        var root = PInvoke.GetAncestor(window, GET_ANCESTOR_FLAGS.GA_ROOT);
        var rootName = Windowing.ClassNameOf(root);
        return rootName is "Progman" or "WorkerW";
    }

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
        input[0].Type = 0;
        input[0].Mouse.Flags = MouseRightDown;
        input[0].Mouse.Extra = ReplayStamp;
        input[1].Type = 0;
        input[1].Mouse.Flags = MouseRightUp;
        input[1].Mouse.Extra = ReplayStamp;
        if (SendInput(2, input, sizeof(InputPacket)) == 2) return;
        Log.Error($"Меню стола не открылось: {Marshal.GetLastWin32Error()}");
    }

    private const uint Injected = 1;
    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    private const nuint ReplayStamp = 0xC011A1;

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

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHook
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint Extra;
    }
}
