namespace Corral.Desktop;

// События приходят с рабочих потоков. За одну серию изменений отправляем в UI один сигнал.
internal sealed class DesktopChanges : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _createdAtStartup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action _signal;
    private bool _refreshAll;
    private bool _disposed;

    public DesktopChanges(Action signal) => _signal = signal;

    public void Start()
    {
        var folders = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory };
        foreach (var directory in folders.Select(folder => Environment.GetFolderPath(folder)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(directory)) continue;
            try
            {
                var watcher = new FileSystemWatcher(directory)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _watchers.Add(watcher);
                watcher.Created += (_, args) => Notify(args.FullPath, created: true);
                watcher.Deleted += Changed;
                watcher.Changed += Changed;
                watcher.Renamed += (_, args) => { Notify(args.OldFullPath); Notify(args.FullPath, created: true); };
                watcher.Error += (_, _) => Notify(null);
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                Log.Error("Наблюдение за рабочим столом недоступно, используется периодическая проверка.", ex);
            }
        }
    }

    private void Changed(object sender, FileSystemEventArgs args) => Notify(args.FullPath);

    internal void Notify(string? path, bool created = false)
    {
        bool signal;
        lock (_paths)
        {
            if (_disposed) return;
            if (created && path != null && _createdAtStartup is { Count: < 4096 })
                _createdAtStartup.Add(path);
            if (_refreshAll) return;
            signal = _paths.Count == 0;
            if (path == null || _paths.Count >= 128) _refreshAll = true;
            else _paths.Add(path);
        }
        if (signal) _signal();
    }

    // В начале запуска Проводник может вернуть пустой вид. Считаем новыми
    // только файлы, о появлении которых уже сообщил наблюдатель.
    public IEnumerable<DesktopIcon> InitialIcons(IEnumerable<DesktopIcon> snapshot)
    {
        HashSet<string>? created;
        lock (_paths)
        {
            created = _createdAtStartup;
            _createdAtStartup = null;
        }
        return created is not { Count: > 0 } ? snapshot :
            snapshot.Where(icon => !created.Contains(icon.FilePath ?? icon.Key));
    }

    public void Drain(Action<string?> invalidate)
    {
        string?[] paths;
        lock (_paths)
        {
            if (!_refreshAll && _paths.Count == 0) return;
            paths = _refreshAll ? [null] : _paths.ToArray();
            _paths.Clear();
            _refreshAll = false;
        }
        foreach (var path in paths) invalidate(path);
    }

    public void Dispose()
    {
        lock (_paths) _disposed = true;
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
    }
}
