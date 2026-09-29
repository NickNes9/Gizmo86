using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Catalog;

public static class GameDataCatalog
{
    public static IReadOnlyList<ArchiveDiscovery> Discover(string dataDirectory)
    {
        ArgumentNullException.ThrowIfNull(dataDirectory);
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new ArgumentException("Choose a data directory.", nameof(dataDirectory));
        if (!Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException($"Game data folder not found: {dataDirectory}");

        var result = new List<ArchiveDiscovery>();
        foreach (string path in Directory.EnumerateFiles(dataDirectory)
                     .Where(path => string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            try
            {
                using var file = File.OpenRead(path);
                var archive = new ArcArchiveReader(file).Read(name);
                string category = AssetCategory.ForArchiveFileName(name) ?? Path.GetFileNameWithoutExtension(name);
                result.Add(new ArchiveDiscovery(name, category, Map(archive.Entries, category, name), Note: null));
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                // The exception message names offsets and lengths, never the file, so the
                // skipped archive's own name is prefixed to keep the note identifyable.
                result.Add(new ArchiveDiscovery(name, Category: null, [], $"{name}: {error.Message}"));
            }
        }
        return result;
    }

    private static IReadOnlyList<AssetCatalogEntry> Map(IReadOnlyList<ArcEntry> entries, string category, string archive)
    {
        var mapped = new List<AssetCatalogEntry>(entries.Count);
        foreach (ArcEntry entry in entries)
            mapped.Add(new AssetCatalogEntry(category, archive, entry.Name, entry.Offset, entry.Size, entry.StoredCrc, entry.StoredTimestamp));
        return mapped;
    }
}
