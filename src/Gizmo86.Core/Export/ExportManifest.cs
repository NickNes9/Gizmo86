namespace Gizmo86.Core.Export;

// Everything one export run produced, in the order it produced it. The order of artifacts is
// the exporter's, never a sort applied on the way out: a manifest is a record of a run, and
// reordering it would be a different record.
public sealed record ExportManifest(
    // The shape of this document, not the game. Bumped when a field changes meaning or is
    // added, so a consumer can refuse what it cannot interpret.
    int SchemaVersion,

    // Identifies the exporter that wrote the files, and so which conversions produced them.
    string ExportVersion,

    // The directory the run read from.
    ExportSource Source,

    IReadOnlyList<ExportArtifact> Artifacts);
