using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Gizmo86.Core.Fonts;

namespace Gizmo86.Core.Tests;

public class PitfallVfcGlyphRasterReaderTests
{
    private static readonly byte[] KnownPrefix = Convert.FromHexString(
        "0000000882FF0005C2F87678FB898B7B937E6D78947A6D79947A6D796FFFFFBAC000FB7AFDA4F833");

    [Fact]
    public void ReadsNamedRastersAndReportsTheUnmatchedFinalGlyph()
    {
        byte[] png = OnePixelPng();
        byte[] source = Sample(".notdef", "A", png);

        bool supported = PitfallVfcGlyphRasterReader.TryRead(source, out var glyphSet, out string error);

        Assert.True(supported, error);
        Assert.NotNull(glyphSet);
        Assert.Equal(2, glyphSet.Glyphs.Count);
        Assert.Equal(1, glyphSet.ImageCount);
        Assert.Equal(".notdef", glyphSet.Glyphs[0].Name);
        Assert.Equal(png, glyphSet.Glyphs[0].PngBytes);
        Assert.Equal((1, 1), (glyphSet.Glyphs[0].Width, glyphSet.Glyphs[0].Height));
        Assert.Equal("A", glyphSet.Glyphs[1].Name);
        Assert.Null(glyphSet.Glyphs[1].PngBytes);
    }

    [Fact]
    public void RejectsAnEmbeddedPngWithBadCrcWithoutReturningPartialResults()
    {
        byte[] png = OnePixelPng();
        png[^5] ^= 0x20;
        byte[] source = Sample(".notdef", "A", png);

        bool supported = PitfallVfcGlyphRasterReader.TryRead(source, out var glyphSet, out string error);

        Assert.False(supported);
        Assert.Null(glyphSet);
        Assert.Contains("CRC validation", error);
    }

    [Fact]
    public void RefusesFilesOutsideTheMeasuredHeaderProfile()
    {
        bool supported = PitfallVfcGlyphRasterReader.TryRead(new byte[128], out var glyphSet, out string error);

        Assert.False(supported);
        Assert.Null(glyphSet);
        Assert.Contains("Unsupported font file layout", error);
    }

    private static byte[] Sample(string firstName, string finalName, byte[] png)
    {
        using var stream = new MemoryStream();
        stream.Write(KnownPrefix);
        WriteName(stream, firstName);
        WriteName(stream, finalName);
        stream.Write(png);
        return stream.ToArray();
    }

    private static void WriteName(Stream stream, string name)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(name);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)bytes.Length);
        stream.Write(length);
        stream.Write(bytes);
    }

    private static byte[] OnePixelPng()
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        byte[] header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header, 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 1);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(png, "IHDR", header);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write([0, 0, 0, 0, 0]);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream png, string name, byte[] payload)
    {
        byte[] type = Encoding.ASCII.GetBytes(name);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
        png.Write(length);
        png.Write(type);
        png.Write(payload);
        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(type, payload));
        png.Write(crc);
    }

    private static uint Crc(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        uint crc = 0xFFFF_FFFF;
        foreach (byte value in type) crc = Update(crc, value);
        foreach (byte value in payload) crc = Update(crc, value);
        return ~crc;
    }

    private static uint Update(uint crc, byte value)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB8_8320 : crc >> 1;
        return crc;
    }
}
