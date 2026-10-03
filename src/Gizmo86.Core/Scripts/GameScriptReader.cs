using System.Buffers.Binary;

namespace Gizmo86.Core.Scripts;

// What a scripts.arc entry is, as far as it has been established.
//
// These are the game's event scripts. The installed scripts.arc holds 3,584 of them, named in
// plain English by whoever wrote the level design - "a01-nicole movie", "b03-cave droplets stop",
// "harry_shut_up" - and the names are the most useful thing about the archive.
//
// The payload is binary and is NOT text. Every entry begins with a dword whose value is an event
// type tag, and the bytes after it do not decode as ASCII or UTF-16. The five recurring dwords
// immediately after the tag are the same in every entry examined (0x52C91BCF, 1, 0x0000CF1B,
// 0xF76B628F, 0x1AFA_C8D1), which is what a fixed preamble followed by a tag-specific body looks
// like. Nothing here interprets the body.
//
// So this type reports what is proven - a tag, and whether the payload is text - and deliberately
// publishes no opcode table. Stage 5 is where the body gets decoded, and a reader that guessed
// at it now would only have to be undone.
/// <param name="Length">Payload length, excluding the leading tag.</param>
/// <param name="TypeTag">The event type. 1..64 covers 3,270 of the installed 3,584 entries.</param>
/// <param name="PayloadLooksTextual">Whether the body passes a printable-byte test. Almost never true.</param>
public sealed record GameScriptEntry(
    string EntryName,
    int Length,
    uint TypeTag,
    bool PayloadLooksTextual,
    string FormatName)
{
    /// <summary>
    /// True when the tag is in the range the installed archive actually uses. Measured across all
    /// 3,584 entries on 2026-10-02: the bulk sit in 1..64, with a long thin tail to 462.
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
    /// A cheap check for whether the body is readable text. The archive's own detector calls
    /// these "script entries" on the strength of the tag alone, so this is a separate question:
    /// Stage 5 exists precisely because the answer is usually no.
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