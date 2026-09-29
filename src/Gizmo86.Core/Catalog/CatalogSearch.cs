namespace Gizmo86.Core.Catalog;

public static class CatalogSearch
{
    public const int DefaultLimit = 500;

    public static IReadOnlyList<AssetCatalogEntry> Search(
        IReadOnlyList<ArchiveDiscovery> catalog,
        string? text = null,
        string? category = null,
        int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (limit < 0)
            throw new ArgumentOutOfRangeException(nameof(limit), $"The limit cannot be negative (got {limit}).");

        var hits = new List<AssetCatalogEntry>();
        foreach (ArchiveDiscovery discovery in catalog)
        {
            if (discovery.Category is null || discovery.Entries.Count == 0)
                continue;
            if (category is not null &&
                !string.Equals(discovery.Category, category, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(discovery.Archive, category, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(Path.GetFileNameWithoutExtension(discovery.Archive), category, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (AssetCatalogEntry entry in discovery.Entries)
            {
                if (text is null || entry.EntryName.Contains(text, StringComparison.OrdinalIgnoreCase))
                    hits.Add(entry);
            }
        }
        return hits.Count <= limit ? hits : hits.Take(limit).ToArray();
    }
}
