using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Textures;

/// <summary>In-memory replacement of a single PC BC1 TXFL base level.</summary>
public static class TxflWriteback
{
    /// <summary>
    /// Returns a new TXFL buffer with the same dimensions and original header.
    /// Supports single-level DXT1 only. The input is never modified.
    /// </summary>
    public static byte[] ReplaceDxt1(ReadOnlySpan<byte> rawTxfl, ReadOnlySpan<byte> rgba32)
    {
        var (header, payloadOffset) = TxflHeader.Parse(rawTxfl);
        if (header.Format != TxflPixelFormat.Dxt1 || header.HasMipmaps || header.Mipmaps > 1)
            throw new InvalidDataException("Writeback supports single-level PC DXT1 textures only.");
        if (header.Width == 0 || header.Height == 0 || header.Width % 4 != 0 || header.Height % 4 != 0)
            throw new InvalidDataException("DXT1 dimensions must be positive multiples of four.");
        long pixels = (long)header.Width * header.Height;
        if (pixels * 4 > int.MaxValue || rgba32.Length != pixels * 4)
            throw new ArgumentException("RGBA data must match the original texture dimensions.", nameof(rgba32));
        long bodyLength = pixels / 2;
        if (bodyLength > rawTxfl.Length - payloadOffset)
            throw new InvalidDataException("The original DXT1 payload is truncated.");

        // Preserve the exact original encoding of every unchanged block.
        byte[] decoded = TxflCodec.DecodeForView(rawTxfl);
        byte[] result = rawTxfl.ToArray();
        Span<byte> block = stackalloc byte[64];
        for (int by = 0; by < header.Height / 4; by++)
        {
            for (int bx = 0; bx < header.Width / 4; bx++)
            {
                bool changed = false;
                for (int row = 0; row < 4; row++)
                {
                    int start = ((by * 4 + row) * header.Width + bx * 4) * 4;
                    ReadOnlySpan<byte> editedRow = rgba32.Slice(start, 16);
                    editedRow.CopyTo(block.Slice(row * 16, 16));
                    changed |= !editedRow.SequenceEqual(decoded.AsSpan(start, 16));
                }
                if (changed)
                {
                    int offset = payloadOffset + (by * (header.Width / 4) + bx) * 8;
                    Dxt1Encoder.CompressBlock(block).CopyTo(result, offset);
                }
            }
        }
        return result;
    }
}
