namespace Gizmo86.Core.Textures.Decoding;

// 1-byte palette indices followed by a 256xRGBA palette at the very end of the payload.
public static class BytePaletteDecoder
{
    public static int RequiredPayloadSize(int width, int height, ushort mipmaps)
    {
        // Reference GetDataSize: palette 1024 bytes plus one index byte per pixel per
        // mip level, each level halving both dimensions. Level 0 always occupies full size.
        int result = 256 * 4;
        int w = width;
        int h = height;
        // The cast picks Math.Max(int, int); without it the ushort argument makes the call ambiguous.
        for (int level = 0; level < Math.Max(1, (int)mipmaps); level++)
        {
            result += w * h;
            w /= 2;
            h /= 2;
        }
        return result;
    }

    public static void Decode(ReadOnlySpan<byte> payload, TxflHeader header, Span<byte> rgba)
    {
        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(0, "A texture with a zero dimension cannot be decoded.");
        int required = RequiredPayloadSize(header.Width, header.Height, header.Mipmaps);
        if (payload.Length < required)
            throw new TxflException(0, $"A BytePalette texture needs {required} payload bytes (including the 1024-byte tail palette) but only {payload.Length} were provided.");

        var palette = new byte[256 * 4];
        payload.Slice(payload.Length - 256 * 4, 256 * 4).CopyTo(palette);

        int pixelCount = header.Width * header.Height;
        MortonTable table = Morton.BuildTable(header.Width, header.Height);
        for (int y = 0; y < header.Height; y++)
        {
            for (int x = 0; x < header.Width; x++)
            {
                int morton = table.RowBases[y] | table.ColumnBases[x];
                // Some shapes (wider than tall, non-power-of-two squares, never seen in shipped
                // data) produce a Z-order span >= pixel count, so an offset can land outside the
                // level-0 index stream; fail cleanly instead of reading into the tail palette.
                if (morton >= pixelCount)
                    throw new TxflException(0, $"BytePalette texture {header.Name} has dimensions {header.Width}x{header.Height} that exceed the Z-order mapping.");
                int index = payload[morton]; // level-0 index stream
                int paletteOffset = index * 4;
                int dst = (y * header.Width + x) * 4;
                rgba[dst + 0] = palette[paletteOffset + 0];
                rgba[dst + 1] = palette[paletteOffset + 1];
                rgba[dst + 2] = palette[paletteOffset + 2];
                rgba[dst + 3] = palette[paletteOffset + 3];
            }
        }
    }
}
