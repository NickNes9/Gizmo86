using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>Stores the optional game-install override beside Gizmo's other portable preferences.</summary>
internal static class GameInstallPreferenceStore
{
    private const string FileName = "game-install.txt";

    private static string FilePath
    {
        get
        {
            string? settingsDirectory = Environment.GetEnvironmentVariable(LastFolderStore.SettingsDirectoryEnvironmentVariable);
            string directory = string.IsNullOrWhiteSpace(settingsDirectory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86")
                : settingsDirectory;
            return Path.Combine(directory, FileName);
        }
    }

    public static string? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            string value = File.ReadAllText(FilePath).Trim();
            return value.Length == 0 ? null : value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static bool Save(string installRoot)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, installRoot);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    public static bool Clear()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
