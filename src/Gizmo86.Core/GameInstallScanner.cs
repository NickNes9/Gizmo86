using System.Security.Cryptography;

namespace Gizmo86.Core;

public static class GameInstallScanner
{
    private const string ExecutableName = "PITFALL The Lost Expedition.exe";

    // Resolves the PC game folder or its "Game" subfolder down to the data directory.
    // Does no existence checks; callers (Scan, the export CLI) validate what they need.
    public static string ResolveDataDirectory(string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath))
            throw new ArgumentException("Choose a game folder.", nameof(selectedPath));
        var selected = Path.GetFullPath(selectedPath);
        var gameDirectory = File.Exists(Path.Combine(selected, ExecutableName))
            ? selected
            : Path.Combine(selected, "Game");
        return Path.Combine(gameDirectory, "data");
    }

    public static GameInstallSnapshot Scan(string selectedPath)
    {
        var dataDirectory = ResolveDataDirectory(selectedPath);
        var gameDirectory = Path.GetDirectoryName(dataDirectory)!;
        var executable = Path.Combine(gameDirectory, ExecutableName);
        var index = Path.Combine(dataDirectory, "index.ind");

        if (!File.Exists(executable))
            throw new FileNotFoundException($"Game executable not found: {executable}");
        if (!Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException($"Game data folder not found: {dataDirectory}");
        if (!File.Exists(index))
            throw new FileNotFoundException($"Game index not found: {index}");

        var archives = Directory.EnumerateFiles(dataDirectory)
            .Where(path => string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(path => new ArchiveSnapshot(Path.GetFileName(path), new FileInfo(path).Length, Hash(path)))
            .ToArray();

        return new GameInstallSnapshot(gameDirectory, Hash(executable), Hash(index), archives);
    }

    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
}

