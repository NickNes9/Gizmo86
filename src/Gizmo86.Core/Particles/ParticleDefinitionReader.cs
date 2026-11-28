using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Particles;

public sealed record PcParticleLink(float TimingCandidate, uint ParticleId, uint Mode);

public sealed record PcParticleDefinition(string Name, uint HeaderWord, byte KindCode,
    IReadOnlyList<uint> ParameterWords, uint WordAt289, IReadOnlyList<uint> ShaderIds,
    IReadOnlyList<uint> ReferenceSlots, IReadOnlyList<PcParticleLink> Links);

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

    public static bool TryDecodePc(ReadOnlySpan<byte> bytes, out PcParticleDefinition? definition)
    {
        definition = null;
        int nul = bytes.IndexOf((byte)0);
        if (nul is < 1 or > MaximumNameBytes ||
            bytes[..nul].ContainsAnyExceptInRange((byte)0x20, (byte)0x7E))
            return false;

        ReadOnlySpan<byte> data = bytes[(nul + 1)..];
        const int shaderTable = 297;
        const int fixedTailSize = 20;
        const int linkSize = 12;
        if (data.Length < shaderTable + fixedTailSize || ReadWord(data, 0) != 14)
            return false;

        uint shaderCount = ReadWord(data, 293);
        if (shaderCount > (data.Length - shaderTable - fixedTailSize) / 4)
            return false;
        int tail = shaderTable + (int)shaderCount * 4;
        uint linkCount = ReadWord(data, tail + 16);
        if ((long)tail + fixedTailSize + (long)linkCount * linkSize != data.Length)
            return false;

        var links = new PcParticleLink[(int)linkCount];
        for (int i = 0; i < links.Length; i++)
        {
            int offset = tail + fixedTailSize + i * linkSize;
            links[i] = new(FloatFromWord(ReadWord(data, offset)), ReadWord(data, offset + 4),
                ReadWord(data, offset + 8));
        }

        definition = new(Encoding.ASCII.GetString(bytes[..nul]), ReadWord(data, 4), data[8],
            ReadWords(data, 9, 70), ReadWord(data, 289), ReadWords(data, shaderTable, (int)shaderCount),
            ReadWords(data, tail, 4), links);
        return true;
    }

    public static string Describe(ReadOnlySpan<byte> bytes, string entryName,
        IReadOnlyDictionary<uint, string>? shaderNames = null,
        IReadOnlyDictionary<uint, string>? particleNames = null)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall particle definition · measured binary fields");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("Hex and raw export retain the original payload.");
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

        if (TryDecodePc(bytes, out var definition) && definition is not null)
        {
            output.AppendLine("Post-name layout: PC layout 14.");
            output.AppendLine($"Flags +0x04: 0x{definition.HeaderWord:X8}");
            output.AppendLine($"Particle kind +0x08: {ParticleKindName(definition.KindCode)} ({definition.KindCode})");
            output.AppendLine($"Shader references ({definition.ShaderIds.Count}):");
            foreach (uint id in definition.ShaderIds)
                output.Append("  ").AppendLine(FormatId(id, shaderNames));
            output.AppendLine("Fixed reference slots (roles unresolved):");
            for (int i = 0; i < definition.ReferenceSlots.Count; i++)
                output.AppendLine($"  [{i}] {FormatId(definition.ReferenceSlots[i], particleNames)}");
            output.AppendLine($"Particle links ({definition.Links.Count}):");
            foreach (var link in definition.Links)
                output.AppendLine($"  {FormatId(link.ParticleId, particleNames)}  |  Timing candidate: {FormatFloat(link.TimingCandidate)}  |  Mode code: {link.Mode}");
            output.AppendLine($"Unclassified word +0x121: 0x{definition.WordAt289:X8}");
            output.AppendLine();
            output.AppendLine("Parameters (unidentified values are shown as raw words and float32):");
            for (int i = 0; i < definition.ParameterWords.Count; i++)
            {
                uint word = definition.ParameterWords[i];
                int offset = 9 + i * 4;
                string? label = ParticleParameterName(offset);
                string prefix = label is null ? "" : $"{label}: ";
                output.AppendLine($"  +0x{offset:X3}: {prefix}{FormatFloat(FloatFromWord(word))}  |  0x{word:X8}");
            }
            return output.ToString();
        }

        output.AppendLine("PC layout 14 unavailable. The following is a raw word view.");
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

    private static uint ReadWord(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, sizeof(uint)));

    private static uint[] ReadWords(ReadOnlySpan<byte> data, int offset, int count)
    {
        var words = new uint[count];
        for (int i = 0; i < count; i++)
            words[i] = ReadWord(data, offset + i * sizeof(uint));
        return words;
    }

    private static float FloatFromWord(uint word) => BitConverter.Int32BitsToSingle(unchecked((int)word));

    private static string FormatFloat(float value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private static string ParticleKindName(byte kind) => kind switch
    {
        0 => "Point",
        1 => "Sprite",
        2 => "Rotating sprite",
        3 => "Quad",
        4 => "Base particle",
        5 => "Snow",
        6 => "3D line",
        7 or 8 => "Rain",
        9 => "3D arc line",
        10 => "Bubble",
        11 => "Ground aligned quad",
        12 => "Swing",
        13 => "Snow without rotation",
        _ => "Unknown"
    };

    private static string? ParticleParameterName(int offset) => offset switch
    {
        0x019 => "Launch speed",
        0x01D => "Inherited source velocity factor",
        0x029 => "Position spread X",
        0x02D => "Position spread Y",
        0x031 => "Position spread Z",
        0x035 => "Base particle lifetime",
        0x039 => "Acceleration X",
        0x03D => "Acceleration Y",
        0x041 => "Acceleration Z",
        0x069 => "Tint offset component 1",
        0x06D => "Tint offset component 2",
        0x071 => "Tint offset component 3",
        0x075 => "Opacity offset",
        0x079 => "Tint multiplier component 1",
        0x07D => "Tint multiplier component 2",
        0x081 => "Tint multiplier component 3",
        0x085 => "Opacity multiplier",
        0x089 => "Tint variation component 1",
        0x08D => "Tint variation component 2",
        0x091 => "Tint variation component 3",
        0x095 => "Opacity variation",
        0x099 => "Fade in fraction",
        0x09D => "Fade out start fraction",
        0x0A1 => "Shader cycle duration",
        0x0A9 => "Launch speed variation",
        _ => null
    };

    private static string FormatId(uint id, IReadOnlyDictionary<uint, string>? names) =>
        id == 0 ? "—" : names is not null && names.TryGetValue(id, out string? name)
            ? $"{name} (0x{id:X8})" : $"0x{id:X8}";
}
