namespace Gizmo86.Core.Textures.Decoding;

/// <summary>Decoders for the three Sony TXFL formats used by the PlayStation 2 edition.</summary>
public static class SonyTextureDecoder
{
    private const int Palette4Bytes = 16 * 4;
    private const int Palette8Bytes = 256 * 4;

    public static void DecodePalette8(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        int pixelCount = CheckedPixelCount(header);
        int indexBytes = IndexedMipChainBytes(header, 1);
        RequirePayload(payload, checked(indexBytes + Palette8Bytes), "SonyPalette8");
        ReadOnlySpan<byte> palette = payload[^Palette8Bytes..];

        for (int i = 0; i < pixelCount; i++)
        {
            int paletteOffset = payload[i] * 4;
            WritePixel(palette.Slice(paletteOffset, 4), rgba, i);
        }
    }

    public static void DecodePalette4(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        int pixelCount = CheckedPixelCount(header);
        int indexBytes = IndexedMipChainBytes(header, 2);
        RequirePayload(payload, checked(indexBytes + Palette4Bytes), "SonyPalette4");
        ReadOnlySpan<byte> palette = payload[^Palette4Bytes..];

        for (int i = 0; i < pixelCount; i++)
        {
            byte packed = payload[i >> 1];
            int paletteIndex = (i & 1) == 0 ? packed & 0x0F : packed >> 4;
            int paletteOffset = paletteIndex * 4;
            WritePixel(palette.Slice(paletteOffset, 4), rgba, i);
        }
    }

    public static void DecodeRgba32(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        int pixelCount = CheckedPixelCount(header);
        int required = checked(pixelCount * 4);
        RequirePayload(payload, required, "SonyRGBA32");

        payload[..required].CopyTo(rgba);
        for (int i = 3; i < required; i += 4)
            rgba[i] = ExpandSonyAlpha(rgba[i]);
    }

    private static int CheckedPixelCount(TxflHeader header)
    {
        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(0, "A texture with a zero dimension cannot be decoded.");
        return checked(header.Width * header.Height);
    }

    // The PS2 palette lives at the payload tail. Mip levels precede it; only the base
    // level is rendered by Gizmo, but all declared index levels are included in the offset.
    private static int IndexedMipChainBytes(TxflHeader header, int pixelsPerByte)
    {
        int levels = Math.Max(1, (int)header.Mipmaps);
        int width = header.Width;
        int height = header.Height;
        int total = 0;
        for (int level = 0; level < levels; level++)
        {
            int pixels = checked(width * height);
            total = checked(total + (pixels + pixelsPerByte - 1) / pixelsPerByte);
            width /= 2;
            height /= 2;
        }
        return total;
    }

    private static void RequirePayload(ReadOnlySpan<byte> payload, int required, string format)
    {
        if (payload.Length < required)
            throw new TxflException(0, $"A {format} texture needs at least {required} payload bytes but only {payload.Length} were provided.");
    }

    private static void WritePixel(ReadOnlySpan<byte> paletteEntry, Span<byte> rgba, int pixelIndex)
    {
        int offset = pixelIndex * 4;
        rgba[offset] = paletteEntry[0];
        rgba[offset + 1] = paletteEntry[1];
        rgba[offset + 2] = paletteEntry[2];
        rgba[offset + 3] = ExpandSonyAlpha(paletteEntry[3]);
    }

    // PS2 alpha is a 0..0x80 coverage value; 0x80 is opaque.
    private static byte ExpandSonyAlpha(byte alpha) => (byte)Math.Min(255, alpha * 255 / 0x80);
}
