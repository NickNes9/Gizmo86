# Gizmo 86 settings reorganization proposal

Planning only, based on current source and `docs/LAUNCHER-PLAN.md` / `docs/RUNTIME-ASPECT-FOV.md` read on 2026-10-06. Windows x64 application; original game and research collection preserved. No implementation, build, launch or tests performed. Incorporate into `docs/SETTINGS-AND-EXPORT-PLAN.md`; report one approved stage and stop before the next.

## Proposed interface

Move **Launch Pitfall** into a persistent header at the top right of the entire main window, outside the tab content. Reuse the existing launch command through the main window's settings view model. It should launch the last successfully applied settings; while edits are pending, disable Launch with a short “Apply settings before launching” message. Launch must not silently install a helper or apply pending edits.

Arrange Game Settings by function:

1. **Display:** one Resolution picker containing presets, Current desktop size and Custom; Custom exposes width and height. Remove the competing original-game resolution picker. Show Windowed / Fullscreen as a separate mode choice. Fullscreen remains unavailable until its specific mode is implemented and accepted. Explain next-launch behavior. Resolve the original five registry resolution indexes internally; never store a custom width as a registry index.
2. **Graphics:** one copy of each of the seven proven toggles (anti-aliasing, detailed shadows, high-resolution water, fog, particles, high-quality models, distance clipping). Place the 1–100 distance slider directly under distance clipping; its enabled state and explanation follow the pending clipping checkbox immediately.
3. **Video:** preserve Fit / Crop / Stretch and their current descriptions. Fit is the accepted whole-frame mode; Crop and Stretch still need their separate visual acceptance. Do not describe this selector as a solved policy for startup still images.
4. **Controls:** keyboard and gamepad action rows become editable only as slot-to-action mappings, input value encoding and write/readback behavior are established. Show unknown rows as unavailable with a brief reason; raw registry values may remain in expandable detail.
5. **Engine options:** expose switches only for verified persistent state with an enable and disable path. A named action may instead be a momentary command, input binding or unavailable entry. The existing names are not a list of Boolean settings.
6. **Memory:** keep the existing status and reversible 4 GB capability. Use an explicit pending enable/disable choice if it is included in unified Apply; never make restoring ordinary settings silently restore an executable backup.
7. Bottom action row: **Apply settings** and **Restore defaults**, with one outcome/status area. No per-section Apply buttons and no Undo button.

The requested resolution Apply is this single Apply settings action: presets/custom resolution, graphics, video and supported additional options are committed together.

## Pending and applied settings

Maintain a mutable pending model and a separately held last successful applied snapshot. Editing, opening the page, reading settings and refreshing display labels must perform no writes. A dirty flag enables Apply. Refresh must not discard pending edits. After successful application, replace the applied snapshot and show any restart requirement.

Current setters violate this flow: `SelectedMode` / `SelectedVideoScalingMode` invoke config writes and `ModernGraphicsEnabled` installs/removes files immediately. `LoadSettings()` reconstructs checkbox rows, so the current graphics Apply can also lose other unsaved values. Remove those side effects when introducing the draft model.

Use a Core coordinator for unified application, rather than invoking the current view-model apply methods in a chain:

1. Validate the whole draft, supported build/target, custom dimensions, capability gates and required backups before any write. Block executable/helper changes while the game is running.
2. Capture the exact pre-Apply registry values and owned helper/config identities, plus executable state only when Memory changes. Prepare desired helper configuration in a temporary owned location.
3. Commit owned helper/config, then supported registry settings, then the executable memory flag only when explicitly changed. Registry graphics writes retain all unknown bits. Read back the actual fields after each operation.
4. On failure restore completed steps in reverse order using this Apply's snapshot. Report complete rollback or remaining partial state; retain failed rollback material and do not report success. Publish applied state only after all required writes succeed.

Ownership/rollback are prerequisites for this shared action because `DisplayShim.Install()` currently overwrites `d3d9.dll`, and `Remove()` deletes by filename. Refuse foreign or changed helpers and never delete them during defaults restoration. Target validation must preserve the installed source boundary, including links resolving to it.

One directly relevant bug must be fixed with this work: `AspyrGameSettingsWriter.Verify()` currently compares every field other than `options` to `ResolutionIndex`, including `distance`. A unified Apply must verify distance against `Snapshot.Distance`; otherwise valid distance writes may be reported as failures.

## Restore defaults is distinct from backup restoration

`AspyrGameSettingsWriter.Restore()` restores values saved before this session's first write. This is Undo semantics, not original defaults, so it cannot simply be relabeled.

Define defaults with provenance for each field. Current installed values (including observed distance 50), helper parser defaults, last applied values and session backups are different things. Identify original game defaults from its configuration/reset initialization or controlled disposable first-run evidence before claiming them. Maintain explicitly named Gizmo defaults for Gizmo-owned choices (for example accepted Video Fit); do not imply these are original game defaults.

Restore defaults changes the pending draft, followed by the same Apply settings operation. Unsupported or unproven fields remain unchanged and the UI must explain the scope. Keep recovery backups internally or in a separate recovery flow; they are not a replacement for defaults. Memory restore requires its own proven default/capability semantics, not an arbitrary EXE replacement.

## Ordered stages and acceptance

| Stage | Deliverable and source files | Acceptance before moving on |
| --- | --- | --- |
| S01 Functional layout | `MainWindow.axaml`, its existing view-model binding path, `GameSettingsViewModel.cs`: persistent global Launch; functional sections; single resolution control; single graphics list; retained Video and Memory; one bottom action row. | User reviews the arrangement and confirms every requested control appears once. No tests for this simple layout adjustment unless requested. |
| S02 Pending state and unified Apply | `GameSettingsViewModel.cs`; new Core draft/coordinator; `AspyrGameSettingsWriter.cs`, `DisplayShim.cs`, `DisplayModes.cs`, `GameInstallLocation.cs`; optional `LargeAddressAwarePatch.cs` integration. Add custom sizes, remove setter writes, ownership/recovery, correct distance readback, launch applied state. | Editing causes no game/registry writes; one Apply accurately commits its supported scope; failure cannot masquerade as success; original protected installation remains unchanged. Focused verification is warranted here because this is a transaction change, using disposable state and user-approved validation. |
| S03 Proven defaults | `GameSettingsVocabulary.cs`, coordinator/draft, settings UI and a bounded research document. Establish original defaults and Gizmo defaults separately. | Restore defaults stages documented values; Apply uses the same path; backup restore is never labeled defaults. Stop and report any field whose true default remains unknown. |
| S04 Fullscreen | `DisplayShim.cs`, `DisplayModes.cs`, native display bridge only if research requires it; bounded mode evidence. Define whether Fullscreen is borderless or exclusive before implementation. | Selected dimensions, focus/input, camera/UI/video behavior and desktop return accepted on the disposable copy. Only windowed is currently accepted. |
| S05 Editable controls | `GameSettingsVocabulary.cs`, `AspyrGameSettingsStore.cs` / writer, settings view model/UI; bounded action and key/button mapping evidence. | Proven actions show meaningful keyboard/gamepad assignments; changes read back correctly and operate in the game; unknown slots stay unavailable. |
| S06 Engine option semantics | Vocabulary plus a Core/runtime adapter only for the proven execution path, UI and documented per-option evidence. | Each exposed switch has identified state, enable/disable behavior, timing and recovery. Commands and input actions retain their actual semantics. No speculative switch for each engine name. |
| Later: starting inventory | Research first, then a dedicated inventory model/UI/runtime adapter if a supported route is demonstrated. | Establish the actual equipment catalog (sling, canteen, TNT and others), ownership flags, quantities, new-game application point, progression dependencies and quick-item slots. Confirm whether this changes a new-game starting loadout, runtime inventory or saves before implementing it. Quick-item cycle action names alone do not prove assignment or granting equipment. |

The seven graphics toggles are unrelated to the requested later equipment count. Starting inventory does not authorize destructive save edits or arbitrary equipment unlocks.

## Evidence boundaries

- `MainWindow.axaml` currently duplicates anti-aliasing/shadows/water above a seven-row list, has multiple Apply actions and puts Launch inside Modern graphics.
- `GameSettingsVocabulary.cs` marks all seven graphics bits writable. Keyboard and gamepad each have twenty raw slots; their action semantics remain unestablished in this interface. Engine action ordinals remain null.
- `DisplayShim.RenderConfig()` hardcodes `windowed=1`; full-screen is not currently selectable. `DisplayModes` lists presets and can represent custom values internally, but current UI lacks custom entry.
- World, book/text, HUD and whole-frame Video Fit have user acceptance in the current runtime research documents. Menu underline and startup still image remain open; no promise to resolve them is added by this settings arrangement.
- Current launcher source exists. Older roadmap statements saying there is no launch path must be superseded rather than copied into the new plan.
