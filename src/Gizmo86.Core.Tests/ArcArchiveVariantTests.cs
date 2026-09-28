using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

// The GameCube and Wii builds are PowerPC, so their entry tables are big-endian while the
// leading tableOffset dword stayed little-endian, and the PlayStation 2 ships one archive with
// the table ahead of the payloads instead of behind it. These tests build those layouts by hand
// and pin both the explicit-override path and the self-identifying DetectLayout path.
public class ArcArchiveVariantTests
{
    // Lays out a real archive in the requested shape and assigns the offsets itself, because
    // where a payload may start is a consequence of the layout rather than an input to it: with
    // the table first, the first payload cannot begin at 4 without landing inside the table.
    private static byte[] BuildTable(
        ArcByteOrder order,
        ArcTablePosition position,
        params (uint Crc, int Size, string Name)[] entries)
    {
        var records = new List<byte>();
        foreach ((uint crc, int size, string name) in entries)
        {
            records.AddRange(Scalar(crc, order));
            records.AddRange(Scalar(0u, order)); // offset, filled in below
            records.AddRange(Scalar((uint)size, order));
            records.AddRange(Encoding.Latin1.GetBytes(name + "\0"));
            records.AddRange(BitConverter.GetBytes(0L)); // timestamp
        }

        long headerBytes = 4;                                  // tableOffset
        long tableBytes = 4 + records.Count;                    // count + records
        long payloadStart = position == ArcTablePosition.AfterPayloads ? headerBytes : headerBytes + tableBytes;

        var placed = new List<(uint Crc, long Offset, int Size, string Name)>();
        long cursor = payloadStart;
        foreach ((uint crc, int size, string name) in entries)
        {
            placed.Add((crc, cursor, size, name));
            cursor += size;
        }

        long tableOffset = position == ArcTablePosition.AfterPayloads ? cursor : headerBytes;

        var result = new List<byte>();
        if (position == ArcTablePosition.AfterPayloads)
        {
            result.AddRange(Scalar((uint)tableOffset, ArcByteOrder.LittleEndian));
            foreach ((uint crc, long offset, int size, string name) in placed)
            {
                while (result.Count < offset) result.Add(0);
                for (int i = 0; i < size; i++) result.Add(0xAB);
            }
        }
        else
        {
            result.AddRange(Scalar((uint)tableOffset, ArcByteOrder.LittleEndian));
        }

        // count, then the records with their real offsets
        result.AddRange(Scalar((uint)placed.Count, order));
        for (int i = 0; i < placed.Count; i++)
        {
            (uint crc, long offset, int size, string name) = placed[i];
            result.AddRange(Scalar(crc, order));
            result.AddRange(Scalar((uint)offset, order));
            result.AddRange(Scalar((uint)size, order));
            result.AddRange(Encoding.Latin1.GetBytes(name + "\0"));
            result.AddRange(BitConverter.GetBytes(0L));
        }

        if (position == ArcTablePosition.BeforePayloads)
        {
            foreach ((uint crc, long offset, int size, string name) in placed)
            {
                while (result.Count < offset) result.Add(0);
                for (int i = 0; i < size; i++) result.Add(0xAB);
            }
        }

        return result.ToArray();
    }

    private static byte[] Scalar(uint value, ArcByteOrder order) =>
        order == ArcByteOrder.LittleEndian
            ? BitConverter.GetBytes(value)
            : BitConverter.GetBytes(value).Reverse().ToArray();

    private static ArcArchive Read(byte[] bytes, ArcByteOrder order, ArcTablePosition position) =>
        new ArcArchiveReader(new MemoryStream(bytes), order, position).Read("memory");

    private static ArcArchive Detect(byte[] bytes) =>
        new ArcArchiveReader(new MemoryStream(bytes)).Read("memory");

    [Fact]
    public void ReadsALittleEndianTableWithPayloadsFirst()
    {
        byte[] bytes = BuildTable(ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads,
            (0x1111_2222, 5, "a.txt"), (0x3333_4444, 6, "b.txt"));

        var archive = Read(bytes, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal("a.txt", archive.Entries[0].Name);
        Assert.Equal(0x1111_2222u, archive.Entries[0].StoredCrc);
        Assert.Equal(4, archive.Entries[0].Offset);
        Assert.Equal(5, archive.Entries[0].Size);
        Assert.Equal("b.txt", archive.Entries[1].Name);
        Assert.Equal(9, archive.Entries[1].Offset);
    }

    [Fact]
    public void ReadsABigEndianTableWithPayloadsFirst()
    {
        // The GameCube and Wii shape: the table is byte-swapped, the leading offset is not.
        byte[] bytes = BuildTable(ArcByteOrder.BigEndian, ArcTablePosition.AfterPayloads,
            (0x1111_2222, 5, "a.txt"), (0x3333_4444, 6, "b.txt"));

        // The same bytes read as little-endian must not silently produce a plausible table: the
        // byte-swapped count is 33,554,432, which no 75-byte archive can hold. The refusal is
        // reported at the count rather than at the header, because that is where it is found.
        Assert.Throws<ArcFormatException>(
            () => Read(bytes, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads));

        var archive = Read(bytes, ArcByteOrder.BigEndian, ArcTablePosition.AfterPayloads);

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal(0x1111_2222u, archive.Entries[0].StoredCrc);
        Assert.Equal(4, archive.Entries[0].Offset);
        Assert.Equal(5, archive.Entries[0].Size);
        Assert.Equal(0x3333_4444u, archive.Entries[1].StoredCrc);
    }

    [Fact]
    public void ReadsATableThatSitsBeforeThePayloads()
    {
        // The PlayStation 2 movies.arc shape: tableOffset points at the count, records follow,
        // and every payload starts after the table.
        byte[] bytes = BuildTable(ArcByteOrder.LittleEndian, ArcTablePosition.BeforePayloads,
            (0x4F0C_862C, 8, "start_screen"), (0x8292_2BAC, 4, "attract"));

        var wrong = Assert.Throws<ArcFormatException>(
            () => Read(bytes, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads));
        Assert.Contains("payload region", wrong.Message, StringComparison.OrdinalIgnoreCase);

        var archive = Read(bytes, ArcByteOrder.LittleEndian, ArcTablePosition.BeforePayloads);

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal("start_screen", archive.Entries[0].Name);
        Assert.Equal(0x4F0C_862Cu, archive.Entries[0].StoredCrc);
        Assert.Equal(8, archive.Entries[0].Size);
        Assert.Equal("attract", archive.Entries[1].Name);
        Assert.Equal(0x8292_2BACu, archive.Entries[1].StoredCrc);
    }

    [Fact]
    public void ReadsABigEndianTableThatSitsBeforeThePayloads()
    {
        byte[] bytes = BuildTable(ArcByteOrder.BigEndian, ArcTablePosition.BeforePayloads,
            (0x4F0C_862C, 8, "start_screen"));

        var archive = Read(bytes, ArcByteOrder.BigEndian, ArcTablePosition.BeforePayloads);

        var entry = Assert.Single(archive.Entries);
        Assert.Equal("start_screen", entry.Name);
        Assert.Equal(0x4F0C_862Cu, entry.StoredCrc);
        Assert.Equal(8, entry.Size);
    }

    [Theory]
    [InlineData(ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads)]
    [InlineData(ArcByteOrder.LittleEndian, ArcTablePosition.BeforePayloads)]
    [InlineData(ArcByteOrder.BigEndian, ArcTablePosition.AfterPayloads)]
    [InlineData(ArcByteOrder.BigEndian, ArcTablePosition.BeforePayloads)]
    public void DetectLayoutIdentifiesAllFourShapes(ArcByteOrder order, ArcTablePosition position)
    {
        byte[] bytes = BuildTable(order, position, (0xAAAA_5555, 5, "a.txt"), (0xBBBB_6666, 6, "b.txt"));

        ArcArchive archive = Detect(bytes);

        Assert.Equal(2, archive.Entries.Count);
        Assert.Equal(0xAAAA_5555u, archive.Entries[0].StoredCrc);
        Assert.Equal(order, archive.ByteOrder);
        Assert.Equal(position, archive.TablePosition);
    }

    [Fact]
    public void DetectLayoutFindsTheBigEndianWiiShapeInAFileWithNoHelp()
    {
        byte[] bytes = BuildTable(ArcByteOrder.BigEndian, ArcTablePosition.AfterPayloads,
            (0x0D14_F91E, 7, "start_screen_pal"));

        var archive = Detect(bytes);

        Assert.Equal(ArcByteOrder.BigEndian, archive.ByteOrder);
        Assert.Equal("start_screen_pal", Assert.Single(archive.Entries).Name);
    }

    [Fact]
    public void AZeroByteFileIsStillAnEmptyArchiveWhateverTheLayout()
    {
        var archive = Detect([]);

        Assert.Empty(archive.Entries);
        Assert.Equal(0, archive.Length);
    }

    [Fact]
    public void ABigEndianCountThatDoesNotFitIsRejectedRatherThanTruncated()
    {
        // Byte-swapping a 2-entry little-endian count yields 33,554,432. Allocating a table for
        // that before checking the file length is the failure this guards.
        byte[] bytes = BuildTable(ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads,
            (1, 5, "a.txt"), (2, 6, "b.txt"));

        var error = Assert.Throws<ArcFormatException>(
            () => Read(bytes, ArcByteOrder.BigEndian, ArcTablePosition.AfterPayloads));

        Assert.Contains("entry count", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AFileThatMatchesNoLayoutStillReportsTheOriginalDiagnosis()
    {
        // Layout detection must not swallow the archive's own error. A truncated file's specific
        // complaint - that its header points past its end - is more useful to a caller than a
        // generic "none of the four layouts matched", so it is rethrown unchanged.
        var error = Assert.Throws<ArcFormatException>(() => Detect([1, 2, 3]));

        Assert.Equal(0, error.Offset);
        Assert.Contains("at least a 4-byte header", error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
