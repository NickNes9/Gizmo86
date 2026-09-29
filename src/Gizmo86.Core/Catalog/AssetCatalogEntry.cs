namespace Gizmo86.Core.Catalog;

public sealed record AssetCatalogEntry(
    string Category,
    string Archive,
    string EntryName,
    long PayloadOffset,
    long PayloadSize,
    uint StoredCrc,
    long StoredTimestamp);
