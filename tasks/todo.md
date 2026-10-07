# Gizmo 86 V1 Ã¢â‚¬â€ staged checklist

Planning snapshot: 2026-10-06. Latest settings/export specification: [../docs/SETTINGS-AND-EXPORT-PLAN.md](../docs/SETTINGS-AND-EXPORT-PLAN.md). Acceptance criteria and handoff prompt: [plan.md](plan.md).
One item per authorized implementation session; report and stop. These refine existing roadmap stages, preserving the V2 modding boundary.

- [ ] 00 Record baseline and pending live acceptance; no automatic rebuild/suite.
- [x] 01 Zoom, pan, reset/fit - implemented 2026-10-05
- [x] 02 Textured / shaded / wireframe modes - implemented 2026-10-05
- [x] 03 Reveal collision/debug/helper geometry - implemented 2026-10-05
- [x] 04A PCM playback backend and lifecycle - implemented 2026-10-05 (infrastructure)
- [ ] 04B Playback controls and WAV export - Play/Pause/Stop/seek/time UI wired 2026-10-05; audible acceptance and WAV format-choice export remain pending.
- [x] 05 PC audio references/names and codecs: soundsÃ¢â€ â€™samplesÃ¢â€ â€™Geb/archive ADPCM, audiostrÃ¢â€ â€™Dee; normalized display aliases, clip selection, all25 fallbacks and68 streams decoded. See docs/formats/pc-audio-links.md. Audible UI acceptance pending; engine cue effects not simulated.
- [ ] 06 Script container/record research - QuickBMS research corroborates ARC/index containers, not script opcodes. Native script records remain unproven; Text shows bounded printable strings, not disassembly.
- [ ] 07 Partial readable script disassembly/export.
- [ ] 08A Native skeleton and association research.
- [ ] 08B Rig overlay and bone list.
- [ ] 09 Weights and bind pose.
- [ ] 10 One proven animation family and timing.
- [ ] 11 Clip playback/scrub/overlay.
- [ ] 12A Static glTF export with textures/provenance.
- [ ] 12B Rig/skin/animation export.
- [ ] 13A Level graph/resource/transform research.
- [ ] 13B Placed level preview/export.
- [ ] 14 Split video/remaining inspection into individual tasks.
- [ ] 15 Coverage matrix and agreed V1 release acceptance.

## Requested settings reorganization Ã¢â‚¬â€ next stages

- [x] U01 Implemented and Windows EXE published: pending/applied settings, unified Apply with owned helper and per-attempt recovery, corrected distance readback, functional sections, one resolution/custom-size control, merged distance clipping and global Launch. User runtime acceptance pending; see docs/U01-DELIVERY.md.
- [x] U02 Implemented 2026-10-07: proven Restore defaults from the Revert-to-Defaults registry probe (resolution index 0 Low, distance 50, launcher-default bindings); graphics options and distance-clipping checkbox remain excluded with an explicit boundary notice; Video Fit is named as a Gizmo default; session Undo/recovery backups remain distinct. See docs/RUNTIME-REVERT-DEFAULTS.md.
- [x] U03 Implemented 2026-10-07: borderless fullscreen backend reusing the accepted windowed renderer â€” proxy reads fullscreen=borderless, forces windowed=1, strips window chrome to the monitor bounds (SetWindowPos WS_POPUP), and resolves 0/0 backbuffer to the monitor's current mode; app presents a PresentationMode radio (Windowed/Fullscreen), GameSettingsDraft/GameSettingsApplication/OwnedDisplayPreparation/RenderConfig carry the mode, proxy built with the LLVM-MinGW script. Runtime acceptance on the research copy (proportions, focus, HUD, video fit, desktop return) remains pending before shipping.
- [ ] U04 Editable keyboard/gamepad assignments. Traced 2026-10-07: the launcher formats the names as `k%i_%i`/`gp%i_%i` and writes slot index i to `k0_i`/`gp0_i`, so slot-to-value is proven; the action per slot still needs one human read of the Player Controls page. See docs/RUNTIME-U04-BINDINGS.md and scripts/research/read-player-controls.ps1.
- [ ] U05 Engine switches/actions with real state and enable/disable semantics. Research only 2026-10-07: requirements and current boundaries, plus why no switch can ship yet, in docs/RUNTIME-U05-ENGINE.md.
- [ ] U06 Later starting equipment and quick-item profiles. Bounded research 2026-10-07 in docs/RUNTIME-U06-INVENTORY.md; fully gated on a proven native grant path and catalog.

## Separate runtime/admin track Ã¢â‚¬â€ complex research here first

- [ ] Launcher L01Ã¢â‚¬â€œL06 follow-up: basic registry-target Launch and Fit/Crop/Stretch are implemented/published. Selected-copy profiles, owned preparation/rollback, unified settings, custom sizes and fullscreen remain; see U01/U03 and docs/LAUNCHER-PLAN.md.

- [ ] Runtime display/focus prototype: built and installed only in disposable copy; engine dimensions/background focus guards measured. Await user crop, typing and intentional return acceptance before settings/FOV integration. See docs/RUNTIME-DISPLAY-BRIDGE.md.

- [ ] R00 Executable map and option inventory Ã¢â‚¬â€ started; fingerprints/static control map in docs/RUNTIME-R00.md; live function tracing pending.
- [x] R00B Recover legacy captures and trace offline FOV anchors; docs/RUNTIME-R00B.md records invalid map metadata and verified overlaps.
- [x] R00C Resolve projection consumer offline and compare Wii camera chain; docs/RUNTIME-R00C.md.
- [ ] R02A Capture actual camera/projection values and classify world/UI passes before patches.
- [ ] R02A follow-up: startup/menu/gameplay values and stored matrix recorded in docs/RUNTIME-R02A.md; GPU world/UI classification and cropping dimensions still pending.
- [ ] R09 Optional Skip intro videos toggle: trace startup-only skip mechanism; preserve menu initialization and story cutscenes.
- [ ] Wii reference: trace actual display-aspect/HUD policy; cinematic widescreen names alone do not establish 16:9 handling.

## Export format-choice additions

- [x] E01 Implemented 2026-10-07: Export As dialog replaces the toolbar's Include PNG/Include DDS checkboxes; the chooser exposes Original bytes (new `ExportOptions.WriteRaw`, default on), PNG and single-mip DXT1/DXT3 DDS with a refusal when nothing is selected; scope label adapts to selected/archive/catalog; raw path, skip reporting and manifest behavior preserved. JPEG/FBX remain in E02/E03.
- [x] E02 Implemented 2026-10-07: JPEG via SkiaSharp 3.119.4 with quality control (1-100, dialog slider default 90) and alpha flattened onto an explicit black/white choice; raw TXFL preserved alongside; PNG/DDS paths unchanged; DDS mip/format limits retained. CLI --formats accepts jpeg/fbx.
- [x] E03 Implemented 2026-10-07: static ASCII FBX 7.4 writer (`Models/FbxWriter.cs`) â€” mesh parts as Geometry/Model nodes, flat face normals, UVs via LayerElementUV+UVIndex, lambert materials and Texture/Video nodes; sidecar PNG textures in a `.fbm` folder, deduplicated by name/dimensions; unresolved texture IDs reported as notes. Validated by Assimp import of a real export (`Models/quickclaw.fbx`: 79 meshes, 79 materials, UVs and normals present). Binary FBX and texture embedding remain unproven and are not advertised.

- [ ] Add WAV/disassembly/GLB/glTF/rig/level choices through existing04B/07/12A/12B/13B tasks; see docs/EXPORT-AS-PLAN.md.
- [ ] R01 Monitor-native launch resolution/modes.
- [ ] R01B Windowed input/focus: combined crop/topmost/keyboard/controller guard installed in disposable copy; descriptor and background keyboard execution confirmed by captures. Await manual gameplay/typing/return acceptance before app integration; see docs/RUNTIME-DISPLAY-BRIDGE.md.
- [ ] R02 Correct aspect/FOV/projection: 1280x720 gameplay and opening 3D cutscene transition visually accepted; helpers packaged. Other ratios/scenes and broader app-launch acceptance remain. See docs/RUNTIME-ASPECT-FOV.md.
- [x] R02B Shipped 2026-10-07: the measured view multiplier is a Display control (0.5-2.0, reset to 1.0, plain-language note), carried through the pending draft, the Apply transaction and the helper config, and read back from the written config. 1.2 still maps 50 degrees to 58.460068; in-game confirmation of a non-default value is the user's.
- [ ] R03 HUD/menu/subtitle/font/input scaling: book/fonts/HUD visually accepted and helpers packaged; menu underline/startup still image remain open, with broader interaction/aspect acceptance pending.
- [ ] R03 startup image/underline 2026-10-07: neither has an identified producer, and `EUIDDMenuIconItem`/`EUIDDShaderIcon`/`EUIInventoryMenu` are already ruled out. Static finding: `EUIMenu` slot 13 (`0x63D3E0`) divides the screen descriptor by the stored image dims per axis, which stretches a square 512x512 `Splash.arc` member at 16:9 - but whether the splash reaches that producer is unproven. Bounded read-only diagnostic `native/d3d9proxy/startup_trace.h` built and verified (i386, exports intact); one user run through startup to the main menu settles both. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [ ] R04 Frame pacing and proven graphics controls.
- [ ] R05 Optional post-processing.
- [ ] R06 Cheat/debug function inventory and reversible control semantics.
- [ ] R07 Optional admin panel and presets for proven controls.
- [ ] R08 Reversible packaging and compatibility gate on a disposable copy.

After each implementation: record before/after and actual evidence in docs, leave unperformed acceptance pending, then stop. No builds/tests were performed for this planning pass.









