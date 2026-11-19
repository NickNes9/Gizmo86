using System.Buffers.Binary;
using Gizmo86.Core.Textures.Decoding;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Textures;

public sealed record XboxXprHeader(
    uint TotalSize,
    int HeaderSize,
    int DataOffset,
    int Width,
    int Height,
    int PixelFormat,
    int MipLevels,
    uint FormatRegister);

public sealed record XboxXprTexture(XboxXprHeader Header, byte[] BaseLevelData)
{
    public TxflPixelFormat DdsPixelFormat => Header.PixelFormat switch
    {
        0x0C => TxflPixelFormat.Dxt1,
        0x0E => TxflPixelFormat.Dxt3,
        _ => throw new InvalidDataException($"Unsupported Xbox texture format 0x{Header.PixelFormat:X2}.")
    };

    public TxflHeader AsDdsHeader() => new("Xbox XPR0", DdsPixelFormat,
        checked((ushort)Header.Width), checked((ushort)Header.Height), 0, 0, 0);

    public TxflTexture Decode()
    {
        var rgba = new byte[checked(Header.Width * Header.Height * 4)];
        if (Header.PixelFormat == 0x0C)
            Dxt1Decoder.Decode(BaseLevelData, Header.Width, Header.Height, rgba);
        else if (Header.PixelFormat == 0x0E)
            Dxt3Decoder.Decode(BaseLevelData, Header.Width, Header.Height, rgba);
        else
            throw new InvalidDataException($"Unsupported Xbox texture format 0x{Header.PixelFormat:X2}.");
        return new TxflTexture(AsDdsHeader(), rgba);
    }

    public byte[] BuildDds()
    {
        if (Header.MipLevels > 1)
            throw new InvalidDataException("DDS export currently supports single-level Xbox textures only.");
        return DdsWriter.BuildDds(AsDdsHeader(), BaseLevelData);
    }
}

/// <summary>Reads the single-texture XPR0 resource form used by the game's Xbox save icons.</summary>
public static class XboxXprTextureReader
{
    private const int MinimumHeaderLength = 0x20;
    private const int Magic = 0x30525058; // XPR0, little-endian

    public static bool HasMagic(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == Magic;

    // Header-only parsing is also used by the catalog's cheap classifier. It does not need the
    // pixel data, but it does check the resource and dimensions before claiming this is a texture.
    public static XboxXprHeader ReadHeader(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < MinimumHeaderLength)
            throw new InvalidDataException($"An XPR0 texture needs at least {MinimumHeaderLength} header bytes.");
        if (!HasMagic(bytes)) throw new InvalidDataException("Expected XPR0 magic.");

        uint totalSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        uint rawHeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        ushort resourceCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]);
        ushort resourceType = BinaryPrimitives.ReadUInt16LittleEndian(bytes[14..]);
        uint rawDataOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
        uint formatRegister = BinaryPrimitives.ReadUInt32LittleEndian(bytes[24..]);

        if (resourceCount != 1 || resourceType != 4)
            throw new InvalidDataException($"XPR0 resource table is {resourceCount} item(s) of type {resourceType}; this reader supports one texture resource (type 4).");
        if (rawHeaderSize < MinimumHeaderLength || rawHeaderSize > totalSize || rawHeaderSize > int.MaxValue)
            throw new InvalidDataException($"XPR0 header size {rawHeaderSize} is outside the declared {totalSize}-byte file.");
        if (rawDataOffset > int.MaxValue)
            throw new InvalidDataException("XPR0 texture data offset is too large.");

        int pixelFormat = (int)((formatRegister >> 8) & 0xFF);
        int mipLevels = (int)((formatRegister >> 16) & 0xF);
        int widthExponent = (int)((formatRegister >> 20) & 0xF);
        int heightExponent = (int)((formatRegister >> 24) & 0xF);
        if (pixelFormat is not (0x0C or 0x0E))
            throw new InvalidDataException($"XPR0 pixel format 0x{pixelFormat:X2} is not a supported DXT1/DXT3 texture.");
        if (widthExponent is < 2 or > 12 || heightExponent is < 2 or > 12)
            throw new InvalidDataException($"XPR0 dimensions use unsupported exponents {widthExponent}×{heightExponent}.");

        return new XboxXprHeader(totalSize, (int)rawHeaderSize, (int)rawDataOffset,
            1 << widthExponent, 1 << heightExponent, pixelFormat, Math.Max(1, mipLevels), formatRegister);
    }

    public static XboxXprTexture Read(ReadOnlySpan<byte> bytes)
    {
        XboxXprHeader header = ReadHeader(bytes);
        if (header.TotalSize > bytes.Length)
            throw new InvalidDataException($"XPR0 declares {header.TotalSize} bytes, but only {bytes.Length} are available.");

        int blockSize = header.PixelFormat == 0x0C ? 8 : 16;
        long levelSize = (long)(header.Width / 4) * (header.Height / 4) * blockSize;
        long dataStart = (long)header.HeaderSize + header.DataOffset;
        if (levelSize > int.MaxValue || dataStart < 0 || dataStart + levelSize > header.TotalSize)
            throw new InvalidDataException("XPR0 texture data is truncated or outside the declared file.");

        byte[] baseLevel = bytes.Slice((int)dataStart, (int)levelSize).ToArray();
        return new XboxXprTexture(header, baseLevel);
    }
}
