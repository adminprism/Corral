using Corral.Fences;
using Corral.Models;
using Windows.Win32;

namespace Corral.Desktop;

// События хука собираются до следующего прохода UI. При отделении
// вкладки окно может смениться прямо во время обработки DragMove.
internal sealed class AreaPointer
{
    private FenceWindow? _window;
    private FenceEdge _edge;
    private PixelPoint _start;
    private PixelPoint? _lastMove;
    private bool _moveReady;
    private PixelPoint _end;
    private uint _time;
    private FenceWindow? _clicked;
    private PixelPoint _clickPoint;
    private uint _clickTime;

    public bool Active => _window != null && !Finishing;
    public bool Finishing { get; private set; }
    public event Action<FenceWindow>? Rollup;
    public event Action<FenceWindow, int>? TabChosen;

    public void Begin(FenceTarget target, PixelPoint point)
    {
        _window = target.Window;
        _edge = target.Edge;
        _start = point;
        _lastMove = null;
        _moveReady = false;
        _window.DragBegin(_edge, point);
        Windowing.SetCursor(FenceWindow.CursorFor(_edge));
    }

    public void Retarget(FenceWindow window)
    {
        _window = window;
        _edge = FenceEdge.Title;
    }

    public void Move(PixelPoint point)
    {
        Windowing.SetCursor(FenceWindow.CursorFor(_edge));
        _lastMove = point;
        _moveReady = true;
    }

    public void End(PixelPoint point, uint time, bool useLastMove = false)
    {
        _end = point;
        _time = time;
        // При перехвате мыши Windows иногда сообщает исходную точку вместо конечной.
        if (_lastMove is { } last && (useLastMove ||
            (_start.DistanceTo(point) < DesktopGestures.ClickSlop && _start.DistanceTo(last) > 24)))
            _end = last;
        Finishing = true;
    }

    public void Flush()
    {
        if (_moveReady && _lastMove is { } last)
        {
            _moveReady = false;
            _window?.DragMove(last);
        }
        if (!Finishing) return;
        _window?.DragMove(_end);
        var window = _window;
        var edge = _edge;
        var start = _start;
        var point = _end;
        var time = _time;
        _window = null;
        Finishing = false;
        if (window == null) return;
        window.DragEnd(point, commitDrop: true);
        if (edge != FenceEdge.Title || start.DistanceTo(point) >= DesktopGestures.ClickSlop)
        {
            _clicked = null;
            return;
        }

        int tab = window.TabAt(start);
        if (tab >= 0) TabChosen?.Invoke(window, tab);
        if (start.DistanceTo(point) >= DesktopGestures.DoubleClickSlop) return;
        if (ReferenceEquals(window, _clicked) && time - _clickTime < PInvoke.GetDoubleClickTime()
            && _clickPoint.DistanceTo(point) < DesktopGestures.DoubleClickSlop)
        {
            _clicked = null;
            Rollup?.Invoke(window);
            return;
        }

        _clicked = window;
        _clickTime = time;
        _clickPoint = point;
    }

    public void Cancel()
    {
        _moveReady = Finishing = false;
        var window = _window;
        _window = _clicked = null;
        try
        {
            window?.DragEnd(default, commitDrop: false);
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось завершить перетаскивание области.", exception);
        }
    }
}
