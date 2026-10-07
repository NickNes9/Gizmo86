# Gizmo 86 export choice research

Planning note for the follow-up implementation roadmap. Repository inspection was read-only; no build or test was run. The existing `docs/EXPORT-AS-PLAN.md` explicitly deferred JPEG and FBX, but the user's latest request supersedes that decision. Plan those formats as requested and expose them only when the corresponding writer is implemented and the selected asset is compatible.

## Current state and source pointers

- `src/Gizmo86.Desktop/MainWindow.axaml:64-75` puts **Include PNG** and **Include DDS** beside the three export buttons. `MainWindow.axaml.cs:252-264` always chooses a new output folder and passes those two global booleans into the catalog export. Remove the checkboxes and route each export command through an Export As choice dialog.
- `src/Gizmo86.Core/Export/ExportOptions.cs` can only request PNG and DDS; raw is always written. `AssetExporter.cs:192-239` copies the original payload, decodes TXFL for PNG, and wraps existing DXT1/DXT3 bytes for DDS.
- PNG uses the in-repository BCL writer (`Textures/Encoding/PngWriter.cs`): RGBA8 output, with alpha retained. No imaging package is currently referenced by `Gizmo86.Core.csproj`. JPEG therefore needs a selected/maintained encoder, a quality setting, and an explicit alpha-to-background policy. JPEG loses alpha and is lossy; show a short notice and preserve the raw TXFL source alongside it by default.
- DDS is currently byte-preserving for supported compressed payloads, not a general texture conversion: `DdsWriter.BuildDds` accepts single-mip DXT1/DXT3, dimensions divisible by 4, and exactly sized bodies. Existing exporter skips unsupported encoding, mipmapped input, or invalid block dimensions with a reason. Keep those per-entry capability results in the dialog/export summary; don't offer DDS globally as if every TXFL can become DDS.
- `ModelSurfaceReader` in `src/Gizmo86.Core/Models/ModelSurface.cs` reads mesh positions, UVs, triangle indices and material IDs, and `Load` resolves model material IDs against available texture entries. `CatalogViewModel.cs` already uses that loader for the preview. `docs/formats/assets.md` records model-to-texture links by stored ID: 197 of 375 distinct model material IDs resolve to textures; unresolved references are a known condition, not necessarily a bad model. This is useful input for export, but it is not an FBX writer or proof of complete model fidelity.
- No native FBX/glTF writer is present in the current Core project. Existing GLB/glTF entries in `EXPORT-AS-PLAN.md` are future roadmap items, not implemented output. FBX implementation must construct a standard scene (meshes, material assignments, UVs, axis/unit policy; later rig/animation only after proven) and add a real writer/dependency or an independently maintained serializer. Treat current parser gaps and preview helper geometry as explicit fidelity limits.

## Recommended user flow

1. Remove the two toolbar checkboxes. Keep the three export entry points, but open one Export As dialog before destination selection/export. Dialog options adapt to scope and detected payloads.
2. For a texture selection, show **Original TXFL**, **PNG**, **DDS (compatible textures only)**, and **JPEG** once its encoder is available. Original should remain selected/included as the archival source unless the user deliberately chooses a converted-only export. For mixed/bulk selection, provide a format profile per asset family and an **include originals** choice; report supported, raw-only, skipped and linked outputs before writing.
3. For a model selection, offer **FBX** once the writer is available, with **Embed textures** and **Write related textures alongside the model** as mutually exclusive packaging choices. Add **also save original texture files** as a separate preservation choice where useful. Include the source model bytes by default in a companion/originals area or leave this as a clear option; don't claim model conversion is lossless.
4. Preserve distinct output paths and report missing/unresolved texture IDs. Export output into staging and publish together only on success so an FBX never appears complete without its selected companions.

## Format and packaging decisions

- **PNG:** Existing RGBA8 decode path; preserves decoded pixels and alpha, but cannot restore TXFL-specific encoding, mipmaps or metadata. Keep the original TXFL available.
- **DDS:** Existing passthrough can retain DXT1/DXT3 blocks and avoid recompression, but current code rejects mips. Preserve this exact constraint until a mip-aware writer is added. Do not re-encode unsupported source formats and label the result DDS.
- **JPEG:** New encoder/dependency work. Define quality and opaque-background behavior; show alpha loss and lossy conversion. JPEG is reasonable for interchange/previews, not the default archival copy.
- **FBX texture embed:** Technically a supported FBX workflow. Autodesk's SDK documents `EXP_FBX_EMBEDDED`: true embeds media in **binary FBX only**, while false writes relative references; importing embedded media extracts files to a sibling `.fbm` folder. Therefore the dialog must explain that embedded binary FBX is one-file portable when handled by compatible readers, and that a reader may materialize a `.fbm` folder. An ASCII FBX choice should not claim embed support.
- **FBX sidecars:** Write the converted ordinary image files referenced by the FBX next to it, with relative paths, and stage them as one package. Game textures are TXFL, so the embedded/linked FBX image should be converted to a supported standard raster such as PNG (or JPEG only when opaque/lossy is accepted); a `.txfl` companion can preserve the native source but must not be represented as a standard FBX-readable texture. The current export manifest's source IDs can describe that relationship.
- **Writer choice:** Assimp's official project documentation lists FBX export as experimental, while its exporter registry exposes binary and ASCII FBX formats. This is a plausible first implementation candidate, but its experimental status and exact embedded-media support must be proven against target applications before marking FBX generally supported. Another path is Autodesk FBX SDK, whose documentation explicitly exposes the media-embedding control; its SDK/runtime and licensing/platform implications need review before selecting it. Do not silently assume a .NET package is equivalent to the native SDK.
- Keep GLB as an optional future comparison/export target if it becomes the more reliable self-contained model output, but retain FBX in the requested plan; it is not a substitute for the requested choice.

## Implementation slices for parent roadmap

1. **Dialog contract/UI:** remove toolbar toggles; introduce a format/capability model for single and bulk export; put family-specific choices in Export As; distinguish raw/original from converted output; preserve the current bulk behavior as the default profile where practical.
2. **Texture formats:** wire current PNG and capability-filtered DDS choices; add JPEG encoder and alpha/quality settings; include conversion/loss information in manifest and user result. Do not duplicate TXFL decoding.
3. **FBX writer proof:** choose native dependency/serializer; map `ModelSurface` parts, triangles, UVs and material IDs; resolve available texture links; verify axis, units, winding and material mapping; define treatment of helpers/unresolved IDs. Prove import and texture appearance in target software before enabling the menu item broadly.
4. **Texture package:** implement embedded binary FBX or relative image sidecars as the chosen writer supports; preserve TXFL source as companion when selected; stage model and related images atomically; ensure relative references stay valid after final placement.
5. **Bulk profiles and coverage:** allow format per family for mixed selections, with raw-only fallback and clear skips. Update the capability/coverage matrix only after each converter is demonstrated.

## Primary references

- Autodesk FBX SDK IO settings, including binary-only embedded media and `.fbm` extraction on import: https://help.autodesk.com/cloudhelp/2020/ENU/FBX-Developer-Help/files/importing_and_exporting_a_scene/FBX_Developer_Help_importing_and_exporting_a_scene_io_settings_html.html
- Assimp official exporter registry includes FBX binary/ASCII: https://github.com/assimp/assimp/blob/master/code/Common/Exporter.cpp
- Assimp official file format support page labels FBX export experimental: https://github.com/assimp/assimp/blob/master/doc/Fileformats.md
- Assimp official texture documentation distinguishes embedded image data from external image paths: https://github.com/assimp/assimp/blob/master/doc/dox.h

