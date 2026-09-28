using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Indexing;

namespace Gizmo86.Core.Tests;

// The GameCube and Wii index files are big-endian throughout, including the leading pair-table
// count, while the PC and PlayStation 2 files are little-endian. Unlike an .arc there is no
// split: the whole file moves together, so detection is a single check against the declared
// total length.
public class AssetIndexByteOrderTests
{
    private static byte[] Build(params (string Name, (uint Crc, long Offset, long Size)[] Entries)[] categories) =>
        BuildWith(AssetIndexByteOrder.BigEndian, categories);

    private static byte[] BuildWith(
        AssetIndexByteOrder order,
        params (string Name, (uint Crc, long Offset, long Size)[] Entries)[] categories)
    {
        static byte[] Scalar(AssetIndexByteOrder o, uint value)
        {
            var buffer = new byte[4];
            if (o == AssetIndexByteOrder.LittleEndian) BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
            else BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
            return buffer;
        }

        int pairTableDwords = categories.Length * 2;
        long headerLength = 4 + ((long)pairTableDwords * 4) + 4;
        long cursor = headerLength;
        var names = new List<byte[]>();
        var sections = new List<byte[]>();
        long[] nameOffsets = new long[categories.Length];
        long[] sectionOffsets = new long[categories.Length];

        for (int i = 0; i < categories.Length; i++)
        {
            nameOffsets[i] = (cursor + 3) & ~3L;
            names.Add(Encoding.Latin1.GetBytes(categories[i].Name + "\0"));
            cursor = nameOffsets[i] + names[i].Length;
            sectionOffsets[i] = (cursor + 3) & ~3L;

            var section = new List<byte>();
            section.AddRange(Scalar(order, (uint)categories[i].Entries.Length));
            foreach ((uint crc, long _, long _) in categories[i].Entries) section.AddRange(Scalar(order, crc));
            foreach ((uint _, long offset, long size) in categories[i].Entries)
            {
                section.AddRange(Scalar(order, (uint)offset));
                section.AddRange(Scalar(order, (uint)size));
            }
            sections.Add(section.ToArray());
            cursor = sectionOffsets[i] + section.Count;
        }

        var result = new List<byte>();
        result.AddRange(Scalar(order, (uint)pairTableDwords));
        for (int i = 0; i < categories.Length; i++)
        {
            result.AddRange(Scalar(order, (uint)nameOffsets[i]));
            result.AddRange(Scalar(order, (uint)sectionOffsets[i]));
        }
        result.AddRange(Scalar(order, (uint)cursor));
        for (int i = 0; i < categories.Length; i++)
        {
            result.AddRange(names[i]);
            while (result.Count < sectionOffsets[i]) result.Add(0);
            result.AddRange(sections[i]);
        }
        return result.ToArray();
    }

    [Fact]
    public void ReadsABigEndianIndexWithTheDefaultReader()
    {
        byte[] bytes = Build(("Sounds", [(0x4F0C_862C, 2048, 20_152_324)]), ("Fonts", [(1, 4, 10), (2, 20, 5)]));

        var index = new AssetIndexReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(2, index.Categories.Count);
        Assert.Equal(["Sounds", "Fonts"], index.Categories.Select(c => c.Name));
        var entry = Assert.Single(index.Categories[0].Entries);
        Assert.Equal(0x4F0C_862Cu, entry.StoredCrc);
        Assert.Equal(2048, entry.Offset);
        Assert.Equal(20_152_324, entry.Size);
        Assert.Equal(AssetIndexByteOrder.BigEndian, index.ByteOrder);
    }

    [Fact]
    public void ReadsALittleEndianIndexWithTheDefaultReader()
    {
        byte[] bytes = BuildWith(AssetIndexByteOrder.LittleEndian, ("Sounds", [(0xAABB_CCDD, 4, 10)]));

        var index = new AssetIndexReader(new MemoryStream(bytes)).Read("memory");

        Assert.Equal(AssetIndexByteOrder.LittleEndian, index.ByteOrder);
        var entry = Assert.Single(Assert.Single(index.Categories).Entries);
        Assert.Equal(0xAABB_CCDDu, entry.StoredCrc);
        Assert.Equal(4, entry.Offset);
    }

    [Fact]
    public void AFileWhoseDeclaredLengthDisagreesWithItsSizeIsRejected()
    {
        byte[] bytes = Build(("Sounds", [(1, 4, 10)]));
        uint declared = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4 + 2 * 4));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4 + 2 * 4), declared + 1);

        var error = Assert.Throws<AssetIndexFormatException>(
            () => new AssetIndexReader(new MemoryStream(bytes)).Read("memory"));

        Assert.Contains("declares", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATruncatedIndexStillReportsTheSpecificReason()
    {
        var error = Assert.Throws<AssetIndexFormatException>(
            () => new AssetIndexReader(new MemoryStream([1, 2, 3])).Read("memory"));

        Assert.Equal(0, error.Offset);
        Assert.Contains("at least an 8-byte header", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AZeroByteIndexIsStillAnEmptyIndex()
    {
        var index = new AssetIndexReader(new MemoryStream([])).Read("memory");

        Assert.Empty(index.Categories);
        Assert.Equal(0, index.Length);
    }
}
