using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Particles;

/// <summary>
/// Shows the measured envelope and word layout of a PC particle record. The meanings of its
/// numeric fields are not established, so the float view is explicitly only an alternate reading
/// of each word's bits.
/// </summary>
public static class ParticleDefinitionReader
{
    private const int MaximumPayloadLength = 1024 * 1024;
    private const int MaximumNameBytes = 4096;
    private const int MaximumWords = 256;

    public static AssetInspection Inspect(Stream source, string entryName, CancellationToken cancellationToken = default)
    {
        byte[] bytes = AssetTextPayload.Read(source, MaximumPayloadLength, "Particle definition", cancellationToken);
        return AssetTextPayload.WithText(bytes, Describe(bytes, entryName), cancellationToken);
    }

    public static string Describe(ReadOnlySpan<byte> bytes, string entryName)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall particle definition · measured binary fields");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("This is parameter data, not recovered source code. Numeric meanings are unknown; each float32 value below is only an alternate interpretation of the same four bytes. Hex and raw export retain the original payload.");
        output.AppendLine();

        int nul = bytes.IndexOf((byte)0);
        if (nul is < 1 or > MaximumNameBytes)
        {
            output.AppendLine("Partial decode unavailable: missing or oversized embedded name.");
            return output.ToString();
        }

        ReadOnlySpan<byte> nameBytes = bytes[..nul];
        if (nameBytes.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E))
        {
            output.AppendLine("Partial decode unavailable: embedded name is not printable ASCII.");
            return output.ToString();
        }

        string name = Encoding.ASCII.GetString(nameBytes);
        output.Append("Embedded name: ").AppendLine(name);
        if (!name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
            output.Append("Name note: embedded name differs from the archive name: ").AppendLine(name);

        ReadOnlySpan<byte> tail = bytes[(nul + 1)..];
        if (tail.Length < sizeof(uint) + 1 || (tail.Length - 1) % sizeof(uint) != 0)
        {
            output.Append("Partial decode unavailable: post-name region has ").Append(tail.Length)
                .AppendLine(" bytes; it does not fit the observed 32-bit-word run plus one trailing byte.");
            return output.ToString();
        }

        int wordCount = (tail.Length - 1) / sizeof(uint);
        if (wordCount > MaximumWords)
        {
            output.Append("Partial decode unavailable: ").Append(wordCount)
                .Append(" words exceeds the ").Append(MaximumWords).AppendLine("-word safety limit.");
            return output.ToString();
        }

        uint firstWord = BinaryPrimitives.ReadUInt32LittleEndian(tail);
        output.Append("Post-name layout: ").Append(wordCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine(" little-endian 32-bit words, then one trailing byte.");
        output.Append("First word: ").Append(firstWord.ToString(CultureInfo.InvariantCulture))
            .Append(" (0x").Append(firstWord.ToString("X8", CultureInfo.InvariantCulture)).AppendLine(").");
        output.AppendLine("The first word is 14 in the surveyed PC particle archive; its role as a version or type marker is not confirmed.");
        output.AppendLine();
        output.AppendLine("Unclassified words:");

        for (int i = 0; i < wordCount; i++)
        {
            int offset = i * sizeof(uint);
            uint raw = BinaryPrimitives.ReadUInt32LittleEndian(tail.Slice(offset, sizeof(uint)));
            float candidate = BitConverter.Int32BitsToSingle(unchecked((int)raw));
            output.Append("  word[").Append(i.ToString("D2", CultureInfo.InvariantCulture)).Append("] +0x")
                .Append(offset.ToString("X2", CultureInfo.InvariantCulture)).Append(": 0x")
                .Append(raw.ToString("X8", CultureInfo.InvariantCulture));
            if (float.IsFinite(candidate))
                output.Append("  | float32 view: ").Append(candidate.ToString("G9", CultureInfo.InvariantCulture));
            else
                output.Append("  | float32 view: non-finite");
            output.AppendLine();
        }

        output.Append("Trailing byte: 0x").AppendLine(tail[^1].ToString("X2", CultureInfo.InvariantCulture));
        return output.ToString();
    }
}
