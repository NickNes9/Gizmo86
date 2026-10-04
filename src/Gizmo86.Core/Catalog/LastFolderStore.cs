namespace Gizmo86.Core.Catalog;

// Remembers the folder the user last browsed, so the app opens where they left it instead of on an
// empty "No folder selected".
//
// This is a convenience, so every failure here is silent by design: a missing file, an unreadable
// one, a path that no longer exists - all of them mean "open with nothing selected", which is
// exactly where the app started before. A preference that throws on a corrupt file would be worse
// than no preference.
//
// The path is stored under the user's local application data, not beside the executable. The
// published payload is a folder that gets republished in place, so a file written next to it would
// be deleted by the next publish.
public static class LastFolderStore
{
    public const string FileName = "last-folder.txt";

    public static string DefaultFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Gizmo86", FileName);

    public static string? Load(string? filePath = null)
    {
        string path = filePath ?? DefaultFilePath;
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