using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Textures;

public sealed class TxflHeader
{
    public const int MaximumNameLength = 1024;

    private const uint MagicTxfl = 0x4C465854;

    public TxflHeader(string name, TxflPixelFormat format, ushort width, ushort height,
        byte subFormat, uint flags, ushort mipmaps)
    {
        Name = name;
        Format = format;
        Width = width;
        Height = height;
        SubFormat = subFormat;
        Flags = flags;
        Mipmaps = mipmaps;
    }

    public string Name { get; }

    public TxflPixelFormat Format { get; }

    public ushort Width { get; }

    public ushort Height { get; }

    public byte SubFormat { get; }

    public uint Flags { get; }

    public ushort Mipmaps { get; }

    public bool HasMipmaps => (Flags & 0x20) != 0;

    public uint PixelCount => (uint)Width * Height;

    public static (TxflHeader Header, int PayloadOffset) Parse(ReadOnlySpan<byte> source)
    {
        int position = 0;

        if (source.Length < 4)
            throw new TxflException(position, $"A TXFL texture needs at least a 4-byte magic but this one is {source.Length} byte(s) long.");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source);
        if (magic == 0x5458464C)
            throw new TxflException(0, "This file starts \"LFXT\", the byte-reversed GameCube/Wii TXFL magic. This codec handles PC and PlayStation 2 TXFL payloads, not GameCube/Wii textures.");
        if (magic != MagicTxfl)
        {
            string text = System.Text.Encoding.Latin1.GetString(source.Slice(0, 4));
            throw new TxflException(0, $"Expected a \"TXFL\" magic but the file starts the bytes {Convert.ToHexString(source.Slice(0, 4))}{(IsPrintable(text) ? $" ('{text}')" : "")}.");
        }
        position += 4;

        int nameStart = position;
        int nameLength = source[position..].IndexOf((byte)0);
        if (nameLength < 0)
            throw new TxflException(position, $"The texture name is not NUL-terminated within the source.");
        if (nameLength > MaximumNameLength)
            throw new TxflException(position, $"The texture name is {nameLength} bytes, exceeding the maximum of {MaximumNameLength}.");
        for (int i = 0; i < nameLength; i++)
        {
            // Latin1 is lossless for bytes 0..0xFF, but bytes below 0x20 are control
            // characters that would reach terminal output. The game's names are ASCII;
            // declining anything above 0x7E keeps the CLI output clean and matches the
            // arc reader's stricter boundary for printable text.
            if (source[position + i] > 0x7E)
                throw new TxflException(position, $"The texture name contains a non-ASCII byte 0x{source[position + i]:X2}.");
        }
        string name = System.Text.Encoding.Latin1.GetString(source.Slice(position, nameLength));
        position += nameLength + 1;

        if (source.Length - position < 20)
            throw new TxflException(position, $"The header needs 20 more bytes of fixed fields but only {source.Length - position} remain.");

        ushort formatId = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position));
        ushort width = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 2));
        ushort height = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 4));
        byte subFormat = source[position + 6];
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(position + 10));
        ushort mipmaps = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(position + 14));
        position += 20;

        TxflPixelFormat format = formatId switch
        {
            (ushort)TxflPixelFormat.Dxt1 => TxflPixelFormat.Dxt1,
            (ushort)TxflPixelFormat.Dxt3 => TxflPixelFormat.Dxt3,
            (ushort)TxflPixelFormat.BytePalette => TxflPixelFormat.BytePalette,
            (ushort)TxflPixelFormat.Rgba32 => TxflPixelFormat.Rgba32,
            (ushort)TxflPixelFormat.SonyPalette4 => TxflPixelFormat.SonyPalette4,
            (ushort)TxflPixelFormat.SonyPalette8 => TxflPixelFormat.SonyPalette8,
            (ushort)TxflPixelFormat.SonyRgba32 => TxflPixelFormat.SonyRgba32,
            _ => throw new TxflException(position - 20, $"Unsupported pixel format 0x{formatId:X4}."),
        };

        var header = new TxflHeader(name, format, width, height, subFormat, flags, mipmaps);
        return (header, position);
    }

    // The header with a fresh name. Used by the encoder: the wire layout is identical, and
    // Save is the byte-identity contract the parity fixture asserts against Parse's output.
    public byte[] Save(string name)
    {
        if (name.Length > MaximumNameLength)
            throw new ArgumentOutOfRangeException(nameof(name), $"The name must be at most {MaximumNameLength} characters.");
        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArgumentException($"The name contains a non-printable or non-ASCII character (U+{(int)character:X4}).", nameof(name));
        }

        var result = new byte[4 + name.Length + 1 + 20];
        int position = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(result, MagicTxfl);
        position += 4;
        System.Text.Encoding.Latin1.GetBytes(name, result.AsSpan(position, name.Length));
        position += name.Length;
        result[position++] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position), (ushort)Format);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 2), Width);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 4), Height);
        result[position + 6] = SubFormat;
        // positions 7..9 and 16..19 stay zero: the array is zero-initialized and the wire
        // layout reserves those bytes between subFormat and flags, and after mipmaps.
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(position + 10), Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(position + 14), Mipmaps);
        return result;
    }

    private static bool IsPrintable(string text) => text.All(character => character >= 0x20 && character <= 0x7E);
}
