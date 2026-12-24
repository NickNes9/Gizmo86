using Gizmo86.Core.Textures.Decoding;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Textures;

public static class TxflCodec
{
    public static TxflTexture Decode(ReadOnlySpan<byte> source)
    {
        var (header, payloadOffset) = TxflHeader.Parse(source);
        ReadOnlySpan<byte> payload = source.Slice(payloadOffset);

        if (header.Width == 0 || header.Height == 0)
            throw new TxflException(payloadOffset, $"A texture with a zero dimension ({header.Width}x{header.Height}) cannot be decoded.");

        long pixelBytes = (long)header.Width * header.Height * 4;
        if (pixelBytes > int.MaxValue)
            throw new TxflException(payloadOffset, $"The texture is too large ({header.Width}x{header.Height}) to decode into a single RGBA buffer.");

        switch (header.Format)
        {
            case TxflPixelFormat.Dxt1:
            case TxflPixelFormat.Dxt3:
                // DXT pixels are stored in D3D block order; both variants need a 4-multiple.
                if (header.Width % 4 != 0 || header.Height % 4 != 0)
                    throw new TxflException(payloadOffset,
                        $"A {header.Format} texture of {header.Width}x{header.Height} cannot be decoded: DXT block sizes require both dimensions to be a multiple of 4.");
                break;
        }

        var rgba = new byte[pixelBytes];
        switch (header.Format)
        {
            case TxflPixelFormat.Dxt1:
                Dxt1Decoder.Decode(payload, header.Width, header.Height, rgba);
                break;
            case TxflPixelFormat.Dxt3:
                Dxt3Decoder.Decode(payload, header.Width, header.Height, rgba);
                break;
            case TxflPixelFormat.BytePalette:
                BytePaletteDecoder.Decode(payload, header, rgba);
                break;
            case TxflPixelFormat.Rgba32:
                Rgba32Decoder.Decode(payload, header, rgba);
                break;
            case TxflPixelFormat.SonyPalette4:
                SonyTextureDecoder.DecodePalette4(payload, header, rgba);
                break;
            case TxflPixelFormat.SonyPalette8:
                SonyTextureDecoder.DecodePalette8(payload, header, rgba);
                break;
            case TxflPixelFormat.SonyRgba32:
                SonyTextureDecoder.DecodeRgba32(payload, header, rgba);
                break;
            default:
                throw new TxflException(payloadOffset, $"Unsupported pixel format 0x{(ushort)header.Format:X4}.");
        }

        return new TxflTexture(header, rgba);
    }

    public static byte[] DecodeForView(ReadOnlySpan<byte> source) => Decode(source).Rgba32;

    // The mirror of Decode: a complete TXFL file built from a canonical header (flags 0, no
    // mipmaps, format Dxt1) plus a Dxt1Encoder payload. The header is written through
    // TxflHeader.Save so the bytes Parse reads back are the bytes Save produced.
    public static byte[] EncodeDxt1(ReadOnlySpan<byte> rgba, int width, int height, string name, bool writeAlpha = true)
    {
        // The upper bound rides in the same guard, and is deliberately the same exception
        // type: the header stores both dimensions in 16-bit fields, so a wider value would
        // be narrowed to a header that disagrees with the payload the encoder produces.
        if (width <= 0 || height <= 0 || width % 4 != 0 || height % 4 != 0 ||
            width > ushort.MaxValue || height > ushort.MaxValue)
            throw new ArgumentException($"BC1 textures require both dimensions to be positive multiples of 4 that fit in the header's 16-bit width and height fields (got {width}x{height}).", nameof(width));
        if (rgba.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba.Length} does not match {width}x{height} (expected {width * height * 4}).", nameof(rgba));
        if (name.Length > TxflHeader.MaximumNameLength)
            throw new ArgumentOutOfRangeException(nameof(name), $"The name must be at most {TxflHeader.MaximumNameLength} characters.");
        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArgumentException($"The name contains a non-printable or non-ASCII character (U+{(int)character:X4}).", nameof(name));
        }

        var header = new TxflHeader(name, TxflPixelFormat.Dxt1, (ushort)width, (ushort)height,
            subFormat: 0, flags: 0, mipmaps: 0);

        byte[] body = Dxt1Encoder.EncodeBody(rgba, width, height, writeAlpha);
        byte[] headerBytes = header.Save(name);

        var result = new byte[headerBytes.Length + body.Length];
        headerBytes.CopyTo(result, 0);
        body.CopyTo(result, headerBytes.Length);
        return result;
    }
}
