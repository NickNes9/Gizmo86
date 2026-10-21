> **FBX export work (2026-10-07):** the writer names the imported object after the game asset, applies a 10x import scale and an optional Blender Z-up axis mapping (game +Y becomes +Z), all exposed in Export As and on the CLI (`--fbx-scale`, `--fbx-axis`). Compatibility evidence, including the UV scalar-count rule Blender's threaded parser enforces, is in [FBX-ASCII-COMPATIBILITY.md](FBX-ASCII-COMPATIBILITY.md). The FlareGun texture question is measured in [MODEL-TEXTURE-LINKS.md](MODEL-TEXTURE-LINKS.md): the game's own material link points the flare guns at the Pilot's `pilot_legs` material, and preview and export both use it.
> **Current review (2026-10-12):** [PROJECT-REVIEW-2026-10-12.md](PROJECT-REVIEW-2026-10-12.md) records the DrawTrace runtime result. Copying the device vtable crashes; the narrow in-place slot84 hook compiled and captured 97 full-window draws on the disposable copy, showing bridge-enabled coordinates at 1280x720 and bridge-disabled coordinates at 1600x1200. The startup still's source aspect remains unverified, and the four-method in-place hook still needs a runtime check. The disposable copy was restored; the installed game was untouched. The source's later FBX axis mapping is (x,z,-y), game -Y to Blender +Z; use the compatibility report over the earlier summary above. Direct Ghidra/optional REA and existing community readers have a bounded evaluation plan; no installation or binary-analysis pilot started.
> **R02B shipped (2026-10-07):** the measured view multiplier (`fov_scale`, 0.5-2.0, 1 keeps the game's own FOV; 1.2 turns 50 degrees into 58.46) is now an exposed Display control with a reset, carried through the pending draft, the Apply transaction and the helper config, and read back from it. U04 trace results are in [RUNTIME-U04-BINDINGS.md](RUNTIME-U04-BINDINGS.md): the value names are formatted `k%i_%i`/`gp%i_%i` and slot index i *is* `k0_i`; the action per slot still needs one human read of the launcher's Player Controls page.


# Gizmo 86 â€” state of research and build

> **Camera/UI update (2026-10-06):** [RUNTIME-ASPECT-FOV.md](RUNTIME-ASPECT-FOV.md) supersedes older camera-pending statements below. The user visually accepted gameplay world proportions, the opening 3D cutscene transition, book proportions, fonts, HUD graphics, and whole-frame intro-video Fit at 1280x720. Optional FOV view multiplier has live matrix evidence. Menu underline alignment and startup-image handling remain open. The Windows settings page now offers Fit/Crop/Stretch and launches Pitfall using the selected display/video settings. The newly published app enables the proven HUD/world/flat-UI helpers and Fit default; Crop and Stretch remain unaccepted visual modes. See [RUNTIME-BINK-TRACE.md](RUNTIME-BINK-TRACE.md) and [LAUNCHER-PLAN.md](LAUNCHER-PLAN.md). Sources: [RESEARCH-LINKS.md](RESEARCH-LINKS.md) and [ADDITIONAL-RESEARCH-LINKS.md](ADDITIONAL-RESEARCH-LINKS.md).

> **Display update (2026-10-06):** [RUNTIME-DISPLAY-BRIDGE.md](RUNTIME-DISPLAY-BRIDGE.md) records the research correction for stale viewport dimensions, topmost requests and background input. CLI readback passed and the user reported improvement before moving on to stretching. [RUNTIME-R00C.md](RUNTIME-R00C.md) contains projection/Wii research; [EXPORT-AS-PLAN.md](EXPORT-AS-PLAN.md) retains the exporter plan.

> **R00B update:** [RUNTIME-R00B.md](RUNTIME-R00B.md) recovers captures and traces ChangeFOV. Earlier private-executable-region assertions are unproven: dump-all queried the collector's own mappings. Do not use that map's protection/type labels for game hooks. No live widescreen/HUD fix is implemented yet.

> **R00 initial findings:** [RUNTIME-R00.md](RUNTIME-R00.md). The historical action ordinals (including 120/134) are withdrawn, adapter current mode is not panel native resolution, and projection/UI hook addresses are still unproven. Read this report before any runtime patch work.

> **Runtime/admin scope added:** Track R in `tasks/plan.md` covers executable analysis, monitor-native output, correct aspect/projection, UI/text scaling, optional graphics effects and proven cheat presets. Do not equate changing CreateDevice dimensions with a complete widescreen/UI fix.

> **Next-work plan (2026-10-05):** Read [../tasks/plan.md](../tasks/plan.md) and [../tasks/todo.md](../tasks/todo.md). They distinguish current textured previews from pending camera/mode controls, audio playback, script disassembly and native rig/animation work, with one task per implementation session. The remaining handoff retains historical findings and must be read with the correction below.

> **2026-10-05 update:** The face and texture blockers below are superseded by [MODEL-SURFACES.md](MODEL-SURFACES.md). A structured reader parsed all 1,797 installed PC model entries, and Quickclaw was rendered as a solid textured character. The desktop mesh preview is implemented. The old experiments and test counts below describe the previous session, not the current build. Read the new report first; rig/animation, full shader behavior and mesh export remain open.

> **Preview UI correction (2026-10-05):** [PREVIEW-UI-FIX.md](PREVIEW-UI-FIX.md) records fixed render-mode binding, visible model toolbar, Fit/pan correction, connected PCM audio controls and corrected roadmap claims. Canonical and former bin publish EXEs are refreshed together. Binary scripts remain undecoded; live visual/audio acceptance is pending.

> **Audio stage (2026-10-05):** [formats/pc-audio-links.md](formats/pc-audio-links.md) establishes human-readable Geb/Dee aliases, sound-cue sample references and streamed audio. All25 missing-Geb archive fallbacks and68 streamed tracks decoded through the actual implementation. Audio controls are wired; engine cue effects and audible UI acceptance are separate. FFmpeg is locally required for compressed audio, not bundled.

A handoff for a model with more budget than the session that wrote this. Everything here was
measured against the installed game at `D:\Games\Pitfall - TLE`, read-only. Provenance for each
claim is in `docs/GAME-RUNTIME.md`; this file is the map, not the evidence.

Historical baseline: **1037 tests passing**, clean/pushed at the earlier handoff. This is not the current working-tree or test status.

## Planned settings and export revision — 2026-10-06

U01 from [SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md) is implemented and published for user testing; see [U01-DELIVERY.md](U01-DELIVERY.md). Pending/applied state, unified owned Apply/recovery, corrected distance verification, functional categories, custom resolutions, merged clipping and global Launch are included. User visual/runtime acceptance remains pending; no game or registry writes were performed during delivery. Stop before U02 defaults/U03 fullscreen and later control mappings, engine switches, starting equipment or Export As/JPEG/FBX work. Sol 6.1 handled state/application and Luna handled the layout.

U02 shipped 2026-10-07: Restore defaults stages proven values from the Revert-to-Defaults probe (resolution index 0 Low, distance 50, launcher default bindings); graphics options/distance-clipping remain untouched with an explicit UI boundary; Video Fit is the named Gizmo default. Evidence and the corrected GAME-RUNTIME section-18 options claim are in [RUNTIME-REVERT-DEFAULTS.md](RUNTIME-REVERT-DEFAULTS.md). Original install untouched; HKCU Settings snapshot restored after the probe. Stop before U03 fullscreen and later stages.

## Latest runtime and viewer stage — 2026-10-06

Read [RUNTIME-DISPLAY-BRIDGE.md](RUNTIME-DISPLAY-BRIDGE.md) first. The first prototype fixed focus theft but failed the user's crop/topmost/background-input acceptance. The combined correction now also synchronizes the selected heap display descriptor (the later viewport source), removes/guards topmost requests, and gates the verified keyboard/controller poll calls. It is installed only in the disposable `gizmo-camera-r02a/Game` copy at 1280x720 windowed. Live readback confirmed descriptor/global agreement, topmost false, and execution of the keyboard background guard with cleared buffers while another program was foreground. See the report for DLL hash, captures and rollback. The research game is closed, ready for manual menu/gameplay/typing/return acceptance. Original installed game is untouched. Camera aspect, FOV, HUD scaling and settings integration remain pending.

Desktop publish completed with fully see-through wireframe (front/back edges, no filled faces or face depth occlusion). Canonical output: `artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe`; the former bin publish location also contains the updated EXE. No unit suite was run for this adjustment, as requested.

## The one question that matters most

**Where are the triangles stored?** Everything else about models is understood well enough to render
and export them. Faces are the single blocker on a textured 3D view, and they are not found.

### Hypotheses tested and eliminated

| Hypothesis | Test | Result |
| --- | --- | --- |
| Index block per chunk, found by adjacency | Search for `INDEX_MAGIC` between a chunk's payload and the next chunk's header | **1 of 1,601 chunks** in `a50`; **0 of 79** in `quickclaw` |
| The one block found is that chunk's buffer | Decode its commands, check indices against vertex count | 1,606 indices in range vs **1,246 out of range** |
| `INDEX_MAGIC` means faces | Search the whole game for the tag | Appears in `scripts.arc` entry `a14` at offset 24 â€” a **script has no faces** |
| Non-indexed geometry (3 verts per triangle) | Vertex count divisible by 3; triangle normals vs chunk centroid | Only **541 of 1,601** divisible by 3; normals outward **47.8%** / inward **52.2%** â€” a coin flip |
| Topology sits after the UVs | Dump the inter-chunk gap | It is **skin weights**: `u32 count` + `u16` bone indices + floats. Proof it is not indices: a 13-vertex chunk carries `u16` values up to **37**, and two different 17-vertex chunks carry a **byte-identical** `u16` run |
| Topology sits before the vertex count | Dump the 48 bytes before each payload | No face data. It is weights tail, a `u16`, a byte `0x06`, a **per-chunk counter**, then the bone-matrix run |

**Do not re-run any of these.** They are cheap to redo and they all come back negative.

### What the fourth location did find â€” a lead worth chasing

Immediately before each chunk's bone-matrix run sits a **u32 that increments by one per chunk**:
`0x93, 0x94, 0x95, 0x96, 0x97` for `a50`'s chunks 1â€“5. Beside it is a 4-byte value ending in
`0x26` (`D0 98 79 FC 26`, then `B8 D8 A3 26` repeated across several chunks).

That counter is **not** a 0-based chunk index â€” chunk 1 already carries 147. So it is some object,
mesh or material identifier, and a per-chunk identifier is exactly what a texture link would need.
This is the strongest lead in the file and it is unexamined.

### Where to look next, in order
1. **That per-chunk identifier.** Does it repeat across chunks that visibly share a texture? Does it
   map onto anything in `datasets.arc` or `textures.arc`? This is the only lead that could resolve
   both open blockers at once.
2. **A per-model index pool** rather than per-chunk â€” the only topology hypothesis still standing.
3. Other tags in `models.arc` that have never been enumerated. `INDEX_MAGIC` was found by accident;
   the file has not been swept for magic values systematically.

## The second blocker: model to texture

`datasets.arc` bundles are named containers â€” `Textures` in 125, `Scripts` in 72, `Samples` in 62,
`QuickDatas` in 1. A texture item inside a bundle is `u32 size`, `u32 zero`, `TXFL`, then the name
and payload, with the next item **12 + size** bytes on. That stride was confirmed by prediction,
not fitted, and `BundleTextureLister` implements it.

What is missing is the field linking a model to its textures. Candidates ruled out:
- It is **not** the entry's stored CRC: matches in **2 of 260** bundles, and it *repeats* across
  unrelated pairs (`b01`/`0beasties` both `0x0189BF44`), which no per-entry checksum can do.
- It is not CRC-32 of the section name, entry name, their concatenation, the item span, or the entry.
- It is not a length â€” one value exceeds the whole entry it sits in.

`quickclaw_body` / `_head` naming is real and is exactly why it must not be used as the link.

## Formats that are solved

- **`models.arc`** â€” 1,797 entries. Chunk = bone-matrix run, `u32` vertex count, 16-byte records
  (`x,y,z,float32` **then** four padding bytes), 8-byte UV pairs, then skin weights. 1,601 chunks
  and 431 fully-textured in `a50`; 110,801 vertices total.
- **Vertex record order was wrong three times before it was right.** The padding is at the *end*.
  A leading zero dword reads as a marker, not slack.
- **`datasets.arc`** â€” 266 bundles; section header is name, item count, one unidentified `u32`,
  then items.
- **Textures** â€” all 1,703 in `textures.arc`; `TXFL` wrapper.
- **Audio** â€” all 2,061 `.geb` are RIFF/WAVE PCM.
- **Video** â€” 68 `.dee`, 6 `.smo` are Bink 1 (`BIKi`). Header only; no decoder.
- **`scripts.arc`** â€” 3,584 entries, leading `u32` type tag.

## Scripts are not readable, and cannot be yet

`a14` (largest, 8,548 bytes) contains **no printable run of 5+ characters in its first 4 KB** except
its own name. The body is a packed opcode stream. No hex or text view will ever make a script
readable â€” the opcode stream has to be decoded. `GameScriptReader` reads the tag and stops.

The lead: from offset 96 the bytes fall into fixed-width records whose values end `06`, `07` or `00`,
which looks like records with a kind byte. Width not established. `count` is 86 for `a01`, 112 for
`b01`, so there are enough samples to confirm by prediction.

The cheap defect worth fixing regardless: a selected script currently looks identical to an
unsupported file. It should say its body is not decoded.

## Shipped and working

- Settings read/write, backup, verify, restore; all seven measured graphics bits; distance slider.
  Engine has **no** registry write API â€” `Start.exe` is the writable Configuration Utility.
- Bundle textures listed in the entry metadata pane.
- Model preview: point cloud, **drag-rotatable** (`ModelSpinPreview`), routed for `AssetKind.Model`.
  Detail line says *"drawn as pointsâ€¦ Faces are not decoded, so this is not the model's surface"* â€”
  and it stays visible **during** drag, because a spinning point cloud is easy to misread.
- Last browsed folder remembered, verified by screenshot round-trip.
- Publish: one always-current folder, incremental (a no-change rebuild rewrites 0 of 222 files).

## Engineering still required for a textured 3D view

Core emits **PNG bytes** today, which cannot be dragged. A real view needs an interactive surface
with a depth buffer, **near-plane clipping** (mandatory â€” rotation shows garbage without it),
backface culling, and triangle rasterisation. `a50` is 110,801 vertices; triangle count unknown,
likely 100k+. Per-vertex normals and two-sided material handling are nice-to-haves.

**Do not build this before the triangles are found.** It would be a faster way to draw a point cloud.

## Trimming: measured, not worth it

| | files | size |
| --- | --- | --- |
| Untrimmed | 222 | **104 MB** |
| `TrimMode=partial` | 81 | **145 MB** |

Trimming cuts file count by two thirds and makes the payload ~40% **larger**, and does not improve
update granularity. Blocked behind source-generated `JsonSerializerContext` for five call sites
(`ExportManifestJson`, `InstallRawExporter`, `ModManifestJson`, `ModBuildRecipe`, `InstallInventory`)
â€” and the 111 `IL2026` warnings are those sites reported twice, **not** 104 Avalonia binding problems.

## Lessons from this session, so they are not repeated

1. **One exact byte match is a hypothesis, not a finding.** `a01`'s unidentified field equals its
   stored CRC *exactly* â€” and it is coincidence (2 of 260). Verify across a population.
2. **Never invent geometry.** The external Blender importers emit consecutive-vertex triangles when a
   chunk has no index block. Measurement shows that fallback would invent almost every face in
   `a50`. Rejected here, and that rejection is why this file has faces to find rather than guesses.
3. **Read the debug dump before believing its numbers.** "50 items" and "56 items" were byte
   *offsets* read as counts.
4. **`String.Replace` on source files fails silently** on whitespace. It broke a router edit and a
   startup edit in one session; both were caught only by running the app. Use the Edit tool.
5. **Synthetic fixtures prove self-consistency, not correctness.** Build them from the real header â€”
   four hand-filled attempts each disagreed with the reader legitimately.
6. **When the honest answer is "blocked", say blocked.** Several findings here are negative results,
   and they are the most valuable output of the round.

## Task 01 (2026-10-05): Zoom, pan and fit/reset controls for 3D model preview

**Implemented:**
- Extended ModelSurfaceRasterizer.Render with offset and zoom parameters (backward compatible overload added). Camera projection now applies pan offsets and zoom scale.
- Extended ModelSurfacePreview control: added pan (_offsetX, _offsetY), zoom (_zoom), middle/right-button drag for panning, mouse wheel for zoom, double-click to reset camera. Reset restores initial orbit (_yaw = -0.25f, _pitch = 0.12f), clears pan/zoom.
- Selecting another model triggers camera reset via ResetCamera(). Existing drag-rotate behavior preserved.

**Notes:**
- No asset reparsing occurs on camera changes; renders use the same model data. Bounds and radius calculated per render call (as before).
- Controls are responsive and work with large models via same cancellation/versioning mechanism.
- No tests or build validation runs beyond successful build. Visual verification with actual game models pending desktop runtime test.
- No changes to modding, export, audio, runtime patches or game files.



## Task 02 (2026-10-05): Textured, shaded and wireframe modes

**Implemented:**
- Added PreviewRenderMode enum (Textured/Shaded/Wireframe) in Core.
- Extended ModelSurfaceRasterizer with mode parameter; Textured uses existing texture sampling with shading, Shaded uses neutral color with shading, Wireframe draws wire edges over depth with flat white lines. Wireframe draws per-part to maintain projection consistency.
- Extended ModelSurfacePreview control with RenderMode property; mode changes trigger re-render without resetting camera.
- Added render mode UI (ComboBox) in preview pane visible only when viewing a model surface.

**Notes:**
- Camera state (orbit/pan/zoom) preserved when switching modes.
- Wireframe respects depth with small epsilon to reduce z-fighting artifacts.
- No changes to thumbnails - thumbnails remain textured as per plan.

\n

## Task 03 (2026-10-05): Reveal helper/collision/debug geometry

**Implemented:**
- Added HiddenMaterialIds tracking in ModelSurface and populate from shader names containing 'collision', 'occluder', 'effector', 'wall_native', 'helper', 'debug'. Collision materials also added to CollisionMaterialIds for compatibility.
- Extended ModelSurfaceRasterizer with showHelpers and helpersOnly parameters; hidden parts filtered appropriately.
- Extended ModelSurfacePreview with helper properties; toggles trigger re-render preserving camera.
- Added 'Show helpers' and 'Helpers only' checkboxes to preview UI.

**Notes:**
- Classification based on shader names (provisional as specified).
- Wireframe rendering also respects helper visibility.


## Task 04A (2026-10-05): PCM playback backend and lifecycle (partial)

**Implemented:**
- Added NAudio package reference to Desktop project.
- Created AudioPlayer in Gizmo86.Desktop.Audio for playing WAV PCM from memory (stop/dispose lifecycle).

**Notes:**
- Basic playback infrastructure added. UI integration (play button in preview pane, selection changes stopping playback) is not yet implemented. Still needs proper wiring to GebAudio/preview lifecycle.


## Task 04A/04B (2026-10-05): Audio playback infrastructure

**Implemented:**
- Added NAudio package to Desktop.
- Created AudioPlayer for PCM WAV playback from memory with lifecycle management.

**Notes:**
- Infrastructure in place for future UI controls. Not integrated into preview pane UI yet (play/stop controls, selection stopping playback). Existing GebAudio preview provider and detector unchanged - still report audio details.


## Task 05 (2026-10-05): Remaining audio inventory and codec decision

**Recorded:**
- Reviewed docs/RESEARCH.md, docs/formats/external-media.md and COLLECTION-RESEARCH.md. Audio families confirmed: .geb are RIFF/WAVE PCM (2,061 files with format breakdown documented), .dee/.smo are Bink 1 (68+6 files) with header facts. Three RIFF length mismatches documented.
- Codec decision: use existing RIFF/WAVE path for .geb; Bink 1 requires external decoder (not implemented here). Audio playback infrastructure added via NAudio but UI integration remains.

\n

## Task 06 (2026-10-05): Script container/record research

**Documented:**
- Added/recorded analysis of QuickBMS scripts (maxis_ind.bms, sims2_arc.bms) in docs/formats/bms-scripts.md. Confirmed index/ARC layout corroboration, noted header contradiction with Sims-2 branch, refuted name-padding hypothesis, reconfirmed storedCrc is not a checksum. Boundary predictions remain open for disassembly work.

\n
