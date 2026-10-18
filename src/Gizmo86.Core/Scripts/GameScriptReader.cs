using System.Buffers.Binary;

namespace Gizmo86.Core.Scripts;

// Compatibility probe retained for earlier callers and its existing tests. It is superseded by
// GameScriptDisassembler: the leading dword is the serialized object count, not an event type tag.
// The rest of the payload is not a fixed preamble; it contains a type table and packed objects.
/// <param name="Length">Payload length after the first four-byte field.</param>
/// <param name="TypeTag">Legacy property name for the first dword; on scripts.arc it is an object count.</param>
/// <param name="PayloadLooksTextual">Whether the body passes a printable-byte test. Almost never true.</param>
public sealed record GameScriptEntry(
    string EntryName,
    int Length,
    uint TypeTag,
    bool PayloadLooksTextual,
    string FormatName)
{
    /// <summary>
    /// Compatibility heuristic only: true when the first dword lies in 1..64. This does not
    /// identify the script type; scripts.arc's object count ranges up to 462.
    /// </summary>
    public bool TagInCommonRange => TypeTag is >= 1 and <= 64;
}

public static class GameScriptReader
{
    // The tag occupies the first dword; the rest is a fixed preamble and a body whose shape
    // depends on the tag.
    public const int TagLength = 4;

    public static GameScriptEntry? Read(ReadOnlySpan<byte> bytes, string entryName)
    {
        if (bytes.Length < TagLength) return null;

        uint tag = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        return new GameScriptEntry(
            entryName,
            // Payload length, excluding the tag: the tag is this reader's framing, not part of
            // the script, and a caller comparing against the archive's stored entry size needs
            // to know that.
            bytes.Length - TagLength,
            tag,
            LooksTextual(bytes),
            "Game event script (binary)");
    }

    /// <summary>
    /// A cheap legacy check for whether the bytes after the first dword are mostly printable.
    /// The current scripts.arc decoder validates the serialized object table instead; this ratio
    /// is not a format detector.
    ///
    /// The test is a ratio of printable bytes over the bytes after the tag, and it is deliberately
    /// conservative. A body that is mostly zeros fails it, which is right - a mostly-zero body is
    /// a struct or an argument blob, not a script a person can edit.
    /// </summary>
    public static bool LooksTextual(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length <= TagLength) return false;

        ReadOnlySpan<byte> body = bytes[TagLength..];
        int printable = 0;
        foreach (byte b in body)
        {
            if (b is (>= 0x20 and <= 0x7E) or 0x09 or 0x0A or 0x0D) printable++;
        }

        // A third is generous on purpose: it answers "could a person read this" rather than
        // "is this exactly ASCII", and a false positive here would put binary in a text preview.
        return (double)printable / body.Length >= 0.75;
    }
}
