using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class ArcEntryStreamTests
{
    private static byte[] ArchiveWith(params (string Name, byte[] Payload)[] entries)
    {
        // Payloads are written back to back starting at byte 4, so the table offset and
        // every stored offset are real values the reader has to agree with. Writing a
        // placeholder 0 would make every entry fail the "offset inside the header" check.
        var offsets = new int[entries.Length];
        int tableOffset = ArcBytes.HeaderLength;
        for (int index = 0; index < entries.Length; index++)
        {
            offsets[index] = tableOffset;
            tableOffset += entries[index].Payload.Length;
        }

        var parts = new List<byte[]> { ArcBytes.U32((uint)tableOffset) };
        foreach (var entry in entries)
            parts.Add(entry.Payload);

        parts.Add(ArcBytes.I32(entries.Length));
        for (int index = 0; index < entries.Length; index++)
        {
            parts.Add(ArcBytes.U32(0));
            parts.Add(ArcBytes.I32(offsets[index]));
            parts.Add(ArcBytes.I32(entries[index].Payload.Length));
            parts.Add(ArcBytes.AsciiZ(entries[index].Name));
            parts.Add(ArcBytes.I64(0));
        }

        return ArcBytes.Concat([.. parts]);
    }

    private static ArcArchiveReader ReaderFor(byte[] archive) => new(new MemoryStream(archive));

    [Fact]
    public void ReadingAnEntryYieldsExactlyItsBytes()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray()), ("two.txt", "second"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[1]);

        Assert.Equal(6, stream.Length);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        Assert.Equal("second", Encoding.ASCII.GetString(copy.ToArray()));
    }

    [Fact]
    public void ReadingNeverReturnsBytesFromTheFollowingEntry()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray()), ("two.txt", "second"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        var buffer = new byte[100];
        int read = stream.Read(buffer, 0, buffer.Length);

        Assert.Equal(5, read);
        Assert.Equal("first", Encoding.ASCII.GetString(buffer, 0, read));
    }

    [Fact]
    public void ReadingAtTheEndReturnsZero()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        stream.Seek(0, SeekOrigin.End);

        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void SeekingPastTheEndIsAllowedAndReadsNothing()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        stream.Position = 500;

        Assert.Equal(500, stream.Position);
        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void SeekingBackToZeroRereadsTheSameBytes()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        var first = new byte[5];
        stream.ReadExactly(first);
        stream.Seek(0, SeekOrigin.Begin);
        var second = new byte[5];
        stream.ReadExactly(second);

        Assert.Equal(first, second);
    }

    [Fact]
    public void SeeksRelativeToTheCurrentPositionAndTheEnd()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Equal(2, stream.Seek(2, SeekOrigin.Begin));
        Assert.Equal(3, stream.Seek(1, SeekOrigin.Current));
        Assert.Equal(0, stream.Seek(-5, SeekOrigin.End));
    }

    [Fact]
    public void SeekingPastTheEndWithAWrappingOffsetIsAllowed()
    {
        // Seeking past the end is legal, so an offset that would overflow the target
        // computation has to saturate rather than wrap into a negative position and be
        // refused as if the caller had asked to seek before the start. The forged offset
        // is long.MaxValue: a 5-byte entry makes the plain sum wrap past long.MinValue.
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);
        long position = stream.Seek(long.MaxValue, SeekOrigin.End);

        Assert.True(position >= stream.Length, $"Expected a position at or past the {stream.Length}-byte entry but got {position}.");
        Assert.Equal(position, stream.Position);
        Assert.Equal(0, stream.Read(new byte[4], 0, 4));
    }

    [Fact]
    public void SeekingBeforeTheStartIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
    }

    [Fact]
    public void ANegativePositionIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
    }

    [Fact]
    public void TheViewIsReadOnly()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();

        using var stream = reader.OpenEntry(archive.Entries[0]);

        Assert.True(stream.CanRead);
        Assert.True(stream.CanSeek);
        Assert.False(stream.CanWrite);
        Assert.Throws<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(3));
    }

    [Fact]
    public void AnEntryReachingPastTheEndOfTheArchiveIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Offset = archive.Length, Size = 10 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }

    [Fact]
    public void AnEntryWhoseExtentWrapsTheArithmeticIsRefused()
    {
        // The sibling test forges an overrun that adds up honestly, so it never reaches the
        // arithmetic itself. This one does: start + length is long.MaxValue + 5, which wraps
        // to long.MinValue + 6, so a "start + length > inner.Length" guard passes it and
        // hands back a view claiming ten bytes of a 41-byte archive that are not there.
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Offset = long.MaxValue - 5, Size = 10 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }

    [Fact]
    public void ANegativeEntryExtentIsRefused()
    {
        var reader = ReaderFor(ArchiveWith(("one.txt", "first"u8.ToArray())));
        var archive = reader.Read();
        var forged = archive.Entries[0] with { Size = -1 };

        Assert.Throws<ArgumentOutOfRangeException>(() => reader.OpenEntry(forged));
    }
}
