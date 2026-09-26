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
    IReadOnlyList<ArcEntry> Entries);
