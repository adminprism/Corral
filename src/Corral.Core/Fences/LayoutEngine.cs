using Corral.Desktop;
using Corral.Models;
using Corral.Ui;

namespace Corral.Fences;

internal sealed class LayoutEngine
{
    private readonly AppState _state;
    private readonly TabGroups _tabs;
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _adjusting = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _carried = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<FenceModel, AreaPlan> _plans = new();
    private readonly ShortcutCache _shortcuts = new();
    private readonly IconRecovery _recovery;
    private Dictionary<string, PixelPoint> _downPositions = new(StringComparer.OrdinalIgnoreCase);
    private bool _leftWasDown;
    private bool _dropReady;
    private string? _dropKey;
    private PixelPoint _dropCursor;
    private PixelPoint _dropPoint;
    internal const int DragThreshold = 12;
    internal const int DragGroup = 32;

    public LayoutEngine(AppState state)
    {
        _state = state;
        _tabs = new TabGroups(state);
        _recovery = new IconRecovery(state, () => _state.Fences.Where(IsShown).Select(VisualRect));
    }

    public event Action? MembershipChanged;
    public bool TracksHover => _state.FadeWhenIdle || _state.AutoRollup;

    public void SetMetrics(IconMetrics metrics) => _recovery.Metrics = metrics;

    public void ForgetMetadata(string? path)
    {
        _shortcuts.Invalidate(path);
        foreach (var fence in IconFences())
            if (fence.Sort is SortMode.Size or SortMode.Date && _plans.TryGetValue(fence, out var plan) &&
                (path == null || plan.ContainsPath(path))) _plans.Remove(fence);
    }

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
        var screen = new PixelRect(monitor.Work.X + fence.X, monitor.Work.Y + fence.Y, fence.Width, fence.Height);
        var title = screen.WithSize(screen.Width, IconGrid.TitleHeight(monitor.Dpi));
        // При отключении монитора оставляем сохранённые координаты для его возвращения.
        if (Monitors.All.Any(display => display.Work.Intersects(title))) return screen;
        return Monitors.Clamp(screen, monitor.Work, 1, 1);
    }

    public void SetScreen(FenceModel fence, PixelRect screen)
    {
        foreach (var member in _tabs.Members(fence)) ApplyScreen(member, screen);
    }

    public bool IsWindow(FenceModel fence) => fence.Kind == FenceKind.Portal || TabGroups.IsHost(fence);

    public bool IsShown(FenceModel fence) => IsWindow(fence) && (!_state.QuickHidden || fence.KeepVisible);

    public IReadOnlyList<FenceModel> TabsOf(FenceModel fence) => _tabs.Members(fence);

    public void SetRolled(FenceModel fence, bool rolled)
    {
        foreach (var member in TabsOf(fence))
            member.RolledUp = rolled;
    }

    public void SetKeep(FenceModel fence, bool keep)
    {
        foreach (var member in TabsOf(fence))
            member.KeepVisible = keep;
    }

    public void Activate(FenceModel tab) => _tabs.Activate(tab);

    public void Join(FenceModel incoming, FenceModel target) => _tabs.Join(incoming, target);

    public void Detach(FenceModel tab) => _tabs.Detach(tab);

    public FenceModel? TitleHostAt(PixelPoint point, FenceModel except)
    {
        for (int index = _state.Fences.Count - 1; index >= 0; index--)
        {
            var fence = _state.Fences[index];
            if (fence.Kind != FenceKind.Icons || !IsShown(fence) || TabGroups.SameGroup(fence, except)) continue;
            if (TitleBand(fence).Contains(point)) return fence;
        }

        return null;
    }

    private static void ApplyScreen(FenceModel fence, PixelRect screen)
    {
        var monitor = Monitors.FromRect(screen);
        fence.MonitorDevice = monitor.Device;
        fence.X = screen.X - monitor.Work.X;
        fence.Y = screen.Y - monitor.Work.Y;
        fence.Width = Math.Max(1, screen.Width);
        fence.Height = Math.Max(1, screen.Height);
    }

    private PixelRect TitleBand(FenceModel fence)
    {
        var screen = ScreenOf(fence);
        int title = IconGrid.TitleHeight(Monitors.ByDevice(fence.MonitorDevice).Dpi);
        return new PixelRect(screen.X, screen.Y, screen.Width, title);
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
        // Вся нарисованная область, включая заголовок: центр значка в полосе заголовка тоже внутри неё.
        var bounds = ScreenOf(fence);
        foreach (var icon in icons.OrderBy(item => item.Position.Y).ThenBy(item => item.Position.X))
        {
            if (OwnerOf(icon.Key) != null) continue;
            if (!bounds.Contains(Center(icon.Position))) continue;
            _recovery.RememberFree(icon, overwrite: false);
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

    public Dictionary<string, PixelPoint> ReleaseIcons(FenceModel fence, IReadOnlyList<DesktopIcon> icons) =>
        _recovery.ReleaseIcons(fence, icons);

    public void Close(FenceModel fence)
    {
        _tabs.Detach(fence);
        _state.Fences.Remove(fence);
        _state.Rules = IconRules.Repair(_state.Rules, _state.Fences);
        _adjusting.Remove(fence.Id);
    }

    public void ApplyPreset(string name, PixelRect work, string device)
    {
        var regions = LayoutPresets.Regions(name, work);
        if (regions.Count == 0) return;
        // Группа — одно окно, поэтому ей достаётся одна ячейка, а не по ячейке на вкладку.
        var hosts = _state.Fences.Where(fence => IsWindow(fence) &&
            string.Equals(Monitors.ByDevice(fence.MonitorDevice).Device, device, StringComparison.OrdinalIgnoreCase)).ToList();
        if (hosts.Count == 0) hosts = _state.Fences.Where(IsWindow).ToList();
        while (hosts.Count < regions.Count)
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
            hosts.Add(created);
        }

        bool vertical = name != LayoutPresets.TopBottom;
        int slots = regions.Count;
        int baseCount = hosts.Count / slots;
        int extra = hosts.Count % slots;
        int cursor = 0;
        for (int slot = 0; slot < slots; slot++)
        {
            int take = baseCount + (slot < extra ? 1 : 0);
            var cells = LayoutPresets.Slice(regions[slot], take, vertical);
            for (int index = 0; index < take; index++)
                SetScreen(hosts[cursor++], cells[index]);
        }
    }

    public Dictionary<string, PixelPoint> Plan(IReadOnlyList<DesktopIcon> icons, bool leftDown)
    {
        // Пустой вид во время запуска Explorer не означает, что все ярлыки удалены.
        if (icons.Count == 0) return new(StringComparer.OrdinalIgnoreCase);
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

        var alive = icons.Select(icon => icon.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _seen.IntersectWith(alive);
        foreach (var fence in IconFences())
            if (fence.Icons.RemoveAll(key => !alive.Contains(key)) > 0) MembershipChanged?.Invoke();

        AdoptNew(icons);
        return Place(icons);
    }

    public Dictionary<string, PixelPoint> Reveal(FenceModel fence, IReadOnlyList<DesktopIcon> icons)
    {
        var none = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        if (fence.Kind != FenceKind.Icons || !IsShown(fence) || fence.RolledUp || icons.Count == 0) return none;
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
            moves.Remove(key);

        return Changed(current, moves);
    }

    public Dictionary<string, PixelPoint> Place(IReadOnlyList<DesktopIcon> icons)
    {
        if (icons.Count == 0) return new(StringComparer.OrdinalIgnoreCase);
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

        var portals = _state.Fences.Where(fence => fence.Kind == FenceKind.Portal && IsShown(fence))
            .Select(VisualRect).ToArray();
        _recovery.PlaceFreeIcons(icons, moves, icon => !moves.ContainsKey(icon.Key) &&
            (Monitors.IsOffScreen(icon.Position) || portals.Any(rect => rect.Contains(Center(icon.Position)))));
        if (_adjusting.Count == 0)
            _carried.Clear();
        return Changed(current, moves);
    }

    public Dictionary<string, PixelPoint> ExitPositions(IReadOnlyList<DesktopIcon> icons)
    {
        var current = icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
        var moves = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        var preferred = new Dictionary<string, PixelPoint>(StringComparer.OrdinalIgnoreCase);
        // Только активная вкладка занимает сетку. Остальным значкам при выходе нужны места на столе.
        foreach (var fence in IconFences().Where(TabGroups.IsHost))
        {
            var ordered = Order(fence, current);
            var grid = GridOf(fence, ordered.Count);
            for (int index = 0; index < ordered.Count; index++)
                if (IconGrid.TryCell(grid, index, out var cell))
                    preferred[ordered[index].Key] = cell;
        }

        var members = IconFences().SelectMany(fence => fence.Icons).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _recovery.PlaceFreeIcons(icons, moves, icon => members.Contains(icon.Key) || Monitors.IsOffScreen(icon.Position),
            exiting: true, preferred: preferred);
        return Changed(current, moves);
    }

    public Dictionary<string, PixelPoint> OriginalPositions(IconBackup backup, IReadOnlyList<DesktopIcon> icons) =>
        _recovery.OriginalPositions(backup, icons);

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
                var target = FenceAt(_dropCursor);
                var icon = icons.FirstOrDefault(item => string.Equals(item.Key, _dropKey, StringComparison.OrdinalIgnoreCase));
                if (icon != null)
                    AssignIcon(icon, target, DropPoint(target, icon.Position, _dropPoint));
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
            var target = FenceAt(icon.Position) ?? FenceAt(Center(icon.Position));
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
            _recovery.RememberFree(icon with { Position = point }, overwrite: true);
            MembershipChanged?.Invoke();
            Log.Info($"Ярлык «{icon.Name}» отпущен на стол.");
            return;
        }

        if (owner == null && _downPositions.TryGetValue(icon.Key, out var start))
            _recovery.RememberFree(icon with { Position = start }, overwrite: true);
        else
            _recovery.RememberFree(icon, overwrite: false);
        if (owner != null && !ReferenceEquals(owner, target))
            ForgetIcon(owner.Icons, icon.Key);
        if (target.Sort == SortMode.Manual)
        {
            ForgetIcon(target.Icons, icon.Key);
            var grid = GridOf(target, target.Icons.Count + 1);
            int index = IconGrid.IndexAt(grid, point, target.Icons.Count);
            target.Icons.Insert(Math.Clamp(index, 0, target.Icons.Count), icon.Key);
        }
        else if (!ListsIcon(target.Icons, icon.Key))
        {
            target.Icons.Add(icon.Key);
        }

        MembershipChanged?.Invoke();
        if (!ReferenceEquals(owner, target))
            Log.Info($"Ярлык «{icon.Name}» помещён в «{target.Title}».");
    }

    private void AdoptNew(IReadOnlyList<DesktopIcon> icons)
    {
        IconRules? rules = null;
        foreach (var icon in icons)
        {
            if (_seen.Contains(icon.Key)) continue;
            // Свой ярлык не кладём в Programs сами: свёрнутая область уносит его за край.
            // Его можно перетащить в область или обвести новой областью.
            if (_shortcuts.IsOwnShortcut(icon))
            {
                _seen.Add(icon.Key);
                continue;
            }

            if (OwnerOf(icon.Key) != null)
            {
                _seen.Add(icon.Key);
                continue;
            }
            // Проводник может создать файл под заголовком, в том числе
            // свёрнутой области. Явное отпускание мыши обрабатывает ApplyDrops.
            var center = Center(icon.Position);
            var inside = FenceAt(center);
            if (inside != null && TitleBand(inside).Contains(center)) inside = null;
            rules ??= new IconRules(_state.Rules ?? IconRules.Defaults(_state.Fences), _state.Fences);
            var fence = inside ?? rules.Match(icon);
            if (_state.QuickHidden && (fence == null || !fence.KeepVisible)) continue;
            _seen.Add(icon.Key);
            if (Monitors.IsOffScreen(icon.Position) || fence == null) continue;
            _recovery.RememberFree(icon, overwrite: false);
            fence.Icons.Add(icon.Key);
            MembershipChanged?.Invoke();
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

    private void GridFence(FenceModel fence, Dictionary<string, DesktopIcon> current, Dictionary<string, PixelPoint> moves, ref int parked)
    {
        if (fence.RolledUp || !TabGroups.IsHost(fence))
        {
            ParkMembers(fence, current, moves, ref parked);
            return;
        }

        var plan = PlanFor(fence, current);
        var grid = GridOf(fence, plan.Ordered.Count);
        plan.Arrange(grid);
        fence.Scroll = grid.Scroll;
        fence.ScrollVisible = grid.VisibleRows;
        fence.ScrollTotal = grid.TotalRows;
        bool adjusting = _adjusting.Contains(fence.Id);
        for (int i = 0; i < plan.Ordered.Count; i++)
        {
            string key = plan.Ordered[i].Key;
            moves[key] = plan.Cells[i] ?? Monitors.Park(parked++);
            if (adjusting) _carried.Add(key);
        }
    }

    public List<(DesktopIcon Icon, FenceModel Target)> PreviewRules(List<IconRule> draft, IReadOnlyList<DesktopIcon> icons)
    {
        var rules = new IconRules(draft, _state.Fences);
        var changes = new List<(DesktopIcon, FenceModel)>();
        foreach (var icon in icons)
        {
            if (_shortcuts.IsOwnShortcut(icon)) continue;
            var target = rules.Match(icon);
            if (target != null && !ListsIcon(target.Icons, icon.Key)) changes.Add((icon, target));
        }
        return changes;
    }

    public void ApplyRules(IEnumerable<(DesktopIcon Icon, FenceModel Target)> changes)
    {
        foreach (var (icon, target) in changes)
        {
            if (!_state.Fences.Contains(target) || ListsIcon(target.Icons, icon.Key)) continue;
            var owner = OwnerOf(icon.Key);
            if (owner == null) _recovery.RememberFree(icon, overwrite: true);
            else ForgetIcon(owner.Icons, icon.Key);
            target.Icons.Add(icon.Key);
            _seen.Add(icon.Key);
            MembershipChanged?.Invoke();
        }
    }

    private AreaPlan PlanFor(FenceModel fence, Dictionary<string, DesktopIcon> current)
    {
        var plan = _plans.GetOrCreateValue(fence);
        plan.Update(fence, current);
        return plan;
    }

    private IconGrid.Grid GridOf(FenceModel fence, int count)
    {
        var monitor = Monitors.ByDevice(fence.MonitorDevice);
        return IconGrid.Layout(ScreenOf(fence), IconGrid.TitleHeight(monitor.Dpi), count, _recovery.Metrics.SpacingX, _recovery.Metrics.SpacingY, _recovery.Metrics.IconSize, fence.Scroll);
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

            if (icon.Position == point) continue;
            int slack = Monitors.IsOffScreen(point) || Monitors.IsOffScreen(icon.Position)
                || (_adjusting.Count > 0 && _carried.Contains(key)) ? 0 : 8;
            if (icon.Position.DistanceTo(point) > slack)
                changed[key] = point;
        }

        return changed;
    }

    private List<DesktopIcon> Order(FenceModel fence, Dictionary<string, DesktopIcon> current) =>
        PlanFor(fence, current).Ordered;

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

    private FenceModel? FenceAt(PixelPoint point)
    {
        foreach (var fence in IconFences().Reverse<FenceModel>())
        {
            if (!IsShown(fence)) continue;
            if (VisualRect(fence).Contains(point)) return fence;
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
        new(position.X + _recovery.Metrics.IconSize / 2, position.Y + _recovery.Metrics.IconSize / 2);

    public DesktopIcon? IconAt(PixelPoint point, IReadOnlyList<DesktopIcon> icons)
    {
        foreach (var icon in icons)
        {
            var cell = new PixelRect(icon.Position.X - 8, icon.Position.Y - 4, _recovery.Metrics.SpacingX, _recovery.Metrics.SpacingY);
            if (cell.Contains(point)) return icon;
        }

        return null;
    }

    public PeekView PeekOf(FenceModel fence, IReadOnlyList<DesktopIcon> icons)
    {
        if (fence.Kind != FenceKind.Icons || !IsShown(fence) || fence.RolledUp || icons.Count == 0) return PeekView.Empty;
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
}
