# Crop state trace: cached mode descriptor and later viewport setup

Date: 2026-10-05
Scope: read-only static analysis of the saved process image and capture artifacts. No game launch/close, code edits, tests, or D3D vtable changes were performed for this trace.

## Finding

The user-confirmed top-left crop has a concrete engine-state explanation. The bridge synchronizes the global dimensions, renderer mode, and stored presentation parameters to 1280x720, and the earlier live diagnostic read the initial viewport and render target as 1280x720. However, the engine retains a selected `D3DDISPLAYMODE` in a heap array as 1600x1200. Two later viewport setup paths read that cached entry and submit its dimensions to `IDirect3DDevice9::SetViewport`. A viewport larger than the 1280x720 target clips the rendered image at its top-left when presented, consistent with the reported appearance.

This is strong cause evidence, but not a captured GPU draw trace: the saved captures do not record the exact viewport arguments submitted during the later menu/gameplay frames. Scissor and final Present source/destination rectangles remain unclassified.

## Evidence and provenance

- `docs/RUNTIME-R02A.md` records the user's crop acceptance failure after the client was corrected to 1280x720. It also records that the failed first-device vtable-copy diagnostic observed initial `GetViewport=1280x720` and render-target description `1280x720`, and crashed before it could log any hooked calls. That diagnostic is withdrawn.
- `docs/RUNTIME-DISPLAY-BRIDGE.md` records the bridge readback: globals at `0x940D98/0x940D9C`, renderer mode at `0x926790+0x28/+0x2C`, and stored presentation width/height are all 1280x720; stored Windowed is 1.
- Saved module image provenance: `gizmo-camera-r02a/live-api-capture-01/module.bin` (image SHA-256 `b2a088da5217de2a62a83f67f5268224576d1c95d2b6a73d0f6c21008876c3af`, preferred base `0x400000`). The same image is represented by `engine-display-capture-01/module.bin`, whose SHA-256 is `4cdd8c6a6a6b4e51befc71ed0845fa36171455644a73c3900506071b81bdbc5bee` for the bridge run.
- The fresh live heap readback supplied during this trace records owner vtable `0x8A9710`, logical/default dimensions `640x480`, selected index 0, mode count 56, descriptor pointer `0x03D5A880`, and selected descriptor `[1600,1200,60,21]`, while the synchronized globals and presentation fields are `[1280,720]`.

## Static path

The display-mode owner is the object at `0x920E00`, with vtable `0x8A9710`. Its selected-entry pointer and index are stored at `+0xD4` and `+0xDC`; entries are 16-byte `D3DDISPLAYMODE` records. The live readback confirms the selected entry still contains 1600x1200 after bridge synchronization.

At `0x6679A0`, the mode initialization path enumerates display modes into the descriptor array. It derives owner fields `+0x0C/+0x10` from its logical/default mode geometry before replacing the selected descriptor width/height with globals at `0x667BDE` and `0x667BFC`. The bridge's post-CreateDevice synchronization updates those globals and the renderer/presentation state, but the already-created descriptor remains stale. The live values `+0x0C/+0x10=640x480` are separate logical/default fields and should not be changed as a crop fix.

The later viewport writers are direct consumers of the selected cached descriptor:

- `0x699D20` loads `index=[0x920EDC]` and `modes=[0x920ED4]`, reads selected width/height at entry offsets `+0/+4`, builds `{X=0,Y=0,Width=mode.Width,Height=mode.Height,MinZ=0,MaxZ=1}`, then calls the renderer device's vtable slot `+0xBC` at `0x699E38` (`SetViewport`).
- `0x69B150` reads the same selected width/height. It derives an inset from caller geometry and builds `{X=0,Y=inset,Width=mode.Width,Height=mode.Height-2*inset,MinZ=0,MaxZ=1}`, then calls vtable slot `+0xBC` at `0x69B237` (`SetViewport`). This path can set an oversized viewport even when the initial device viewport and target were correct.

The other executable reads of global width/height are at `0x60D4E5/0x60D67C`; their surrounding argument setup uses the values for window creation/resizing. They do not substitute for the heap descriptor consumed by the later viewport paths. Registry initialization writes the globals at `0x6E8D12/0x6E8D18` and settings initialization can rewrite them at `0x6E9A09/0x6E9A0E` or `0x6E9B11/0x6E9B17`.

Static scissor-call sites exist, but this trace did not establish a link from those rectangles to the selected mode descriptor or show that scissor state causes the crop. No final Present source/destination rectangle was measured. Do not claim those paths are corrected by descriptor synchronization without separate evidence.

## Minimal correction boundary and next safe diagnostic

The minimal engine-state correction is to synchronize only the selected descriptor entry's `Width` and `Height` with the successful backbuffer dimensions, preserving its refresh-rate and format fields. Guard the owner vtable, descriptor pointer/count/index, writable range, and expected original dimensions; reapply when the engine recreates or changes the selected mode entry. Keep logical/default owner fields `+0x0C/+0x10` unchanged.

For acceptance, extend read-only sampling on a user-opened research copy to record the owner fields, selected descriptor, globals, renderer mode, and presentation parameters together after device creation and after menu/gameplay transitions. Pair that with the user's visual acceptance. Direct submitted viewport/scissor/Present-state confirmation still requires a supported external graphics trace; do not use native D3D device vtable replacement, which already crashed and produced no rendering-call log.
