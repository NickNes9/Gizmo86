using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveReaderTests
{
    private static byte[] OneEntry(
        string name = "a.txt",
        byte[]? payload = null,
        uint storedCrc = 0,
        long storedTimestamp = 0,
        int? offset = null,
        int? size = null,
        int? tableOffset = null,
        int? count = null)
    {
        payload ??= "hello"u8.ToArray();
        int entryOffset = offset ?? ArcBytes.HeaderLength;
        int entrySize = size ?? payload.Length;

        return ArcBytes.Concat(
            ArcBytes.U32((uint)(tableOffset ?? entryOffset + payload.Length)),
            payload,
            ArcBytes.I32(count ?? 1),
            ArcBytes.U32(storedCrc),
            ArcBytes.I32(entryOffset),
            ArcBytes.I32(entrySize),
            ArcBytes.AsciiZ(name),
            ArcBytes.I64(storedTimestamp));
    }

    private static ArcArchive Read(byte[] bytes) =>
        new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

    [Fact]
    public void ReadsTheHeaderAndEntryTableWithoutTouchingPayloads()
    {
        var archive = Read(OneEntry(storedCrc: 0xABCD, storedTimestamp: 42));

        Assert.Equal("memory", archive.SourceName);
        Assert.Equal(39, archive.Length);
        Assert.Equal(9u, archive.Header.TableOffset);
        var entry = Assert.Single(archive.Entries);
        Assert.Equal("a.txt", entry.Name);
        Assert.Equal(4, entry.Offset);
        Assert.Equal(5, entry.Size);
        Assert.Equal(0xABCDu, entry.StoredCrc);
        Assert.Equal(42L, entry.StoredTimestamp);
    }

    [Fact]
    public void PreservesEntryOrderAndNameCaseExactly()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(12),
            new byte[] { 1, 1, 1, 1, 2, 2, 2, 2 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(4), ArcBytes.AsciiZ("Zebra.TXT"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(8), ArcBytes.I32(4), ArcBytes.AsciiZ("apple.txt"), ArcBytes.I64(0));

        var entries = Read(archive).Entries;

        Assert.Equal(["Zebra.TXT", "apple.txt"], entries.Select(entry => entry.Name));
    }

    [Fact]
    public void AZeroByteFileIsAnEmptyArchiveRatherThanAnError()
    {
        var archive = Read([]);

        Assert.Empty(archive.Entries);
        Assert.Equal(0, archive.Length);
        Assert.Equal(0u, archive.Header.TableOffset);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RejectsAFileTooShortToHoldAHeader(int length)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(new byte[length]));

        Assert.Equal(0, error.Offset);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(40u)]
    [InlineData(uint.MaxValue)]
    public void RejectsATableOffsetThatLeavesNoRoomForTheCount(uint tableOffset)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(tableOffset: (int)tableOffset)));

        Assert.Equal(0, error.Offset);
        Assert.Contains("table offset", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryCountTooLargeToBeASignedInt32()
    {
        // The count field is a uint32; -1 is how 0xFFFFFFFF reaches the wire.
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(count: -1)));

        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryCountLargerThanTheRecordsPresent()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(count: 5000)));

        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryOffsetInsideTheHeader()
    {
        // tableOffset has to be stated explicitly: OneEntry would otherwise derive it as
        // offset + payload.Length = 5, pointing the entry count into the payload bytes and
        // tripping the count rule before the offset rule under test.
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(offset: 0, tableOffset: 9)));

        Assert.Contains("header", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryWhoseExtentLeavesThePayloadRegion()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(offset: 100, size: 50, tableOffset: 9)));

        Assert.Contains("payload region", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnAbsurdSizeInsteadOfOverflowing()
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(size: int.MaxValue)));

        Assert.Contains("payload region", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsEntriesThatOverlapEachOther()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(14),
            new byte[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(6), ArcBytes.AsciiZ("first"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(6), ArcBytes.I32(4), ArcBytes.AsciiZ("second"), ArcBytes.I64(0));

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("overlap", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsATruncatedArchive()
    {
        byte[] complete = OneEntry();
        byte[] truncated = complete[..20];

        Assert.Throws<ArcFormatException>(() => Read(truncated));
    }

    [Fact]
    public void RejectsANameWithNoNulTerminator()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(9),
            "hello"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(5), "unterminated"u8.ToArray());

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("NUL", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("dir/file.txt")]
    [InlineData("dir\\file.txt")]
    [InlineData("C:file.txt")]
    public void RejectsNamesThatCouldEscapeTheExtractionDirectory(string name)
    {
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(name: name)));

        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAnEmptyName()
    {
        Assert.Throws<ArcFormatException>(() => Read(OneEntry(name: string.Empty)));
    }

    [Fact]
    public void RejectsANonAsciiNameByteInsteadOfSilentlySubstitutingIt()
    {
        // 0xE9 is 'e' with an acute accent in Latin-1. A non-throwing ASCII decode would
        // turn it into '?' and pass a printable-character check, so it has to be refused.
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(9),
            "hello"u8.ToArray(),
            ArcBytes.I32(1),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(5),
            new byte[] { 0x63, 0x61, 0x66, 0xE9, 0x00 },
            ArcBytes.I64(0));

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("0xE9", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReportsDuplicateNamesWithADistinctExceptionTypeAndTheName()
    {
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(12),
            new byte[] { 1, 1, 1, 1, 2, 2, 2, 2 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(4), ArcBytes.AsciiZ("same.txt"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(8), ArcBytes.I32(4), ArcBytes.AsciiZ("same.txt"), ArcBytes.I64(0));

        var error = Assert.Throws<ArcDuplicateEntryException>(() => Read(archive));

        Assert.Equal("same.txt", error.DuplicateName);
        Assert.IsAssignableFrom<ArcFormatException>(error);
    }

    [Fact]
    public void RejectsANonArchiveAndNamesItsLeadingBytes()
    {
        byte[] bmpHeader = [0x42, 0x4D, 0x36, 0x30, 0, 0, 0, 0, 0, 0, 0x36, 0, 0, 0];

        var error = Assert.Throws<ArcFormatException>(() => Read(bmpHeader));

        Assert.Contains("424D3630", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsANullOrUnseekableSource()
    {
        Assert.Throws<ArgumentNullException>(() => new ArcArchiveReader(null!));

        using var forwardOnly = new ForwardOnlyStream("hello"u8.ToArray());
        Assert.Throws<ArgumentException>(() => new ArcArchiveReader(forwardOnly));
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = Math.Min(count, bytes.Length - _position);
            Array.Copy(bytes, _position, buffer, offset, read);
            _position += read;
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
