namespace Gizmo86.Core.Catalog;

public sealed record ArchiveDiscovery(
    string Archive,
    string? Category,
    IReadOnlyList<AssetCatalogEntry> Entries,
    string? Note,
    bool IsStandaloneImage = false);
