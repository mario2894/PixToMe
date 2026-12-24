using System.Text.Json;

namespace PixToMe;

/// <summary>User settings, stored in %AppData%\PixToMe\settings.json.</summary>
internal sealed class AppSettings
{
    private const Keys DefaultModifiers = Keys.Control | Keys.Alt | Keys.Shift;
    private const Keys DefaultKey = Keys.O;

    public Keys HotkeyModifiers { get; set; } = DefaultModifiers;
    public Keys HotkeyKey { get; set; } = DefaultKey;

    /// <summary>OCR language tag such as "en-US" or "hr-HR". Null means the Windows default.</summary>
    public string? OcrLanguage { get; set; }

    public bool CopyToClipboard { get; set; } = true;

    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string Folder => Path.Combine(AppData, "PixToMe");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static string LegacyFilePath => Path.Combine(AppData, "PixRead", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            // First start after the rename: bring the old PixRead settings along.
            if (!File.Exists(FilePath) && File.Exists(LegacyFilePath))
            {
                Directory.CreateDirectory(Folder);
                File.Copy(LegacyFilePath, FilePath);
            }

            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (loaded != null)
                {
                    loaded.Sanitize();
                    return loaded;
                }
            }
        }
        catch
        {
            // A damaged settings file should never stop the app from starting.
        }
        return new AppSettings();
    }

    /// <summary>Replaces values a hand-edited or damaged file could contain with safe ones.</summary>
    private void Sanitize()
    {
        HotkeyModifiers &= Keys.Control | Keys.Alt | Keys.Shift;
        Keys key = HotkeyKey & Keys.KeyCode;
        bool validKey = key != Keys.None && !HotkeyText.IsModifierKey(key)
            && (HotkeyModifiers != Keys.None || HotkeyText.WorksAlone(key));
        if (!validKey)
        {
            HotkeyModifiers = DefaultModifiers;
            key = DefaultKey;
        }
        HotkeyKey = key;

        if (OcrLanguage != null && (OcrLanguage.Length > 35 || !Windows.Globalization.Language.IsWellFormed(OcrLanguage)))
            OcrLanguage = null;
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        // Write to a temporary file first so a crash or full disk can't leave a half-written file.
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, FilePath, overwrite: true);
    }
}
