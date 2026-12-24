namespace Gizmo86.Core.Mods;

public sealed record CrocModCatalogEntry(
    string SourcePath,
    string Identity,
    CrocModManifest? Manifest,
    long SizeBytes,
    string? Error)
{
    public bool IsValid => Manifest is not null && Error is null;
}

/// <summary>Reads immediate .croc files and unpacked manifest folders without extracting or executing them.</summary>
public static class CrocModCatalog
{
    public static IReadOnlyList<CrocModCatalogEntry> Scan(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Directory.Exists(directory)) return [];

        var entries = new List<CrocModCatalogEntry>();
        foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
                     .Where(path => string.Equals(Path.GetExtension(path), CrocModPackage.Extension,
                         StringComparison.OrdinalIgnoreCase))
                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            entries.Add(ReadEntry(path));

        foreach (string path in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly)
                     .Where(path => File.Exists(Path.Combine(path, CrocModPackage.ManifestName)))
                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            entries.Add(ReadEntry(path));

        foreach (var duplicateGroup in entries
                     .Where(entry => entry.Manifest is not null && entry.Error is null)
                     .GroupBy(entry => entry.Manifest!.Id, StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            string paths = string.Join(", ", duplicateGroup.Select(entry => Path.GetFileName(entry.SourcePath)));
            string error = $"Duplicate mod ID '{duplicateGroup.Key}' is used by: {paths}. Keep one package with this ID in the selected folder.";
            foreach (CrocModCatalogEntry entry in duplicateGroup)
            {
                int index = entries.IndexOf(entry);
                if (index >= 0) entries[index] = entry with { Error = error };
            }
        }

        return entries;
    }

    static CrocModCatalogEntry ReadEntry(string path)
    {
        try
        {
            CrocModManifest manifest = CrocModPackage.ReadManifest(path);
            long size = Directory.Exists(path) ? 0 : new FileInfo(path).Length;
            return new CrocModCatalogEntry(path, manifest.Id, manifest, size, null);
        }
        catch (Exception error) when (error is CrocModPackageException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            string identity = Path.GetFullPath(path);
            long size = File.Exists(path) ? SafeFileLength(path) : 0;
            return new CrocModCatalogEntry(path, identity, null, size, error.Message);
        }
    }

    static long SafeFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }
}
