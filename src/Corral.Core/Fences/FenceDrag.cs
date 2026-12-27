using Corral.Desktop;
using Corral.Models;

namespace Corral.Fences;

internal sealed class FenceDrag
{
    private const int ClassifySlop = 12;
    private FenceEdge _edge;
    private PixelRect _visual;
    private PixelPoint _start;
    private bool _classifying;
    private bool _fromDetach;
    private PixelPoint? _titleDrop;

    public PixelRect Origin { get; private set; }
    public bool Active => _edge != FenceEdge.Miss;

    public void Begin(FenceEdge edge, PixelPoint start, PixelRect visual, PixelRect expanded, int tabCount, bool fromDetach)
    {
        if (edge is FenceEdge.Miss or FenceEdge.Body || Active) return;
        _edge = edge;
        Origin = expanded;
        _visual = visual;
        _start = start;
        _classifying = edge == FenceEdge.Title && tabCount > 1;
        _fromDetach = fromDetach;
        _titleDrop = null;
    }

    public PixelRect? Move(PixelPoint point, int title, bool rolled, int tabCount, out int detach)
    {
        detach = -1;
        if (!Active) return null;
        int dx = point.X - _start.X;
        int dy = point.Y - _start.Y;
        title = Math.Max(1, title);
        if (_classifying)
        {
            if (Math.Abs(dx) < ClassifySlop && Math.Abs(dy) < ClassifySlop) return null;
            if (point.Y < _visual.Y || point.Y >= _visual.Y + title)
            {
                detach = Math.Max(0, FencePainter.TabIndex(_visual.Width, title, tabCount,
                    _start.X - _visual.X, _start.Y - _visual.Y));
                Cancel();
                return null;
            }
            if (Math.Abs(dy) > Math.Abs(dx)) return null;
            _classifying = false;
        }

        int minHeight = rolled ? title : IconGrid.MinHeight(Monitors.FromRect(_visual).Dpi);
        var next = _edge == FenceEdge.Title
            ? _visual.Offset(dx, dy)
            : Resize(_visual, _edge, dx, dy, IconGrid.MinWidth, minHeight);
        return StayOnScreen(next, Monitors.FromRect(next).Work);
    }

    public void Cancel()
    {
        _edge = FenceEdge.Miss;
        _titleDrop = null;
    }

    public void End(PixelPoint point, bool commitDrop)
    {
        bool moved = _fromDetach || _start.DistanceTo(point) >= ClassifySlop;
        _titleDrop = commitDrop && _edge == FenceEdge.Title && moved ? point : null;
        _edge = FenceEdge.Miss;
    }

    public bool TakeTitleDrop(out PixelPoint point)
    {
        point = _titleDrop.GetValueOrDefault();
        bool drop = _titleDrop.HasValue;
        _titleDrop = null;
        return drop;
    }

    internal static PixelRect Resize(PixelRect start, FenceEdge hit, int dx, int dy, int minWidth, int minHeight)
    {
        int x = start.X;
        int y = start.Y;
        int right = start.Right;
        int bottom = start.Bottom;
        if (hit is FenceEdge.Left or FenceEdge.TopLeft or FenceEdge.BottomLeft) x = Math.Min(x + dx, right - minWidth);
        if (hit is FenceEdge.Right or FenceEdge.TopRight or FenceEdge.BottomRight) right = Math.Max(right + dx, x + minWidth);
        if (hit is FenceEdge.Top or FenceEdge.TopLeft or FenceEdge.TopRight) y = Math.Min(y + dy, bottom - minHeight);
        if (hit is FenceEdge.Bottom or FenceEdge.BottomLeft or FenceEdge.BottomRight) bottom = Math.Max(bottom + dy, y + minHeight);
        return new PixelRect(x, y, right - x, bottom - y);
    }

    private static PixelRect StayOnScreen(PixelRect rect, PixelRect work)
    {
        int x = rect.X;
        int y = rect.Y;
        if (x + 48 > work.Right) x = work.Right - 48;
        if (y + 24 > work.Bottom) y = work.Bottom - 24;
        if (x + rect.Width < work.X + 48) x = work.X + 48 - rect.Width;
        if (y < work.Y) y = work.Y;
        return new PixelRect(x, y, rect.Width, rect.Height);
    }
}
