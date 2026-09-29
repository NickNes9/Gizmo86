namespace Gizmo86.Core.Export;

// Which decoded formats to produce alongside the raw copy. Raw is not a choice: every entry
// is always written verbatim, and these flags add artifacts to that rather than replacing it.
// PNG is this repository's own BCL writer; DDS wraps the game's DXT payload without touching
// the pixels. There is no third raster format: BMP and JPEG were removed as unwanted, and the
// one imaging encoder this project carried existed only to produce them, so writing a bitmap
// here needs no package at all.
//
// WriteManifest stays last and defaulted so a caller wanting only previews can pass two
// positional flags.
public sealed record ExportOptions(
    bool WritePng,
    bool WriteDds,
    bool WriteManifest = true);
