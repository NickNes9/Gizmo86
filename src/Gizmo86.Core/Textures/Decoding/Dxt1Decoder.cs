using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// Standard D3D/BC1 decode. Width and height must each be a multiple of 4 (validated by the
// caller); blocks iterate in row-major order. Color0 > color1 selects 4-color mode; otherwise
// the fourth palette slot is transparent. The interpolation and index bit order match
// BCnEncoder, which authored the reference PNG used by the live parity test.
public static class Dxt1Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)
    {
        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        long required = (long)blocksAcross * blocksDown * 8;
        if (payload.Length < required)
            throw new TxflException(0, $"A DXT1 texture of {width}x{height} needs at least {required} payload bytes but only {payload.Length} were provided.");

        var blockColors = new byte[16 * 4];
        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                int payloadOffset = (by * blocksAcross + bx) * 8;
                ReadOnlySpan<byte> block = payload.Slice(payloadOffset, 8);
                DecodeBlockColors(block, blockColors);

                int pixelBlockOffset = (by * 4) * (width * 4) + (bx * 4) * 4;
                for (int py = 0; py < 4; py++)
                {
                    for (int px = 0; px < 4; px++)
                    {
                        int src = (py * 4 + px) * 4;
                        int dst = pixelBlockOffset + py * (width * 4) + px * 4;
                        rgba[dst + 0] = blockColors[src + 0];
                        rgba[dst + 1] = blockColors[src + 1];
                        rgba[dst + 2] = blockColors[src + 2];
                        rgba[dst + 3] = blockColors[src + 3];
                    }
                }
            }
        }
    }

    internal static void DecodeBlockColors(ReadOnlySpan<byte> block, Span<byte> colorsSixteenRgba)
    {
        ushort c0Raw = BinaryPrimitives.ReadUInt16LittleEndian(block);
        ushort c1Raw = BinaryPrimitives.ReadUInt16LittleEndian(block.Slice(2));
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(4));

        Expand565(c0Raw, out byte c0_r, out byte c0_g, out byte c0_b);
        Expand565(c1Raw, out byte c1_r, out byte c1_g, out byte c1_b);

        byte[] palette;
        if (c0Raw > c1Raw)
        {
            palette = new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((2 * c0_r + c1_r) / 3), (byte)((2 * c0_g + c1_g) / 3), (byte)((2 * c0_b + c1_b) / 3), 255,
                (byte)((c0_r + 2 * c1_r) / 3), (byte)((c0_g + 2 * c1_g) / 3), (byte)((c0_b + 2 * c1_b) / 3), 255,
            };
        }
        else
        {
            palette = new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((c0_r + c1_r) / 2), (byte)((c0_g + c1_g) / 2), (byte)((c0_b + c1_b) / 2), 255,
                0, 0, 0, 0,
            };
        }

        for (int i = 0; i < 16; i++)
        {
            int index = (int)((bits >> (2 * i)) & 0x3u);
            int paletteOffset = index * 4;
            colorsSixteenRgba[i * 4 + 0] = palette[paletteOffset + 0];
            colorsSixteenRgba[i * 4 + 1] = palette[paletteOffset + 1];
            colorsSixteenRgba[i * 4 + 2] = palette[paletteOffset + 2];
            colorsSixteenRgba[i * 4 + 3] = palette[paletteOffset + 3];
        }
    }

    private static void Expand565(ushort raw, out byte r, out byte g, out byte b)
    {
        r = (byte)(((raw >> 11) << 3) | (raw >> 13));
        g = (byte)((((raw >> 5) & 0x3F) << 2) | ((raw >> 5) & 0x3F) >> 4);
        b = (byte)(((raw & 0x1F) << 3) | ((raw & 0x1F) >> 2));
    }
}
