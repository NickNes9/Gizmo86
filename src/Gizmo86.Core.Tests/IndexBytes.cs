using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Tests;

// Builds synthetic index.ind files. The real file interleaves a NUL-terminated, 4-byte-padded
// name block with the section it describes, and the pair table stores both offsets explicitly,
// so a test can place them anywhere - this lays them out the way the game does so that a
// fixture exercises the same padding arithmetic rather than a convenient one.
internal static class IndexBytes
{
    public const int PairTableOffset = 4;

    public const int MinimumLength = 8;

    // Lays every name block out first and every section after it, so a test can point a
    // category at a different section without any section ending up before its own name. The
    // shipped file interleaves the two, which Build reproduces; this exists so the offset-driven
    // read can be tested against a layout the game's own writer would not produce.
    public static byte[] BuildNamesFirst(params (string Name, (uint Crc, long Offset, long Size)[] Entries)[] categories)
    {
        int pairTableDwords = categories.Length * 2;
        long cursor = PairTableOffset + (long)pairTableDwords * 4 + 4;
        long[] nameOffsets = new long[categories.Length];
        long[] sectionOffsets = new long[categories.Length];

        for (int index = 0; index < categories.Length; index++)
        {
            nameOffsets[index] = Align(cursor);
            cursor = nameOffsets[index] + Encoding.Latin1.GetByteCount(categories[index].Name) + 1;
        }

        for (int index = 0; index < categories.Length; index++)
        {
            sectionOffsets[index] = Align(cursor);
            cursor = sectionOffsets[index] + Section(categories[index].Entries).Length;
        }

        return Assemble(categories, namesFirst: true, nameOffsets, sectionOffsets, cursor);
    }

    public static byte[] Build(params (string Name, (uint Crc, long Offset, long Size)[] Entries)[] categories)
    {
        int pairTableDwords = categories.Length * 2;
        long cursor = PairTableOffset + (long)pairTableDwords * 4 + 4;
        var names = new byte[categories.Length][];
        var sections = new byte[categories.Length][];
        long[] nameOffsets = new long[categories.Length];
        long[] sectionOffsets = new long[categories.Length];

        for (int index = 0; index < categories.Length; index++)
        {
            nameOffsets[index] = Align(cursor);
            names[index] = Encoding.Latin1.GetBytes(categories[index].Name + "\0");
            cursor = nameOffsets[index] + names[index].Length;

            sectionOffsets[index] = Align(cursor);
            sections[index] = Section(categories[index].Entries);
            cursor = sectionOffsets[index] + sections[index].Length;
        }

        return Assemble(categories, namesFirst: false, nameOffsets, sectionOffsets, cursor);
    }

    private static byte[] Assemble(
        (string Name, (uint Crc, long Offset, long Size)[] Entries)[] categories,
        bool namesFirst,
        long[] nameOffsets,
        long[] sectionOffsets,
        long length)
    {
        int pairTableDwords = categories.Length * 2;
        var nameBlocks = categories
            .Select(category => Encoding.Latin1.GetBytes(category.Name + "\0"))
            .ToArray();
        var sectionBlocks = categories
            .Select(category => Section(category.Entries))
            .ToArray();

        var pairTable = new byte[pairTableDwords * 4];
        for (int index = 0; index < categories.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pairTable.AsSpan(index * 8), (uint)nameOffsets[index]);
            BinaryPrimitives.WriteUInt32LittleEndian(pairTable.AsSpan(index * 8 + 4), (uint)sectionOffsets[index]);
        }

        var result = new List<byte[]> { U32((uint)pairTableDwords), pairTable, U32((uint)length) };
        if (namesFirst)
        {
            for (int index = 0; index < categories.Length; index++)
                result.Add(Pad(nameBlocks[index], nameOffsets[index]));
            for (int index = 0; index < categories.Length; index++)
                result.Add(Pad(sectionBlocks[index], sectionOffsets[index]));
        }
        else
        {
            for (int index = 0; index < categories.Length; index++)
            {
                result.Add(Pad(nameBlocks[index], nameOffsets[index]));
                result.Add(Pad(sectionBlocks[index], sectionOffsets[index]));
            }
        }

        return Concat(result.ToArray());
    }

    // Re-reads the pair table out of finished bytes rather than returning the builder's own
    // bookkeeping, so a fixture whose layout is wrong fails the test that reads it instead of
    // hiding the mistake behind the same numbers that produced it.
    public static (long NameOffset, long SectionOffset)[] Offsets(byte[] bytes)
    {
        uint pairTableDwords = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var result = new (long, long)[pairTableDwords / 2];
        for (int index = 0; index < result.Length; index++)
        {
            result[index] = (
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PairTableOffset + index * 8)),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(PairTableOffset + index * 8 + 4)));
        }

        return result;
    }

    public static uint PairTableDwords(byte[] bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);

    public static long DeclaredLengthOffset(byte[] bytes) => PairTableOffset + ((long)PairTableDwords(bytes) * 4);

    public static long DeclaredLength(byte[] bytes) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)DeclaredLengthOffset(bytes)));

    // Lives beside DeclaredLengthOffset rather than in the test class so that the offset the
    // reader reads the declared length from and the offset a test corrupts it at are the same
    // expression. The first version of this derived it as PairTableOffset + pairTableDwords,
    // which lands inside the pair table and corrupts an offset instead.
    public static byte[] WithDeclaredLength(byte[] bytes, uint value)
    {
        byte[] result = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan((int)DeclaredLengthOffset(bytes)), value);
        return result;
    }

    public static void SetUInt32(byte[] bytes, long position, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)position), value);

    private static byte[] Section((uint Crc, long Offset, long Size)[] entries)
    {
        var result = new List<byte[]> { U32((uint)entries.Length) };
        foreach ((uint crc, long _, long _) in entries)
            result.Add(U32(crc));

        foreach ((uint _, long offset, long size) in entries)
        {
            result.Add(U32((uint)offset));
            result.Add(U32((uint)size));
        }

        return Concat(result.ToArray());
    }

    private static long Align(long value) => (value + 3) & ~3L;

    private static byte[] Pad(byte[] content, long offset)
    {
        var result = new byte[Align(offset + content.Length) - offset];
        Array.Copy(content, result, content.Length);
        return result;
    }

    public static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(part => part.Length)];
        int position = 0;
        foreach (byte[] part in parts)
        {
            Array.Copy(part, 0, result, position, part.Length);
            position += part.Length;
        }

        return result;
    }

    public static byte[] U32(uint value)
    {
        var buffer = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        return buffer;
    }

    public static byte[] AsciiZ(string value) => Encoding.Latin1.GetBytes(value + "\0");
}
