using System.Runtime.InteropServices;
using Corral.Fences;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Desktop;

internal sealed class DesktopGestures : IDisposable
{
    private const int MouseMove = 0x0200;
    private const int LeftButtonDown = 0x0201;
    private const int LeftButtonUp = 0x0202;
    private const int RightButtonDown = 0x0204;
    private const int RightButtonUp = 0x0205;
    private const int MouseWheel = 0x020A;

    internal const int ClickSlop = 8;
    internal const int DoubleClickSlop = 6;
    private const uint Injected = 1;

    private readonly LayoutEngine _layout;
    private readonly Func<IReadOnlyList<DesktopIcon>> _icons;
    private HOOKPROC? _procedure;
    private HHOOK _hook;
    private PixelPoint _menuStart;
    private uint _lastLeftUp;
    private PixelPoint _lastLeftPoint;
    private bool _chromeDown;
    private FenceWindow? _chromeWindow;
    private bool _applyPosted;
    private bool _flushing;
    private bool _flushAgain;
    private PixelPoint _hoverPoint;
    private bool _hoverReady;
    private bool _captureDown;
    private bool _desktopPressed;
    private bool _gripWanted;
    private FenceEdge _cursorEdge = FenceEdge.Miss;
    private bool _gripReady;
    private volatile bool _gripPosted;
    private System.Threading.Timer? _gripTimer;
    private FenceWindow? _menuWindow;
    private PixelPoint _menuPoint;
    private bool _menuReady;

    public AreaPointer Pointer { get; } = new();
    public ScrollGesture Scroll { get; } = new();
    public SelectionBand Selection { get; } = new();

    public DesktopGestures(LayoutEngine layout, Func<IReadOnlyList<DesktopIcon>> icons)
    {
        _layout = layout;
        _icons = icons;
    }

    private string? _pressedIcon;
    private PixelPoint _pressedIconAt;
    private PixelPoint _pressedIconPos;

    public event Action? QuickHideToggle;
    public event Action<FenceWindow, PixelPoint>? MenuRequested;

    public event Action<string, PixelPoint, PixelPoint>? IconDropped;

    public event Action? DragPressed;
    public event Action? DragReleased;
    public bool IsInstalled => !_hook.IsNull;

    public Func<PixelPoint, FenceTarget?>? HitFence { get; set; }

    public Action<Action>? Later { get; set; }

    public Action<PixelPoint>? Hover { get; set; }

    public bool IsIconDrag(PixelPoint point) =>
        _pressedIcon != null && _pressedIconAt.DistanceTo(point) >= LayoutEngine.DragThreshold;

    public void Install() => Reinstall();

    public void Reinstall()
    {
        if (Selection.Active || Scroll.Active || Pointer.Active || _chromeDown || MouseButtonHeld()) return;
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

        Selection.Dispose();
        _gripTimer?.Dispose();
    }

    private LRESULT Hook(int code, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            return HookCore(code, wParam, lParam);
        }
        catch (Exception exception)
        {
            Log.Error("Хук мыши прерван.", exception);
            CancelGesture();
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
            if ((info.Flags & Injected) != 0 || info.Extra == SelectionBand.ReplayStamp)
            {
                unsafe
                {
                    return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
                }
            }

            var point = new PixelPoint(info.X, info.Y);
            int message = (int)wParam.Value;
            if (message == MouseWheel && !Pointer.Active && !Selection.Active && !Scroll.Active)
            {
                int delta = (short)(info.MouseData >> 16);
                if (delta != 0 && TryWheel(point, delta))
                    return new LRESULT(1);
            }

            if (message == MouseMove && Scroll.Active)
            {
                Scroll.Move(point);
                PostApply();
            }

            if (message == MouseMove && !Pointer.Active && !Selection.Active)
            {
                if (_pressedIcon != null || _layout.TracksHover)
                {
                    _hoverPoint = point;
                    _hoverReady = true;
                    PostApply();
                }
                NoteGrip(point);
            }
            if (message == RightButtonDown && Pointer.Active)
            {
                Pointer.End(point, info.Time, useLastMove: true);
                PostApply();
            }

            if (message == LeftButtonDown && Selection.Active)
            {
                Selection.End(point, cancel: true);
                PostApply();
            }

            if (message == LeftButtonDown && !Pointer.Finishing)
            {
                _pressedIcon = null;
                if (OnDesktop(point))
                {
                    var icon = _layout.IconAt(point, _icons());
                    if (icon == null && HitFence?.Invoke(point) is { } hit)
                    {
                        if (hit.Edge is not (FenceEdge.Miss or FenceEdge.Body))
                        {
                            Pointer.Begin(hit, point);
                            return new LRESULT(1);
                        }
                        if (hit.Window.OverScroll(point))
                        {
                            Scroll.Begin(hit.Window, point);
                            PostApply();
                            return new LRESULT(1);
                        }
                    }

                    _pressedIcon = icon?.Key;
                    _pressedIconAt = point;
                    _pressedIconPos = icon?.Position ?? point;
                    _captureDown = true;
                    _desktopPressed = true;
                    PostApply();
                }
            }

            if (message == MouseMove && Pointer.Active)
            {
                Pointer.Move(point);
                PostApply();
            }

            if (message == LeftButtonUp && Scroll.Active)
            {
                Scroll.End(point);
                PostApply();
                return new LRESULT(1);
            }

            if (message == LeftButtonUp && Pointer.Active)
            {
                Pointer.End(point, info.Time);
                PostApply();
                return new LRESULT(1);
            }

            if (message == RightButtonDown && !Selection.Finishing && TryBackground(point, out var target))
            {
                if (target is { } menu)
                {
                    _chromeDown = true;
                    _chromeWindow = menu.Window;
                    _menuStart = point;
                }
                else
                    Selection.Begin(point);
                return new LRESULT(1);
            }

            if (message == RightButtonUp && _chromeDown)
            {
                _chromeDown = false;
                var window = _chromeWindow;
                _chromeWindow = null;
                if (window != null && _menuStart.DistanceTo(point) < ClickSlop)
                {
                    _menuWindow = window;
                    _menuPoint = _menuStart;
                    _menuReady = true;
                    PostApply();
                }

                return new LRESULT(1);
            }

            if (message == MouseMove && Selection.Active && Selection.Move(point))
                PostApply();

            if (message == RightButtonUp && Selection.Active)
            {
                Selection.End(point);
                PostApply();
                return new LRESULT(1);
            }
            else if (message == LeftButtonUp)
            {
                if (_desktopPressed) DragReleased?.Invoke();
                _desktopPressed = false;
                uint now = info.Time;
                if (now - _lastLeftUp < PInvoke.GetDoubleClickTime()
                    && _lastLeftPoint.DistanceTo(point) < DoubleClickSlop
                    && TryBackground(point, out var chrome) && chrome == null)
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

        Scroll.Flush();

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
                _gripTimer.Change(16, 100);
            }
            else
            {
                _gripTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            }
        }

        Pointer.Flush();
        Selection.Flush();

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
        _captureDown = false;
        _desktopPressed = false;
        _pressedIcon = null;
        Scroll.Cancel();
        _menuReady = false;
        _menuWindow = _chromeWindow = null;
        _chromeDown = false;
        Selection.Cancel();
        Pointer.Cancel();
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
        if (!OnDesktop(point)) return FenceEdge.Miss;
        var found = HitFence?.Invoke(point);
        if (found == null) return FenceEdge.Miss;
        var edge = found.Value.Edge;
        if (edge is FenceEdge.Miss or FenceEdge.Body) return FenceEdge.Miss;
        if (_layout.IconAt(point, _icons()) != null) return FenceEdge.Miss;
        return edge;
    }

    private void ReassertGrip()
    {
        _gripPosted = false;
        if (_cursorEdge == FenceEdge.Miss || Pointer.Active || Selection.Active)
        {
            _cursorEdge = FenceEdge.Miss;
            _gripWanted = false;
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
        Scroll.AddWheel(found.Value.Window, delta);
        PostApply();
        return true;
    }

    internal static bool OnDesktop(PixelPoint point)
    {
        var window = PInvoke.WindowFromPoint(new System.Drawing.Point(point.X, point.Y));
        return BelongsToDesktop(window);
    }

    private bool TryBackground(PixelPoint point, out FenceTarget? chrome)
    {
        chrome = null;
        var window = PInvoke.WindowFromPoint(new System.Drawing.Point(point.X, point.Y));
        if (!BelongsToDesktop(window) || _layout.IconAt(point, _icons()) != null) return false;
        if (HitFence?.Invoke(point) is { } target && target.Edge != FenceEdge.Miss)
        {
            if (target.Edge == FenceEdge.Body) return false;
            chrome = target;
            return true;
        }

        return Windowing.ClassNameOf(window) is not (Windowing.FenceClass or Windowing.RubberClass);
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
