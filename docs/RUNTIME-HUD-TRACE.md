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

## Optional widescreen corner placement: implementation gate (2026-10-14)

The requested choice is an **Original** layout (retain the game's 4:3 HUD anchors) or a **Modern** layout (keep original element size and move only the health and item groups outward into the additional horizontal space). No native position patch is implemented from the available evidence.

### What current evidence supports

- `BridgeInstallHudScale` in `native/d3d9proxy/ui_hud_scale.h` intercepts the verified `HudMain` camera setup and adjusts its projection to preserve uniform UI scale. It does not identify or translate health/item anchor positions.
- Static research identifies `EUIHudMain`, `EUIHudLifeMeter`, an `EUIHudButt` camera producer, and the generic image-quad route (`0x6CE990` -> opcode `0x29`). The `EUIIcon` callback and its final draw path are shared by different UI owners. The queued image command has no proven owner tag, so shifting every opcode-0x29 quad would affect non-HUD UI as well.
- `EUIHudLifeMeter` slot 13 and child traversal are known, but the specific children/groups corresponding to the health meter and item bar, their horizontal anchor fields, and the runtime position units are not mapped. The available runtime snapshot was a pause/menu context, not a gameplay capture correlating HUD owner objects to the screen-space health and item quads.

### Missing measurement before a safe implementation

On the exact supported PC executable, capture gameplay with both HUD groups visible at a 4:3 mode and a widescreen mode. At the producer boundary, correlate each candidate quad with its owner/class and record its original screen-space bounds, dimensions, source texture/UV, and logical viewport dimensions. Confirm the health group and item group separately, including whether either is composed of multiple independently positioned children. This must be read-only and bounded; do not infer ownership from texture dimensions or the generic draw call alone.

Once those anchors are proven, define `extraLogicalWidth = targetWidth / uniformScale - 640`, where `uniformScale = min(targetWidth/640, targetHeight/480)`. Preserve the 4:3 positions in Original mode. In Modern mode, translate only proven left-anchored HUD elements by `-extraLogicalWidth/2` and right-anchored elements by `+extraLogicalWidth/2`, without changing their dimensions. Confirm which side each group belongs to from the capture rather than assuming it. Gate changes to the verified gameplay HUD producers and main backbuffer; pause menus, book UI, cutscenes, and offscreen renders must retain their existing behavior.

Expose this as a persisted `HUD position` setting with `Original (4:3)` and `Modern corners` choices only after a safe producer/anchor gate exists. Default to Original for compatibility. The setting is not part of the current launcher configuration because the engine-side target and transform are not yet known.

### Provenance and limits

This gate is based on the static snapshot and bounded runtime observations already cited in this file and `docs/RUNTIME-UI-TRACE.md`; it adds no new game capture and performs no game writes. The game was not launched or modified for this investigation. The formula is a proposed mapping in the existing 640x480 logical UI space, not a claim that the health/item anchor coordinates or left/right ownership have been measured. The next useful stage is the read-only gameplay producer attribution above, then a separate implementation and visual verification stage.

### Static child-layout follow-up (2026-10-14)

A second pass over the current static notes and `native/d3d9proxy/ui_graphics_trace.h` does not close the implementation gate. The LifeMeter update/render routine `0x5D03D0` uses `[this+0x4D4]` as a child count and dispatches child virtual methods at `+0x2C` and `+0xA8`, but the child-array/list address and field layout are not established in the checked-in disassembly notes. The known `EUIIcon` transform-propagation method reads a three-float value at child `+0x8C`; this does not prove that these are screen-space anchor coordinates or establish a stable horizontal transform field that can be offset before render.

The existing bounded hooks provide useful ownership scaffolding but not the required mapping:

- `HudMain` logs its two immediate children at `+0xF8/+0xFC`, their pointers/vtables, camera pointer/vtable, and a maximum of 12 render samples.
- `LifeMeter` logs only bytes `+0x1A8/+0x1AA` and pointer `+0x1A4`; it does not enumerate the `[this+0x4D4]` children or log their class, address, and position fields.
- The synchronous matrix-enqueue hook logs a 4x4 matrix under the current scoped owner, but the generic image-quad command `0x29` is not owner-tagged at its queued draw boundary. It cannot by itself distinguish health graphics, item graphics, and unrelated icon quads.

Therefore a static-only child-position patch or config toggle would still require guessing. The minimal next diagnostic should extend the existing bounded LifeMeter render wrapper to record: (1) the child count and validated child-container/list pointer; (2) each child's pointer, vtable/class, and parent chain back to HudMain/LifeMeter; (3) candidate position/scale fields before and after inherited transform propagation; and (4) the corresponding final opcode-0x29 quad x/y/sx/sy, texture/resource identity, viewport/backbuffer size, and owner association. Sample limits should be per owner and low (for example, one full child enumeration on first gameplay render plus a few subsequent changes). Capture once at 4:3 and once widescreen with both HUD groups visible. Only after this correlates distinct health/item groups to stable fields or producer calls can a persisted Original/Modern selector safely shift anchors without resizing them. This diagnostic is observational; it should not write to child fields or the game.

### Diagnostic quad-enqueue extension (source/build only, 2026-10-14)

The existing `-UiTrace` source now adds forwarding hooks at the verified shared renderer-context vtable cells: image enqueue `0x8A9E88` (`+0xC8` -> `0x6CE990`) and glyph enqueue `0x8A9E84` (`+0xC4` -> `0x6CE810`). The image hook records the active owner chain, context pointer, position `(x,y)`, scale `(sx,sy)`, tint `(r,g,b,a)`, depth, and whether each argument span was readable. The glyph hook records the owner chain and four raw 32-bit arguments only; it intentionally does not dereference or assign meanings to those words. Each hook forwards the original arguments unchanged and logs at most 96 entries per type, only when the scoped owner chain includes `HudMain` or `LifeMeter`.

Installation requires readable vtable memory, the expected original function pointers, exact saved-module prologues, and `ret 0x10` bytes at `0x6CEA3C` / `0x6CE88A`. The signatures and entry/return bytes were checked against the preserved `artifacts/research/runtime-r00b-20261005/module.bin` snapshot (flat image at base `0x400000`; offsets `0x2CE990`, `0x2CEA3C`, `0x2CE810`, `0x2CE88A`) and the existing `docs/RUNTIME-UI-TRACE.md` ABI notes. These guards are diagnostic compatibility checks, not a claim of runtime validation.

Build produced `artifacts/research/ui-hud-anchor-trace-20261014/d3d9-ui-hud-quad-trace.dll` via `native/d3d9proxy/build.ps1 -UiTrace -OutputName d3d9-ui-hud-quad-trace.dll`. It is an i386 diagnostic artifact in the research folder and was not copied beside or loaded by the game. The hook code is compiled only under `GIZMO_UI_TRACE`; the shipping helper build path does not include it. To produce logs later, the diagnostic DLL must run in the already research-approved windowed `engine_display=1` configuration so `ApplyEngineDisplay` reaches the opt-in trace installation. No game launch, process-memory write, runtime test, or coordinate modification occurred in this step. The next runtime capture should check whether image owner ancestry distinguishes the health and item groups and whether glyph entries associate to those owners; this patch still does not identify or move anchors.

For the follow-up live HUD capture, the scoped matrix-enqueue logger's global sample cap is now 64 (previously 16); its callback still forwards the original matrix and range arguments unchanged. The new build is `artifacts/research/ui-hud-anchor-trace-20261014/d3d9-ui-hud-quad-trace-matrix64.dll`. This only extends available diagnostic samples; it does not alter coordinates or broaden the hook beyond an active owner scope.


### EUIHudInventory trace extension (2026-10-14)

The user identified the upper blue/gray gameplay gauge as the canteen/healing bar. The paired gameplay captures are archived at artifacts/research/ui-hud-anchor-trace-20261014/capture-pass2-960x720-new-hud.log (4:3) and capture-pass3-1280x720-new-hud.log (16:9). The prior build logged HudMain and LifeMeter matrix scopes but no inventory owner; those captures therefore did not establish the canteen bar's screen-space anchor. No HUD position change is justified yet.

Static inspection of the saved PC module snapshot identified HudMain child 1 at +0xFC as EUIHudInventory (vtable 0x89F840). Its render slot is cell 0x89F874, expected target 0x5C7880, with a verified prologue and ret 8. The new guarded wrapper records fields +0xB4, +0x490, +0x494 and the four child pointers beginning at +0x188. Inventory matrix samples have their own 64-entry limit. The shared image/glyph trace now includes HudInventory owner ancestry and still forwards the original arguments unchanged.

The diagnostic DLL built as i386 and was staged only in D:\Games\Pitfall - TLE - disposable\Game. SHA-256: 3B00622397E9F2A2E7764084CA992A6E9E3811BA502C5C0DD7617AD7BB654FB5. The prior disposable DLL, INI, and log were copied into artifacts/research/ui-hud-anchor-trace-20261014/inventory-owner-pass before staging. The preserved 1280x720 windowed config has engine_display=1 and UI tracing enabled through that setting. The game has not yet been reopened with this build, so runtime owner/child output is still pending. The hook is observational and does not alter game memory or UI coordinates.

Next capture: reopen the disposable copy, load the gameplay save with the canteen/healing row and item wheel visible, then collect gizmo86-d3d9.log. If the inventory scope owns the visible canteen bar, correlate its child/image or matrix entries to the row before any coordinate patch. The separate 4:3 menu-background FILL complaint remains open and is not covered by this gameplay HUD trace.

### Live HUD owner capture (2026-10-14, PID 42684)

The user loaded gameplay in the disposable 1280x720 run. The captured log is `artifacts/research/ui-hud-anchor-trace-20261014/inventory-owner-pass/capture-pass4-1280x720-hud-owners.log`. It establishes the owner split: `HudMain` (`0x0599C540`) has child 0 `LifeMeter` (`0x0599C880`) and child 1 `HudInventory` (`0x0599F130`). `HudInventory` exposed four direct children (`0x0599F5E0`, `0x0599F770`, `0x0599F900`, `0x0599FA90`). Thus the left health/canteen gauge belongs to the LifeMeter render path; the separate item wheel belongs to HudInventory.

The bounded log captured 53 LifeMeter and 51 HudInventory matrix submissions. The existing image/glyph enqueue hooks still recorded zero entries under either owner, so final screen-space quads and individual gauge-row ownership are not yet correlated. LifeMeter sampled five segment transforms at approximately x `-425.8, -404.3, -382.8, -361.3, -339.8`, z `178.7`; these are pre-final-render matrices, not physical screen coordinates. Do not use them directly as a coordinate patch.

Comparison with the archived 960x720 4:3 and 1280x720 16:9 captures shows the same HudMain and LifeMeter logical matrix positions within small animation/timing differences. This supports keeping the original size and applying any future `Modern corners` translation at a later, verified screen-space producer. The current trace narrows the owning classes but does not yet identify that final producer, so no HUD coordinate change is justified. The earlier pending-capture note above is superseded by this live capture. The separate 4:3 menu-background FILL issue remains open.

### Experimental HUD corner option (2026-10-14)

The user requested a 16:9 visual trial. Gizmo exposes a toggleable widescreen placement setting and writes `hud_position=modern` or `hud_position=original` into the owned display configuration. At the time of this first trial the option was off by default; the default and legacy-config migration are updated below.

The experimental hook is scoped to the verified `LifeMeter` and `HudInventory` render methods and their renderer-context matrix submissions. At 1280x720, the observed life group center is about `-382.78` and the inventory group center about `+378.23` in the game's logical HUD space. For wider aspects, the hook adds one shared, opposite-direction x offset per group using `aspect / (4/3) - 1`; it does not scale individual matrices. It shifts only the observed element submissions (`first=0,count=1`) and leaves the broader `count=3` group transform untouched. Signature, vtable target, and return-byte checks guard installation on the fingerprinted PC executable.

The matrices are pre-final-render transforms, not measured physical pixels, so the final visual position still needs a live screenshot check. The option now defaults to Modern for new installs. Legacy Gizmo configs that wrote `hud_position=original` without a version marker migrate to Modern once; applying settings writes `hud_position_version=2`, after which Original remains an explicit persistent choice. The hook still leaves 4:3 unchanged and requires the in-game helper to be reloaded after applying settings.

### Live amount refresh request (2026-10-14)

The user confirmed that changing health/canteen fields was reflected after the game's normal equipment refresh. The exact LifeMeter vtable has update slot 67 at `0x5D03D0`. Static disassembly shows this no-argument `thiscall` routine reads the live resource provider through `0x912C98`, clamps the segment count, updates child transforms and element data, and returns at `0x5D124F`. Its prologue is `55 8B EC 81 EC 3C 01 00 00 89 8D 54 FF FF FF 8B`; the method ends with a plain `ret`. The helper now captures the runtime LifeMeter owner through its already verified render wrapper. A one-shot request consumed on the existing keyboard-poll thread checks the owner vtable, slot 67 target, function prologue and return byte, then calls the update routine. This avoids writing UI objects from Gizmo and keeps the refresh on the game's own thread.

### Live health HUD refresh result (2026-10-21)

The helper log records a verified 9/10 health write and invocation of LifeMeter slot 67. The user saw a detached orange health pip near screen center and confirmed that the normal top-left meter showed 9/10 only after exiting the level. At the same time, the diagnostic read `provider=00000000`, health `9/10`, canteen object amount `4/10`, and LifeMeter offsets `+0x4D0=0`, `+0x4D4=1`. Static disassembly identifies `+0x4D4` as the LifeMeter child count, so the earlier “display current/max” log label was wrong; source now reports these as raw field and child count. The old helper did not validate the provider before calling slot 67 and reported the call as a successful refresh despite the null pointer. The new helper checks that the provider pointer is readable and skips the private call otherwise. The cause of the null provider and its connection to the detached pip remain unproven. The save did not include the canteen item. Immediate visual refresh is not accepted.

The portable review build is under `artifacts/research/modern-hud-corners-20261014/Portable/`. Its app includes the new checkbox, and its root launcher uses the saved disposable-game folder. The disposable `Game` folder has the new 32-bit helper and a Gizmo-format 1280x720, windowed config with `hud_position=modern` and `skip_intro=1`. The previous helper/config are preserved in `artifacts/research/modern-hud-corners-20261014/pre-hud-stage/`. Native, packaged, and staged helper SHA-256: `E72184D36203D91992D1FA929FAB89F46DC4116E8EAEC673F77F3E5862469FA7`. `dotnet run --project src/Gizmo86.Core.Tests --configuration Release --no-restore` passed 1064 tests with 12 expected game-fixture skips; the app was published and the helper built as i386. The game has not been launched with this version. Runtime visual acceptance and the second read-only canteen sample are pending.

### Canteen memory confirmation

The read-only pointer path `PITFALL.exe+0x4EEC58 -> +0x78/+0x7C` returned `3/5`, and the user confirmed that this is the canteen gauge. In that preliminary capture, both health fields returned 5, so the current/max order was still uncertain. The later supported-build write test below resolved the order and verified the health and canteen amount controls.

### Follow-up diagnostic and launch preparation fix (2026-10-14)

The user confirmed that 1280x720 and 2560x1440 are both 16:9. Their aspect ratio is exactly 16:9, so the existing ratio-based HUD translation uses the same factor at both modes; resolution size alone cannot explain a placement difference. No HUD offsets were changed.

The next helper build adds bounded, read-only HUD state logging. It samples the verified player health fields (`+0x634/+0x638`), canteen fields (`+0x78/+0x7C`), LifeMeter display fields (`+0x4D0/+0x4D4`), and the runtime provider/vtable/getter pointers. Getter functions are only identified by address and never called by the diagnostic. It logs state changes at most twice per second, caps change logs at 64, and records before/after values around Gizmo's existing verified LifeMeter refresh call. This should show whether area transitions reset the player-side values and whether the HUD cache follows a refresh. It does not write game memory or claim the center `X` graphic is identified.

### 1280x720 HUD placement retest (2026-10-14)

The user reported that Modern placement still looked like the original 4:3 layout and captured `HUD-1280x720` in Memory Watch. The snapshot is from PID 27308, the installed PC executable, module base `0x400000`, with 474,996,736 readable bytes. Its live `HudMain` projection has horizontal scale `1.26746` and vertical scale `2.41421`, corresponding to the helper's logged 16:9 camera aspect `1.904762`; the backbuffer is 1280x720 and `hud_position=modern`.

The helper log confirms that it created shifted `LifeMeter` and `HudInventory` matrices, but that does not establish a visible shift. The matrix enqueue method at context vtable slot `+0x148` queues opcode `0x0C` with a matrix pointer in its payload. The prior experiment passed a stack-local adjusted matrix to this queued call, so its contents could be overwritten before the renderer consumed the queued command. The helper now copies modified matrices into a thread-local 1024-entry ring whose storage survives the enqueue call. This is a likely explanation for the unchanged HUD; acceptance remains pending a user screenshot after restarting with the updated helper. The saved snapshot predates this fix and cannot prove final screen placement. The shipping i386 helper candidate built successfully at `artifacts/research/hud-ring-fix-20261014/native/d3d9.dll` (SHA-256 `D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`). The live game and Gizmo were open during staging, so the candidate has not replaced the packaged or installed helper yet.

Gizmo's launch readiness now distinguishes actual user edits from its automatic HUD-config migration. With no user-edited settings, Launch Pitfall can prepare an untrusted or outdated helper from the current settings, including completing that migration. User edits still require Apply. This targets the report that launch remained disabled until a setting was toggled and applied.

Stink Bombs remain unresolved: the live cheat byte is written and verified, while the item grant occurs in a larger loadout setup path with no verified safe standalone grant function. No object or inventory count is written from an unverified screenshot address. The current capture's event stream contains no Stink Bombs selection, so it cannot establish a runtime item count; a later capture can use the read-only item trace once a stable pointer/count path is verified.

#### Helper staging update (2026-10-14)

After the user asked to close Pitfall and Gizmo, both processes exited normally. The 1280x720 ring-buffer HUD helper is now staged in the published Gizmo package at `artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll`. Its SHA-256 is `D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`, matching the built candidate. The prior package helper is preserved at `artifacts/research/hud-ring-fix-20261014/pre-stage/gizmo86-d3d9-shim.before.dll` (SHA-256 `DA06DA569D3F76604364075FA0DA75E409E6E926522464DFD57D9AEB604C01A3`). The game-folder helper has not been manually replaced; launching through Gizmo will apply the staged helper. The 16:9 corner placement still needs visual verification in a fresh 1280x720 gameplay run.

#### Level-load HUD regression and follow-up capture (2026-10-14)

The user observed that both HUD groups briefly moved to the widescreen positions, possibly slightly too far apart, then returned to the 4:3 positions when the level finished loading. The prior run's log recorded only the first 12 adjusted matrices, so it could not establish whether later HUD draws retained the LifeMeter/HudInventory scope, bypassed the transform gate, or used another renderer context.

A diagnostic-only native build now records a bounded runtime summary every two seconds from the matrix enqueue callback. It counts total, scoped-adjusted, scoped-passthrough, and unscoped matrix submissions, plus render calls, context, thread, backbuffer, and aspect. It does not change the HUD transform. The candidate built as i386 with the expected exports and is staged in the published Gizmo package at `artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll` (SHA-256 `A93B4B449E6E1964E17B497309CDF24146134F4DFF3039E0EEA6480869AAA9F0`). The previous staged helper is preserved at `artifacts/research/hud-level-transition-20261014/pre-transition-diagnostic/gizmo86-d3d9-shim.before.dll` (SHA-256 `D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`).

Next capture: launch through Gizmo at 1280x720, load gameplay, and leave the game open after the HUD returns to the 4:3 position. The time-sampled log should show whether adjusted submissions stop, become unscoped, or continue while the visual layout changes. Do not tune the group offset until that transition is explained; the brief initial placement was reported as potentially too wide.

#### Diagnostic helper confirmed in game folder (2026-10-14)

The log checked after the user's close message was still from the prior run: the installed game helper hash was `D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`, so it predated the transition diagnostic. With both apps closed, the diagnostic candidate was copied into `D:\Games\Pitfall - TLE\Game\d3d9.dll` and verified as `A93B4B449E6E1964E17B497309CDF24146134F4DFF3039E0EEA6480869AAA9F0`. The replaced helper is backed up at `artifacts/research/hud-level-transition-20261014/pre-game-stage/d3d9.dll.before.dll` with SHA-256 `D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`. The next run through Gizmo will produce the transition counters.

#### Launch button integrity block (2026-10-14)

The user reported that Launch Pitfall was disabled after the transition-diagnostic helper was placed directly in the game folder. The cause was the manual file replacement: `OwnedDisplayPreparation.ValidateExisting` compares the installed shim hash to Gizmo's per-user ownership record and correctly rejects files changed outside its managed apply flow. The game helper has been restored from the saved prior helper (`D56A8239E7EA128122834B0E481E7673C3D8A2B69C23BE9CEBBD46642BF99942`); the diagnostic helper remains in the published package (`A93B4B449E6E1964E17B497309CDF24146134F4DFF3039E0EEA6480869AAA9F0`). On the next Gizmo launch, its existing helper-preparation path should install the diagnostic and update its ownership record. Avoid direct game-folder DLL copies for future helper updates.

#### HudMain parent submission follow-up (2026-10-14)

The user confirmed the widescreen HUD returned to its 4:3 positions after entering gameplay. The live 1280x720 helper log narrowed the route gap: from `tick=37686000` onward, LifeMeter and HudInventory render wrappers continued increasing together (19 to over 10,000 calls), but scoped matrix adjustments stopped at 541 and scoped passthrough stopped at 119 while unscoped submissions rose past one million. The captured log is preserved as `logs/hud-position-regression-1280x720-20261014.log` (SHA-256 `18854B519AABC17988A7380E22D905F2315BFF4A2A37C5A8C618CE915377196C`). The existing helper had no `HudMain` render wrapper, even though the prior owner trace attributes the item-wheel matrices directly to `HudMain`.

The candidate adds a guarded `HudMain` slot-13 wrapper (`vtable 0x8A06E0`, method `0x5D3520`) and checks its saved prologue and `ret 8` before patching. Inside that owner scope it shifts only the previously measured single-element transforms: life segments with the observed 0.55 diagonal and z range around 178.7, and unit-scale right-side HUD tiles within the observed coordinate bounds. The broader `count=3` parent transforms remain unchanged. It also records the first eight render-thread IDs per owner to show whether the scope covers the live submissions.

The i386 build succeeded at `artifacts/research/hud-parent-scope-fix-20261014/native/d3d9.dll` (SHA-256 `8BD90BD518DA643F48E7ECFB7BA794053E62110C79A76E3411B0A75B8A4CA3DB`), with both undecorated Direct3D exports. It is staged in the published Gizmo package at `artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll`; the previous package helper is backed up at `artifacts/research/hud-parent-scope-fix-20261014/pre-stage/gizmo86-d3d9-shim.before.dll` (SHA-256 `A93B4B449E6E1964E17B497309CDF24146134F4DFF3039E0EEA6480869AAA9F0`). The running game still has the prior diagnostic DLL loaded; visual acceptance requires exiting Pitfall and relaunching through Gizmo so it installs the staged candidate through its managed helper flow. No copy was made directly into the running game folder.

#### HUD regression trace and Exit Pitfall crash follow-up (2026-10-14)

The live `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log` capture was written at 1280x720 (16:9). It confirms the renderer kept that backbuffer and aspect ratio throughout. At tick 39009015 the counters were `renders(main=414 life=286 inventory=286)`, `scoped-adjusted=537`, `scoped-passthrough=118`, and `unscoped=38027`. By tick 39017015, HUD render counters had risen to `main=877 life=749 inventory=749`, while the scoped adjustment and passthrough counters remained at 537 and 118; unscoped submissions had risen to 80007. The final sample at tick 39025218 showed 546 adjusted, 120 passthrough, and 85271 unscoped submissions. This matches the reported brief correct HUD placement followed by a return to 4:3. The counters show that ongoing HUD renders are not consistently submitting matrices through the current scoped transform path after the transition; they do not yet identify the alternate transform producer.

The next helper source adds a bounded `HudMain` matrix candidate log: first 32 candidates, then one per 512 up to 32768, with the active owner pointer/vtable, context, matrix address, first/count, classification, scale, and translation. A thread-local owner is carried through each verified HUD render wrapper so a subsequent 1280x720 capture can compare candidate shapes and owner identity around the level transition. The diagnostic is read-only and does not adjust additional matrix shapes. Visual placement remains unresolved until that capture identifies the later path.

The user also reported that clicking Exit Pitfall crashed Gizmo and left the game open. Windows Error Reporting created a dump and report at 2026-10-14 23:35. The report identifies `KERNELBASE.dll` and exception `e0434352` (an unhandled CLR/.NET exception) in the isolated `hud-parent-scope-fix-20261014` package. The report does not include the managed exception stack. The later Memory Watch action log below identifies the failing call in the next candidate run.

#### HUD trace and process-exit candidate build (2026-10-14)

The 2026-10-14 23:35 runtime log is preserved at `logs/hud-position-regression-1280x720-20261014-2335.log` (SHA-256 `E10A6FD2AECA174EF34C7393560D3992A5D5421BE9324D178324E2AF80EBD388`). The candidate source adds sampled `HudMain` matrix diagnostics with owner/vtable and transform values. Exit Pitfall now resolves a matching executable by full path, obtains fresh process handles, kills and waits with a five-second bound, checks the path again for a remaining process, and catches errors across the whole command. Event logging is best-effort so an unavailable log cannot crash the exit action. The launch button also observes the running-process scan: if Gizmo loses its original process handle or starts while the selected game is already open, it enables `Exit Pitfall`; when the process ends, availability is refreshed immediately.

The isolated candidate package is `artifacts/research/hud-exit-button-fix-20261014-2348/Gizmo86-20261014/`. Desktop publish completed for `win-x64`; the native helper built as i386 and has matching source/copy SHA-256 `945A60EAC411E5D8F8EBCFB7185424DCD52136AEEBBE0C3689E88011E3171DCB`. Desktop executable SHA-256: `AA61E400FD03E46065C0BD5AFBA5ADE24C01EECC77EB0D9515914B2D6A6E9894`; portable launcher SHA-256: `AD2EDFEA452786C368FFBDC6FA966FFF21FFD5401E6CCAB2C6925A883D59EB02`. The package is isolated; neither the installed game directory nor the existing published release was overwritten. The native build and .NET publish succeeded, but the UI exit action and the post-transition HUD diagnostic have not yet been exercised in a fresh run. The next capture should run this package, confirm the Exit button is enabled while Pitfall is open, use Exit, then relaunch and capture the HUD after a level transition.

#### Exit API failure and expanded HUD trace (2026-10-14)

The user tested that candidate. Its `events.jsonl` records two Exit clicks for PID 48072. Both `game_exit` actions started, found the correct executable path, then recorded `failed` with `Unable to find an entry point named 'SendMessageTimeout' in DLL 'user32.dll.'` before calling `Kill`. The root cause was the P/Invoke asking for the undecorated symbol while Windows exports `SendMessageTimeoutW`. The declaration now uses the explicit `SendMessageTimeoutW` entry point. Pointer release is also treated as best-effort around termination, so an input-capture API failure cannot short-circuit the process kill. The button continues to detect an already-running game by exact path and refreshes after exit.

The corresponding game log is archived at `logs/hud-position-regression-1280x720-20261014-2352.log` (SHA-256 `FDF96F9A2E85B2A91F1BA79911E82DF39EF05FF2B355D88DD94E93D00478A16B`). Gizmo applied `Resolution=1280x720`, `ModernHudCorners=true`, and launched PID 48072. The helper stayed at 1280x720 / 1.777778. This capture emitted no HudMain matrix candidates; the prior candidate diagnostic only sampled that scope. Matrix counts again showed most submissions unscoped while HUD render wrappers remained active. The next helper therefore samples bounded candidates across all three verified scopes (HudMain, LifeMeter, HudInventory), with periodic owner render samples, to tell whether their matrices change shape or stop being enqueued after the transition. This is still read-only and does not broaden the set of adjusted matrices.

The corrected build is isolated at `artifacts/research/hud-exit-matrix-trace-20261014/Gizmo86-20261014/`. Desktop publish completed for `win-x64`; the i386 helper and packaged copy have SHA-256 `897C2EB011F49633809FC5264AD00FD7BD6186AE5C393B67EDB993AE83F7BB5B`. Desktop assembly SHA-256: `56198CF5393B6D42590E6332AB6B32812ECE052B11C78E82DD692A800172CB98`; portable launcher SHA-256: `D687A55B9FF135E6E5D948381E506C1F43F456B8732BA82C3CFDBAC93DCFBD7E`. The selected game folder preference was carried into the candidate package. This build has not yet been clicked in a live exit test.

#### Taskbar nonresponse and latest HUD capture (2026-10-15)

The user confirms Gizmo now terminates Pitfall successfully, but taskbar clicks still do not work afterward; other desktop functions remain responsive. The available Memory Watch event session records PID 47384 launched at 2026-10-14 21:57:02 UTC and `game_exit=force_terminated` at 21:57:36 UTC. It has one launch and one exit; this file does not include a second launch after that exit. The game log archived as `logs/hud-position-regression-1280x720-20261014-2357.log` has SHA-256 `3299EC22A3CFE3C55A3E857C2155C857E7CC9F166B4CF9F5399FCC1905EE118F`.

That runtime log remains at a 1280x720, 16:9 backbuffer. Between ticks 40369234 and 40371234, main HUD renders rose from 281 to 397, LifeMeter and HudInventory renders each rose from 120 to 213, while scoped adjustments rose only from 537 to 546 and unscoped matrix submissions rose from 25,790 to 36,199. The log also records `screen-space UI fit rejected: target differs from backbuffer`. These results show the existing adjustment path is not following most of the later HUD matrix submissions; they do not yet identify the alternate producer or prove which later transition resets the layout.

The previous exit path released the cursor clip and capture before and after process termination, but ignored the Win32 return values and did not check whether the taskbar thread was responsive or what window receives hit tests over its bounds. A new isolated diagnostic build records those details in the completed `game_exit` Memory Watch event: cursor clip rectangle versus virtual desktop, taskbar response to a bounded `WM_NULL`, enabled/visible state, and hit-test window classes/PIDs at three taskbar points. This is diagnostic only; it does not restart Explorer or change taskbar state. System process and event-log inspection from the current shell was unavailable, so the next user-run capture is needed to distinguish a hung taskbar from a window/input interception issue.

Candidate package: `artifacts/research/taskbar-recovery-diagnostic-20261015/Gizmo86-20261015/`. Desktop publish succeeded; `Data/Gizmo86.Desktop.dll` SHA-256 is `C4E61832B9A82CC266AB198E7379B059C0D5EC3C6D44ED3EA5846CF61D02E01B`. It reuses the expanded HUD-trace helper `897C2EB011F49633809FC5264AD00FD7BD6186AE5C393B67EDB993AE83F7BB5B`. Runtime taskbar diagnostics are pending.
The diagnostic candidate's `Settings/last-folder.txt` points to `D:\Games\Pitfall - TLE - disposable`; the primary install remains untouched.

#### Taskbar failure timing correction (2026-10-15)

The user clarified that taskbar clicks stop responding when Pitfall starts or is running, rather than when it closes. The earlier candidate only sampled the desktop after termination, so that capture cannot explain the reported timing and should not be used to conclude the exit path causes the issue.

The launch path now schedules five bounded observations at approximately 0.1, 0.5, 1.5, 5, and 12 seconds after the game process starts. Each observation is read-only: it records the game's main-window bounds/class/topmost state, the foreground window and process, cursor clip rectangle, taskbar response/enabled/visible state, and window classes/process IDs hit at three points on the taskbar. It does not release cursor capture, synthesize input, or change focus. Samples are attached to the original `game_launch` correlation ID in the active Memory Watch event log. The next run must leave Memory Watch monitoring enabled to retain these events.

The user's launch-time run confirmed that taskbar clicks remain unresponsive until Explorer is restarted. Its Memory Watch session is `artifacts/research/taskbar-launch-diagnostic-20261015/Gizmo86-20261015/logs/20261014-222249-748-0e21eff706434b94b06b8f4ce3d298cd/events.jsonl` (UTC). It records Pitfall as topmost with a 1600x1200 window at 100 ms, then non-topmost at 500 ms with a 1304x784 outer window. At 5 and 12 seconds Chrome is foreground, while the game remains non-topmost. The cursor clip matches the virtual desktop at every sample. The taskbar probe reports `TaskbarFound=false`, so it provides no taskbar hit-test or response evidence; the game path in this capture is the primary install.

The evidence rules out a persistent topmost window and cursor confinement, but it points to a brief startup z-order/full-screen transition. `P9_CreateDevice` forces the actual device to windowed mode, and prior engine research found one `CreateDevice` call and no `Reset`; therefore this candidate demotes Pitfall's own topmost windows from a short worker started when the configured helper loads, before Direct3D setup, then keeps checking for two seconds. It does not alter another process or synthesize input. This is a targeted prevention trial, not yet a confirmed root-cause fix.


The updated isolated trial package is `artifacts/research/taskbar-startup-zorder-fix-20261015/Gizmo86-20261015/`. The 32-bit helper built successfully with undecorated D3D9 exports; its SHA-256 is `96FBA26DFC6F595B3CAD7F8C88068FA18D60673A87D2C1E0D94408C6C0B29DCE`. It is staged in the package's managed helper payload. The package still targets the disposable install at `D:\Games\Pitfall - TLE - disposable`; it does not replace the release package or either game helper directly.

#### Taskbar probe correction (2026-10-15)

The user retested and reports that taskbar clicks still stop responding as soon as Pitfall launches, so the startup z-order guard is not confirmed as a fix. Review found the taskbar probe declared `FindWindowW` without Unicode string marshalling; consequently its `TaskbarFound=false` result was a probe bug, not evidence that Explorer lacked a taskbar window. A separate read-only shell probe found the `Shell_TrayWnd` window, got a timely `WM_NULL` response, and hit `MSTaskSwWClass` at the center of the taskbar while Pitfall was not running. This is only a baseline and says nothing about the failing in-game state.

The P/Invoke now explicitly uses Unicode marshalling so the launch-time samples can record taskbar responsiveness and hit-test ownership. The corrected diagnostic was republished in the isolated package (`Data/Gizmo86.Desktop.dll` SHA-256 `251EA3238EB21978F4FBB8BC70266B35569A3570DF962A6CD767FF0C2C926631`). Confirm the recorded launch `targetPath` for every run; the portable browsing-folder setting does not select the active game installation.

#### Taskbar-disabled state captured at launch (2026-10-15)

The Unicode-corrected probe captured the reported failure. At 100 ms, `Shell_TrayWnd` is enabled and responds to `WM_NULL`. By 500 ms, `IsWindowEnabled` is false, while the taskbar still responds to `WM_NULL` and hit tests at the taskbar points resolve to Explorer's `Shell_TrayWnd`/children rather than Pitfall. It stays disabled in the 1.5, 5, and 12 second samples, including when Chrome is foreground. The cursor clip still covers the virtual desktop. Pitfall is topmost at 100 ms, non-topmost at 500 ms, and has resized from 1600x1200 to 1304x784 by 1.5 seconds. This identifies the failure state as Explorer's taskbar window being disabled; it rules out a game window covering the sampled taskbar points and rules out cursor clipping, but does not yet identify what disables the shell window.

The candidate's launch event unexpectedly targeted the primary install (`D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe`) even though portable `Settings/last-folder.txt` names the disposable folder. The app resolves the active game install from its registered Windows location; `last-folder.txt` only tracks the last browsing folder and is not an install override. The primary folder currently contains the trial D3D9 helper hash `96FBA26DFC6F595B3CAD7F8C88068FA18D60673A87D2C1E0D94408C6C0B29DCE`, and its log records the startup guard. Do not use the portable last-folder value as proof that a launch is targeting the disposable copy; verify the launch event's `targetPath` before testing.

#### Bink display-mode call path (static lead; 2026-10-15)

The corrected launch probe still shows the taskbar enabled at 100 ms and disabled by
500 ms, while Explorer continues answering WM_NULL and owns the taskbar hit-test
points. The game window is no longer topmost by the 500 ms sample, and the cursor
clip remains the full virtual desktop. This still identifies the failing state but
not the caller that caused it.

A static import and disassembly review found a possible video-related display-mode
path. The primary install's binkw32.dll (SHA-256
E3D19E66B6135925116C8E7585B6E6E3746E50D79F1EC863CDA615B0189DF1A9) imports
USER32!ChangeDisplaySettingsA. A call site within BinkBufferOpen passes a
DEVMODEA pointer with flag 0x4 (CDS_FULLSCREEN); a BinkBufferClose path calls the
same API with a null mode and that flag. The helper log records Bink video opens
during startup. This makes Bink's display-mode handling a plausible lead even when
Gizmo forces the D3D device to windowed presentation. Static presence and call
sites do not establish that this API was called during the captured run or that it
disabled the taskbar.

The primary install rollback completed after Pitfall was closed. Its original
Game\d3d9.dll hash is
897C2EB011F49633809FC5264AD00FD7BD6186AE5C393B67EDB993AE83F7BB5B; the original
config and ownership record also match their journaled previous hashes. Gizmo
remains open. No further primary-install files were changed.

Next diagnostic: on the disposable copy only, trace Bink's ChangeDisplaySettingsA
calls with their mode fields, flags, result, and current display mode immediately
before and after; correlate the first mode change with the taskbar enabled-state
transition. Do not block the API until a runtime call is observed and the request's
purpose is understood.
#### Disposable Bink display trace and taskbar reproduction (2026-10-15)

A bounded 12-second run used only the disposable game copy. The diagnostic D3D9
helper installed its Bink ChangeDisplaySettingsA trace successfully and forwarded
calls unchanged. The taskbar was enabled at 27 ms, then disabled by 194 ms. At
125 ms the game window was 914x686 and topmost; by 194 ms it was non-topmost. Chrome
remained foreground throughout the captured transition. The primary display mode
stayed 1829x1143 in every sample. Bink opened 004.smo, but the helper recorded no
ChangeDisplaySettingsA call during the run.

This run reproduces the symptom without a Bink display-mode call or an observed
display-mode change. The Bink hypothesis is not supported for this startup path;
the still-unexplained transition occurs while the game is windowed, non-topmost,
and in the background. The game closed through its window and the taskbar was
enabled afterward, so no Explorer restart or taskbar recovery call was needed.

The diagnostic helper was removed and the disposable copy's three pre-test files
were restored and SHA-256 verified: d3d9.dll
E72184D36203D91992D1FA929FAB89F46DC4116E8EAEC673F77F3E5862469FA7,
gizmo86-d3d9.ini
4C72D24790D2EA8C5A1A8DF4851D6205EFA7DA89956114DCA79B3D3AD39E8C28, and
gizmo86-d3d9.log
51DDEBD462439A970569F4DFC0801C3E6B90D473CF9DB01DFD5F441101F4BEBC. The raw
observations and before-images are retained under
artifacts/research/taskbar-bink-mode-trace-20261015/run-20261015-005536/.
#### Taskbar launch failure: confirmed caller and verified guard (2026-10-15)

The Bink display-mode hypothesis was tested on the disposable install and is
refuted for this startup path: the traced BinkBufferOpen video path ran, but
ChangeDisplaySettingsA was never called. The primary display mode remained
1829x1143 while Explorer's taskbar became disabled. Do not attribute this
windowed-launch failure to Bink or to exclusive display ownership.

A memory snapshot and disassembly identified the caller in the game's own
executable. At VA 0x60DFB8, it looks up Shell_Traywnd with FindWindowA;
at 0x60DFCB through 0x60DFD4 it calls EnableWindow(hwnd, FALSE).
A later path at 0x60E02B through 0x60E034 calls EnableWindow(hwnd, TRUE).
In the captured startup path, that re-enable did not occur during the observation
window. This directly accounts for the taskbar remaining visible and responsive
to WM_NULL while rejecting clicks.

The native D3D9 helper now checks the game's API table against the expected
USER32 exports and hooks only its EnableWindow slot. For a configured
windowed launch, a request to disable a window whose class is exactly
Shell_TrayWnd is forwarded as TRUE. Other windows and calls pass through.
The hook is limited to a verified API slot and does not alter Explorer or
synthesize input.

On the disposable copy, the guard logged installation and the refused
EnableWindow(FALSE) request. The taskbar remained enabled in all 127 samples,
and the game closed normally. This is a successful runtime verification of the
specific launch-time taskbar failure. The primary install was restored to its
journaled pre-test files and has not been modified by this final release build.

The clean release is published at
artifacts/publish/Gizmo86/win-x64/. Gizmo86.exe SHA-256:
DFE44691C4AC3A520103250D2C075B52FAE006BA8AC6D678126DAC4C5C5AD842.
Packaged Data/gizmo86-d3d9-shim.dll SHA-256:
0A14F0BBE770A3D630B7FD7C2626F6BD25CA0D96A6DAA42BF20D9D3DA1FA485A.
The release helper contains the taskbar guard and does not contain the
opt-in Bink diagnostic trace.

#### HUD corner placement after entrance animation (2026-10-15)

The user clarified that the 16:9 HUD does not revert at the instant a level loads. It first animates into view at the widescreen positions, then snaps back to the centered 4:3 anchors when that entrance animation finishes. This narrows the failure to a later/static HUD rendering path.

The saved 1280x720 regression trace records LifeMeter and HudInventory render calls continuing after scoped matrix adjustments stop. Matrix adjustments rise from 537 to 546 while render counts rise from 120 to 213; passthrough matrix calls rise from 118 to 120. This is consistent with the observed snap-back, but the trace by itself does not prove which screen-quad submission path is used after the animation.

A candidate helper adds a second correction for screen-space quads while the verified LifeMeter or HudInventory render scope is active. It moves the left and right groups outward by half the difference between the current width and a 4:3 canvas at the current height. The path is limited to a full-size viewport/render target, runs only above 4:3, and preserves the existing 4:3 placement. Bounded diagnostics record candidate and adjusted quads. Build succeeded as a 32-bit D3D9 proxy; visual acceptance after the HUD animation is still pending.

The candidate is staged in artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll (SHA-256 12236ECC51AC4FF853E4CA4FFFCE197CDCFE9462D365B2BD25D81847B5C121EC). The previous taskbar-guard helper is preserved at artifacts/research/hud-corners-after-entry-animation-20261015/pre-stage/gizmo86-d3d9-shim.before.dll (SHA-256 0A14F0BBE770A3D630B7FD7C2626F6BD25CA0D96A6DAA42BF20D9D3DA1FA485A). Gizmo86.exe is unchanged (SHA-256 DFE44691C4AC3A520103250D2C075B52FAE006BA8AC6D678126DAC4C5C5AD842).

Next runtime check: close and reopen the published Gizmo, launch the disposable game at 16:9, enter gameplay, and wait until the HUD entrance animation finishes. Confirm whether the life/canteen meter and item wheel remain at the widescreen corners. If they still snap back, collect the new bounded HUD screen-quad trace so the settled draw route can be identified.
#### HUD position after entrance animation: trace and cached matrix candidate (2026-10-15)

The user's latest run reproduces the snap-back at 1280x720. In gizmo86-d3d9.log, LifeMeter and HudInventory render counts continue from 69 to 307 while scoped matrix adjustments remain at 541. Unscoped matrix submissions continue from 43,779 to 65,282. The HUD entrance path therefore stops submitting matrices under its owner scope after the transition, even though the HUD render methods remain active. The attempted screen-space quad route recorded zero HUD candidates and did not affect the settled draw path.

The accompanying Memory Watch session is process 49156, the installed PC game, and has no known-address sources. It recorded 13 broad scans with hundreds of thousands to tens of millions of changed words per scan; nearly all change details were omitted by the per-scan cap. It does not isolate HUD state or explain the draw transition.

A new candidate records exact matrix-buffer addresses observed under the verified LifeMeter/HudInventory owner vtables. If the same buffer is later submitted outside that scope, it reuses the stored HUD group only while the original owner is still valid and the matrix still matches the measured shape. That path applies the same aspect-derived horizontal translation. Shape-matching unscoped matrices with different addresses are logged as candidates but are not changed. This keeps the follow-up correction limited and makes the next trace diagnostic if the snap-back remains.

The revised 32-bit helper builds and is staged in artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll (SHA-256 DFFFAD3305EFA6F442DEBEBDD7678D2FF31997449F44AEC6E2C6AC006534E49E). The prior screen-quad candidate is preserved at artifacts/research/hud-corners-settled-matrix-20261015/pre-stage/gizmo86-d3d9-shim.before.dll (SHA-256 12236ECC51AC4FF853E4CA4FFFCE197CDCFE9462D365B2BD25D81847B5C121EC). Next run should use the published Gizmo, then inspect the HUD after its entrance animation and check gizmo86-d3d9.log for “HUD cached matrix reused outside owner scope” or “HUD unscoped matrix shape candidate”.
#### HUD settled matrix groups (2026-10-15)

The failed retest used the exact staged helper (its SHA-256 matched the published DLL), so this was not a stale-helper run. The latest trace shows each verified LifeMeter and HudInventory render continuing to submit a first=0,count=3 matrix group. The helper shifted the separately submitted count=1 child matrices, but passed these three-matrix groups through unchanged. This is the remaining verified difference between the entrance and settled draw data.

A new guarded candidate applies the same measured aspect-derived horizontal offset to each matrix in count=3 calls, but only while executing the already verified LifeMeter or HudInventory render owner. It still shifts count=1 calls as before, leaves unrelated owners and counts untouched, and keeps copied matrices in the thread-local queue-lifetime ring. The i386 helper builds and is staged in artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll (SHA-256 85B47E0C5E5B3067019A96296712745C14D36BC736C543A10332F8F78460BF69). The pre-stage helper is preserved at artifacts/research/hud-count3-matrix-fix-20261015/pre-stage/gizmo86-d3d9-shim.before.dll (SHA-256 DFFFAD3305EFA6F442DEBEBDD7678D2FF31997449F44AEC6E2C6AC006534E49E). User visual confirmation remains pending.

## Renderer trace follow-up — 2026-10-15

The count-3 matrix adjustment was tested in the user run and the HUD still snaps back visually. Runtime counters showed repeated adjusted LifeMeter/HudInventory matrices after the entrance animation, so that transform path alone does not control the final visible placement. Preserve that result as evidence; do not treat the count-3 patch as a fix.

A diagnostic helper was built to record renderer viewport/render-target changes, selected projection matrices, and draw command matrices around the transition. It retains the current matrix adjustment and adds bounded, low-overhead tracing. Candidate SHA-256: D814B44AA29B1DA439ACD9F9476C2F0B0F6A04420ACB30DA8F83860F1D33341D. Previous staged package helper SHA-256: 85B47E0C5E5B3067019A96296712745C14D36BC736C543A10332F8F78460BF69. Candidate was staged only in the published Gizmo Data package; the game folder was not directly modified for staging. Pre-stage helper backup: artifacts/research/hud-renderer-trace-20261015/pre-stage/gizmo86-d3d9-shim.before.dll.

Next capture: launch through Gizmo at 16:9, enter gameplay, wait for the HUD entrance animation to finish, then inspect the runtime log for viewport/projection transitions and compare the resulting HUD draw state.
#### HUD renderer trace result and investigation packet (2026-10-15)

The user confirmed that the HUD still snaps back after its entrance animation. A fresh trace at 1280x720 records only two viewport/target states: the 1280x720 backbuffer and a 64x64 offscreen target. No 4:3 projection candidate was recorded; the camera aspect changes from 4:3 to 16:9, and the HUD camera producer reports a 0.75 horizontal fit.

The trace has 57 HUD runtime summaries. HUD render calls continue through the final sample (HudMain 6423, LifeMeter 6256, HudInventory 6256), while scoped matrix adjustments remain at 644. At that sample, matrix calls total 596115, with 595471 unscoped. No cached-matrix reuse hits or unscoped HUD-shaped candidates were logged. This rules against a viewport switching back to 4:3 in this run and shows that the existing owner-scoped matrix matcher does not track the settled repeated draw path. It does not yet identify the final submission function.

The raw capture, repeatable PowerShell scanner, generated scan report, and a read-only Astra Low investigation brief are retained under artifacts/research/hud-renderer-trace-20261015/. The raw capture SHA-256 is 9CC1A2BB8C0C0BF24F563101CE930D109F7ECC46D5560AB3933C73CE2B919A0F. The scan report can be regenerated from a future log. No code change was made from this capture. After the user approved the investigation, Astra Low completed the read-only disassembly review; findings follow.
#### Astra Low read-only analysis of the settled HUD path (2026-10-15)

The analysis used artifacts/research/runtime-r00b-20261005/module.bin (SHA-256 5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909), interpreted with flat base 0x400000. For the addresses below, file offset is VA minus 0x400000.

Static disassembly identifies cached command-list replay as the strongest explanation for the snap-back:

- The existing hooks in native/d3d9proxy/ui_hud_position.h:201-236 wrap the LifeMeter and HudInventory render methods. Matrix enqueue interception is at lines 348-390, and cached-buffer matching is at lines 327-345.
- LifeMeter's render method at 0x5D1E20 checks owner flags +0x1A8 and +0x1AA. Its cached branch at 0x5D1E55 calls context virtual +0x4C with the list object at owner+0x1A4. Its uncached branch calls owner virtual +0x110 at 0x5D1E66.
- Inventory's render method at 0x5C7880 checks owner flag +0x494. Its cached branch at 0x5C78A7 calls context virtual +0x4C with the list at owner+0x490. Its uncached branch calls owner virtual +0xF0 at 0x5C78B8.
- Inventory constructs its cached list at 0x5C77CC-0x5C7860. It gets a recording context through global 0x920DF0 virtual +0x38(1), calls inventory virtual +0xF0 directly at 0x5C7830, finalizes through global virtual +0x3C at 0x5C7848, stores the list at owner+0x490 at 0x5C784E, and copies the cache flag from +0x494 to +0x495.
- Context vtable cell 0x8A9E0C (vtable base 0x8A9DC0, +0x4C) points to 0x6CDBC0. That routine enqueues opcode 6 and places list+0x1C in the command payload.
- Renderer opcode table cell 0x8FFF98 maps opcode 6 to 0x69AEF0. The handler pushes the current command cursor at renderer+0xF18 onto its return stack (+0xF1C, depth +0xF44), then redirects the cursor to the cached child list.
- The renderer loop at 0x69A3AD-0x69A418 dispatches commands from that cursor. Opcode 0x0C maps to 0x69B290, which copies a matrix pointer from command+4 into renderer matrix storage at +0x370 + first*64.

This fits the capture: the helper adjusted 644 scoped matrices, then the count stayed at 644 while the HUD render callbacks continued. The inventory cache builder calls virtual +0xF0 directly, outside the current render wrapper, so the cached command list can contain the original 4:3 positions. Later calls to virtual +0x4C replay the list without invoking the matrix-enqueue hook again. The zero cached-buffer matches in the log do not rule this out because cached replay skips matrix enqueue entirely.

Runtime references in the preserved capture: viewport state at line 39; HUD camera fit at line 3729; render summaries at lines 4357, 4367, and 4465. These establish the 1280x720 viewport and the matrix-adjustment plateau, but do not record cache flags, list pointers, or opcode-6 calls. Thus cached replay is a strong static explanation, not yet a runtime-confirmed attribution for each visible HUD element.

Smallest next diagnostic: add a bounded forwarding trace at context vtable cell 0x8A9E0C / target 0x6CDBC0 to log the caller owner/group, cache flags, list pointer, and list+0x1C. Then follow those exact list entries through opcode 6 and capture nested-list entries and opcode-0x0C matrix payloads. Do not assume command lists are linear arrays; handlers can redirect or advance the cursor.

A narrow inventory correction could establish the existing HUD scope around virtual +0xF0 (0x5C78D0), which is used by immediate rendering and cache construction. The analogous LifeMeter candidate is virtual +0x110 (0x5D1E80), but its cache-construction caller remains unconfirmed. Do not implement either correction until the bounded trace proves the list and matrix path. The current 1024-entry rolling matrix buffer also has no demonstrated guarantee that its lifetime covers reusable cached lists.

#### Bounded cached-HUD-list replay diagnostic (2026-10-15)

The approved one-capture diagnostic adds -HudCacheTrace, which requires -RenderTrace. Its separate header, native/d3d9proxy/hud_cache_trace.h, installs only after the verified LifeMeter/HudInventory owner scopes. It checks the fingerprinted executable's known vtable cells and 16-byte function prologues before hooking; any mismatch skips installation.

The diagnostic forwards the original calls unchanged and only reads/logs:

- HUD cached-list submissions at context vtable cell 0x8A9E0C, including owner/group, flags, list object, and the stream pointer stored at list+0x1C.
- Opcode 0x06 list replay, including stream, command cursor, and renderer depth before/after dispatch.
- Opcode 0x0C matrix payloads only while the renderer depth is inside a registered LifeMeter or HudInventory list. It records matrix pointer, first/count, shape classification, scale, and X/Z translation; later changes to the same command are also recorded.

Caps are 64 distinct list records, replay nesting depth 8, and 128 distinct matrix-command observations. The probe does not walk command streams linearly and does not alter list data, matrix values, draw calls, or game state.

The opt-in build succeeded as i386 with both Direct3D exports. Candidate: artifacts/research/hud-cache-trace-20261015/build/gizmo86-d3d9-shim.dll, SHA-256 381475D207AFF45EEC98F7C29967395324F35705671884CDDE8C35C126FE6D21 (377,344 bytes). It is staged in the published package at artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll. The pre-stage helper was copied byte-for-byte to artifacts/research/hud-cache-trace-20261015/pre-stage/gizmo86-d3d9-shim.before.dll, SHA-256 D814B44AA29B1DA439ACD9F9476C2F0B0F6A04420ACB30DA8F83860F1D33341D. Stage metadata is in artifacts/research/hud-cache-trace-20261015/pre-stage/stage-manifest.json.

No Pitfall or Gizmo process was running during staging, and the game folder was not written directly. At that stage, runtime attribution remained unverified; the capture and subsequent package-helper restoration are documented in the live-capture section below.
#### Live cached-list capture (2026-10-15)

The approved one-capture run used 1280x720 (16:9) and recorded the primary install at D:\Games\Pitfall - TLE\Game. The game was closed normally after capture. The raw log is artifacts/research/hud-cache-trace-20261015/capture/gizmo86-d3d9.log (4,700 lines, SHA-256 BD42C32A247699C1E49D42085CE8500E5358E0E5C7157C087401905A87E6723B).

The runtime capture now confirms cached-list replay in both visible HUD groups:

- Log line 4372 records HudInventory owner 0x05DCDD30, vtable 0x0089F840, cached root stream 0x05DFC928, flags 01/01, submitted from caller 0x005C78AA. Lines 4406-4413 show that root being replayed and its matrix commands consumed.
- Line 4553 records LifeMeter owner 0x05DCB480, vtable 0x008A04D8, cached root stream 0x05DFCAC0, flags 01/01, submitted from caller 0x005D1E58. Lines 4571-4577 show the root replay and its matrix commands.
- The renderer continues replaying these lists and their nested resources. By line 4694, render counts reach HudMain 567, LifeMeter 526, and HudInventory 526, but scoped HUD matrix adjustments remain at 157. The backbuffer remains 1280x720 with aspect 1.777778.

This confirms why the position correction disappears after the entrance animation: the existing hook translates matrices while they are enqueued under the HUD owner scope, while settled rendering replays cached commands and bypasses that enqueue hook. The cache replay route is now runtime-confirmed; the final screen-space offset is not.

Do not use lines 4695-4699 as coordinates. Their repeated float value is 0xDDDDDDDD, a poisoned/freed-storage pattern. The count-three matrix samples also expose only the first matrix. Settled transforms fall outside the current shape matcher's ranges, so a shape-only patch would be unsafe.

The approved Astra Low read-only review independently disassembled opcode 0x0C at 0x69B290. It copies the matrix data synchronously into renderer storage before returning. The smallest candidate fix is therefore to translate a temporary matrix copy at opcode 0x0C consumption, restricted to validated LifeMeter/HudInventory cached root lists, while avoiding nested resource lists and double translation. The trace does not establish all three matrix roles or confirm the final pixel position, so those remain separate implementation and visual verification gates.

The diagnostic build was 381475D207AFF45EEC98F7C29967395324F35705671884CDDE8C35C126FE6D21. The published Gizmo package helper has been restored to its pre-stage hash D814B44AA29B1DA439ACD9F9476C2F0B0F6A04420ACB30DA8F83860F1D33341D. During the run, Gizmo copied the diagnostic helper into the primary Game folder; that installed copy remains diagnostic until Gizmo's managed Apply Settings path refreshes it. I did not overwrite the game-folder DLL directly.


#### Production-helper refresh capture (2026-10-15)

After applying settings, the primary game loaded the restored production helper (SHA-256 D814B44AA29B1DA439ACD9F9476C2F0B0F6A04420ACB30DA8F83860F1D33341D) at 1280x720 with hud_position=modern. The flushed log is artifacts/research/hud-cache-trace-20261015/capture/production-helper-refresh-1280x720.log (4,448 lines, SHA-256 FB82830D72775E15568E8C869EE89D30EF73F6E39AFA668DB5D8BEFBCC33A39E).

This ordinary-helper run contains no cached-list probe events, as expected. It independently reproduces the correction plateau: the final runtime sample has 4,427 LifeMeter and HudInventory renders but only 650 scoped adjustments, with 427,293 unscoped matrix submissions. The backbuffer stays 1280x720. This corroborates the settled-render path problem but does not independently identify list replay; the earlier one-capture probe did that. Pitfall was closed normally after the capture, and its installed helper remains the restored production build. No Astra review was used for this follow-up.


#### User follow-up capture and cached replay candidate (2026-10-15)

The user supplied a fresh 1280x720 run from the primary game folder. The preserved log is `artifacts/research/hud-cache-trace-20261015/capture/user-run-1280x720.log` (SHA-256 `C6C6A45907427564E2EE005354B6F3D5D002AB068F67DC6DC396FCC72D67175C`). It confirms `hud_position=modern`, `skip_intro=1`, and a 1280x720 backbuffer. In the final runtime sample, LifeMeter and HudInventory had each rendered 8,616 times while scoped adjustments remained at 660; unscoped matrix submissions reached 816,094. This capture has renderer/command tracing but not the optional cached-list probe, so it corroborates the settled-path plateau without adding cache attribution. The earlier cache-probe capture remains the evidence for the two root streams and opcode 0x0C path.

A production candidate now tracks only root cached-list submissions from the verified LifeMeter and HudInventory call sites, validates their owner vtables, and applies the existing aspect-derived translation to a temporary matrix copy when opcode 0x0C consumes a direct root-list matrix. Replay depth gates out nested resource lists, and the original cached stream is not mutated. The hooks install only in non-trace builds and only after the known slot targets and function prologues match.

The candidate built as i386 with the two undecorated Direct3D exports. File: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-hud-cache-fix-candidate\gizmo86-hud-cache-fix-candidate.dll` (SHA-256 `03DF394F0F0B1E0EBBA150F2AC2510BDFC7A0EA60F5031DF9B3FFCBA7EB0D013`). A separate `-RenderTrace -HudCacheTrace` build also succeeded, preserving the read-only diagnostic path. Neither helper has been installed into a game folder. The remaining check is a visual 1280x720 run in the disposable copy after the HUD entrance animation settles.


The same run continued writing, so a later live snapshot was preserved at `artifacts/research/hud-cache-trace-20261015/capture/user-run-1280x720-snapshot-1357.log` (SHA-256 `C09F84C64AB80149854C8E2ACCFBC2C561A1BEF0DF3A4C50B9C7D9BCC935DB7F`). At its final recorded sample, LifeMeter and HudInventory had each rendered 42,448 times; scoped adjustments were still 660, with 3,963,877 unscoped submissions. It still contains no HUD-cache probe events. This is a live snapshot, not a confirmed closed-run log.

#### Disposable candidate launch attempt (2026-10-15)

The HUD cache replay candidate was built with `native/d3d9proxy/build.ps1` and staged only in `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll` (SHA-256 `AA1470079567329FD30ACDC4075BD95B766BFD671C74367D402A6EC54F46325F`). The pre-test disposable helper was preserved at `D:\Games\Pitfall - TLE - disposable\debug-captures\hud-cache-replay-20261015\d3d9-original.dll` (SHA-256 `E72184D36203D91992D1FA929FAB89F46DC4116E8EAEC673F77F3E5862469FA7`). The game config hash was unchanged.

Launching the disposable executable directly from this shell failed before the proxy wrote a new log, with Windows reporting `Illegal System DLL Relocation`. Repeating the same direct launch after restoring the original helper produced the same error. This does not establish a candidate-specific failure; the current shell launch path cannot provide the visual check. The rebuilt candidate remains staged in the disposable copy for launch through the user's normal Gizmo path. Visual HUD behavior after the entrance animation remains unverified.
#### User visual tune: inward HUD adjustment (2026-10-15)

The user confirmed that the cached-replay candidate stayed in place after the HUD entrance animation in the disposable 1280x720 run, then asked to move both groups slightly closer to center so their edge margin matches the native 4:3 placement. The run log recorded outward translations of -127.5934 for LifeMeter and +126.0756 for HudInventory. `ui_hud_position.h` now applies a shared 0.90 multiplier to the outward translation in both the production cached-replay path and the direct matrix path; child spacing remains unchanged.

The rebuilt candidate is `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-hud-cache-replay-build-90-20261015\d3d9.dll` (SHA-256 `BD492A9A3FCA539E06C2C5AD15678D14118405799171170D2B290CCC59F50C7F`). Build verification confirmed i386 and the expected undecorated Direct3D exports. The currently staged disposable DLL is still the previous candidate (SHA-256 `AA1470079567329FD30ACDC4075BD95B766BFD671C74367D402A6EC54F46325F`); the game was still running when this adjustment was built, so the new candidate has not yet been installed or visually verified.
#### 4:3 margin comparison and per-group candidate (2026-10-15)

The user supplied a current 16:9 gameplay screenshot and an earlier 4:3 gameplay reference. Approximate visible edge margins are 2-3 px for the left LifeMeter and 8-10 px for the right inventory group in the current 16:9 image, compared with about 23 px and 40-42 px in 4:3. Since the screenshots have similar displayed game height, this is a useful visual comparison, though the pixel readings are approximate.

The shared 0.90 inward factor would recover only about 10% of the outward correction and would still leave both groups too close to the edges. The next candidate uses separate factors, 0.82 for LifeMeter and 0.69 for HudInventory, to account for the different measured margins. Both the direct matrix and cached-list replay transforms use the group-specific factor.

Candidate built as i386 with expected Direct3D exports: C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-hud-margin-compare-20261015\gizmo86-d3d9-hud-margin.dll. SHA-256: 7D7B33568B47308D28686E6FFCC4EFCAE4B9D5F2ED190E47B6C6EAE577F873B9. The candidate is not installed in the game; visual verification in the same 16:9 gameplay scene is pending. The game folder remains unchanged.

#### Disposable launch repro and shipping-helper correction (2026-10-15)

In the user's 1280x720 disposable run (PID 15724), `gizmo86-d3d9.log` confirmed `hud_position=modern`. The direct LifeMeter/HudInventory matrix path moved the entrance positions by -127.593 and +126.076 game units. After updates, HUD render counts continued increasing while the direct scoped-adjustment count plateaued; the log had no `HUD cached replay position` installation entry. The helper loaded by the game and the pre-rebuild published helper both had SHA-256 `0A14F0BBE770A3D630B7FD7C2626F6BD25CA0D96A6DAA42BF20D9D3DA1FA485A`, and that binary did not contain the production cached-replay hook's installation message. The symptom—HUD briefly at the widescreen position, then returning to 4:3 positions on HUD refresh—matches the missing replay correction.

Rebuilt the shipping helper with no trace defines. The i386 DLL is 366,592 bytes, SHA-256 `90EAD8B58DCF6756FDCE3AC3E94FEB66C58D0D635D7D3698C654D2D879868713`; it contains the verified cached root-list/opcode `0x0C` transform hook. Published it with the Desktop app to `artifacts/publish/Gizmo86/win-x64` without cleaning the folder, so portable settings were retained. The game still has the old helper on disk; Gizmo's normal Apply/Launch path detects the package mismatch and prepares the new helper before launching. Visual confirmation after the next launch remains pending.

#### HUD placement acceptance and performance pass (2026-10-15)

The user confirmed that the HUD stays in its corrected position through updates and does not jump back. Treat the modern HUD corner anchoring issue as visually accepted.

The last helper trace records roughly 9–12 `HudMain` render callbacks per second in gameplay. This is a frame-rate proxy, not a direct Present/FPS measurement. The shipping hot path now skips all matrix bookkeeping when modern HUD positioning is disabled, samples runtime diagnostics once per 1024 matrix submissions, rejects non-HUD matrix shapes before scanning the matrix cache, and keeps a per-thread last-hit cache for replayed HUD lists to avoid repeated locking and table scans.

The current shipping helper is 368,128 bytes, i386, SHA-256 `3272FDAF03EE7E793B98779B447BC4FE2AF1E252FDB056F7C9564A1E486E1B8E`. It was installed into the disposable game through Gizmo's transactional helper API; the existing ownership record and rollback journal were updated. The game remains configured for windowed 1280x720, Fit video scaling, skip-intro, and modern HUD corners. Performance improvement still needs a same-settings gameplay comparison.

#### Event-oriented HUD fast path (2026-10-15)

The user suggested looking for HUD changes at events such as item equip/unequip, health or canteen updates, and level changes instead of repeatedly scanning during rendering. The production helper already has those useful boundaries: the verified LifeMeter and HudInventory render paths submit their cached command-list roots when a list is built or refreshed. The enqueue hook records the stream, owner, and group then. The replay hook recognizes those streams and adjusts only their direct opcode `0x0C` matrices. The existing owner-scoped matrix path remains responsible for direct HUD rendering while a list is being built.

The last available disposable trace is from 2026-10-15 16:22 and is not a post-change FPS measurement. Its final sampled counters show 11,264 matrix submissions, of which 11,124 were unscoped (98.8%). Both HUD roots were registered and replayed. That establishes a large volume of unrelated scene matrices reaching the generic HUD callback; it does not prove those calls alone caused the low FPS.

In `native/d3d9proxy/ui_hud_position.h`, once all three cached-list hooks pass their known address and byte-signature checks, unscoped matrix submissions now forward straight to the game's original function. They skip HUD counters, matrix-shape checks, and fallback cache scans. Scoped HUD work and cached-list replay correction remain enabled. If the cached hooks fail verification, the old generic fallback remains active. A newly built/updated HUD list is mapped at enqueue; an existing list keeps its mapping while replayed. This avoids scanning all game memory and avoids classifying ordinary world matrices every frame.

The no-trace shipping helper built as i386, 368,640 bytes, with the expected undecorated Direct3D exports. SHA-256: `FC2104BBA70866EA928DAC3D633236AA617EA3507B6E1D4D6257E8470F8EFB5B`. It is staged in the published Gizmo `Data` folder and the authorized disposable game's `Game` folder. The prior candidate is backed up under `artifacts/research/hud-event-cache-pass-20261015/pre-fast-read/`; the pre-stage copies are under `artifacts/research/hud-event-cache-pass-20261015/pre-stage/`. To preserve Gizmo's ownership contract, the game folder was restored to its recorded helper hash before reapplying this package candidate with `OwnedDisplayPreparation`; `ValidateExisting` now confirms ownership. The config hash remains `5DCC9A9B4E168FE74AEA8D32BE3672D2B3AF4217358A8BE2C6F92A6815016644`. The installed original game was not changed. In-game FPS and HUD behavior still need a same-settings run; do not call the performance issue fixed until that comparison is available.

#### Cached-transform hot-path review (2026-10-15)

The 16:9 runtime log confirms the cached HUD replay hooks install successfully. Reviewing the remaining opcode `0x0C` callback found a missed cost: even when no tracked HUD replay was active, it performed `BridgeRange` checks on the command and renderer depth. `BridgeRange` calls `VirtualQuery`, so the hook paid for memory queries on ordinary cached world transforms. The earlier unscoped fast path covered direct matrix submissions but not this cached-command path. The callback now forwards immediately when there is no active HUD replay; active HUD commands retain the existing validation and adjustment. After installing this helper, the user confirmed gameplay FPS returned to normal, with occasional brief lag. Keep the optional FPS counter off during use.

Built the shipping i386 helper with no trace defines, 371,200 bytes, SHA-256 `BC46B945407DD1BA30E369650BAAD3AF4348C0B60FF85327CA65643BBBD6AFC5`. It is staged at `artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll` and the same hash is installed in the disposable game's `Game` folder. The optional FPS overlay remains off by default.

### Consolidated live result (2026-10-24)

The user confirms the Canteen meter updates immediately after use and current-health changes update immediately. Maximum-health-only changes still do not refresh the visible meter; new pips appear around screen center, and reducing the maximum does not contract the holder until a level change. The user also reports that 1/1 is not available in the game. An earlier helper sample of 1/1 is not enough to establish that the value persisted, because later samples read 1/2 and 1/3 without a controlled timed readback.

Separately, the user accepted the HudRefreshStable candidate's widescreen placement and stable 60 FPS behavior, with no 4:3 jumps during the confirmed run. Keep that accepted renderer path unchanged while investigating maximum-health redraw. The private LifeMeter refresh continues to skip because the live resource-provider pointer is null; a game-owned rebuild/update path is still needed. The next useful live check is a controlled max-health increase and decrease with a short before/after memory trace and a bounded capture of the LifeMeter child count and final draw transforms.

## Preserved raw HUD position captures

The four windowed 1280x720 modern-layout regression runs are preserved in [the raw capture folder](runtime-traces/hud-position/README.md), including their process IDs, capture ticks, and SHA-256 hashes. The manifest records the original skip_intro=1 and hud_position=modern settings. These files are raw trace evidence; the findings and user acceptance are recorded above and in [RESEARCH.md](RESEARCH.md).
#### Health maximum edit and detached bars (2026-10-23)

The user reports that current-health edits show immediately, maximum health remains stale, and newly rebuilt health bars appear at screen center. The user also reports that a 1/1 maximum is not possible in the visible game.

The disposable helper log (`D:\Games\Pitfall - TLE - disposable\Game\gizmo86-d3d9.log`, last written 2026-10-23 22:24) sampled health `1/1`, followed later by `1/2`, `1/3`, and other values. This proves that the memory write reached 1/1 at a sample, but the capture does not isolate whether Pitfall clamped it, later changed it, or another test edit followed. A timed immediate/one-second readback is still needed before calling 1 HP supported.

DaveUltra's archived CheatLab `_give_stuff` and `_remove_stuff` routines also assign `m_healthMax` and `m_healthValue` directly; they do not call a LifeMeter update beside those writes. This corroborates the raw field route but offers no HUD-refresh fix. The archived PC Ghidra export is present locally as `PITFALL The Lost Expedition.exe.gzf`; it has not yet been opened in Ghidra for the native function's implementation or call ABI.

Every logged private HUD refresh attempt reports the provider at `0x912C98` as null and skips LifeMeter slot 67. The amount writer therefore verifies game memory but does not refresh the maximum meter. Existing LifeMeter placement logs only cover its recognized cached matrix submissions; they do not identify the transforms for the newly appearing bars. No screen-position patch is justified until those bars are attributed to their final draw owner.

The decoded script corpus gives a promising engine-native route: function-table entry 316 is `HarrySetMaxLife(int)`. Script `a03` calls it immediately before `SetHarryCurHealth(int)`; `a62-win the game` also calls it. These are VM calls with script context, not safe external addresses. No Gizmo call has been added because the native function registration, ABI, and correct game-thread/VM dispatch have not been validated. The next research step is to inspect that registered native call path; if it cannot be called safely, add a bounded trace that records LifeMeter matrices only when maximum health changes.

#### Follow-up observation (2026-10-24)

The user confirms the timer system works in-game; focus-loss pausing remains a separate planned feature. The user clarifies that the health bar refreshes when current health changes; changing maximum health alone does not trigger a refresh. A level change was also previously reported to refresh the display. Increasing maximum health can put added pip(s) at screen center; reducing it should contract the health-meter holder. The available trace still reports a null resource provider, so writing the maximum field and calling the guarded LifeMeter slot does not provide a safe redraw route. The next useful live diagnostic is to capture the LifeMeter owner and its child/layout state across one max-health increase and decrease, then identify which game-owned update path rebuilds and positions the health children. Do not change the accepted widescreen matrix path to compensate for this distinct layout defect.
#### Offline health-call and timed-readback review (2026-10-25)

The decoded script table identifies `HarrySetMaxLife(int)` at entry 316 and `SetHarryCurHealth(int)` at entry 314. In the saved module image (`module.bin`, SHA-256 `5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909`, assumed base `0x400000`), the 16-byte function-table rows at VA `0x8EEDE0` point to native implementations at row offset `+0xC`: entries 314 and 316 resolve to `0x4EA970` and `0x4EAAF0`. Both addresses are valid instruction boundaries in that saved image; the earlier statement that `0x4EAAF0` falls inside an instruction was wrong.

The same saved image shows the behavior relevant to the HUD. `SetBossMeterInstance` (entry 312) stores a resource-provider pointer at VA `0x912C98`; `SetBossMeterVisibility` (entry 313) writes a separate flag at VA `0x912C94`. LifeMeter virtual slot 67 at `0x5D03D0` checks that script-managed flag/provider and reads the provider's current/maximum getters to update its children. This is a boss-meter provider path, not a generic player-health setter, so calling slot 67 to redraw Harry's maximum-health pips is not safe or semantically justified.

`HarrySetMaxLife` clamps and writes Harry's maximum and current fields. `SetHarryCurHealth` dispatches through the player object's virtual method, clamps current health to the maximum, and writes the current field. Neither has an explicit HUD redraw in the inspected bodies. This explains why a verified memory write alone cannot promise a visible maximum-health update.

Gizmo's helper request is now diagnostic-only. On the game thread it logs current/max health, canteen values, LifeMeter child count, provider pointer/getters, and the provider-visibility flag; it never invokes slot 67. Gizmo reports that the values were written/read back separately from whether the game HUD redraws. The read-only `control health watch [seconds]` command still samples values about every 100 ms for 1–10 seconds. Next run: compare max-only increase/decrease memory samples with the visible pips and capture the diagnostic log; this checks persistence and owner state, but does not claim a redraw fix.

**Provenance limit:** this module capture is not hash-linked to the exact supported game executable. The archived executable has a virtual `.text` tail that is not backed by file bytes at the table RVA, so its packed file alone cannot confirm loaded table contents. The addresses and behavior above describe the saved module image only. Gizmo does not externally invoke these native functions.
#### Exact PC executable address-range clarification (2026-10-25)

A read-only PE section parse of the archived executable (SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`) shows `.text` at RVA `0x1000`, virtual size `0x55A000`, raw size `0x1B6400`, and file offset `0x400`. The archived table location at RVA `0x4EEDE0` lies within the section’s virtual range but beyond its file-backed bytes. Thus the packed executable cannot confirm that table’s loaded contents. The saved `module.bin` disassembly does show valid instruction boundaries for its candidate native pointers, correcting the earlier boundary claim, but that module capture is not tied to this executable hash. Do not use it as authority for external calls into the current supported build.

### Supported-build max-health redraw source gate — 2026-11-06

A source review of `native/d3d9proxy/ui_hud_position.h` confirms that the health amount offsets and the HUD owner are different evidence classes:

- The supported-build amount service is documented against executable SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`: player pointer at `PITFALL.exe+0x517034`, maximum at actor `+0x634`, current at `+0x638`. These fields support reading/writing the values; they do not expose a HUD rebuild call.
- The helper captures the current LifeMeter from its render wrapper only after checking the live owner vtable is `0x8A04D8`. Its read-only sample records owner, raw `+0x4D0`, child count `+0x4D4`, health/canteen values, and provider pointer/getter addresses. It does not enumerate the child collection or record each pip's position/transform.
- The diagnostic request validates a LifeMeter owner and checks slot 67 at `0x5D03D0` against a saved-module vtable target, prologue, and return byte. It then logs the diagnostic and returns `DIAGNOSTIC_ONLY`; it never calls the slot. The slot's inspected implementation consumes the script-managed boss-meter provider. That implementation evidence is not hash-linked to the supported executable and does not establish a player-health refresh ABI.
- Existing HUD placement/cache hooks correct only already classified LifeMeter/HudInventory transforms. They do not attribute the new center-screen pips to a child, cached list, or final draw owner, so broadening their shape matching would be an unsupported layout patch.

**Decision:** no game-owned refresh, resize, or child-rebuild routine is proven for the supported executable. No native call, VM function-table call, child-field write, or shape-classifier expansion is justified by current evidence. Keep the guarded amount writer and accepted HUD placement behavior unchanged.

**Exact evidence needed for the next safe step:** on the exact supported build, capture one max-only increase and one max-only decrease while recording (1) memory readback before, immediately after, and after a short delay; (2) the same LifeMeter owner and child count across the operation; (3) child identities/classes and their inherited transforms only after the collection layout is validated; and (4) owner-linked cached-list rebuild or final quad positions for the added/removed pips. Separately identify the game-thread call site that naturally updates the meter after a current-health change or level transition, then verify its executable fingerprint, ABI, and player-versus-boss semantics before considering any invocation. Until that capture ties a specific update path and the detached pips to supported-build code, the safest next step is this bounded read-only correlation trace, not a refresh patch.
### Max health refresh trace (2026-11-20)

The user tested the live Shaman health upgrade and then a Gizmo max-only edit. The active game log is `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log`.

- Before the Shaman purchase, the helper read health `4/5`. The purchase changed it to `6/6`; the native LifeMeter tick observed max `5 -> 6`, stored displayed current/max `6/6`, and the user confirmed the pips updated in their normal HUD row.
- Gizmo then changed only maximum health `6 -> 7`; current health stayed at `6`. The hook updated the LifeMeter's cached maximum to `7` and its observed render-group identity changed, but the user saw no new pip. This proves the earlier dirty-byte-only hook was insufficient for a visible max-only redraw.
- The live hook verifies the exact LifeMeter vtable, native tick bytes, player actor, and health range before acting. The source now makes the LifeMeter's cached displayed-current value differ briefly only when max changes without a current change, then immediately runs the original game tick. The tick restores displayed current from Harry's actual current-health field and should take the same native current-change branch as the successful Shaman purchase; it does not change Harry's actual current health.
- Candidate `Gizmo86 1.0.2-rc.51` contains this change. RC50 was superseded because it could not adopt the exact installed RC49 helper without a local ownership record. RC51 permits that one-time migration only when the installed helper, Gizmo INI, and supported PC executable hashes match the observed values; unknown files remain rejected. The in-game max-only result remains unverified; the previous `6/7` test used the older installed helper and showed no pip.

Next acceptance: close Pitfall, run the RC51 executable, and apply the existing display settings once so Gizmo adopts its exact RC49 helper and installs the included RC51 helper. Then increase only max health by one while current stays unchanged. Confirm the added pip appears in the normal HUD row. Also reduce max by one with current still within range and confirm the holder contracts.
### RC51 max-only result (2026-11-20)

The user reported no visible change. Both the pasted session trace and the local game log show the RC51 hook ran: current health stayed 4, maximum went from 5 to 6, the cached-current transition was forced, and the native tick ended at displayed 4/6 with dirty cleared. The render-group hash changed. This rules out a stale helper and a failed write in this run. The missing pip remains unresolved. Compare per-pip visibility and render submissions during a native Shaman upgrade and a Gizmo edit before changing the refresh path again.

Same-session RC51 follow-up: owner 0524A050 stayed constant. The Shaman purchase changed 4/5 to 6/6 (log lines 497–500). Gizmo then changed 6/6 to 6/7 (541–547). The native tick recorded max 7 with dirty cleared and the render-group identity hash changed, but the user saw no additional pip. The existing trace does not record per-pip draw or visibility and cannot locate the remaining divergence.

### RC52 rendering comparison

RC52 records the LifeMeter child pointer and vtable for each active health slot after a max-health transition. It samples the direct and cached LifeMeter matrix paths on the tick thread for up to 500 ms and 48 observations per transition, with at most 12 transitions per process. The matrices identify positions submitted through those hooks. They do not establish exact slot ownership, final pixel visibility, or draws on a different thread.

Use the same save and candidate for the Shaman purchase and Gizmo max-only edit. Compare the matching numbered transition groups in the game log. The research script Read-LifeMeterTrace.ps1 extracts these lines and the related amount and group readbacks.

RC52 result: the Shaman purchase recorded six child slots and six aligned HUD matrices. The Gizmo edit recorded a seventh child of the same class, but no matrix samples for that transition. The edit occurred in the background and focus returned later. Missing samples cannot establish missing draws. Source follow-up starts the 500 ms window at the first matching matrix submission, retaining the 48-sample cap.

RC54: The Shaman purchase went 4/5 to 6/6 and visibly updated the HUD. The same LifeMeter rendered with cache flags 0/0 after purchase and 1/1 after the verified Gizmo edits to 6/7 and back to 6/6, with the same list pointer. Static analysis identifies 0/0 as direct rendering and 1/1 as list submission. Area change created a new LifeMeter with flags 0/0 and read gameplay max 6. The log does not show a successful write to max 5 or any post-area max increase. Investigate the game-owned cache invalidation and regeneration at the shop exit and separately trace request/readback for edits that never reached the actor.

RC55 clears LifeMeter +0x1AA once after a successful max-only native tick when both cache flags are set. The original render method then selects its direct path. The cached allocation and +0x1A8 remain engine-owned. Live acceptance should cover max-only increase and decrease in the same area, HUD position, and frame pacing after the edit.

RC55 visibly drew a detached sixth pip. Trace #2 associated six child matrices at child +0xF0. The first five had 21.5 spacing, with Z=178.693, and the sixth had zero translation. RC56 extends that verified row only for newly active zero-translation children after a max-only edit, before native drawing resumes. Runtime placement and holder resizing remain unverified.

RC57: runtime-r00b module.bin player LifeMeter layout at 0x5CEF18 through 0x5CF160 sets clip 4 and seeks it to (max-1)/9 (divisor at 0x8738A0). The helper repeats the seek for the normal player backing strip when replacing a cached draw, after matching live callsite and seek bytes. Cache invalidation now covers both directions even if current health also changes. The native direct draw loop at 0x5D1ED9 bounds 3D pip submissions by the new max. Visual acceptance remains pending.

RC59 run, PID 51208: Shaman 4/5 to 6/6, then Altar of Huitaca to Native Jungle and back, with new LifeMeter and HudInventory owners. Max edits reached 7, 5, 6 and 8. The holder seek skipped in state 2 with clip 4 and both signatures matching, isolating the state guard. One edit request failed current <= maximum validation. Native Canteen removal and ownership/quick-slot readback succeeded. The transition trace showed regular inventory HUD callbacks but no wheel mapping or selector burst. Actual animation clip starts and visual results remain unverified.

RC59 visual user report: a pip animated in on increase, but removal had no animation. RC60 allows the backing-strip seek in steady state 2 with clip 4 and the same live signature guards. Exit motion requires retaining the outgoing pip past the native loop count reduction. Prefer tracing the indexed LifeMeterCube_Out clip before using reversed In as a fallback.

RC61 uses the four verified player quick slots for the direct and cached wheel visibility checks. The RC60 canteen removal left ownership mask 0x100, so the previous ownership-only rule kept the wheel visible. The selector still uses full inventory ownership. Live hide/show acceptance remains pending.

RC63 separates max-health layout repair from cache invalidation. A valid max transition now positions new pips even if the previous edit already invalidated the list, and updates the backing strip in steady HUD state 2 independently of those cache flags. Visual behavior requires a live run.

Later local run (PID 36092, installed helper SHA-256 matched RC61 package): launch reached Altar of Huitaca and closed cleanly. The native log confirms 4/5 to 4/6, sixth-pip placement, holder seek and health cache invalidation. The Canteen remove/add/remove sequence verified ownership and slot masks 0/1/0, with cached wheel suppression following removal. This confirms the helper paths ran but does not establish on-screen positioning or that the wheel visibly returned. RC65 payload audit passed all 287 manifest hashes; the local run does not verify RC65 gameplay.

RC68 takes the game-owned LifeMeter entrance route on supported builds when a settled meter sees a max change. DaveUltra CheatLab Give Stuff provided the behavior reference; the local unpacked PC module confirms the entrance gate at 0x5CEEBE. Gizmo verifies those live bytes and phase gates before requesting the entrance. Existing layout correction remains a fallback when that route is unavailable. This refresh animates the meter entrance; a dedicated departing pip animation is still open.

### Outgoing pip clip asset inspection — source/data-only, 2026-11-24

The PC asset index and preserved raw exports confirm that `LifeMeterCube_Out` exists (stored CRC `0x26809E1D`, 361 bytes) alongside `LifeMeterCube_In` (164 bytes). The paired `LifeMeterCube` model is an unskinned five-part mesh (40 vertices, 20 triangles), so these clips do not have a normal skinned-rig association in the current catalog. The outgoing clip has one animation channel with rotation and translation tracks (11 and 14 keys, respectively), a 500-tick span, and one event at time index 60. Its event resource `0x43F363AF` maps to the `watermeter_splashlrg` script entry, whose checked-in disassembly only identifies a `Print(string)` call and the string `!Splash Large Particle!`; the event's runtime meaning is therefore not established.

This is enough to rule out the earlier assumption that no authored Out clip exists, but not enough to call it safely. The current live trace does not map a LifeMeter child to an animation entity/controller or establish the child’s lifetime after the active pip count drops. Calling the clip by name or reversing `LifeMeterCube_In` would still guess the native binding and could leave stale/dangling children. Next implementation step requires a bounded live trace of the departing child’s animation/controller and lifetime through a native max-health decrease; until then the new max-only layout fallback is the only source change.

### Max-only fallback layout update — source-only, 2026-11-24

The current source no longer assumes newly active children are at zero translation: it compares each child against the measured row position and corrects an off-row placeholder before native drawing. The row placement path now also supports a 1-to-2 maximum increase, using the existing first pip as an anchor and the 21.5-unit spacing measured between adjacent active pips. When the exact entrance animation gate is unavailable, every accepted max-only transition now attempts the signature-guarded native backing-strip seek rather than waiting for cache flags. This targets the detached pip and stale bar reports, but is not built or visually verified; it does not implement the Out clip or prove the decrease path.
