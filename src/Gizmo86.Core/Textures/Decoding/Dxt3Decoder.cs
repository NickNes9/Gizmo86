using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// D3D/BC2 block: leading 8 bytes of 4-bit alpha, trailing 8 bytes of BC1 color.
public static class Dxt3Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, int width, int height, Span<byte> rgba)
    {
        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        long required = (long)blocksAcross * blocksDown * 16;
        if (payload.Length < required)
            throw new TxflException(0, $"A DXT3 texture of {width}x{height} needs at least {required} payload bytes but only {payload.Length} were provided.");

        var blockColors = new byte[16 * 4];
        // Hoisted out of the block loop (CA2014); DXT3 keeps alpha in its own 16-byte plane,
        // not BC1's, so it cannot share Dxt1Decoder's palette span.
        Span<byte> alpha = stackalloc byte[16];
        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                int payloadOffset = (by * blocksAcross + bx) * 16;
                ReadOnlySpan<byte> block = payload.Slice(payloadOffset, 16);

                // LSB-first nibble order: pixel i's 4-bit alpha is the low nibble of byte i/2
                // for even pixels and the high nibble for odd ones.
                for (int i = 0; i < 16; i++)
                {
                    byte nibble = (byte)((block[i / 2] >> (4 * (i % 2))) & 0x0F);
                    alpha[i] = (byte)(nibble * 17);
                }

                Dxt1Decoder.DecodeBlockColors(block.Slice(8, 8), blockColors);
                for (int py = 0; py < 4; py++)
                {
                    for (int px = 0; px < 4; px++)
                    {
                        int src = (py * 4 + px) * 4;
                        int dst = (by * 4 + py) * (width * 4) + (bx * 4 + px) * 4;
                        rgba[dst + 0] = blockColors[src + 0];
                        rgba[dst + 1] = blockColors[src + 1];
                        rgba[dst + 2] = blockColors[src + 2];
                        rgba[dst + 3] = alpha[py * 4 + px];
                    }
                }
            }
        }
    }
}
