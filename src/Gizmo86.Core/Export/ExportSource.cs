namespace Gizmo86.Core.Export;

// Where the export was read from. Recorded verbatim so a manifest describes the machine it
// actually came from, not a normalised path: the directory is a human-readable record of
// provenance, and nothing reads it back to locate files.
public sealed record ExportSource(string DataDirectory);
