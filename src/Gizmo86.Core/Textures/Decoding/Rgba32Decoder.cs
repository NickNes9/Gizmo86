using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Decoding;

// Direct RGBA bytes stored in Morton order.
public static class Rgba32Decoder
{
    public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(0, "A texture with a zero dimension cannot be decoded.");
        long required = (long)header.Width * header.Height * 4;
        if (payload.Length != required)
            throw new TxflException(0, $"An RGBA32 texture needs exactly {required} payload bytes but {payload.Length} were provided.");

        int pixelCount = header.Width * header.Height;
        MortonTable table = Morton.BuildTable(header.Width, header.Height);
        for (int y = 0; y < header.Height; y++)
        {
            for (int x = 0; x < header.Width; x++)
            {
                // A whole-texture scan avoids the old per-pixel div/mod and bit-scatter; the
                // only thing that changes per pixel is the column base, everything else is
                // two precomputed lookups and an OR.
                int morton = table.RowBases[y] | table.ColumnBases[x];
                // Some shapes (wider than tall, non-power-of-two squares, never seen in shipped
                // data) produce a Z-order span >= pixel count, so an offset can land past the
                // payload; fail cleanly instead of corrupting memory.
                if (morton >= pixelCount)
                    throw new TxflException(0, $"An RGBA32 texture with dimensions {header.Width}x{header.Height} cannot be Z-order decoded.");
                int src = morton * 4;
                int dst = (y * header.Width + x) * 4;
                rgba[dst + 0] = payload[src + 0];
                rgba[dst + 1] = payload[src + 1];
                rgba[dst + 2] = payload[src + 2];
                rgba[dst + 3] = payload[src + 3];
            }
        }
    }
}
