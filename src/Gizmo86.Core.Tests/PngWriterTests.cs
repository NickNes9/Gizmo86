using System.Buffers.Binary;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class PngWriterTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "gizmo86-png-" + Guid.NewGuid().ToString("N"));

    public PngWriterTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string PathFor(string name) => Path.Combine(_tempRoot, name);

    [Fact]
    public void RoundTripsRgbaPixelsThroughTestPngReader()
    {
        int width = 7, height = 5;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 31); // deterministic, exercises every byte value pattern

        string path = PathFor("roundtrip.png");
        PngWriter.WritePng(path, width, height, rgba);

        var (actualWidth, actualHeight, decoded) = TestPngReader.Read(path);
        Assert.Equal(width, actualWidth);
        Assert.Equal(height, actualHeight);
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void PreservesAlpha()
    {
        int width = 4, height = 4;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4 + 0] = 10;
            rgba[i * 4 + 1] = 20;
            rgba[i * 4 + 2] = 30;
            rgba[i * 4 + 3] = (byte)(i * 17); // varied, including 0 and 255
        }

        string path = PathFor("alpha.png");
        PngWriter.WritePng(path, width, height, rgba);

        var (_, _, decoded) = TestPngReader.Read(path);
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void WritesAValidSignatureAndIhdrDimensions()
    {
        int width = 2, height = 3;
        byte[] rgba = new byte[width * height * 4];
        string path = PathFor("sig.png");

        PngWriter.WritePng(path, width, height, rgba);

        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes.AsSpan(0, 8).ToArray());
        // IHDR is the first chunk, length 13.
        Assert.Equal(new byte[] { 0, 0, 0, 13 }, bytes.AsSpan(8, 4).ToArray());
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(bytes, 12, 4));
    }

    [Fact]
    public void EveryChunkCarriesTheStandardPngCrcAndIendIsTheKnownConstant()
    {
        int width = 9, height = 11;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 7);
        string path = PathFor("crc.png");
        PngWriter.WritePng(path, width, height, rgba);

        byte[] bytes = File.ReadAllBytes(path);

        // The IEND chunk is always length 4 (type) + 4 (crc), and its CRC is the
        // well-known PNG constant for an empty payload.
        uint storedIendCrc = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(bytes.Length - 4));
        Assert.Equal(0xAE426082u, storedIendCrc);

        // Every chunk's stored CRC, including IDAT (whose data is a zlib stream), must
        // match a CRC-32 computed over its type and data only.
        int position = 8; // past the signature
        while (position < bytes.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position));
            int dataStart = position + 8;
            int chunkEnd = dataStart + (int)length + 4;
            if (chunkEnd > bytes.Length)
                throw new Xunit.Sdk.XunitException($"Chunk overruns the file at offset {position}.");
            uint stored = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(chunkEnd - 4));
            Assert.Equal(Crc32Over(bytes.AsSpan(position + 4, 4 + (int)length)), stored);
            position = chunkEnd;
        }
    }

    [Fact]
    public void RejectsABufferWhoseLengthDoesNotMatchTheDimensions()
    {
        var error = Assert.Throws<ArgumentException>(() => PngWriter.WritePng(PathFor("x.png"), 4, 4, new byte[15]));
        Assert.Contains("15", error.Message, StringComparison.Ordinal);
        Assert.Contains("4x4", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OverwritesAnExistingExplicitlyNamedOutput()
    {
        int width = 1, height = 1;
        string path = PathFor("exists.png");
        File.WriteAllText(path, "sentinel not a png");

        PngWriter.WritePng(path, width, height, new byte[width * height * 4]);

        var (actualWidth, actualHeight, _) = TestPngReader.Read(path);
        Assert.Equal(1, actualWidth);
        Assert.Equal(1, actualHeight);
    }

    [Fact]
    public void StreamOverloadProducesTheSameBytesAsThePathOverload()
    {
        int width = 6, height = 4;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 17);

        // The path overload writes the reference file first: reading it before the write
        // throws FileNotFoundException, which would fail the fact for the wrong reason.
        string path = PathFor("stream.png");
        PngWriter.WritePng(path, width, height, rgba);

        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);

        Assert.Equal(File.ReadAllBytes(path), buffer.ToArray());
    }

    [Fact]
    public void ARejectedCallLeavesAnExistingFileUntouched()
    {
        // FileMode.Create truncates, so the argument checks have to run before the file is
        // opened. Without this, a bad call to a path that already holds a good PNG destroys it
        // and then throws.
        string path = PathFor("existing.png");
        PngWriter.WritePng(path, 2, 2, new byte[2 * 2 * 4]);
        byte[] before = File.ReadAllBytes(path);
        Assert.NotEmpty(before);

        Assert.Throws<ArgumentOutOfRangeException>(() => PngWriter.WritePng(path, 0, 2, new byte[0]));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void RejectsANullTargetOnEitherOverload()
    {
        // A bare null is ambiguous between the two overloads, so each cast picks the one under test.
        Assert.Throws<ArgumentNullException>("path", () => PngWriter.WritePng((string)null!, 2, 2, new byte[16]));
        Assert.Throws<ArgumentNullException>("destination", () => PngWriter.WritePng((Stream)null!, 2, 2, new byte[16]));
    }

    [Fact]
    public void StreamOverloadLeavesTheStreamOpenAndWritesAtTheCurrentPosition()
    {
        using var buffer = new MemoryStream();
        buffer.WriteByte(0x7E); // a sentinel the writer must not clobber

        PngWriter.WritePng(buffer, 1, 1, new byte[4]);

        Assert.True(buffer.CanWrite, "the writer must not close a stream it was handed");
        byte[] bytes = buffer.ToArray();
        Assert.Equal(0x7E, bytes[0]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, bytes.AsSpan(1, 4).ToArray());
    }

    [Fact]
    public void EncodeReturnsTheSameBytesAsWritingToAStream()
    {
        int width = 6, height = 4;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 17);

        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);

        Assert.Equal(buffer.ToArray(), PngWriter.Encode(width, height, rgba));
    }

    [Fact]
    public void EncodeRejectsBadArguments()
    {
        // The argument contract has to survive the move, and the height case matters
        // separately from the width case: ValidateArguments picks which of the two to name
        // in ParamName, and only the width half is covered elsewhere in this file.
        Assert.Throws<ArgumentOutOfRangeException>("width", () => PngWriter.Encode(0, 4, new byte[16]));
        Assert.Throws<ArgumentOutOfRangeException>("height", () => PngWriter.Encode(4, 0, new byte[16]));
        Assert.Throws<ArgumentException>(() => PngWriter.Encode(4, 4, new byte[15]));
    }

    private static uint Crc32Over(ReadOnlySpan<byte> data)
    {
        uint value = 0xFFFFFFFF;
        foreach (byte item in data)
        {
            value ^= item;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
        }
        return value ^ 0xFFFFFFFF;
    }
}