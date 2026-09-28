using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Indexing;

public enum AssetIndexEntryField
{
    StoredCrc,
    Offset,
    Size,
}

public sealed record AssetIndexEntryDifference(
    int Position,
    AssetIndexEntryField Field,
    uint IndexedValue,
    uint ArchiveValue);

public sealed record AssetIndexParityResult(
    string Category,
    int IndexedEntries,
    int ArchiveEntries,
    int MatchingEntries,
    IReadOnlyList<AssetIndexEntryDifference> Differences)
{
    // Count is part of the claim and not just a detail of the comparison: an archive that is
    // missing a tail entry agrees on every position both sides have, so IsIdentical has to ask
    // about the counts separately or a truncated archive reads as a clean match.
    public bool IsIdentical => Differences.Count == 0 && IndexedEntries == ArchiveEntries;
}

public static class AssetIndexParity
{
    // Compares one category of the index against the archive that category names, entry by
    // entry and strictly by position. Positional rather than by value is forced by the format:
    // the index stores no names, so the only correspondence it can express is that entry N of a
    // category is entry N of the archive. Matching on values instead would call a reordered
    // archive identical, and its offsets would then point at the wrong payloads.
    public static AssetIndexParityResult Compare(AssetIndexCategory category, ArcArchive archive)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(archive);

        int shared = Math.Min(category.Entries.Count, archive.Entries.Count);
        var differences = new List<AssetIndexEntryDifference>();
        int matching = 0;

        for (int position = 0; position < shared; position++)
        {
            AssetIndexEntry indexed = category.Entries[position];
            ArcEntry stored = archive.Entries[position];
            int before = differences.Count;

            if (indexed.StoredCrc != stored.StoredCrc)
                differences.Add(new AssetIndexEntryDifference(position, AssetIndexEntryField.StoredCrc, indexed.StoredCrc, stored.StoredCrc));

            if (indexed.Offset != stored.Offset)
                differences.Add(new AssetIndexEntryDifference(position, AssetIndexEntryField.Offset, (uint)indexed.Offset, (uint)stored.Offset));

            if (indexed.Size != stored.Size)
                differences.Add(new AssetIndexEntryDifference(position, AssetIndexEntryField.Size, (uint)indexed.Size, (uint)stored.Size));

            if (differences.Count == before)
                matching++;
        }

        return new AssetIndexParityResult(
            category.Name,
            category.Entries.Count,
            archive.Entries.Count,
            matching,
            differences);
    }
}
