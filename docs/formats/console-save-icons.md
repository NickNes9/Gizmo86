# Console save icons in `binaries.arc`

**Status (2026-11-07):** user reports that general PS2 ARC model and texture previews work, and now confirms the memory-card ICN color is brown. The current follow-up corrects a separate hard triangular lighting artifact by honoring ICN-authored normals when deciding preview face orientation. This shading correction is source-implemented; app visual acceptance is pending.

The installed PC archive `Game/data/binaries.arc` contains only three console save icons:

| Stored entry | Size | Format | Gizmo support |
| --- | ---: | --- | --- |
| `memory card icon_ps2.ICN` | 43,624 B | PS2 Content Browser 3D icon | textured static mesh preview; original `.ICN`, embedded-texture PNG, and static FBX export |
| `xbox_memcard_icon_small.xbx` | 4,096 B | Xbox XPR0 texture | image preview; original `.xbx`, PNG, JPEG, and DXT1 DDS export |
| `xbox_memcard_icon.xbx` | 10,240 B | Xbox XPR0 texture | image preview; original `.xbx`, PNG, JPEG, and DXT1 DDS export |

Raw export remains byte-for-byte. Converted export writes convenience files beside the original and never writes into the game archive.

## PS2 `.ICN`

The local icon begins with magic `0x00010000`, one shape, texture-type flags `7`, reserved float `1.0`, and 450 vertices. Positions, normals, UVs, and colors are per-vertex; position/normal/UV XYZ components use signed 16-bit fixed point with twelve fractional bits. Vertices are emitted in triangle-list order. The preview uses shape 0 and the embedded 128×128 16-bit texture. For this exact `memory card icon_ps2.ICN` (SHA-256 `F1BE6DE647975C1AE1349644DD81DF3DFE030A34FFBB8ABA6FD4FB4C9F76971C`), mapping low/middle/high five-bit channels to RGBA red/green/blue produces the expected brown cover; mapping high/middle/low to red/green/blue produces the blue cover seen in the failed candidate. The icon alpha bit is treated as unreliable and rendered opaque. Preview and PNG/FBX texture export share this decoded texture. When the texture-type bit indicates RLE, the reader expands the 16-bit run stream to 16,384 pixels before conversion. The format references describe a 16-bit channel conversion, but the local screenshot comparison is the acceptance anchor for this asset: [PS2 Developer Wiki](https://www.psdevwiki.com/ps2/ICN_Files), [DISC-Manchester / PS2-ICON-PARSER](https://github.com/DISC-Manchester/PS2-ICON-PARSER/blob/new/icon.js#L2337-L2379). The parser source labels its conversion BGR5A1-to-RGB5A1; applying that mapping directly to Gizmo RGBA was visually wrong for this file.

The original ICN is the archival export. FBX is a static shape-0 mesh with the embedded texture as a PNG sidecar; the PS2 icon's animation curves are not transferred into FBX, and the preview does not play them. The preview now interpolates the ICN's per-vertex normals for smooth directional lighting and multiplies its RGB tint into the sampled texture. FBX exports retain the parsed normals and colors as per-polygon-vertex layers. The local entry has a uniform RGB tint (`74,74,74`) and zero alpha; the importer treats that alpha as unused so the model remains opaque. A fixed key and two fill lights approximate the PS2 Content Browser shading because the PC archive does not include the companion `icon.sys` light setup. The static shape does not reproduce icon animation. The preview and tint/light order follow the independently published rendering walkthrough ([caol64, Rendering PS2 Savegame 3D Icons using Python and OpenGL](https://babyno.top/en/posts/2023/10/rendering-ps2-3d-icon/)); Gizmo's renderer is a separate implementation.

### Memory-card icon cover view

The embedded atlas contains the Pitfall logo and the ICN UVs map it to the book cover. The initial preview used the generic yaw (`-0.25` radians), which looks at the spine/pages side and shows none of the logo. Using the same axis conversion and camera convention as `ModelSurfaceRasterizer`, a yaw near 160° exposes the logo-bearing cover; the ICN reader now supplies that preferred preview angle while leaving mesh coordinates and exported data unchanged. The local header has one shape and one animation frame with one key, so this file provides no alternate closed-book shape or meaningful pose sequence to select. The model still renders as the source's open-book pose. This is an asset pose limitation, distinct from the missing-logo initial-view problem.

## User preview update and color correction (2026-11-07)

The user reports that PS2 ARC model/texture previews work generally, but the memory-card ICN has toggled between brown and blue across candidates. A direct render using the current `Ps2IconReader` and `ModelSurfaceRasterizer` reproduced the blue cover before the UI bitmap stage. The prior BGR-to-RGBA mapping was therefore the cause; restoring low/middle/high packed-channel mapping to RGBA R/G/B reproduces the brown cover in Gizmo's shared preview/export decode path. This empirical mapping is specific to the local ICN until checked against another icon; it supersedes the earlier overgeneralized reading of the independent parser conversion. The exact source bytes are hash-pinned above. Visual confirmation in a fresh Gizmo build is pending.

### 3D viewport color follow-up (2026-11-07)

The user checked `memory card icon_ps2.ICN` in the BGRA experiment candidate and confirmed it was still blue. A diagnostic render from the current core reproduced blue before the Avalonia bitmap stage, ruling out the framebuffer as the cause. The BGRA experiment was reverted. The packed 5-bit channel mapping itself is now restored to the local mapping that produces the expected brown cover. This source-level render is not live app acceptance; the fresh candidate still needs the user's visual confirmation. The user's screenshot and exact local ICN bytes were used as evidence; no game archive was modified.
## Xbox `.xbx` / XPR0

Both local Xbox entries have `XPR0` magic, a 0x800-byte header area, one texture resource, and a DXT1 format register. The format register supplies the dimensions and pixel format; the currently shipped pair is 64×64 and 128×128. The reader bounds-checks the declared file size, header, data offset, dimensions, and base-level block data before decoding. DXT1/DXT3 are supported when encountered; XPR0 families with other pixel formats are identified as unsupported and remain raw-exportable.

## Provenance and references

- **Game data evidence:** the read-only PC archive `D:\Games\Pitfall - TLE\Game\data\binaries.arc`; entry names, sizes, magic, and header fields are recorded in [ARC format notes](arc.md) and [platform notes](platforms.md). No game archive was modified.
- **PS2 layout:** [PS2 Developer Wiki — ICN Files](https://www.psdevwiki.com/ps2/ICN_Files).
- **Independent parser cross-check:** [DISC-Manchester / PS2-ICON-PARSER](https://github.com/DISC-Manchester/PS2-ICON-PARSER) documents ICN shapes, triangle vertex order, texture flags, and RLE texture handling. It was consulted as a format reference; its code was not copied.
- **Xbox container and GPU fields:** [XboxDevWiki — XPR](https://xboxdevwiki.net/XPR) and [nickheyer/discoxip `xpr.go`](https://github.com/nickheyer/discoxip/blob/v1.0.0/pkg/texture/xpr.go). These were used to cross-check XPR0 resource fields and NV2A format-register extraction; no source code was copied.

See [source attribution](../SOURCE-ATTRIBUTION.md#2026-11-04--ps2-icn-and-xbox-xpr0-save-icons) for the use and limits of each reference.


### Consistent file-list thumbnail view (2026-11-07)

Model thumbnails now use the same optional preferred yaw and pitch as the full model preview. This fixes the PS2 ICN cover facing the camera in the large preview while appearing turned away in the file list. Other assets keep the prior generic camera angle unless a model supplies its own preference. The change affects preview rendering only; mesh coordinates, export orientation, raw archive data, and the game installation are untouched.

### ICN normal-orientation shading correction (2026-11-07)

The user confirmed the cover color is correct, then reported a sharp triangular shadow over the cover in Gizmo. For the exact local `memory card icon_ps2.ICN` (SHA-256 above), an offline geometry comparison found unit-length stored normals, but the average stored normal opposes the triangle winding on 119 of 150 triangles. The generic preview previously forced each imported normal to agree with the triangle winding, which is not safe for this ICN and can create abrupt lighting changes across the cover. ICN previews now use the decoded source normals to determine which side faces the camera and to light the surface, while other model formats keep the generic winding correction. The change is preview-only; exported mesh normals, UVs, texture bytes, and game archives are unchanged. The public ICN layout reference lists a separate XYZ normal record per vertex ([PS2 Developer Wiki — ICN Files](https://www.psdevwiki.com/ps2/ICN_Files)); the orientation mismatch count is measured from the local game asset, not asserted as a universal ICN rule. The user's screenshot is the visual artifact reference. A fresh Gizmo build still needs visual confirmation that the cover shadow is gone.

### PS2 ARC book-card app-only inspection (2026-11-07)

This is a separate asset path from the PC `binaries.arc` PS2 `.ICN` save icon described above. In the PS2 `MODELS.ARC`, `book_card_model` has 51 vertices, 37 triangles, 5 geometry parts, and a manual `book_card` rig match with 13 joints. Gizmo discovers the `book_card_card_idle_main`, `book_card_card_pullout`, and `book_card_card_putback` clips; the idle clip decoded and played in the model preview. The default view is extremely foreshortened/edge-on, so it does not confirm the requested Pitfall-logo cover.

In `TEXTURES.ARC`, `book_card.txfl` is a worn brown-gray 128×128 surface with no visible Pitfall logo in the preview; `book_card_cinema.txfl` is a small text-heavy page. The filtered names did not reveal a separate logo decal. `Book_Card_BG_Plane` exists as a 21-vertex, 17-triangle model and reports one linked texture, but its viewport appeared blank. These findings distinguish the book/card assets from the embedded-logo ICN atlas above; they do not prove no logo exists elsewhere in the full archive.

Gizmo’s selected-entry exporter wrote byte-exact model data, `book_card_model.fbx`, and a `book_card` PNG sidecar. It reported one decoded conversion unavailable and preserved the original bytes. Export artifacts are kept in the current candidate’s `app-only-review/ps2-book-card/` folder. This is app-only workflow evidence, not Blender import acceptance or proof that the exported book presents the wordmark correctly.

### PS2 book-card background plane alpha handling (2026-11-13)

The PS2 `TEXTURES.ARC` entry `book_card_bg_plane` was extracted read-only and matched the preserved research copy byte-for-byte (139 bytes; SHA-256 `9E7B327B14704CC58111D04E446BBF6D76A16B0CC3DBFCC8982E90EB4FAEAA84`). Its decoded 8×8 PNG is black with alpha 127 in every pixel. The textured preview previously treated every alpha below 128 as a cutout, so it discarded the entire plane and displayed it as blank. `ModelSurfaceRasterizer` now recognizes small textures with a single nonzero intermediate alpha and blends their shaded color into the preview. A read-only scan of the nine sibling PNGs found this to be the only uniform intermediate-alpha texture; the other assets keep their per-pixel alpha masks and existing cutout handling. The original TXFL bytes and exports are unchanged. This is a source-level preview change and still needs a fresh Gizmo view to confirm the plane appears correctly.

### PS2 handbook preview angle (2026-11-07)

During app-only inspection, `book_book_model` opened at a very shallow angle that made the object read as a thin strip. Dragging the viewer by roughly 80 px horizontally and 40 px vertically exposed the open pages and cover more clearly. `ModelSurfaceReader` now gives the `book_book` model a preferred initial yaw of 0.55 radians and pitch of 0.52 radians; the model viewer and thumbnail renderer both use these preferences. This is a camera default only: it does not alter model geometry, UVs, texture assignment, rig, animation, or exported bytes. The default angle change is source-implemented and still needs an app-only view check in a build containing this change. It does not add a logo to the open-book model; the logo-bearing closed save icon remains the separate `.ICN` asset described above.

### PS2 ARC book model candidate found (2026-11-07)

A full archive-name search and Gizmo selected-entry export found a stronger candidate for the book image than book_card_model:

| Entry | Size | Export link | Current conclusion |
|---|---:|---|---|
| book_book_model in MODELS.ARC | 13,660 B | FBX sidecar book2.png (101,449 B) from TEXTURES.ARC | Full book mesh and atlas; likely the logo-bearing handbook model. Still needs a rendered preview check to confirm the UVs show the expected wordmark. |
| book_card_model in MODELS.ARC | 1,263 B | FBX sidecar book_card.png (24,369 B) | Separate small card model; its texture is plain worn gray-brown with no visible logo. Not the best match for the screenshot. |

The PS2 DATA folder was searched read-only using Gizmo's ARC listing and selected-entry exporter. The first model export is under artifacts/research/ps2-book-model-export-20261107/ with a manifest, byte-exact original, FBX, and PNG texture. The extracted texture candidates are under artifacts/research/ps2-book-card-asset-scan-20261107/. Gizmo's standard scanner reached all 16 PS2 archives through a research-only directory junction; the original PS2 data was not modified.

This identifies the correct model/atlas path to preview and export. It does not yet prove that the FBX preview presents the expected logo, nor that this is the exact PS2 memory-card icon. Live Pitfall behavior is not involved.
