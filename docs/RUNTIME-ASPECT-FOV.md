# Camera aspect and UI/video work — 2026-10-06

## Status

The disposable research game has a working camera-aspect prototype. This is not yet a complete widescreen release: UI scaling, video sizing and visual gameplay acceptance remain pending. The original installed game is unchanged.

The preceding resolution/crop and background-input changes are described in [RUNTIME-DISPLAY-BRIDGE.md](RUNTIME-DISPLAY-BRIDGE.md). The user accepted that improvement and reported world stretching as the next problem.

## Camera evidence

The recognized camera has outer vtable `0x873658`, embedded vtable `0x8a61f8` at outer + `0x10`, and perspective consumer `0x634aa0` at embedded vtable + `0x24`. The consumer takes four stack floats with ECX as this and returns with `ret 16`: vertical FOV in degrees, aspect, near and far. It records arguments at associated object + `0x38` and builds the perspective matrix. See RUNTIME-R00B/R00C for disassembly provenance.

`native/d3d9proxy/camera_aspect.h` redirects only this engine-owned camera slot, after exact EXE fingerprint, function bytes, vtable and pointer checks. It does not replace a native D3D device vtable. Other camera types are forwarded unchanged. Initialization may precede global camera assignment; the existing game-thread keyboard update callback refreshes the recognized camera when it becomes available.

Read-only capture `C:/Users/Nick/Documents/ChatGPT/Personal Projects/gizmo-camera-r02a/camera-aspect-16x9.json` and corresponding `.log` recorded six samples after startup:

- Source camera: vertical FOV 50 degrees, aspect approximately 1.333333, near 1, far 300.
- Submitted projection: vertical FOV 50 degrees, aspect approximately 1.777778; clipping planes unchanged.
- Matrix horizontal diagonal 1.206285, vertical diagonal 2.144507; their ratio is 16:9.
- Consumer points inside the exact research proxy module; the process remained alive and closed normally.

This establishes corrected projection mathematics, not visual acceptance of gameplay, menus, cutscenes or HUD. Game FOV is scene-dependent (earlier gameplay capture used 40 degrees); do not replace all cameras with a fixed 50-degree value.

After the user signaled that the game was open, `ui-visible-camera-20261006-102249.json` captured six actual gameplay samples: native FOV 40 degrees, native aspect 1.31, near 1 and far 600. Submitted FOV stayed 40 degrees and aspect became 16:9; matrix diagonals were 1.54545593 and 2.74747729. `ui-visible-render-20261006-102249.log` independently records that same matrix in renderer command 14. This establishes that the corrected camera matrix reaches the engine renderer, beyond being stored in a camera object. The user then answered **“Yes, the world looks correct”** to the gameplay proportion check. World proportions at this tested 1280x720 configuration are visually accepted. UI/video and other display ratios remain separate acceptance items.

## Bounded engine render diagnostic

`render_trace.h` is included only when compiled with `GIZMO_RENDER_TRACE`. After the normal executable/ownership checks it verifies and redirects the engine command-table entries at `0x8fffb4..0x8fffbc`, forwarding commands 13, 14 and 15 unchanged. Their original consumers are `0x69b5b0`, `0x69b600` and `0x69b650`, each thiscall with one pointer argument and `ret 4`. It logs at most 24 distinct matrices for each command. It does not intercept the native D3D device vtable.

Command 13 copies a matrix into renderer + `0x2f0`; command 14 into + `0x2b0`; command 15 into + `0x330`. Gameplay command 14 carries the measured perspective matrix. Command 15 carries dimension-like matrices including `diag(640,480,1,1)`, `diag(64,64,1,1)` and `diag(256,256,1,1)`. These multiple sizes mean that changing all command-15 matrices would affect offscreen/render-target paths as well; it is not yet a proven UI-only correction point. The earlier diagnostic label “render projection” in `render-projection-trace-01.log` was provisional and does not establish command 15 as a perspective projection.

The separate table entry at `0x8fffa4` is command 9, consumer `0x69b150`. It derives a vertically inset viewport from a command-provided object and the selected display descriptor. There are no direct relative calls to this consumer in the inspected image; dispatch at `0x69a3f9` uses the command-table index. Calling this a cinematic-only handler is unproven.

## Animated story-cutscene viewport correction

The user reported that 3D story cutscenes squished while black bars expanded/contracted, returning to normal afterward. A full-backbuffer aspect is insufficient inside a changing viewport.

`viewport_aspect.h` now redirects verified engine command 9 after the original viewport setup. It reads the actual D3D viewport through the existing device interface. For a perspective matrix in renderer + `0x2b0` whose ratio matches the corrected main-camera aspect, and only a narrower-height/full-width viewport rendering to the actual backbuffer, it replaces the horizontal diagonal with `verticalDiagonal / (viewportWidth / viewportHeight)`. It re-submits a local command-14 matrix through the verified engine consumer; vertical FOV, clipping/depth terms and camera-source matrix remain unchanged. Other render targets, unrelated perspectives, identity matrices and full-size viewports pass through. Interface references acquired to compare render target/backbuffer are released immediately.

The correction runs after viewport setup because the render list submits its camera matrix before the viewport command. Correcting the matrix against the previous viewport would use another pass or the prior frame. The existing renderer consumer copies all 16 values synchronously, so the temporary command/matrix are not retained.

`cutscene-viewport-aspect-01.log` (research directory) records the first prototype executing during a real transition: 1280x718 at Y=1 gives aspect 1.782730 and horizontal diagonal 2.46450186 -> 2.45765591; 1280x714 at Y=3 gives 1.792717 and 2.46450186 -> 2.44396424; further samples follow the shrinking viewport. A 64x64 render target is observed without world correction. **The user rejected its visual result: “It still squishes.”** Executed math is not evidence that this prototype fixed the rendered picture.

The revised prototype observes both command 14 and command 9, retaining a copy of the unadjusted recognized world matrix. This is intended to handle a later projection submission after viewport setup and to restore the original matrix when the viewport returns to full height. It also clears the recognized-world state when another projection family is submitted. Later-submission override is a working hypothesis; a bounded command-buffer read was attempted after rejection, but the prior PID was no longer running, so it did not provide evidence. Paired prototype build exists as `d3d9-viewport-aspect-paired.dll`; it has not yet been installed or visually accepted.

## UI consumer evidence

Diagnostic `ui_trace.h` forwards EUIIcon slot + `0xdc` at table cell `0x8a669c`, original consumer `0x63fb90`, after verified prologue and slot checks. The thiscall ABI has context, variant and four-float transform arguments, returning with `ret 12`. It changes no UI geometry.

`ui-icon-context-01.log` establishes actual context vtable `0x8a9dc0`, whose + `0xc8` consumer is `0x6ce990`. Node dimensions initially logged as floats were mislabelled: the tiny values `1.12103877e-44` are raw integer 8 interpreted as float. Do not infer tiny icon dimensions from that diagnostic. The logger now prints raw integer size words.

The concrete image and glyph consumers are traced in [RUNTIME-UI-TRACE.md](RUNTIME-UI-TRACE.md): images use context + `0xc8` -> `0x6ce990` -> command 41/consumer `0x69c760`; glyphs use + `0xc4` -> `0x6ce810` -> command 59/consumer `0x69e900`. Both submit four pretransformed vertices, stride 28, FVF `0x144` (XYZRHW/diffuse/one UV set), two triangles and 16-bit indices.

## Uniform UI prototype and revised cutscene acceptance

`ui_scale.h`, enabled by research INI `ui_scale=1` (default off), redirects only the two verified engine draw instructions: `0x69cc35` bytes `FF 92 50 01 00 00` and `0x69edce` bytes `FF 90 50 01 00 00`. The replacement preserves the native 36-byte stdcall argument layout and forwards to the actual device method. It does not replace a device vtable.

For four-vertex image/glyph quads on the full-size main backbuffer it clones the vertices and maps pixel X/Y to the centered uniform 640x480 fit. At 1280x720 this is a 960x720 UI area with 160-pixel horizontal margins; X factor 0.75, Y factor 1. Half-pixel alignment is retained; depth, reciprocal W, color, UVs and index data are preserved. Original quad memory is unchanged. Offscreen targets and mismatched primitive layouts pass through.

Quads covering the full window preserve their original geometry. This retains full-window coverage for overlays; it is a geometry policy, not proof of a producer/asset classification. The image consumer is shared by EUIIcon and EUIMenu, so panels and menu images also scale when they do not cover the window. Full-screen artwork may still require its own aspect policy. Menu interaction/subtitle/panel acceptance remains necessary.

Combined `d3d9-ui-fit-paired.dll` was built and installed only in the research copy, with `ui_scale=1`, and opened as PID45428. Its log records X factor 0.75, Y factor 1 and 160-pixel X offset for actual image and glyph quads. The paired cutscene trace records corrections at both viewport changes and later projection submissions, confirming the later-submission path exists. The user answered **“Yes, the transition looks correct”** to the opening 3D story-cutscene check. That tested transition is accepted; HUD/text acceptance remains pending. The launcher design is in [LAUNCHER-PLAN.md](LAUNCHER-PLAN.md).

### User UI rejection and 4:3 comparison

The user confirmed the font looked correct but rejected the graphical UI/book result: Map text no longer aligned with the squiggle printed on the book, and graphical elements still looked stretched. Screenshot preserved as `ui-book-widescreen-misaligned.png` in the research directory. Do not call this complete HUD acceptance.

At the user's request, the same research build was restarted at **960x720** (same height, 4:3) as PID70300, preserving the 1280x720 INI in `widescreen-config-before-baseline.ini`. UI fit factors are 1 at this ratio. The user answered **“Yes, both are correct”** for book proportions and Map/underline alignment, and reported the loading screen correct at this ratio. Main-menu screenshot and trace are preserved as `ui-book-4x3-baseline.png` / `.log`. This is baseline acceptance, not a widescreen loading-screen fix.

The book camera has since been identified through owner-specific calls at `0x5dcdc7` and `0x5dd1fa`, using the actual camera interface vtable `0x8a6e48`, consumer `0x64a3b0`. `ui_book_scale.h` fits that projection to the same centered logical area as text: at 1280x720, its native aspect 1.31 becomes 1.746667 while its 35-degree vertical FOV stays unchanged. The user accepted the book and text in the new widescreen run, but the selection underline remains misplaced and graphical HUD elements still appear stretched. The underline is therefore a separate drawing-path lead, not proven artwork baked into the book.

The startup still image and prerecorded videos were also rejected as stretched in that run. The movie installer had rejected a wrong draw-call address before changing movie code. Live bytes establish the correct final call at `0x69e72e` (`FF 91 50 01 00 00`); the corrected helper builds successfully, but has not yet been installed or visually accepted. Fullscreen-image cropping has no execution evidence yet. These paths are separate from the accepted real-time story-cutscene transition.

## Research configuration

In the disposable game's `gizmo86-d3d9.ini`:

```ini
windowed=1
width=1280
height=720
engine_display=1
camera_aspect=1
fov_scale=1.0
log=1
```

`camera_aspect` defaults off. `fov_scale` defaults to 1, accepting finite values from 0.5 to 2. Larger values widen the view. It scales the tangent of half the engine's vertical FOV: `newFov = 2 * atan(scale * tan(gameFov / 2))`. This preserves dynamic game camera changes rather than imposing a constant angle. At the default the original float passes through unchanged. Restart is required; this is currently a research INI setting, not an app slider. Separate runtime evidence for the optional multiplier follows.

Runtime capture `camera-fov-scale-120.json` and `.log` (same research directory) measured the optional `1.2` multiplier: source FOV remained 50 degrees; submitted FOV became 58.460068 degrees. Matrix diagonals became 1.005238 and 1.787089, retaining 16:9. Six samples were captured and the game closed normally. The INI was restored to the default afterward. This verifies the callback calculation, not a visual gameplay result.

The prototype derives camera aspect from the full backbuffer. Cinematic inset viewports need separate verification; UI and video transforms are not fixed by this callback.

## Remaining boundaries

- UI: retain a uniformly scaled, centered 640x480 logical layout. The display owner's logical dimensions are unchanged; a proven UI-only transform is still needed.
- Video: preserve source proportions and crop to fill the viewport; identify the video by name so framing can be adjusted per clip. Do not alter source SMO assets.
- Release: validate gameplay and cinematic transitions visually, then integrate verified controls into the app. Do not equate a DLL build or matrix readback with this acceptance.

## Research references

Community source inventory: [RESEARCH-LINKS.md](RESEARCH-LINKS.md). DaveUltra camera/header findings: [PTLE-COMMUNITY-CAMERA-REFERENCE.md](PTLE-COMMUNITY-CAMERA-REFERENCE.md). Additional verified PC and console research: [ADDITIONAL-RESEARCH-LINKS.md](ADDITIONAL-RESEARCH-LINKS.md). Console addresses are not PC patch addresses.

### Corrected movie hook execution

The corrected diagnostic helper was installed only in the disposable game and launched as PID50756. The log confirms movie command/draw installation and actual crop execution for 001b.smo, encoded 640x480 at aspect 1.333333, centered anchors 0.5/0.5. Evidence: video-crop-executing-01.log in the research directory. This proves execution, not visual acceptance; the startup still-image path remains unverified.


### Whole-frame media fit accepted (2026-10-06)

The user accepted the corrected movie proportions but requested the whole original frame, replacing the earlier crop-to-fill requirement. Added independent image_fit/video_fit research settings; when enabled, fit takes precedence over crop. BridgeFitQuad centers the original full UV range by reducing quad width or height. Research INI now sets both fit options to 1 and crop options to 0. After a normal restart as PID55016, the user answered 'Yes, complete and correct' for intro videos with clean side borders. Evidence: video-fit-visual-accepted-01.log. Startup still-image execution remains unproven, and menu underline/HUD graphic fixes remain open.


### Next bounded UI capture

Diagnostic helper d3d9-ui-graphics-trace.dll built without warnings and installed only in the research copy, launched as PID58280. The log confirms guarded MenuIconItem/ShaderIcon render scopes, synchronous three-argument matrix enqueue tracing, and HudMain/LifeMeter render scopes. Thread-local owner tracking uses GNU __thread for the LLVM-MinGW target. These diagnostics change no geometry. Main-menu/gameplay/pause capture is awaiting the user. See RUNTIME-HUD-TRACE.md and RUNTIME-STARTUP-IMAGE-TRACE.md for static evidence and unresolved owner attribution.


### Pause-menu capture obtained

The user entered gameplay and pause. Saved ui-graphics-pause-capture-01.log. Guarded HudMain and LifeMeter render scopes executed, with actual LifeMeter 3D model matrix enqueues. No MenuIconItem or ShaderIcon entries appeared in this run, so these DD classes are not established book-underline producers. HudMain owner 04D90EB0 selects its camera pointer from +C4 (04D90FC0) through method +4 before rendering its LifeMeter and Inventory children. Live owner dumps and ui-owner-pause-live-01.json preserve this state; LifeMeter itself has no inline camera at +C4. The earlier HudButt constructor camera cannot be applied blindly to LifeMeter. Camera-interface attribution and the book selector remain under investigation; no new geometry correction has been applied.


### HUD camera correction candidate

Focused PID22596 readback confirms HudMain camera 04DFF0E0, vtable 8A6E48, projection setter 64A3B0 and submitter 64A890. Native projection at +170 has diagonals 1.689949/2.414213, aspect 1.428571, with full normalized camera rectangle 0,0,1,1. HudMain constructor 5D2C60 exclusively initializes this camera at call 5D2DD2. ui_hud_scale.h replaces the verified five bytes at 5D2DD0 (8B 10 FF 52 24), with ECX already the camera, to fit the original perspective using the same fx/fy as book/text. The original setter retains FOV, near/far and native camera ABI; at 16:9 aspect becomes 1.904762 rather than imposing world aspect. Child offscreen cameras are separate. Built without warnings, installed only in the research copy, and normally reopened as PID59268; visual HUD acceptance pending.

The new EUIInventoryMenu Render hook also had zero entries. The previous association of book producers 5DCD70/5DD180 with that class is unproven: cell 8A0E58 lies beyond its established Render table. Those book callsites and actual camera ABI remain verified and visually accepted, but class labels must be corrected before using them to identify the underline. ui-book-owner-pause-capture-02.log retains the full focused capture.


### HUD visual acceptance

The user answered 'Yes, HUD graphics look correct' after entering gameplay in PID59268. The log confirms the owned HUD camera setter executed with FOV45 unchanged and native aspect1.428571 changed to1.904762 for centered uniform16:9 fit. Saved hud-fit-visual-accepted-01.log and d3d9-hud-fit-accepted.dll in the research directory. HUD proportions are accepted for this run. Menu underline and startup still-image fixes remain open. This is still a research DLL, not a new desktop-app release.

