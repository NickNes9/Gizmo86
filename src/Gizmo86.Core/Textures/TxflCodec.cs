using Gizmo86.Core.Textures.Decoding;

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
            default:
                throw new TxflException(payloadOffset, $"Unsupported pixel format 0x{(ushort)header.Format:X4}.");
        }

        return new TxflTexture(header, rgba);
    }

    public static byte[] DecodeForView(ReadOnlySpan<byte> source) => Decode(source).Rgba32;
}
