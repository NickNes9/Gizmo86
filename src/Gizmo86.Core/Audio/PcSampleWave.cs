using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Audio;

/// <summary>Wraps the proven PC samples.arc Xbox IMA payload in RIFF/WAVE, without decoding it.</summary>
public static class PcSampleWave
{
    public static byte[] Wrap(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length <= 29) throw new InvalidDataException("PC sample payload is incomplete.");
        // Copy only the small header for validation; the bulk data is written once below.
        byte[] bytesCopy = bytes[..29].ToArray();
        uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytesCopy.AsSpan(offset, 4));
        ushort U16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytesCopy.AsSpan(offset, 2));
        int length = bytes.Length - 29;
        int channels = U16(10), block = U16(20);
        uint rate = U32(12);
        if (U32(0) != length || U32(4) != rate || U16(8) != 0x69 || channels is not (1 or 2) ||
            block != channels * 36 || U16(22) != 4 || U16(24) != 2 || U16(26) != 64 ||
            rate is not (11025 or 16000 or 22050 or 44100) || U32(16) != (long)(rate / 64) * block ||
            length % block != 0 || bytes[28] > 1)
            throw new InvalidDataException("Unsupported PC sample header; compressed bytes were not guessed.");
        using var output = new MemoryStream(length + 64);
        using var writer = new BinaryWriter(output, Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8); writer.Write((uint)(52 + length)); writer.Write("WAVE"u8);
        writer.Write("fmt "u8); writer.Write(20u); writer.Write(bytes.Slice(8, 20));
        writer.Write("fact"u8); writer.Write(4u); writer.Write((uint)(length / block * 64));
        writer.Write("data"u8); writer.Write((uint)length); writer.Write(bytes[29..]);
        return output.ToArray();
    }
}
