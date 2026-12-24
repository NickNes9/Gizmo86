# In-game debug rendering — 2026-11-17

## Implemented candidate: polygon wireframe

The Graphics settings page has an opt-in `Wireframe rendering (debug)` checkbox. It is off by default. Gizmo stores the setting in `gizmo86-d3d9.ini`; the 32-bit D3D9 helper hooks `IDirect3DDevice9::SetRenderState` and forces `D3DRS_FILLMODE` to `D3DFILL_WIREFRAME` while enabled. The hook validates the D3D9 vtable size and slot before patching the shared vtable. The setting applies at the next game launch.

This displays outlines of geometry the game actually draws. It includes interface geometry and is not a collision overlay. It cannot show culled or hidden objects, and wireframe triangles do not prove collision behavior.

## Implemented candidate: game effector volumes

The Graphics settings page now has an opt-in `Show game trigger volumes (debug)` control. It writes `effector_debug_draw` to the helper config and is off by default. The helper sets the game's built-in effector debug flag only when the executable fingerprint and two code signatures match the measured European PC executable. On any mismatch it logs the refusal and leaves game memory untouched.

This feature uses the game's own effectors renderer, described in the preserved CheatLab source as transition/cutscene triggers. It is not an all-object collision overlay, and it does not establish that every volume is a collision shape. The flag was matched against a preserved in-memory game image whose recorded executable SHA-256 matches Gizmo's configured disposable PC copy; a live gameplay run still needs to confirm the visible result.

## Asset-viewer geometry bounds

The Files model viewer now has an opt-in `Part bounds` overlay. It draws red wireframe AABBs around the visible mesh parts, using the current posed vertices so the boxes follow the previewed animation. `Show helpers` and `Helpers only` still control which parts are included. These boxes describe the decoded asset mesh; they are not the game's runtime collision volumes and are not enabled in gameplay. The 2026-11-17 standard Windows publish includes the feature. Focused Core regressions verify that the overlay is opt-in, draws red edges, and obeys helper visibility; live UI acceptance remains pending.

The preview's fit calculation and per-part boxes now use triangle-referenced vertices, so unused outliers in a vertex buffer do not shrink the model or inflate its box. Parts with no triangle list retain an all-position fallback. The focused preview regression set passes 4/4, including an unused-vertex outlier case.

## Next visual debug features

### Collision bounds

The asset viewer's per-part boxes are only a mesh preview. They do not draw in-game collision volumes. DaveUltra's Ghidra database still has a different embedded executable hash, but a targeted comparison against the preserved matching PC runtime image found **24 functions / 1,903 instructions that match byte-for-byte at the same addresses**, including the bound-tree builder/query path and `EInstance_SetBounds`. The recovered layout places the bound-tree array at `ERLevel+0x38`, its count at `+0x3C`, each tree root at record offset `+0x04`, internal-node AABBs at `EBoundTreeNode+0x08`, and candidate per-instance AABBs at `EInstance+0x3C`. Gizmo's read-only Developer Tools entity snapshot now reports plausible per-instance AABBs for later inspection.

### Collision-purpose mesh references — 2026-11-29

The fingerprinted PC asset census contains 18 named collision-purpose models with geometry, and exact model CRC references for 17 of them were found in the installed `levels.arc`. A structural walk now places those references inside `EIGamePlatform` groups across seven levels, outside the corresponding JBSP blocks; some IDs recur at `0x72`-byte intervals. Platform record boundaries, transforms, and the link to active Havok shapes remain unknown. Do not draw these meshes in game or call them active colliders until those are independently validated. Full inventory and offsets: [PC collision-mesh level references](research/PC-COLLISION-MESH-LEVEL-REFERENCES-2026-11-29.md).

The PC script-function catalog also contains a zero-argument `AnimPlatDrawCollision` entry (`src/Gizmo86.Core/Scripts/ScriptTables.json`). An exact-name search of the extracted PC script corpus found no call sites. Two adjacent debug candidates were checked against the same corpus: `AnimPlatformBoundBoxDraw(int)` and `DrawDebugSphere()` also have no script call sites. The bound-box name suggests a narrower animated-platform helper, while the sphere helper is not itself a mesh renderer; neither signature establishes the native body, object context, or whether either routine can be safely invoked outside its authored caller. The census covers 3,584 PC script entries and 31,651 call sites (fingerprints recorded in `artifacts/research/archive/2026-11-28/root-experiments/gizmo-function-census/all-calls.manifest.json`). These catalog symbols therefore do not establish a general collision-mesh renderer and are not safe to expose as one without native-body and context evidence.

An opt-in in-game candidate renderer is now included in `pc-instance-aabb-overlay-20261117-r4`. It reads the matching PC build's active entity index through a background observer every 500 ms, caps traversal at 4,096 entities and drawing at 192 instances, validates that the player, world, level CRC, lifecycle, and entity-index header remain consistent, and clears the snapshot when validation fails. It uses captured D3D9 camera transforms and draws depth-tested red wireframe AABBs; it does not write game state. The Graphics setting is off by default.

This is explicitly a **candidate instance-bounds view**, not a verified collision viewer. The tree is a broadphase structure, and the instance AABBs are not proven to be exact collision shapes; world-space alignment needs a live check. The overlay may be empty or misaligned until that test confirms the transform and field interpretation. It does not decode Havok shapes. The active UI keeps this AABB overlay disabled; the requested collision-geometry wireframe must draw the actual physics shapes, not these boxes. See [the exact function crosswalk and limits](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md#exact-spatial-function-crosswalk--2026-11-17) and [overlay implementation notes](research/PC-INSTANCE-AABB-OVERLAY-2026-11-17.md).

Trigger-volume drawing uses Pitfall's own effector-debug flag. Gizmo applies that flag when the live checkbox changes; it does not rewrite it every rendered frame. If a level transition clears the game's flag, toggle the option off and on to reapply it.

### Depth complexity

Depth-complexity visualization means coloring each pixel by how many fragments overdraw it. D3D9 occlusion queries are not an overdraw counter: they return the number of samples that pass Z testing between `D3DISSUE_BEGIN` and `D3DISSUE_END`, so they report visible samples rather than fragments hidden by earlier depth. Microsoft's example also flushes and waits for the result, which is unsuitable as a synchronous per-frame heatmap path ([query behavior](https://learn.microsoft.com/en-us/windows/win32/direct3d9/queries), [asynchronous notification](https://learn.microsoft.com/en-us/windows/win32/direct3d9/asynchronous-notification)).

A real heatmap needs a second pass over the game's geometry with depth testing changed and a controlled per-pixel output, while preserving the geometry's alpha coverage and draw resources. This game mixes D3D9 fixed-function and programmable shader state; a state-only proxy hook or one global pixel-shader replacement is not enough to preserve both paths. State blocks can capture/restore many device states, but do not by themselves make replaying the engine's draw stream safe ([fixed-function and shader state](https://learn.microsoft.com/en-us/windows/win32/direct3d9/setting-render-states-with-fixed-function-and-programmable-shader-pipeline), [state blocks](https://learn.microsoft.com/en-us/windows/win32/direct3d9/saving-all-device-states-with-a-stateblock)). No depth-complexity option is exposed yet. Next useful step is a bounded, opt-in capture that classifies the game's draw paths and shader usage without replaying draws; only then should a heatmap prototype be attempted.

### Free camera

The Graphics settings page now has an opt-in **Enable free camera experiment** setting, off by default. On the exact fingerprinted PC executable, the helper validates both adjacent camera call instructions and the matrix routine prologue before redirecting those calls to a wrapper. The wrapper keeps the game's own matrix builder and original camera inputs when free camera is inactive. While active, it starts from the live eye/target/up vectors and supplies a movable eye/target pair. It does not write camera-manager fields, FOV, or clip planes.

Mouse look recenters within the active game client and is separate from camera translation. If the window, cursor sample, or recenter operation is invalid, the helper restores the cursor's visibility count and clears the capture latch so the next valid frame can retry. This protects the desktop cursor from remaining hidden after focus loss or a failed Win32 cursor call; it does not change the accepted camera controls. Source review only; no build or runtime check was performed for this recovery path.

In gameplay, **Ctrl+F10** toggles the mode. **I/K** move forward/back, **J/L** strafe, **O/U** move vertically, **Q/E** turn, **R/F** tilt, and **Shift** moves faster. Normal game inputs are not suppressed, so custom bindings that overlap these keys can still trigger. The helper logs each toggle. This is a first test candidate, not accepted in live gameplay; check entry/exit, orientation, movement rate, player-input overlap, and level transitions before relying on it.

This implementation was derived independently from the preserved static evidence; no CheatLab code was copied. The evidence is from a saved matching in-memory image, not a current live process. Any executable, call-site, or matrix-routine mismatch leaves the game unchanged. DaveUltra's Ghidra database's embedded executable remains a different build. See [`SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md`](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md) and Jira `G86-20` for evidence and limitations.

### Built-in trigger-volume debug draw

The preserved CheatLab source's `Effector Debug Draw` route is now guarded and exposed in Gizmo. The matching preserved memory image confirms the call-site signature at VA `0x449B9A`, the matrix helper prologue at VA `0x634AA0`, and the boolean at VA `0x920F3C` for the configured PC executable. These facts validate this specific flag route; they do not validate DaveUltra's Ghidra database as a whole or the other fixed-address features in CheatLab. The database's embedded executable still differs. See [the Ghidra assessment](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md#executable-identity-check--2026-11-17).

2026-11-19 follow-up: the new Gizmo UI disables the instance-AABB option while exact collision geometry is unresolved. The prior runtime renderer remains a candidate-bounds overlay and must not be presented as a collider view. Trigger-volume requests are sent only when the checkbox changes; if level initialization clears the game flag, toggle the option off and on to reapply it. This event-driven behavior still needs a live visual check.

## Current package and acceptance

- Latest isolated test package: `artifacts/candidate-builds/pc-arc-jbsp-raw-sample-font-pairs-20261117-r6`
- Desktop launcher: `Desktop/Gizmo86.exe`; CLI: `CLI/Gizmo86.Cli.exe`
- Candidate checklists: `JBSP-TEST.html` covers Files/font/JBSP partition preview, OBJ export, raw first-array samples, and tentative font-key halves. `FREE-CAMERA-TEST.html` covers runtime debug/free-camera, entity-bound readout, and AABB alignment.
- The new JBSP sample exposes up to 16 records of the first 12-byte-stride array, with three raw 32-bit words and offsets. Their semantics are unknown; this is an inspection/export aid, not decoded geometry or collision data.
- Font metadata now identifies the pair's current and next character codes from the runtime key packing, and the system-font adjustment's effect on horizontal pen advance is confirmed. Printable ASCII keys (32-126) are labeled; extended byte encoding, raster-to-font extraction, and complete metrics remain unresolved.
- Full Core suite passed (1,202 passed, 12 skipped, 0 failed); the Release solution built with 0 warnings and 0 errors. Desktop and CLI published self-contained x64; launcher was checked x64 and the game display shim i386. The package contains 428 hashed files, with no manifest mismatches.
- Live gameplay acceptance has not been performed. Wireframe, trigger-volume, free-camera, and AABB behavior still need user acceptance. The JBSP preview remains asset-side spatial-partition geometry, not an in-game collision overlay.
- Older candidates and the latest standard publish remain preserved. No source merge was available; no commit or push was made.

### Free camera signature and level lifetime - 2026-11-17

The free camera candidate would reject the preserved European PC image even though both calls matched. Its matrix signature expected an 8-bit stack adjustment. At VA `0x6EE563`, the real routine uses the 32-bit immediate encoding for `sub esp, 0xA4`. The corrected 15-byte prefix matches the entire verified prologue through the saved self pointer; both five-byte call instructions independently resolve to `0x6EE560`. These checks use the preserved image with SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`. The local disposable executable also matches the helper's on-disk fingerprint, `0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7`. The stock installation has a different file hash; use the disposable installation for this validation.

Free camera now activates only with a ready player and a valid world/level identity. It restores the follow view when that world or level changes, and latches the toggle chord even when the game is unfocused. The installer also skips repeated installation after a device is recreated. The updated i386 helper compiled in a separate output folder with the required D3D9 exports. This fixes a static installation blocker. In-game toggle, movement, level exit, and trigger/bounds/wireframe appearance remain to be checked. The earlier program-review r1 candidate does not include this camera correction.

### Live debug acceptance and instance bounds repair - 2026-11-18

On live-debug-20261118-r1, the tester confirmed wireframe, trigger volumes, and free camera; instance boxes did not appear. The stock install log recorded the bounds switch applying and snapshots of 192 entries in levels 4A3E4058 and 0AF1CCFF. The missing output was downstream of collection. The prior path required D3D fixed-function view/projection transforms, but the stock renderer submits its own matrices. Preserved render traces and disassembly identify opcode 13 writing view at renderer+0x2F0 and opcode 14 writing projection at +0x2B0.

The instance-bounds-20261118-r2 candidate captures the paired engine matrices and viewport from the existing verified perspective/backbuffer path. It renders red lines with explicit color-stage state and without depth occlusion, then restores device state and viewport. There is no SetTransform hook for this overlay anymore. The first six draws per activation log the line count and HRESULT. Requires the normal world camera/viewport hook. Build and native packaging passed; visible boxes and alignment still need an in-game check. Do not repeat the three accepted debug checks.
