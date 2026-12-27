using Corral.Desktop;
using Corral.Models;

namespace Corral.Fences;

// Кэш одной области. Фактические позиции значков сверяются заново при каждом снимке.
internal sealed class AreaPlan
{
    private SortMode _sort;
    private List<DesktopIcon> _source = [];
    private IconGrid.Grid? _grid;
    public List<DesktopIcon> Ordered { get; private set; } = [];
    public PixelPoint?[] Cells { get; private set; } = [];

    public bool ContainsPath(string path) => _source.Any(icon =>
        string.Equals(icon.FilePath, path, StringComparison.OrdinalIgnoreCase));

    public void Update(FenceModel fence, Dictionary<string, DesktopIcon> current)
    {
        if (_sort == fence.Sort && Matches(fence.Icons, current)) return;
        _source = fence.Icons.Where(current.ContainsKey).Select(key => current[key]).ToList();
        _sort = fence.Sort;
        Ordered = _sort switch
        {
            SortMode.Name => _source.OrderBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            SortMode.Type => _source.OrderBy(Extension).ThenBy(icon => icon.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            SortMode.Date => _source.OrderByDescending(WriteTime).ToList(),
            SortMode.Size => _source.OrderByDescending(Length).ToList(),
            _ => _source
        };
    }

    private bool Matches(List<string> keys, Dictionary<string, DesktopIcon> current)
    {
        if (_source.Count != keys.Count) return false;
        for (int i = 0; i < keys.Count; i++)
        {
            var old = _source[i];
            if (!current.TryGetValue(keys[i], out var icon) || old.Key != icon.Key ||
                old.Name != icon.Name || old.FilePath != icon.FilePath) return false;
        }
        return true;
    }

    public void Arrange(IconGrid.Grid grid)
    {
        if (grid == _grid && Cells.Length == Ordered.Count) return;
        _grid = grid;
        if (Cells.Length != Ordered.Count) Cells = new PixelPoint?[Ordered.Count];
        for (int i = 0; i < Cells.Length; i++)
            Cells[i] = IconGrid.TryCell(grid, i, out var cell) ? cell : null;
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
}
