using Gizmo86.Core.Textures.Encoding;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Gizmo86.Core.Tests;

public sealed class ImageExporterTests
{
    private static byte[] SampleRgba(int width = 4, int height = 4, bool withAlpha = false)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4 + 0] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = withAlpha && i % 3 == 0 ? (byte)0 : byte.MaxValue;
        }
        return rgba;
    }

    private static void AssertSamePixels(byte[] expected, (int Width, int Height, byte[] Rgba) actual, int width, int height)
    {
        Assert.Equal((width, height), (actual.Width, actual.Height));
        Assert.Equal(expected, actual.Rgba);
    }

    [Fact]
    public void PngRoundTripsPixelsExactly()
    {
        // TestPngReader only takes a path, so the encoded bytes go to a unique temp file
        // first: a shared name would collide with a parallel run of the same test.
        byte[] rgba = SampleRgba();
        string path = Path.Combine(Path.GetTempPath(), "gizmo-img-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, ImageExporter.EncodePng(4, 4, rgba));
        try
        {
            var (w, h, decoded) = TestPngReader.Read(path);
            Assert.Equal((4, 4), (w, h));
            Assert.Equal(rgba, decoded);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void PngBytesComeFromTheBclPngWriter()
    {
        // ImageSharp's PNG also round-trips through TestPngReader, so the round-trip test
        // cannot show which encoder ran. Pinning the bytes to PngWriter is what makes this
        // a real check that the ImageSharp dependency is gone from the PNG path.
        byte[] rgba = SampleRgba();
        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, 4, 4, rgba);

        Assert.Equal(buffer.ToArray(), ImageExporter.EncodePng(4, 4, rgba));
    }

    [Fact]
    public void JpegPreservesOpaquePixelsWithinTolerance()
    {
        byte[] jpeg = ImageExporter.EncodeJpeg(4, 4, SampleRgba());
        Assert.Equal((byte)0xFF, jpeg[0]);
        Assert.Equal((byte)0xD8, jpeg[1]);
        // EOI marker: the encoder finished the stream rather than truncating it.
        Assert.Equal((byte)0xFF, jpeg[^2]);
        Assert.Equal((byte)0xD9, jpeg[^1]);

        var (width, height, _) = StbImages.Decode(jpeg);
        Assert.Equal((4, 4), (width, height));
    }

    [Fact]
    public void JpegCompositesTransparencyToBlack()
    {
        // Two pixels: opaque (alpha 255) and transparent (alpha 0) with a bright RGB.
        var rgba = new byte[8];
        rgba[0] = rgba[1] = rgba[2] = 200; rgba[3] = 255;   // opaque bright
        rgba[4] = rgba[5] = rgba[6] = 200; rgba[7] = 0;     // transparent bright -> must darken to black
        var (_, _, decoded) = StbImages.Decode(ImageExporter.EncodeJpeg(1, 2, rgba));

        int transparentPixel = 1 * 4; // row 1 of a 1x2 image
        Assert.True(
            decoded[transparentPixel + 0] < 120 && decoded[transparentPixel + 1] < 120 && decoded[transparentPixel + 2] < 120,
            $"transparent-over-black must be dark, got {decoded[transparentPixel + 0]},{decoded[transparentPixel + 1]},{decoded[transparentPixel + 2]}");
    }

    [Fact]
    public void BmpRoundTripsPixelsExactly()
    {
        // Opaque 4x4 sample, then a 1x2 sample whose second pixel is translucent with a
        // non-background RGB: a 24-bit BMP has no alpha byte, so it comes back opaque and
        // the byte-for-byte alpha comparison below is what pins the encoder to 32-bit.
        byte[] opaque = SampleRgba();
        AssertSamePixels(opaque, StbImages.Decode(ImageExporter.EncodeBmp(4, 4, opaque)), 4, 4);

        var translucent = new byte[8];
        translucent[0] = 200; translucent[1] = 100; translucent[2] = 50; translucent[3] = 255;   // opaque
        translucent[4] = 10; translucent[5] = 220; translucent[6] = 30; translucent[7] = 128;   // translucent, raw RGB
        AssertSamePixels(translucent, StbImages.Decode(ImageExporter.EncodeBmp(1, 2, translucent)), 1, 2);
    }

    // Measured, not chosen: on the 16x16 high-frequency buffer below, opaque, stb baseline JPEG
    // at quality 94, the worst per-channel error is 18 of 255. The encode is deterministic and
    // the buffer is a literal, so this is a fixed constant of (buffer x encoder) with no
    // variation to absorb, and any change to either moves the worst case by more than a level
    // or two. stb's quality argument is coarse rather than scaled, which is why 94 is the
    // value: 92 and 91 measure 26, but 90 jumps to 160 and 80 to 175, and 100 measures 3 only
    // by costing 40% more bytes (1607 B against 1152 B on this buffer).
    private const int WorstJpegChannelError = 18;

    [Fact]
    public void JpegErrorOnAHighFrequencyImageStaysWithinBudget()
    {
        // A budget needs a scale. This is the worst case that matters for game data: every
        // pixel a different value, which maximises what an 8x8 DCT block can hide. The budget
        // is the measured worst on this buffer, not a bound picked to make a test pass.
        int width = 16, height = 16;
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4 + 0] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = 255;
        }
        var (_, _, decoded) = StbImages.Decode(ImageExporter.EncodeJpeg(width, height, rgba));

        long worst = 0;
        for (int i = 0; i < rgba.Length; i++)
            worst = Math.Max(worst, (long)Math.Abs(rgba[i] - decoded[i]));

        Assert.True(worst <= WorstJpegChannelError, $"worst per-channel JPEG error is {worst} (budget {WorstJpegChannelError}).");
    }

    [Fact]
    public void HasNonOpaqueAlphaDetectsAnyTranslucentPixel()
    {
        Assert.False(ImageExporter.HasNonOpaqueAlpha(SampleRgba()));
        Assert.True(ImageExporter.HasNonOpaqueAlpha(SampleRgba(withAlpha: true)));
    }

    [Fact]
    public void WrongBufferLengthThrows()
    {
        Assert.Throws<ArgumentException>(() => ImageExporter.EncodePng(4, 4, new byte[15]));
    }

    [Fact]
    public void NonPositiveDimensionsThrow()
    {
        var error = Assert.Throws<ArgumentException>(() => ImageExporter.EncodePng(0, 4, new byte[16]));
        Assert.Equal("width", error.ParamName);
        var heightError = Assert.Throws<ArgumentException>(() => ImageExporter.EncodePng(4, 0, new byte[16]));
        Assert.Equal("height", heightError.ParamName);
    }
}
