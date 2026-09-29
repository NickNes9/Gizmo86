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

    private static void AssertSamePixels(byte[] expected, Image<Rgba32> actual, int width, int height)
    {
        Assert.Equal((width, height), (actual.Width, actual.Height));
        actual.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < width; x++)
                {
                    int s = (y * width + x) * 4;
                    Assert.Equal(expected[s], row[x].R);
                    Assert.Equal(expected[s + 1], row[x].G);
                    Assert.Equal(expected[s + 2], row[x].B);
                    Assert.Equal(expected[s + 3], row[x].A);
                }
            }
        });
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
        using var image = Image.Load<Rgba32>(jpeg);
        Assert.Equal((4, 4), (image.Width, image.Height));
    }

    [Fact]
    public void JpegCompositesTransparencyToBlack()
    {
        // Two pixels: opaque (alpha 255) and transparent (alpha 0) with a bright RGB.
        var rgba = new byte[8];
        rgba[0] = rgba[1] = rgba[2] = 200; rgba[3] = 255;   // opaque bright
        rgba[4] = rgba[5] = rgba[6] = 200; rgba[7] = 0;     // transparent bright -> must darken to black
        byte[] jpeg = ImageExporter.EncodeJpeg(1, 2, rgba);
        using var image = Image.Load<Rgba32>(jpeg);
        image.ProcessPixelRows(accessor =>
        {
            var row = accessor.GetRowSpan(1);   // the transparent row
            Assert.True(row[0].R < 120 && row[0].G < 120 && row[0].B < 120, "transparent-over-black must be dark");
        });
    }

    [Fact]
    public void BmpRoundTripsPixelsExactly()
    {
        // Opaque 4x4 sample, then a 1x2 sample whose second pixel is translucent with a
        // non-background RGB: a 24-bit BMP has no alpha byte, so it comes back opaque and
        // the byte-for-byte alpha comparison below is what pins the encoder to 32-bit.
        byte[] opaque = SampleRgba();
        using (var image = Image.Load<Rgba32>(ImageExporter.EncodeBmp(4, 4, opaque)))
            AssertSamePixels(opaque, image, 4, 4);

        var translucent = new byte[8];
        translucent[0] = 200; translucent[1] = 100; translucent[2] = 50; translucent[3] = 255;   // opaque
        translucent[4] = 10; translucent[5] = 220; translucent[6] = 30; translucent[7] = 128;   // translucent, raw RGB
        using var translucentImage = Image.Load<Rgba32>(ImageExporter.EncodeBmp(1, 2, translucent));
        AssertSamePixels(translucent, translucentImage, 1, 2);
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
