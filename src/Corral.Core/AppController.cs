using System.Windows.Forms;
using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Corral.Storage;
using Corral.Tray;
using Corral.Ui;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Corral;

public sealed class AppController
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly LayoutStore _store = new();
    private readonly DesktopHost _host = new();
    private readonly Dictionary<string, FenceWindow> _fences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PortalWindow> _portals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PeekOverlay> _overlays = new(StringComparer.Ordinal);
    private AppState _state = new();
    private DesktopIcons? _icons;
    private LayoutEngine? _engine;
    private DesktopGestures? _gestures;
    private TrayController? _tray;
    private HotkeyWindow? _hotkey;
    private System.Threading.Timer? _reconcile;
    private System.Threading.Timer? _watch;
    private System.Threading.Timer? _hookKeep;
    private System.Threading.Timer? _save;
    private SynchronizationContext? _context;
    private bool _shutDown;
    private readonly Dictionary<string, DateTime> _autoLeave = new(StringComparer.Ordinal);
    private bool _dirty;
    private bool _peeking;
    private bool _resting;
    private string? _awakeId;
    private bool _desktopMissing;
    private DateTime _lastAttach = DateTime.MinValue;
    private DateTime _iconMovesAfter = DateTime.MinValue;
    private IReadOnlyList<DesktopIcon> _cache = [];

    public bool LaunchAtStartup
    {
        get => _state.LaunchAtStartup;
        set => _state.LaunchAtStartup = value;
    }

    public double DefaultOpacity => _state.DefaultOpacity;

    public void ApplyOpacity(double opacity)
    {
        opacity = Math.Clamp(opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
        bool changed = Math.Abs(_state.DefaultOpacity - opacity) > 0.001;
        _state.DefaultOpacity = opacity;
        foreach (var fence in _state.Fences)
        {
            if (fence.Kind != FenceKind.Icons) continue;
            if (Math.Abs(fence.Opacity - opacity) > 0.001) changed = true;
            fence.Opacity = opacity;
        }

        if (!changed) return;
        RepaintAll();
        Touch();
    }

    public string DefaultColor
    {
        get => _state.DefaultColor;
        set => _state.DefaultColor = string.IsNullOrWhiteSpace(value) ? FenceLimits.DefaultColor : value;
    }

    public bool ShowBorder
    {
        get => _state.ShowBorder;
        set
        {
            if (_state.ShowBorder == value) return;
            _state.ShowBorder = value;
            foreach (var fence in _state.Fences)
                fence.ShowBorder = value;
            RepaintAll();
            Touch();
        }
    }

    public void ApplyColor(string hex)
    {
        var color = FencePainter.Format(FencePainter.Parse(hex));
        bool changed = !string.Equals(_state.DefaultColor, color, StringComparison.OrdinalIgnoreCase);
        _state.DefaultColor = color;
        foreach (var fence in _state.Fences)
        {
            if (!string.Equals(fence.Color, color, StringComparison.OrdinalIgnoreCase))
                changed = true;
            fence.Color = color;
        }

        if (!changed) return;
        RepaintAll();
        Touch();
    }

    public string? ChooseColor() => Dialogs.PickColor(_state.DefaultColor);

    public FenceCorner CornerStyle
    {
        get => _state.CornerStyle;
        set
        {
            bool changed = _state.CornerStyle != value;
            _state.CornerStyle = value;
            foreach (var fence in _state.Fences)
            {
                if (fence.Kind != FenceKind.Icons) continue;
                if (fence.Corner != value) changed = true;
                fence.Corner = value;
            }

            if (!changed) return;
            ApplyCorner();
            Touch();
        }
    }

    public void ApplyTheme(AreaTheme theme)
    {
        var color = FencePainter.Format(FencePainter.Parse(theme.Color));
        double opacity = Math.Clamp(theme.Opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
        _state.DefaultColor = color;
        _state.DefaultOpacity = opacity;
        _state.ShowBorder = theme.Border;
        _state.CornerStyle = theme.Corner;
        foreach (var fence in _state.Fences)
        {
            fence.Color = color;
            fence.ShowBorder = theme.Border;
            if (fence.Kind != FenceKind.Icons) continue;
            fence.Opacity = opacity;
            fence.Corner = theme.Corner;
        }

        ApplyCorner();
        RepaintAll();
        Touch();
    }

    public bool AutoRollup
    {
        get => _state.AutoRollup;
        set
        {
            if (_state.AutoRollup == value) return;
            _state.AutoRollup = value;
            if (!value) _autoLeave.Clear();
            Touch();
        }
    }

    public string Language
    {
        get => _state.Language;
        set
        {
            var code = Phrases.Normalize(value);
            Phrases.Use(code);
            if (string.Equals(_state.Language, code, StringComparison.Ordinal)) return;
            _state.Language = code;
            Touch();
            _tray?.ApplyLanguage();
        }
    }

    public bool FadeWhenIdle
    {
        get => _state.FadeWhenIdle;
        set
        {
            if (_state.FadeWhenIdle == value) return;
            _state.FadeWhenIdle = value;
            Touch();
            ApplyRest(CursorPoint());
        }
    }

    public bool DarkInterface
    {
        get => _state.DarkInterface;
        set
        {
            Chrome.Use(value);
            if (_state.DarkInterface == value) return;
            _state.DarkInterface = value;
            Touch();
            _tray?.ApplyChrome();
        }
    }

    public Action? ShowSettings { get; set; }
    public Action? RequestExit { get; set; }
    public bool Exited { get; private set; }

    public void Start(string[] args)
    {
        _context = SynchronizationContext.Current;
        Monitors.Refresh();
        _state = _store.Load();
        var language = Phrases.Normalize(_state.Language);
        if (!string.Equals(_state.Language, language, StringComparison.Ordinal))
        {
            _state.Language = language;
            Touch();
        }

        Phrases.Use(language);
        Chrome.Use(_state.DarkInterface);
        ApplyStartupRegistration();
        _icons = new DesktopIcons(_host);
        if (args.Any(arg => arg.Equals("--restore", StringComparison.OrdinalIgnoreCase)))
        {
            RestoreAndExit();
            return;
        }

        EnsureBackup();
        if (!_host.Attach())
            Log.Error("Области не к чему прикрепить: рабочий стол не найден.");
        _lastAttach = DateTime.UtcNow;
        _icons.SuspendArrange();
        _engine = new LayoutEngine(_state);
        _engine.SetMetrics(_icons.Metrics());
        _cache = _icons.Snapshot();
        _engine.MarkSeen(_cache);
        _engine.AnchorMembers(_cache);
        if (_engine.SeedRules())
            Touch();
        if (args.Any(arg => arg.Equals("--diagnose", StringComparison.OrdinalIgnoreCase)))
            Log.Info($"Значков: {_cache.Count}. Первый: {string.Join(", ", _cache.Take(5).Select(icon => $"{icon.Name}@{icon.Position.X},{icon.Position.Y}"))}");

        _gestures = new DesktopGestures(_engine, () => _cache);
        _gestures.HitFence = FindFenceTarget;
        _gestures.IconAt = point => _engine.IconAt(point, _cache);
        _gestures.IconPosition = key =>
        {
            foreach (var icon in _cache)
            {
                if (string.Equals(icon.Key, key, StringComparison.OrdinalIgnoreCase))
                    return icon.Position;
            }

            return null;
        };
        _gestures.Hover += NoteHover;
        _gestures.DragPressed += () => _engine?.RememberDown(_cache);
        _gestures.ScrollTo += (window, point, ended) => MoveScroll(window, point, ended);
        _gestures.Wheel += WheelScroll;
        _gestures.Later = action => Post(_ => action());
        _gestures.FenceDrawn += rect => Post(_ => CreateFence(rect));
        _gestures.IconDropped += (key, cursor, topLeft) => Post(_ =>
        {
            _engine?.NoteDrop(key, cursor, topLeft);
            Relayout(true);
        });
        _gestures.QuickHideToggle += () => Post(_ => ToggleQuickHide());
        _gestures.Rollup += window => Post(_ => window.RequestRollup());
        _gestures.MenuRequested += window => Post(_ => window.ShowContextMenu());
        _gestures.Install();
        _hotkey = new HotkeyWindow();
        _hotkey.Hotkey += id =>
        {
            if (id == 1) ToggleQuickHide();
            else if (id == 2) TogglePeek();
            else if (id == 3) EndPeek();
        };
        _hotkey.DisplayChanged += () =>
        {
            Monitors.Refresh();
            EnsureHost(force: true);
            Relayout(grow: false);
        };
        _hotkey.Open();
        _tray = new TrayController();
        WireTray();
        EnsureHost(force: false);
        if (args.Any(arg => arg.Equals("--demo", StringComparison.OrdinalIgnoreCase)))
            CreateDemoFence();
        Relayout(grow: true);
        if (_state.FadeWhenIdle)
            ApplyRest(CursorPoint());
        if (_dirty)
        {
            _dirty = false;
            _store.Save(_state);
        }

        _reconcile = new System.Threading.Timer(_ => Post(_ => Reconcile()), null, 300, 300);
        _watch = new System.Threading.Timer(_ => Post(_ =>
        {
            _icons?.SuspendArrange();
            EnsureHost(force: false);
        }), null, 1500, 1500);
        _hookKeep = new System.Threading.Timer(_ => Post(_ => _gestures?.Reinstall()), null, 1000, 1000);
        _save = new System.Threading.Timer(_ => Post(_ =>
        {
            if (!_dirty) return;
            _dirty = false;
            _store.Save(_state);
        }), null, 500, 500);
        _tray.Balloon(Phrases.Get("balloon.welcome"));
        Log.Info("Corral запущен.");
    }

    private void ApplyCorner()
    {
        foreach (var fence in _state.Fences)
        {
            if (fence.Kind != FenceKind.Icons) continue;
            if (_fences.TryGetValue(fence.Id, out var window))
                window.UseCorner(fence.Corner ?? _state.CornerStyle);
        }

        if (_peeking) RefreshPeek();
    }

    private void RepaintAll()
    {
        if (_engine == null) return;
        foreach (var fence in _state.Fences)
        {
            if (_fences.TryGetValue(fence.Id, out var window))
                window.ShowAt(_engine.ScreenOf(fence));
            else if (_portals.TryGetValue(fence.Id, out var portal))
                portal.ApplyColor();
        }

        if (_peeking) RefreshPeek();
    }

    private void NoteHover(PixelPoint point)
    {
        if (_engine == null) return;
        bool held = (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (held)
        {
            ExpandRolled(point);
            _autoLeave.Clear();
        }

        ApplyRest(point);
        if (held || !_state.AutoRollup) return;

        var hit = FindFenceTarget(point);
        string? active = hit == null ? PortalAt(point) : hit.Value.Window.Id;
        var now = DateTime.UtcNow;
        bool changed = false;
        foreach (var fence in _state.Fences)
        {
            if (_state.QuickHidden && !fence.KeepVisible) continue;
            if (IsBusy(fence))
            {
                _autoLeave.Remove(fence.Id);
                continue;
            }

            if (fence.Id == active)
            {
                _autoLeave.Remove(fence.Id);
                if (fence.RolledUp)
                {
                    fence.RolledUp = false;
                    changed = true;
                }
            }
            else if (!fence.RolledUp && !_autoLeave.ContainsKey(fence.Id))
            {
                _autoLeave[fence.Id] = now.AddMilliseconds(400);
            }
        }

        if (changed)
        {
            Touch();
            Relayout(false);
        }
    }

    private void ApplyRest(PixelPoint point)
    {
        if (_resting) return;
        _resting = true;
        try
        {
            if (!_state.FadeWhenIdle)
            {
                WakeAll();
                return;
            }

            var hit = FindFenceTarget(point);
            string? id = hit?.Window.Id ?? PortalAt(point);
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

            if (painted && _peeking) RefreshPeek();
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

        if (any && _peeking) RefreshPeek();
    }

    private void MoveScroll(FenceWindow window, PixelPoint point, bool ended)
    {
        if (_engine == null) return;
        var fence = _state.Fences.FirstOrDefault(item => item.Id == window.Id);
        if (fence == null || !window.ScrollFraction(point, out double fraction))
        {
            if (ended) window.ShowScroll(null);
            return;
        }

        int max = Math.Max(0, fence.ScrollTotal - fence.ScrollVisible);
        int next = (int)Math.Round(fraction * max);
        bool moved = next != fence.Scroll;
        if (moved) fence.Scroll = next;
        window.ShowScroll(ended ? null : fraction);
        if (moved) ApplyVisible();
    }

    private void WheelScroll(FenceWindow window, int steps)
    {
        if (_engine == null || steps == 0) return;
        var fence = _state.Fences.FirstOrDefault(item => item.Id == window.Id);
        if (fence == null) return;
        int max = Math.Max(0, fence.ScrollTotal - fence.ScrollVisible);
        int next = Math.Clamp(fence.Scroll + steps, 0, max);
        if (next == fence.Scroll) return;
        fence.Scroll = next;
        window.ShowScroll(null);
        ApplyVisible();
    }

    private void ApplyVisible()
    {
        if (_icons == null || _engine == null) return;
        var moves = _engine.Place(_cache);
        SyncWindows();
        MoveIcons(moves);
        Touch();
    }

    private void ExpandRolled(PixelPoint point)
    {
        var hit = FindFenceTarget(point);
        if (hit == null || _engine == null) return;
        var fence = _state.Fences.FirstOrDefault(item => item.Id == hit.Value.Window.Id);
        if (fence == null || !fence.RolledUp || IsBusy(fence)) return;
        fence.RolledUp = false;
        _autoLeave.Remove(fence.Id);
        Touch();
        if (_fences.TryGetValue(fence.Id, out var window))
            window.ShowAt(_engine.ScreenOf(fence));
        if (fence.Kind == FenceKind.Icons)
            RevealFence(fence);
        if (_peeking) RefreshPeek();
    }

    private void RevealFence(FenceModel fence)
    {
        if (_icons == null || _engine == null) return;
        RefreshIcons();
        if (MoveIcons(_engine.Reveal(fence, _cache))) Touch();
    }

    private void ExpireAutoRoll()
    {
        if (!_state.AutoRollup || _autoLeave.Count == 0) return;
        var now = DateTime.UtcNow;
        bool changed = false;
        foreach (var (id, due) in _autoLeave.ToArray())
        {
            if (now < due) continue;
            _autoLeave.Remove(id);
            var fence = _state.Fences.FirstOrDefault(item => item.Id == id);
            if (fence == null || fence.RolledUp || IsBusy(fence)) continue;
            if (_state.QuickHidden && !fence.KeepVisible) continue;
            fence.RolledUp = true;
            changed = true;
        }

        if (!changed) return;
        Touch();
        Relayout(false);
    }

    private bool IsBusy(FenceModel fence)
    {
        if (_fences.TryGetValue(fence.Id, out var window) && window.IsInteracting) return true;
        return _portals.TryGetValue(fence.Id, out var portal) && portal.IsInteracting;
    }

    private string? PortalAt(PixelPoint point)
    {
        if (_engine == null) return null;
        for (int index = _state.Fences.Count - 1; index >= 0; index--)
        {
            var fence = _state.Fences[index];
            if (fence.Kind != FenceKind.Portal) continue;
            if (_state.QuickHidden && !fence.KeepVisible) continue;
            if (!_portals.TryGetValue(fence.Id, out var portal) || portal.IsDisposed || !portal.Visible) continue;
            var rect = fence.RolledUp ? _engine.VisualRect(fence) : _engine.ScreenOf(fence);
            if (rect.Contains(point)) return fence.Id;
        }

        return null;
    }

    public void SaveSettings()
    {
        ApplyStartupRegistration();
        _store.Save(_state);
    }

    public void Shutdown()
    {
        if (_shutDown) return;
        _shutDown = true;
        try
        {
            _reconcile?.Dispose();
            _watch?.Dispose();
            _hookKeep?.Dispose();
            _save?.Dispose();
            _gestures?.Dispose();
            EndPeek();
            _hotkey?.Close();
            if (_icons != null && _engine != null)
            {
                var moves = _engine.ExitPositions(_icons.Snapshot());
                _icons.Move(moves);
                _icons.RestoreArrange();
            }

            foreach (var fence in _fences.Values) fence.Close();
            foreach (var portal in _portals.Values) portal.Dispose();
            _fences.Clear();
            _portals.Clear();
            _store.Save(_state);
        }
        catch (Exception exception)
        {
            Log.Error("Ошибка при выходе.", exception);
        }
        finally
        {
            _tray?.Dispose();
        }
    }

    private void WireTray()
    {
        if (_tray == null) return;
        _tray.NewFence += () => CreateFence(DefaultRect(360, 480));
        _tray.NewPortal += CreatePortal;
        _tray.ToggleHide += ToggleQuickHide;
        _tray.Preset += ApplyPreset;
        _tray.SaveSnapshot += SaveSnapshot;
        _tray.LoadSnapshot += LoadSnapshot;
        _tray.RestoreOriginal += RestoreOriginal;
        _tray.Settings += () => ShowSettings?.Invoke();
        _tray.Exit += () => RequestExit?.Invoke();
        _tray.Snapshots = _state.Snapshots.Select(snapshot => snapshot.Name).ToArray();
        _tray.SetHidden(_state.QuickHidden);
    }

    private void Reconcile()
    {
        if (_icons == null || _engine == null || _shutDown) return;
        try
        {
            ExpireAutoRoll();
            bool leftDown = (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (!RefreshIcons()) return;
            var moves = _engine.Plan(_cache, leftDown);
            SyncWindows();
            if (MoveIcons(moves)) Touch();
        }
        catch (Exception exception)
        {
            Log.Error("Сбой согласования значков.", exception);
            _icons.Invalidate();
        }
    }

    private void Relayout(bool grow)
    {
        if (_icons == null || _engine == null) return;
        _engine.SetMetrics(_icons.Metrics());
        if (!RefreshIcons()) return;
        var moves = _engine.Plan(_cache, leftDown: false);
        SyncWindows();
        MoveIcons(moves);
        if (grow) Touch();
    }

    private void SyncWindows()
    {
        if (_engine == null) return;
        var alive = _state.Fences.Select(fence => fence.Id).ToHashSet(StringComparer.Ordinal);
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

        foreach (var fence in _state.Fences)
        {
            var screen = _engine.ScreenOf(fence);
            if (fence.Kind == FenceKind.Portal)
                SyncPortal(fence, screen);
            else
                SyncFence(fence, screen);
        }

        _tray?.SetHidden(_state.QuickHidden);
        if (_state.FadeWhenIdle)
            ApplyRest(CursorPoint());
        RefreshPeek();
    }

    private void SyncFence(FenceModel fence, PixelRect screen)
    {
        bool shown = !_state.QuickHidden || fence.KeepVisible;
        if (_fences.TryGetValue(fence.Id, out var bound) && !bound.Uses(fence))
        {
            bound.Close();
            _fences.Remove(fence.Id);
        }

        if (!_fences.TryGetValue(fence.Id, out var window) || !window.IsAlive)
        {
            window?.Close();
            window = new FenceWindow(_host, fence);
            window.UseCorner(fence.Corner ?? _state.CornerStyle);
            window.BoundsChanged += (rect, final) => OnFenceBounds(fence, rect, final);
            window.RollupRequested += () =>
            {
                fence.RolledUp = !fence.RolledUp;
                Touch();
                Relayout(false);
            };
            window.CloseRequested += () =>
            {
                window.Close();
                _fences.Remove(fence.Id);
                _engine?.Close(fence);
                Touch();
                Relayout(false);
            };
            window.RenameRequested += () => Rename(fence, window);
            window.StyleRequested += () => Style(fence, window);
            window.SortRequested += mode =>
            {
                fence.Sort = mode;
                Touch();
                Relayout(false);
            };
            window.KeepVisibleRequested += () => ToggleKeep(fence);
            window.PortalRequested += CreatePortal;
            if (!shown) window.SetVisible(false);
            window.Open(screen);
            _fences[fence.Id] = window;
        }
        else
        {
            window.UseCorner(fence.Corner ?? _state.CornerStyle);
            if (shown && !window.IsInteracting && !window.Matches(screen, fence.RolledUp))
                window.ShowAt(screen);
        }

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
            portal.BoundsChanged += (rect, final) => OnFenceBounds(fence, rect, final);
            portal.CloseRequested += () =>
            {
                portal.Dispose();
                _portals.Remove(fence.Id);
                _engine?.Close(fence);
                Touch();
                Relayout(false);
            };
            portal.PathChanged += _ => Touch();
            portal.KeepVisibleRequested += () => ToggleKeep(fence);
            portal.Open(screen);
            _portals[fence.Id] = portal;
        }
        else if (Shown(fence) && !portal.IsInteracting && !portal.Matches(screen))
        {
            portal.ShowAt(screen);
        }

        portal.ApplyTitle();
        if (!Shown(fence))
        {
            if (portal.Visible) portal.Hide();
        }
        else
        {
            portal.Reveal();
        }

        if (_peeking && Shown(fence)) portal.SetAbove(true);
    }

    private FenceTarget? FindFenceTarget(PixelPoint point)
    {
        // Окно папки лежит поверх области со значками: под ним область не цель курсора.
        if (PortalAt(point) != null) return null;
        for (int index = _state.Fences.Count - 1; index >= 0; index--)
        {
            var fence = _state.Fences[index];
            if (fence.Kind != FenceKind.Icons) continue;
            if (_state.QuickHidden && !fence.KeepVisible) continue;
            if (!_fences.TryGetValue(fence.Id, out var window)) continue;
            var edge = window.HitAt(point);
            if (edge != FenceEdge.Miss) return new FenceTarget(window, edge);
        }

        return null;
    }

    private void OnFenceBounds(FenceModel fence, PixelRect rect, bool final)
    {
        _engine?.SetScreen(fence, rect);
        _engine?.SetAdjusting(fence.Id, !final);
        if (_icons != null && _engine != null && !final)
            MoveIcons(_engine.Place(_cache));
        if (_peeking) RefreshPeek();

        if (final)
        {
            _engine?.SetAdjusting(fence.Id, false);
            Touch();
            Relayout(false);
        }
    }

    private void CreateFence(PixelRect screen)
    {
        if (_engine == null || _icons == null) return;
        if (_state.QuickHidden)
        {
            _state.QuickHidden = false;
            _tray?.SetHidden(false);
        }

        _cache = _icons.Snapshot();
        var fence = _engine.CreateIconFence(screen, _cache);
        Log.Info($"Создана область «{fence.Title}»: {fence.Width}×{fence.Height}.");
        Touch();
        Relayout(true);
    }

    private void CreateDemoFence()
    {
        var monitor = Monitors.Primary;
        var regions = LayoutPresets.Regions(LayoutPresets.Right, monitor.Work);
        if (regions.Count > 0) CreateFence(regions[0]);
    }

    private void CreatePortal()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = Phrases.Get("dialog.folder"),
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != DialogResult.OK || _engine == null) return;
        if (_state.QuickHidden)
        {
            _state.QuickHidden = false;
            _tray?.SetHidden(false);
        }

        _engine.CreatePortal(DefaultRect(460, 560), dialog.SelectedPath);
        Touch();
        Relayout(false);
    }

    private void ToggleKeep(FenceModel fence)
    {
        fence.KeepVisible = !fence.KeepVisible;
        Touch();
        Relayout(false);
    }

    private bool Shown(FenceModel fence) => !_state.QuickHidden || fence.KeepVisible;

    private void TogglePeek()
    {
        if (_peeking) EndPeek();
        else BeginPeek();
    }

    private void BeginPeek()
    {
        if (_engine == null || _peeking) return;
        _peeking = true;
        _hotkey?.ArmEscape(true);
        ShellIcons.Clear();
        RefreshPeek();
    }

    private void EndPeek()
    {
        if (!_peeking) return;
        _peeking = false;
        _hotkey?.ArmEscape(false);
        foreach (var overlay in _overlays.Values) overlay.Close();
        _overlays.Clear();
        foreach (var portal in _portals.Values)
        {
            if (!portal.IsDisposed) portal.SetAbove(false);
        }
    }

    private void RefreshPeek()
    {
        if (!_peeking || _engine == null) return;
        var alive = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fence in _state.Fences)
        {
            if (fence.Kind != FenceKind.Icons || !Shown(fence) || !_fences.ContainsKey(fence.Id)) continue;
            alive.Add(fence.Id);
            if (!_overlays.TryGetValue(fence.Id, out var overlay))
            {
                overlay = new PeekOverlay();
                _overlays[fence.Id] = overlay;
            }

            bool busy = _fences.TryGetValue(fence.Id, out var window) && window.IsInteracting;
            bool rested = _state.FadeWhenIdle && !busy && !string.Equals(_awakeId, fence.Id, StringComparison.Ordinal);
            overlay.Update(
                _engine.VisualRect(fence),
                fence,
                fence.Corner ?? _state.CornerStyle,
                rested,
                _engine.PeekOf(fence, _cache));
        }

        foreach (var id in _overlays.Keys.Where(id => !alive.Contains(id)).ToArray())
        {
            _overlays[id].Close();
            _overlays.Remove(id);
        }

        foreach (var fence in _state.Fences)
        {
            if (fence.Kind != FenceKind.Portal || !Shown(fence)) continue;
            if (_portals.TryGetValue(fence.Id, out var portal) && !portal.IsDisposed)
                portal.SetAbove(true);
        }
    }

    private void ToggleQuickHide()
    {
        if (_engine == null) return;
        _engine.ToggleQuickHide();
        _tray?.SetHidden(_state.QuickHidden);
        Touch();
        Relayout(false);
    }

    private void ApplyPreset(string name)
    {
        if (_engine == null) return;
        var cursor = CursorPoint();
        var monitor = Monitors.FromPoint(cursor);
        _engine.ApplyPreset(name, monitor.Work, monitor.Device);
        Touch();
        Relayout(true);
    }

    private void SaveSnapshot()
    {
        var name = Dialogs.Prompt(Phrases.Get("dialog.layoutTitle"), Phrases.Get("dialog.name"), Phrases.Get("dialog.layoutDefault"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var copy = LayoutStore.Clone(_state);
        _state.Snapshots.RemoveAll(snapshot => string.Equals(snapshot.Name, name, StringComparison.CurrentCultureIgnoreCase));
        _state.Snapshots.Add(new SavedLayout { Name = name, Fences = copy.Fences });
        if (_tray != null) _tray.Snapshots = _state.Snapshots.Select(snapshot => snapshot.Name).ToArray();
        Touch();
    }

    private void LoadSnapshot(string name)
    {
        var snapshot = _state.Snapshots.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (snapshot == null || _engine == null) return;
        var copy = LayoutStore.Clone(new AppState { Fences = snapshot.Fences, CornerStyle = _state.CornerStyle });
        _state.Fences = copy.Fences;
        Touch();
        Relayout(true);
    }

    private void RestoreOriginal()
    {
        if (!Dialogs.Confirm(Phrases.Get("dialog.restore")))
            return;
        var backup = _store.LoadBackup();
        if (backup == null || _icons == null) return;
        foreach (var fence in _state.Fences.Where(fence => fence.Kind == FenceKind.Icons))
            fence.Icons.Clear();
        var moves = backup.Icons.ToDictionary(icon => icon.Key, icon => new PixelPoint(icon.X, icon.Y), StringComparer.OrdinalIgnoreCase);
        _icons.Move(moves);
        foreach (var icon in backup.Icons)
            _state.FreePositions[icon.Key] = new IconPoint { X = icon.X, Y = icon.Y };
        _cache = _icons.Snapshot();
        _engine?.MarkSeen(_cache);
        Touch();
    }

    private void RestoreAndExit()
    {
        var backup = _store.LoadBackup();
        if (backup != null && _icons != null)
        {
            if (_host.Attach())
            {
                var moves = backup.Icons.ToDictionary(icon => icon.Key, icon => new PixelPoint(icon.X, icon.Y), StringComparer.OrdinalIgnoreCase);
                _icons.Move(moves);
            }

            _icons.ApplyFlags(backup.FolderFlags);
        }

        _state.Fences.Clear();
        _state.QuickHidden = false;
        _store.Save(_state);
        Exited = true;
        Log.Info("Исходное расположение значков возвращено.");
    }

    private void EnsureBackup()
    {
        if (_store.LoadBackup() != null || _icons == null) return;
        var icons = _icons.Snapshot();
        _store.SaveBackup(new IconBackup
        {
            FolderFlags = _icons.CurrentFlags(),
            Icons = icons.Select(icon => new BackupIcon { Key = icon.Key, X = icon.Position.X, Y = icon.Position.Y }).ToList()
        });
        Log.Info($"Сохранён исходный снимок: {icons.Count} значков.");
    }

    private void EnsureHost(bool force)
    {
        bool windowsAlive = _fences.Values.All(window => window.IsAlive);
        if (!force && _host.IsAlive() && windowsAlive)
        {
            _desktopMissing = false;
            return;
        }

        double cooldown = _desktopMissing ? 1 : 8;
        if (!force && (DateTime.UtcNow - _lastAttach).TotalSeconds < cooldown) return;
        _lastAttach = DateTime.UtcNow;
        Log.Info("Повторное присоединение к рабочему столу.");
        bool attached = _host.Attach();
        _icons?.Invalidate();
        if (!attached)
        {
            _desktopMissing = true;
            return;
        }

        bool recovered = _desktopMissing;
        _desktopMissing = false;
        if (recovered) _iconMovesAfter = DateTime.UtcNow.AddSeconds(2);
        foreach (var window in _fences.Values) window.Close();
        _fences.Clear();
        SyncWindows();
        _gestures?.Reinstall();
    }

    private bool RefreshIcons()
    {
        if (_icons == null) return false;
        var snapshot = _icons.Snapshot();
        if (snapshot.Count == 0 && _cache.Count > 0) return false;
        _cache = snapshot;
        return true;
    }

    private bool MoveIcons(IReadOnlyDictionary<string, PixelPoint> moves)
    {
        if (moves.Count == 0 || _icons == null || DateTime.UtcNow < _iconMovesAfter) return false;
        _icons.Move(moves);
        return true;
    }

    private void Rename(FenceModel fence, FenceWindow window)
    {
        var name = Dialogs.Prompt(Phrases.Get("dialog.fenceTitle"), Phrases.Get("dialog.name"), fence.Title);
        if (string.IsNullOrWhiteSpace(name)) return;
        fence.Title = name;
        window.ShowAt(_engine!.ScreenOf(fence));
        if (_peeking) RefreshPeek();
        Touch();
    }

    private void Style(FenceModel fence, FenceWindow window)
    {
        var style = Dialogs.Style(fence.Color, fence.Opacity, fence.ShowBorder, fence.Corner ?? _state.CornerStyle);
        if (style == null) return;
        fence.Color = style.Value.Color;
        fence.Opacity = style.Value.Opacity;
        fence.ShowBorder = style.Value.Border;
        fence.Corner = style.Value.Corner;
        window.UseCorner(style.Value.Corner);
        window.ShowAt(_engine!.ScreenOf(fence));
        if (_peeking) RefreshPeek();
        Touch();
    }

    private PixelRect DefaultRect(int width, int height)
    {
        var monitor = Monitors.FromPoint(CursorPoint());
        int count = _state.Fences.Count;
        int x = monitor.Work.X + (monitor.Work.Width - width) / 2 + (count % 5) * 24;
        int y = monitor.Work.Y + (monitor.Work.Height - height) / 2 + (count % 5) * 24;
        return Monitors.Clamp(new PixelRect(x, y, width, height), monitor.Work, IconGrid.MinWidth, IconGrid.MinHeight(monitor.Dpi));
    }

    private static PixelPoint CursorPoint()
    {
        PInvoke.GetCursorPos(out var point);
        return new PixelPoint(point.X, point.Y);
    }

    private void ApplyStartupRegistration()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (_state.LaunchAtStartup)
                key.SetValue("Corral", $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue("Corral", throwOnMissingValue: false);
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось изменить автозапуск.", exception);
        }
    }

    private void Touch() => _dirty = true;

    private void Post(SendOrPostCallback callback)
    {
        if (_context == null)
            callback(null);
        else
            _context.Post(callback, null);
    }

    private sealed class HotkeyWindow : INativeWindow
    {
        private HWND _hwnd;
        public event Action<int>? Hotkey;
        public event Action? DisplayChanged;

        public unsafe void Open()
        {
            _hwnd = Windowing.Create(Windowing.MessageClass, WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, this);
            var mods = HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT | HOT_KEY_MODIFIERS.MOD_NOREPEAT;
            PInvoke.RegisterHotKey(_hwnd, 1, mods, 0x20);
            if (PInvoke.RegisterHotKey(_hwnd, 2, mods, 0x44).Value == 0)
                Log.Error("Ctrl+Alt+D не зарегистрирована.");
        }

        public void ArmEscape(bool armed)
        {
            if (_hwnd.IsNull) return;
            if (armed)
            {
                if (PInvoke.RegisterHotKey(_hwnd, 3, HOT_KEY_MODIFIERS.MOD_NOREPEAT, 0x1B).Value == 0)
                    Log.Error("Escape для показа поверх окон не зарегистрирована.");
            }
            else
            {
                PInvoke.UnregisterHotKey(_hwnd, 3);
            }
        }

        public void Close()
        {
            if (!_hwnd.IsNull)
            {
                PInvoke.UnregisterHotKey(_hwnd, 1);
                PInvoke.UnregisterHotKey(_hwnd, 2);
                PInvoke.UnregisterHotKey(_hwnd, 3);
            }

            Windowing.Destroy(_hwnd);
        }

        public nint HandleMessage(nint hwnd, uint message, nuint wParam, nint lParam)
        {
            if (message == 0x0312)
            {
                Hotkey?.Invoke((int)wParam);
                return 0;
            }

            if (message == 0x007E)
            {
                DisplayChanged?.Invoke();
                return 0;
            }

            return PInvoke.DefWindowProc(new HWND(hwnd), message, wParam, lParam);
        }
    }
}
