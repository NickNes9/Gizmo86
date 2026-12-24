namespace Gizmo86.Core.Archives;

public sealed record ArcHeader(uint TableOffset);

public sealed record ArcEntry(
    string Name,
    long Offset,
    long Size,
    uint StoredCrc,
    long StoredTimestamp);

public sealed record ArcArchive(
    string? SourceName,
    long Length,
    ArcHeader Header,
    IReadOnlyList<ArcEntry> Entries,
    // Optional rather than required so the many existing call sites that build an ArcArchive by
    // hand - tests mostly - keep compiling, and default to the PC layout, which is what every
    // one of them is describing.
    ArcByteOrder ByteOrder = ArcByteOrder.LittleEndian,
    ArcTablePosition TablePosition = ArcTablePosition.AfterPayloads);
