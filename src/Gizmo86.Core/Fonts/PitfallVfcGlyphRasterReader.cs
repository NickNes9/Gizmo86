using System.Buffers.Binary;

namespace Gizmo86.Core.Fonts;

/// <summary>
/// Reads the named embedded raster previews from the one Pitfall-Regular.vfc layout
/// measured during research. This is intentionally not a general FontLab VFC reader.
/// </summary>
public static class PitfallVfcGlyphRasterReader
{
    private static readonly byte[] KnownPrefix = Convert.FromHexString(
        "0000000882FF0005C2F87678FB898B7B937E6D78947A6D79947A6D796FFFFFBAC000FB7AFDA4F833");
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private const int MaximumGlyphNameBytes = 64;
    private const int MaximumPngChunkBytes = 32 * 1024 * 1024;
    private const int MaximumImageDimension = 16_384;

    public sealed record GlyphRaster(int Index, string Name, int? Width, int? Height, byte[]? PngBytes);
    public sealed record GlyphSet(string Profile, IReadOnlyList<GlyphRaster> Glyphs, int ImageCount);

    public static bool TryRead(ReadOnlyMemory<byte> source, out GlyphSet? glyphSet, out string error)
    {
        glyphSet = null;
        ReadOnlySpan<byte> data = source.Span;
        if (data.Length < KnownPrefix.Length + 4 || !data[..KnownPrefix.Length].SequenceEqual(KnownPrefix))
        {
            error = "Unsupported font file layout. No data was extracted; this command only supports the measured Pitfall-Regular raster-preview layout.";
            return false;
        }

        var names = new List<string>();
        int offset = KnownPrefix.Length;
        while (offset < data.Length && !StartsWith(data, offset, PngSignature))
        {
            if (offset + 4 > data.Length) break;
            uint rawLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4));
            if (rawLength is 0 or > MaximumGlyphNameBytes) break;
            int nameLength = (int)rawLength;
            if (offset + 4 + nameLength > data.Length) break;
            ReadOnlySpan<byte> encodedName = data.Slice(offset + 4, nameLength);
            if (!IsPrintableAsciiName(encodedName)) break;
            names.Add(System.Text.Encoding.ASCII.GetString(encodedName));
            offset += 4 + nameLength;
        }

        if (names.Count < 2 || !TryFind(data, PngSignature, offset, out int firstPngStart))
        {
            error = "The known header was present, but its glyph-name table did not match the supported layout. No data was extracted.";
            return false;
        }

        var images = new List<(int Start, int End, int Width, int Height)>();
        int searchAt = firstPngStart;
        while (TryFind(data, PngSignature, searchAt, out int pngStart))
        {
            if (!TryReadPng(data, pngStart, out int pngEnd, out int width, out int height))
            {
                error = $"An embedded PNG at byte offset 0x{pngStart:X} failed chunk or CRC validation. No data was extracted.";
                return false;
            }
            images.Add((pngStart, pngEnd, width, height));
            searchAt = pngEnd;
        }

        if (images.Count != names.Count - 1)
        {
            error = $"The supported layout requires one embedded raster for each name except the final placeholder; found {names.Count} names and {images.Count} PNGs. No data was extracted.";
            return false;
        }

        var glyphs = new List<GlyphRaster>(names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            if (i == images.Count)
            {
                glyphs.Add(new(i, names[i], null, null, null));
                continue;
            }

            var image = images[i];
            glyphs.Add(new(i, names[i], image.Width, image.Height,
                data.Slice(image.Start, image.End - image.Start).ToArray()));
        }

        glyphSet = new GlyphSet("Pitfall-Regular embedded glyph rasters v1", glyphs, images.Count);
        error = string.Empty;
        return true;
    }

    private static bool IsPrintableAsciiName(ReadOnlySpan<byte> value)
    {
        foreach (byte b in value)
            if (b < 0x21 || b > 0x7E || b is (byte)'/' or (byte)'\\') return false;
        return true;
    }

    private static bool TryReadPng(ReadOnlySpan<byte> data, int start, out int end, out int width, out int height)
    {
        end = start;
        width = 0;
        height = 0;
        if (!StartsWith(data, start, PngSignature)) return false;

        int cursor = start + PngSignature.Length;
        bool hasHeader = false, hasData = false;
        while (cursor + 12 <= data.Length)
        {
            uint rawLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(cursor, 4));
            if (rawLength > MaximumPngChunkBytes || rawLength > int.MaxValue) return false;
            int chunkLength = (int)rawLength;
            long chunkEndLong = (long)cursor + 12 + chunkLength;
            if (chunkEndLong > data.Length) return false;
            int chunkEnd = (int)chunkEndLong;
            ReadOnlySpan<byte> type = data.Slice(cursor + 4, 4);
            ReadOnlySpan<byte> payload = data.Slice(cursor + 8, chunkLength);
            uint expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(cursor + 8 + chunkLength, 4));
            if (PngCrc(type, payload) != expectedCrc) return false;
            for (int i = 0; i < type.Length; i++)
                if (!((type[i] >= (byte)'A' && type[i] <= (byte)'Z') || (type[i] >= (byte)'a' && type[i] <= (byte)'z')))
                    return false;

            if (!hasHeader)
            {
                if (!type.SequenceEqual("IHDR"u8) || chunkLength != 13) return false;
                uint rawWidth = BinaryPrimitives.ReadUInt32BigEndian(payload);
                uint rawHeight = BinaryPrimitives.ReadUInt32BigEndian(payload[4..]);
                if (rawWidth is 0 or > MaximumImageDimension || rawHeight is 0 or > MaximumImageDimension) return false;
                width = (int)rawWidth;
                height = (int)rawHeight;
                hasHeader = true;
            }
            else if (type.SequenceEqual("IHDR"u8)) return false;

            if (type.SequenceEqual("IDAT"u8)) hasData = true;
            if (type.SequenceEqual("IEND"u8))
            {
                if (chunkLength != 0 || !hasHeader || !hasData) return false;
                end = chunkEnd;
                return true;
            }

            cursor = chunkEnd;
        }
        return false;
    }

    private static uint PngCrc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        uint crc = 0xFFFF_FFFF;
        foreach (byte value in type) crc = UpdateCrc(crc, value);
        foreach (byte value in payload) crc = UpdateCrc(crc, value);
        return ~crc;
    }

    private static uint UpdateCrc(uint crc, byte value)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB8_8320 : crc >> 1;
        return crc;
    }

    private static bool StartsWith(ReadOnlySpan<byte> data, int offset, ReadOnlySpan<byte> value) =>
        offset >= 0 && offset + value.Length <= data.Length && data.Slice(offset, value.Length).SequenceEqual(value);

    private static bool TryFind(ReadOnlySpan<byte> data, ReadOnlySpan<byte> value, int start, out int index)
    {
        int relative = data[start..].IndexOf(value);
        index = relative < 0 ? -1 : start + relative;
        return relative >= 0;
    }
}
