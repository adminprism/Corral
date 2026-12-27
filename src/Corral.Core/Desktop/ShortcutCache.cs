namespace Corral.Desktop;

internal sealed class ShortcutCache
{
    private readonly Dictionary<string, string?> _shortcutTargets = new(StringComparer.OrdinalIgnoreCase);

    public void Invalidate(string? path)
    {
        if (path == null) _shortcutTargets.Clear();
        else _shortcutTargets.Remove(path);
    }

    public bool IsOwnShortcut(DesktopIcon icon)
    {
        var path = Environment.ProcessPath;
        if (string.IsNullOrEmpty(path)) return false;
        if (string.Equals(icon.Key, path, StringComparison.OrdinalIgnoreCase)) return true;
        if (!icon.Key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
        if (!icon.Key.EndsWith("\\Corral.lnk", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(icon.Name, "Corral", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!_shortcutTargets.TryGetValue(icon.Key, out var target))
        {
            target = ShortcutTarget(icon.Key);
            if (target != null)
                _shortcutTargets[icon.Key] = target;
        }

        // Непрочитанный ярлык с именем Corral не отправляем в Programs: иначе он спрячется за краем.
        if (target == null) return true;
        return string.Equals(target, path, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ShortcutTarget(string path)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic shortcut = shell.CreateShortcut(path);
            return shortcut.TargetPath as string;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
