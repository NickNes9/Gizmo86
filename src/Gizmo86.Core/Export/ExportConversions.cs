namespace Gizmo86.Core.Export;

// Two vocabularies, deliberately separate. Format* names the file that was written; the
// conversion ids name how it was produced. An entry can be written as PNG by two different
// converters, and the two facts are recorded independently rather than one enum doing both jobs.
public static class ExportConversions
{
    // The four written formats, as they appear in ExportArtifact.Format.
    public const string FormatRaw = "raw";
    public const string FormatPng = "png";
    public const string FormatJpeg = "jpeg";
    public const string FormatBmp = "bmp";
    public const string FormatDds = "dds";

    // The converter ids, as they appear in ExportArtifact.Conversion (null means no conversion,
    // so the raw copy is the absence of a converter rather than an id of its own). Each is
    // versioned: an id that changes meaning becomes a new id, so an old manifest still names
    // the converter that produced its files.
    public const string Raster = "gizmo86-image-1";  // PNG, BMP
    public const string Jpeg = "gizmo86-jpeg-1";     // JPEG, with alpha flattened onto black
    public const string Dds = "gizmo86-dds-1";       // DXT1/DXT3 passthrough
}
