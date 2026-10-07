namespace Gizmo86.Core.Export;

// Two vocabularies, deliberately separate. Format* names the file that was written; the
// conversion ids name how it was produced. They are recorded independently rather than one enum
// doing both jobs, so a converter can be re-versioned without the format it happens to emit
// moving underneath it.
public static class ExportConversions
{
    // The written formats, as they appear in ExportArtifact.Format.
    public const string FormatRaw = "raw";
    public const string FormatPng = "png";
    public const string FormatDds = "dds";
    public const string FormatJpeg = "jpeg";
    public const string FormatFbx = "fbx";

    // The converter ids, as they appear in ExportArtifact.Conversion (null means no conversion,
    // so the raw copy is the absence of a converter rather than an id of its own). Each is
    // versioned: an id that changes meaning becomes a new id, so an old manifest still names
    // the converter that produced its files.
    public const string Raster = "gizmo86-image-1";  // PNG, written by PngWriter
    public const string Dds = "gizmo86-dds-1";       // DXT1/DXT3 passthrough
    public const string Jpeg = "gizmo86-jpeg-1";     // SkiaSharp JPEG, alpha flattened
    public const string Fbx = "gizmo86-fbx-1";       // ASCII FBX, sidecar PNG textures
}
