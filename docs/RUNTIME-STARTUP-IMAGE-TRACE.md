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
