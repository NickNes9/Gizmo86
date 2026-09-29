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
    public void JpegEncodesAStreamStbCanDecode()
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
        // Three pixels: opaque (alpha 255), fully transparent (alpha 0) with a bright RGB, and
        // half-transparent (alpha 128) with a bright RGB. The third pins that a partially
        // translucent pixel is composited over black rather than left at full brightness or
        // filled with a background colour. It cannot pin the +127 rounding constant itself:
        // 200*128/255 is 100.39 and (200*128+127)/255 is 100.89, both of which truncate to the
        // same byte, and no tolerance separates one level of difference under JPEG noise.
        var rgba = new byte[12];
        rgba[0] = rgba[1] = rgba[2] = 200; rgba[3] = 255;   // opaque bright
        rgba[4] = rgba[5] = rgba[6] = 200; rgba[7] = 0;     // transparent bright -> black
        rgba[8] = rgba[9] = rgba[10] = 200; rgba[11] = 128; // half -> 200*128/255 ~ 100
        var (_, _, decoded) = StbImages.Decode(ImageExporter.EncodeJpeg(1, 3, rgba));

        int transparentPixel = 1 * 4; // row 1
        Assert.True(
            decoded[transparentPixel + 0] < 120 && decoded[transparentPixel + 1] < 120 && decoded[transparentPixel + 2] < 120,
            $"transparent-over-black must be dark, got {decoded[transparentPixel + 0]},{decoded[transparentPixel + 1]},{decoded[transparentPixel + 2]}");

        int halfPixel = 2 * 4; // row 2
        // Well below the untouched 200, so "composited over black" is what is pinned; the
        // exact level is JPEG-lossy and is not what this fact is for.
        Assert.True(
            decoded[halfPixel + 0] < 150,
            $"half-transparent 200 should composite well below its full brightness, got {decoded[halfPixel + 0]}.");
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

    // Measured on the 16x16 high-frequency buffer above, opaque, stb baseline JPEG at
    // quality 94, worst per-channel delta. It doubles as the guard against a lower quality:
    // the error is 22 at 93, 26 at 92/91 and 160 at 90, where stb drops to 4:2:0 chroma
    // subsampling (stb_image_write.h, quality <= 90). Any literal below 94 fails this fact.
    private const int WorstJpegChannelError = 18;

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
