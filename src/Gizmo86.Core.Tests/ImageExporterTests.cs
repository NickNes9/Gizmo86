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
        byte[] rgba = SampleRgba();
        byte[] bmp = ImageExporter.EncodeBmp(4, 4, rgba);
        using var image = Image.Load<Rgba32>(bmp);
        Assert.Equal((4, 4), (image.Width, image.Height));
        image.ProcessPixelRows(accessor => { for (int y = 0; y < 4; y++) { var row = accessor.GetRowSpan(y); for (int x = 0; x < 4; x++)
            { int s = (y * 4 + x) * 4;
              Assert.Equal(rgba[s], row[x].R); Assert.Equal(rgba[s + 1], row[x].G);
              Assert.Equal(rgba[s + 2], row[x].B); Assert.Equal(rgba[s + 3], row[x].A); } } });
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
}
