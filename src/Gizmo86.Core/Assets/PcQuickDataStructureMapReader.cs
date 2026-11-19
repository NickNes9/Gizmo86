using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Assets;

/// <summary>
/// Produces a cautious structural map for the measured PC QuickData opening layout.
/// It does not claim to decode the records' application-specific fields.
/// </summary>
public static class PcQuickDataStructureMapReader
{
    private const uint OpeningMarker = 24;
    private const uint AlternateOpeningMarker = 48;
    private const uint CandidateAddressBase = 0x00500000;
    private const int OpeningWordCount = 6;

    public static bool TryRead(ReadOnlySpan<byte> payload, out PcQuickDataStructureMap? map)
    {
        map = null;
        if (payload.Length < OpeningWordCount * sizeof(uint)) return false;

        uint first = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        uint second = BinaryPrimitives.ReadUInt32LittleEndian(payload[sizeof(uint)..]);
        uint sixth = BinaryPrimitives.ReadUInt32LittleEndian(payload[(5 * sizeof(uint))..]);
        if (first != OpeningMarker || second is not (OpeningMarker or AlternateOpeningMarker) ||
            sixth is not (0 or CandidateAddressBase))
            return false;

        var openingWords = new PcQuickDataWord[OpeningWordCount];
        for (int index = 0; index < openingWords.Length; index++)
        {
            int offset = index * sizeof(uint);
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..]);
            openingWords[index] = new PcQuickDataWord(offset, value, $"0x{value:X8}");
        }

        // The measured PC corpus contains values in this address window throughout its records.
        // Keep them as candidates: values landing in-range is strong evidence of an address, but
        // the field's type and target semantics have not been verified for every record.
        ulong addressEnd = (ulong)CandidateAddressBase + (uint)payload.Length;
        var references = new List<PcQuickDataPointerCandidate>();
        for (int offset = 0; offset + sizeof(uint) <= payload.Length; offset += sizeof(uint))
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..]);
            if (value < CandidateAddressBase || (ulong)value >= addressEnd) continue;

            references.Add(new PcQuickDataPointerCandidate(
                offset,
                value,
                $"0x{value:X8}",
                (int)(value - CandidateAddressBase)));
        }

        map = new PcQuickDataStructureMap(
            "Matches the measured PC QuickData opening markers; application field meanings are not decoded.",
            payload.Length,
            $"0x{CandidateAddressBase:X8}",
            openingWords,
            references,
            [
                "Opening-word values are measured markers, not confirmed field names.",
                "Address candidates are aligned 32-bit values inside the measured base-plus-payload window; individual reference semantics are unverified.",
                "The raw payload remains authoritative and is exported beside this map."
            ]);
        return true;
    }

    public static string DescribePreview(PcQuickDataStructureMap map, int maximumReferences = 48)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (maximumReferences < 0) throw new ArgumentOutOfRangeException(nameof(maximumReferences));

        var text = new StringBuilder();
        text.AppendLine("Measured QuickData structure map — candidate references, not a decoded schema.");
        text.Append("Payload bytes: ").AppendLine(map.PayloadByteLength.ToString("N0"));
        text.Append("Candidate address base: ").AppendLine(map.CandidateAddressBase);
        text.AppendLine("Opening words (offset and value only; names are unconfirmed):");
        foreach (PcQuickDataWord word in map.OpeningWords)
            text.Append("  0x").Append(word.PayloadOffset.ToString("X4"))
                .Append("  ").Append(word.Hex).Append("  (").Append(word.Value).AppendLine(")");

        text.Append("Aligned address candidates: ").AppendLine(map.CandidateReferences.Count.ToString("N0"));
        foreach (PcQuickDataPointerCandidate reference in map.CandidateReferences.Take(maximumReferences))
            text.Append("  field 0x").Append(reference.FieldOffset.ToString("X4"))
                .Append("  ").Append(reference.Hex)
                .Append(" -> candidate payload offset 0x").AppendLine(reference.CandidatePayloadOffset.ToString("X4"));
        int remaining = map.CandidateReferences.Count - Math.Min(maximumReferences, map.CandidateReferences.Count);
        if (remaining > 0) text.Append("  ... ").Append(remaining.ToString("N0")).AppendLine(" more candidates in optional JSON export.");
        foreach (string limitation in map.Limitations) text.Append("- ").AppendLine(limitation);
        return text.ToString();
    }
}

public sealed record PcQuickDataStructureMap(
    string Recognition,
    int PayloadByteLength,
    string CandidateAddressBase,
    IReadOnlyList<PcQuickDataWord> OpeningWords,
    IReadOnlyList<PcQuickDataPointerCandidate> CandidateReferences,
    IReadOnlyList<string> Limitations);

public sealed record PcQuickDataWord(int PayloadOffset, uint Value, string Hex);

public sealed record PcQuickDataPointerCandidate(int FieldOffset, uint Value, string Hex, int CandidatePayloadOffset);
