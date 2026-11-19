# DMW-to-PC telemetry crosswalk

Research date: 2026-10-23. This maps concepts named by Avasam's Dolphin Memory Watches (DMW) to current PC-side evidence in Gizmo. A DMW label is a research hint; it does not establish that the same field, address, layout, or behavior exists in the PC build.

## Crosswalk

| DMW concept | PC-side Gizmo evidence | Status and remaining gap |
| --- | --- | --- |
| Current area / level | Gizmo reads the validated player-to-world pointer and level CRC, resolves a human-readable name, and samples the snapshot at 100 ms. User confirmed level telemetry and names. | Implemented; acceptance is partial. The loaded-level identity is available. A dedicated loading flag and exact transition boundary are not established; timer pause currently follows telemetry freshness. |
| Player XYZ / movement | Guarded PC reader obtains the position vector from the supported player actor; Gizmo displays XYZ and refreshes every 100 ms. User confirmed the telemetry display. | Implemented; coordinate semantics have limits. Raw W is diagnostic only. Do not infer grounded state, cause of death, or map coordinates from the DMW schema. |
| Inventory ownership / selected item | PC item fields and game-owned Add/Remove route are mapped. User confirmed Add/Remove; readback distinguished quick-slot membership from owned-without-slot. | Implemented with a known access gap. Four quick slots fill; access/switching to remaining owned items and the progression unlock remain unresolved. No DMW slot address transfers to PC. |
| Learned moves / action blocking | Six handbook-move fields and a separate Power Gloves field are mapped from preserved PC mod headers. Rising Strike and Smash Strike toggles are user-confirmed; other toggles await gameplay checks. HarryBlockAction/HarryUnBlockAction names occur in PC script metadata. | Partially implemented. The user-provided 32-bit action mask is not matched to a PC address/layout, and script metadata is not a safe VM call route. Ordinary crouch/run/action availability still needs exact PC evidence. |
| Idol count / pickups | PC idol byte chain is read into Gizmo telemetry every 100 ms; CLI exposes the sample. The game-owned counter functions appear in the PC script table. | Implemented read; needs acceptance and HUD work. The current editor can change the value, but the in-game counter refresh routine is unknown. Verify that natural pickups promptly update Gizmo's observed value in the current build. |
| FPS / frame ratio | Gizmo's FPS overlay is user-approved. | Overlay accepted. The DMW value is only a naming clue; PC frame timing uses its own implementation. The separate view-dependent FPS drop remains unresolved. |
| Player / character selection | Developer Tools can report the active character; the roster has separate runtime work and character-specific acceptance. | Readout exists; roster remains in progress. Validate model identity and animation after level transitions for each character. |
| Cutscene, grounded, effector/debug state | The DMW names these concepts. PC scripts and executable contain debug/effectors leads, but no corresponding safe runtime fields are established by the watch file. | Research only. Find a PC producer/consumer and exact-build read before adding telemetry or controls. CheatLab's plugin addresses are not a substitute for PC verification. |

## Practical next evidence

1. In one current-build gameplay capture, record the PC level CRC/name and XYZ at a stable interval through a level transition; determine whether telemetry freshness alone reliably marks loading.
2. Pick up one idol and compare Gizmo's observed count immediately, then verify the native HUD separately. The two displays have different update paths.
3. Reach the natural item-wheel unlock on a disposable save and test all owned items after four quick slots fill. Keep ownership, slot membership, selected item, and wheel visibility as separate observations.
4. Check the remaining mapped move flags individually. Treat the action-block mask and any DMW-derived addresses as unverified until a PC source or controlled PC capture identifies them.
5. Investigate grounded/cutscene/effectors only through the current PC executable or a disposable PC runtime trace.

## Sources and provenance

- Avasam, [Dolphin Memory Watches (DMW)](https://github.com/Avasam/ptle-tools/tree/main/Dolphin%20Memory%20Watches%20%28DMW)); the inspected US watch file is NTSC GameCube data. It was used only to identify concepts.
- Avasam, [world_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json) and [transition_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json); name/CRC crosscheck and tentative exits are summarized in [randomizer and level-select research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md).
- PC evidence: [CurrentLevel and XYZ](RUNTIME-CURRENTLEVEL-AND-POSITION.md), [inventory](RUNTIME-U06-INVENTORY.md), [move flags and item fields](PC-ITEM-CODES.md), [idol refresh](RUNTIME-IDOL-HUD-REFRESH.md), [gameplay statistics](RUNTIME-GAMEPLAY-STATISTICS.md), and [Developer Tools research](DEVELOPER-DEBUG-RESEARCH.md).
- Source credit, verification method, and platform limits: [external-reference audit](EXTERNAL-REFERENCES.md) and [source attribution](SOURCE-ATTRIBUTION.md).

No GameCube address, Gecko/Action Replay code, or third-party implementation code was copied into Gizmo.
