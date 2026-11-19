# Gizmo 86 — unified settings and Export As

2026-10-06. Planning only for the user's latest request. No source changes, game writes, builds or tests in this pass. This plan supersedes the old separation between original-game and modern resolution controls, and the previous decision to defer JPEG/FBX from the requested export formats.

Evidence: [settings source review](SETTINGS-REORGANIZATION-RESEARCH.md), [export source and format research](EXPORT-FORMAT-RESEARCH.md), [runtime acceptance](RUNTIME-ASPECT-FOV.md), [launcher plan](LAUNCHER-PLAN.md). Windows x64 first; follow AGENTS.md and complete one implementation stage before reporting and stopping.

## Intended interface

**Launch Pitfall** sits at the top right of the main window and remains available across tabs. It shares the same settings instance as the settings form. A selected game target is visible, and launching uses the last successfully applied profile. Pending edits show “Apply settings before launching.” Browsing an unrelated folder must not change the launch target.

Game Settings is organized by what a setting does:

| Section | Controls |
| --- | --- |
| Display | Windowed / Fullscreen; one Resolution selector with Current desktop size, presets and Custom width/height; correct aspect; optional FOV control after its app integration |
| Graphics | One copy of anti-aliasing, shadows, water, fog, particles, model quality and distance clipping; the distance slider is directly under its enable checkbox |
| Video | Fit / Crop / Stretch, with Fit as the accepted default |
| Keyboard and gamepad | Meaningful action rows with staged assignments and auto-detect; gamepad supports Pitfall's axis, POV/D-pad, and button codes |
| Engine options | Functional toggles for proven persistent states; actual commands get action buttons; unsupported names carry a concise reason |
| Memory | Retain the current 4 GB capability/status and its explicit reversible operation |
| Starting inventory, later | Equipment ownership and quick-item assignment for a new-game loadout after the native catalog and grant mechanism are established |

One **Apply settings** button commits supported ordinary settings together. One **Restore defaults** button populates the pending form with documented defaults, then the same Apply commits them. The old multiple Apply/Undo buttons and competing resolution selectors disappear. Memory retains its explicit operation because replacing executable backups is not an ordinary settings reset.

### Display behavior

Resolution is a single product setting. The original five registry indexes are an internal compatibility detail, not a second picker. Custom width/height are positive validated pixel dimensions and retain their exact values; they are not written as an invented registry resolution index.

Current desktop size means the active monitor's current pixel mode. Do not claim that an adapter mode is the panel's physical native resolution. Correct obsolete notes promising a centered 4:3 world picture: the accepted world camera renders the chosen aspect; UI and videos have their own policies.

Recommend borderless fullscreen as the first Fullscreen implementation because it can reuse the accepted windowed renderer and focus guards. Its monitor-sized presentation must preserve proportions when the chosen rendering size has another aspect. Fullscreen remains unavailable until implemented; an exclusive mode backend requires its own supported-mode and desktop-return work. The current helper hardcodes/assumes windowed behavior in important paths, so adding a selector alone cannot deliver fullscreen.

### Pending state, Apply and defaults

Keep a pending settings draft, an applied snapshot and a dirty flag. Selecting sizes, checking boxes, changing video mode and refreshing the page perform no game/registry writes. Remove current setter-triggered installs/config rewrites. Refresh must not discard pending edits.

Before applying: validate the full draft, target, running-game restrictions, executable compatibility and capability limits. Prepare owned helper/config output and capture exact pre-Apply registry/file state. Registry values are shared by copies of the game, so rollback must include that shared state. Refuse foreign or changed proxy files; the current installer overwrites `d3d9.dll` and deletes by filename, which must be corrected before a shared transaction relies on it.

Commit supported changes through one Core coordinator; verify each actual field, then publish applied state only after success. On failure reverse completed changes from this transaction's snapshot, retaining recovery material if rollback fails. Preserve unknown graphics bits. Launch uses applied state and reports preparation/start failures accurately.

**Relevant source defect:** `AspyrGameSettingsWriter.Verify()` compares `distance` against `ResolutionIndex`. Correct it to `Snapshot.Distance` within unified Apply. Current `Restore()` is session Undo; it cannot simply be renamed Restore defaults. Establish original game defaults from the configuration/reset path or agreed disposable first-run evidence. Define Gizmo-owned defaults separately, such as Video Fit. Unproven defaults must not be guessed.

### Controls, engine actions and later equipment

There are seven identified graphics toggles. The requested nine or ten equipment items are a separate catalog and must be enumerated from evidence rather than assumed.

Keyboard/gamepad each expose twenty stored slots, of which eighteen are labeled actions. The user-provided Start.exe screenshot and saved values establish the gamepad code table: axes 1–10, buttons 11–30, none 0, unbound −1. The editor stages changes and applies through the captured/rollback transaction. Preserve unrelated fields, and leave physical response acceptance to the runtime test.

Classify each engine entry as a persistent state, one-shot command, input action or unknown. For a toggle, prove state readback, enable/disable operations, application timing and recovery. Withdrawn action ordinals from old research must not be reused. Show only functional controls as available.

Later starting-inventory research covers sling, canteen, TNT and every other confirmed item: native IDs, ownership, quantities, upgrades/progression dependencies, the new-game application point and valid quick-item slots. Persist an app-side loadout; apply through a proven native grant path at the appropriate point. Existing-save changes require a separate scope. A name, model or cycling action is not proof of item granting or direct quick-slot assignment.

## Export interface and formats

Remove Include PNG and Include DDS from the Files and Assets toolbar when the replacement Export As dialog is functional. Keep selected/archive/catalog export entry points. Single exports choose a format and destination; mixed/bulk exports use a per-family format profile and preview the related outputs. Include originals is an export choice, not an always-forced duplicate. Every readable payload retains an explicit byte-exact Original option.

| Asset | Requested choices and behavior |
| --- | --- |
| Texture/image | Original, PNG, supported DDS, JPEG; show other formats only when a real writer is available |
| Model | FBX with embedded textures or a companion texture folder; optionally preserve original model/texture bytes; GLB/glTF remain planned alternatives |
| Audio | Original and supported WAV; later formats join the same chooser after real encoders exist |
| Text/scripts | Original and supported text/disassembly choices with accurate labels; unknown binary scripts remain raw-exportable |

PNG exists and preserves decoded alpha. Current DDS support wraps compatible single-mip DXT1/DXT3 blocks; mipmapped and other variants are not yet general DDS support. JPEG needs an encoder, quality control and an explicit background choice for textures with transparency; it is lossy and cannot retain alpha. Reuse the existing texture reader instead of building another decoding pipeline.

### Model textures and FBX

The mesh reader provides useful geometry/UV/material links; there is no current FBX or glTF export writer. A writer must preserve mesh parts, triangles, UVs, material assignment, coordinate conventions and known texture associations. Missing texture IDs must be reported. Rig/animation export depends on the separate proven native rig/animation work.

Offer these package choices when the selected writer supports them:

1. **Embed textures:** binary FBX plus standard usable image media. Importers may extract media into a `.fbm` folder.
2. **Textures alongside model:** FBX and a texture folder using relative references; export/move them together.
3. **Also preserve original textures:** copies of native game texture payloads alongside the usable package. A native TXFL file cannot simply become a standard FBX image. Where the source compression is supported, DDS can preserve blocks; PNG is the general decoded-alpha companion. Prefer original usable image bytes when the importer genuinely supports them.

Select and prove the FBX writer before broadly advertising embed support. Autodesk documents binary FBX media embedding; Assimp lists FBX export as experimental. These are research candidates, not a chosen dependency or demonstrated output. The requested FBX/JPEG work is included despite their earlier deferral.

Stage each model and its companions together and publish atomically. Preserve source-overlap and destination collision protections, cancellation, unresolved-link reporting and export provenance. Distinguish native originals, converted textures and unsupported relationships in the result.

## Implementation order and agent routing

Routes remain subject to the user's current ceiling. Use normal reasoning levels and give Luna routine work after contracts are established. No expensive modes or automatic escalation.

| Stage | Complete deliverable | Suggested work split | Acceptance |
| --- | --- | --- | --- |
| U01 Unified supported settings | Pending/applied model, corrected distance verification, owned Apply coordinator; functional settings layout; one resolution picker and custom entry; merged distance clipping; global Launch; Game Settings opens first and a clean, unchanged install can launch without a no-op Apply | Sol 6.1 Medium for transaction/state contract; Luna 6 Medium for established bindings/layout | Each control appears once; edits cause no writes; Apply commits its supported scope; unchanged vanilla launch works only when the helper files are absent and ownership/path checks pass; applied-helper launch uses the applied draft; failures preserve recoverable state |
| U02 Restore defaults | Proven game defaults plus named Gizmo defaults; Restore defaults stages values; preserve internal recovery backups | Luna 6 for extraction; Sol 6.1 for default provenance and reset semantics | Defaults reflect documented values; Undo is not mislabeled; unknown defaults have an explicit boundary |
| U03 Fullscreen | Implement the selected fullscreen backend and presentation/aspect policy | Sol 6.1 for native display/focus work; Luna 6 for selector/config wiring | Custom/preset rendering sizes, HUD/video proportions, focus/input and return to desktop work on the research copy |
| E01 Export chooser | Adaptive single/bulk dialog; remove toolbar PNG/DDS flags; expose current raw/PNG/compatible DDS behavior | Sol 6.1 for capability contract; Luna 6 for dialog and existing exporters | The chosen extension matches output bytes, and bulk selections report unsupported cases/related outputs |
| E02 JPEG and texture extensions | JPEG quality/alpha policy; supported DDS/mip extensions if separately established | Luna 6 for the agreed encoder integration; Sol review if codec semantics need it | Usable output, disclosed losses and original preservation choices |
| E03 Static model writer | Implement requested FBX and texture embedding/companions; retain GLB/glTF as optional planned writers | Sol 6.1 for writer/material/coordinate mapping; Luna 6 for proven file packaging | Importable mesh, correct materials and complete texture links in external software; missing references reported |
| U04 Keyboard/gamepad | Editable keyboard/gamepad action rows and input capture, staged until Apply; registry transaction captures, writes, verifies, and restores all 40 binding values | Luna for UI mechanics; Sol 6.1 for transaction and game-side verification | Keyboard transaction is implemented. Gamepad editor/auto-detect now include the screenshot's axis, POV, and button codes. Acceptance: verify physical controls and in-game response; confirm no partial writes and exact restoration on the disposable install. |
| U05 Engine switches/actions | Research one family at a time, then expose proven semantics | Luna 6 vocabulary collection; Sol 6.1 native semantics | Every available switch has a real enable/disable path; commands remain commands |
| U06 Starting inventory, later | Research candidate inventory words and item-ring slots from the supplied PC CE table and screenshots; the table names eight module-relative item fields and screenshots show a repeated `+0x10` pointer/Inventory-address pattern for eight items. These are read-only leads, not a proven grant mechanism. See [runtime memory notes](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md#additional-pc-table-and-gamecube-research-leads-2026-10-14). | Luna 6 catalog; Sol 6.1 grant/timing/progression research; Luna UI | Exact ownership/quantity/assignment behavior with documented recovery |
| U07 Cheats and memory-backed options | Build-matched research of title-screen codes, `ENABLE_CHEAT`, and the supplied PC table's `Health Value` at pointer root `PITFALL.exe+0x517034`, offset `0x638` (`Health Max` at `0x634`); prior samples had a null root and did not read health. The user screenshot also names candidate Global Slow/Super Slow/Fast Motion words at `0x8045D9A0/A4/A8`, all shown as zero. Verify addresses/build and field widths before any write. | Luna 6 for source/tool inventory; Sol 6.1 for exact-build runtime tracing and reversible writes | A feature reproduces on the exact PC executable, survives state changes as documented, and restores cleanly on the disposable copy |
| U08 Playable-character selection | Trace the Nicole code into the player appearance/actor path; test cutscenes and identify compatibility requirements before considering other characters | Luna 6 for asset/name inventory; Sol 6.1 for actor, rig, animation and runtime dispatch tracing | Nicole's behavior is measured in gameplay and a cutscene; any second character uses a proven compatible actor/rig mapping |
| R11 Wide-screen HUD positioning | Optional original / wide-corner HUD placement, separate from aspect/FOV and UI scale | Luna 6 for trace inventory; Sol 6.1 for HUD owner and transform research | Health and item displays align to true 4:3 and wide corners at tested aspect ratios, with the original layout recoverable |

U01 is the next recommended implementation stage. U03 and the export track can proceed independently after their dependencies are settled. Existing WAV/script/rig/level tasks supply additional export capabilities; do not create duplicate conversion systems or merge asset modding into V1 browsing/export.

Each stage gets a before/after report and a stop before the next. Do not run a broad test suite for layout or simple adjustments. For complex transactions, input mappings, fullscreen or model writers, agree targeted real-data/CLI and visual verification suitable to that stage; a successful build alone is not acceptance.

## References for implementation

- UI/launch: `src/Gizmo86.Desktop/MainWindow.axaml`, `MainWindow.axaml.cs`, `ViewModels/GameSettingsViewModel.cs`.
- Settings: `src/Gizmo86.Core/GameSettings/{AspyrGameSettingsWriter,GameSettingsVocabulary,DisplayShim,DisplayModes,GameInstallLocation,LargeAddressAwarePatch}.cs`; `native/d3d9proxy/`.
- Export: `src/Gizmo86.Core/Export/{ExportOptions,AssetExporter}.cs`; `Textures/Encoding/{PngWriter,DdsWriter}.cs`; model reader and its material relationships.
- Primary FBX references and current converter limitations: [EXPORT-FORMAT-RESEARCH.md](EXPORT-FORMAT-RESEARCH.md).
