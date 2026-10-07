# Gizmo86 HUD graphics static trace

## Scope and snapshot

Read-only trace of `module.bin` at flat base `0x400000` from `gizmo-camera-r02a/display-input-capture-01`. Snapshot SHA-256: `ce6c9f3972664ad48dd69efd22e5bc90eba5df5584431cb06019a8d303dc7a7b`. No game or project files were changed and no executable was launched.

## HUD vtables

- `EUIHudLifeMeter` vtable `0x8A04D8`: 73 valid entries, slots 0–72. Slots 60–72 are `5CED50, 5CF770, 5D1260, 5D1380, 5D1420, 5D17F0, 5D1A50, 5D03D0, 5D1E80, 5D2020, 5D2280, 5D24C0, 5D2870`.
- `EUIHudMain` vtable `0x8A06E0`: 61 valid entries, slots 0–60. Only custom slot 60 is `4A1AC0`; it copies its one stack argument into `[this+0xBC]` and returns with `ret 4`. This is a setter, not an evident render method.
- The LifeMeter slot `0x5D03D0` uses `this` in ECX, iterates a child count at `[this+0x4D4]`, calculates normalized fractions, reads global `0x912C98` through virtual offset `+0x170`, and dispatches to child methods at vtable offsets `+0x2C` / `+0xA8`. It is composite/UI-object work, but I did not establish that this slot is the final render entry or a safe class-specific interception boundary.
- Child method `+0xA8` on the known `EUIIcon` vtable `0x8A65C0` is slot 42, function `0x640830`: it copies/transforms a 3-float position at child offset `+0x8C`, then recursively calls child slot `+0xA8`. It is transform propagation, not drawing.
- `EUIIcon` slot 11 (`0x63FE90`) performs visibility/state checks and dispatches through global callbacks `0x91EE48`, `0x91EE4C`, `0x91EE50`, `0x91EE54`. Static references show only calls in this module; callback binding and their final draw paths remain unresolved. This prevents a confident conclusion that the HUD sprites use the existing image-DIPUP hook.

## Additional indexed-draw site at `0x69D991`

- Dispatch table base is `0x8FFF80`. Entry at `0x900048` is offset `0xC8`, index/opcode `0x32`, and points to handler `0x69D490`. This corrects the initial mistaken assumption that the table began at `0x900000`.
- `0x69D490` is a thiscall handler: ECX is the renderer/context, one stack command pointer, cleanup `ret 4`. It calls renderer-state methods `0x6A0680` and `0x6A1990(1)`, then transforms input vectors with helper `0x447A40` and the renderer matrix at `this+0x2F0`.
- At `0x69D991` it calls the device's vtable slot `[device+0x150]` with `DrawIndexedPrimitiveUP` arguments: stride `0x18` (24 bytes), vertex pointer, `D3DFMT_INDEX16` (`0x65`), index pointer, 2 primitives, 4 vertices, minimum vertex 0, primitive type 4 (triangle list). Nine pushes total include the device `this`, so stack argument cleanup is 36 bytes at this call boundary.
- This is an indexed 4-vertex geometry submission after matrix transformation. It is not the pretransformed image/glyph path: opcode `0x29` submits at `0x69CC35` and opcode `0x3B` submits at `0x69EDCE`, both with FVF `0x144` and the existing main-backbuffer guard. The `0x65` at `0x69D991` is the index format argument, not the vertex FVF. I did not identify the active FVF for opcode `0x32`, nor prove it owns the stretched HUD graphics.
- Do not add this draw site to the HUD correction solely from these facts: its source is matrix-transformed geometry, and ownership by `EUIHudLifeMeter` / `EUIHudMain` is not demonstrated. Any correction should preserve the main-backbuffer-only gate so offscreen targets retain their original coordinates.

## Opcode `0x12` clarification

- `0x6CE330` is a separate queue producer (thiscall, one stack pointer, `ret 4`): it allocates via `0x6CD300(1)`, writes command byte `0x12`, and stores the pointer at command+4.
- Actual dispatch entry `0x8FFFC8` (base `0x8FFF80`, index `0x12`) points to `0x69B9A0`, a short state handler that reads command+4 and forwards it to `0x6A4850`. It is not the `0x69D991` draw producer.

## Safe next trace

Resolve how the four `EUIIcon` callbacks are bound and which owner supplies HUD images, then trace the actual associated producer. If they reach opcode `0x29`, the current image path applies; if not, trace the distinct renderer route and intercept only after confirming its geometry and full-size backbuffer conditions. Do not infer HUD ownership from the shared D3D draw API alone.

## Likely HUD render entry (follow-up)

- `EUIHudMain` slot 13 (`0x8A06E0 + 0x34`) is `0x5D3520`, a plausible HUD render entry. It uses ECX=this and returns `ret 8` (two stack dwords are cleaned; locally it reads context at `[ebp+8]` and does not visibly read the second). It checks HUD/global flags, calls context vtable methods at offsets `+0x128`, `+0xB0`, and `+0x94`, then dispatches child pointers `[this+0xF8]` and `[this+0xFC]` through vtable `+0x34`, pushing `(context, 5)`.
- `EUIHudLifeMeter` slot 13 (`0x8A04D8 + 0x34`) is `0x5D1E20`, ECX=this, `ret 8`. With bytes `[this+0x1A8]` and `[this+0x1AA]` set, it calls the passed context's vtable `+0x4C` with `[this+0x1A4]`; otherwise it calls its own vtable `+0x110` with the context. This corroborates the main-to-child render-style dispatch, but does not resolve the child's eventual sprite/shader draw callback.
- The command `0x32` 24-byte geometry handler still has no proven owner link to these HUD objects. Keep any future hook bounded by the existing main-backbuffer/offscreen guard and verify runtime ownership before changing it.

## HUD camera and projection submission (follow-up, 2026-10-06)

The game was already running as PID 22596 when this bounded read was made. The process image path was verified as `gizmo-camera-r02a/Game/PITFALL The Lost Expedition.exe`. `ReadProcessMemory` only; no writes. The actual `HudMain+0xC4` camera pointer from the owner log was `0x04DFF0E0`; its live vtable was `0x8A6E48`, matching the snapshot.

- `EUIHudMain` constructor `0x5D2C60` writes vtable `0x8A06E0` at `0x5D2C93`, allocates a 0x220-byte camera, invokes `0x64A1E0`, and stores the pointer at `[this+0xC4]` (live allocation was `HudMain+0x110`).
- At `0x5D2DD2`, the constructor invokes camera virtual `+0x24` / `0x64A3B0` with 4 float arguments: global FOV `[0x8F6ED0]`, aspect `((right-left)*[0x87ADB0])/(bottom-top)`, near 1.0, far 10000.0. The constructor rect locals are 0,0,1,1; constant `[0x87ADB0]` is 1.42857146. It then initializes camera viewport/rect state through `0x64A5A0` and virtual `+0x30`.
- Camera method `0x64A3B0` builds a projection matrix using `0x6EE990` or `0x710E9C`, then calls camera virtual `+0x20`. That virtual is `0x64A2F0`, which copies 64 bytes into camera `+0x170` and calls virtual `+0x3C`.
- Live camera fields: `+0x50=[0,0,1,1]`; `+0x60` and `+0x90=[0,0,640,480]`; view matrix at `+0xB0`; projection matrix at `+0x170`. The live projection matrix was `[1.689949,0,0,0; 0,2.414213,0,0; 0,0,-1.0001,-1; 0,0,-1.0001,0]`. The ratio of Y scale to X scale is 1.428571, matching the native aspect.
- HudMain render slot 13 is `0x5D3520`, ECX=this, `ret 8`. At `0x5D3564` it loads the camera from `[this+0xC4]`, pushes render context, restores ECX to the camera, and calls camera virtual `+0x04` at `0x5D357E`. This is `0x64A890(this, context)`, `ret 4`.
- `0x64A890` copies camera `+0x1F0` (8 dwords) into context matrix storage via context vtable `+0x5C`; copies camera `+0xB0` into another context matrix and submits via `+0x78`; copies camera `+0x170` and submits via `+0x7C`; it then calls camera/context helper `0x64B470`. This establishes the HUD camera as the source of the submitted projection.
- The target-specific candidate is therefore the HudMain call site or a wrapper around its camera `+0x04` invocation, gated by verified owner/camera identity and the full-backbuffer render context. Recompute or preserve a stable matrix; do not multiply the current projection repeatedly. Global draw/opcode hooks remain unsupported by this evidence because they can include unrelated and offscreen work.

Earlier entry notes saying the HudMain render slot was not identified were superseded by the slot-13 trace above. The previous live-camera read could not be performed while the process was absent; this follow-up succeeded after the user reopened the game.
