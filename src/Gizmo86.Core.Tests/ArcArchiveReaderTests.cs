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
    public void ListsEntriesWithoutReadingAnyPayloadByte()
    {
        // The spec leans on listing being metadata-only, so the payload region is fenced off
        // rather than left unobserved: a read into [4, 9) fails the test outright.
        byte[] bytes = OneEntry();
        using var source = new NoPayloadReadStream(bytes, ArcBytes.HeaderLength, 9);

        var archive = new ArcArchiveReader(source).Read("memory");

        var entry = Assert.Single(archive.Entries);
        Assert.Equal("a.txt", entry.Name);
        Assert.Equal(4, entry.Offset);
        Assert.Equal(5, entry.Size);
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
    public void RejectsAHugeTableOffsetWithoutWrappingTheStartOfTheTable()
    {
        // 0xFFFFFFFF is the largest table offset the uint header can carry, and adding the
        // 4-byte count to it in uint arithmetic wraps to 3. The wrapped value both defeats
        // the min-bytes guard below (letting an untrusted count size an allocation) and
        // moves the table parse inside the header, so the rejection has to carry the real
        // first-record offset, 4294967299.
        const uint tableOffset = uint.MaxValue;
        const long tableStart = 4_294_967_299L;
        using var source = new SparseStream(tableStart + 100)
            .With(0, ArcBytes.U32(tableOffset))
            .With(tableOffset, ArcBytes.I32(1000));

        var error = Assert.Throws<ArcFormatException>(() => new ArcArchiveReader(source).Read("sparse"));

        Assert.Equal(tableStart, error.Offset);
        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnEntryCountTooLargeToBeASignedInt32()
    {
        // The count field is a uint32; -1 is how 0xFFFFFFFF reaches the wire. Only the
        // 0xFFFFFFFF guard produces "signed integer" here: a count that is merely too large
        // for the records present is reported differently, so this assertion pins that guard.
        var error = Assert.Throws<ArcFormatException>(() => Read(OneEntry(count: -1)));

        Assert.Contains("signed integer", error.Message, StringComparison.OrdinalIgnoreCase);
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
    public void RejectsDisjointEntriesWhoseOffsetsDescend()
    {
        // [4,8) then [10,14) share no bytes, so "overlaps" would be false here. The reader
        // requires ascending order regardless, because a writer that emitted this would have
        // no way to recover the intended layout, and a reader that silently accepted it would
        // disagree with every real archive.
        byte[] archive = ArcBytes.Concat(
            ArcBytes.U32(14),
            new byte[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 },
            ArcBytes.I32(2),
            ArcBytes.U32(0), ArcBytes.I32(10), ArcBytes.I32(4), ArcBytes.AsciiZ("first"), ArcBytes.I64(0),
            ArcBytes.U32(0), ArcBytes.I32(4), ArcBytes.I32(4), ArcBytes.AsciiZ("second"), ArcBytes.I64(0));

        var error = Assert.Throws<ArcFormatException>(() => Read(archive));

        Assert.Contains("out of order", error.Message, StringComparison.OrdinalIgnoreCase);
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

    // A seekable stream of a fabricated length whose bytes are zero everywhere except at
    // explicitly registered offsets. It lets a test present a 4 GiB archive to the reader
    // while holding nothing in memory, so the length can be past int.MaxValue without a
    // sparse file on disk and without a gigabyte of allocation.
    private sealed class SparseStream(long length) : Stream
    {
        private readonly Dictionary<long, byte[]> _patches = [];
        private long _position;

        internal SparseStream With(long offset, params byte[] data)
        {
            _patches[offset] = data;
            return this;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _position; set => _position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (_position >= length)
                return 0;

            int read = (int)Math.Min(buffer.Length, length - _position);
            buffer[..read].Clear();

            foreach (var (patchOffset, data) in _patches)
            {
                long start = Math.Max(patchOffset, _position);
                long end = Math.Min(patchOffset + data.Length, _position + read);
                if (end <= start)
                    continue;
                data.AsSpan((int)(start - patchOffset), (int)(end - start))
                    .CopyTo(buffer[(int)(start - _position)..]);
            }

            _position += read;
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) => origin switch
        {
            SeekOrigin.Begin => _position = offset,
            SeekOrigin.Current => _position += offset,
            SeekOrigin.End => _position = length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown seek origin.")
        };
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // Reads inside [payloadStart, payloadEnd) throw: listing an archive must cost the header
    // and the entry table and nothing else.
    private sealed class NoPayloadReadStream(byte[] bytes, long payloadStart, long payloadEnd) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            Guard(_inner.Position, buffer.Length);
            return _inner.Read(buffer);
        }
        public override int ReadByte()
        {
            Guard(_inner.Position, 1);
            return _inner.ReadByte();
        }
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();
            base.Dispose(disposing);
        }

        private void Guard(long start, int count)
        {
            if (start < payloadEnd && start + count > payloadStart)
                throw new InvalidOperationException("Listing an archive must not read its payloads.");
        }
    }
}
