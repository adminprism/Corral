using Corral.Fences;
using Corral.Models;

namespace Corral.Desktop;

internal sealed class ScrollGesture
{
    // Only the last thumb position is needed, but a completed drag must
    // survive a second press before the UI thread processes the queue.
    private readonly Queue<(FenceWindow Window, PixelPoint Point)> _ends = new();
    private readonly Dictionary<FenceWindow, int> _steps = new();
    private FenceWindow? _window;
    private PixelPoint? _point;

    public bool Active => _window != null;
    public event Action<FenceWindow, PixelPoint, bool>? ScrollTo;
    public event Action<FenceWindow, int>? Wheel;

    public void Begin(FenceWindow window, PixelPoint point)
    {
        _window = window;
        _point = point;
    }

    public void Move(PixelPoint point) => _point = point;

    public void End(PixelPoint point)
    {
        if (_window == null) return;
        _ends.Enqueue((_window, point));
        _window = null;
        _point = null;
    }

    public void AddWheel(FenceWindow window, int delta)
    {
        if (delta == 0) return;
        int steps = -(delta / 120);
        _steps[window] = _steps.GetValueOrDefault(window) + (steps == 0 ? -Math.Sign(delta) : steps);
    }

    public void Flush()
    {
        while (_ends.TryDequeue(out var end))
            ScrollTo?.Invoke(end.Window, end.Point, true);

        if (_window != null && _point is { } point)
        {
            _point = null;
            ScrollTo?.Invoke(_window, point, false);
        }

        while (_steps.Count > 0)
        {
            var (window, steps) = _steps.First();
            _steps.Remove(window);
            if (steps != 0) Wheel?.Invoke(window, steps);
        }
    }

    public void Cancel()
    {
        _window = null;
        _point = null;
        _ends.Clear();
        _steps.Clear();
    }
}
