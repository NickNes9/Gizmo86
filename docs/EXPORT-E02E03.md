# Export stages E02/E03 â€” implementation record

2026-10-07. Implements the JPEG and FBX halves of [SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md).

## E02 â€” JPEG

- SkiaSharp 3.119.4 added to `Gizmo86.Core` (the imaging stack Avalonia already carries); `Textures/Encoding/JpegWriter.cs` flattens alpha onto an explicit black/white background before encoding, records `alphaDropped: true` in the manifest artifact, and carries a versioned converter id `gizmo86-jpeg-1` (`ExportConversions.Jpeg`). No BCL JPEG encoder exists, so no other dependency was added.
- `ExportOptions.WriteJpeg` / `JpegQuality` (1â€“100, dialog slider default 90) / `JpegFlattenOntoBlack`; CLI `--formats` accepts `jpeg`. DDS writers and their mip/format caps are unchanged.
- Verified end to end: `Models`â†’`Textures/quickclaw_body` exported with `--formats jpeg,png,raw`; the `.jpg` opens as a valid baseline JPEG (256x256, RGB, alpha flattened) via PIL.

## E03 â€” FBX

- Writer choice: a dependency-free, in-repository **ASCII FBX 7.4** writer (`Models/FbxWriter.cs`), consistent with the repository's BCL-only PNG writer precedent and with Assimp's documented "binary FBX export is experimental" status for the native SDK path. Binary FBX and texture **embedding** are not implemented and are not advertised in the dialog.
- Scene mapping: one Geometry per `SurfacePart` (Vertices, PolygonVertexIndex with negative winding, LayerElementNormal/UV by polygon vertex, LayerElementMaterial AllSame, and the mandatory `Layer:` block that Assimp requires to wire layers to attributes), one Model node per part, one lambert Material per part, Texture+Video nodes for parts whose material resolves via `ModelSurfaceReader.Load`. Textures are written as sidecar PNGs into `<model>.fbm/`, deduplicated by name/dimensions. Unresolved materialâ†’texture ids are emitted as explicit notes.
- Validation: real export of installed `Models/quickclaw` (`--formats fbx`) imports through `assimp_py` (`Process_Triangulate`): 79 meshes, 79 materials, one non-null UV set and normal set per mesh, UV/normal presence confirmed. That import is the acceptance evidence; opening in Blender/Unity remains user-confirmable.
- **Blender compatibility:** see [FBX-ASCII-COMPATIBILITY.md](FBX-ASCII-COMPATIBILITY.md) for the Threaded ASCII parse error, its cause and the ufbx-based verification. Summary: Blender reported Threaded ASCII parse error on a real export while Assimp imported the same file. Cause: every array was written as one physical line, and a 1,125-value Vertices array runs to ~12 KB. Blender's FBX ASCII tokenizer reads into a fixed token buffer and fails on it; Assimp streams tokens and accepts it. Fix: arrays wrap at twelve values per line (longest line is now 171 characters), with a test asserting the bound, balanced braces, array counts and the complemented polygon encoding.
- Limits carried in docs: rig/animation export depends on the separate rig/animation research; UV/axis conventions pass through from the reader that the preview uses and should be spot-checked in a target importer; DDS mips and binary/embedded packaging remain open.
