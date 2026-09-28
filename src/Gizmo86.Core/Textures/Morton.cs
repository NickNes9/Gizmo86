namespace Gizmo86.Core.Textures;

// Byte-pixel (Morton/Z-order) layout shared by the BytePalette and RGBA32 formats.
// Ported from the Helco reference ZOrder2DIndex, including the tall-texture transpose.
//
// A single Morton value costs six shifts and five masks, and the old callers recomputed it
// per pixel alongside a div/mod for x and y. Textures decode hundreds of thousands of pixels,
// so those per-pixel bit-scatters dominate. The DilateTable spreads any 8-bit value into
// every-other-bit of 16 in one lookup; BuildTable precomputes each row's base (the y half)
// and each column's base (the x half) once, leaving the hot loop with two array reads, an OR,
// and the same bounds guard it always had.
public static class Morton
{
    private static readonly ushort[] DilateTable = BuildDilateTable();

    public static int ToPayloadIndex(int scanlineIndex, int width, int height)
    {
        int x = scanlineIndex % width;
        int y = scanlineIndex / width;
        if (height > width)
            (x, y) = (y, x);
        return (int)ZOrder2D((uint)x, (uint)y);
    }

    // rowBases[y] | (colBases[x] for the non-transposed case) is the payload index of pixel
    // (x, y). The transpose is baked into which half feeds bits 1,3,5,... so the caller does
    // not re-derive the layout per pixel.
    public static MortonTable BuildTable(int width, int height)
    {
        var rowBases = new int[height];
        var colBases = new int[width];
        bool transposed = height > width;
        for (int y = 0; y < height; y++)
            rowBases[y] = transposed ? (int)Dilate((uint)y) : (int)(Dilate((uint)y) << 1);
        for (int x = 0; x < width; x++)
            colBases[x] = transposed ? (int)(Dilate((uint)x) << 1) : (int)Dilate((uint)x);
        return new MortonTable(rowBases, colBases);
    }

    public static uint ZOrder2D(uint x, uint y) => Dilate(x) | (Dilate(y) << 1);

    private static uint Dilate(uint value)
    {
        // Two 8-bit spreads compose to a 16-bit one: bits 0..7 land in 0,2,4,..,14 and
        // bits 8..15 land in 16,18,..,30. Identical result to the shift/mask cascade, at
        // the cost of two table lookups instead of six shifts and five masks.
        return (uint)DilateTable[value & 0xFF] | ((uint)DilateTable[(value >> 8) & 0xFF] << 16);
    }

    private static ushort[] BuildDilateTable()
    {
        var table = new ushort[256];
        for (int value = 0; value < 256; value++)
        {
            uint bits = (uint)value;
            bits = (bits | (bits << 4)) & 0x0F0Fu;
            bits = (bits | (bits << 2)) & 0x3333u;
            bits = (bits | (bits << 1)) & 0x5555u;
            table[value] = (ushort)bits;
        }
        return table;
    }
}

public readonly struct MortonTable(int[] rowBases, int[] colBases)
{
    public int[] RowBases { get; } = rowBases;
    public int[] ColumnBases { get; } = colBases;
}