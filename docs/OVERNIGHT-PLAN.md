# Gizmo86 overnight plan

Updated 2026-10-23 after Session C. Tracks the user-requested roster, controls, messages, FPS, live item work, and the reopened performance, threading, and executable-architecture investigations. Status separates accepted runtime behavior from implemented features that still need a gameplay check.

## Done or accepted

- 🟡 Current-health edits and Canteen use update immediately. Maximum-health edits remain stale; rebuilding the meter puts bars at screen center. User reports 1/1 is not achievable. The helper briefly read 1/1 and later 1/2, so persistence/game clamping is unresolved. See [health HUD trace](RUNTIME-HUD-TRACE.md#health-maximum-edit-and-detached-bars-2026-10-23).
- 🟢 StClair retarget baseline is accepted with a tiny residual height/jump difference. Keep pelvis anchoring, current roll, crouch, and ledge behavior as the baseline.
- 🟢 Eleven built-in keyboard cheat codes, Hyperpunch, Bottomless Canteen, Pitfall 1/2, speed presets/custom values through 700%, and character persistence have reported passes.
- 🟡 Keyboard menu behavior is accepted: Space no longer triggers Back, and Enter confirms choices. The click-to-capture editor and control-only save path are implemented. Gamepad gameplay remains incomplete: the user reports left-stick movement/view and Pause work, while item directions and dedicated camera-left/right do not. See [binding findings](RUNTIME-U04-BINDINGS.md).
- 🟢 The optional FPS overlay was approved on 2026-10-21. Its camera-angle performance investigation is active and awaits a matched helper pass-through capture.

## Implemented in this pass

- 🟡 Gamepad binding editing mirrors the keyboard editor and uses the existing captured registry transaction. Codes 1–10 map to the screenshot's axis list, 11–30 to buttons 1–20, 0 to none, and −1 to unbound. The Controls page offers all those inputs; `control status` returns labeled values, and sparse JSON patches edit labeled slots. In-game response remains unverified; compatibility across controller/driver families remains an acceptance item.
- 🟡 The Controls page has controller-neutral DirectInput auto-detect for axes, cardinal POV/D-pad directions, and buttons. Choose a device, move or press each prompted control, review the staged mappings, then Apply. Cancel or unsupported inputs leave mappings unchanged. The full-layout monitor also shows axes and POV; physical controls and Pitfall response still need acceptance.
- 🟡 Custom gameplay messages are available through the CLI control pipe: `control message <text> [seconds]` queues a bounded message over the selected Pitfall window; `clear-message` removes it. The user saw the overlay, but its panel does not match the native tutorial prompt. Focus and input pass-through remain unconfirmed; preserve this draw style for another notice use.
- 🟡 The eight source-mapped item grants/removals now have CLI routes: `control inventory read`, `add <item-id>`, and `remove <item-id>`. Desktop and CLI builds pass; game usability and save/transition behavior remain unverified.
- 🟢 Project Kanban migrated to the [G86 Jira board](https://nicknes.atlassian.net/secure/RapidBoard.jspa?rapidView=34); the local HTML board was removed on 2026-11-04.
- 🟢 StClair's native-rig runtime profile includes ten source-name aliases for its weighted face joints. The user confirmed the face transfer is present in-game with some expected deformation; accept this baseline and reopen only for a specific facial defect. No further face test is needed for this closeout.
- 🟢 Session C: startup/FPS, keyboard menu, CurrentLevel/XYZ telemetry, global and per-level timers, Gizmo idol counter, custom-message visibility, and timer CSV were reported passing. Canteen meter refresh passed after one charge. The empty-inventory HUD was accepted after grant → remove final item → grant again. See [Session C results](SESSION-C-ONE-LAUNCH.md).
- 🟡 Read-only Developer Tools telemetry is implemented and built; UI/runtime acceptance remains open. The level-connection graph is implemented with the user-reported links; a few destinations and directions remain unverified.

## Remaining work, ordered by readiness

1. 🔴 **Health maximum and meter layout:** inspect the game-owned maximum-health function path without guessing its VM ABI or thread context. Trace the bars rebuilt at screen center before attempting any transform fix. Keep 1 HP unaccepted until a timed live readback proves it persists.
2. 🟡 **View-dependent performance:** resumed 2026-10-23. Existing 15/54/15 results prove a camera-dependent drop but do not identify its cause. Next is a matched-scene helper pass-through comparison with per-thread stacks and waits.
3. 🔵 **Built-in Pitfall hints:** the static path `a100_hint_swim_fast` calls `QueueDialogHint(string)`, and `quickdat/ui` contains the swim-fast template. The QuickData key-to-text link and safe game-event triggers remain unresolved; custom user-written messages are implemented separately through the CLI overlay.
4. 🔵 **Inventory wheel and Stink Bombs:** Add/Remove works and empty-inventory HUD visibility is accepted. The four-slot wheel still blocks access to other owned items; test the natural fifth-item unlock and item selection. Stink Bomb ownership/equip path remains unproven.
5. 🔴 **Playable roster:** continue one-model-at-a-time runtime acceptance for hand/foot/shoulder errors, Graham, Shaman, and Native variants. StClair's animation retarget and face transfer are accepted with documented residuals; keep that baseline.
6. 🔵 **Developer Tools and level graph acceptance:** verify the read-only telemetry page in Gizmo and review the graph’s user-added links and unresolved destinations.
7. 🔵 **UI pass:** the app uses a near-black base with faint game stone-block and carved-relief textures loaded only from the selected/detected install's `textures.arc`; the asset viewport is larger and Cheats previews the selected model in its reference pose. Missing mappings show an unavailable message. Inspect at default/minimum sizes for visual acceptance. See [UI theme pass](ui/UI-THEME.md).

## Performance and architecture investigations

- 🟡 **Multithreading:** no game-wide switch is justified. D3D9's thread-safe flag adds synchronization and does not parallelize game logic. Get per-thread running/waiting time and sampled stacks before considering any targeted engine work. See [threading feasibility](RUNTIME-THREADING-RESEARCH.md).
- 🟡 **Executable/64-bit path:** current EXE is native x86 PE32 and already has Large Address Aware set. The available tools support targeted reverse engineering and reversible mods; full source rebuild and native x64 port lack the required source/build material. The archived Ghidra database identity and coverage still need checking on copies. See [EXE assessment](EXE-REBUILD-RESEARCH.md).

## Verification boundary

Session C runtime results above come from the user's 2026-10-23 report. Custom-message overlay visibility passed; native prompt styling and input pass-through remain unverified. StClair's face transfer is accepted with the user's noted deformation. Control editor UI is implemented; gamepad gameplay failed its last reported check and remains parked. Inventory grant/removal and empty-HUD behavior passed, while wheel access remains open. The view-dependent FPS cause remains unisolated; the next step is a matched helper pass-through capture with per-thread stacks and wait time. Built-in swim-hint QuickData binding remains research. Keep the local custom Kanban current. Apply test changes only to the disposable install and save/restore its exact registry settings before binding checks.

References: [finish-first runtime queue](FINISH-FIRST-RUNTIME-FUNCTIONS.md), [session plan](TEST-SESSION-PLAN.md), [controls research](RUNTIME-U04-BINDINGS.md), [StClair retarget](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md), [item codes](PC-ITEM-CODES.md), [script lookup](ASSET-FUNCTION-LOOKUP.md).
