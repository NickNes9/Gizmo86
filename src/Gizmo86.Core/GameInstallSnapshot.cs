namespace Gizmo86.Core;

public sealed record ArchiveSnapshot(string Name, long Length, string Sha256);

public sealed record GameInstallSnapshot(
    string GameDirectory,
    string ExecutableSha256,
    string IndexSha256,
    IReadOnlyList<ArchiveSnapshot> Archives);

