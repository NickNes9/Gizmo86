namespace Gizmo86.Core.Indexing;

// One record per entry of one category's archive, holding the three things the index knows
// about that entry: the CRC32 the archive records, and the byte range it occupies. There is no
// name, and that is the defining limitation of the format rather than an omission here - the
// index is a parallel manifest, so entry N of a category is entry N of the archive that
// category names, and a caller wanting a name has to read the archive to get it.
public sealed record AssetIndexEntry(uint StoredCrc, long Offset, long Size);

public sealed record AssetIndexCategory(string Name, IReadOnlyList<AssetIndexEntry> Entries);

public sealed record AssetIndex(
    string? SourceName,
    long Length,
    IReadOnlyList<AssetIndexCategory> Categories,
    // Optional so the hand-built AssetIndex values in the parity tests keep compiling; those
    // describe a little-endian file, which is what the default is.
    AssetIndexByteOrder ByteOrder = AssetIndexByteOrder.LittleEndian);
