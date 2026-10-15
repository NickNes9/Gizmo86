namespace Gizmo86.Core.Catalog;

// Remembers the folder the user last browsed, so the app opens where they left it instead of on an
// empty "No folder selected".
//
// This is a convenience, so every failure here is silent by design: a missing file, an unreadable
// one, a path that no longer exists - all of them mean "open with nothing selected", which is
// exactly where the app started before. A preference that throws on a corrupt file would be worse
// than no preference.
//
// A release launcher can point this preference at its writable Settings folder. Direct app runs
// retain the legacy LocalAppData location, and portable mode reads that legacy value once as a
// fallback so users do not lose their last browsed folder when they adopt the new package.
public static class LastFolderStore
{
    public const string FileName = "last-folder.txt";
    public const string SettingsDirectoryEnvironmentVariable = "GIZMO86_SETTINGS_DIR";

    private static string LegacyFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gizmo86", FileName);

    public static string DefaultFilePath
    {
        get
        {
            string? settingsDirectory = Environment.GetEnvironmentVariable(SettingsDirectoryEnvironmentVariable);
            return string.IsNullOrWhiteSpace(settingsDirectory)
                ? LegacyFilePath
                : Path.Combine(settingsDirectory, FileName);
        }
    }

    public static string? Load(string? filePath = null)
    {
        string path = filePath ?? DefaultFilePath;
        string? saved = TryLoad(path);
        if (saved is not null || filePath is not null ||
            string.Equals(path, LegacyFilePath, StringComparison.OrdinalIgnoreCase))
            return saved;

        // A portable release can adopt the previous per-user preference without moving or
        // deleting it. The next save writes into the release's Settings folder.
        return TryLoad(LegacyFilePath);
    }

    private static string? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            string text = File.ReadAllText(path).Trim();
            return text.Length == 0 ? null : text;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Saves the folder. A path that is not a directory is not saved, so a deleted install cannot
    /// be remembered into a startup failure.
    /// </summary>
    public static void Save(string folder, string? filePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        string path = filePath ?? DefaultFilePath;
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            File.WriteAllText(path, folder);
        }
        catch (IOException)
        {
            // A preference that cannot be written is not worth interrupting the user over.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
