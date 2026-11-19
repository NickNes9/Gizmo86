# Gizmo86 program review and execution plan — 2026-11-17

Start from the current PC source. Preserve existing work and game files. Keep source verification, packaged builds, and in-game acceptance separate.

| Order | Area | Next action | Completion evidence |
| --- | --- | --- | --- |
| 1 | Gameplay statistics | Fix the Statistics panel to keep the last observed run visible after Pitfall closes, start fresh when another run attaches, and keep the displayed totals scoped to one run. Review how the panel explains what is captured. | Source change plus coverage of the run handoff; live event capture remains a separate check. |
| 2 | Max health and inventory HUD | Review current refresh paths against the November 16 report. Use max-health-only changes and fifth-item unlock followed by removal of the last item as separate reproduction cases. Check Stink Bomb defaults separately from actual ownership. | The HUD updates live with no misplaced pips, and the wheel hides after the last item is removed. |
| 3 | Custom messages | Compare the existing overlay to the native prompt reference. Track font, box texture, placement, and fade as separate checks. | A side-by-side gameplay check against a native prompt. |
| 4 | PC assets | Retain the validated ARC preview/raw export, font atlas, QuickData, and static FBX paths. Use failures from specific assets to drive further work. | Representative assets render and export through Gizmo. A smoke pass is not proof of every format variant. |
| 5 | Performance and graphics | Keep the stable 60 FPS profile as the reference. Compare any higher cap, alternate renderer, or debug rendering option on the same save and camera views. | Measured FPS and stable input, startup, HUD, and area transitions. |
| 6 | Gravity and other runtime tools | Keep object gravity separate from player gravity and game speed. Treat free camera, collision overlays, and prototype debug features as candidates until their behavior is verified on PC. | Each supported control has a reversible change and a known baseline. |

## First implementation pass

The November 16 checklist reported no visible statistics. Current code also clears the displayed ledger on process exit, even when the run was saved successfully. Correct that lifecycle issue first. This does not establish why the reported run had no observations, and it does not confirm any new combat or survival counters.

## Execution log

- Statistics: source now displays one run at a time, retains the latest run while Pitfall is closed and Gizmo stays open, and starts a separate ledger on the next attach. The status response uses the same run ID and observations as the panel. CSV remains an export of all saved and pending runs. This change does not add combat, movement, or item-use counters.
- Next statistics check: take one sustained point of damage, then raise the idol balance during the same loaded level. Verify both categories in Statistics, close Pitfall, verify the same counts remain, then relaunch and verify an empty current run. A max-health-only edit, walking, and jumps are negative controls. Baselines reset on failed reads or a level transition.
- HUD triage: the current source already removes the legacy Stink Bomb toggle and routes its ownership through Add/Remove. The inventory source also contains an empty-wheel correction that still needs a live check. See [inventory findings](INVENTORY-PRIORITY-FIX-2026-11-16.md). Max-health redraw diagnostics are in [LifeMeter render groups](HEALTH-RENDER-GROUPS-2026-11-16.md); a verified native rebuild call is still missing.

- Build checkpoint: the desktop project compiled with zero warnings and errors. No release package was created and Pitfall was not launched.
- Next HUD check: from 5/5, set only maximum to 6; then change current health by one point; then reduce maximum to 3. Record the HUD position, lit and unlit pip count, frame width, and the LifeMeter render-group diagnostics at each step. Separately, acquire five ordinary items, remove them all, and check both the selector input and visible wheel before any level change. Check Stink Bomb Add/Remove with no launch override.
- Native prompt: printable ASCII glyph positions are supported by the PC atlas, as documented in [font reconstruction](FONT-RECONSTRUCTION-RESEARCH.md). The tutorial prompt's plaque material, text metrics in the runtime, and fade still need verification. Use the treasure prompt reference; the Crash Site plaque is a separate UI element.
- PC ARC: the [coverage census](formats/pc-arc-coverage.md) distinguishes raw export from full decoding. Prioritize examples with missing material bindings, compact model records, or impractically large combined animation exports. The November 16 smoke pass did not establish complete format coverage.
- Graphics and debug: keep the validated 60 FPS setup as the comparison profile. Test the existing opt-in free camera separately for input overlap and clean exit. [Bounds-tree analysis](research/PC-BOUND-TREE-DEBUG-VISUALIZATION-2026-11-17.md), based on DaveUltra's Ghidra project, supports broadphase boxes, not exact collision shapes. Keep player gravity separate from object gravity until a player-specific control is verified.

### HUD follow-up

The source already contains a maximum-change correction: it marks the game's own LifeMeter layout dirty before the native tick sees a new maximum. That is independent of the read-only snapshot request. The existing wheel guards cover both the gameplay inventory mapping and the selector menu. Verified all four vtable targets and the 254-byte tick, 20-byte getter, and two 16-byte render signatures against the preserved PC module (SHA-256 5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909). This verifies the hook identities on that module only.

The amount controls now describe the snapshot accurately and no longer claim the game was untouched after an unverified write. A successful readback proves the values, not the pip placement, holder width, or wheel visibility. The next run needs the actual HUD and the helper log (look for "LifeMeter max-only native tick completed" and "inventory wheel empty guard installed").

### Native message follow-up

The script call behind gameplay hints reaches EMainGame's DialogStrings queue, while the separate hint-card menu resolves the Pitfall Harry font directly. The [message trace](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md#gameplay-hint-path-separated-from-the-hint-card-menu---2026-11-17) records both paths and their sources. Follow the gameplay dialog event to its renderer for the actual plaque, font, position, and fade; the overlay style has not changed.

The follow-up trace reached the gameplay dialog renderer and resolved the main art decisions: Pitfall Harry font and the full `book_card` plaque texture, horizontal centering, mode-3 bottom placement based on 0.925 of viewport height, and a 0.65 plaque opacity multiplier. See [the renderer evidence](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md#gameplay-plaque-and-font-identified---2026-11-17). This supersedes the earlier missing-material finding and gives the overlay implementation a concrete asset and layout target.

Custom message art is now integrated in the Desktop source using the selected PC install, with an explicit standard notice fallback. Build: zero warnings and errors. [Native style and acceptance steps](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md#pc-hint-style-implemented---2026-11-17). Visual comparison in Pitfall is pending.

### PC asset follow-up

A fresh census identified 111 material IDs that intentionally have no base texture; none of the surveyed model material IDs has a broken nonzero base link. Files and FBX diagnostics now report these correctly, and the viewport hides the separately named `occluder` helper by default. Verified with an updated `a01` export and comparison against the published CLI: five false warnings removed, all exported geometry and textures preserved. See the [material audit](formats/pc-arc-coverage.md#pc-model-material-audit---2026-11-17) for the existing Assimp count discrepancy and remaining format gaps.

The `a01` importer discrepancy is resolved: FBX now omits the UV layer on parts without a complete UV array. Assimp imports all 1,250 meshes and 28,586 triangles, including 110 meshes that were skipped before. Raw bytes and 48 texture sidecars are unchanged. [Export evidence](formats/pc-arc-coverage.md#fbx-import-of-geometry-without-uvs---2026-11-17).

### Combined runtime candidate

`artifacts/candidate-builds/program-review-20261117-r1/Desktop/Gizmo86.exe` is the current local acceptance build. Its [checklist](ui/program-review-checklist-2026-11-17.html) is also packaged beside the EXE. Publish assembled a self-contained Desktop and CLI; the staged helper matches the freshly built i386 binary with Direct3DCreate9 and Direct3DCreate9Ex exports. No published folder was replaced.

The disposable game's existing config shows native D3D9 (experiment sidecar absent), 60 FPS, VSync on, and the accepted modern HUD replay configuration. The candidate was not installed into Pitfall or run in gameplay in this checkpoint. Use the slow/smooth/slow camera comparison before any cheats or optional gravity check. Free camera and debug graphics need a separate comparison launch; do not interpret the first run as proof of higher refresh rate support.

### Runtime debug source follow-up

Found and corrected the free camera signature mismatch against the preserved PC module. The corrected calls target the original matrix routine, activation requires a valid loaded level, and exiting/changing the world restores the follow camera. The disposable executable matches the helper's fingerprint; see [debug evidence](IN-GAME-DEBUG-RENDERING.md#free-camera-signature-and-level-lifetime---2026-11-17). Live object-gravity changes now clear the old mode before setting the new one, and rollback reverses the actual write order. This avoids deliberately enabling both flags during a switch; it does not prove how an already spawned prop responds. Desktop and native helper compiled. These updates follow the r1 package and still need a combined build and gameplay verification.

### r2 candidate and startup checkpoint - 2026-11-18

The latest candidate is `artifacts/candidate-builds/program-review-20261117-r2/Desktop/Gizmo86.exe`. The packaged [r2 checklist](ui/program-review-checklist-2026-11-17-r2.html) includes the baseline and a separate free camera/debug launch. The package manifest lists 427 files and the installed helper payload matched the newly built i386 output. The root launcher opened a responsive desktop window, the CLI status pipe responded with "Gizmo control is ready," and the window closed normally. That measured startup used the default stock selection and did not start Pitfall.

Prepared an independent launch copy at `C:/Users/Nick/Documents/ChatGPT/Personal Projects/gizmo86-runtime-test-20261118` with copied data, save and the fingerprinted disposable executable; the old helper and config were intentionally omitted. Its `baseline.json` requests 1366×768, native D3D9, Modern HUD, 60 FPS, VSync on, and Normal object gravity. The first automated game launch attempt did not observe the desktop window within its deadline, and the retry stopped when an instance was detected. There is no fresh game log in the copy, so title startup and gameplay are still unverified. Use the isolated selection explicitly before requesting a game launch; do not test against the default stock install.

### r2 gameplay acceptance - 2026-11-18

User report for r2, exported 2026-11-18T17:40:33.172Z:

- Accepted: PC model preview and FBX, safe launch, 60 FPS and widescreen HUD baseline, CurrentLevel/XYZ, Pitfall-style message (works great), and the reported controls check. Gamepad participation was not specified. These checks are complete for that candidate and should be excluded from future checklists unless a later change specifically affects them.
- Open: health HUD remains stale on value edits; free camera works but left/right are inverted and movement is too fast. Inventory, Statistics, object gravity and clean exit/log were unmarked.
- Free camera follow-up source: corrected horizontal movement and turn directions, reduced normal and Shift translation speeds from 250/1000 to 25/100, and added a live toggle in Gizmo. The launch option loads the matching helper first; the button changes camera mode during gameplay without a further restart.
- Health follow-up: PC QuickData `ui` contains `store.health` and `store.health.buy`. DaveUltra's Ghidra index led to `EPauseMain_Message`; the preserved PC module shows maximum increment at `0x52E36B`, a progression-state update at `0x52E39B`, and current health filled to max at `0x52E3B2`. The branch then calls additional routines. The script's separate MaxLife setter similarly sets both numbers. Neither observation proves what rebuilds or repositions the HUD, and the shop transaction is not a pure refresh. Next evidence needed: distinguish the fill/current-value change from the shop's holder/pip refresh in a before/after observation, without replaying the transaction.

The Ghidra index identifies the purchase branch's surrounding calls as a recursive UI-node flag change on a pause-menu child before the increment, then treasure exchange and marking the Shaman as collected after it. None is yet proven to be a player LifeMeter rebuild. The Desktop and 32-bit helper compiled with the camera changes; r2 does not contain them.

**Next checklist scope:** health purchase comparison and any resulting HUD fix; changed free camera directions, translation speed and live button; previously unmarked inventory, Statistics, object gravity, and exit/log only as needed. Do not carry the six accepted r2 checks into the next run.

### Live Graphics switches - 2026-11-18

The Graphics checkboxes now send per-game live requests and report pending or unavailable states from the matching helper. Wireframe restores the game's last requested fill mode on disable. Trigger volumes restore the prior game flag. The bounds overlay stops drawing and stops sampling instances while disabled. Free camera can be enabled during a loaded level with no advance opt-in; unchecking or changing areas restores follow view. The hotkey works after the camera hook has been installed by the first live activation. These settings are for the current game session.

Verification for the new build is limited to the changed Graphics controls. In the same supported PC gameplay session, turn each switch on and back off, one at a time. Check solid rendering returns, trigger outlines vanish, red bounds vanish, and the follow camera returns. Check free camera horizontal movement and the new slower speed once while active. Skip a trigger check when no trigger is visible. Previously accepted r2 features stay accepted and are outside this check.
