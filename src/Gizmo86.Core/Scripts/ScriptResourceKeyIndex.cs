using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Scripts;

/// <summary>
/// Read-only index of exact ARC entry StoredCrc values for cross-referencing resource keys in
/// compiled scripts. Matches do not establish the resource's VM type or its meaning at a call site.
/// </summary>
public sealed class ScriptResourceKeyIndex
{
    private readonly IReadOnlyDictionary<uint, string[]> _matches;

    private ScriptResourceKeyIndex(
        IReadOnlyDictionary<uint, string[]> matches,
        int readableArchiveCount,
        IReadOnlyList<string> unreadableArchives)
    {
        _matches = matches;
        ReadableArchiveCount = readableArchiveCount;
        UnreadableArchives = unreadableArchives;
    }

    public int ReadableArchiveCount { get; }

    public IReadOnlyList<string> UnreadableArchives { get; }

    public IReadOnlyList<string> FindMatches(uint resourceKey) =>
        _matches.TryGetValue(resourceKey, out string[]? names) ? names : Array.Empty<string>();

    public static ScriptResourceKeyIndex ReadFromDirectory(
        string dataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        string directory = Path.GetFullPath(dataDirectory);
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"Game data directory was not found: {directory}");

        var namesByCrc = new Dictionary<uint, SortedSet<string>>();
        var unreadableArchives = new List<string>();
        int readableArchiveCount = 0;

        foreach (string path in Directory.EnumerateFiles(directory, "*.arc")
                     .OrderBy(item => Path.GetFileName(item), StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string archiveName = Path.GetFileName(path);
            try
            {
                using FileStream stream = File.OpenRead(path);
                ArcArchive archive = new ArcArchiveReader(stream).Read(archiveName);
                foreach (ArcEntry entry in archive.Entries)
                {
                    if (!namesByCrc.TryGetValue(entry.StoredCrc, out SortedSet<string>? names))
                    {
                        names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                        namesByCrc.Add(entry.StoredCrc, names);
                    }

                    names.Add($"{archiveName}: {entry.Name}");
                }

                readableArchiveCount++;
            }
            catch (Exception error) when (error is ArcFormatException or IOException or
                                          UnauthorizedAccessException or ArgumentException or InvalidDataException)
            {
                unreadableArchives.Add(archiveName);
            }
        }

        var matches = namesByCrc.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray());
        return new ScriptResourceKeyIndex(matches, readableArchiveCount, unreadableArchives);
    }
}