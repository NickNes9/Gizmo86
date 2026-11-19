# Gizmo 86 roadmap

## Current user-selected focus — Pitfall runtime modernization (2026-11-14)

Pause further Gizmo UI redesign. Focus on Pitfall stability, frame pacing, modern Windows behavior, and evidence-led threading research. The accepted 60 FPS HUD fast path is the baseline. A separate runtime r2 package is prepared with a VSync pacing adjustment and optional D3D9On12 experiment; it remains unaccepted until the matched gameplay comparison passes. See [Runtime modernization plan](RUNTIME-MODERN-SYSTEMS-PLAN-2026-11-14.md), [runtime performance findings](RUNTIME-PERFORMANCE-RESEARCH.md), and [threading research](RUNTIME-THREADING-RESEARCH.md). Do not enable experimental D3D threading or high-cap/VSync-off modes by default.

## Current user-selected stage — finish established runtime functions (2026-10-20)

The active work now includes the playable character roster, health/canteen display refresh, remaining cheats and controls, the reopened view-dependent FPS investigation, static research for shader effects and co-op feasibility, and the next safe steps for formats, randomizer, and gameplay statistics. On 2026-10-20 the user also selected a bounded, read-only player-shadow resource trace; replacement remains gated on identifying the live model and render path. See [Finish-first runtime feature queue](FINISH-FIRST-RUNTIME-FUNCTIONS.md) and [Player shadow resource and runtime trace](RUNTIME-SHADOW-TRACE.md).

StClair's Harry-animation retarget with the same-frame pelvis-anchor rebase is the accepted baseline. The user reports it is much better, with a tiny remaining jump and slight ground penetration. Preserve its current movement, roll, crouch, and ledge behavior while closing the roster.

Already accepted and preserved: widescreen HUD corner placement; the HUD hook performance correction (the user reported normal gameplay FPS again); read-only opt-in Memory Watch; the manually confirmed eleven keyboard cheat codes; and the optional FPS overlay (approved by the user on 2026-10-21). The later 15 / 54 / 15 camera-angle readings reopen the separate scene-performance investigation; they do not invalidate the cached-transform HUD correction or FPS-counter acceptance. Current static review points to a saturated game thread with spare 3D GPU headroom, but does not identify the scene bottleneck. See [the performance findings](RUNTIME-PERFORMANCE-RESEARCH.md).

### User-selected early investigation — selected-character player shadow

Static archive links are documented, and an isolated diagnostic candidate now records bounded model-draw samples on the next launch. No replacement has been made; identify the live shadow resource and projection path before a disposable-game prototype.

> Older stage notes below retain prior project work and evidence. Where their “current” or “next” labels conflict, the finish-first queue above is authoritative.

### Randomizer profiles and pickup placement — source milestone, 2026-11-06

The CLI and Desktop now share a seeded preview builder. Game → Randomizer offers Vanilla/Modded, Grant Items/No Items, fixed or generated seeds, a candidate-order list, and JSON-manifest export. The canonical profile fingerprints and scopes its deterministic order stream; these are planning profiles only, so mode rules, item behavior, and game state remain unapplied and all candidate transitions remain unverified. See [reproducible seed profiles](RANDOMIZER-SEEDS.md).

The new [pickup placement research](RANDOMIZER-PICKUP-PLACEMENT.md) distinguishes a community CheatLab example that dynamically spawns an idol near Harry from item-randomizer code that changes the reward/model of existing pickups. A generic supported-build item-spawn path remains unverified. The source and desktop candidate were later published on 2026-11-06; no game run or runtime acceptance was performed for this milestone.

## Settings entry point and unchanged launch — implemented 2026-10-13

Game Settings is now the initial workspace page. The global Launch Pitfall button
is enabled for a clean vanilla PC install when the loaded settings draft has not
changed; it still refuses pending edits. If the owned display helper is already
installed, launch continues to require a matching applied draft and validated
helper ownership. See the U01 follow-up in
[SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md).

## Current admin research — U07 cheat catalog and runtime verification

All eleven PC keyboard codes have now been entered successfully by the user, with a whole-process snapshot after each code. The confirmed state bytes, corrected snapshot names and build-specific addresses are in [U07-CHEAT-CATALOG.md](U07-CHEAT-CATALOG.md) and [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md). Earlier automated replays remain inconclusive and do not override the manual capture.

The three character selections now trace to specific resource lookup keys and a shared actor resource-loading path. The next comparison is a fresh run with only Nicole entered, followed by a separate fresh default-Harry run, capturing each gameplay actor after level load. Do not infer that arbitrary character assets can be substituted safely from the built-in choices alone. U04 keyboard editing, DirectInput device selection, staged axis/POV/button auto-detect, and a read-only full controller layout monitor are implemented. The connected controller enumerated as 16 buttons, five axes, and one POV hat. The screenshot and saved `gp0_*` values resolve the axis/button codes; physical-direction updates and Pitfall action response still need acceptance.
## Current release packaging — R10 — implemented 2026-10-13

The Windows Desktop package now has a user-facing `Gizmo86.exe`, portable `Settings` folder and flat `Data` payload. The supplied Pitfall image is used for the launcher and app icons. See [RELEASE-PACKAGING.md](RELEASE-PACKAGING.md) and tasks/plan.md R10.

## Previous user-selected stage — R09 skip intro (2026-10-13)

The user's latest priority is the optional startup intro skip. The next scoped stage is to correlate .smo movie opens, ownership, first-frame/close events, and visible startup states; distinguish startup logos and attract content from title/menu initialization, credits, scripted 3D scenes, and later story cinematics. Do not add a global Bink bypass or a nonfunctional toggle. Implement a control only after a startup-only path and normal completion behavior are proven. The DrawTrace repair and REA/Ghidra pilot remain later research recommendations and do not preempt this user-selected stage. See tasks/plan.md R09 and docs/RUNTIME-R02A.md.

## Current research recommendation — 2026-10-12

Read [PROJECT-REVIEW-2026-10-12.md](PROJECT-REVIEW-2026-10-12.md) before another startup/UI capture: DrawTrace uses the wrong device slot and truncates the vtable. Repair that diagnostic first in a separate authorized stage, then perform a known-answer direct-Ghidra/optional-REA pilot. Audit existing Helco readers before new script/animation/level implementations; PC autosplitter inventory candidates inform later U06 research without authorizing item writes. Existing OpenCode stages and pending acceptance remain intact.

## Optional executable-research tooling — 2026-10-09

[GHIDRA-ASSESSMENT.md](GHIDRA-ASSESSMENT.md) adds direct Ghidra/headless analysis as an alternative within the same REA-P0–P3 pilot. Confirm existing tooling and matching databases first; Ghidra supports the PC x86/PE target independently of REA's package bridge. No new installation or implementation is authorized by this review.

[REA-ASSESSMENT.md](REA-ASSESSMENT.md) adds a proposed REA/Ghidra evaluation: REA-P0 packaged Windows x86 readiness, REA-P1 known-answer comparison, REA-P2 one unresolved producer/dispatch question, REA-P3 validation handoff. It may accelerate existing script, rig/animation, level and runtime research without replacing their proof gates. No adoption or implementation now; current OpenCode stage history below remains intact. Separate approval starts each pilot stage; V2 modding boundaries remain unchanged.

## Current execution plan — 2026-10-07

The next requested settings/export work is defined in [SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md). Organize settings by function; one resolution selector with custom entry; merge graphics/distance clipping; introduce pending/applied state, one Apply settings action and real Restore defaults; move Launch Pitfall to the global top right. Editable input, proven engine switches and later starting equipment/quick-item profiles have separate research gates. Remove PNG/DDS toolbar flags when Export As is functional; JPEG and FBX with embedded or companion textures are explicitly requested.

U01 is implemented and the Windows EXE is published for user testing; see [U01-DELIVERY.md](U01-DELIVERY.md). U02 Restore defaults is implemented 2026-10-07: proven defaults come from the Revert-to-Defaults probe ([RUNTIME-REVERT-DEFAULTS.md](RUNTIME-REVERT-DEFAULTS.md)): resolution index 0 (Low 640x480), distance 50, launcher default bindings; options has no proven default and is excluded from Restore scope; Video Fit is a named Gizmo default. E01 export chooser is implemented 2026-10-07: the toolbar Include PNG/Include DDS checkboxes are gone, a per-export Export As dialog offers Original bytes (`ExportOptions.WriteRaw`, defaulted on), PNG and compatible DDS, refuses empty selections, and adapts its scope label to selected/archive/catalog export. E02 adds JPEG (SkiaSharp, quality + alpha-flatten choice) and E03 adds a static ASCII FBX 7.4 writer with sidecar PNG textures, validated by an Assimp import of a real quickclaw export (79 meshes, UVs, normals, materials). Binary FBX/texture embedding and DDS mips remain unproven and are not advertised. U03 borderless fullscreen is implemented 2026-10-07 on the research copy: the proxy accepts `fullscreen=borderless`, forces windowed=1, strips window chrome to cover the monitor, and resolves 0/0 backbuffer to the monitor's current mode; the app carries PresentationMode through draft/Apply/config. Runtime acceptance of proportions, focus, HUD, video and desktop return remains pending on the disposable copy.

## Historical execution notes — 2026-10-05

R00B recovery completed: [RUNTIME-R00B.md](RUNTIME-R00B.md). Offline captures were preserved and a ChangeFOV handler/setter/update chain traced. Historical region/protection claims are invalid because the collector queried its own process; its source is corrected but unbuilt. Next runtime task R00C resolves the projection-update consumer and obtains bounded world/UI evidence before patches.

R00 started: [RUNTIME-R00.md](RUNTIME-R00.md) provides the initial executable/control map. Fingerprints and static wrapper review are complete; same-session capture/function tracing are pending. Action IDs 120/134 in the historical investigation were withdrawn and must not become cheat/skip toggles. Resolution zero currently means adapter current mode, not physical monitor native mode.

The user's added runtime/admin goal is planned in track R of `tasks/plan.md`: executable analysis, monitor-native resolution, correct projection/aspect, HUD/text/input scaling, frame pacing, optional effects and proven cheat/debug presets. R00 (executable/control map) is the recommended first runtime research task here; routine implementation can then go to Open Code. Current wrapper resolution success does not establish correct aspect or UI. No runtime implementation/install is authorized by this planning update; original baseline remains untouched.

[../tasks/plan.md](../tasks/plan.md) is the upload-ready V1 preview/export plan; [../tasks/todo.md](../tasks/todo.md) tracks its small tasks. It covers camera controls, textured/shaded/wireframe modes, optional helper geometry, PCM playback, script disassembly, rigs/weights/animation and relationship export. Recommended next implementation: task 01 (zoom/pan/fit). Difficult format research can stay in this chat before smaller implementation jobs go to Open Code. This update is planning only; stages 3–6 remain incomplete and modding remains V2.

Updated 2026-09-30: Windows first; V1 reads, previews and exports the entire PC game. Modding is V2 or later.

## Working rules

- Work on one stage, verify it, provide a before/after report, then stop. Start the next stage only after the user approves it.
- Windows x64 is the current tested release target. macOS/Linux and Windows ARM64 verification are deferred. Keep the portable core independent of the desktop UI.
- The installed game stays read-only. Asset replacement requires a disposable copy, validation, a visible in-game result, and rollback.
- `.TNT` is an app-managed package; the game does not currently load it directly.
- Unknown assets remain discoverable and raw-exportable within supported containers. Preview/export support is not proof of replacement support.
- Do not distribute original game assets or patched game executables.

## V1 Stage 1 — Reliable Windows foundation

Scope: fix audit findings 3/4/5, expose existing export features, clean and verify affected code, produce a runnable EXE. Package loader hardening is deferred by the user.

- [x] Safe export to a new/empty destination; reject existing content and source-directory overlap.
- [x] Stage output in a sibling temporary folder; publish only after success; clean up on cancellation/failure.
- [x] Desktop search by name/format within the selected archive, shared by details and thumbnails.
- [x] Desktop selected/archive/catalog export, optional PNG/DDS, progress and cancellation.
- [x] Metadata, complete-payload SHA-256, bounded hex, and read-only UTF-8 text inspection.
- [x] Explicit unsupported-preview and incomplete-catalog coverage messages.
- [x] Windows publishing with an explicit runtime target; single-file, self-contained desktop and CLI.
- [x] Focused regression tests and cleanup of affected compiler/analyzer warnings.
- [x] Reconcile documentation and preserve earlier format requirements as historical reference.
- [x] Before/after report recorded in [STAGE1-REPORT.md](STAGE1-REPORT.md); CLI-first checks documented in [TESTING.md](TESTING.md).
- [ ] Final interactive search/texture-preview acceptance. **Partly closed 2026-10-02**: texture-preview acceptance and the *game* folder picker are verified, and the search box was fixed to filter the whole install (67 matches across 8 archives for `quickclaw`, with nothing open). Still open: the **export destination** picker is a different dialog that has never been confirmed end to end. See [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md).

Gate: clean build; full suite passes; packaged Windows EXE opens and reads the installed data; search/inspection/texture preview visibly work; export and preservation checks pass without modifying the game. Stop here after the gate.

Coverage: 16 ARC containers, 16,322 entries, four standalone image files. The 2,137 additional data files identified by earlier inventory are outside catalog export. Text is shown only where bytes decode as UTF-8 without binary controls. Hex display is capped at 4 KiB; hashes cover the full payload.

## V1 Stage 2 — Complete inventory and raw access — completed 2026-09-30

- [x] Read-only collection inventory and targeted Q/tool inspection documented in [COLLECTION-RESEARCH.md](COLLECTION-RESEARCH.md).
- [x] Reconcile installed PC files with collection references; establish signatures, identity and duplicate provenance.
- [x] Catalog every file in the PC install, including external `.geb`/`.dee`/`.smo` and nested containers.
- [x] Add complete raw export, global search and honest per-family coverage/unknown status.
- [x] Make the desktop browser filesystem-first: one ordinary folder/file tree, with ARC contents opened in place and loose files inspected in the same pane.

Gate passed: 2,164 physical files and 16,322 ARC entries accounted for; 18,486 raw payloads verified. Nested ARC fixtures pass; opaque proprietary bundles remain intact and unresolved. See [STAGE2-REPORT.md](STAGE2-REPORT.md). The unified browser's raw/text/hex inspection and the **All install files** window were visually accepted on 2026-10-02 — the inventory window settles at `18,486/18,486 items • 2,164 physical files`, matching this stage's figures: [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md). Decoded media previews remain in Stage 3. Stopped here.

## V1 Stage 3 — Images, audio and video — in progress 2026-10-02

Extend decoded image support; identify and decode actual PC sound/stream/movie families. Reuse converted PNG/WAV/movie references and evaluate bundled vgmstream on disposable sample copies. Add playback and standard exports for proven formats, bounded loading and cancellation. Preserve raw fallback for unknown formats. Inspect licenses before distributing external tools.

**Audio started, and found the easy case first.** The `.geb` extension is not a format: all 2,061
installed `.geb` files were opened and every one begins `RIFF....WAVE`, so no codec was needed —
only a chunk walker. `Gizmo86.Core/Audio/GebReader.cs` reports the `fmt ` facts and the sample-data
size, and `GebAudioPreviewProvider` tells the preview pane a clip's duration, channels, rate and
layout without decoding samples. `PreviewProviderRouter` picks a provider per request, because the
browser otherwise holds one provider for its lifetime and audio would be readable only when
nothing else was selected. [formats/external-media.md](formats/external-media.md) had already
established the RIFF/WAVE finding by a different route in September; this is the Core-side reader
for it, not a new claim.

**Cinematic export and sampled video preview are implemented and user-accepted.** The six loose `.smo` files are
Bink 1 (`BIKi`) movies with video and audio; the 68 `.dee` files carry 4x4 video and are excluded
from cinematic export. `Files & Assets > Extract Bink cinematics…` uses a locally installed FFmpeg
to write FFV1/32-bit-float-PCM MKVs, validates each output by decoding it, and records source/output
hashes and dimensions in a manifest. No FFmpeg binary is bundled and the source game data is
read-only. This creates editing/upscaling masters, not replacement Bink files. `movies.arc` is zero
bytes on this disc-1 install, so these six loose movies are the only cinematic Bink files present.

2026-10-17: The Gizmo desktop action and transactional Core exporter are implemented. The first
test showed that 24-bit FLAC changed decoded float audio samples, so the exporter uses 32-bit float
PCM instead. In-app extraction against the disposable game produced all six MKVs; FFprobe confirmed
FFV1 video, float PCM audio and the expected dimensions, and all six decoded video-frame hashes
matched their Bink sources exactly. Recheck audio sample parity with the PCM build before closing
this gate. Playback in Gizmo was implemented on 2026-10-21 with FFmpeg sampled frames driven by the
audio transport clock; the real-file decode probe and automated suite pass. The user confirmed that
the Bink videos play in Gizmo. In-game replacement remains open. See [RUNTIME-BINK-TRACE.md](RUNTIME-BINK-TRACE.md).

Gate: every claimed decoder has representative pixel/audio/video parity checks and a working Windows preview/export path. Stop and report.

## V1 Stage 4 — Models, levels and linked materials — started 2026-10-05

2026-11-04: Added `binaries.arc` console-icon support: PS2 `.ICN` now previews as a textured static mesh and exports raw, PNG, and static FBX; the two Xbox XPR0 save textures preview and export to PNG/JPEG/DDS alongside raw bytes. See [console save icons](formats/console-save-icons.md). The preview and external FBX still need visual acceptance; this does not close Stage 4.

Follow-up: model thumbnails now use textured surfaces; all 90 level entries can preview their same-named static mesh from models.arc. Complete level-instance assembly remains open and is explicitly distinguished in the app.

Implemented structured PC triangle-strip reading and material → shader → base-texture lookup, plus interactive textured surface preview. All 1,797 installed model entries parsed; Quickclaw's rendered frame was visually inspected. See [MODEL-SURFACES.md](MODEL-SURFACES.md) for evidence and the Q script audit. Remaining: live desktop acceptance, final level helper-filter review, broader visual parity, full shader behavior, rig/animation, and standard mesh export. Stage remains incomplete; modding stays deferred. No regression tests were added or run in this session following automatic approval review's rejection.

Prove mesh boundaries, positions, normals, UVs, topology, transforms and material records. Validate Q importer hypotheses against real fixtures; do not invent fallback faces or silently reuse a previous texture. Resolve material/texture identities through parsed archive tables. Preview correctly textured models/level geometry and export Blender-compatible glTF with images and source metadata. Inspect the collection's Blender/FBX files as reference candidates.

Gate: representative assets match reference geometry/material appearance and retain relationships on export. Stop and report.

## V1 Stage 5 — Skeletons, animation, scripts and structured data — started 2026-10-16

Decode native skeletons, weights, bind poses and animation tracks; preview clips on the correct rig and export timing/events where understood. Parse dataset sections, character/sound definitions, levels, shaders and particle data as evidence permits. Distinguish actual text from binary bytecode; label disassembly and unknown instructions. No asset modification is required for V1.

2026-10-17 text-view work: the Text tab now has structured readers for scripts, shaders, particle parameters, character rigs, animation channels, sound cues and audio-stream references. Corpus checks covered every entry in those seven archives. Particle fields remain unnamed; no direct particle-word-to-sound/sample `StoredCrc` matches were found. The `quickdat` schema, general dataset-section parsing, levels and remaining stage requirements are still open. See [text and structured asset views](formats/text-views.md) and [particle definitions](formats/particles.md). Stage remains incomplete.

2026-10-16 U15: partial skin-weight/reference-pose binding and Nicole Player palette inference are implemented. Runtime tracing confirms quaternion component order, model-space pivot deformation, fixed unanimated roots, parent propagation, key timing, and auxiliary-controlled quaternion interpolation. Gizmo offers a base clip plus weighted Override/Additive overlays, with an enabled-by-default **Only animated bones** toggle per overlay. Sparse mode preserves the accumulated pose on untouched joints; full Override blends untouched joints toward neutral, while Additive leaves them unchanged. Focused sampler and PreviewPane regressions cover these paths. Nonuniform-scale handling, cross-rig validation, and live visual acceptance of combined clips remain open. See [RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md](RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md). Stage remains incomplete.

2026-10-17 U16 foundation: Gizmo now caches one Harry-to-target bone map and segment-length translation profile per rig pair, applies Harry rotation motion at the target rig's rest pivots, and scales only translations on direct, parent-compatible matches. Focused fixtures cover a 12-to-15-unit segment and a mismatched parent chain. This currently affects preview and FBX animation sampling. The live game bridge still only refreshes appearance resources; identifying the animation-pose buffer and safe hook remains the next runtime task. No game archive or live process was changed.

2026-10-16 E04: FBX character exports now add matched rigs and skin weights automatically; matching animation sets are optional in Export As and `gizmo86 export --fbx-animations`. Structural tests pass. An external FBX import and visual rig/animation check remain open; details and known limits are in [FBX-RIG-ANIMATION-EXPORT.md](FBX-RIG-ANIMATION-EXPORT.md).

Gate: each claimed family has structural fixtures and visual/acoustic/reference validation; unknown variants remain clearly labelled and raw-exportable. Stop and report.

## V1 Stage 6 — Complete coverage and Windows release — PC ARC work active; release gate open

PC ARC coverage work is active under the current user-approved objective. On
2026-11-16, all 268 character-rig entries gained skeleton-only FBX export; the
full raw+FBX export passed manifest hash/size and structure audits. Level
payloads remain raw-only, model texture-ID relationships remain incomplete, and
external DCC acceptance for the new rig-only files is still open. See the [PC
ARC coverage matrix](formats/pc-arc-coverage.md).

Publish a coverage matrix for every installed file and nested asset: identified, decoded, previewable, usable export, raw-only or unresolved. Validate bulk exports, relationship preservation, responsive browsing, cancellation and error recovery. A complete inventory/raw export is not equivalent to all formats decoded. Do not describe V1 as complete until promised preview/export capabilities are demonstrated; record any explicit user-approved exclusions.

Gate: the Windows EXE meets the agreed read/preview/export scope, with documented evidence and limits. Stop and report.

## V2 or later — Modding — deferred

`.TNT` loader hardening, validated import/encoding, no-change ARC/index round trips, disposable-game texture replacement and rollback first. General mod installation, dependencies/conflicts and independent replacement types follow. New levels and playable-character changes require registration, script, collision, rig and animation research. Each feature needs a repeatable in-game result and restoration; the installed baseline stays untouched until those gates pass.

## Active milestone — Game Settings page — started 2026-10-02

Brought forward from the deferred item below at the user's request. V1 Stage 3 remains awaiting
approval. Design: [2026-10-02-game-settings-design.md](superpowers/specs/2026-10-02-game-settings-design.md).

The game keeps its graphics settings in `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings`
— registry, not a file; the install has no settings file at all — and the install's `Start.exe` is
the game's own Configuration Utility. The vocabulary was measured on 2026-10-02 by driving that
utility and diffing the registry, restoring and hash-verifying the key after every change:
`resolution` indexes a fixed five-entry table (Low 640x480 … Extreme 1600x1200), and the three
toggles are bits 1 (Detailed Shadows), 4 (hi-res water) and 5 (full screen anti-aliasing).

**Milestone 1 is read-only**: a second page beside Files & Assets showing those settings under the
game's own names, with undecoded values (`distance`, the key and gamepad bindings) listed rather
than guessed at. No writes, and no write API shipped — a member with no caller is what
`DependencyHygieneTests` exists to prevent.

**Milestone 2 is the presentation wrapper**, and is the only route to the two things milestone 1
provably cannot deliver. Windowed mode is absent from the game's settings — bit 0 was the only
unset unlabelled bit and a control run showed it changes nothing — and the resolution table does
not extend past five, so custom resolutions cannot come from a setting either. Both were measured,
not assumed.

Both are now delivered by `native/d3d9proxy`, a 32-bit `d3d9.dll` that loads beside the executable
and rewrites the presentation parameters in `CreateDevice`. The mechanism was measured, not
assumed: the engine calls `Direct3DCreate9` and never the `Ex` interface, and calls `CreateDevice`
once without ever calling `Reset`, so no device wrapper is needed. Eight display modes are
confirmed working; the rest are offered as untested and labelled as such in
`Gizmo86.Core.GameSettings.DisplayModes`.

### Known follow-up — the UI does not scale with the resolution

**Raised by the user on 2026-10-02, and expected rather than surprising:** changing the resolution
disturbs the game's own interface, "especially the text". This is the ordinary legacy-Direct3D9
failure — a fixed-layout interface with bitmap fonts drawn into a backbuffer that is not the one
it was laid out for — and the shim does not address it, because the shim only changes the size of
the surface the engine renders into.

So a mode can be *created* and *rendered* (which is what has been verified) while the interface is
still laid out for 1600x1200. This is a separate piece of work with its own options: scale the UI
in the shim, remap the font atlas, or supply a higher-resolution source layout. It is listed here so
it is not discovered as a bug later, and it should be settled before a resolution list is presented
to a user as a finished feature.

## Later separate milestone — Modern Windows game settings — deferred

Resolution/aspect ratio/window mode first; antialiasing, filtering, effects and frame rates after measured compatibility tests. Version-specific EXE patches require fingerprints, expected bytes, backups and restoration. Wrappers/configuration remain separate from asset packages. Do not distribute patched game executables. **Superseded in part by the active milestone above**, which covers the settings that do exist; the wrapper and the DirectX question are not.

## Deferred platforms and historical research

macOS/Linux publishing resumes only after Windows workflows are proven and approved. Editor portability does not guarantee the game runs elsewhere. Earlier requirements: [ROADMAP-REFERENCE.md](ROADMAP-REFERENCE.md). Format evidence: [RESEARCH.md](RESEARCH.md).


## 2026-10-14 live cheats and inventory research

The user confirmed that all four built-in player appearances switch live. Gizmo's live apply control now targets all eleven documented cheat flags, with exact-build checks, readback, and rollback on partial failure. Validate each non-character effect in a running game before marking its runtime behavior accepted. The inventory values in the user's Cheat Engine screenshots are recorded as leads in RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md; verify ownership fields separately from object-pointer slots before implementing inventory toggles. Two additional exact-Harry-rig models are staged as experimental live choices; broader NPC retargeting remains pending. See RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md.


### Cheats page health and canteen amounts (implemented 2026-10-14)

The exact supported PC executable accepted health `9/10` and canteen `4/10` writes. The user confirmed the canteen value appeared after unequipping and re-equipping it, and that consuming one reduced the count. Gizmo now reads the live values, applies edits after a short input debounce, checks them back, and rolls back partial memory writes. A game-thread request asks the existing LifeMeter update method to refresh its visuals. The in-game refresh still needs a new-build visual check; previous manual re-equip confirmed the values and normal HUD refresh behavior. Detailed provenance and limits are in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md) and [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md).

Widescreen HUD corner placement is now the default for new and legacy Gizmo settings, with a versioned Original/Modern choice so an explicit Original selection persists. The hook translates the health/canteen row and item wheel while preserving their size and spacing, and leaves 4:3 coordinates unchanged. The user confirmed the placement remains stable through HUD updates and confirmed that the cached-transform fast path restores gameplay FPS, with occasional brief lag. Details are in [RUNTIME-HUD-TRACE.md](RUNTIME-HUD-TRACE.md).

### 2026-10-17 animation-set preview and experimental player retarget helper

The model preview now chooses an animation set separately from the model's target rig, so a Harry clip can be previewed on a selected humanoid model with its own skeleton. For experimental live character selections, Gizmo builds a per-resource runtime profile from the selected install's character and model archives and sends it with the live request. The helper attaches a guarded matrix-build callback to the verified player component only, maps direct-name/parent-compatible pose joints, scales animated translations by the recorded segment ratios, and restores the shared source pose after the player's matrices are built. Invalid or unresolvable profiles are rejected before the model refresh.

The helper compiled and the focused preview/retarget tests passed. **In-game behavior is not yet validated.** The first disposable-game check should use StClaire and verify the helper log contains `animation retarget attached to player`, then inspect idle, movement, jump, and area transition. Runtime packet format, captured addresses, guards, test results, and remaining assumptions are recorded in [RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md). This supersedes U14's earlier statement that no runtime pose transfer had been implemented, while leaving U14's offline candidate data and U15's animation analysis as provenance.

### Live FPS overlay (accepted by user 2026-10-21; view-dependent diagnosis remains paused)

Game Settings → Video has a `Show FPS counter in Pitfall` checkbox. The first runtime attempt crashed immediately after the helper logged that the FPS hooks were installed. A later isolated candidate ran without crashing and showed the counter at top-left, tracking 15 / 54 / 15 FPS across camera views. On 2026-10-21 the user confirmed the counter was visible and stable and approved it. Keep it optional; its setting remains off by default. The D3D9 helper counts frame presentations and draws a compact counter once per frame, updating its value once per second.

The overlay is accepted. The separate view-dependent scene-FPS drop remains paused at the user’s request; do not conflate it with overlay stability.

The 2026-10-15 Windows publish includes the 32-bit helper and desktop launcher. The focused configuration round-trip is covered by the full suite: 1,053 passed, 12 skipped, 0 failed. Session B and the user's later live check confirmed in-game visibility and stable operation. The separate view-dependent scene-FPS diagnosis is tracked independently and remains paused.

### U14 humanoid translation profiles (2026-10-16)

The core builder and CLI now generate Harry-to-character candidate bone translations for 32 rig profiles. The export includes per-bone local-position deltas only where both the joint name and parent chain match, and separately records fallback mappings, missing models, and unsupported rigs. This is research data; no mesh, runtime, or game-memory translations are applied yet because bind transforms and skin palettes remain undecoded. See [RUNTIME-U14-HUMANOID-BONE-TRANSLATIONS.md](RUNTIME-U14-HUMANOID-BONE-TRANSLATIONS.md).
### Playable humanoid roster (2026-10-15)

The user tested the additional direct swaps: Harry Super was invisible, Nicole clothing variants had broken meshes, and the other exposed NPC swaps were reported broken. Gizmo now labels and blocks those selections until rig retargeting is implemented. The PC archive contains additional untested resources for StClaire, Generic Native, Bittenbinder, Micah, Graham, and Kevin McCallister's dead model; these appear as untested options. Quickclaw remains excluded as quadrupedal. Resource presence alone does not establish a playable rig. The next milestone is decoding model skin palettes and remapping verified humanoid rigs onto the Harry or Nicole player skeleton, then testing the remaps in the disposable copy. See [RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md](RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md).
