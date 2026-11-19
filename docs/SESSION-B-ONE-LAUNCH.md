# Session B — consolidated one-launch verification

Updated 2026-10-23 with the user-reported gameplay results. The run groups the open checks into one Pitfall process on the selected disposable install. Level reloads inside the same process are allowed; do not exit/relaunch between sections. Record each result in the table while testing.

## Candidate and launch

- Target: D:\Games\Pitfall - TLE - disposable\Game, explicitly selected by the launch profile. The app's saved default pointed to D:\Games\Pitfall - TLE\Game, so the profile overrides it.
- The earlier FPS pass used `artifacts\research\fps-top-left-20261021\Gizmo86\Gizmo86.exe`. The 2026-10-21 run used the package at `artifacts\publish\Gizmo86\win-x64\Gizmo86.exe` and its CLI against the same disposable install; the installed game remains untouched.
- At the start of the run, CLI reported one Pitfall process, StClair selected, Normal (100%) speed, Crash Site (`0xEE8F6900`), and fresh XYZ `(-1.5907, 747.3477, -11.0410`). The existing keyboard/gamepad maps were read and left unchanged. The user later loaded the usual save and recorded the gameplay results below. The user confirmed baseline keyboard actions; the controller was disconnected, so gamepad response was not tested.
- Before changing any binding, run `control status` and save both labeled maps. With Pitfall closed, apply a sparse patch that changes one labeled keyboard action to an unused key and one gamepad action to an unused axis/button; then launch the session profile. After the gameplay checks, close Pitfall and restore those slots from the saved maps.
- The current run was launched once by applying `docs\session-b-one-launch.json` with `artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control apply docs\session-b-one-launch.json --launch`.
- Run controls first while the same save is loaded: confirm baseline keyboard actions, use Test full layout to check stick and D-pad directions, then test assigned gamepad actions in-game. Record the controller model/driver and which actions respond. The editor uses Pitfall's generic axis names and `Button 1`–`Button 20`; one controller run does not establish support for every family. Save `control status` before changing anything; if the game does not respond, record a compatibility finding rather than a pass.
- The FPS counter is enabled before launch because the D3D9 proxy reads it at startup. Confirm its top-left position, then observe menu/gameplay for 60 seconds. For the low-FPS report, compare the stationary lagging camera view, camera turned away, and lagging view again for 5–10 seconds each; record overlay FPS and CLI CPU/GPU samples for the same Pitfall process. There is a prior crash report; if the process crashes, capture the dump/log and stop this run rather than repeatedly relaunching.
- Load the usual save after the title/menu. Keep the same Pitfall process for the entire checklist. Reaching Shaman-specific events may depend on the save; mark inaccessible checks `N/R` rather than changing saves.

### Prepared candidate — 2026-10-23

The Windows x64 Desktop and CLI packages were rebuilt and published together for this test session. Desktop: `artifacts\publish\Gizmo86\win-x64\Gizmo86.exe` (230 files, 107.05 MB). CLI: `artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe` (194 files, 89.37 MB). The Desktop includes the latest timer pause-on-telemetry-loss, transition-safe idol sampling, managed gamepad capture reporting, signed axis capture labels, and an editable Menu Back binding that defaults to unbound. The sparse screenshot-layout patch validates successfully with the published CLI. Publishing completed successfully; neither application nor game was launched for this preparation. Recheck process state and helper ownership before applying settings; do not assume an older process or helper is still running.

## Next run — ordered test checklist

Use one Pitfall process on the disposable install. Keep results beside each item in the table below. Skip already accepted checks unless testing for regression.

### Before starting Pitfall

- [ ] Open the prepared Desktop build above and confirm it starts without an error. Keep only one Gizmo instance open.
- [ ] If testing controller support, connect the controller first. In Controls, run autodetect with a 20% deadzone; capture left/right sticks, D-pad, and buttons. Confirm the assignment labels are sensible, duplicates are marked red, and Apply becomes available. Save the current mappings so they can be restored.
- [ ] For a clean comparison, first save the `control status` binding maps, then validate and apply [`controller-layout-from-user-screenshot.json`](controller-layout-from-user-screenshot.json) while Pitfall is closed. It matches the user's earlier controller layout, sets **Look** to `(none)`, and unbinds keyboard Menu Back. If this controller differs from the screenshot's layout, use autodetect instead and verify the displayed `−/+` sign for every stick direction.
- [ ] Apply settings once, then confirm the displayed bindings persist after reopening the page. This addresses the prior greyed-out Apply report.
- [ ] Start the disposable game through Gizmo/CLI, not a second direct game instance. Load the usual save.

### In the same gameplay session

- [ ] **Baseline controls:** keyboard movement, jump, crouch/sneak, run/dash, roll, look-behind, attack, item navigation, and pause. Record keyboard key names exactly, especially arrows and Space/menu behavior.
- [ ] **Gamepad:** left stick, right stick if mapped, D-pad, jump, pause, and item navigation. Record controller model/driver and each working action. A single controller result is device-specific evidence, not proof for every controller family.
- [ ] **FPS and overlay:** confirm the counter stays at the top-left in gameplay and after one level transition. The view-dependent FPS investigation is parked for a later session.
- [ ] **Live telemetry:** move for about 10 seconds and confirm XYZ changes smoothly; enter another area and confirm `CurrentLevel` changes to its resolved name. Check that the coordinate update feels close to the requested 100 ms cadence.
- [ ] **Timers:** enable global timer and per-visit timing. Let each run for a measured interval, transition to another level, and confirm both pause during loading and resume afterward. Revisit a level and confirm it starts a new visit while earlier time and personal best remain. Disable/re-enable, clear, close/reopen Gizmo, and confirm the intended persistence behavior. Check millisecond display precision.
- [ ] **Idol count:** record Gizmo's count, collect a regular idol or a safe available idol reward, and confirm the count updates without a level reload. Compare with the game's HUD. If the known pickup cutscene hang starts, stop interacting and record it as a game issue rather than repeating the pickup.
- [ ] **Health/canteen HUD:** edit health and, if this save has a canteen, canteen amount; check immediate HUD refresh and after a level transition. Use one canteen charge if available. Record missing canteen as N/R.
- [ ] **Inventory Add/Remove:** test Canteen, Sling, Torch, Shield, Gas Mask, Raft, Pickaxes, and TNT where the save permits. For each, check add, remove, held/selected state, and the relevant use action. Do not mark ownership alone as proof that it is usable.
- [ ] **Four-slot limit:** fill the quick slots, add another owned item, hold the item-switch control and try each direction. Check whether the game exposes the fifth item after the progression gate; record the exact input and result. Test Stink Bombs only after the Gas Mask/progression requirement is met.
- [ ] **Ability toggles:** verify on/off behavior for Rising Strike, Smash Strike, Breakdance, Super Sling, Heroic Dash, Heroic Dive, and Power Gloves. Use the matching move once for each enabled ability. Check Stink Bombs separately from ability flags.
- [ ] **Speed:** compare Normal, Slow, Super Slow, Fast, and 400% then restore Normal. Do not exceed 700% in gameplay; earlier testing found higher values can invert movement.
- [ ] **Character change/persistence:** if convenient, switch between Harry and StClair, wait through the model refresh, then enter one area and return to the menu/save. Record model, animation, facing, feet, and whether selection persists. Focus on roster entries still marked broken in the main plan; skip known accepted models.
- [ ] **Native-style message:** show a short custom hint, compare it to the in-game “Use [A/D] to grab treasure!” prompt, then click/alt-tab while visible to check focus and click-through behavior.
- [ ] **After level transition:** recheck FPS, `CurrentLevel`, XYZ, idol count, health/canteen, selected character, item slots, and both timers.
- [ ] **Restore and close:** return speed and temporary toggles to their starting values, restore changed bindings, save the final CLI status/logs, then close the game and Gizmo normally.

### Gizmo-only checks (can be done before or after the gameplay run)

- [ ] Check borderless fullscreen on/off and confirm the selected display resolution is restored afterward.
- [ ] Check the speed slider permits the intended 10%–1000% range and presets; keep runtime values at or below the tested 700% ceiling.
- [ ] Export the global and per-level timer history to CSV; confirm latest visit and personal-best columns remain distinct.
- [ ] Open the Kanban and level-connections pages; confirm the board loads, status filters work, and user-supplied level links are visible.
- [ ] For file formats, preview/export checks are covered by the acceptance rows in `TEST-SESSION-PLAN.md`; do not spend the live gameplay session repeating accepted Bink, sound, rig, and animation preview checks.

### Not part of this run

- The angle-dependent performance diagnosis remains parked at the user's request.
- Reproducing the known idol cutscene hang is not a required test.
- Shadow replacement, level randomizer execution, item randomizer execution, shader injection, split-screen, developer console activation, and recompiling the game EXE have no runtime candidate ready to accept in this session.

### 2026-10-22 launch preparation

- The session profile validates and targets only D:\Games\Pitfall - TLE - disposable. It enables intro skip and the FPS counter, sets speed to Normal (100%), and is applied through the running Gizmo app.
- The packaged CLI initially received access denied on Gizmo's control pipe from the regular command session. A read-only elevated status call connected successfully; applying the profile then launched one disposable Pitfall process.
- Latest CLI status confirms gameRunning: true, StClair (retarget test), Normal (100%), and no pending settings. The current level is still waiting for a loaded level, so gameplay checks have not started.
- A direct start of the disposable game's executable previously failed with a Windows relocation error. Launching through Gizmo succeeded; no game files were changed.
- Next: load the usual save and continue this checklist in the same Pitfall process. Do not relaunch between sections.
## Single-launch order and live results

| Step | Check | State | Result / observation |
|---|---|---|---|
| 1 | FPS counter placement and live gameplay update | 🟢 | In this launch, it appeared at the top-left and updated with the changing view: 15 / 54 / 15 FPS. |
| 1a | View-dependent performance: lagging → turned-away → lagging camera; compare CPU/GPU | 🔴 | Confirmed 15 / 54 / 15 FPS in the same game process. On the lagging view, Pitfall thread 48896 was the busiest and GPU 3D averaged 24.7%. On the smooth view, GPU averaged 34.4%; the same game thread remained busiest, while the Gizmo desktop process used only 0.2 CPU-seconds during the 10.1-second sample. Device: Core i7-14700HX, 28 logical processors, 32 GB RAM. This confirms view-dependent slowdown. The capture does not include per-thread CPU time or sampled stacks, so it does not establish a saturated game core or isolate the game, driver, or D3D9 shim. A helper pass-through comparison is still needed.
| 1b | FPS counter across pause and one level/area transition | 🟢 | User approved the FPS counter on 2026-10-21. This is overall user acceptance, without additional automated pause/transition measurements. |
| 2 | Baseline movement gates before toggles: crouch/sneak, dash, run, roll, look-behind, attack, jump | 🟢 | User reports all expected baseline actions are available |
| 3 | Custom message: show an 8-second message, confirm it is click-through, alt-tab away/back, then clear it | 🔴 | Visible, but its drawn panel does not match the game tutorial prompt style. Click-through/focus behavior remains unconfirmed. Preserve this panel style for a separate future notice use. |
| 4 | Edit current/max health and canteen; confirm the HUD refreshes immediately | 🔴 | Helper log confirms 9/10 health write. The user confirms the detached center pip is health UI; the regular HUD showed 9/10 only near level exit. The old helper called LifeMeter slot 67 with a null provider and still claimed success. The next candidate skips that call and reports refresh unavailable. No canteen in this save, so canteen use is N/R. |
| 5 | Set idol count, collect a regular and golden idol if present, make one Shaman purchase if reachable; record stored count and HUD after each | 🟡 | 2026-10-22: user reports an idol pickup of +5 when the count was 1. The game then became stuck in a cutscene (reported as a known old bug). No stable post-pickup counter read was captured, so Gizmo HUD refresh and stored-count agreement remain unverified. |
| 6 | Add/remove Canteen; select/use, remove while selected, inspect wheel | ⚪ | Pending |
| 7 | Add/remove Sling; select/use, remove while selected, inspect wheel | ⚪ | Pending |
| 8 | Add/remove Torch; select/use, remove while selected, inspect wheel | ⚪ | Pending |
| 9 | Add/remove Shield; equip/use only if available in the current area, then remove | ⚪ | Pending |
| 10 | Add/remove Gas Mask; equip if available, then remove | ⚪ | Pending |
| 11 | Add/remove Raft; inspect wheel; use only at a valid water interaction | ⚪ | Pending |
| 12 | Add/remove Pickaxes; inspect wheel; test a relevant interaction if available | ⚪ | Pending |
| 13 | Add/remove TNT; inspect wheel; use only in a safe, relevant location | ⚪ | Pending |
| 14 | Fill all four quick slots, add one more item, verify owned-without-slot; assign/remove through game UI | ⚪ | Pending |
| 15 | Test move toggles: Rising Strike, Smash Strike, Breakdance, Super Sling, Heroic Dash, Heroic Dive, Power Gloves; verify each on and off | ⚪ | Rising/Smash were accepted earlier; remaining checks pending |
| 16 | Stink Bombs: grant/equip Gas Mask and any required fifth-slot progression, then test the cheat and manual code | ⚪ | Pending; do not mark the flag alone as a pass |
| 17 | Speed: Normal, Slow, Super Slow, Fast, custom 400%; restore Normal; use a level reload where required | ⚪ | Preset and 4× checks passed previously; repeat in the same process |
| 18 | Character sweep: Harry, Nicole, Micah, StClair; then Leech, Mole, Bittenbinder, Native Chief, Pusca, Explorers, Graham, Shaman, Native Villager and masked Native variants | ⚪ | Pending per-model results; skip only a choice blocked by Gizmo's exact-build validation |
| 19 | StClair face aliases: neutral pose and one expression; check feet/facing during idle and movement | 🟢 | Accepted 2026-10-21: user confirms the face rig is present, with some expected deformation. This acceptance covers facial transfer; it does not establish perfect expressions or additional feet/facing checks. |
| 20 | After one level/area transition: recheck selected model, item ownership/quick slots, health/canteen, message overlay, and FPS | ⚪ | Pending |
| 21 | Keyboard/gamepad: baseline response and binding support | 🔴 | 2026-10-23: the user confirms Space no longer triggers Menu Back and Enter confirms menu choices. Keyboard slot k0_17 is labeled Menu Back and defaults to unbound. Pause and Menu Back may share a key; this pair is not red. Other duplicate keys are warning-only, and control-only edits save when Launch is clicked. Runtime acceptance of shared-key behavior remains pending. Gamepad result (user report, 2026-10-23): left-stick movement and camera movement, Run, Punch/Strike, and Pause work; Item Up/Down/Left/Right do not; dedicated Gamepad Camera Left/Camera Right actions do not, even though joystick camera movement works. Overall gamepad support is incomplete. The view-lock/focus-regain investigation is parked per user request. The 20% detection deadzone only affects auto-detect, not runtime behavior. |
| 22 | Read CurrentLevel and Harry XYZ telemetry | 🟡 | CurrentLevel remained Crash Site. CLI position changed from (-1.558, 747.362, -11.041) at the earlier sample to (3.117, 663.005, -8.737) after the user walked. This shows the values update, but CLI reports positionRuntimeValidated=false; compare with a known in-game movement before treating the coordinates as verified. |
| 23 | Enable global timer and level visits; let a known interval pass, then change levels | 🟡 | 2026-10-22: Crash Site visit 4 froze at 00:03:34.23. Transition to Jungle Canyon created visit 5; its split and global timer both advanced by 00:00:48.90 between samples. Returning to Crash Site created visit 6 at 00:00:13.26 instead of resuming visit 4. A later snapshot while the user reported the cutscene hang showed visit 6 at 00:01:25.88 and global elapsed 00:06:54.42. Level detection, new visits, and advancement work. 2026-10-23 source change now pauses immediately on a failed telemetry sample and accrues through that detection point; loading pause/resume and split accuracy still need a fresh runtime check. |
| 24 | Return to a level already visited, then test each timer control and persistence | 🟡 | Returning to Crash Site created visit 6; the earlier 00:03:34.23 visit stayed intact and the stored personal best remained 00:03:34.23. 2026-10-23 source change also finalizes the positive duration of a same-level visit when it is not resumed after the grace interval. Timer enable/disable controls, app restart persistence, and separate clear behavior remain untested. |

## Custom message commands

Run these from the repository root while Gizmo and Pitfall are open:

```powershell
artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control message 'Press [space] rapidly to swim fast!' 8
artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control clear-message
```

## Out of scope for a gameplay pass

- Player-shadow replacement is still research-only; there is no replacement implementation to accept yet. Record appearance if useful, but do not score it as a pass/fail feature test.
- Built-in QuickData hint mapping is unresolved. The custom-message overlay is the runtime check for user-written messages.

References: [runtime plan/history](TEST-SESSION-PLAN.md), [custom messages](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md), [item grants](RUNTIME-U06-INVENTORY.md), [ability flags](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), [roster](RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md), [retargeting](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md).
