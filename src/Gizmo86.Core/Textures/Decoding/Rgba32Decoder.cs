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
        for (int i = 0; i < pixelCount; i++)
        {
            int morton = Morton.ToPayloadIndex(i, header.Width, header.Height);
            // Some shapes (wider than tall, non-power-of-two squares, never seen in shipped
            // data) produce a Z-order span >= pixel count, so an offset can land past the
            // payload; fail cleanly instead of corrupting memory.
            if (morton >= pixelCount)
                throw new TxflException(0, $"An RGBA32 texture with dimensions {header.Width}x{header.Height} cannot be Z-order decoded.");
            int src = morton * 4;
            rgba[i * 4 + 0] = payload[src + 0];
            rgba[i * 4 + 1] = payload[src + 1];
            rgba[i * 4 + 2] = payload[src + 2];
            rgba[i * 4 + 3] = payload[src + 3];
        }
    }
}
