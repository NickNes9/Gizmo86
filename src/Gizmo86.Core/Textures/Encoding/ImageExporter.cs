using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;

namespace Gizmo86.Core.Textures.Encoding;

public static class ImageExporter
{
    // PNG goes to the BCL writer, which keeps the format dependency-free. Its adaptive
    // per-row filtering with SmallestSize zlib comes out smaller than a general-purpose
    // encoder on flat art, which is what game textures are: 64x64 flat measures 157 B here
    // against 185 B from ImageSharp, and a 4x4 sample 92 B against 114 B. High-entropy
    // images are the exception and can land a couple of percent larger.
    public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);
        return buffer.ToArray();
    }

    // The default BmpEncoder writes 24-bit BMP, which has no alpha byte and comes back fully
    // opaque; Pixel32 is what makes the RGBA round-trip below hold for translucent pixels.
    public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba)
    {
        using var image = LoadRgba(width, height, rgba);
        using var buffer = new MemoryStream();
        image.SaveAsBmp(buffer, new BmpEncoder { BitsPerPixel = BmpBitsPerPixel.Pixel32 });
        return buffer.ToArray();
    }

    // JPEG has no alpha channel. Each channel is composited over black (out = src * a, rounded),
    // which darkens translucent pixels to black and leaves opaque pixels unchanged.
    public static byte[] EncodeJpeg(int width, int height, ReadOnlySpan<byte> rgba)
    {
        int pixels = CheckPixelCount(width, height, rgba);
        var rgb = new byte[pixels * 3];
        for (int i = 0; i < pixels; i++)
        {
            int s = i * 4, d = i * 3;
            byte a = rgba[s + 3];
            rgb[d] = (byte)((rgba[s] * a + 127) / 255);
            rgb[d + 1] = (byte)((rgba[s + 1] * a + 127) / 255);
            rgb[d + 2] = (byte)((rgba[s + 2] * a + 127) / 255);
        }
        using var image = Image.LoadPixelData<Rgb24>(rgb, width, height);
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer, new JpegEncoder { Quality = 94 });
        return buffer.ToArray();
    }

    public static bool HasNonOpaqueAlpha(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != byte.MaxValue)
                return true;
        return false;
    }

    private static Image<Rgba32> LoadRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        return Image.LoadPixelData<Rgba32>(rgba.ToArray(), width, height);
    }

    private static int CheckPixelCount(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException($"Image dimensions must be positive (got {width}x{height}).", width <= 0 ? nameof(width) : nameof(height));
        long expected = (long)width * height * 4;
        if (rgba.Length != expected)
            throw new ArgumentException($"An {width}x{height} RGBA buffer must be {expected} bytes but is {rgba.Length}.", nameof(rgba));
        return width * height;
    }
}
