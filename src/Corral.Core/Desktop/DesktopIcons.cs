using System.Runtime.InteropServices;
using Corral.Interop;
using Corral.Models;

namespace Corral.Desktop;

internal sealed record DesktopIcon(string Key, string Name, string? FilePath, PixelPoint Position);

internal readonly record struct IconMetrics(int SpacingX, int SpacingY, int IconSize);

internal sealed class DesktopIcons
{
    private readonly DesktopHost _host;
    private Dictionary<string, int> _indexes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Name, string? Path)> _metadata = new(StringComparer.OrdinalIgnoreCase);
    private IFolderView2? _view;
    private uint? _savedFlags;
    private bool _loggedMove;
    private bool _bindReported;
    private DateTime _bindRetry;
    private const int StyleIndex = -16;
    private const int AutoArrange = 0x100;
    private bool _restoreAutoArrange;

    public DesktopIcons(DesktopHost host) => _host = host;

    // null — неполный или недоступный вид. Только успешный обход обновляет индексы для Move.
    public List<DesktopIcon>? Snapshot()
    {
        _indexes.Clear();
        if (!_host.IsAlive() || _host.ListView().IsNull) return null;
        var view = View();
        if (view == null) return null;
        var folder = (IFolderView)view;
        if (folder.ItemCount(0, out int count) != 0 || count < 0)
        {
            Invalidate();
            return null;
        }

        var origin = _host.ListOrigin();
        var iid = typeof(IShellItem).GUID;
        var icons = new List<DesktopIcon>(count);
        var indexes = new Dictionary<string, int>(count, StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < count; index++)
        {
            object? itemObject = null;
            nint pidl = 0;
            try
            {
                var itemId = iid;
                if (view.GetItem(index, ref itemId, out itemObject) != 0 || itemObject is not IShellItem item)
                    return null;
                if (item.GetDisplayName(ShellIds.SigdnDesktopAbsoluteParsing, out var key) != 0 || string.IsNullOrWhiteSpace(key))
                    return null;
                if (!_metadata.TryGetValue(key, out var details))
                {
                    item.GetDisplayName(ShellIds.SigdnNormalDisplay, out var name);
                    string? path = item.GetDisplayName(ShellIds.SigdnFileSystemPath, out var file) == 0 ? file : null;
                    _metadata[key] = details = (name ?? key, path);
                }
                if (folder.Item(index, out pidl) != 0 || pidl == 0 || folder.GetItemPosition(pidl, out var point) != 0)
                    return null;
                if (!indexes.TryAdd(key, index)) continue;
                var position = new PixelPoint(origin.X + point.x, origin.Y + point.y);
                icons.Add(new DesktopIcon(key, details.Name, details.Path, position));
            }
            finally
            {
                if (pidl != 0) Marshal.FreeCoTaskMem(pidl);
                if (itemObject != null) Marshal.ReleaseComObject(itemObject);
            }
        }

        if (folder.ItemCount(0, out var finalCount) != 0 || finalCount != count) return null;
        _indexes = indexes;
        return icons;
    }

    public IconMetrics Metrics()
    {
        var view = View();
        int icon = 48;
        int spacingX = 75;
        int spacingY = 101;
        if (view == null) return new IconMetrics(spacingX, spacingY, icon);
        if (view.GetViewModeAndIconSize(out _, out int size) == 0 && size > 0)
            icon = size;
        var point = new ComPoint { x = -1, y = -1 };
        if (((IFolderView)view).GetSpacing(ref point) == 0 && point.x > 0 && point.y > 0)
        {
            spacingX = point.x;
            spacingY = point.y;
        }
        else
        {
            spacingX = icon + 28;
            spacingY = icon + 46;
        }

        return new IconMetrics(Math.Max(icon, spacingX), Math.Max(icon + 20, spacingY), icon);
    }

    public void SuspendArrange()
    {
        var view = View();
        if (view == null) return;
        if (view.GetCurrentFolderFlags(out uint flags) != 0) return;
        _savedFlags ??= flags;
        AllowFreePlacement();
        if ((flags & ShellIds.ArrangeMask) != 0)
            view.SetCurrentFolderFlags(ShellIds.ArrangeMask, 0);
    }

    private void AllowFreePlacement()
    {
        var list = _host.ListView();
        if (list.IsNull) return;
        nint style = GetWindowLongPtr(list, StyleIndex);
        if ((style & AutoArrange) == 0) return;
        _restoreAutoArrange = true;
        SetWindowLongPtr(list, StyleIndex, style & ~AutoArrange);
    }

    public void RestoreArrange()
    {
        if (_restoreAutoArrange)
        {
            var list = _host.ListView();
            if (!list.IsNull) SetWindowLongPtr(list, StyleIndex, GetWindowLongPtr(list, StyleIndex) | AutoArrange);
            _restoreAutoArrange = false;
        }

        if (_savedFlags is not uint flags) return;
        ApplyFlags(flags);
        _savedFlags = null;
    }

    public void ApplyFlags(uint flags) =>
        View()?.SetCurrentFolderFlags(ShellIds.ArrangeMask, flags & ShellIds.ArrangeMask);

    public uint? CurrentFlags()
    {
        var view = View();
        if (view == null || view.GetCurrentFolderFlags(out uint flags) != 0) return null;
        return flags;
    }

    public bool Move(IReadOnlyDictionary<string, PixelPoint> positions)
    {
        if (positions.Count == 0) return true;
        var list = _host.ListView();
        if (list.IsNull) return false;

        var origin = _host.ListOrigin();
        int moved = 0;
        int firstX = 0;
        int firstY = 0;
        foreach (var (key, screen) in positions)
        {
            if (!_indexes.TryGetValue(key, out int index)) return false;
            int x = screen.X - origin.X;
            int y = screen.Y - origin.Y;
            if (moved == 0)
            {
                firstX = x;
                firstY = y;
            }

            // Координаты упакованы в lParam. Указатель Explorer прочитал бы в своём процессе и перезапустил стол.
            // PostMessage не ждёт ответа: SendMessage с потока хука может встать в ожидании Explorer.
            if (!PostMessage(list, ListViewSetPosition, index, Pack(x, y))) return false;
            PostMessage(list, ListViewRedraw, index, index);
            moved++;
        }

        if (moved == 0 || _loggedMove) return true;
        _loggedMove = true;
        Log.Info($"Перенос {moved} значков, первый клиент {firstX},{firstY}, начало списка {origin.X},{origin.Y}");
        return true;
    }

    private const int ListViewSetPosition = 0x100F;
    private const int ListViewRedraw = 0x1015;

    private static nint Pack(int x, int y)
    {
        uint packed = (ushort)(short)x | ((uint)(ushort)(short)y << 16);
        return (nint)packed;
    }

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint hwnd, int message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);

    public void ForgetMetadata(string? path)
    {
        if (path == null) _metadata.Clear();
        else _metadata.Remove(path);
    }

    public void Invalidate()
    {
        _metadata.Clear();
        _indexes.Clear();
        _view = null;
        _bindReported = false;
    }

    private IFolderView2? View()
    {
        if (_view != null) return _view;
        if (_bindReported && DateTime.UtcNow < _bindRetry) return null;
        try
        {
            _view = Bind();
            _bindReported = false;
            return _view;
        }
        catch (Exception exception)
        {
            if (!_bindReported)
                Log.Error("Не удалось открыть вид рабочего стола.", exception);
            _bindReported = true;
            _bindRetry = DateTime.UtcNow.AddSeconds(5);
            _view = null;
            return null;
        }
    }

    private static IFolderView2 Bind()
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application")
            ?? throw new InvalidOperationException("Shell.Application недоступен.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic windows = shell.Windows();
        int hwnd = 0;
        object dispatch = windows.FindWindowSW(Type.Missing, Type.Missing, 8, ref hwnd, 1);
        if (dispatch == null)
            throw new COMException("FindWindowSW", unchecked((int)0x80004005));
        var service = (Corral.Interop.IServiceProvider)dispatch;
        var sid = ShellIds.SidTopLevelBrowser;
        var browserId = typeof(IShellBrowser).GUID;
        int hr = service.QueryService(sid, browserId, out var browserObject);
        if (hr != 0 || browserObject is not IShellBrowser browser)
            throw new COMException("IShellBrowser", hr);
        hr = browser.QueryActiveShellView(out var viewObject);
        if (hr != 0 || viewObject is not IFolderView2 view)
            throw new COMException("IFolderView2", hr);
        return view;
    }
}
