namespace Corral.Models;

internal enum FenceKind
{
    Icons,
    Portal
}

internal enum SortMode
{
    Manual,
    Name,
    Type,
    Date,
    Size
}

public enum FenceCorner
{
    Round = 0,
    Soft = 1,
    Square = 2
}

public static class FenceLimits
{
    public const double MinOpacity = 0.25;
    public const double MaxOpacity = 0.9;
    public const double DefaultOpacity = 0.45;
    public const string DefaultColor = "#3A7BD5";
    public static readonly string[] Palette =
    [
        DefaultColor,
        "#2E8C6E",
        "#C47030",
        "#7856A8",
        "#464E5C",
        "#A84060"
    ];
}

public readonly record struct AreaTheme(string Id, string Color, double Opacity, bool Border, FenceCorner Corner);

public static class AreaThemes
{
    public static IReadOnlyList<AreaTheme> All { get; } =
    [
        new("tide", "#3A7BD5", 0.55, false, FenceCorner.Round),
        new("grove", "#2E8C6E", 0.50, false, FenceCorner.Soft),
        new("amber", "#C47030", 0.55, true, FenceCorner.Soft),
        new("dusk", "#7856A8", 0.50, false, FenceCorner.Round),
        new("slate", "#464E5C", 0.60, false, FenceCorner.Square),
        new("berry", "#A84060", 0.55, true, FenceCorner.Square),
        new("ink", "#243044", 0.65, false, FenceCorner.Square),
        new("lagoon", "#1E6E78", 0.55, false, FenceCorner.Round),
        new("moss", "#3E6A34", 0.50, true, FenceCorner.Soft),
        new("clay", "#8A4638", 0.55, false, FenceCorner.Square),
        new("night", "#2A3D6E", 0.60, true, FenceCorner.Round),
        new("plum", "#6A3A58", 0.50, false, FenceCorner.Soft)
    ];

    public static AreaTheme? Match(string color, double opacity, bool border, FenceCorner corner)
    {
        foreach (var theme in All)
        {
            if (theme.Border != border || theme.Corner != corner) continue;
            if (Math.Abs(theme.Opacity - opacity) > 0.001) continue;
            if (!string.Equals(theme.Color, color, StringComparison.OrdinalIgnoreCase)) continue;
            return theme;
        }

        return null;
    }
}

internal sealed class FenceModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Area";
    public string MonitorDevice { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 360;
    public int Height { get; set; } = 480;
    public string Color { get; set; } = FenceLimits.DefaultColor;
    public double Opacity { get; set; } = FenceLimits.DefaultOpacity;
    public bool ShowBorder { get; set; } = true;
    public FenceCorner? Corner { get; set; }
    public bool KeepVisible { get; set; }
    public string RuleId { get; set; } = "";
    public bool RolledUp { get; set; }
    public int Scroll { get; set; }
    public int ScrollVisible { get; set; }
    public int ScrollTotal { get; set; }
    public SortMode Sort { get; set; } = SortMode.Manual;
    public FenceKind Kind { get; set; } = FenceKind.Icons;
    public string? PortalPath { get; set; }
    public List<string> Icons { get; set; } = [];
    public string GroupId { get; set; } = "";
    public int TabOrder { get; set; }
    public bool TabActive { get; set; }
}

internal sealed record IconRule
{
    public bool Enabled { get; init; } = true;
    public string Include { get; init; } = "";
    public string Exclude { get; init; } = "";
    public string TargetId { get; init; } = "";
}

internal sealed class SavedLayout
{
    public string Name { get; set; } = "";
    public List<FenceModel> Fences { get; set; } = [];
    public List<IconRule>? Rules { get; set; }
}

internal sealed class IconPoint
{
    public int X { get; set; }
    public int Y { get; set; }
}

internal sealed class AppState
{
    public List<FenceModel> Fences { get; set; } = [];
    public Dictionary<string, IconPoint> FreePositions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SavedLayout> Snapshots { get; set; } = [];
    public bool LaunchAtStartup { get; set; }
    public double DefaultOpacity { get; set; } = FenceLimits.DefaultOpacity;
    public string DefaultColor { get; set; } = FenceLimits.DefaultColor;
    public bool ShowBorder { get; set; } = true;
    public FenceCorner CornerStyle { get; set; } = FenceCorner.Round;
    public bool AutoRollup { get; set; }
    public bool FadeWhenIdle { get; set; }
    public bool DarkInterface { get; set; }
    public bool QuickHidden { get; set; }
    public bool RulesSeeded { get; set; }
    // null сохраняет прежние правила для старых раскладок. Пустой список отключает сортировку.
    public List<IconRule>? Rules { get; set; }
    public string Language { get; set; } = "en";
}

internal sealed class IconBackup
{
    public uint FolderFlags { get; set; }
    public List<BackupIcon> Icons { get; set; } = [];
}

internal sealed class BackupIcon
{
    public string Key { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
}
