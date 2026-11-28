using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Gizmo86.Core.Assets;

public enum PcPlacementKind { Idol, GoldIdol, GoldIdolReward, Explorer, Shaman, Effector, WebTorchRequirement, SlingRequirement }

public sealed record PcLevelPlacement(PcPlacementKind Kind, uint Id, Vector3 Position,
    string Name, uint ScriptCrc, int Offset);

public static class PcLevelPlacementReader
{
    const uint GroupEnd = 0x900DBEEF;
    static readonly Regex TypeNames = new(@"[A-Za-z][A-Za-z0-9_]{1,60}\x00",
        RegexOptions.CultureInvariant | RegexOptions.RightToLeft);

    public static IReadOnlyList<PcLevelPlacement> Read(byte[] bytes)
    {
        if (bytes.Length < 18 || Word(bytes, bytes.Length - 4) != GroupEnd)
        {
            if (TryDescribeHashedWorldTable(bytes, out string? description))
                throw new InvalidDataException($"Alternate PC world stream detected: {description}. Placement coordinates are not decoded yet.");
            throw new InvalidDataException("This level uses a different placement-stream layout; pins are not decoded yet.");
        }

        // Walk the length-delimited group chain back from EOF, then verify its preceding entity count.
        var chain = new Dictionary<int, (int Total, int Next)> { [bytes.Length] = (0, bytes.Length) };
        int first = -1;
        foreach (Match match in TypeNames.Matches(Encoding.Latin1.GetString(bytes)))
        {
            int header = match.Index + match.Length;
            if (match.Index < 4 || header > bytes.Length - 10) continue;
            uint count = Word(bytes, header + 2);
            uint size = Word(bytes, header + 6);
            if (count is 0 or > 16384 || size < count * 4 || size > bytes.Length - header - 14)
                continue;
            int end = header + 10 + (int)size;
            if (!chain.TryGetValue(end + 4, out var suffix) || Word(bytes, end) != GroupEnd)
                continue;
            int total = suffix.Total + (int)count;
            chain[match.Index] = (total, end + 4);
            if (Word(bytes, match.Index - 4) == (uint)total)
            {
                if (first >= 0) throw new InvalidDataException("Ambiguous PC level entity stream.");
                first = match.Index;
            }
        }
        if (first < 0) throw new InvalidDataException("PC level entity stream was not recognized.");
        var result = new List<PcLevelPlacement>();
        for (int start = first; start < bytes.Length; start = chain[start].Next)
        {
            int terminator = Array.IndexOf(bytes, (byte)0, start);
            string type = Encoding.ASCII.GetString(bytes, start, terminator - start);
            int header = terminator + 1;
            int offset = header + 10;
            int end = chain[start].Next - 4;
            int count = (int)Word(bytes, header + 2);
            int version = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(header));
            if (type is not ("EITreasureIdol" or "EIExplorer" or "EIShaman" or "EIEffector" or "EIWebEffector")) continue;
            if (version != (type switch { "EITreasureIdol" => 3, "EIEffector" => 5, _ => 0 }))
                throw new InvalidDataException($"Unsupported PC {type} version {version}.");
            for (int i = 0; i < count; i++)
            {
                int record = offset;
                Require(offset, 4, end);
                uint id = Word(bytes, offset);
                int positionOffset = offset + 4;
                uint script = 0;
                string label;
                PcPlacementKind kind;
                if (type == "EITreasureIdol")
                {
                    Require(offset, 48, end);
                    uint model = Word(bytes, offset + 32);
                    offset += 48;
                    if (model == 2171443135u) { kind = PcPlacementKind.Idol; label = "Idol"; }
                    else if (model == 4237178719u) { kind = PcPlacementKind.GoldIdol; label = "Gold idol"; }
                    else continue; // This class also places equipment and artifacts.
                }
                else if (type == "EIEffector")
                {
                    Require(offset, 64, end);
                    script = Word(bytes, offset + 32);
                    offset += 64;
                    label = ReadName(bytes, ref offset, end);
                    kind = PcPlacementKind.Effector;
                }
                else if (type == "EIWebEffector")
                {
                    // These PC level records contain a stable identity, world position,
                    // transform/extent fields, then a sensor name. WebTorchSensor## is
                    // the game's own marker for a torch-breakable spider web.
                    Require(offset, 44, end);
                    int nameOffset = offset + 44;
                    label = ReadName(bytes, ref nameOffset, end);
                    offset = nameOffset;
                    kind = PcPlacementKind.WebTorchRequirement;
                    if (!label.StartsWith("WebTorchSensor", StringComparison.OrdinalIgnoreCase))
                    {
                        // Unknown web-effector variants are consumed but not shown as
                        // torch requirements; do not infer their gameplay meaning.
                        continue;
                    }
                    label = $"Spider web · Torch required ({label[^2..]})";
                }
                else
                {
                    label = ReadName(bytes, ref positionOffset, end);
                    kind = type == "EIExplorer" ? PcPlacementKind.Explorer : PcPlacementKind.Shaman;
                    Require(positionOffset, 28, end);
                    if (kind == PcPlacementKind.Shaman)
                    {
                        offset = positionOffset + 39;
                        ReadName(bytes, ref offset, end);
                        if (offset >= end || bytes[offset++] != 0)
                            throw new InvalidDataException("Invalid PC shaman record terminator.");
                    }
                    else
                    {
                        // Explorer version 0 has a variable beast name, then a QDP path and subtype.
                        offset = positionOffset + 28;
                        ReadName(bytes, ref offset, end);
                        offset += 38;
                        string path = ReadName(bytes, ref offset, end);
                        string subtype = ReadName(bytes, ref offset, end);
                        if (!path.EndsWith(".qdp", StringComparison.OrdinalIgnoreCase) ||
                            !subtype.StartsWith("EBeastType/", StringComparison.Ordinal))
                            throw new InvalidDataException("Invalid PC explorer data references.");

                        // The gold-idol model key is stored in some explorer records as a reward
                        // reference. This is not a separately placed pickup, so keep it distinct
                        // from a GoldIdol placement and use the explorer position only as context.
                        if (Word(bytes, record + 73) == 4237178719u)
                            result.Add(new(PcPlacementKind.GoldIdolReward, id, new Vector3(
                                Float(bytes, positionOffset), Float(bytes, positionOffset + 4),
                                Float(bytes, positionOffset + 8)), $"{label} · gold idol reward reference", 0, record + 73));
                    }
                }
                Require(positionOffset, 12, end);
                Vector3 position = new(Float(bytes, positionOffset), Float(bytes, positionOffset + 4),
                    Float(bytes, positionOffset + 8));
                if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                    throw new InvalidDataException("Non-finite PC entity position.");
                result.Add(new(kind, id, position, label, script, record));
            }
            if (offset != end) throw new InvalidDataException($"PC {type} records do not fill their group.");
        }
        return result;
    }

    static bool TryDescribeHashedWorldTable(byte[] bytes, out string? description)
    {
        description = null;
        if (bytes.Length < 0x40 || Word(bytes, 4) is 0 or > 100_000) return false;
        uint total = Word(bytes, 4);
        var knownTypes = new Dictionary<uint, string>
        {
            [0x57103856] = "ERLevel",
            [0x6091680A] = "EIStaticSubModel",
            [0xBDADC915] = "EIStaticSubModelShader",
            [0xA2ADD402] = "EIBezierSpline",
            [0xACB9AEC9] = "EIPointLight",
            [0xCFBBD427] = "EIAmbLight",
            [0xC80C333D] = "EISpotLight",
            [0x88F000E5] = "ELightOctreeSmall"
        };

        for (int start = 0x30; start < Math.Min(0x80, bytes.Length - 8); start++)
        {
            var groups = new List<(uint Count, uint Type)>();
            ulong sum = 0;
            int offset = start;
            int recognized = 0;
            while (offset <= bytes.Length - 8 && groups.Count < 256)
            {
                if (offset > bytes.Length - 10 || bytes[offset + 8] != 0 || bytes[offset + 9] != 0) break;
                uint count = Word(bytes, offset);
                uint type = Word(bytes, offset + 4);
                if (count is 0 || count > total || type == 0) break;
                sum += count;
                if (sum > total) break;
                groups.Add((count, type));
                if (knownTypes.ContainsKey(type)) recognized++;
                if (sum == total) break;
                // Observed class-table rows use a ten-byte stride and a zero
                // two-byte trailer. Bytes after the last row are not consumed.
                offset += 10;
            }
            // Require multiple independently recognized engine types so random
            // payload bytes cannot be mistaken for the compact group table. The
            // one-record-short case is accepted only after the next row fails the
            // observed zero-trailer shape above, leaving its bytes uninterpreted.
            if ((sum == total || sum == total - 1) && recognized >= 2)
            {
                string details = string.Join(", ", groups.Select(group =>
                {
                    string name = knownTypes.TryGetValue(group.Type, out string? known)
                        ? known
                        : $"type {group.Type:X8}";
                    return $"{group.Count} {name}";
                }));
                string remainder = sum == total - 1 ? "; one additional record remains outside the type table" : "";
                description = $"{total:N0} header records, {sum:N0} classified across {groups.Count} hashed types ({details}){remainder}";
                return true;
            }
        }
        return false;
    }

    static uint Word(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    static float Float(byte[] bytes, int offset) => BitConverter.UInt32BitsToSingle(Word(bytes, offset));

    static void Require(int start, int length, int end)
    {
        if (start > end - length) throw new InvalidDataException("Truncated PC entity record.");
    }

    static string ReadName(byte[] bytes, ref int start, int end)
    {
        Require(start, 1, end);
        int stop = Array.IndexOf(bytes, (byte)0, start, Math.Min(1024, end - start));
        if (stop < 0) throw new InvalidDataException("Unterminated PC entity name.");
        string value = Encoding.Latin1.GetString(bytes, start, stop - start);
        start = stop + 1;
        return value;
    }

}
