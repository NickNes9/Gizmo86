using Gizmo86.Core.Archives;
using Gizmo86.Core.Indexing;

namespace Gizmo86.Core.Tests;

public class AssetIndexParityTests
{
    private static ArcArchive Archive(params (uint Crc, long Offset, long Size)[] entries) =>
        new("test.arc", 1024, new ArcHeader(512),
            entries.Select(entry => new ArcEntry($"e{entry.Offset}", entry.Offset, entry.Size, entry.Crc, 0)).ToArray());

    private static AssetIndexCategory Category(params (uint Crc, long Offset, long Size)[] entries) =>
        new("Textures", entries.Select(entry => new AssetIndexEntry(entry.Crc, entry.Offset, entry.Size)).ToArray());

    [Fact]
    public void AgreesWithAnArchiveThatMatchesEntryForEntry()
    {
        var result = AssetIndexParity.Compare(Category((1, 4, 10), (2, 20, 30)), Archive((1, 4, 10), (2, 20, 30)));

        Assert.True(result.IsIdentical);
        Assert.Equal(2, result.MatchingEntries);
        Assert.Empty(result.Differences);
    }

    [Fact]
    public void ReportsACrcThatDiffersAtItsPosition()
    {
        var result = AssetIndexParity.Compare(Category((1, 4, 10), (9, 20, 30)), Archive((1, 4, 10), (2, 20, 30)));

        var difference = Assert.Single(result.Differences);
        Assert.Equal(1, difference.Position);
        Assert.Equal(AssetIndexEntryField.StoredCrc, difference.Field);
        Assert.Equal(9u, difference.IndexedValue);
        Assert.Equal(2u, difference.ArchiveValue);
        Assert.False(result.IsIdentical);
    }

    [Fact]
    public void ReportsAnOffsetAndSizeThatDiffer()
    {
        var result = AssetIndexParity.Compare(Category((1, 4, 10), (2, 20, 30)), Archive((1, 4, 10), (2, 21, 30)));

        var difference = Assert.Single(result.Differences);
        Assert.Equal(AssetIndexEntryField.Offset, difference.Field);
        Assert.Equal(20u, difference.IndexedValue);
        Assert.Equal(21u, difference.ArchiveValue);
    }

    [Fact]
    public void ReportsEveryDifferingFieldOfOneEntry()
    {
        var result = AssetIndexParity.Compare(Category((1, 4, 10)), Archive((7, 5, 11)));

        Assert.Equal(3, result.Differences.Count);
        Assert.Equal(
            [AssetIndexEntryField.StoredCrc, AssetIndexEntryField.Offset, AssetIndexEntryField.Size],
            result.Differences.Select(difference => difference.Field));
    }

    [Fact]
    public void IsNotIdenticalWhenTheArchiveHoldsFewerEntriesEvenIfEverySharedOneMatches()
    {
        // A missing tail is a real difference and not something the per-entry comparison can
        // see: the index promises four entries and the archive carries two.
        var result = AssetIndexParity.Compare(Category((1, 4, 10), (2, 20, 30)), Archive((1, 4, 10)));

        Assert.Empty(result.Differences);
        Assert.Equal(1, result.MatchingEntries);
        Assert.Equal(2, result.IndexedEntries);
        Assert.Equal(1, result.ArchiveEntries);
        Assert.False(result.IsIdentical);
    }

    [Fact]
    public void ComparesByPositionRatherThanAcceptingTheSameValuesInAnotherOrder()
    {
        // The index stores no names, so position is the only correspondence there is. An archive
        // holding the same entries in a different order matches nothing by value, and reporting
        // it as identical because every CRC is present somewhere would be the wrong answer: the
        // offsets would then point at the wrong payload.
        var result = AssetIndexParity.Compare(Category((1, 4, 10), (2, 20, 30)), Archive((2, 20, 30), (1, 4, 10)));

        Assert.False(result.IsIdentical);
        // Every field of both positions differs, which is the point: the values are all present
        // in the archive, just at the other position, and nothing lines up.
        Assert.Equal(6, result.Differences.Count);
        Assert.Equal(0, result.MatchingEntries);
    }

    [Fact]
    public void ReportsAnEmptyArchiveAsNotIdenticalToAnIndexThatListsEntries()
    {
        var result = AssetIndexParity.Compare(Category((1, 4, 10)), Archive());

        Assert.False(result.IsIdentical);
        Assert.Equal(0, result.MatchingEntries);
        Assert.Empty(result.Differences);
    }
}
