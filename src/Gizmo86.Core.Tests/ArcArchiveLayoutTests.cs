using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveLayoutTests
{
    private static ArcWriteEntry Entry(string name, long size) => new(name, size, 0, 0);

    [Fact]
    public void ABlockSizeOfOnePacksPayloadsFromOffsetFour()
    {
        // Eleven of the fifteen real containers: animatio, characte, levels, models,
        // particle, scripts, shaders, textures, binaries, fonts, quickdat.
        var layout = ArcArchiveLayout.Compute(
            [Entry("a", 5), Entry("b", 7), Entry("c", 1)], blockSize: 1);

        Assert.Equal([4L, 9L, 16L], layout.Entries.Select(entry => entry.Offset));
        // The table follows the last payload with no trailing padding. Length is
        // 4 header + 13 payload + 4 count + 3 records of (21 + 1 name) = 87.
        Assert.Equal(17L, layout.TableOffset);
        Assert.Equal(87L, layout.Length);
    }

    [Fact]
    public void TheFirstPayloadIsAlignedTooWhichIsWhySoundsStartsAtSixtyFour()
    {
        // sounds.arc: 1,813 entries, the first of which is at 64, not 4. A writer that
        // hardcodes "first payload at 4" produces a wrong file for this archive.
        var layout = ArcArchiveLayout.Compute([Entry("a", 127), Entry("b", 155)], blockSize: 64);

        Assert.Equal([64L, 192L], layout.Entries.Select(entry => entry.Offset));
        Assert.Equal(347L, layout.TableOffset);
        Assert.Equal(395L, layout.Length);
    }

    [Fact]
    public void EachPayloadIsPaddedToTheBlockSizeAndTheLastOneIsNot()
    {
        // audiostr.arc pads every payload start to 2048, yet its table sits at 139268,
        // which roundUp(139268, 2048) = 140288 would contradict. The final payload is
        // therefore never padded.
        var layout = ArcArchiveLayout.Compute([Entry("a", 4), Entry("b", 4)], blockSize: 2048);

        Assert.Equal([2048L, 4096L], layout.Entries.Select(entry => entry.Offset));
        Assert.Equal(4100L, layout.TableOffset);
        Assert.Equal(4148L, layout.Length);
    }

    [Fact]
    public void AnEmptyEntryListHasNoTableAndNoLength()
    {
        // movies.arc is 0 bytes. A writer must reproduce that, not invent an 8-byte header.
        var layout = ArcArchiveLayout.Compute([], blockSize: 1);

        Assert.Empty(layout.Entries);
        Assert.Equal(0L, layout.TableOffset);
        Assert.Equal(0L, layout.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ABlockSizeBelowOneIsRejected(int blockSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", 1)], blockSize));
    }

    [Fact]
    public void NamesThatDifferOnlyByCaseAreAllowed()
    {
        // Ordinal, not OrdinalIgnoreCase: the reader compares names the same way, and a
        // writer that folded case would refuse a table the reader accepts.
        var layout = ArcArchiveLayout.Compute(
            [Entry("File", 1), Entry("file", 1), Entry("FILE", 1)], blockSize: 1);

        Assert.Equal(3, layout.Entries.Count);
    }

    [Fact]
    public void IdenticalNamesAreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => ArcArchiveLayout.Compute([Entry("same", 1), Entry("same", 1)], blockSize: 1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad\tname")]
    [InlineData("caf\u00e9")]
    public void NamesOutsidePrintableAsciiAreRejected(string name)
    {
        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Theory]
    [InlineData("dir/file")]
    [InlineData("dir\\file")]
    [InlineData("C:file")]
    [InlineData(".")]
    [InlineData("..")]
    public void NamesThatCouldEscapeTheArchiveRootAreRejected(string name)
    {
        // Same rule the reader enforces. A writer that allowed these would emit an archive
        // its own reader refuses, and a caller extracting entries would be one `..` away
        // from writing outside the destination.
        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Fact]
    public void ATrailingSpaceIsALegalName()
    {
        // textures.arc stores 'p_plant_mushroom_02 ' with a trailing space. Rejecting it
        // would make the writer unable to reproduce a real archive.
        var layout = ArcArchiveLayout.Compute([Entry("p_plant_mushroom_02 ", 4)], blockSize: 1);

        Assert.Equal(4L, Assert.Single(layout.Entries).Offset);
    }

    [Fact]
    public void ANegativeSizeIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([new ArcWriteEntry("a", -1, 0, 0)], blockSize: 1));
    }

    [Fact]
    public void ATableOffsetPastTheReadersSignedLimitIsRejected()
    {
        // 4 + 2 * int.MaxValue = 4294967298, well past the int.MaxValue the reader's
        // 32-bit signed entry offsets are capped at. Refusing here is the difference
        // between a clear error and a layout whose offsets the reader rejects on the
        // first archive it is given.
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", int.MaxValue), Entry("b", int.MaxValue)], blockSize: 1));

        Assert.Contains("2 GB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATableOffsetInsideTheUnsignedBandIsStillRejected()
    {
        // Entry "b" lands at 2147483648 and the table at 2147483649: past the reader's
        // int.MaxValue limit, yet inside the uint32 the header field holds. A guard at
        // uint.MaxValue let this through, so it pins the threshold the reader actually uses.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ArcArchiveLayout.Compute([Entry("a", int.MaxValue - 3), Entry("b", 1)], blockSize: 1));
    }

    [Fact]
    public void ANameTooLongForTheReadersTerminatorCheckIsRejected()
    {
        // The longest real name is 32 characters (textures.arc), so nothing in the game
        // reaches this. The writer still has to refuse it, or it emits an archive its own
        // reader rejects with "not NUL-terminated within 1024 bytes".
        var name = new string('a', ArcArchiveReader.MaximumNameLength);

        Assert.Throws<ArgumentException>(() => ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1));
    }

    [Fact]
    public void TheLongestNameTheReaderAcceptsIsAllowed()
    {
        // One shorter than the cap is still legal, so the check cannot be off by one the
        // other way.
        var name = new string('a', ArcArchiveReader.MaximumNameLength - 1);

        var layout = ArcArchiveLayout.Compute([Entry(name, 1)], blockSize: 1);

        Assert.Equal(4L, Assert.Single(layout.Entries).Offset);
    }

    [Fact]
    public void ANullNameIsRejected()
    {
        Assert.Throws<ArgumentNullException>(
            () => ArcArchiveLayout.Compute([new ArcWriteEntry(null!, 1, 0, 0)], blockSize: 1));
    }
}
