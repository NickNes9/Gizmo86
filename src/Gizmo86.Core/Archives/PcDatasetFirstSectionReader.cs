using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

/// <summary>A measured PC dataset entry. PayloadOffset/Length identify original bytes; Key is an uninterpreted stored value.</summary>
public sealed record PcDatasetItem(uint Key, uint HeaderWord, int PayloadOffset, int PayloadLength);
public sealed record PcDatasetFirstSection(string BundleName, string SectionName, IReadOnlyList<PcDatasetItem> Items, int NextOffset);

/// <summary>Reads the first section of measured PC dataset bundles. Other section kinds are not inferred.</summary>
public static class PcDatasetFirstSectionReader
{
    public static bool TryRead(ReadOnlySpan<byte> data, out PcDatasetFirstSection? section)
    {
        var sections = ReadSupportedSections(data);
        section = sections.Count == 0 ? null : sections[0];
        return section is not null;
    }

    /// <summary>Reads consecutive supported sections, stopping before the first unknown or invalid section.</summary>
    public static IReadOnlyList<PcDatasetFirstSection> ReadSupportedSections(ReadOnlySpan<byte> data)
    {
        var sections = new List<PcDatasetFirstSection>();
        if (data.Length < 13 || !data[..9].SequenceEqual(new byte[9])) return sections;
        uint sectionCount = BinaryPrimitives.ReadUInt32LittleEndian(data[9..]);
        if (sectionCount is 0 or > 11) return sections;
        int pos = 13;
        if (!ReadName(data, ref pos, out string bundle)) return sections;
        for (uint sectionIndex = 0; sectionIndex < sectionCount; sectionIndex++)
        {
            if (!ReadName(data, ref pos, out string name) ||
                name is not ("Scripts" or "Textures" or "QuickDatas" or "Shaders" or "Models" or "Characters" or "Fonts" or "Samples" or "Sounds" or "ParticleTypes" or "Animations" or "Levels") || data.Length - pos < 4) break;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]); pos += 4;
            if (count > 65536 || count > (uint)((data.Length - pos) / 12)) break;
            var items = new List<PcDatasetItem>((int)count);
            bool valid = true;
            for (uint i = 0; i < count; i++)
            {
                if (data.Length - pos < 12) { valid = false; break; }
                uint key = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
                uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
                uint word = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]);
                pos += 12;
                // Samples and Sounds have an additional measured byte count in the header word.
                // Preserve those bytes with the payload until their meaning is established.
                ulong total = (ulong)length + (name is "Samples" or "Sounds" ? word : 0u);
                if (total > (ulong)(data.Length - pos)) { valid = false; break; }
                items.Add(new(key, word, pos, (int)total));
                pos += (int)total;
            }
            if (!valid) break;
            sections.Add(new(bundle, name, items, pos));
        }
        return sections;
    }
    private static bool ReadName(ReadOnlySpan<byte> data, ref int pos, out string name)
    {
        name = string.Empty;
        int start = pos;
        while (pos < data.Length && data[pos] != 0)
        {
            if (data[pos] < 32 || data[pos] > 126 || pos - start >= 255) return false;
            pos++;
        }
        if (pos == start || pos >= data.Length) return false;
        name = Encoding.ASCII.GetString(data[start..pos]);
        pos++;
        return true;
    }
}
