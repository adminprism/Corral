using System.IO.Enumeration;
using Corral.Desktop;
using Corral.Models;

namespace Corral.Fences;

internal sealed class IconRules
{
    private sealed record Entry(string[] Include, string[] Exclude, FenceModel? Target);
    private readonly List<Entry> _entries = [];

    public IconRules(IEnumerable<IconRule> rules, IReadOnlyList<FenceModel> fences)
    {
        foreach (var rule in rules)
        {
            if (!rule.Enabled) continue;
            var target = fences.FirstOrDefault(f => f.Kind == FenceKind.Icons && f.Id == rule.TargetId);
            _entries.Add(new Entry(Patterns(rule.Include), Patterns(rule.Exclude), target));
        }
    }

    public static List<IconRule> Defaults(IReadOnlyList<FenceModel> fences)
    {
        IconRule Rule(string id, string include) => new()
        {
            TargetId = fences.FirstOrDefault(f => f.Kind == FenceKind.Icons &&
                string.Equals(f.RuleId, id, StringComparison.OrdinalIgnoreCase))?.Id ?? "",
            Include = include
        };
        return
        [
            Rule("programs", "*.lnk; *.url"),
            Rule("pictures", "*.png; *.jpg; *.jpeg; *.gif; *.bmp; *.webp; *.ico; *.tif; *.tiff"),
            Rule("incoming", "*")
        ];
    }

    public static List<IconRule>? Repair(List<IconRule>? rules, IReadOnlyList<FenceModel> fences)
    {
        if (rules == null) return null;
        var ids = fences.Where(f => f.Kind == FenceKind.Icons).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        return rules.Where(rule => rule != null && IsValid(rule.Include) &&
                (string.IsNullOrWhiteSpace(rule.Exclude) || IsValid(rule.Exclude)))
            .Select(rule => rule with
            {
                Include = rule.Include.Trim(),
                Exclude = rule.Exclude?.Trim() ?? "",
                TargetId = ids.Contains(rule.TargetId) ? rule.TargetId : ""
            }).ToList();
    }

    private static string[] Patterns(string? value) =>
        (value ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool IsValid(string? value) => Patterns(value) is { Length: > 0 } patterns &&
        patterns.All(pattern => pattern.IndexOfAny(['/', '\\', ':', '"', '<', '>', '|']) < 0);

    public FenceModel? Match(DesktopIcon icon)
    {
        string name = Path.GetFileName(string.IsNullOrWhiteSpace(icon.FilePath) ? icon.Key : icon.FilePath);
        if (string.IsNullOrEmpty(name)) name = icon.Name;
        foreach (var entry in _entries)
        {
            if (!Matches(entry.Include, name) || Matches(entry.Exclude, name)) continue;
            // Пустая цель останавливает поиск, в том числе при удалении области.
            return entry.Target;
        }
        return null;
    }

    private static bool Matches(string[] patterns, string name)
    {
        foreach (var pattern in patterns)
            if (FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true)) return true;
        return false;
    }
}
