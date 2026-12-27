using Timer = System.Windows.Forms.Timer;

namespace Corral.Desktop;

// Таймеры UI не накапливают задания, пока поток занят диалогом или Проводником.
internal sealed class DesktopSchedule : IDisposable
{
    private readonly Timer _changes;
    private readonly Timer _save;
    private readonly Timer _roll;
    private readonly Timer _maintenance;
    private bool _disposed;

    public DesktopSchedule(Action reconcile, Action save, Action roll, Action maintenance)
    {
        _changes = Once(160, reconcile);
        _save = Once(500, save);
        _roll = Once(400, roll);
        _maintenance = new Timer { Interval = 5000 };
        _maintenance.Tick += (_, _) => maintenance();
        _maintenance.Start();
    }

    private static Timer Once(int delay, Action action)
    {
        var timer = new Timer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        return timer;
    }

    public void RefreshSoon()
    {
        if (!_disposed && !_changes.Enabled) _changes.Start();
    }

    public void SaveSoon(bool retry = false)
    {
        if (_disposed || _save.Enabled) return;
        _save.Interval = retry ? 5000 : 500;
        _save.Start();
    }

    public void RollAfter(int delay)
    {
        if (_disposed || _roll.Enabled) return;
        _roll.Interval = Math.Clamp(delay, 1, 400);
        _roll.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        _maintenance.Dispose();
        _roll.Dispose();
        _save.Dispose();
        _changes.Dispose();
    }
}
