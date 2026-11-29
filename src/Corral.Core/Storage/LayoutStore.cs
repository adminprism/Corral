using System.Text.Json;
using Corral.Models;

namespace Corral.Storage;

internal sealed class LayoutStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Corral");

    public string LayoutPath => Path.Combine(_directory, "layout.json");
    public string BackupPath => Path.Combine(_directory, "original-icons.json");

    public AppState Load()
    {
        try
        {
            if (!File.Exists(LayoutPath)) return new AppState();
            return Restore(JsonSerializer.Deserialize<AppState>(File.ReadAllText(LayoutPath), Options));
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось прочитать раскладку.", exception);
            return new AppState();
        }
    }

    public void Save(AppState state)
    {
        Directory.CreateDirectory(_directory);
        var copy = JsonSerializer.Deserialize<AppState>(JsonSerializer.Serialize(state, Options), Options) ?? state;
        File.WriteAllText(LayoutPath, JsonSerializer.Serialize(copy, Options));
    }

    public IconBackup? LoadBackup()
    {
        try
        {
            if (!File.Exists(BackupPath)) return null;
            return JsonSerializer.Deserialize<IconBackup>(File.ReadAllText(BackupPath), Options);
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось прочитать снимок значков.", exception);
            return null;
        }
    }

    public void SaveBackup(IconBackup backup)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, Options));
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
                free[pair.Key] = pair.Value;
        }

        state.FreePositions = free;
        FillCorners(state.Fences, state.CornerStyle);
        if (state.Snapshots != null)
        {
            foreach (var snapshot in state.Snapshots)
                FillCorners(snapshot.Fences, state.CornerStyle);
        }
        return state;
    }

    private static void FillCorners(IEnumerable<FenceModel>? fences, FenceCorner corner)
    {
        if (fences == null) return;
        foreach (var fence in fences)
            fence.Corner ??= corner;
    }
}
