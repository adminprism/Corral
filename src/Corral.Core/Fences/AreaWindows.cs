using Corral.Desktop;
using Corral.Models;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral.Fences;

internal sealed class AreaWindows(
    AppState state, DesktopHost host, LayoutEngine engine,
    Func<IReadOnlyList<DesktopIcon>> icons,
    Action<FenceWindow> wireFence, Action<PortalWindow, FenceModel> wirePortal) : IDisposable
{
    private readonly Dictionary<string, FenceWindow> _fences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PortalWindow> _portals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PeekOverlay> _overlays = new(StringComparer.Ordinal);
    private bool _resting;
    private string? _awakeId;
    public bool Peeking { get; private set; }
    public bool Alive => _fences.Values.All(window => window.IsAlive);
    public FenceWindow? Find(string id) => _fences.GetValueOrDefault(id);

    public void Rebind(FenceWindow window, FenceModel? remaining)
    {
        _fences.Remove(window.Id);
        if (remaining == null)
        {
            window.Close();
            return;
        }

        var tabs = engine.TabsOf(remaining);
        var active = tabs.First(engine.IsWindow);
        window.Bind(active, tabs);
        _fences[active.Id] = window;
        window.ShowAt(engine.ScreenOf(active));
    }

    public void CloseFences()
    {
        foreach (var window in _fences.Values) window.Close();
        _fences.Clear();
    }

    public void Dispose()
    {
        EndPeek();
        CloseFences();
        foreach (var portal in _portals.Values) portal.Dispose();
        _portals.Clear();
    }

    public void Sync(PixelPoint cursor)
    {
        var alive = state.Fences.Select(fence => fence.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _fences.Keys.Where(id => !alive.Contains(id)).ToArray())
        {
            _fences[id].Close();
            _fences.Remove(id);
        }

        foreach (var id in _portals.Keys.Where(id => !alive.Contains(id)).ToArray())
        {
            _portals[id].Dispose();
            _portals.Remove(id);
        }

        foreach (var fence in state.Fences)
        {
            var screen = engine.ScreenOf(fence);
            if (fence.Kind == FenceKind.Portal)
                SyncPortal(fence, screen);
            else if (engine.IsWindow(fence))
                SyncFence(fence, screen);
        }

        var hosts = state.Fences.Where(fence => fence.Kind == FenceKind.Icons && engine.IsWindow(fence)).Select(fence => fence.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _fences.Keys.Where(id => !hosts.Contains(id)).ToArray())
        {
            var extra = _fences[id];
            _fences.Remove(id);
            if (_fences.Values.Any(other => ReferenceEquals(other, extra))) continue;
            extra.Close();
        }

        if (state.FadeWhenIdle)
            ApplyRest(cursor);
        RefreshPeek();
    }

    private void SyncFence(FenceModel fence, PixelRect screen)
    {
        bool shown = engine.IsShown(fence);
        var tabs = engine.TabsOf(fence);
        if (_fences.TryGetValue(fence.Id, out var bound) && (!bound.IsAlive || !bound.Uses(fence)))
        {
            bound.Close();
            _fences.Remove(fence.Id);
        }

        FenceWindow? window = null;
        if (_fences.TryGetValue(fence.Id, out var keyed) && keyed.IsAlive && keyed.Hosts(fence))
            window = keyed;
        if (window == null)
        {
            foreach (var pair in _fences.ToArray())
            {
                if (!pair.Value.IsAlive || !tabs.Any(tab => pair.Value.Hosts(tab))) continue;
                window = pair.Value;
                if (pair.Key != fence.Id) _fences.Remove(pair.Key);
                break;
            }
        }

        if (window == null || !window.IsAlive)
        {
            window?.Close();
            window = new FenceWindow(host, fence);
            window.Bind(fence, tabs);
            window.UseCorner(fence.Corner ?? state.CornerStyle);
            wireFence(window);
            if (!shown) window.SetVisible(false);
            window.Open(screen);
        }
        else
        {
            window.Bind(fence, tabs);
            window.UseCorner(fence.Corner ?? state.CornerStyle);
            if (shown && !window.IsInteracting && !window.Matches(screen, fence.RolledUp))
                window.ShowAt(screen);
        }

        _fences[fence.Id] = window;
        window.SetVisible(shown);
    }

    private void SyncPortal(FenceModel fence, PixelRect screen)
    {
        if (_portals.TryGetValue(fence.Id, out var bound) && !bound.Uses(fence))
        {
            bound.Dispose();
            _portals.Remove(fence.Id);
        }

        if (!_portals.TryGetValue(fence.Id, out var portal) || portal.IsDisposed)
        {
            portal?.Dispose();
            portal = new PortalWindow(fence);
            wirePortal(portal, fence);
            portal.Open(screen);
            _portals[fence.Id] = portal;
        }
        else if (engine.IsShown(fence) && !portal.IsInteracting && !portal.Matches(screen))
        {
            portal.ShowAt(screen);
        }

        portal.ApplyTitle();
        if (!engine.IsShown(fence))
        {
            if (portal.Visible) portal.Hide();
        }
        else
        {
            portal.Reveal();
        }
    }

    public FenceTarget? FindFenceTarget(PixelPoint point)
    {
        // Окно папки лежит поверх области со значками: под ним область не цель курсора.
        if (PortalAt(point) != null) return null;
        for (int index = state.Fences.Count - 1; index >= 0; index--)
        {
            var fence = state.Fences[index];
            if (fence.Kind != FenceKind.Icons || !engine.IsShown(fence)) continue;
            if (!_fences.TryGetValue(fence.Id, out var window)) continue;
            var edge = window.HitAt(point);
            if (edge != FenceEdge.Miss) return new FenceTarget(window, edge);
        }

        return null;
    }

    public bool IsBusy(FenceModel fence)
    {
        if (_fences.TryGetValue(fence.Id, out var window) && window.IsInteracting) return true;
        return _portals.TryGetValue(fence.Id, out var portal) && portal.IsInteracting;
    }

    public string? HoveredWindow(PixelPoint point)
    {
        if (DesktopGestures.OnDesktop(point)) return FindFenceTarget(point)?.Window.Id;
        var hwnd = PInvoke.WindowFromPoint(new System.Drawing.Point(point.X, point.Y));
        var root = PInvoke.GetAncestor(hwnd, GET_ANCESTOR_FLAGS.GA_ROOT);
        foreach (var (id, portal) in _portals)
            if (portal.IsHandleCreated && portal.Visible && portal.Handle == (nint)root)
                return id;
        return null;
    }

    public string? PortalAt(PixelPoint point)
    {
        for (int index = state.Fences.Count - 1; index >= 0; index--)
        {
            var fence = state.Fences[index];
            if (fence.Kind != FenceKind.Portal || !engine.IsShown(fence)) continue;
            if (!_portals.TryGetValue(fence.Id, out var portal) || portal.IsDisposed || !portal.Visible) continue;
            if (engine.VisualRect(fence).Contains(point)) return fence.Id;
        }

        return null;
    }

    public void RepaintAll()
    {
        foreach (var fence in state.Fences)
        {
            if (_fences.TryGetValue(fence.Id, out var window))
            {
                window.UseCorner(fence.Corner ?? state.CornerStyle);
                window.ShowAt(engine.ScreenOf(fence));
            }
            else if (_portals.TryGetValue(fence.Id, out var portal))
                portal.ApplyColor();
        }

        if (Peeking) RefreshPeek();
    }

    public void ApplyRest(PixelPoint point)
    {
        if (_resting) return;
        _resting = true;
        try
        {
            if (!state.FadeWhenIdle)
            {
                WakeAll();
                return;
            }

            var id = HoveredWindow(point);
            bool changed = !string.Equals(_awakeId, id, StringComparison.Ordinal);
            _awakeId = id;
            bool painted = changed;
            foreach (var pair in _fences)
            {
                bool awake = string.Equals(pair.Key, id, StringComparison.Ordinal) || pair.Value.IsInteracting;
                if (pair.Value.SetRested(!awake)) painted = true;
            }

            foreach (var pair in _portals)
            {
                if (pair.Value.IsDisposed) continue;
                bool awake = string.Equals(pair.Key, id, StringComparison.Ordinal) || pair.Value.IsInteracting;
                if (pair.Value.SetRested(!awake)) painted = true;
            }

            if (painted && Peeking) RefreshPeek();
        }
        finally
        {
            _resting = false;
        }
    }

    private void WakeAll()
    {
        bool any = _awakeId != null;
        _awakeId = null;
        foreach (var window in _fences.Values)
        {
            if (!window.IsRested) continue;
            window.SetRested(false);
            any = true;
        }

        foreach (var portal in _portals.Values)
        {
            if (portal.IsDisposed || !portal.IsRested) continue;
            portal.SetRested(false);
            any = true;
        }

        if (any && Peeking) RefreshPeek();
    }

    public void BeginPeek()
    {
        if (Peeking) return;
        Peeking = true;
        ShellIcons.Clear();
        RefreshPeek();
    }

    public void EndPeek()
    {
        if (!Peeking) return;
        Peeking = false;
        foreach (var overlay in _overlays.Values) overlay.Close();
        _overlays.Clear();
        ShellIcons.Clear();
        foreach (var portal in _portals.Values)
        {
            if (!portal.IsDisposed) portal.SetAbove(false);
        }
    }

    public void RefreshPeek()
    {
        if (!Peeking) return;
        var alive = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fence in state.Fences)
        {
            if (fence.Kind != FenceKind.Icons || !engine.IsShown(fence) || !_fences.ContainsKey(fence.Id)) continue;
            alive.Add(fence.Id);
            if (!_overlays.TryGetValue(fence.Id, out var overlay))
            {
                overlay = new PeekOverlay();
                _overlays[fence.Id] = overlay;
            }

            bool busy = _fences.TryGetValue(fence.Id, out var window) && window.IsInteracting;
            bool rested = state.FadeWhenIdle && !busy && !string.Equals(_awakeId, fence.Id, StringComparison.Ordinal);
            var tabs = engine.TabsOf(fence);
            IReadOnlyList<string>? captions = tabs.Count > 1 ? tabs.Select(item => item.Title).ToArray() : null;
            int activeTab = 0;
            for (int index = 0; index < tabs.Count; index++)
            {
                if (ReferenceEquals(tabs[index], fence) || tabs[index].TabActive) activeTab = index;
            }

            overlay.Update(
                engine.VisualRect(fence),
                fence,
                fence.Corner ?? state.CornerStyle,
                rested,
                engine.PeekOf(fence, icons()),
                captions,
                activeTab);
        }

        foreach (var id in _overlays.Keys.Where(id => !alive.Contains(id)).ToArray())
        {
            _overlays[id].Close();
            _overlays.Remove(id);
        }

        foreach (var fence in state.Fences)
        {
            if (fence.Kind != FenceKind.Portal || !engine.IsShown(fence)) continue;
            if (_portals.TryGetValue(fence.Id, out var portal) && !portal.IsDisposed)
                portal.SetAbove(true);
        }
    }
}
