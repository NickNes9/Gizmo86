# Session B — consolidated one-launch verification

Updated 2026-10-21. This run groups the open gameplay checks into one Pitfall process on the selected disposable install. Level reloads inside the same process are allowed; do not exit/relaunch between sections. Record each result in the table while testing.

## Candidate and launch

- Target: D:\Games\Pitfall - TLE - disposable\Game, explicitly selected by the launch profile. The app's saved default pointed to D:\Games\Pitfall - TLE\Game, so the profile overrides it.
- This test used the isolated candidate at artifacts\research\fps-top-left-20261021\Gizmo86\Gizmo86.exe. The user has since closed Pitfall and Gizmo. It contains the top-left FPS counter and the updated HUD provider guard. Remaining live checks need one new Gizmo/Pitfall launch.
- Start that candidate with its root `Gizmo86.exe`, then check the current CLI at `artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control status`.
- Before changing any binding, run `control status` and save both labeled maps. With Pitfall closed, apply a sparse patch that changes one labeled keyboard action to an unused key and one gamepad action to an unused button; then launch the session profile. After the gameplay checks, close Pitfall and restore those slots from the saved maps.
- Apply `docs\session-b-one-launch.json` and launch once with `artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control apply docs\session-b-one-launch.json --launch`.
- The FPS counter is enabled before launch because the D3D9 proxy reads it at startup. Confirm its top-left position, then observe menu/gameplay for 60 seconds. For the low-FPS report, compare the stationary lagging camera view, camera turned away, and lagging view again for 5–10 seconds each; record overlay FPS and CLI CPU/GPU samples for the same Pitfall process. There is a prior crash report; if the process crashes, capture the dump/log and stop this run rather than repeatedly relaunching.
- Load the usual save after the title/menu. Keep the same Pitfall process for the entire checklist. Reaching Shaman-specific events may depend on the save; mark inaccessible checks `N/R` rather than changing saves.

## Single-launch order and live results

| Step | Check | State | Result / observation |
|---|---|---|---|
| 1 | FPS counter placement and live gameplay update | 🟢 | In this launch, it appeared at the top-left and updated with the changing view: 15 / 54 / 15 FPS. |
| 1a | View-dependent performance: lagging → turned-away → lagging camera; compare CPU/GPU | 🔴 | Confirmed 15 / 54 / 15 FPS in the same game process. On the lagging view, Pitfall thread 48896 was the busiest and GPU 3D averaged 24.7%. On the smooth view, GPU averaged 34.4%; the same game thread remained busiest, while the Gizmo desktop process used only 0.2 CPU-seconds during the 10.1-second sample. Device: Core i7-14700HX, 28 logical processors, 32 GB RAM. This points to view-dependent work on the Pitfall CPU path, not whole-device or Gizmo desktop saturation. The in-process D3D9 shim and its hooks still need a pass-through comparison.
| 1b | FPS counter across pause and one level/area transition | ⚪ | Pending for the next launch. |
| 2 | Baseline movement gates before toggles: crouch/sneak, dash, run, roll, look-behind, attack, jump | 🟢 | User reports all expected baseline actions are available |
| 3 | Custom message: show an 8-second message, confirm it is click-through, alt-tab away/back, then clear it | 🔴 | Visible, but its drawn panel does not match the game tutorial prompt style. Click-through/focus behavior remains unconfirmed. Preserve this panel style for a separate future notice use. |
| 4 | Edit current/max health and canteen; confirm the HUD refreshes immediately | 🔴 | Helper log confirms 9/10 health write. The user confirms the detached center pip is health UI; the regular HUD showed 9/10 only near level exit. The old helper called LifeMeter slot 67 with a null provider and still claimed success. The next candidate skips that call and reports refresh unavailable. No canteen in this save, so canteen use is N/R. |
| 5 | Set idol count, collect a regular and golden idol if present, make one Shaman purchase if reachable; record stored count and HUD after each | ⚪ | Pending live refresh/purchase evidence; inaccessible vendor = N/R |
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
| 19 | StClair face aliases: neutral pose and one expression; check feet/facing during idle and movement | ⚪ | Source packet test passed earlier; live expression check pending |
| 20 | After one level/area transition: recheck selected model, item ownership/quick slots, health/canteen, message overlay, and FPS | ⚪ | Pending |
| 21 | Keyboard/gamepad: test one harmless sparse remap in each map from saved `control status` values; verify both in this run, then restore after closing Pitfall | 🔵 | CLI patch and readback are implemented; response and persistence remain pending |
| 22 | Read `control status` while standing, after walking, and after two area changes; compare CurrentLevel CRC and XYZ | 🔵 | The app now samples once per second and exposes a freshness-tagged level/position snapshot. Confirm coordinates track movement and the CRC changes on transitions; use `control telemetry read` for an immediate snapshot if needed. |
| 23 | Enable global timer and level visits; let a known interval pass, then change levels | ⚪ | Confirm global time pauses during loading and resumes after a loaded level is detected. Confirm the split records the friendly level name and freezes after leaving. The freshness window is 3 seconds, so note any load time counted. |
| 24 | Return to a level already visited, then test each timer control and persistence | ⚪ | Return must append a new zero-based visit without changing the first. Disable global while splits run, then disable splits while global runs. Close and reopen Gizmo with Pitfall closed to verify saved totals/history; clear each separately and confirm the other remains. |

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
