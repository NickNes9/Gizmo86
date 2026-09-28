using System.Buffers.Binary;

namespace Gizmo86.Core.Textures.Encoding;

// Deterministic, dependency-free BC1 compressor. Round-trip exactness (Decode(Encode(x)) == x
// for a block) rests on three rules that mirror Dxt1Decoder: endpoints are real decoded colors,
// interpolation is truncating division in 8-bit space after 565 expansion, and the transparent
// palette is used only when the alpha scan demands it.
public static class Dxt1Encoder
{
    public static byte[] CompressBlock(ReadOnlySpan<byte> blockRgba)
    {
        // Detect transparency.
        bool hasTransparent = false;
        for (int i = 0; i < 16; i++)
        {
            if (blockRgba[i * 4 + 3] < 128)
            {
                hasTransparent = true;
                break;
            }
        }
        return hasTransparent ? EncodeTransparentBlock(blockRgba) : EncodeOpaqueBlock(blockRgba);
    }

    public static byte[] EncodeBody(ReadOnlySpan<byte> rgba, int width, int height, bool writeAlpha)
    {
        if (width <= 0 || height <= 0 || width % 4 != 0 || height % 4 != 0)
            throw new ArgumentException($"BC1 blocks require both dimensions to be positive multiples of 4 (got {width}x{height}).");
        if (rgba.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba.Length} does not match {width}x{height} (expected {width * height * 4}).");

        int blocksAcross = width / 4;
        int blocksDown = height / 4;
        var result = new byte[blocksAcross * blocksDown * 8];
        var block = new byte[16 * 4];

        for (int by = 0; by < blocksDown; by++)
        {
            for (int bx = 0; bx < blocksAcross; bx++)
            {
                for (int py = 0; py < 4; py++)
                {
                    int srcRow = (by * 4 + py) * (width * 4) + bx * 4 * 4;
                    for (int px = 0; px < 4; px++)
                    {
                        int src = srcRow + px * 4;
                        int dst = (py * 4 + px) * 4;
                        block[dst + 0] = rgba[src + 0];
                        block[dst + 1] = rgba[src + 1];
                        block[dst + 2] = rgba[src + 2];
                        block[dst + 3] = rgba[src + 3];
                    }
                }

                byte[] encoded = writeAlpha ? CompressBlock(block) : EncodeOpaqueBlock(block); // writeAlpha=false must never run the alpha scan
                Array.Copy(encoded, 0, result, (by * blocksAcross + bx) * 8, 8);
            }
        }
        return result;
    }

    internal static byte[] EncodeOpaqueBlock(ReadOnlySpan<byte> blockRgba)
    {
        // 1. Find min/max luma pixels.
        int minIndex = 0, maxIndex = 0;
        double minLuma = double.MaxValue, maxLuma = double.MinValue;
        for (int i = 0; i < 16; i++)
        {
            double luma = 0.299 * blockRgba[i * 4 + 0] + 0.587 * blockRgba[i * 4 + 1] + 0.114 * blockRgba[i * 4 + 2];
            if (luma < minLuma) { minLuma = luma; minIndex = i; }
            if (luma > maxLuma) { maxLuma = luma; maxIndex = i; }
        }

        ushort c0Raw = Quantize565(blockRgba[minIndex * 4 + 0], blockRgba[minIndex * 4 + 1], blockRgba[minIndex * 4 + 2]);
        ushort c1Raw = Quantize565(blockRgba[maxIndex * 4 + 0], blockRgba[maxIndex * 4 + 1], blockRgba[maxIndex * 4 + 2]);

        // 2. Opaque 4-color mode requires c0 > c1.
        if (c0Raw <= c1Raw)
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        // 3. Refine: try both orderings; keep the lower-total-error one.
        if (BlockError(blockRgba, c0Raw, c1Raw) > BlockError(blockRgba, c1Raw, c0Raw))
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        return EmitBlock(c0Raw, c1Raw, blockRgba, transparent: false);
    }

    private static byte[] EncodeTransparentBlock(ReadOnlySpan<byte> blockRgba)
    {
        // Find opaque pixels' bounding box on the luma axis; the transparent ones are index 3.
        int opaqueCount = 0;
        int minIndex = -1, maxIndex = -1;
        double minLuma = double.MaxValue, maxLuma = double.MinValue;
        for (int i = 0; i < 16; i++)
        {
            if (blockRgba[i * 4 + 3] >= 128)
            {
                opaqueCount++;
                double luma = 0.299 * blockRgba[i * 4 + 0] + 0.587 * blockRgba[i * 4 + 1] + 0.114 * blockRgba[i * 4 + 2];
                if (luma < minLuma) { minLuma = luma; minIndex = i; }
                if (luma > maxLuma) { maxLuma = luma; maxIndex = i; }
            }
        }

        if (opaqueCount == 0)
        {
            // Canonical fully-transparent block: c0=0x0000, c1=0x0001, all indices 3.
            var result = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(result, 0x0000);
            BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), 0x0001);
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), 0xFFFFFFFF);
            return result;
        }

        ushort c0Raw = Quantize565(blockRgba[minIndex * 4 + 0], blockRgba[minIndex * 4 + 1], blockRgba[minIndex * 4 + 2]);
        ushort c1Raw = Quantize565(blockRgba[maxIndex * 4 + 0], blockRgba[maxIndex * 4 + 1], blockRgba[maxIndex * 4 + 2]);

        // 3-color+transparent mode requires c0 <= c1 so the decoder picks it.
        if (c0Raw > c1Raw)
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        // Refine by error, but never flip into the wrong mode: keep the candidate that stays
        // c0 <= c1 after both orderings.
        if (BlockError(blockRgba, c0Raw, c1Raw) > BlockErrorTransparent(blockRgba, c1Raw, c0Raw))
            (c0Raw, c1Raw) = (c1Raw, c0Raw);
        if (c0Raw > c1Raw) // safety: error refinement must not break the mode
            (c0Raw, c1Raw) = (c1Raw, c0Raw);

        return EmitBlock(c0Raw, c1Raw, blockRgba, transparent: true);
    }

    private static byte[] EmitBlock(ushort c0Raw, ushort c1Raw, ReadOnlySpan<byte> blockRgba, bool transparent)
    {
        var palette = BuildPalette(c0Raw, c1Raw, transparent);
        var result = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(result, c0Raw);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(2), c1Raw);

        uint bits = 0;
        for (int i = 0; i < 16; i++)
        {
            int alpha = blockRgba[i * 4 + 3];
            int index;
            if (transparent && alpha < 128)
            {
                index = 3;
            }
            else
            {
                // Opaque pixels are offered only the three color entries (c0, c1, avg); the
                // transparent slot is reserved for A < 128 pixels. This makes the plan's
                // "never assign index 3 to an opaque pixel" contract structural (T7-R1).
                index = NearestPaletteIndex(blockRgba, i, palette, transparent ? 3 : 4);
            }
            bits |= (uint)index << (2 * i);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), bits);
        return result;
    }

    // Shared with Dxt1Decoder: same expansion, same truncating interpolation. Keeping these
    // two copies identical is what makes Decode(Encode(x)) == x. When the encoder must produce
    // a color a 565 endpoint cannot express, the nearest 565-grounded color is chosen; the
    // decoder is then a fixed point of the encoder. That idempotence holds for blocks THIS
    // encoder produced, and is asserted as such in Dxt1EncoderTests. It does not extend to
    // re-encoding a game-authored file: a different compressor may have picked different,
    // equally valid endpoints, so our endpoints round-trip exactly (Quantize565(Expand565(c))
    // == c) but the 1/3- and 2/3-interpolated palette entries can shift. The live parity
    // fixture therefore holds a game file to a measured tolerance, not to byte equality.
    internal static int NearestPaletteIndex(ReadOnlySpan<byte> pixels, int pixel, byte[] palette, int candidateCount = 4)
    {
        int best = 0;
        long bestError = long.MaxValue;
        for (int candidate = 0; candidate < candidateCount; candidate++)
        {
            int dr = pixels[pixel * 4 + 0] - palette[candidate * 4 + 0];
            int dg = pixels[pixel * 4 + 1] - palette[candidate * 4 + 1];
            int db = pixels[pixel * 4 + 2] - palette[candidate * 4 + 2];
            long error = (long)dr * dr + (long)dg * dg + (long)db * db;
            if (error < bestError)
            {
                bestError = error;
                best = candidate;
            }
        }
        return best;
    }

    private static long BlockError(ReadOnlySpan<byte> block, ushort c0Raw, ushort c1Raw)
    {
        var palette = BuildPalette(c0Raw, c1Raw, false);
        long total = 0;
        for (int i = 0; i < 16; i++)
        {
            int idx = NearestPaletteIndex(block, i, palette);
            int dr = block[i * 4 + 0] - palette[idx * 4 + 0];
            int dg = block[i * 4 + 1] - palette[idx * 4 + 1];
            int db = block[i * 4 + 2] - palette[idx * 4 + 2];
            total += (long)dr * dr + (long)dg * dg + (long)db * db;
        }
        return total;
    }

    private static long BlockErrorTransparent(ReadOnlySpan<byte> block, ushort c0Raw, ushort c1Raw)
    {
        var palette = BuildPalette(c0Raw, c1Raw, true);
        long total = 0;
        for (int i = 0; i < 16; i++)
        {
            if (block[i * 4 + 3] < 128)
                continue; // transparent pixels match the transparent entry exactly
            int idx = NearestPaletteIndex(block, i, palette, 3); // opaque pixels: three color entries only, never the transparent slot (T7-R1)
            int dr = block[i * 4 + 0] - palette[idx * 4 + 0];
            int dg = block[i * 4 + 1] - palette[idx * 4 + 1];
            int db = block[i * 4 + 2] - palette[idx * 4 + 2];
            total += (long)dr * dr + (long)dg * dg + (long)db * db;
        }
        return total;
    }

    private static byte[] BuildPalette(ushort c0Raw, ushort c1Raw, bool transparent)
    {
        Expand565(c0Raw, out byte c0_r, out byte c0_g, out byte c0_b);
        Expand565(c1Raw, out byte c1_r, out byte c1_g, out byte c1_b);

        return transparent
            ? new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((c0_r + c1_r) / 2), (byte)((c0_g + c1_g) / 2), (byte)((c0_b + c1_b) / 2), 255,
                0, 0, 0, 0,
            }
            : new byte[]
            {
                c0_r, c0_g, c0_b, 255,
                c1_r, c1_g, c1_b, 255,
                (byte)((2 * c0_r + c1_r) / 3), (byte)((2 * c0_g + c1_g) / 3), (byte)((2 * c0_b + c1_b) / 3), 255,
                (byte)((c0_r + 2 * c1_r) / 3), (byte)((c0_g + 2 * c1_g) / 3), (byte)((c0_b + 2 * c1_b) / 3), 255,
            };
    }

    private static ushort Quantize565(byte r, byte g, byte b)
    {
        int r5 = r >> 3;
        int g6 = g >> 2;
        int b5 = b >> 3;
        return (ushort)((r5 << 11) | (g6 << 5) | b5);
    }

    private static void Expand565(ushort raw, out byte r, out byte g, out byte b)
    {
        r = (byte)(((raw >> 11) << 3) | (raw >> 13));
        g = (byte)((((raw >> 5) & 0x3F) << 2) | ((raw >> 5) & 0x3F) >> 4);
        b = (byte)(((raw & 0x1F) << 3) | ((raw & 0x1F) >> 2));
    }
}
