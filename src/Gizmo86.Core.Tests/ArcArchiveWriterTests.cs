using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcArchiveWriterTests
{
    private static byte[] Rebuild(
        IReadOnlyList<(string Name, byte[] Payload)> items,
        int blockSize,
        uint crc = 0,
        long timestamp = 0)
    {
        var entries = items
            .Select(item => new ArcWriteEntry(item.Name, item.Payload.Length, crc, timestamp))
            .ToArray();
        var payloads = items.ToDictionary(item => item.Name, item => item.Payload, StringComparer.Ordinal);

        using var destination = new MemoryStream();
        ArcArchiveWriter.Write(
            destination,
            entries,
            blockSize,
            name => new MemoryStream(payloads[name], writable: false));

        return destination.ToArray();
    }

    [Fact]
    public void WritesAnArchiveTheReaderReadsBackIdentically()
    {
        byte[] bytes = Rebuild(
            [("first.bin", "alpha"u8.ToArray()), ("second.bin", "beta!"u8.ToArray())],
            blockSize: 1,
            crc: 0xDEADBEEF,
            timestamp: 1234567890123);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal(["first.bin", "second.bin"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal([4L, 9L], archive.Entries.Select(entry => entry.Offset));
        Assert.Equal([5L, 5L], archive.Entries.Select(entry => entry.Size));
        Assert.Equal([0xDEADBEEFu, 0xDEADBEEFu], archive.Entries.Select(entry => entry.StoredCrc));
        Assert.Equal([1234567890123L, 1234567890123L], archive.Entries.Select(entry => entry.StoredTimestamp));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(64)]
    [InlineData(2048)]
    [InlineData(4096)]
    public void EveryBlockSizeProducesAnArchiveTheReaderAccepts(int blockSize)
    {
        byte[] bytes = Rebuild(
            [("a", new byte[3]), ("b", new byte[7]), ("c", new byte[1])],
            blockSize);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(3, archive.Entries.Count);
        Assert.Equal(archive.Length, bytes.LongLength);
        Assert.Equal(archive.Entries[^1].Offset + archive.Entries[^1].Size, (long)archive.Header.TableOffset);
    }

    [Fact]
    public void ABlockSizeLargerThanThePayloadStillRoundTrips()
    {
        // audiostr.arc pads every entry to 2048 and holds only 68 four-byte payloads, so
        // padding dominates its file. This is the case where a writer that forgets the
        // first-payload alignment would look plausible and still be wrong.
        byte[] bytes = Rebuild([("a", new byte[4]), ("b", new byte[4])], blockSize: 2048);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal([2048L, 4096L], archive.Entries.Select(entry => entry.Offset));
    }

    [Fact]
    public void APayloadEndingExactlyOnABlockBoundaryGetsNoPadding()
    {
        byte[] bytes = Rebuild([("a", new byte[4]), ("b", new byte[4])], blockSize: 4);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal([4L, 8L], archive.Entries.Select(entry => entry.Offset));
    }

    [Fact]
    public void AnEmptyEntryListWritesNoBytes()
    {
        // movies.arc is 0 bytes; an 8-byte header-only file would not match it.
        Assert.Empty(Rebuild([], blockSize: 1));
    }

    [Fact]
    public void APayloadLargerThanTheCopyBufferIsCopiedIntact()
    {
        // The copy loop is the one piece of nontrivial streaming logic in the writer, and
        // it is the path 509 MB of real game data takes. With payloads of at most 22 bytes
        // every other test in this file runs that loop exactly once, leaving the
        // Math.Min clamp, the `copied` accumulation, and the lookahead re-reading the
        // shared buffer entirely uncovered. 200,000 bytes spans three full 64 KiB passes
        // plus a partial one, and is not a multiple of the buffer size, so a clamp that
        // over-reads or an accumulator that double-counts cannot pass this.
        byte[] payload = new byte[200_000];
        Random.Shared.NextBytes(payload);

        byte[] bytes = Rebuild([("big", payload)], blockSize: 4096);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(payload, ReadPayload(bytes, archive.Entries[0]));
    }

    [Fact]
    public void SeveralPayloadsLargerThanTheCopyBufferEachRoundTrip()
    {
        // The copy buffer is shared across the whole archive, so one large entry is not the
        // real shape -- an archive with several is. The two sizes differ, both exceed 64 KiB,
        // and neither is a multiple of the buffer size, so bytes written under the wrong
        // entry, or a buffer reused out of order, cannot pass. Note that retention of the
        // shared buffer cannot corrupt anything: each entry's bytes reach the destination
        // before the next entry's first read. What this covers is reuse across entries, on
        // the shape the 509 MB of real game data actually has.
        byte[] first = new byte[70_000];
        byte[] second = new byte[150_000];
        Random.Shared.NextBytes(first);
        Random.Shared.NextBytes(second);

        byte[] bytes = Rebuild([("a", first), ("b", second)], blockSize: 4096);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(["a", "b"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal(first, ReadPayload(bytes, archive.Entries[0]));
        Assert.Equal(second, ReadPayload(bytes, archive.Entries[1]));
    }

    [Fact]
    public void AZeroSizeEntryIsWrittenAndReadsBack()
    {
        // A size of 0 is legal in the format: offset and size both read back as 0 and the
        // entry still occupies a table record.
        byte[] bytes = Rebuild([("empty", [])], blockSize: 1);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        ArcEntry entry = Assert.Single(archive.Entries);
        Assert.Equal(0, entry.Size);
        Assert.Empty(ReadPayload(bytes, entry));
    }

    [Fact]
    public void AnUnreadablePayloadStreamIsRejected()
    {
        // Without an explicit guard this surfaces NotSupportedException from Stream.Read,
        // which is absent from Program.cs's catch filter, so it would escape `arc rebuild`
        // as an unhandled stack trace instead of the message the CLI exists to print. A
        // write-only FileStream is the realistic shape: MemoryStream cannot be made
        // unreadable because its CanRead is get-only.
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using var writeOnly = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var destination = new MemoryStream();

            var error = Assert.Throws<ArgumentException>(
                () => ArcArchiveWriter.Write(
                    destination,
                    [new ArcWriteEntry("blob", 3, 0, 0)],
                    blockSize: 1,
                    openPayload: _ => writeOnly));

            Assert.Contains("unreadable stream", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(22)]
    public void RecordSizeIsTwentyOnePlusTheNameLength(int nameLength)
    {
        string name = new('n', nameLength);
        byte[] one = Rebuild([(name, new byte[1])], blockSize: 1);

        // 4 header + 1 payload + 4 count + (21 + nameLength) record.
        Assert.Equal(4 + 1 + 4 + 21 + nameLength, one.Length);
    }

    [Fact]
    public void APayloadContainingZeroBytesSurvivesIntact()
    {
        // The layout is all zeros, so this proves a zero byte in a payload is never
        // mistaken for padding or for a NUL name terminator.
        byte[] payload = [0x00, 0xFF, 0x00, 0x41, 0x00];
        byte[] bytes = Rebuild([("blob", payload)], blockSize: 1);

        var archive = new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");
        Assert.Equal(payload, ReadPayload(bytes, archive.Entries[0]));
    }

    [Fact]
    public void APayloadShorterThanItsTableSizeIsRejected()
    {
        // The layout reserved five bytes for 'blob'. A three-byte payload would leave the
        // table pointing at bytes that belong to the next entry.
        var error = Assert.Throws<ArgumentException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 5, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3])));

        Assert.Contains("declares 5 byte(s)", error.Message, StringComparison.Ordinal);
        Assert.Contains("ended after 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APayloadLongerThanItsTableSizeIsRejectedRatherThanTruncated()
    {
        var error = Assert.Throws<ArgumentException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 2, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3, 4])));

        Assert.Contains("declares 2 byte(s)", error.Message, StringComparison.Ordinal);
        Assert.Contains("longer", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWriterDoesNotDisposeCallerOwnedPayloadStreams()
    {
        // The parity harness hands back reader-backed views over a stream it owns;
        // disposing one here would close a stream the caller still needs.
        using var destination = new MemoryStream();
        using var payload = new MemoryStream([1, 2, 3]);

        ArcArchiveWriter.Write(
            destination,
            [new ArcWriteEntry("blob", 3, 0, 0)],
            blockSize: 1,
            openPayload: _ => payload);

        Assert.True(payload.CanRead);
    }

    private static byte[] ReadPayload(byte[] archiveBytes, ArcEntry entry)
    {
        using var source = new MemoryStream(archiveBytes);
        using Stream payload = new ArcArchiveReader(source).OpenEntry(entry);
        using var copy = new MemoryStream();
        payload.CopyTo(copy);
        return copy.ToArray();
    }
}
