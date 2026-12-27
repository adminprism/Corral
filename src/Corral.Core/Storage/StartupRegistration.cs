using Microsoft.Win32;

namespace Corral.Storage;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Apply(bool enabled)
    {
        try
        {
            using var key = enabled ? Registry.CurrentUser.CreateSubKey(RunKey) : Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return !enabled;
            if (enabled)
            {
                if (Environment.ProcessPath is not { Length: > 0 } path) return false;
                key.SetValue("Corral", $"\"{path}\"");
            }
            else
                key.DeleteValue("Corral", throwOnMissingValue: false);
            return true;
        }
        catch (Exception exception)
        {
            Log.Error("Не удалось изменить автозапуск.", exception);
            return false;
        }
    }
}
