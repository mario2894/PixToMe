using Microsoft.Win32;

namespace PixToMe;

/// <summary>The "Start PixToMe when Windows starts" entry under HKCU\...\Run.</summary>
internal static class Startup
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "PixToMe";
    private const string LegacyRunValueName = "PixRead";   // the app's old name

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(RunValueName) != null;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        key.DeleteValue(LegacyRunValueName, throwOnMissingValue: false);
        if (enabled && Environment.ProcessPath != null)
            key.SetValue(RunValueName, Quote(Environment.ProcessPath));
        else if (!enabled)
            key.DeleteValue(RunValueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Keeps the startup entry working after a rename or a move: replaces the old PixRead entry,
    /// and points an entry whose exe no longer exists at this exe.
    /// </summary>
    public static void Migrate()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key == null || Environment.ProcessPath == null) return;

            bool hadLegacy = key.GetValue(LegacyRunValueName) != null;
            string? current = key.GetValue(RunValueName) as string;
            bool stale = current != null && !File.Exists(Unquote(current));

            if (hadLegacy || stale)
            {
                key.DeleteValue(LegacyRunValueName, throwOnMissingValue: false);
                key.SetValue(RunValueName, Quote(Environment.ProcessPath));
            }
        }
        catch
        {
            // Startup registration is a convenience; never block the app over it.
        }
    }

    private static string Quote(string path) => $"\"{path}\"";

    private static string Unquote(string value)
    {
        value = value.Trim();
        if (value.StartsWith('"'))
        {
            int end = value.IndexOf('"', 1);
            return end > 0 ? value[1..end] : value.Trim('"');
        }
        return value;
    }
}
