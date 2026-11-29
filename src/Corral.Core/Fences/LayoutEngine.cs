using Corral.Desktop;
using Corral.Models;
using Corral.Ui;

namespace Corral.Fences;

internal sealed class LayoutEngine
{
    private readonly AppState _state;
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _adjusting = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _carried = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PixelPoint> _hold = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _shortcutTargets = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, PixelPoint> _downPositions = new(StringComparer.OrdinalIgnoreCase);
    private bool _leftWasDown;
    private bool _dropReady;
    private string? _dropKey;
    private PixelPoint _dropCursor;
    private PixelPoint _dropPoint;
    internal const int DragThreshold = 12;
    internal const int DragGroup = 32;

    private IconMetrics _metrics = new(75, 101, 48);

    public LayoutEngine(AppState state) => _state = state;

    public bool QuickHidden => _state.QuickHidden;

    public void SetMetrics(IconMetrics metrics) => _metrics = metrics;

    public void MarkSeen(IEnumerable<DesktopIcon> icons)
    {
        foreach (var icon in icons) _seen.Add(icon.Key);
    }

    public bool SeedRules()
    {
        if (_state.RulesSeeded) return false;
        _state.RulesSeeded = true;
        var monitor = Monitors.Primary;
        var work = monitor.Work;
        int width = Math.Max(IconGrid.MinWidth, 300);
        int height = Math.Max(IconGrid.MinHeight(monitor.Dpi), 420);
        (string Id, string Title)[] specs =
        [
            ("programs", "Programs"),
            ("pictures", "Pictures"),
            ("incoming", "Incoming")
        ];
        var occupied = _state.Fences.Select(ScreenOf).ToList();
        foreach (var (id, title) in specs)
        {
            var existing = IconFences().FirstOrDefault(fence =>
                string.Equals(fence.RuleId, id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(fence.Title, title, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                if (string.IsNullOrEmpty(existing.RuleId))
                    existing.RuleId = id;

                continue;
            }

            var screen = FreeSlot(work, width, height, occupied);
            var fence = new FenceModel
            {
                Title = title,
                RuleId = id,
                Color = _state.DefaultColor,
                Opacity = _state.DefaultOpacity,
                ShowBorder = _state.ShowBorder,
                Corner = _state.CornerStyle,
                Kind = FenceKind.Icons
            };
            SetScreen(fence, screen);
            _state.Fences.Add(fence);
            occupied.Add(ScreenOf(fence));
        }

        return true;
    }

    private static PixelRect FreeSlot(PixelRect work, int width, int height, List<PixelRect> occupied)
    {
        const int gap = 16;
        int limitX = work.Right - width - gap;
        int limitY = work.Bottom - height - gap;
        for (int y = work.Y + gap; y <= limitY; y += gap)
        {
            for (int x = work.X + gap; x <= limitX; x += gap)
            {
                var candidate = new PixelRect(x, y, width, height);
                if (!occupied.Any(rect => rect.Intersects(candidate)))
                    return candidate;
            }
        }

        return Monitors.Clamp(new PixelRect(Math.Max(work.X + gap, work.Right - width - gap), work.Y + gap, width, height), work, width, height);
    }

    public void SetAdjusting(string id, bool adjusting)
    {
        if (adjusting) _adjusting.Add(id);
        else _adjusting.Remove(id);
    }

    public void ToggleQuickHide() => _state.QuickHidden = !_state.QuickHidden;

    public PixelRect ScreenOf(FenceModel fence)
    {
        var monitor = Monitors.ByDevice(fence.MonitorDevice);
        return new PixelRect(monitor.Work.X + fence.X, monitor.Work.Y + fence.Y, fence.Width, fence.Height);
    }

    public void SetScreen(FenceModel fence, PixelRect screen)
    {
        var monitor = Monitors.FromRect(screen);
        fence.MonitorDevice = monitor.Device;
        fence.X = screen.X - monitor.Work.X;
        fence.Y = screen.Y - monitor.Work.Y;
        fence.Width = Math.Max(1, screen.Width);
        fence.Height = Math.Max(1, screen.Height);
    }

    public FenceModel CreateIconFence(PixelRect screen, IReadOnlyList<DesktopIcon> icons)
    {
        var monitor = Monitors.FromRect(screen);
        screen = Monitors.Clamp(screen, monitor.Work, IconGrid.MinWidth, IconGrid.MinHeight(monitor.Dpi));
        var fence = new FenceModel
        {
            Title = NextTitle(),
            Color = _state.DefaultColor,
            Opacity = _state.DefaultOpacity,
            ShowBorder = _state.ShowBorder,
            Corner = _state.CornerStyle,
            Kind = FenceKind.Icons
        };
        SetScreen(fence, screen);
        var content = ExpandedContent(fence);
        foreach (var icon in icons.OrderBy(item => item.Position.Y).ThenBy(item => item.Position.X))
        {
            if (OwnerOf(icon.Key) != null) continue;
            if (!content.Contains(Center(icon.Position))) continue;
            RememberFree(icon, overwrite: false);
            fence.Icons.Add(icon.Key);
            _seen.Add(icon.Key);
        }

        _state.Fences.Add(fence);
        return fence;
    }

    public FenceModel CreatePortal(PixelRect screen, string path)
    {
        var monitor = Monitors.FromRect(screen);
        screen = Monitors.Clamp(screen, monitor.Work, PortalWindow.MinWidth, PortalWindow.MinHeight);
        var fence = new FenceModel
        {
            Title = System.IO.Path.GetFileName(path.TrimEnd('\\', '/')),
            Color = _state.DefaultColor,
            Opacity = 1,
            ShowBorder = _state.ShowBorder,
            Corner = _state.CornerStyle,
            Kind = FenceKind.Portal,
            PortalPath = path
        };
        if (string.IsNullOrWhiteSpace(fence.Title)) fence.Title = Phrases.Get("dialog.folderFallback");
        SetScreen(fence, screen);
        _state.Fences.Add(fence);
        return fence;
    }

    public void Close(FenceModel fence)
    {
        foreach (var key in fence.Icons)
            _hold.Remove(key);
        _state.Fences.Remove(fence);
        _adjusting.Remove(fence.Id);
    }

    public void ApplyPreset(string name, PixelRect work, string device)
    {
        var regions = LayoutPresets.Regions(name, work);
        if (regions.Count == 0) return;
        var local = _state.Fences.Where(fence => string.Equals(fence.MonitorDevice, device, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(fence.MonitorDevice)).ToList();
        if (local.Count == 0) local = _state.Fences.ToList();
        while (local.Count < regions.Count)
        {
            var created = new FenceModel
            {
                Title = NextTitle(),
                Color = _state.DefaultColor,
                Opacity = _state.DefaultOpacity,
                ShowBorder = _state.ShowBorder,
                Corner = _state.CornerStyle
            };
            _state.Fences.Add(created);
            local.Add(created);
        }

        bool vertical = name != LayoutPresets.TopBottom;
        int slots = regions.Count;
        int baseCount = local.Count / slots;
        int extra = local.Count % slots;
        int cursor = 0;
        for (int slot = 0; slot < slots; slot++)
        {
            int take = baseCount + (slot < extra ? 1 : 0);
            var cells = Slice(regions[slot], take, vertical);
            for (int index = 0; index < take; index++)
                SetScreen(local[cursor++], cells[index]);
        }
    }

    private static List<PixelRect> Slice(PixelRect slot, int count, bool vertical)
    {
        var cells = new List<PixelRect>(count);
        if (count <= 0) return cells;
        const int gap = 8;
        int start = vertical ? slot.Y : slot.X;
        int span = Math.Max(1, (vertical ? slot.Bottom : slot.Right) - start);
        int across = Math.Max(1, vertical ? slot.Width : slot.Height);
        int fixedAt = vertical ? slot.X : slot.Y;
        int split = count > 1 && span > gap * (count - 1) + count ? gap : 0;
        int content = span - split * (count - 1);
        if (content < count)
        {
            split = 0;
            content = span;
        }

        int size = Math.Max(1, content / count);
        int remainder = content - size * count;
        if (remainder < 0)
        {
            size = 1;
            remainder = 0;
        }

        int origin = start;
        int end = start + span;
        for (int index = 0; index < count; index++)
        {
            int cell = size + (index < remainder ? 1 : 0);
            if (origin >= end)
            {
                origin = end - 1;
                cell = 1;
            }
            else if (index == count - 1)
            {
                cell = end - origin;
            }

            cells.Add(vertical
                ? new PixelRect(fixedAt, origin, across, cell)
                : new PixelRect(origin, fixedAt, cell, across));
            origin += cell + split;
        }

        return cells;
    }

    public Dictionary<string, PixelPoint> Plan(IReadOnlyList<DesktopIcon> icons, bool leftDown)
    {
        if (leftDown)
        {
            if (!_leftWasDown)
                _downPositions = icons.ToDictionary(icon => icon.Key, icon => icon.Position, StringComparer.OrdinalIgnoreCase);
            _leftWasDown = true;
            return new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        }

        if (_leftWasDown || _dropReady)
        {
            _leftWasDown = false;
            ApplyDrops(icons);
        }

        if (icons.Count > 0)
        {
            var alive = icons.Select(icon => icon.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var fence in IconFences())
                fence.Icons.RemoveAll(key => !alive.Contains(key));
        }

        AdoptNew(icons);
        return Place(icons);
    }

    public Dictionary<string, PixelPoint> Reveal(FenceModel fence, IReadOnlyList<DesktopIcon> icons)
    {
        var none = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        if (fence.Kind != FenceKind.Icons || fence.RolledUp || icons.Count == 0) return none;
        var current = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        int parked = 0;
        GridFence(fence, current, moves, ref parked);
        foreach (var icon in icons)
        {
            if (_downPositions.TryGetValue(icon.Key, out var start) && start.DistanceTo(icon.Position) >= DragThreshold)
                moves.Remove(icon.Key);
        }

        // Лишние значки уже спрятаны общим рядом Place. Новый ряд с нуля совпал бы с чужими.
        foreach (var key in moves.Keys.Where(key => Monitors.IsOffScreen(moves[key])).ToArray())
        {
            moves.Remove(key);
            _hold.Remove(key);
        }

        return Changed(current, moves);
    }

    public Dictionary<string, PixelPoint> Place(IReadOnlyList<DesktopIcon> icons)
    {
        var current = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        int parked = 0;
        if (_state.QuickHidden)
        {
            foreach (var fence in IconFences().Where(fence => !fence.KeepVisible))
                ParkMembers(fence, current, moves, ref parked);
            foreach (var fence in IconFences().Where(fence => fence.KeepVisible))
                GridFence(fence, current, moves, ref parked);
        }
        else
        {
            foreach (var fence in IconFences())
                GridFence(fence, current, moves, ref parked);
        }

        EvictPortals(icons, moves);
        RecoverStrays(icons, moves);
        if (_adjusting.Count == 0)
            _carried.Clear();
        return Changed(current, moves);
    }

    public Dictionary<string, PixelPoint> ExitPositions(IReadOnlyList<DesktopIcon> icons)
    {
        var current = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        int parked = 0;
        foreach (var fence in IconFences())
            WritePositions(fence, Order(fence, current), moves, ref parked);

        RecoverStrays(icons, moves);
        return Changed(current, moves);
    }

    public void RememberFree(DesktopIcon icon, bool overwrite)
    {
        if (Monitors.IsOffScreen(icon.Position)) return;
        if (!overwrite && _state.FreePositions.ContainsKey(icon.Key)) return;
        _state.FreePositions[icon.Key] = new IconPoint { X = icon.Position.X, Y = icon.Position.Y };
    }

    public void AnchorMembers(IReadOnlyList<DesktopIcon> icons)
    {
        var current = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var fence in IconFences())
        {
            var origin = ScreenOf(fence).Location;
            foreach (var key in fence.Icons)
            {
                if (_hold.ContainsKey(key) || !current.TryGetValue(key, out var icon)) continue;
                _hold[key] = icon.Position - origin;
            }
        }
    }

    public void RememberDown(IReadOnlyList<DesktopIcon> icons)
    {
        if (_leftWasDown || icons.Count == 0) return;
        _downPositions = icons.ToDictionary(icon => icon.Key, icon => icon.Position, StringComparer.OrdinalIgnoreCase);
        _leftWasDown = true;
    }

    public void NoteDrop(string key, PixelPoint cursor, PixelPoint topLeft)
    {
        _dropKey = key;
        _dropCursor = cursor;
        _dropPoint = topLeft;
        _dropReady = true;
    }

    private void ApplyDrops(IReadOnlyList<DesktopIcon> icons)
    {
        var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool tracked = false;
        var drag = new PixelPoint(0, 0);
        if (_dropReady)
        {
            _dropReady = false;
            tracked = TryDragDelta(icons, out drag);
            if (!string.IsNullOrEmpty(_dropKey))
            {
                var target = FenceAt(_dropCursor, iconOnly: true);
                Assign(icons, _dropKey, _dropPoint);
                handled.Add(_dropKey);
                if (target != null)
                    AssignGroup(icons, target, handled, drag);
            }
        }

        foreach (var icon in icons)
        {
            if (handled.Contains(icon.Key) || _carried.Contains(icon.Key)) continue;
            if (!_downPositions.TryGetValue(icon.Key, out var start) || start.DistanceTo(icon.Position) < DragThreshold)
                continue;
            // Сдвиг чужих значков при отпускании — не перенос: их возвращает сетка области.
            if (tracked)
            {
                if ((icon.Position - start).DistanceTo(drag) > DragGroup) continue;
            }
            else if (OwnerOf(icon.Key) != null)
            {
                continue;
            }

            var owner = OwnerOf(icon.Key);
            // Скрытая область не видна FenceAt, поэтому чужой сдвиг выбросил бы её значки.
            if (_state.QuickHidden && owner != null && !owner.KeepVisible) continue;
            var target = FenceAt(icon.Position, iconOnly: true) ?? FenceAt(Center(icon.Position), iconOnly: true);
            AssignIcon(icon, target, icon.Position);
        }

        _carried.Clear();
    }

    private bool TryDragDelta(IReadOnlyList<DesktopIcon> icons, out PixelPoint delta)
    {
        delta = new PixelPoint(0, 0);
        if (string.IsNullOrEmpty(_dropKey) || !_downPositions.TryGetValue(_dropKey, out var origin)) return false;
        var primary = icons.FirstOrDefault(item => string.Equals(item.Key, _dropKey, StringComparison.OrdinalIgnoreCase));
        if (primary == null) return false;
        delta = primary.Position - origin;
        return delta.DistanceTo(new PixelPoint(0, 0)) >= DragThreshold;
    }

    private void AssignGroup(IReadOnlyList<DesktopIcon> icons, FenceModel target, HashSet<string> handled, PixelPoint delta)
    {
        if (delta.DistanceTo(new PixelPoint(0, 0)) < DragThreshold) return;
        foreach (var icon in icons)
        {
            if (handled.Contains(icon.Key) || _carried.Contains(icon.Key)) continue;
            if (!_downPositions.TryGetValue(icon.Key, out var start)) continue;
            var moved = icon.Position - start;
            if (start.DistanceTo(icon.Position) < DragThreshold || moved.DistanceTo(delta) > DragGroup) continue;
            var owner = OwnerOf(icon.Key);
            if (_state.QuickHidden && owner != null && !owner.KeepVisible) continue;
            AssignIcon(icon, target, icon.Position);
            handled.Add(icon.Key);
        }
    }

    private void Assign(IReadOnlyList<DesktopIcon> icons, string key, PixelPoint point)
    {
        var icon = icons.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
        if (icon == null) return;
        var target = FenceAt(_dropCursor, iconOnly: true);
        AssignIcon(icon, target, DropPoint(target, icon.Position, point));
    }

    private PixelPoint DropPoint(FenceModel? target, PixelPoint live, PixelPoint estimated)
    {
        if (target == null) return live;
        var content = ExpandedContent(target);
        if (content.Contains(Center(live))) return live;
        if (content.Contains(Center(estimated))) return estimated;
        return live;
    }

    private void AssignIcon(DesktopIcon icon, FenceModel? target, PixelPoint point)
    {
        _seen.Add(icon.Key);
        var owner = OwnerOf(icon.Key);
        if (target == null)
        {
            if (owner == null) return;
            ForgetIcon(owner.Icons, icon.Key);
            _hold.Remove(icon.Key);
            RememberFree(icon with { Position = point }, overwrite: true);
            Log.Info($"Ярлык «{icon.Name}» отпущен на стол.");
            return;
        }

        RememberFree(icon, overwrite: false);
        _hold.Remove(icon.Key);
        if (owner != null && !ReferenceEquals(owner, target))
            ForgetIcon(owner.Icons, icon.Key);
        if (target.Sort == SortMode.Manual)
        {
            ForgetIcon(target.Icons, icon.Key);
            var grid = GridOf(target, target.Icons.Count);
            int index = IconGrid.IndexAt(grid, point, target.Icons.Count);
            target.Icons.Insert(Math.Clamp(index, 0, target.Icons.Count), icon.Key);
        }
        else if (!ListsIcon(target.Icons, icon.Key))
        {
            target.Icons.Add(icon.Key);
        }

        if (!ReferenceEquals(owner, target))
            Log.Info($"Ярлык «{icon.Name}» помещён в «{target.Title}».");
    }

    private bool IsOwnShortcut(DesktopIcon icon)
    {
        var path = Environment.ProcessPath;
        if (string.IsNullOrEmpty(path)) return false;
        if (string.Equals(icon.Key, path, StringComparison.OrdinalIgnoreCase)) return true;
        if (!icon.Key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
        if (!icon.Key.EndsWith("\\Corral.lnk", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(icon.Name, "Corral", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!_shortcutTargets.TryGetValue(icon.Key, out var target))
        {
            target = ShortcutTarget(icon.Key);
            if (target != null)
                _shortcutTargets[icon.Key] = target;
        }

        // Непрочитанный ярлык с именем Corral не отправляем в Programs: иначе он спрячется за краем.
        if (target == null) return true;
        return string.Equals(target, path, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ShortcutTarget(string path)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic shortcut = shell.CreateShortcut(path);
            return shortcut.TargetPath as string;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void AdoptNew(IReadOnlyList<DesktopIcon> icons)
    {
        foreach (var icon in icons)
        {
            // Свой ярлык не кладём в Programs сами: свёрнутая область уносит его за край.
            // Перетаскиванием в область его положить можно.
            if (IsOwnShortcut(icon))
            {
                _seen.Add(icon.Key);
                continue;
            }

            if (_seen.Contains(icon.Key) || OwnerOf(icon.Key) != null) continue;
            var inside = FenceAt(Center(icon.Position), iconOnly: true);
            var fence = inside ?? RuleFence(icon);
            if (_state.QuickHidden && (fence == null || !fence.KeepVisible)) continue;
            _seen.Add(icon.Key);
            if (Monitors.IsOffScreen(icon.Position) || fence == null) continue;
            RememberFree(icon, overwrite: false);
            fence.Icons.Add(icon.Key);
            if (inside == null)
                Log.Info($"Новый значок «{icon.Name}» в «{fence.Title}».");
        }
    }

    private static void ParkMembers(FenceModel fence, Dictionary<string, DesktopIcon> current, Dictionary<string, PixelPoint> moves, ref int parked)
    {
        foreach (var key in fence.Icons)
        {
            if (!current.ContainsKey(key) || moves.ContainsKey(key)) continue;
            moves[key] = Monitors.Park(parked++);
        }
    }

    private void EvictPortals(IReadOnlyList<DesktopIcon> icons, Dictionary<string, PixelPoint> moves)
    {
        foreach (var portal in _state.Fences.Where(fence => fence.Kind == FenceKind.Portal && !fence.RolledUp))
        {
            if (_state.QuickHidden && !portal.KeepVisible) continue;
            var rect = VisualRect(portal);
            foreach (var icon in icons)
            {
                if (moves.ContainsKey(icon.Key) || OwnerOf(icon.Key) != null) continue;
                if (!rect.Contains(Center(icon.Position))) continue;
                moves[icon.Key] = Outside(rect, icon.Position);
            }
        }
    }

    private void RecoverStrays(IReadOnlyList<DesktopIcon> icons, Dictionary<string, PixelPoint> moves)
    {
        int recovery = 0;
        foreach (var icon in icons)
        {
            if (moves.ContainsKey(icon.Key) || OwnerOf(icon.Key) != null) continue;
            if (!Monitors.IsOffScreen(icon.Position)) continue;
            if (_state.FreePositions.TryGetValue(icon.Key, out var free) && !Monitors.IsOffScreen(new PixelPoint(free.X, free.Y)))
                moves[icon.Key] = new PixelPoint(free.X, free.Y);
            else
                moves[icon.Key] = Monitors.Recovery(recovery++);
        }
    }

    private void GridFence(FenceModel fence, Dictionary<string, DesktopIcon> current, Dictionary<string, PixelPoint> moves, ref int parked)
    {
        var ordered = Order(fence, current);
        fence.Icons = ordered.Select(icon => icon.Key).ToList();
        if (fence.RolledUp)
        {
            foreach (var icon in ordered)
                moves[icon.Key] = Monitors.Park(parked++);
            return;
        }

        WritePositions(fence, ordered, moves, ref parked);
    }

    private FenceModel? RuleFence(DesktopIcon icon) =>
        IconFences().FirstOrDefault(fence => string.Equals(fence.RuleId, RuleFor(icon), StringComparison.OrdinalIgnoreCase));

    private static string RuleFor(DesktopIcon icon)
    {
        var file = Extension(icon);
        var key = System.IO.Path.GetExtension(icon.Key);
        if (IsShortcut(file) || IsShortcut(key)) return "programs";
        if (Images.Contains(file) || Images.Contains(key)) return "pictures";
        return "incoming";
    }

    private static bool IsShortcut(string extension) =>
        extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || extension.Equals(".url", StringComparison.OrdinalIgnoreCase);

    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff"
    };

    private void WritePositions(FenceModel fence, List<DesktopIcon> ordered, Dictionary<string, PixelPoint> moves, ref int parked)
    {
        var origin = ScreenOf(fence).Location;
        bool adjusting = _adjusting.Contains(fence.Id);
        var grid = GridOf(fence, ordered.Count);
        fence.Scroll = grid.Scroll;
        fence.ScrollVisible = grid.VisibleRows;
        fence.ScrollTotal = grid.TotalRows;
        for (int index = 0; index < ordered.Count; index++)
        {
            var key = ordered[index].Key;
            var target = IconGrid.TryCell(grid, index, out var cell) ? cell : Monitors.Park(parked++);
            moves[key] = target;
            _hold[key] = target - origin;
            if (adjusting) _carried.Add(key);
        }
    }

    private IconGrid.Grid GridOf(FenceModel fence, int count)
    {
        var monitor = Monitors.ByDevice(fence.MonitorDevice);
        return IconGrid.Layout(ScreenOf(fence), IconGrid.TitleHeight(monitor.Dpi), count, _metrics.SpacingX, _metrics.SpacingY, _metrics.IconSize, fence.Scroll);
    }

    private Dictionary<string, PixelPoint> Changed(Dictionary<string, DesktopIcon> current, Dictionary<string, PixelPoint> moves)
    {
        var changed = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, point) in moves)
        {
            if (!current.TryGetValue(key, out var icon))
            {
                changed[key] = point;
                continue;
            }

            var owner = OwnerOf(key);
            int slack = owner != null && _adjusting.Contains(owner.Id) ? 0 : 8;
            if (icon.Position.DistanceTo(point) > slack)
                changed[key] = point;
        }

        return changed;
    }

    private List<DesktopIcon> Order(FenceModel fence, Dictionary<string, DesktopIcon> current)
    {
        var items = fence.Icons.Where(current.ContainsKey).Select(key => current[key]).ToList();
        return fence.Sort switch
        {
            SortMode.Name => items.OrderBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            SortMode.Type => items.OrderBy(Extension).ThenBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            SortMode.Date => items.OrderByDescending(WriteTime).ToList(),
            SortMode.Size => items.OrderByDescending(Length).ToList(),
            _ => items
        };
    }

    private PixelRect ExpandedContent(FenceModel fence)
    {
        var monitor = Monitors.ByDevice(fence.MonitorDevice);
        return IconGrid.Content(ScreenOf(fence), IconGrid.TitleHeight(monitor.Dpi));
    }

    public PixelRect VisualRect(FenceModel fence)
    {
        var screen = ScreenOf(fence);
        if (!fence.RolledUp) return screen;
        var monitor = Monitors.ByDevice(fence.MonitorDevice);
        return screen.WithSize(screen.Width, IconGrid.TitleHeight(monitor.Dpi));
    }

    private FenceModel? FenceAt(PixelPoint point, bool iconOnly)
    {
        foreach (var fence in IconFences().Reverse<FenceModel>())
        {
            if (_state.QuickHidden && !fence.KeepVisible) continue;
            if (iconOnly && fence.Kind != FenceKind.Icons) continue;
            var rect = fence.RolledUp ? VisualRect(fence) : ScreenOf(fence);
            if (rect.Contains(point)) return fence;
        }

        return null;
    }

    public FenceModel? OwnerOf(string key) =>
        _state.Fences.FirstOrDefault(fence => fence.Kind == FenceKind.Icons && ListsIcon(fence.Icons, key));

    private static bool ListsIcon(List<string> icons, string key) =>
        icons.Exists(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));

    private static void ForgetIcon(List<string> icons, string key) =>
        icons.RemoveAll(item => string.Equals(item, key, StringComparison.OrdinalIgnoreCase));

    private IEnumerable<FenceModel> IconFences() => _state.Fences.Where(fence => fence.Kind == FenceKind.Icons);

    private PixelPoint Center(PixelPoint position) =>
        new(position.X + _metrics.IconSize / 2, position.Y + _metrics.IconSize / 2);

    public string? IconAt(PixelPoint point, IReadOnlyList<DesktopIcon> icons)
    {
        foreach (var icon in icons)
        {
            var cell = new PixelRect(icon.Position.X - 8, icon.Position.Y - 4, _metrics.SpacingX, _metrics.SpacingY);
            if (cell.Contains(point)) return icon.Key;
        }

        return null;
    }

    public bool HitsIcon(PixelPoint point, IReadOnlyList<DesktopIcon> icons) => IconAt(point, icons) != null;

    public PeekView PeekOf(FenceModel fence, IReadOnlyList<DesktopIcon> icons)
    {
        if (fence.Kind != FenceKind.Icons || fence.RolledUp || icons.Count == 0) return PeekView.Empty;
        var current = new Dictionary<string, DesktopIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in icons) current[icon.Key] = icon;
        var ordered = Order(fence, current);
        if (ordered.Count == 0) return PeekView.Empty;
        var screen = ScreenOf(fence);
        var grid = GridOf(fence, ordered.Count);
        var glyphs = new List<PeekGlyph>();
        for (int index = 0; index < ordered.Count; index++)
        {
            if (!IconGrid.TryCell(grid, index, out var cell)) continue;
            var icon = ordered[index];
            string? path = string.IsNullOrWhiteSpace(icon.FilePath) ? icon.Key : icon.FilePath;
            glyphs.Add(new PeekGlyph(icon.Name, path, cell.X - screen.X, cell.Y - screen.Y));
        }

        return new PeekView(glyphs.ToArray(), grid.VisibleRows, grid.TotalRows, grid.Scroll, grid.IconSize, grid.SpacingX, grid.SpacingY);
    }

    private string NextTitle()
    {
        int number = 1;
        var titles = _state.Fences.Select(fence => fence.Title).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var word = Phrases.Get("area.name");
        while (titles.Contains($"{word} {number}")) number++;
        return $"{word} {number}";
    }

    private static string Extension(DesktopIcon icon)
    {
        var path = icon.FilePath;
        if (string.IsNullOrEmpty(path)) return "\uFFFF";
        var extension = System.IO.Path.GetExtension(path);
        return string.IsNullOrEmpty(extension) ? "\uFFFF" : extension;
    }

    private static long WriteTime(DesktopIcon icon)
    {
        try
        {
            return string.IsNullOrEmpty(icon.FilePath) ? 0 : File.GetLastWriteTimeUtc(icon.FilePath).Ticks;
        }
        catch
        {
            return 0;
        }
    }

    private static long Length(DesktopIcon icon)
    {
        try
        {
            return string.IsNullOrEmpty(icon.FilePath) || Directory.Exists(icon.FilePath) ? 0 : new FileInfo(icon.FilePath).Length;
        }
        catch
        {
            return 0;
        }
    }

    private static PixelPoint Outside(PixelRect rect, PixelPoint position)
    {
        int x = rect.Right + 12;
        int y = position.Y;
        var monitor = Monitors.FromRect(rect);
        if (x + 48 > monitor.Work.Right)
        {
            x = rect.X;
            y = Math.Min(monitor.Work.Bottom - 80, rect.Bottom + 12);
        }

        return new PixelPoint(x, y);
    }
}
