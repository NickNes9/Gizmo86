# Gizmo 86 V1 Ã¢â‚¬â€ staged checklist

Planning snapshot: 2026-10-06. Latest settings/export specification: [../docs/SETTINGS-AND-EXPORT-PLAN.md](../docs/SETTINGS-AND-EXPORT-PLAN.md). Acceptance criteria and handoff prompt: [plan.md](plan.md).
One item per authorized implementation session; report and stop. These refine existing roadmap stages, preserving the V2 modding boundary.

- [ ] 00 Record baseline and pending live acceptance; no automatic rebuild/suite.
- [ ] Diagnostic repair: fix DrawTrace IDirect3DDevice9 method positions, full table extent and exact signatures before another run. Source review finding only; see docs/PROJECT-REVIEW-2026-10-12.md. No fix/build/test performed.
- [x] 01 Zoom, pan, reset/fit - implemented 2026-10-05
- [x] 02 Textured / shaded / wireframe modes - implemented 2026-10-05
- [x] 03 Reveal collision/debug/helper geometry - implemented 2026-10-05
- [x] 04A PCM playback backend and lifecycle - implemented 2026-10-05 (infrastructure)
- [ ] 04B Playback controls and WAV export - Play/Pause/Stop/seek/time UI wired 2026-10-05; audible acceptance and WAV format-choice export remain pending.
- [x] 05 PC audio references/names and codecs: soundsÃ¢â€ â€™samplesÃ¢â€ â€™Geb/archive ADPCM, audiostrÃ¢â€ â€™Dee; normalized display aliases, clip selection, all25 fallbacks and68 streams decoded. See docs/formats/pc-audio-links.md. Audible UI acceptance pending; engine cue effects not simulated.
- [x] 06 Script container/record research - installed scripts.arc corpus matched to the independently published Pitfall ERScript layout and function tables; zero-count type rows handled explicitly. See docs/formats/scripts.md.
- [x] 07 Partial readable script disassembly - Text view now shows a bounded ERScript disassembly, named function calls, typed stack values and strings; raw Hex/export remain intact. Unsupported types/opcodes are explicitly marked. See docs/formats/scripts.md. Textual re-encoding is not implemented.
- [ ] REA-P0–P3 Optional external-tool evaluation (planning only, 2026-10-09): verify packaged Windows x86 support, compare one known function, investigate one unresolved question, then propose separate validation. Requires later authorization; see docs/REA-ASSESSMENT.md. No installation or pilot performed.
- [ ] 08A Native skeleton and association research.
- [ ] 08B Rig overlay and bone list.
- [ ] 09 Weights and bind pose.
- [ ] 10 One proven animation family and timing.
- [ ] 11 Clip playback/scrub/overlay.
- [ ] 12A Static glTF export with textures/provenance.
- [ ] 12B Rig/skin/animation export.
- [ ] 16 Runtime cross-rig animation retargeting: apply the cached Harry-to-target profile at the proven game pose/skeleton boundary, then validate StClair and Bittenbinder in the disposable game. Preview/FBX profile math is implemented; live pose-hook ABI remains unknown. See docs/RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md.
- [ ] 13A Level graph/resource/transform research.
- [ ] 13B Placed level preview/export.
- [ ] 14 Split video/remaining inspection into individual tasks.
- [ ] 15 Coverage matrix and agreed V1 release acceptance.
- [x] R10 Windows release layout: root `Gizmo86.exe` launcher, portable `Settings`, and flat self-contained `Data` payload; supplied Pitfall image embedded as launcher/app icon; read-only installs retain LocalAppData fallback. See `docs/RELEASE-PACKAGING.md`.

## Requested settings reorganization Ã¢â‚¬â€ next stages

- [x] U01 Implemented and Windows EXE published: pending/applied settings, unified Apply with owned helper and per-attempt recovery, corrected distance readback, functional sections, one resolution/custom-size control, merged distance clipping and global Launch. User runtime acceptance pending; see docs/U01-DELIVERY.md.
- [x] U02 Implemented 2026-10-07: proven Restore defaults from the Revert-to-Defaults registry probe (resolution index 0 Low, distance 50, launcher-default bindings); graphics options and distance-clipping checkbox remain excluded with an explicit boundary notice; Video Fit is named as a Gizmo default; session Undo/recovery backups remain distinct. See docs/RUNTIME-REVERT-DEFAULTS.md.
- [x] U03 Implemented 2026-10-07: borderless fullscreen backend reusing the accepted windowed renderer â€” proxy reads fullscreen=borderless, forces windowed=1, strips window chrome to the monitor bounds (SetWindowPos WS_POPUP), and resolves 0/0 backbuffer to the monitor's current mode; app presents a PresentationMode radio (Windowed/Fullscreen), GameSettingsDraft/GameSettingsApplication/OwnedDisplayPreparation/RenderConfig carry the mode, proxy built with the LLVM-MinGW script. Runtime acceptance on the research copy (proportions, focus, HUD, video fit, desktop return) remains pending before shipping.
- [x] U07a PC cheat catalog and read-only observation preparation. User screenshot transcribed; live keyboard layout matched read-only; helper only reads the known candidate address on the fingerprinted disposable process. Runtime effects still pending. See docs/U07-CHEAT-CATALOG.md.
- [x] U07b Runtime cheat-entry and memory cross-check recorded 2026-10-14: all eleven codes user-confirmed and each persistent flag found in a read-only whole-process snapshot. Character flags trace to resource lookup keys; a clean default-Harry versus Nicole gameplay actor comparison remains open. See docs/U07-CHEAT-CATALOG.md and docs/RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md.
- [x] U08b Guarded live character control implemented and built 2026-10-14: Cheats page can set the verified character flags in a running process from the selected install and checks the active player resource. Runtime acceptance remains pending; current-actor refresh is not established. See docs/CHEAT-LAUNCH.md and docs/RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md.
- [x] U04a Staged keyboard assignments and transactional writer implemented 2026-10-14. Controls offers key choices and commits them through Apply; all 40 binding values are captured/restored with kinds and missing-value state. Focused registry tests pass. Runtime acceptance remains pending on the disposable copy; gamepad editing is deferred pending a physical mapping check. See docs/RUNTIME-U04-BINDINGS.md.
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
- [ ] R09 startup sequence skip integrated 2026-10-13: skips `001b/001/001c/002/003.smo`, leaves `004.smo` and later movies active, and keeps the opening Splash.arc still visible. Gizmo Video-tab setting is off by default. Prompt, menu background, and selection squiggle visually accepted; hiding the still was removed because it left a black screen for the same hold duration. Published-app enabled/disabled verification and later story/attract/credits playback remain. See `docs/R09-INTRO-SKIP.md`.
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
- [ ] R03 HUD/menu/subtitle/font/input scaling: book/fonts/HUD and the QUIT/OPTIONS underlines are visually accepted; startup still and broader 2D UI interaction/aspect acceptance remain open.
- [ ] R03 startup image/underline 2026-10-07: neither has an identified producer, and `EUIDDMenuIconItem`/`EUIDDShaderIcon`/`EUIInventoryMenu` are already ruled out. Static finding: `EUIMenu` slot 13 (`0x63D3E0`) divides the screen descriptor by the stored image dims per axis, which stretches a square 512x512 `Splash.arc` member at 16:9 - but whether the splash reaches that producer is unproven. Bounded read-only diagnostic `native/d3d9proxy/startup_trace.h` built and verified (i386, exports intact); one user run through startup to the main menu settles both. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] R03 underline fit accepted 2026-10-13: pixel fingerprints identify the three captured underline assets, and the shared UI fit transform was visually confirmed for QUIT and OPTIONS in the disposable run. Startup-image and broader interaction/aspect checks remain open; startup movie skip is tracked in R09. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [ ] R03 extend centered fit to other screen-space indexed quads (built 2026-10-13); disposable-game visual acceptance is pending. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] Next user-selected stage R09 reached the first implementation and disposable visual acceptance; remaining acceptance is recorded above. See `docs/R09-INTRO-SKIP.md`.
- [ ] R04 Frame pacing and proven graphics controls.
- [ ] R05 Optional post-processing.
- [ ] R06 Cheat/debug function inventory and reversible control semantics.
- [ ] R07 Optional admin panel and presets for proven controls.
- [ ] R08 Reversible packaging and compatibility gate on a disposable copy.

After each implementation: record before/after and actual evidence in docs, leave unperformed acceptance pending, then stop. No builds/tests were performed for this planning pass.
- [x] R03 1920x1080 focused viewport/camera trace captured 2026-10-13; no large 4:3 viewport or 4:3 projection callback was recorded. The precise transition state remains uncorrelated. Evidence: docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md and artifacts/research/aspect-ui/area-transition-43-trace-20261013-pid6176.log.

- [x] R03 focused 1920x1080 quad trace captured with the user at the Shaman Shop, Mystery Item selected (PID 38560). It found full-width black edge bands narrowed by the centered UI fit; no 4:3 viewport or camera candidate was recorded. The trace cannot correlate deduplicated bands to the later area transition. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] R03 targeted full-width letterbox-mask exception added to native/d3d9proxy/ui_scale.h; release DLL built, staged in the disposable game, and hash verified (4A9C2F21E110CCF137B26E363E60E91C4C307A6995F1D2435F4E488347D4F549). Visual acceptance is pending.
- [ ] R03 next: launch the disposable game at 1920x1080 and visually verify the bars through the same area transition; confirm they reach both window edges without gray corners. Then capture the Shaman Shop underline separately with a broader small-quad trace. The installed game remains untouched.

## R03 follow-up - 2026-10-13
- [x] User accepted the full-width animated black edge-band correction in the disposable run.
- [x] Prior focused build exposed a 4:3 side-bar regression in the pause/menu background and an intermittent Mystery Item underline adjustment. The generic startup image path was the leading suspect; see the 2026-10-13 review in docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] R03B narrows 4:3 fitting to the first fingerprinted splash texture and matches the Mystery Item underline by its stable vertical row anchor. Built and staged in the disposable copy (SHA-256 `97F9882A2BD76B7E1909892C5F09AAB46FA79A9ACF36A3C4DFE9FD86CD755ACE`).
- [x] R03B diagnostic superseded by R03C after its run exposed square pause snapshots and other misplaced shop rows; current acceptance is tracked below. The installed game remains untouched.
- [x] R03L/R03M title-card aspect trials produced no visible change in the user run; the experimental code and DLL were reverted to the R03K state. The user identifies the frame as video; no aspect fix is claimed. R09 intro skip is now the next user-selected stage.
- [x] R03 focused pause/shop capture from disposable PID 40376 recorded the selected Mystery Item row and the 256x198 offscreen book target. It did not identify the pause world viewport; see docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] Prior focused pause/shop run PID 36552 ended during the intro; its partial startup trace is archived and superseded. Startup measured 001b.smo at 640x480 and the square splash at 1440x1080 centered. See `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`.
- [x] R03 Astra review follow-up: retained COM references for the three known underline assets; expanded the disposable diagnostic to viewport, render-target, and scissor changes; rebuilt and staged (SHA-256 `7760F635C22C49A88EB50EDD7D8E8BE559671EC7561B52B63D7418CD40513B0A`). The previous DLL/log are preserved. Runtime visual acceptance and the new trace are pending; see `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`.
- [x] R03C pause snapshot and Shaman Shop underline corrections built and staged in the disposable copy on 2026-10-13; exact build/hash and trace findings are in docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [ ] R03C live acceptance is superseded by R03E below; the 1920x1080 check now covers every selectable book entry and subpage as well as the pause/shop background and splash.
- [x] R03E automatic underline coverage built and staged in the disposable game: all three fingerprinted underline textures receive the shared correction regardless of row count or page. Purchase keeps its own horizontal anchor. Build hash and prior-DLL backup are recorded in `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`; installed game remains untouched.
- [ ] R03E live acceptance was superseded by R03F geometry-based text fitting and the new end-to-end visual check below.
- [x] R03F built and staged in the disposable game: `002.smo` defaults to a 4:3 display aspect in Fit; pause-book glyph lines are measured against proportional page-safe bounds and overflowing lines are fitted without page/message hard-coding. Runtime log measured a lower-right line extending 24.03 px past the safe edge and applied that left shift. Build hash and backup are in `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`; installed game untouched.
- [x] R03F fourth intro video visually accepted by the user on 2026-10-13 as proportionally correct in Fit.
- [x] R03F geometry-based text fitting and R03E shared-asset underline correction are present, but the 2026-10-13 map screenshot shows the right-page control legend still overflows and the text underlines remain misaligned. The earlier R03F lower-right line was not proven to be the map footer. R03H geometry diagnostic is built and staged; compare the map and Map-selection underline at 16:9 and 4:3 before changing offsets.
- [x] R03G centered save-confirmation text regression addressed: continuous glyph rows can cross the book fold as one run, use full-book safe bounds, and stale line corrections expire. Built and staged in the disposable game; SHA-256 0D93DEAB88999665B8539C7C1C6F0DD4571731F243E90540B644F053CAE05A12; R03F DLL and log preserved. See docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md.
- [x] R03G visual acceptance: user confirmed on 2026-10-13 that the centered Save confirmation text stays joined; split-text regression is fixed. See the map-footer and automatic underline coverage status below.
- [x] R03I static title/menu background Fill built and staged in the disposable game on 2026-10-13. A measured 512x256 still had 160-pixel top/bottom bars in a 1280x960 viewport; the dedicated image path now crops it to fill while leaving the splash, pause snapshot, and video scaling behavior separate. Build/hash and evidence are in `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`; visual acceptance at 4:3 and 16:9 is pending.
- [ ] R03K visual acceptance: in the disposable game at 16:9, verify the Map selection squiggle is centered under its label, then cycle the pause-book rows and check that the other squiggles track their labels. Leave the map footer/control legend unchanged.
