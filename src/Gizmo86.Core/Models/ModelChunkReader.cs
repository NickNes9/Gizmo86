using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Models;

// One record from a models.arc entry's opening table.
//
// <b>What is established and what is not.</b> The shape below is measured - every models.arc entry
// examined opens with six zero bytes, an ASCII name, then a table of 16-byte records whose first
// dword is zero and whose remaining three are floats. That much holds across entries of wildly
// different sizes and record counts (a50: 17 real records, b63: 34, s06: at least 70).
//
// <b>What is a hypothesis, and is not published as fact:</b> that record 0's float at +0 is an
// unused X, that +4 and +8 are a bone's Y and Z position, and that +12 is a rotation angle in
// degrees. The evidence is suggestive - +4 and +8 stay within a narrow band, +12 stays in roughly
// -4..26, and the last record of a table is a distinct outlier - but no bone has been matched to a
// record, and no renderer has been found reading these. So the field names below say what the bytes
// are, not what the game means by them.
public sealed record ModelTransformRecord(
    int Index,
    float Zero,        // +0: every measured record has this dword exactly zero
    float Second,      // +4
    float Third,       // +8
    float Angle)       // +12: small and signed; plausibly degrees, unproven

{
    public override string ToString() =>
        $"#{Index,3}  ({Second,10:N3}, {Third,10:N3})  {Angle,9:N3}";
}

// What can be read from a models.arc entry without decoding the geometry.
public sealed record ModelChunkHeader(
    string InternalName,
    long Length,
    IReadOnlyList<ModelTransformRecord> TransformTable,
    int TransformTableOffset)
{
    /// <summary>
    /// True when the table ended in a record that does not fit the pattern. That outlier is real
    /// and consistent - a50's record 17 is (-1.7661, 0.5062, -3.5196) where every record before it
    /// has an angle in 14..18 - so the count is stated as "records matching the pattern" rather than
    /// as a bone count the game would recognise.
    /// </summary>
    public int MatchingTransformCount => TransformTable.Count;
}

/// <summary>
/// Reads the opening table of a models.arc entry.
///
/// This is deliberately narrow. Stage 4 needs positions, normals, UVs and topology, and none of
/// those is decoded here - only the header and this one table, because the table's *shape* is
/// measurable today and its meaning is not. Publishing vertex offsets as if they were vertices is
/// exactly the "invent fallback faces" failure ROADMAP Stage 4 warns about, so this reports the
/// record count and nothing derived from it.
///
/// Every entry point returns null rather than throwing on bytes that do not fit.
public static class ModelChunkReader
{
    // The name begins at offset 6, preceded by six zero bytes. Bounded because the name is
    // NUL-terminated and short in practice; 96 matches what AssetFormatDetector already assumes.
    public const int NameOffset = 6;
    public const int MaximumNameLength = 96;
    public const int RecordLength = 16;

    /// <summary>True when the bytes open the way a models.arc entry does.</summary>
    public static bool HasChunkHeader(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < NameOffset + 1) return false;
        for (int i = 0; i < NameOffset; i++) if (bytes[i] != 0) return false;
        return bytes[NameOffset] != 0;   // an empty name is not a chunk
    }

    /// <summary>Reads the internal name, or null when the bytes do not open like a chunk.</summary>
    public static string? ReadName(ReadOnlySpan<byte> bytes)
    {
        if (!HasChunkHeader(bytes)) return null;

        int limit = Math.Min(bytes.Length, NameOffset + MaximumNameLength);
        int length = 0;
        while (NameOffset + length < limit && bytes[NameOffset + length] != 0) length++;
        return length == 0 ? null : Encoding.ASCII.GetString(bytes.Slice(NameOffset, length));
    }

    /// <summary>
    /// Reads the transform table. Returns null when there is no header or no table at all; an
    /// empty list means the header is there and the table is not, which are different answers.
    /// </summary>
    public static ModelChunkHeader? Read(ReadOnlySpan<byte> bytes)
    {
        string? name = ReadName(bytes);
        if (name is null) return null;

        int tableOffset = FindTableOffset(bytes);
        if (tableOffset < 0) return new ModelChunkHeader(name, bytes.Length, [], -1);

        var records = new List<ModelTransformRecord>();
        int at = tableOffset;
        int index = 0;
        while (at + RecordLength <= bytes.Length)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]) != 0) break;   // the zero dword
            records.Add(new ModelTransformRecord(
                index++,
                // The first dword is the exact-zero marker, not a coordinate. Reading it again as
                // a float is harmless for its own value - 0.0f and the zero dword are the same
                // sixteen bytes - but it makes every other field shift by four if the record is
                // assembled by position rather than by name.
                Zero: 0f,
                Second: BinaryPrimitives.ReadSingleLittleEndian(bytes[(at + 4)..]),
                Third: BinaryPrimitives.ReadSingleLittleEndian(bytes[(at + 8)..]),
                Angle: BinaryPrimitives.ReadSingleLittleEndian(bytes[(at + 12)..])));
            at += RecordLength;
        }

        return new ModelChunkHeader(name, bytes.Length, records, tableOffset);
    }

    /// <summary>
    /// Locates the table by finding the first place where a zero first-dword repeats at 16-byte
    /// spacing at least four times running.
    ///
    /// <b>The spacing is the whole trick, and getting it wrong is silent.</b> An earlier version
    /// asked for four *consecutive* zero dwords, which never occurs in a real entry: the records
    /// are 16 bytes apart, so the zeros are 16 bytes apart too. Against the real models.arc that
    /// version reported no table at all, and against a fixture whose header it did find one - the
    /// opposite of the truth in both directions.
    /// </summary>
    private static int FindTableOffset(ReadOnlySpan<byte> bytes)
    {
        const int MinimumRecords = 4;
        int searchLimit = Math.Min(bytes.Length, 4096);

        for (int at = 0; at + RecordLength * MinimumRecords <= searchLimit; at += 4)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]) != 0) continue;

            int count = 1;
            while (at + (count + 1) * RecordLength <= searchLimit &&
                   BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + count * RecordLength)..]) == 0)
            {
                count++;
            }

            if (count >= MinimumRecords) return at;
        }

        return -1;
    }

    /// <summary>One line for a list row, or null when the bytes are not a chunk.</summary>
    public static string? Describe(ReadOnlySpan<byte> bytes)
    {
        ModelChunkHeader? header = Read(bytes);
        if (header is null) return null;

        string table = header.TransformTableOffset < 0
            ? "no opening table found"
            : $"{header.MatchingTransformCount} 16-byte records at offset {header.TransformTableOffset}";
        return $"Model chunk \"{header.InternalName}\", {header.Length:N0} bytes, {table} — " +
               "geometry not decoded";
    }
}