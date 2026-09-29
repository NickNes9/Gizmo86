using StbImageWriteSharp;

namespace Gizmo86.Core.Textures.Encoding;

public static class ImageExporter
{
    // PNG goes to the BCL writer, which keeps the format dependency-free. Its adaptive
    // per-row filtering with SmallestSize zlib squeezes low-entropy images hard: a 64x64
    // buffer of one constant colour encodes to 157 B and a 4x4 one to 78 B, from 16,384 and
    // 64 B of RGBA. SmallestSize costs about 3.3x Optimal on the zlib pass alone to gain
    // 1.07% over the 1,703 textures this tool exports; both figures are measured in
    // docs/formats/txfl.md.
    public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);
        return buffer.ToArray();
    }

    // 4 components is what gets a 32bpp BI_BITFIELDS BMP with a real alpha mask. Handing stb
    // 3 components produces a 24-bit BMP, which has no alpha byte and comes back fully opaque.
    public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        using var buffer = new MemoryStream();
        new ImageWriter().WriteBmp(rgba.ToArray(), width, height, ColorComponents.RedGreenBlueAlpha, buffer);
        return buffer.ToArray();
    }

    // JPEG has no alpha channel. Each channel is composited over black (out = src * a, rounded),
    // which darkens translucent pixels to black and leaves opaque pixels unchanged. The composite
    // happens here rather than by handing stb 4 components, so the pre-multiplication is ours and
    // the encoder only ever sees 3.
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
        // 94 is the same quality the ImageSharp path used, and it stays above stb's 90 boundary:
        // stb_image_write.h switches to 4:2:0 chroma subsampling at quality <= 90 (the SOF sampling
        // byte reads 0x22), which is what makes the error jump. The quantisation table is scaled
        // either way, so the lever is staying in 4:4:4, not a "high quality table". Measured worst
        // per channel on a 16x16 high-frequency buffer: 94->18, 95->15, 92->26, 90->160.
        using var buffer = new MemoryStream();
        new ImageWriter().WriteJpg(rgb, width, height, ColorComponents.RedGreenBlue, buffer, 94);
        return buffer.ToArray();
    }

    public static bool HasNonOpaqueAlpha(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != byte.MaxValue)
                return true;
        return false;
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
