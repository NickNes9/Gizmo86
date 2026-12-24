using System.Runtime.InteropServices;
using Gizmo86.Core.Archives;
using SkiaSharp;

namespace Gizmo86.Core.Textures;

/// <summary>Imports PNG pixels into a size-compatible PC DXT1 texture.</summary>
public static class TexturePngEdit
{
    public static byte[] Import(byte[] original, Stream input)
    {
        var (header, _) = TxflHeader.Parse(original);
        if (header.Format != TxflPixelFormat.Dxt1 || header.HasMipmaps || header.Mipmaps > 1 ||
            header.Width == 0 || header.Height == 0 || header.Width % 4 != 0 || header.Height % 4 != 0 ||
            header.PixelCount > ArcEntryEditor.MaxBytes / 4)
            throw new InvalidDataException("PNG writeback requires a supported single-level PC DXT1 texture.");

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[65536];
        int read;
        while ((read = input.Read(chunk)) != 0)
        {
            if (buffer.Length + read > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("PNG exceeds the edit budget.");
            buffer.Write(chunk, 0, read);
        }
        using var encoded = SKData.CreateCopy(buffer.ToArray());
        using var decoder = SKCodec.Create(encoded);
        if (decoder == null || decoder.EncodedFormat != SKEncodedImageFormat.Png)
            throw new InvalidDataException("Expected a valid PNG image.");
        if (decoder.Info.Width != header.Width || decoder.Info.Height != header.Height)
            throw new InvalidDataException($"PNG must be {header.Width} x {header.Height} pixels.");
        if (decoder.FrameCount > 1)
            throw new InvalidDataException("Animated PNG is unsupported.");

        var info = new SKImageInfo(header.Width, header.Height, SKColorType.Rgba8888,
            decoder.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        if (decoder.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("PNG could not be decoded completely.");
        byte[] rgba = new byte[checked((int)header.PixelCount * 4)];
        Marshal.Copy(bitmap.GetPixels(), rgba, 0, rgba.Length);
        return TxflWriteback.ReplaceDxt1(original, rgba);
    }
}
