using Corral.Fences;
using Corral.Models;
using Corral.Storage;

namespace Corral.Desktop;

internal sealed class DesktopSession(DesktopHost host, LayoutEngine engine, LayoutStore store, Action requestRefresh) : IDisposable
{
    private readonly DesktopIcons _icons = new(host);
    private readonly DesktopChanges _changes = new(requestRefresh);
    private List<DesktopIcon> _cache = [];
    private bool _desktopMissing;
    private bool _iconsReady;
    private DateTime _lastAttach;
    private DateTime _iconMovesAfter;
    private bool _verifyMoves;

    public IReadOnlyList<DesktopIcon> Icons => _cache;

    public void Start()
    {
        _desktopMissing = !host.Attach();
        if (_desktopMissing)
            Log.Error("Области не к чему прикрепить: рабочий стол не найден.");
        _lastAttach = DateTime.UtcNow;
        _changes.Start();
    }

    public bool Reattach(bool force, bool windowsAlive)
    {
        bool attachedBefore = host.IsAlive();
        if (!force && attachedBefore && windowsAlive)
        {
            _desktopMissing = false;
            return false;
        }

        double cooldown = _desktopMissing ? 1 : 8;
        if (!force && (DateTime.UtcNow - _lastAttach).TotalSeconds < cooldown) return false;
        _lastAttach = DateTime.UtcNow;
        Log.Info("Повторное присоединение к рабочему столу.");
        bool attached = host.Attach();
        _icons.Invalidate();
        if (!attached)
        {
            _desktopMissing = true;
            return false;
        }

        bool recovered = _desktopMissing || !attachedBefore;
        _desktopMissing = false;
        if (recovered) _iconMovesAfter = DateTime.UtcNow.AddSeconds(2);
        return true;
    }

    private void ForgetMetadata(string? path)
    {
        _icons.ForgetMetadata(path);
        engine.ForgetMetadata(path);
    }

    public void Maintain(bool refreshMetadata)
    {
        if (_iconsReady && !_desktopMissing) _icons.SuspendArrange();
        if (refreshMetadata) ForgetMetadata(null);
    }

    public void Invalidate() => _icons.Invalidate();

    public bool Refresh()
    {
        if (_desktopMissing || DateTime.UtcNow < _iconMovesAfter) return false;
        _changes.Drain(ForgetMetadata);
        var snapshot = _icons.Snapshot();
        if (snapshot == null) return false;
        if (!_iconsReady && snapshot.Count > 0)
        {
            // Снимок делаем только после привязки к столу и до отключения автоупорядочения.
            if (!File.Exists(store.BackupPath))
            {
                if (_icons.CurrentFlags() is not uint flags) return false;
                store.SaveBackup(new IconBackup
                {
                    FolderFlags = flags,
                    Icons = snapshot.Select(icon => new BackupIcon { Key = icon.Key, X = icon.Position.X, Y = icon.Position.Y }).ToList()
                });
                Log.Info($"Сохранён исходный снимок: {snapshot.Count} значков.");
            }

            _icons.SuspendArrange();
            engine.MarkSeen(_changes.InitialIcons(snapshot));
            _iconsReady = true;
        }

        engine.SetMetrics(_icons.Metrics());
        _cache = snapshot;
        return true;
    }

    public bool TakeVerification()
    {
        bool verify = _verifyMoves;
        _verifyMoves = false;
        return verify;
    }

    public bool Move(IReadOnlyDictionary<string, PixelPoint> moves, bool verify = true)
    {
        if (_desktopMissing || moves.Count == 0 || DateTime.UtcNow < _iconMovesAfter) return false;
        bool sent = _icons.Move(moves);
        if (sent) UpdatePositions(_cache, moves);
        if (verify && !_verifyMoves)
        {
            _verifyMoves = true;
            requestRefresh();
        }
        return sent;
    }

    // Между отправкой позиций и следующим снимком может прийти ещё один
    // жест. Для него исходной точкой служит последнее отправленное положение.
    internal static void UpdatePositions(List<DesktopIcon> cache, IReadOnlyDictionary<string, PixelPoint> moves)
    {
        for (int i = 0; i < cache.Count; i++)
            if (moves.TryGetValue(cache[i].Key, out var point))
                cache[i] = cache[i] with { Position = point };
    }

    public void Dispose()
    {
        _changes.Dispose();
        if (!_iconsReady) return;
        _iconsReady = false;
        try
        {
            if (_icons.Snapshot() is { } icons)
                _icons.Move(engine.ExitPositions(icons));
        }
        finally
        {
            _icons.RestoreArrange();
        }
    }
}
