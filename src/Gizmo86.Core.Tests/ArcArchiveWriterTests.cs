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
        var error = Assert.Throws<InvalidOperationException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 5, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3])));

        Assert.Contains("table size is 5", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APayloadLongerThanItsTableSizeIsRejectedRatherThanTruncated()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => ArcArchiveWriter.Write(
                new MemoryStream(),
                [new ArcWriteEntry("blob", 2, 0, 0)],
                blockSize: 1,
                openPayload: _ => new MemoryStream([1, 2, 3, 4])));

        Assert.Contains("more than 2", error.Message, StringComparison.Ordinal);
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
