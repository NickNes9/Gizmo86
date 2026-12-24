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
    public const string FormatWav = "wav";
    public const string FormatJson = "json";
    public const string FormatText = "txt";
    public const string FormatJbsp = "jbsp";
    public const string FormatObj = "obj";

    // The converter ids, as they appear in ExportArtifact.Conversion (null means no conversion,
    // so the raw copy is the absence of a converter rather than an id of its own). Each is
    // versioned: an id that changes meaning becomes a new id, so an old manifest still names
    // the converter that produced its files.
    public const string Raster = "gizmo86-image-1";  // PNG, written by PngWriter
    public const string Dds = "gizmo86-dds-1";       // DXT1/DXT3 passthrough
    public const string Jpeg = "gizmo86-jpeg-1";     // SkiaSharp JPEG, alpha flattened
    public const string Fbx = "gizmo86-fbx-1";       // ASCII FBX, sidecar PNG textures
    public const string PcSampleWave = "gizmo86-pc-sample-wave-1"; // Wrap PC Xbox IMA ADPCM samples in RIFF/WAVE
    public const string PcSoundCueWave = "gizmo86-pc-sound-cue-wave-1"; // Export every confirmed cue-linked external WAV unchanged
    public const string PcAudioStreamWave = "gizmo86-pc-audio-stream-wave-1"; // Decode linked Bink audio through a caller-supplied decoder
    public const string PcSoundCueJson = "gizmo86-pc-sound-cue-map-1"; // Confirmed cue-to-sample IDs only
    public const string PcAudioStreamJson = "gizmo86-pc-audio-stream-map-1"; // Raw metadata plus exact external identity
    public const string PcFontMetadataJson = "gizmo86-pc-font-metadata-1"; // Fingerprint-gated known font profiles
    public const string PcFontAtlasPng = "gizmo86-pc-font-atlas-png-1"; // Fingerprinted font linked to a unique TXFL entry by stored ID and dimensions
    public const string PcDatasetSectionsJson = "gizmo86-pc-dataset-sections-1"; // Bounded measured section headers
    public const string PcQuickDataStructureMapJson = "gizmo86-pc-quickdata-structure-map-1"; // Candidate references only; no semantic schema asserted
    public const string PcJbspLevelMapJson = "gizmo86-pc-jbsp-level-map-1"; // Measured block layout; record meanings unresolved
    public const string PcJbspLevelBlock = "gizmo86-pc-jbsp-level-block-1"; // Exact bounded JBSP subresource extraction
    public const string PcJbspPartitionObj = "gizmo86-pc-jbsp-partition-obj-1"; // Empirical partition triangles; no level assembly or collision claim
    public const string PcStructuredText = "gizmo86-pc-structured-text-1"; // Existing bounded Text-view readers
}
