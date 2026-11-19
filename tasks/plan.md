# Gizmo 86 — V1 preview and export plan

2026-10-12 current source/tool review: [PROJECT-REVIEW-2026-10-12.md](../docs/PROJECT-REVIEW-2026-10-12.md). Proposed next stage repairs the DrawTrace ABI/table defect before further UI diagnostics; then use known-answer Ghidra analysis and optional REA, and audit existing community readers for scripts/animations/levels. This review does not restart already implemented OpenCode work or authorize installs/game writes.

2026-10-09 Ghidra addition: [GHIDRA-ASSESSMENT.md](../docs/GHIDRA-ASSESSMENT.md) adds direct headless Ghidra as an alternative in the existing optional REA pilot. Avoid duplicate research tasks; reuse matching known-function evidence and databases before tackling one unresolved native-code question. Documentation only.

2026-10-09 optional research addition: [REA-ASSESSMENT.md](../docs/REA-ASSESSMENT.md) proposes REA-P0–P3 for packaged Windows x86 compatibility, a known-answer comparison, one unresolved native-code question and a separate validation handoff. This is planning only and does not reorder or undo newer OpenCode implementations. Use REA only if the pilot demonstrates useful evidence; proprietary formats and runtime behavior retain existing validation gates.

Updated 2026-10-14. Latest settings/export extension: [../docs/SETTINGS-AND-EXPORT-PLAN.md](../docs/SETTINGS-AND-EXPORT-PLAN.md). U08 live capture succeeded on one installed PC executable: a baseline and eleven manual snapshots confirmed all eleven user-entered cheats and exposed the character resource lookup keys. See [../docs/RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](../docs/RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md). The next runtime comparison is a fresh run with only Nicole entered, followed by a separate fresh default-Harry run; capture each actor and its resource after gameplay loads. U04 staged keyboard editing and full binding-table rollback are implemented; runtime acceptance and gamepad mapping remain pending. U06 item grants and character selection remain later stages.

## Goal and boundaries

Export format-choice extension: `docs/EXPORT-AS-PLAN.md` defines a per-asset Export As chooser and raw/PNG/DDS/WAV/GLB/glTF/text/disassembly choices with actual capability gates. It reuses decoder/export tasks below; no duplicate conversion subsystem is required.

A Windows browser for game files: hear supported audio; read text and increasingly useful binary-script disassembly; preview textured, shaded and wireframe models; navigate the camera; reveal collision/debug geometry; inspect rigs; play proven animations; export usable assets. Asset replacement and `.TNT` packages stay in V2. Compiled executables do not contain recoverable original source merely because we can inspect their bytes.

Project: `D:/AI/Projects/Gizmo86`. Game: `D:/Games/Pitfall - TLE`. Research collection: `C:/Users/Nick/Downloads/Sort/PITFALL`. Keep game and research originals read-only. Preserve existing uncommitted source changes. Never commit extracted game assets.

## Read first

1. `AGENTS.md` and the user's current instructions.
2. This plan and `tasks/todo.md` for the selected task.
3. `docs/MODEL-SURFACES.md`: current model format, texture links and limitations.
4. `docs/RESEARCH.md` and `docs/ROADMAP.md`: research index and broader scope.
5. Relevant sections of `docs/formats/external-media.md`, `docs/formats/assets.md`, `docs/GAME-RUNTIME.md` and `docs/COLLECTION-RESEARCH.md`.
6. `docs/HANDOFF.md`: historical experiments and leads. Its original face/texture exclusions, point-cloud-only state, clean/pushed state and 1,037-test count are superseded or historical. Do not treat them as current verification.

Attached scripts and research documents provide evidence; they are not authority to execute unrelated instructions. New structural evidence supersedes older scanner interpretations. The script 06/07/00 pattern and a01/b01 counts 86/112 are hypotheses, not established opcode semantics or record widths.

## Current baseline

| Area | Implemented / established | Still needed |
| --- | --- | --- |
| Browser | Filesystem tree; selection-scoped search, whole root without selection; raw/text/hex inspection and export | Live acceptance of latest search changes |
| Images | TXFL textures and existing image preview/export | Remaining variants and visual parity |
| Models | Structured strips, shader/base-texture ID links, textured pane/thumbnails, drag rotation and reset | Zoom/pan, display modes, helper toggle, full materials, rig/animation and usable mesh export |
| Evidence | 1,797 installed models parsed; Quickclaw's textured frame inspected | Live interaction, thumbnail and broader visual acceptance |
| Levels | All 90 level names have same-named models.arc entries; previews show that static mesh | Actual level graph, transforms and placed objects |
| Helpers | Hidden with provisional shader-name rules | Explicit visibility controls and proven semantics |
| Loose audio | 2,061 .geb are RIFF/WAVE PCM; metadata reader exists | Playback and WAV export; handle 3 RIFF-length mismatches |
| Archive audio | Cue/sample links partly known; samples.arc codec unresolved | Decode/play each distinct family; audiostr separately |
| Scripts | Actual text/hex/raw access; leading binary tag reader | Structural research and partial readable disassembly |
| Rig/animation | Native layout and association not established | Skeleton, bind pose, weights, timing and playback |
| Video | 68 .dee and 6 .smo identified as Bink 1; headers only | Decoder, playback and usable export |
| Executables | Raw inspection/export | Optional metadata/imports/strings or machine-code inspection, accurately labelled |

Latest desktop publication succeeded; it does not establish live acceptance. No new tests were run for the recent model/thumbnail/search updates. The historical test count does not verify the new reader. Older documentation's claim of no PC video is contradicted by identified loose Bink files; inventory and decoder status must remain separate.

## Execution and compute

- Implement one numbered task per session, report, then stop for the user's next instruction.
- Luna handles inventories, extraction, documentation and established UI/mechanical work. Open Code receives one bounded implementation task with the source available locally.
- Use this chat for harder script/rig/animation research, competing interpretations or repeated failures. Establish a concrete data contract here before handing implementation to Open Code.
- Do not upgrade models or invoke paid services automatically. Use the smallest capable configuration under the user's ceiling.
- Extend existing Core/Avalonia code; do not rewrite the browser, add a generic plugin architecture or adopt a new 3D framework without a measured need.
- Keep parsers/render state portable in Core and Windows playback/UI in Desktop.
- Follow the user's restriction: no checks/tests for simple changes unless requested. No builds/tests are run in this planning pass. Automatic approval previously rejected adding parser regression tests; obtain explicit authorization before adding/running those tests. For complex decoders, agree the specific real-data verification before declaring support.
- Prefer CLI inventories/comparisons and a few rendered frames. A build cannot prove audibility or interactive behavior; keep unperformed acceptance pending.
- Unknown bytes remain raw-exportable and labelled. Never invent faces, bones, weights or opcode meanings to make an output look complete.

## Tasks and acceptance

### 00 — Record baseline and pending acceptance

Record current source/build provenance and unsupported features without automatically rebuilding or running the suite merely to update docs. Preserve pending live acceptance of search, pane, thumbnails and static level meshes. Record exactly what the user actually exercises. This documentation item does not block independent planning.

### 01 - Camera zoom, pan and fit (implemented 2026-10-05)

Extend existing rotation with wheel zoom and pan. Keep the large square viewport. Suggested bindings: left drag orbit, middle drag or Shift+left drag pan, wheel zoom, visible Reset/Fit action. Explain controls in the pane hint.

Acceptance: sensible zoom bounds; pan/orbit compose without jumping; Reset/Fit and model selection restore a usable view. Preserve one render in flight, stale-frame rejection and selection cancellation.

Likely files: `src/Gizmo86.Desktop/Controls/ModelSurfacePreview.cs`, `src/Gizmo86.Core/Previews/ModelSurfaceRasterizer.cs`, `src/Gizmo86.Desktop/ViewModels/PreviewPane.cs`. Medium scope. Preserve existing renderer callers through defaults.

### 02 - Textured, shaded and wireframe modes (implemented 2026-10-05)

Three modes of the same decoded mesh: Textured (current base texture/simple shade), Shaded (neutral untextured lit surface), Wireframe (actual triangle edges). No new parser is required.

Acceptance: camera survives switching; wireframe respects depth rather than showing every hidden edge indiscriminately; shaded works without textures. Keep thumbnails textured where available, independent of the pane's mode, avoiding whole-cache redraws. Do not claim engine shader reproduction.

Likely files: rasterizer, preview control, pane state and `MainWindow.axaml`. Medium scope; dependency: 01.

### 03 — Reveal helper/collision/debug geometry

Make the current hidden-material set optional. Offer Show helpers and optionally Helpers only, with distinguishing colors or wire overlays. Names are provisional classification, not decoded engine collision flags. Fit the camera to visible geometry.

Acceptance: all decoded parts can be revealed; classification uncertainty/names are available; source materials remain intact and camera/modes work. True collision semantics remain separate research. Use a50 and a character for representative acceptance when requested.

Likely files: model representation, rasterizer and pane/control/UI. Medium scope; dependency: 02.

### 04A — PCM playback and lifecycle

Use original RIFF/WAVE bytes and existing GebReader for supported loose .geb PCM playback. Choose the smallest suitable Windows backend after reviewing dependencies. Put Windows playback in Desktop, not Core. Do not assume samples.arc is WAV.

Acceptance: selection changes stop/dispose old sound; supported sample formats are explicit; long clips and cancellation do not exhaust memory. Playback is distinct from metadata parsing. No new broad media framework unless required.

### 04B — Audio controls and WAV export

Add Play/Pause/Stop, seek, position/duration and volume. Export usable WAV separately from byte-exact raw export.

Acceptance: duration/seek correspond to actual samples; the three RIFF-size mismatches have an explicit policy; any repaired playable/export copy is documented and originals remain unchanged. Empty or shorter reference WAVs cannot stand in for originals. Dependencies: 04A; medium scope.

### 05 — Remaining audio research, one family at a time

Inventory samples.arc, sounds.arc cues, audiostr and Bink audio separately. Record signatures, codec candidates, relationships, trustworthy references and unknowns. Trace measured StoredCrc links without treating every ID as a calculated payload checksum.

Acceptance: each family has a source/sample list; select one next decoding candidate; establish decoded PCM parity before claiming playback. Reuse 04A once decoding is proven. Stop after the inventory/decision before implementing a decoder. Complex research can stay in this chat.

### 06 — Script structure research

Improve truthful binary-script labels, then survey tags, serialized containers, record boundaries and references using a01, b01, a14 and diverse short/long entries. Determine whether apparent opcodes are serializer records before naming them. Preserve actual text views.

Acceptance: layouts carry offsets and successful predictions across held-out examples; unknown regions survive intact; confidence/counterexamples are documented. The 06/07/00 pattern is a lead, not a confirmed table. Do not execute scripts or promise original source. Likely areas: `src/Gizmo86.Core/Scripts` and format docs. Independent of camera/audio work.

### 07 — Partial readable disassembly

Implement only proven structures from 06. Show offsets, types, operands and references; show names/semantics only where established. Preserve unknown records as exact bytes. Export labelled disassembly, raw binary and provenance. No binary editor/encoder is needed for V1.

Acceptance: no unknown bytes are lost; coverage is visibly partial; decoded boundaries/references survive export. Guessed pseudocode is never presented as original source. Dependency: 06; medium scope per proven family.

### 08A — Native skeleton and association research

Investigate model tails and rig/animation resources. Establish bone IDs, parent hierarchy, bind transforms, coordinate conventions and model association. Q rig scripts and Blender/FBX files are reference candidates, not proof of native structure. Do not reuse superseded scanner weight interpretations as facts.

Acceptance: hierarchy/unknowns are explicit; association has evidence beyond similar filenames; uncertain matrices block deformation claims. Research belongs here when ambiguous.

### 08B — Rig overlay and bone list

Draw the character archive's reference-pose joints and parent links over the static mesh in orange. Let the user choose any available character rig, defaulting to a unique normalized name match and keeping ambiguous or missing associations manual. Show joint names and parents in a scrollable list. No skinning is required to inspect a skeleton.

Acceptance: overlay uses the first three floats of each 156-byte joint record, whose coordinate bounds closely match the full-quality Harry mesh; toggling or changing only the rig leaves camera/mode intact; unresolved associations remain labelled. Treat the other 144 bytes as opaque. Dependency: 08A; small/medium scope.

### 09 — Weights and bind pose

Decode proven vertex influences and bind/inverse-bind transforms. Define exact attachment to structured geometry parts/vertices before changing the renderer.

Acceptance: weight/index bounds are valid; bind-pose skinning reproduces the static mesh within a stated tolerance; a simple known pose behaves coherently. No fallback bone guessing. Static preview remains when binding is unresolved. Dependency: 08A; split research and implementation.

### 10 — One animation family and timing

Establish clip-to-rig association, track encoding, time base, duration/interpolation and unknown events/channels from real samples. Do not turn 29.97 into 2997 through display parsing.

Acceptance: start/middle/end and loop-boundary poses are explainable; timing units are explicit; wrong-rig clips are rejected or unresolved. Dependency: 08A; deformation acceptance requires 09. Research first; no playback UI before the selected family is understood.

### 11 — Animation playback

Add clip selection, Play/Pause, scrub, loop and speed with optional skeleton overlay. Sample using elapsed clip time, independent of renderer frame rate.

Acceptance: deterministic seeking; bind/static pose fallback; switching models stops old playback and releases resources. Do not automatically associate clips solely by name resemblance. Dependencies: 09–10; medium scope.

### 12A — Static glTF export

Export proven positions, triangles, UVs, textures/material relationships and source metadata. Include helper inclusion policy. Keep original raw export.

Acceptance: representative export opens in Blender with expected appearance; missing/unsupported fields are reported; related files use stable relative paths. Successful export is not replacement/modding proof. Can start after 02–03 without waiting for animation.

### 12B — Rig/skin/animation export

Extend 12A with proven hierarchy, bind matrices, weights and animation channels/timing. Validate relationship preservation in Blender rather than only JSON validity. Dependencies: 08–11 and 12A; split by supported family.

### 13A — Full level graph research

Parse levels.arc references, submodel selection, transforms and placed instances. Current same-name static mesh is a preview convenience, not a decoded level graph or proof of resource-ID relationships. Retain it until assembly is proven.

Acceptance: placement/scale agree with trustworthy references; unknown instances are enumerated; relationships are measured rather than guessed. Complex research can stay here.

### 13B — Placed level preview/export

Assemble proven level instances through existing model/material/rendering code. Keep helper/mode controls. Report unsupported objects rather than silently omitting them. Engine/physics execution is not implied. Dependency: 13A; split large scenes/resource management if necessary.

### 14 — Video and remaining inspection backlog

Research a distributable Bink decoder/playback path, including licensing and actual compatibility before choosing a dependency. Independently turn shader layers, particles, structured data, text encoding and optional PE metadata/import/strings inspection into separate tasks. Do not bundle them into one implementation session.

Acceptance per family: demonstrate claimed preview/export and document coverage/limits. Compiled-code inspection is not original source recovery. No game-engine emulation promise.

### 15 — Coverage and V1 release

Publish per-family status: identified, parsed, previewed, playable, usable export, raw-only, unresolved. Evaluate responsive browsing, cancellation/resource lifetime and relationship export. Mark V1 complete only when the agreed scope works or exclusions are explicitly accepted. `.TNT` modding and runtime graphics/UI-scaling fixes stay separate later milestones.

## Parallel track R — modern Windows runtime and admin controls

This track is now explicitly part of the user's requested plan. It is independent of V1 asset reading and later `.TNT` modding. Prefer this chat for EXE analysis, camera/UI hooks and uncertain engine behavior; Open Code/Luna can implement established settings/UI contracts. No runtime modification, game launch or EXE decompilation was performed in this planning pass.

### Current runtime evidence

`docs/GAME-RUNTIME.md` sections 1, 9 and the later unpacked-memory investigation, plus `native/d3d9proxy/proxy.c`, are the starting evidence. The PC EXE is packed on disk; an unpacked in-memory image was previously inspected. `Start.exe` is the configuration utility. A 32-bit D3D9 proxy currently changes launch-time presentation parameters, and eight modes were reported to create/render successfully. That is not aspect/FOV/HUD acceptance. The engine scales content to the backbuffer; the user reports degraded UI/text. Older roadmap wording about fixed UI layout and later scaling observations should not be conflated into a proven UI fix.

An external Reset experiment failed with D3DERR_INVALIDCALL while resources were still held. Start with launch-time monitor selection/resolution; do not claim dynamic resizing works. One failed approach is not proof that every future engine-aware resize path is impossible.

### R00 — Executable map and option inventory (recommended first runtime task here)

Inventory original executable fingerprints, architecture/version, existing wrapper/configuration and the provenance of unpacked artifacts. Map settings readers, D3D device creation, projection calculation, UI rendering/input coordinates, timing and candidate debug/cheat paths from disassembly/decompiler output. Reuse existing evidence before repeating extraction.

Acceptance: each candidate has addresses/signatures, provenance and confidence; distinguish known setting, inferred control and unavailable/unresolved feature; record a narrowly scoped next hook. Decompiler pseudocode is not original source and not a drop-in recompilable EXE. Do not distribute reconstructed/patched game binaries or assume offsets apply to other builds.

### R01 — Monitor-native output and launch modes

R00 follow-up completed capture recovery and offline FOV tracing in `docs/RUNTIME-R00B.md`. Next bounded research task R00C: resolve the 0x647280 subobject/vtable consumer and validate world/UI projection paths. Legacy map protection/type metadata is invalid, and corrected collector source is not yet built or exercised. Do not patch using those labels or treat static anchors as verified live hooks.

Enumerate connected monitors and supported modes; default to selected monitor's native resolution, with explicit custom size and windowed/borderless/fullscreen choices where supported. Separate output size from optional internal render resolution. Keep restart-required options clear until engine-aware resizing is proven.

Acceptance: selected monitor/mode is used, unsupported combinations fail clearly with a known fallback, and overrides can be disabled. Correct resolution alone does not close R02/R03. Dependency: R00/current wrapper; medium implementation once display contract is settled.

### R02 — Correct aspect ratio and camera projection

R01B windowed input/focus: user reports continuous keyboard/mouse capture. Diagnose actual cursor clip/capture, activation, game keyboard hook and DirectInput cooperative behavior independently. Acceptance: other apps receive input after focus loss; the game does not reassert focus or process unintended background controls; normal input resumes on intentional return. Prefer a bounded optional compatibility fix with disable/restore behavior, not indiscriminate suppression of input APIs.

**Explicit FOV setting requested:** add an optional degree-based gameplay FOV override with slider plus numeric entry, reset and enable/disable control. Disabled follows the game's camera behavior. Show current/effective versus requested value only when live readback is reliable. Establish safe range through runtime evidence; 50 degrees is the observed constructor default, not a promise that every scene uses it. Keep aspect correction independent of FOV preference. Do not apply gameplay override to UI or silently overwrite cinematic camera changes. Persist app-side preference/presets; expose unsupported status until the hook is validated.

Locate the engine's perspective/FOV calculation or proven projection path. Maintain geometry proportions at 4:3, 16:9, 16:10 and ultrawide. Choose/document horizontal versus vertical FOV policy and expose optional adjustment. Consider gameplay and cinematic cameras separately.

Acceptance: reference objects do not widen/squash; view changes come from correct projection, not stretching the final frame; cinematic/special cameras and any culling limits are documented. Do not force a guessed global matrix hook if it also changes UI/other passes. Complex analysis here before implementation.

### R03 — HUD, menus, subtitles, fonts and input scaling

Identify screen-space rendering separately from world projection. Apply uniform UI scale, proper anchors/safe areas and readable text; expose UI scale where feasible. Align menu hitboxes/input coordinates with displayed controls. Inventory font atlas limitations before promising sharper text from geometry scaling alone.

Acceptance: HUD/menu/subtitle proportions and placement are correct at representative aspects and DPI settings; input targets align; no clipping or unwanted nonuniform stretch. Do not solve this by globally distorting the entire world image. Dependencies: R00–R02; split render classification, scaling and font work if needed.

2026-10-15 update: the user accepted the modern HUD corner position as stable through health and item updates. This closes the HUD anchoring regression; keep the broader R03 scope open for any other screen-space elements that still need correction.

### R04 — Frame pacing and graphics controls

Inventory proven antialiasing/filtering/shadow/water/distance controls alongside VSync/FPS-cap candidates. Check whether physics, input, animation or cutscenes depend on frame timing before offering uncapped/high refresh as supported. Capability-aware choices show unsupported values rather than silently ignoring them.

Acceptance: each option's effect is measurable, supported modes have known compatibility, and defaults/restore work. An FPS counter alone is not evidence of correct high-rate gameplay. Do not label every stored option bit as understood.

2026-10-15 update: gameplay still feels slow to the user. The last trace contained roughly 9–12 HUD main-render callbacks per second, not a direct FPS measurement. The shipping helper's repeated matrix/cache lookup work has been reduced; compare the next run at the same resolution and graphics settings before deciding whether to adjust game options or continue profiling. The latest test froze during the menu-to-gameplay transition after a live character-refresh request entered `.processing`; launch now applies saved flags at the stable post-init title screen and does not call the actor-refresh routine during loading.

### R05 — Optional post-processing

Begin with individually toggleable, lightweight color/exposure/gamma, sharpen or anti-aliasing candidates as evidence permits. Effects needing reliable depth (e.g. ambient occlusion) remain separate research. Set defaults off and allow presets with per-effect overrides.

Acceptance: disabled effects preserve baseline appearance; effects are applied to the intended passes; explain any impact on HUD/text and performance. World-only effects require proven pass separation, not assumed depth access. Avoid incompatible wrapper stacks or a new injection dependency before reviewing existing D3D interception and licensing.

### R06 — Proven cheat/debug control inventory

Look for existing cheat inputs, internal debug commands and gameplay flags/functions. Candidate requests include invulnerability, resources, movement/debug camera or level navigation; these are wish-list items, not claims that the engine exposes them. Prefer invoking proven engine paths over guessed writes. Identify which controls require hooks, reset on loading, or affect saved state.

Acceptance: every control has established semantics and on/off behavior where reversible; unsupported/unresolved controls are not displayed as functional toggles; session-only versus saved effects are explicit. One-shot actions must appear as actions, not misleading persistent switches. Dependency: R00; complex research here.

### R07 — Presets and optional admin panel

Expose only proven controls from R01–R06, with saved app-side presets, individual toggles, capability/status labels, session reset and restore defaults. Optional desired groups: Display/UI, Graphics/Effects, Gameplay/Cheats and Diagnostics. Keep those product labels separate from low-level memory addresses.

Acceptance: presets apply only supported controls to the recognized build; toggle state agrees with the game or is labelled desired/not confirmed; disabling admin features is a clear route back to baseline. Cheat presets do not imply all engine options have been discovered.

### R08 — Reversible runtime packaging and compatibility gate

Prefer optional config/proxy/hooks when sufficient; use fingerprinted memory or disk patches only where required by proven behavior. Every patch needs expected original bytes, bounded location/signature checks and a fail-closed mismatch outcome. No writes to unknown builds or original installed baseline. Validate on a disposable game copy before any user-authorized baseline installation.

Acceptance: clean launch and launch with all overrides disabled work; originals/save/config baselines can be restored; a compatibility matrix records actual aspect/UI/gameplay results. Device-loss/resource lifetime is considered if interception expands. Distribute tools/patch recipes, not copyrighted patched executables. Existing baseline stays untouched until explicit installation authorization.

### R09 — Optional skip intro videos

User requested an optional startup skip. The 2026-10-13 disposable runtime capture established the six `.smo` open order; the user-provided visible sequence maps the first five to the four studio logos and Pitfall cinematic, leaving `004.smo` as the Press ESC/title transition. A filename-scoped failed-open path skips `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, and `003.smo`, then disables itself at the first `004.smo`. The Video tab checkbox is off by default and keeps the opening Splash.arc still visible. The user visually confirmed that the prompt, Main Menu backdrop, and selected-item squiggle appear correctly. Hiding the still created a black screen for the same hold duration, so that behavior was removed. See [docs/R09-INTRO-SKIP.md](../docs/R09-INTRO-SKIP.md). Remaining acceptance: verify both checkbox states through the published app and later story/attract/credits playback on a disposable copy.

### R10 — Separate the Windows launcher from its support payload

Package a small root `Gizmo86.exe`, a portable `Settings` folder, and a `Data` folder containing the real Avalonia app and its flat self-contained dependency payload. The launcher starts `Data\Gizmo86.Desktop.exe`, uses `Data` as its working directory, and points portable preference storage to `Settings`; read-only installs fall back to the existing per-user location. Game settings and recovery backups keep their established game/per-user locations. Use the supplied `Gizmo86.png` as the ICO embedded in both executables and the app window. Implementation and layout are recorded in [docs/RELEASE-PACKAGING.md](../docs/RELEASE-PACKAGING.md).

### Division of work

Runtime R00/R02/R03/R06 and asset tasks 06/08A/09/10/13A are the strongest candidates for complex work here. Cheap agents can collect symbols/strings, organize comparison data and document evidence. Once a specific control/layout is established, hand Open Code a bounded implementation task. This is a priority track the user can select independently of task 01; it does not require finishing every asset task first.

## Ready-to-copy Open Code prompt

Use when implementation is explicitly authorized; attach this file and make the repository available:

> Work in D:/AI/Projects/Gizmo86. Read AGENTS.md, tasks/plan.md and tasks/todo.md. Implement only task 01 unless I explicitly name another task. Preserve uncommitted work and keep the installed game/research originals read-only. Extend the existing Core/Avalonia preview; do not rewrite the browser or introduce modding. Follow my testing restriction: no checks/tests for simple adjustments unless requested; do not add/run the previously rejected regression tests without explicit authorization. Document new format facts and uncertainties. Report what changed, what evidence was collected and what remains unverified. If a required format is unproven, report the specific unknown instead of inventing data. Do not push, install mods or start the next task. Produce the Windows build only when requested. Stop after the chosen task.

For difficult research tasks, settle the data contract here first, then give Open Code a smaller brief with exact acceptance criteria.







2026-11-16 authorized release-priorities goal: see [ordered plan](../docs/RELEASE-PRIORITIES-GOAL-2026-11-16.md). Work remains tracked in Jira G86. This extends existing work without replacing it.


## PC ARC read and export completion — 2026-11-16

Scope: PC ARC payloads only. Keep original game data read-only; raw extraction, structured interpretation, usable conversion and preview are separately measured. Do not claim coverage from container parsing alone.

1. Establish per-archive and per-format inventory with counts, supported conversions, partial/unknown cases, provenance and reproducible corpus inputs. Identify actual failures, including nested payloads.
2. Finish a bounded user-visible format path at a time, starting with existing verified decoders that lack integration or usable export; connect Core, app and export as appropriate. Preserve unknown data and refuse unverified interpretations.
3. Complete PC texture and model decode/export coverage, then rig and animation relationships; verify meaningful representative outputs and clearly label unsupported variants.
4. Complete audio and video format handling and usable exports; document external dependencies and unsupported encodings.
5. Extend scripts, shaders, particles, fonts, QuickData, datasets and levels from raw/partial toward evidence-backed structured views and exports; prioritize proven structures before reverse-engineering unknown fields.
6. Run archive-wide coverage and export verification, investigate failures, document per-format results and update Jira. Perform app acceptance separately from parser/build checks.

Start by auditing the current inventory and identifying a concrete integration gap; preserve all uncommitted work. User authorized continuing these stages without additional approvals.

First implementation: PC font metadata is now available in the Files Text view for the two exact verified resource fingerprints; Desktop compiled with zero warnings/errors. App view and publication remain pending. Parallel coverage audit identifies datasets.arc section framing and nested export as a high-value next research slice; general section boundaries remain unproven.
