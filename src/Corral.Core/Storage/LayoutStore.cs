using System.Text.Json;
using Corral.Fences;
using Corral.Models;

namespace Corral.Storage;

internal sealed class LayoutStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _directory;

    public LayoutStore(string? directory = null) =>
        _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Corral");

    public string LayoutPath => Path.Combine(_directory, "layout.json");
    public string BackupPath => Path.Combine(_directory, "original-icons.json");

    public AppState Load()
    {
        try
        {
            var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(LayoutPath), Options);
            return Restore(state ?? throw new JsonException("Пустая раскладка."));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new AppState();
        }
        catch (JsonException exception)
        {
            // Сохраняем исходный файл до первого автосохранения новой раскладки.
            var path = $"{LayoutPath}.{Guid.NewGuid():N}.invalid";
            File.Copy(LayoutPath, path);
            Log.Error($"Повреждённая раскладка сохранена в {path}.", exception);
            return new AppState();
        }
    }

    public void Save(AppState state) => Write(LayoutPath, state, overwrite: true);

    public IconBackup? LoadBackup()
    {
        try
        {
            if (!File.Exists(BackupPath)) return null;
            var backup = JsonSerializer.Deserialize<IconBackup>(File.ReadAllText(BackupPath), Options);
            if (backup?.Icons == null) return null;
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            backup.Icons.RemoveAll(icon => icon == null || string.IsNullOrWhiteSpace(icon.Key) || !keys.Add(icon.Key));
            return backup;
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось прочитать снимок значков.", exception);
            return null;
        }
    }

    public void SaveBackup(IconBackup backup) => Write(BackupPath, backup, overwrite: false);

    private void Write<T>(string path, T data, bool overwrite)
    {
        Directory.CreateDirectory(_directory);
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
            File.Move(temp, path, overwrite);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    public static AppState Clone(AppState state) =>
        Restore(JsonSerializer.Deserialize<AppState>(JsonSerializer.Serialize(state, Options), Options));

    // JSON создаёт словарь заново и отбрасывает сравнение без учёта регистра.
    private static AppState Restore(AppState? state)
    {
        state ??= new AppState();
        var free = new Dictionary<string, IconPoint>(StringComparer.OrdinalIgnoreCase);
        if (state.FreePositions != null)
        {
            foreach (var pair in state.FreePositions)
                if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value != null)
                    free[pair.Key] = pair.Value;
        }

        state.FreePositions = free;
        state.DefaultColor = FencePainter.Format(FencePainter.Parse(state.DefaultColor));
        state.DefaultOpacity = Math.Clamp(state.DefaultOpacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
        if (!Enum.IsDefined(state.CornerStyle)) state.CornerStyle = FenceCorner.Round;
        RepairFences(state.Fences ??= [], state.CornerStyle);
        state.Rules = IconRules.Repair(state.Rules, state.Fences);
        state.Snapshots ??= [];
        state.Snapshots.RemoveAll(snapshot => snapshot == null || string.IsNullOrWhiteSpace(snapshot.Name));
        foreach (var snapshot in state.Snapshots)
        {
            RepairFences(snapshot.Fences ??= [], state.CornerStyle);
            snapshot.Rules = IconRules.Repair(snapshot.Rules, snapshot.Fences);
        }
        return state;
    }

    private static void RepairFences(List<FenceModel> fences, FenceCorner corner)
    {
        fences.RemoveAll(fence => fence == null);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var icons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fence in fences)
        {
            if (string.IsNullOrWhiteSpace(fence.Id) || !ids.Add(fence.Id))
            {
                fence.Id = Guid.NewGuid().ToString("N");
                ids.Add(fence.Id);
            }

            fence.Title ??= "Area";
            fence.MonitorDevice ??= "";
            fence.Width = Math.Max(1, fence.Width);
            fence.Height = Math.Max(1, fence.Height);
            fence.Color = FencePainter.Format(FencePainter.Parse(fence.Color));
            if (fence.Corner is not { } style || !Enum.IsDefined(style)) fence.Corner = corner;
            if (!Enum.IsDefined(fence.Kind)) fence.Kind = FenceKind.Icons;
            if (!Enum.IsDefined(fence.Sort)) fence.Sort = SortMode.Manual;
            fence.Icons ??= [];
            if (fence.Kind == FenceKind.Portal)
            {
                fence.Opacity = 1;
                fence.Icons.Clear();
            }
            else
            {
                fence.Opacity = Math.Clamp(fence.Opacity, FenceLimits.MinOpacity, FenceLimits.MaxOpacity);
                fence.Icons.RemoveAll(key => string.IsNullOrWhiteSpace(key) || !icons.Add(key));
            }
        }

        TabGroups.Repair(fences);
    }
}
