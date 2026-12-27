using System.Windows.Forms;
using Corral.Desktop;
using Corral.Fences;
using Corral.Models;
using Corral.Storage;
using Corral.Tray;
using Corral.Ui;
using Windows.Win32;

namespace Corral;

public sealed class AppController
{
    private readonly LayoutStore _store = new();
    private readonly DesktopHost _host = new();
    private AreaWindows? _windows;
    private AppState _state = new();
    private DesktopSession? _desktop;
    private LayoutEngine? _engine;
    private DesktopGestures? _gestures;
    private TrayController? _tray;
    private HotkeyWindow? _hotkey;
    private DesktopSchedule? _schedule;
    private int _maintenanceTicks;
    private SynchronizationContext? _context;
    private bool _shutDown;
    private readonly Dictionary<string, DateTime> _autoLeave = new(StringComparer.Ordinal);
    private bool _dirty;
    private bool _saveFailed;
    private IReadOnlyList<DesktopIcon> Icons => _desktop?.Icons ?? [];

    public bool LaunchAtStartup => _state.LaunchAtStartup;

    private AppearanceSettings? _appearance;
    private AppearanceSettings Appearance => _appearance ??= new AppearanceSettings(_state, () =>
    {
        _windows?.RepaintAll();
        Touch();
    });

    public double DefaultOpacity => Appearance.DefaultOpacity;
    public void ApplyOpacity(double opacity) => Appearance.ApplyOpacity(opacity);
    public string DefaultColor { get => Appearance.DefaultColor; set => Appearance.DefaultColor = value; }
    public bool ShowBorder { get => Appearance.ShowBorder; set => Appearance.ShowBorder = value; }
    public FenceCorner CornerStyle { get => Appearance.CornerStyle; set => Appearance.CornerStyle = value; }
    public string? ChooseColor() => Appearance.ChooseColor();
    public void ApplyColor(string hex) => Appearance.ApplyColor(hex);
    public void ApplyTheme(AreaTheme theme) => Appearance.ApplyTheme(theme);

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
            _windows?.ApplyRest(CursorPoint());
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
        _context = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        Monitors.Refresh();
        _state = _store.Load();
        _appearance = null;
        var language = Phrases.Normalize(_state.Language);
        if (!string.Equals(_state.Language, language, StringComparison.Ordinal))
        {
            _state.Language = language;
            Touch();
        }

        Phrases.Use(language);
        Chrome.Use(_state.DarkInterface);
        if (args.Any(arg => arg.Equals("--restore", StringComparison.OrdinalIgnoreCase)))
        {
            RestoreAndExit();
            return;
        }

        _engine = new LayoutEngine(_state);
        _engine.MembershipChanged += Touch;
        _desktop = new DesktopSession(_host, _engine, _store, () => Post(_ => _schedule?.RefreshSoon()));
        _desktop.Start();
        _windows = new AreaWindows(_state, _host, _engine, () => Icons, WireFence, WirePortal);
        RefreshIcons();
        if (_engine.SeedRules())
            Touch();
        if (args.Any(arg => arg.Equals("--diagnose", StringComparison.OrdinalIgnoreCase)))
            Log.Info($"Значков: {Icons.Count}. Первый: {string.Join(", ", Icons.Take(5).Select(icon => $"{icon.Name}@{icon.Position.X},{icon.Position.Y}"))}");

        _gestures = new DesktopGestures(_engine, () => Icons);
        _gestures.HitFence = _windows.FindFenceTarget;
        _gestures.Hover += NoteHover;
        _gestures.DragPressed += () => _engine?.RememberDown(Icons);
        _gestures.DragReleased += () => _schedule?.RefreshSoon();
        _gestures.Scroll.ScrollTo += MoveScroll;
        _gestures.Scroll.Wheel += WheelScroll;
        _gestures.Later = action => Post(_ => action());
        _gestures.Selection.FenceDrawn += rect => Post(_ => CreateFence(rect));
        _gestures.IconDropped += (key, cursor, topLeft) => Post(_ =>
        {
            _engine?.NoteDrop(key, cursor, topLeft);
            Relayout(true);
        });
        _gestures.QuickHideToggle += () => Post(_ => ToggleQuickHide());
        _gestures.Pointer.Rollup += window => Post(_ => window.RequestRollup());
        _gestures.MenuRequested += (window, point) => Post(_ =>
        {
            SelectTab(window, window.TabAt(point));
            window.ShowContextMenu(point);
        });
        _gestures.Pointer.TabChosen += (window, index) => SelectTab(window, index);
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
            Relayout(save: false);
        };
        _hotkey.Open();
        _tray = new TrayController();
        WireTray();
        _schedule = new DesktopSchedule(Reconcile, SaveIfDirty, ExpireAutoRoll, MaintainDesktop);
        EnsureHost(force: false);
        if (args.Any(arg => arg.Equals("--demo", StringComparison.OrdinalIgnoreCase)))
            CreateDemoFence();
        Relayout(save: true);
        if (_state.FadeWhenIdle)
            _windows?.ApplyRest(CursorPoint());
        SaveIfDirty();

        _tray.Balloon(Phrases.Get("balloon.welcome"));
        Log.Info("Corral запущен.");
    }

    private void NoteHover(PixelPoint point)
    {
        if (_engine == null) return;
        bool held = (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (held)
        {
            if (_gestures != null && _gestures.IsIconDrag(point))
                ExpandRolled(point);
            _autoLeave.Clear();
        }

        _windows?.ApplyRest(point);
        if (held || !_state.AutoRollup) return;

        var active = _windows?.HoveredWindow(point);
        var now = DateTime.UtcNow;
        bool changed = false;
        foreach (var fence in _state.Fences)
        {
            if (!_engine.IsShown(fence)) continue;
            if (_windows?.IsBusy(fence) == true)
            {
                _autoLeave.Remove(fence.Id);
                continue;
            }

            if (fence.Id == active)
            {
                _autoLeave.Remove(fence.Id);
                if (fence.RolledUp)
                {
                    _engine.SetRolled(fence, false);
                    changed = true;
                }
            }
            else if (!fence.RolledUp && !_autoLeave.ContainsKey(fence.Id))
            {
                _autoLeave[fence.Id] = now.AddMilliseconds(400);
                _schedule?.RollAfter(400);
            }
        }

        if (changed)
        {
            Touch();
            Relayout(false);
        }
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
        if (_desktop == null || _engine == null) return;
        var moves = _engine.Place(Icons);
        SyncWindows();
        MoveIcons(moves);
        Touch();
    }

    private void ExpandRolled(PixelPoint point)
    {
        var hit = _windows?.FindFenceTarget(point);
        if (hit == null || _engine == null) return;
        var fence = _state.Fences.FirstOrDefault(item => item.Id == hit.Value.Window.Id);
        if (fence == null || !fence.RolledUp || _windows?.IsBusy(fence) == true) return;
        _engine.SetRolled(fence, false);
        _autoLeave.Remove(fence.Id);
        Touch();
        if (fence.Kind == FenceKind.Icons)
            RevealFence(fence);
        _windows?.Find(fence.Id)?.ShowAt(_engine.ScreenOf(fence));
        _windows?.RefreshPeek();
    }

    private void RevealFence(FenceModel fence)
    {
        if (_desktop == null || _engine == null) return;
        if (!RefreshIcons()) return;
        if (MoveIcons(_engine.Reveal(fence, Icons))) Touch();
    }

    private void ExpireAutoRoll()
    {
        if (_engine == null || !_state.AutoRollup || _autoLeave.Count == 0) return;
        var now = DateTime.UtcNow;
        bool changed = false;
        foreach (var (id, due) in _autoLeave.ToArray())
        {
            if (now < due) continue;
            _autoLeave.Remove(id);
            var fence = _state.Fences.FirstOrDefault(item => item.Id == id);
            if (fence == null || !_engine.IsShown(fence)) continue;
            if (fence.RolledUp || _windows?.IsBusy(fence) == true) continue;
            _engine.SetRolled(fence, true);
            changed = true;
        }

        if (_autoLeave.Count != 0)
            _schedule?.RollAfter((int)Math.Ceiling((_autoLeave.Values.Min() - now).TotalMilliseconds));
        if (changed)
        {
            Touch();
            Relayout(false);
        }
    }

    public bool SaveSettings(bool launchAtStartup)
    {
        // Открытие настроек другой сборки не должно менять путь автозапуска.
        if (launchAtStartup != _state.LaunchAtStartup && StartupRegistration.Apply(launchAtStartup))
            _state.LaunchAtStartup = launchAtStartup;
        Touch();
        SaveIfDirty();
        return launchAtStartup == _state.LaunchAtStartup;
    }

    private void SaveIfDirty()
    {
        if (!_dirty) return;
        try
        {
            _store.Save(_state);
            _dirty = false;
            _saveFailed = false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (!_saveFailed) Log.Error("Не удалось сохранить раскладку.", exception);
            _saveFailed = true;
            _schedule?.SaveSoon(retry: true);
        }
    }

    public void Shutdown()
    {
        if (_shutDown) return;
        _shutDown = true;
        try
        {
            _schedule?.Dispose();
            _gestures?.Dispose();
            EndPeek();
            _hotkey?.Close();
            try
            {
                _desktop?.Dispose();
            }
            finally
            {
                _windows?.Dispose();
            }
        }
        catch (Exception exception)
        {
            Log.Error("Ошибка при выходе.", exception);
        }
        finally
        {
            _tray?.Dispose();
            if (_engine != null)
            {
                Touch();
                SaveIfDirty();
            }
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
        _tray.Rules += EditRules;
        _tray.Settings += () => ShowSettings?.Invoke();
        _tray.Exit += () => RequestExit?.Invoke();
        _tray.Snapshots = _state.Snapshots.Select(snapshot => snapshot.Name).ToArray();
        _tray.SetHidden(_state.QuickHidden);
    }

    private void MaintainDesktop()
    {
        if (_shutDown) return;
        EnsureHost(force: false);
        bool refresh = ++_maintenanceTicks % 6 == 0;
        _desktop?.Maintain(refresh);
        if (refresh || _gestures?.IsInstalled == false)
            _gestures?.Reinstall();
        Reconcile();
    }

    private void Reconcile()
    {
        if (_desktop == null || _engine == null || _shutDown) return;
        try
        {
            bool verifying = _desktop.TakeVerification();
            bool leftDown = (PInvoke.GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (!RefreshIcons()) return;
            var moves = _engine.Plan(Icons, leftDown);
            SyncWindows();
            if (MoveIcons(moves, verify: !verifying)) Touch();
        }
        catch (Exception exception)
        {
            Log.Error("Сбой согласования значков.", exception);
            _desktop.Invalidate();
        }
    }

    private void Relayout(bool save)
    {
        if (_desktop == null || _engine == null) return;
        if (!RefreshIcons())
        {
            if (_host.IsAlive()) SyncWindows();
            return;
        }
        var moves = _engine.Plan(Icons, leftDown: false);
        SyncWindows();
        MoveIcons(moves);
        if (save) Touch();
    }

    private void SyncWindows()
    {
        _windows?.Sync(CursorPoint());
        _tray?.SetHidden(_state.QuickHidden);
    }

    private void TogglePeek()
    {
        if (_windows == null) return;
        if (_windows.Peeking) EndPeek();
        else
        {
            _hotkey?.ArmEscape(true);
            _windows.BeginPeek();
        }
    }

    private void EndPeek()
    {
        if (_windows?.Peeking != true) return;
        _hotkey?.ArmEscape(false);
        _windows.EndPeek();
    }

    private void WirePortal(PortalWindow portal, FenceModel fence)
    {
        portal.BoundsChanged += (rect, final) => OnFenceBounds(fence, rect, final);
        portal.CloseRequested += () =>
        {
            _engine?.Close(fence);
            Touch();
            Relayout(false);
        };
        portal.PathChanged += _ => Touch();
        portal.KeepVisibleRequested += () => ToggleKeep(fence);
    }

    private void WireFence(FenceWindow window)
    {
        window.BoundsChanged += (rect, final) => OnIconBounds(window, rect, final);
        window.Menu.RollupRequested += () =>
        {
            if (_engine == null) return;
            _engine.SetRolled(window.Active, !window.Active.RolledUp);
            Touch();
            Relayout(false);
        };
        window.Menu.CloseRequested += () => CloseFenceWindow(window);
        window.Menu.RenameRequested += () => Rename(window.Active, window);
        window.Menu.StyleRequested += () => Style(window.Active, window);
        window.Menu.SortRequested += mode =>
        {
            window.Active.Sort = mode;
            Touch();
            Relayout(false);
        };
        window.Menu.KeepVisibleRequested += () => ToggleKeep(window.Active);
        window.Menu.PortalRequested += CreatePortal;
        window.DetachRequested += (index, point) => DetachTab(window, index, point);
    }

    private void OnIconBounds(FenceWindow window, PixelRect rect, bool final)
    {
        if (_engine == null) return;
        var fence = window.Active;
        if (final && window.TakeTitleDrop(out var drop) && _windows?.PortalAt(drop) == null && _engine.TitleHostAt(drop, fence) is FenceModel target)
        {
            _engine.SetAdjusting(fence.Id, false);
            _engine.Join(fence, target);
            Touch();
            Relayout(false);
            return;
        }

        OnFenceBounds(fence, rect, final);
    }

    private void SelectTab(FenceWindow window, int index)
    {
        if (_engine == null) return;
        var tabs = window.Tabs;
        if ((uint)index >= (uint)tabs.Count || ReferenceEquals(tabs[index], window.Active)) return;
        _engine.Activate(tabs[index]);
        Touch();
        Relayout(false);
    }

    private void DetachTab(FenceWindow window, int index, PixelPoint point)
    {
        if (_engine == null) return;
        var tabs = window.Tabs;
        if ((uint)index >= (uint)tabs.Count || tabs.Count < 2) return;
        var tab = tabs[index];
        var origin = window.DragScreen;
        window.CancelDrag();
        _engine.SetScreen(window.Active, origin);
        _engine.Detach(tab);
        _windows?.Rebind(window, tabs.First(item => !ReferenceEquals(item, tab)));
        var monitor = Monitors.FromPoint(point);
        int title = IconGrid.TitleHeight(monitor.Dpi);
        var placed = Monitors.Clamp(
            new PixelRect(point.X - origin.Width / 2, point.Y - title / 2, origin.Width, origin.Height),
            monitor.Work,
            IconGrid.MinWidth,
            IconGrid.MinHeight(monitor.Dpi));
        _engine.SetScreen(tab, placed);
        Touch();
        Relayout(false);
        if (_windows?.Find(tab.Id) is { IsAlive: true } born && !ReferenceEquals(born, window))
        {
            born.DragBegin(FenceEdge.Title, point, fromDetach: true);
            _gestures?.Pointer.Retarget(born);
        }
    }

    private void CloseFenceWindow(FenceWindow window)
    {
        if (_engine == null) return;
        var fence = window.Active;
        var rest = _engine.TabsOf(fence).Where(item => !ReferenceEquals(item, fence)).ToList();
        if (rest.Count > 0 && RefreshIcons())
            MoveIcons(_engine.ReleaseIcons(fence, Icons));
        _engine.Close(fence);
        window.CancelDrag();
        _windows?.Rebind(window, rest.FirstOrDefault());

        Touch();
        Relayout(false);
    }

    private void OnFenceBounds(FenceModel fence, PixelRect rect, bool final)
    {
        _engine?.SetScreen(fence, rect);
        _engine?.SetAdjusting(fence.Id, !final);
        if (_desktop != null && _engine != null && !final)
            MoveIcons(_engine.Place(Icons));
        _windows?.RefreshPeek();

        if (final)
        {
            Touch();
            Relayout(false);
        }
    }

    private void CreateFence(PixelRect screen)
    {
        if (_engine == null || _desktop == null) return;
        if (_state.QuickHidden)
        {
            _state.QuickHidden = false;
            _tray?.SetHidden(false);
        }

        var fence = _engine.CreateIconFence(screen, RefreshIcons() ? Icons : []);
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
        if (_engine == null) return;
        _engine.SetKeep(fence, !fence.KeepVisible);
        Touch();
        Relayout(false);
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

    private void EditRules()
    {
        using var editor = new RuleEditor(_state, SaveRules);
        editor.ShowDialog();
    }

    private bool SaveRules(List<IconRule> draft, bool applyExisting)
    {
        if (_engine == null) return false;
        if (applyExisting)
        {
            if (!RefreshIcons())
            {
                MessageBox.Show(Phrases.Get("rules.unavailable"), "Corral", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            var changes = _engine.PreviewRules(draft, Icons);
            if (changes.Count > 0)
            {
                var totals = changes.GroupBy(change => change.Target).Select(group => $"{group.Key.Title} — {group.Count()}");
                var message = changes.Count == 1
                    ? Phrases.Get("rules.confirmOne")
                    : string.Format(Phrases.Get("rules.confirm"), changes.Count);
                if (!Dialogs.Confirm(message, totals.ToArray())) return false;
                _engine.ApplyRules(changes);
            }
        }

        _state.Rules = IconRules.Repair(draft, _state.Fences);
        Touch();
        if (applyExisting) Relayout(true);
        SaveIfDirty();
        return true;
    }

    private void SaveSnapshot()
    {
        var name = Dialogs.Prompt(Phrases.Get("dialog.layoutTitle"), Phrases.Get("dialog.name"), Phrases.Get("dialog.layoutDefault"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var copy = LayoutStore.Clone(new AppState { Fences = _state.Fences, Rules = _state.Rules, CornerStyle = _state.CornerStyle });
        _state.Snapshots.RemoveAll(snapshot => string.Equals(snapshot.Name, name, StringComparison.CurrentCultureIgnoreCase));
        _state.Snapshots.Add(new SavedLayout { Name = name, Fences = copy.Fences, Rules = copy.Rules });
        if (_tray != null) _tray.Snapshots = _state.Snapshots.Select(snapshot => snapshot.Name).ToArray();
        Touch();
    }

    private void LoadSnapshot(string name)
    {
        var snapshot = _state.Snapshots.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (snapshot == null || _engine == null) return;
        var copy = LayoutStore.Clone(new AppState { Fences = snapshot.Fences, Rules = snapshot.Rules, CornerStyle = _state.CornerStyle });
        _autoLeave.Clear();
        _state.Fences = copy.Fences;
        _state.Rules = copy.Rules;
        Touch();
        Relayout(true);
    }

    private void RestoreOriginal()
    {
        if (!Dialogs.Confirm(Phrases.Get("dialog.restore")))
            return;
        var backup = _store.LoadBackup();
        if (backup == null || _engine == null || !RefreshIcons() || !RestoreIcons(backup, Icons)) return;
        foreach (var fence in _state.Fences.Where(fence => fence.Kind == FenceKind.Icons))
            fence.Icons.Clear();
        _engine.MarkSeen(Icons);
        Touch();
    }

    private void RestoreAndExit()
    {
        Exited = true;
        var backup = _store.LoadBackup();
        var standalone = new DesktopIcons(_host);
        if (backup == null || !_host.Attach() || standalone.Snapshot() is not { } icons
            || !RestoreIcons(backup, icons, standalone))
        {
            Log.Error("Не удалось восстановить значки. Раскладка сохранена без изменений.");
            return;
        }

        standalone.ApplyFlags(backup.FolderFlags);
        _state.Fences.Clear();
        _state.Rules = IconRules.Repair(_state.Rules, _state.Fences);
        _state.QuickHidden = false;
        _store.Save(_state);
        Log.Info("Исходное расположение значков возвращено.");
    }

    private bool RestoreIcons(IconBackup backup, IReadOnlyList<DesktopIcon> icons, DesktopIcons? standalone = null)
    {
        if (icons.Count == 0 || backup.Icons.Count == 0) return false;
        var moves = (_engine ?? new LayoutEngine(_state)).OriginalPositions(backup, icons);
        if (moves.Count == 0 || !(standalone?.Move(moves) ?? _desktop?.Move(moves) ?? false)) return false;
        foreach (var (key, point) in moves)
            _state.FreePositions[key] = new IconPoint { X = point.X, Y = point.Y };
        return true;
    }

    private void EnsureHost(bool force)
    {
        if (_desktop?.Reattach(force, _windows?.Alive == true) != true) return;
        _windows?.CloseFences();
        SyncWindows();
        _gestures?.Reinstall();
    }

    private bool RefreshIcons() => _desktop?.Refresh() == true;

    private bool MoveIcons(IReadOnlyDictionary<string, PixelPoint> moves, bool verify = true) =>
        _desktop?.Move(moves, verify) == true;

    private void Rename(FenceModel fence, FenceWindow window)
    {
        var name = Dialogs.Prompt(Phrases.Get("dialog.fenceTitle"), Phrases.Get("dialog.name"), fence.Title);
        if (string.IsNullOrWhiteSpace(name)) return;
        fence.Title = name;
        window.ShowAt(_engine!.ScreenOf(fence));
        _windows?.RefreshPeek();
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
        _windows?.RefreshPeek();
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

    private void Touch()
    {
        _dirty = true;
        _schedule?.SaveSoon();
    }

    private void Post(SendOrPostCallback callback)
    {
        if (_shutDown) return;
        if (_context == null)
            callback(null);
        else
            _context.Post(state => { if (!_shutDown) callback(state); }, null);
    }
}
