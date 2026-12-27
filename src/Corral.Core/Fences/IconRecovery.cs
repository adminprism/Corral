using Corral.Desktop;
using Corral.Models;

namespace Corral.Fences;

internal sealed class IconRecovery(AppState state, Func<IEnumerable<PixelRect>> visibleAreas)
{
    public IconMetrics Metrics { get; set; } = new(75, 101, 48);

    public Dictionary<string, PixelPoint> ReleaseIcons(FenceModel fence, IReadOnlyList<DesktopIcon> icons)
    {
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        if (fence.Kind == FenceKind.Icons)
        {
            var members = fence.Icons.ToHashSet(StringComparer.OrdinalIgnoreCase);
            PlaceFreeIcons(icons, moves, icon => members.Contains(icon.Key));
        }
        return moves;
    }

    public Dictionary<string, PixelPoint> OriginalPositions(IconBackup backup, IReadOnlyList<DesktopIcon> icons)
    {
        var saved = backup.Icons.ToDictionary(icon => icon.Key, icon => new PixelPoint(icon.X, icon.Y), StringComparer.OrdinalIgnoreCase);
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons)
            if (saved.TryGetValue(icon.Key, out var point) && !Monitors.IsOffScreen(point))
                moves[icon.Key] = point;

        // Более новые файлы могут быть спрятаны или занимать место из исходного снимка.
        var restored = moves.Values.ToHashSet();
        PlaceFreeIcons(icons, moves, icon => !moves.ContainsKey(icon.Key) &&
            (Monitors.IsOffScreen(icon.Position) || restored.Contains(icon.Position)), exiting: true);
        return moves;
    }

    public void RememberFree(DesktopIcon icon, bool overwrite)
    {
        if (Monitors.IsOffScreen(icon.Position)) return;
        if (!overwrite && state.FreePositions.ContainsKey(icon.Key)) return;
        state.FreePositions[icon.Key] = new IconPoint { X = icon.Position.X, Y = icon.Position.Y };
    }

    public void PlaceFreeIcons(IReadOnlyList<DesktopIcon> icons, Dictionary<string, PixelPoint> moves,
        Func<DesktopIcon, bool> needsPlace, bool exiting = false, Dictionary<string, PixelPoint>? preferred = null)
    {
        var released = icons.Where(needsPlace).ToList();
        if (released.Count == 0) return;

        var keys = released.Select(icon => icon.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var occupied = icons.Where(icon => !keys.Contains(icon.Key))
            .Select(icon => moves.GetValueOrDefault(icon.Key, icon.Position))
            .Where(point => !Monitors.IsOffScreen(point)).ToList();
        var blocked = exiting ? [] : visibleAreas().ToArray();
        bool Available(PixelPoint point) => !Monitors.IsOffScreen(point) &&
            (exiting || !blocked.Any(rect => rect.Contains(point.X + Metrics.IconSize / 2, point.Y + Metrics.IconSize / 2))) &&
            !occupied.Any(other => Math.Abs(other.X - point.X) < Metrics.IconSize &&
                                   Math.Abs(other.Y - point.Y) < Metrics.IconSize);

        // Сетка может пересекать другую область или свободные значки рабочего стола.
        if (preferred != null)
        {
            foreach (var (key, point) in preferred)
            {
                if (!Available(point)) continue;
                moves[key] = point;
                occupied.Add(point);
            }
        }

        foreach (var icon in released)
        {
            if (moves.ContainsKey(icon.Key) || !state.FreePositions.TryGetValue(icon.Key, out var saved)) continue;
            var point = new PixelPoint(saved.X, saved.Y);
            if (!Available(point)) continue;
            moves[icon.Key] = point;
            occupied.Add(point);
        }

        using var cells = DesktopCells().Where(Available).GetEnumerator();
        int fallback = 0;
        foreach (var icon in released)
        {
            if (moves.ContainsKey(icon.Key)) continue;
            var point = cells.MoveNext() ? cells.Current : Monitors.Recovery(fallback++);
            moves[icon.Key] = point;
            occupied.Add(point);
            if (!exiting) RememberFree(icon with { Position = point }, overwrite: true);
        }
    }

    private IEnumerable<PixelPoint> DesktopCells()
    {
        foreach (var monitor in Monitors.All.OrderByDescending(m => m.Primary))
        {
            var work = monitor.Work;
            for (int y = work.Y + 8; y + Metrics.IconSize <= work.Bottom; y += Metrics.SpacingY)
                for (int x = work.X + 8; x + Metrics.IconSize <= work.Right; x += Metrics.SpacingX)
                    yield return new PixelPoint(x, y);
        }
    }
}
