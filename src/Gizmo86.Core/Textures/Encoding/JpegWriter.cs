using System.Runtime.InteropServices;
using SkiaSharp;

namespace Gizmo86.Core.Textures.Encoding;

// JPEG has no BCL encoder, so this rides SkiaSharp, the imaging dependency Avalonia already
// carries. Alpha cannot survive JPEG: the texture is flattened onto an explicit opaque
// background before encoding, and the caller must record that loss (ExportArtifact carries it).
public static class JpegWriter
{
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba32, int quality, bool blackBackground)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quality, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quality, 100);
        if (width <= 0 || height <= 0) throw new ArgumentException("Dimensions must be positive.");
        if (rgba32.Length != checked(width * height * 4))
            throw new ArgumentException("RGBA buffer does not match the given dimensions.", nameof(rgba32));
        byte r = blackBackground ? (byte)0 : (byte)255, g = r, b = r;
        var flat = new byte[checked(width * height * 4)];
        for (int i = 0; i < width * height; i++)
        {
            int a = rgba32[i * 4 + 3];
            int ia = 255 - a;
            flat[i * 4 + 0] = (byte)((rgba32[i * 4 + 0] * a + r * ia) / 255);
            flat[i * 4 + 1] = (byte)((rgba32[i * 4 + 1] * a + g * ia) / 255);
            flat[i * 4 + 2] = (byte)((rgba32[i * 4 + 2] * a + b * ia) / 255);
            flat[i * 4 + 3] = 255;
        }
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(flat, 0, bitmap.GetPixels(), flat.Length);
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data.ToArray();
    }
}
