# Startup still image trace (2026-10-06)

Snapshot: `gizmo-camera-r02a/display-input-capture-01/module.bin`, mapped base `0x400000`. Static inspection only; no game process interaction.

## Confirmed asset lead

- Module string at VA `0x8AD224`: `Data/Splash.arc`.
- Module string at VA `0x8AD234`: `FB_texture%d.bmp`.
- Callback `0x696F00` references `Data/Splash.arc`. Under global byte `0x93EB98`, it calls archive loader `0x714C39` with 512x512 dimensions, then calls `0x696690` and stores the result at object `+0x34`.
- Callback `0x6973E0` formats sequential `FB_texture%d.bmp` names using global counter `0x925D48`, and passes the name and object field `+0x28` to archive-entry routine `0x714C1F`.
- The callbacks are present in a resource-method table near `0x8AD264`; a direct ownership link from this asset object to `EStartupCheckUi` is not established.
- Repository research describes `Splash.arc` as 512x512 BMP content containing the Pitfall logo and publisher marks. This only characterizes the archive, not which member is displayed at startup.

## Startup UI boundary

- `EStartupCheckUi` vtable begins at `0x895960`; constructor references at `0x573687` and `0x573756` establish the class construction path.
- Vtable slot 13 (`+0x34`) is `0x56F9D0`. It iterates child pointers and delegates to each child’s vtable slot `+0x8`; this is not itself the image producer.
- Startup class slot 8 is `0x613A80`; inspected code did not prove it submits an image.

## Known generic render path

- Existing trace identifies `EUIMenu` vtable `0x8A6398`, slot 13 -> image producer `0x63D3E0`.
- Producer uses render context `+0xC8`, opcode `0x29` (decimal 41); image handler `0x69C760` reaches D3D `DrawIndexedPrimitiveUP` at `0x69CC35`.
- This is the likely diagnostic boundary to correlate with the startup Splash resource. Startup-time owner/descriptor identity at this boundary remains unobserved.

## Next useful diagnostic

Capture owner/descriptor and texture identity at the generic image producer during startup, then compare with the archive object produced through `0x696F00` / `0x6973E0`. Do not infer that all Splash archive members or all full-screen images use the same fit rule.
## 2026-10-12: dedicated startup still Fit hook

The 2026-10-12 DrawTrace capture recorded a full-backbuffer indexed-UP image submitted from caller return address 0x0069C752 (call instruction at 0x0069C74C) with a bound 512x512 texture. The video renderer uses a separate callsite (0x69E72E). The startup still now has a dedicated Fit wrapper at 0x69C74C: it derives the displayed source aspect from the bound texture dimensions and the quad's active UV rectangle, then centers the complete image within the backbuffer. It only changes a large textured quad rendered to the main backbuffer when its geometry covers the full frame.

This build is staged only in D:\Games\Pitfall - TLE - disposable\Game. Diagnostic DLL SHA-256: 5DFDCC6DE61765FB8E1A29638547B1DBACCB1D55F478AB21160286E4603DFE02. Build output is an i386 DLL with undecorated Direct3DCreate9 and Direct3DCreate9Ex exports. The installed game was not modified.

Runtime visual confirmation is pending. The DrawTrace capture identifies the submission boundary and texture dimensions; the new helper logs the active source aspect when the startup image is drawn. A screenshot is still needed to accept the image framing and confirm the captured texture is the stretched opening still the user reported.

## 2026-10-13: font proportions and the startup splash frame

The decoded Pitfall Harry font atlas is 512x512 and the system-font atlas is 512x256. These are packed glyph textures, so their bitmap dimensions do not establish the display aspect of either the font or the startup image. The runtime glyph path builds quads from font metrics and the selected display dimensions (`RUNTIME-UI-TRACE.md`, Font glyphs). In the disposable 1920x1080 run, the accepted UI transform uses X=0.75, Y=1.0 and a 240-pixel horizontal offset: glyph geometry stays proportional inside the centered 1440x1080 (4:3) UI area. This supports a 4:3 logical UI layout; it does not by itself prove the splash framing.

The startup still uses a separate full-screen draw call (`0x69C74C`) and the game asset is a 512x512 image. The earlier source-aspect fit therefore made the still appear square at 16:9. The user clarified that the intended opening splash frame is 4:3. The dedicated startup path now fits the image into a centered 4:3 frame, while ordinary fullscreen stills continue to use their source aspect and Bink video FIT remains based on each clip's dimensions. The Edge of Reality clip is 512x448; it is not overridden to 4:3.

The release DLL built successfully as i386, with the two required undecorated Direct3D exports. It is staged only in `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll` (SHA-256 `9E43C592A802231EF0E35304E463818B0BAEDBF2B8D3ACD4E3A75021387336AE`). Visual acceptance of the splash framing is pending. This build does not diagnose or fix the remaining Shaman Shop underline and pause-menu background issues.