namespace Gizmo86.Core.Export;

// Which decoded formats to produce alongside the raw copy. WriteRaw controls the original
// bytes; raw was originally always written, and making it deselectable keeps that the default
// without burying it inside "PNG + DDS". PNG is this repository's own BCL writer; DDS wraps
// the game's DXT payload without touching the pixels; JPEG uses SkiaSharp and flattens
// alpha onto an explicit background. Keep the raw TXFL available: conversions are lossy
// or lossy-adjacent and are not the archival copy.
//
// The Fbx* settings are the importer-facing presentation choices: how big the model arrives,
// whether its axes are turned into Blender's, and whether texture V is mirrored to FBX's
// bottom-left origin. All three are visible in the export dialog.
//
// The run manifest is opt-in: ordinary exports should contain only the requested game assets.
public sealed record ExportOptions(
    bool WritePng,
    bool WriteDds,
    bool WriteManifest = false,
    bool WriteRaw = true,
    bool WriteJpeg = false,
    int JpegQuality = 90,
    bool JpegFlattenOntoBlack = true,
    bool WriteFbx = false,
    double FbxScale = 10.0,
    bool FbxYupToZup = true,
    bool FbxFlipTextureV = true,
    bool FbxIncludeAnimations = false,
    bool FbxOrientBonesForBlender = true,
    bool WriteWav = false,
    bool WriteJson = false,
    bool WriteText = false,
    bool WriteJbsp = false)
{
    public Models.FbxExportOptions FbxOptions => new(FbxScale,
        FbxYupToZup ? Models.FbxAxisMode.YupToZup : Models.FbxAxisMode.AsStored,
        FbxFlipTextureV, FbxOrientBonesForBlender);
}
