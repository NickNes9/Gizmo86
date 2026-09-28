using System.Buffers.Binary;
using Gizmo86.Core.Indexing;

namespace Gizmo86.Core.Tests;

public class AssetIndexReaderTests
{
    private static AssetIndex Read(byte[] bytes) =>
        new AssetIndexReader(new MemoryStream(bytes)).Read("memory");

    [Fact]
    public void ReadsEveryCategoryWithItsEntries()
    {
        byte[] bytes = IndexBytes.Build(
            ("Fonts", [(0x5BD8A6CC, 4, 10_000), (0x87764092, 10_004, 8_563)]),
            ("Textures", [(0x004371B2, 4, 17_446)]));

        var index = Read(bytes);

        Assert.Equal("memory", index.SourceName);
        Assert.Equal(bytes.Length, index.Length);
        Assert.Equal(["Fonts", "Textures"], index.Categories.Select(category => category.Name));

        var fonts = index.Categories[0];
        Assert.Equal(2, fonts.Entries.Count);
        Assert.Equal(0x5BD8A6CCu, fonts.Entries[0].StoredCrc);
        Assert.Equal(4, fonts.Entries[0].Offset);
        Assert.Equal(10_000, fonts.Entries[0].Size);
        Assert.Equal(0x87764092u, fonts.Entries[1].StoredCrc);
        Assert.Equal(10_004, fonts.Entries[1].Offset);
        Assert.Equal(8_563, fonts.Entries[1].Size);

        var textures = Assert.Single(index.Categories[1].Entries);
        Assert.Equal(0x004371B2u, textures.StoredCrc);
    }

    [Fact]
    public void KeepsEntriesInArchiveOrderRatherThanSortingThem()
    {
        // The values here descend, which is what an unsorted archive's CRCs look like. Sorting
        // would break the only correspondence the format has: entry N of a category is entry N
        // of the archive that category names, and the index stores no names to match on.
        byte[] bytes = IndexBytes.Build(("Textures", [(0x00E070EF, 100, 5), (0x004371B2, 200, 6), (0x00A6D26C, 300, 7)]));

        var entries = Assert.Single(Read(bytes).Categories).Entries;

        Assert.Equal([0x00E070EFu, 0x004371B2u, 0x00A6D26Cu], entries.Select(entry => entry.StoredCrc));
        Assert.Equal([100L, 200L, 300L], entries.Select(entry => entry.Offset));
        Assert.Equal([5L, 6L, 7L], entries.Select(entry => entry.Size));
    }

    [Fact]
    public void AZeroByteFileIsAnEmptyIndexRatherThanAnError()
    {
        var index = Read([]);

        Assert.Empty(index.Categories);
        Assert.Equal(0, index.Length);
    }

    [Fact]
    public void AnIndexThatListsNoCategoriesIsLegalAndEmpty()
    {
        var index = Read(IndexBytes.Build());

        Assert.Empty(index.Categories);
        Assert.Equal(IndexBytes.MinimumLength, index.Length);
    }

    [Fact]
    public void SectionsTileTheFileWithNoGapAndNoOverlap()
    {
        // The game writes each category's name block and section back to back, so one section's
        // end is the next name's offset and the last section's end is the declared length. That
        // makes the file self-checking, and a parser that has to trust the pair table alone
        // cannot tell a reordered category from a corrupt one.
        byte[] bytes = IndexBytes.Build(
            ("Levels", [(1, 4, 10)]),
            ("QuickDatas", [(2, 4, 20), (3, 24, 30)]),
            ("Fonts", [(4, 4, 40)]));

        (long NameOffset, long SectionOffset)[] offsets = IndexBytes.Offsets(bytes);
        var index = Read(bytes);

        Assert.Equal(3, offsets.Length);
        for (int position = 1; position < offsets.Length; position++)
            Assert.Equal(offsets[position].NameOffset, offsets[position - 1].SectionOffset + SectionLength(index.Categories[position - 1]));

        Assert.Equal(bytes.Length, offsets[^1].SectionOffset + SectionLength(index.Categories[^1]));
        Assert.Equal(bytes.Length, IndexBytes.DeclaredLength(bytes));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    public void RejectsAFileTooShortToHoldAHeader(int length)
    {
        var error = Assert.Throws<AssetIndexFormatException>(() => Read(new byte[length]));

        Assert.Equal(0, error.Offset);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void RejectsAPairTableDwordCountThatIsNotAPairCount(uint pairTableDwords)
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(WithFirstDword(bytes, pairTableDwords)));

        Assert.Equal(0, error.Offset);
        Assert.Contains("pair table", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0x1000u)]
    [InlineData(uint.MaxValue - 1u)]
    public void RejectsAPairTableThatDoesNotFitInsideTheFile(uint pairTableDwords)
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(WithFirstDword(bytes, pairTableDwords)));

        Assert.Equal(0, error.Offset);
        Assert.Contains("pair table", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsADeclaredLengthThatDisagreesWithTheFile()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(IndexBytes.WithDeclaredLength(bytes, (uint)bytes.Length + 1)));

        Assert.Contains($"declares a total length of {bytes.Length + 1}", error.Message, StringComparison.Ordinal);
        Assert.Contains($"the file is {bytes.Length} bytes long", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsANameOffsetThatPointsInsideTheHeader()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        SetPair(bytes, 0, nameOffset: 0, sectionOffset: IndexBytes.Offsets(bytes)[0].SectionOffset);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("name offset", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsANameOffsetBeyondTheEndOfTheFile()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        SetPair(bytes, 0, nameOffset: bytes.Length, sectionOffset: IndexBytes.Offsets(bytes)[0].SectionOffset);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("name offset", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsASectionOffsetThatOverlapsItsOwnNameBlock()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        (long NameOffset, long SectionOffset)[] offsets = IndexBytes.Offsets(bytes);
        SetPair(bytes, 0, offsets[0].NameOffset, offsets[0].NameOffset + 2);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("section offset", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsASectionOffsetThatLeavesNoRoomForTheCount()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        SetPair(bytes, 0, IndexBytes.Offsets(bytes)[0].NameOffset, bytes.Length);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsANameThatRunsToTheEndOfTheFileWithoutATerminator()
    {
        // Filled from the name offset to the end, so the scan has no NUL and no section either.
        // The name is read before the section, so the missing terminator is what is reported
        // rather than the count in the overwritten section behind it.
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        Array.Fill(bytes, (byte)'A', (int)IndexBytes.Offsets(bytes)[0].NameOffset, bytes.Length - (int)IndexBytes.Offsets(bytes)[0].NameOffset);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("end of the file", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsANameThatIsNotNulTerminatedWithinTheCap()
    {
        string runaway = new('A', AssetIndexReader.MaximumNameLength + 8);
        byte[] bytes = IndexBytes.Build((runaway, [(1, 4, 10)]));

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains($"within {AssetIndexReader.MaximumNameLength}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsANonAsciiByteInACategoryName()
    {
        // Encoding.ASCII maps a byte above 0x7F to '?', so a name check that runs after decoding
        // cannot see it and a mangled name reaches a caller as if it were a real one.
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        bytes[IndexBytes.Offsets(bytes)[0].NameOffset + 1] = 0xE9;

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("non-ASCII", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAControlByteInACategoryName()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        bytes[IndexBytes.Offsets(bytes)[0].NameOffset + 1] = 0x1B;

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("non-printable", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEmptyCategoryName()
    {
        byte[] bytes = IndexBytes.Build(("", [(1, 4, 10)]));

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("empty name", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsARepeatedCategoryName()
    {
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]), ("Fonts", [(2, 4, 20)]));

        var error = Assert.Throws<AssetIndexDuplicateCategoryException>(() => Read(bytes));

        Assert.Equal("Fonts", error.DuplicateName);
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(0x10000u)]
    [InlineData(0x40000000u)]
    [InlineData(uint.MaxValue)]
    public void RejectsACountWhoseSectionWouldNotFitInsideTheFile(uint count)
    {
        // 0x40000000 entries need 0x40000000 * 12 bytes of section, so a count that fits in an
        // int and is nowhere near the file's length still has to be refused rather than trusted.
        byte[] bytes = IndexBytes.Build(("Fonts", [(1, 4, 10)]));
        (long NameOffset, long SectionOffset)[] offsets = IndexBytes.Offsets(bytes);
        IndexBytes.SetUInt32(bytes, offsets[0].SectionOffset, count);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Contains("count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsACountThatWrapsTheSectionEndInUIntArithmetic()
    {
        // Each entry costs 4 bytes of CRC plus 8 bytes of offset and size, so the section end is
        // reached through count * 12. Done in uint that sum wraps for a count past 357913941 and
        // lands the check on an offset inside the file, which is why it is done in long.
        const uint WrappingCount = 0x10000001;
        byte[] bytes = IndexBytes.Build(("Textures", [(1, 4, 10)]));
        (long NameOffset, long SectionOffset)[] offsets = IndexBytes.Offsets(bytes);
        IndexBytes.SetUInt32(bytes, offsets[0].SectionOffset, WrappingCount);

        var error = Assert.Throws<AssetIndexFormatException>(() => Read(bytes));

        Assert.Equal(offsets[0].SectionOffset, error.Offset);
    }

    [Fact]
    public void ReadsSectionsWhereverThePairTablePointsRatherThanWhereTheyWouldFall()
    {
        // The pair table stores both offsets, so a reader that walked from one section to the
        // next would report the right answers for the game's own file - whose sections happen
        // to tile it - and the wrong ones for a file that stores them anywhere else. Swapping
        // the two section offsets keeps every byte of both sections intact and moves only which
        // category they belong to, so the categories must swap their contents. The fixture puts
        // every section after every name so that the swap leaves each section still clear of its
        // own name block, which the reader checks.
        byte[] bytes = IndexBytes.BuildNamesFirst(("Levels", [(1, 4, 10)]), ("Fonts", [(2, 4, 20)]));
        (long NameOffset, long SectionOffset)[] offsets = IndexBytes.Offsets(bytes);
        SetPair(bytes, 0, offsets[0].NameOffset, offsets[1].SectionOffset);
        SetPair(bytes, 1, offsets[1].NameOffset, offsets[0].SectionOffset);

        var categories = Read(bytes).Categories;

        Assert.Equal(["Levels", "Fonts"], categories.Select(category => category.Name));
        Assert.Equal(2u, Assert.Single(categories[0].Entries).StoredCrc);
        Assert.Equal(1u, Assert.Single(categories[1].Entries).StoredCrc);
    }

    private static long SectionLength(AssetIndexCategory category) => 4 + (12 * category.Entries.Count);

    private static byte[] WithFirstDword(byte[] bytes, uint value)
    {
        byte[] result = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(result, value);
        return result;
    }

    private static void SetPair(byte[] bytes, int pair, long? nameOffset = null, long? sectionOffset = null)
    {
        int offset = IndexBytes.PairTableOffset + (pair * 8);
        if (nameOffset.HasValue)
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), (uint)nameOffset.Value);
        if (sectionOffset.HasValue)
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 4), (uint)sectionOffset.Value);
    }
}
