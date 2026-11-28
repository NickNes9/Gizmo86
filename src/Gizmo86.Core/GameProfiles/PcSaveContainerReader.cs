using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Gizmo86.Core.GameProfiles;

/// <summary>
/// Reads the portions of the supported PC save container that are understood.
/// The per-slot payload stays opaque and is never rewritten here.
/// </summary>
public static class PcSaveContainerReader
{
    public const int ExpectedLength = 0x60400;
    public const int PrefixLength = 0x400;
    public const int SlotCount = 4;
    public const int SlotStride = 0x18000;
    public const int SlotHeaderLength = 0x24;
    public const int SlotPayloadOffset = 0x400;
    public const int SlotPayloadLength = 0x17C00;

    public static PcSaveContainerRead Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length != ExpectedLength)
                return PcSaveContainerRead.Invalid($"Unexpected size: {stream.Length:N0} bytes; this PC save format is {ExpectedLength:N0} bytes.", stream.Length);

            byte[] bytes = new byte[ExpectedLength];
            stream.ReadExactly(bytes);
            string hash = Convert.ToHexString(SHA256.HashData(bytes));
            var slots = new List<PcSaveSlotSummary>(SlotCount);
            for (int index = 0; index < SlotCount; index++)
            {
                int headerOffset = PrefixLength + index * SlotStride;
                uint[] words = new uint[SlotHeaderLength / sizeof(uint)];
                for (int word = 0; word < words.Length; word++)
                    words[word] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(headerOffset + word * sizeof(uint), sizeof(uint)));

                // The native save writer stores elapsed time as hours, minutes, seconds
                // in words 0..2, and writes zero to byte +0x20 for the active saved slot.
                // Unused slots in a captured PC file have byte +0x20 set to one.
                byte emptyFlag = bytes[headerOffset + 0x20];
                bool isUsed = emptyFlag == 0;
                bool timeIsPlausible = words[1] < 60 && words[2] < 60;
                var raw = words.Skip(3).ToArray();
                slots.Add(new PcSaveSlotSummary(index + 1, headerOffset,
                    isUsed, timeIsPlausible ? words[0] : null,
                    timeIsPlausible ? (int)words[1] : null,
                    timeIsPlausible ? (int)words[2] : null,
                    raw, bytes[headerOffset + 0x20]));
            }

            return PcSaveContainerRead.Valid(bytes.LongLength, hash, slots);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return PcSaveContainerRead.Invalid(error.Message, null);
        }
    }
}

public sealed record PcSaveSlotSummary(
    int SlotNumber,
    int HeaderOffset,
    bool HasSave,
    uint? PlayTimeHours,
    int? PlayTimeMinutes,
    int? PlayTimeSeconds,
    IReadOnlyList<uint> UndecodedHeaderWords,
    byte RawEmptyFlag)
{
    public string PlayTimeText => HasSave && PlayTimeHours is uint hours && PlayTimeMinutes is int minutes && PlayTimeSeconds is int seconds
        ? $"{hours:D2}:{minutes:D2}:{seconds:D2}"
        : HasSave ? "Time unavailable" : "Empty";
}

public sealed record PcSaveContainerRead(bool IsValid, string Message, long? Length, string? Sha256,
    IReadOnlyList<PcSaveSlotSummary> Slots)
{
    public static PcSaveContainerRead Valid(long length, string sha256, IReadOnlyList<PcSaveSlotSummary> slots) =>
        new(true, "PC save container decoded.", length, sha256, slots);

    public static PcSaveContainerRead Invalid(string message, long? length) =>
        new(false, message, length, null, []);
}
