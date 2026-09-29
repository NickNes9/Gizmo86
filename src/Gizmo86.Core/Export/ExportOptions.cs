namespace Gizmo86.Core.Export;

// Which decoded formats to produce alongside the raw copy. Raw is not a choice: every entry
// is always written verbatim, and these flags add artifacts to that rather than replacing it.
// WriteManifest is last and defaulted so a caller that only wants previews can pass four
// positional flags.
public sealed record ExportOptions(
    bool WritePng,
    bool WriteJpeg,
    bool WriteBmp,
    bool WriteDds,
    bool WriteManifest = true);
