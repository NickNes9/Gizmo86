# Empty item selector after final removal — source review (2026-11-06)

## Status

The final-item ownership removal and selector gate are separate observations. The native source already handles the ownership operation through Pitfall's game-owned remove routine, clears Gizmo's session-only selector override after a successful removal leaves all nine validated rows unowned, and recalculates the selector gate on the same game-thread poll. The reported visible wheel after last-item removal is not explained by an ownership-row failure alone.

The automatic item-switch gate is the candidate byte at module RVA `0x5106A2`. Static provenance recorded in `RUNTIME-U06-INVENTORY.md` comes from the preserved PC Randomizer `ensure_item_swap` source, which writes false to VA `0x9106A2` after `LevelLoaded`; the CheatLab source describes false as enabled. Gizmo's candidate converts that address for the fixed `0x400000` module base and validates the inventory signatures, rows, and boolean value before writes. This supports recalculating the gate after final removal, but does not prove that changing the gate closes an already-open UI instance.

## Diagnostic change

The `-InventoryWheelTrace` build previously suppressed `EUIHudInventoryMapping::Render` when the inventory helper reported empty. That affected the behavior being diagnosed, and it could not show whether the menu render owner continued drawing the visible wheel. The trace hook now always forwards the mapping render. Its bounded samples include the validated empty-inventory result and a read-only selector-gate state (`locked`, `unlocked`, or `unknown`); the separate `EUIInventoryMenu` hook continues to log its bounded render samples. The production build path is unchanged unless the explicit diagnostic option is selected.

Source locations: `native/d3d9proxy/live_inventory.h` (ownership/selector transitions) and `native/d3d9proxy/ui_hud_position.h` (`GIZMO_INVENTORY_WHEEL_TRACE` owner hooks). The source investigation itself did not launch the game or run tests.

## Diagnostic candidate assembled — 2026-11-06

The bounded trace helper was compiled and staged in the isolated [combined candidate](../artifacts/candidate-builds/one-run-combined-20261106/README.md) with `-InventoryWheelTrace`. Its binary is present both at `native-build/gizmo86-d3d9-shim.dll` and `Desktop/Data/gizmo86-d3d9-shim.dll`; it is intended to reach the game only through Gizmo's normal managed Apply/Launch path. It was not installed into the game folder and has not been run in Pitfall. The candidate checklist now asks for removal of the final item while the wheel is already open, a re-grant, and the matching log. This confirms build readiness only, not the runtime owner or a fix.

## Missing evidence and acceptance

The live owner responsible for a visibly open selector after final removal remains unconfirmed. The trace must capture a user-run session in which the selector is open, the final owned item is removed, and the wheel's visible state is observed alongside `EUIHudInventoryMapping`/`EUIInventoryMenu` render samples, inventory-empty status, and selector-gate state. If the gate reads locked while an owner continues rendering the wheel, the next step is to identify a game-owned close/refresh path from runtime evidence; do not infer a UI state flag or native address from the render vtables.

Acceptance remains pending for: the selector gate locking after removing the final item, an already-open selector closing or refreshing, adding an item again restoring expected visibility, and ordinary partial removal preserving selector access when inventory remains. Existing acceptance of inventory Add/Remove and the 2026-10-23 empty-HUD behavior does not establish these wheel behaviors.

## Pass-through trace correction — 2026-11-13

The user later confirmed that removing the final item still leaves the wheel visible. Source review found two diagnostic gaps: the boolean ownership helper collapsed unreadable/invalid memory into the same `not empty` result as a genuinely owned item, and the `GIZMO_INVENTORY_WHEEL_TRACE` callbacks still returned early for verified-empty inventory. That trace build was therefore not a neutral observation of the failing draw path.

The source now reports ownership as `-1` (unknown), `0` (all nine validated rows empty), or `1` (one or more owned), with a nine-bit mask and a reason such as `player-not-ready`, `function-signature-mismatch`, `row-unreadable`, `row-id-mismatch`, or `invalid-ownership-flag`. Production display guards continue to fail open unless the state is verified empty. Trace-mode mapping and selector callbacks now always call the original renderers, so they observe the unsuppressed UI; bounded logs include the state, reason, mask, and selector gate. This is a source change only; it has not been compiled or run, and the older 2026-11-07 trace package still contains the suppressing trace behavior.

Next combined run: use a freshly packaged build containing this pass-through trace. Remove the final item while the selector is open, note separately whether the upper-right HUD and open selector remain visible, then capture `gizmo86-d3d9.log`. If ownership is `0` while a renderer continues, the next fix must follow that renderer's cache/visibility lifecycle. If the state is `-1`, fix or identify the precise read-validation failure before suppressing anything. Re-grant an item only after the empty-state capture.

## Follow-up implementation — 2026-11-06

The subsequent gameplay run reproduced the visible inventory wheel after final-item removal. In response, the helper's inventory-HUD guard was changed to hide the HUD when every validated inventory ownership row is empty, regardless of stale hotbar pointers. The Stink Bomb lookup override now defaults disabled. A separate candidate was built at artifacts/candidate-builds/one-run-item-wheel-empty-fix-20261106/; the build is ready, but the fix is not yet accepted in live gameplay.

The hook analysis still does not establish whether a separately open EUIInventoryMenu closes immediately when the inventory becomes empty. In the next run, distinguish the upper-right inventory HUD icons from the selector menu, and record both outcomes. Re-grant one item afterward to confirm the HUD returns.

## Empty-wheel render guards — 2026-11-07

Source review confirmed two distinct selector render owners from the preserved PC executable: `EUIHudInventoryMapping` (`0x89FF84` vtable slot, method `0x5CA1E0`) and `EUIInventoryMenu` (`0x8A0C54` slot, method `0x5D58F0`). The shipping helper now validates both method prologues and `ret 8` signatures before installing their hooks. Each hook skips its render call only when `BridgeInventoryHasAnyOwnedItem` confirms all nine ownership rows are empty. Invalid or unknown reads fail open and call the original renderer. The persistent `HudInventory` root and its cached replay keep their existing empty-inventory guards.

This changes rendering only. It does not call a guessed menu-close routine, change the game's input/open state, or reset the selected item. Existing owners become visible again as soon as an owned item is detected. Stink Bomb's lookup override is initialized disabled; its explicit Add/Remove path remains separate.

The updated helper is staged in [the 2026-11-07 empty-inventory wheel candidate](../artifacts/candidate-builds/one-run-empty-inventory-wheel-guards-20261107/README.md). Native compilation and PE architecture/export checks passed; no automated tests or live gameplay were run. Runtime acceptance needs a final-item removal while the selector is open, confirmation that both persistent HUD and open selector disappear, then an item re-grant to confirm rendering returns. If the wheel still appears, record whether it is the HUD mapping or the open selector and include `gizmo86-d3d9.log`.
## Refreshed candidate — 2026-11-07

At the time of this 2026-11-07 trace refresh, the combined app and helper package was artifacts/candidate-builds/one-run-randomizer-manifest-import-20261107. It carried forward the then-current Desktop and CLI and InventoryWheelTrace helper with conditional suppression for a cached inventory HUD root when all validated ownership rows are empty. A later statistics-export candidate is now the current build; the selector diagnostic remains unchanged. No behavior acceptance is inferred from either package. See the current [test session plan](TEST-SESSION-PLAN.md).
## Cached empty-HUD replay fix — 2026-11-07

The user again reported that the inventory wheel remained visible after removing the final item. Static review found that the existing HudInventory::Render guard alone cannot remove a previously cached draw list: the renderer can replay its old root after the normal callback is skipped. The source now checks tracked cached roots at replay time and skips only the validated BRIDGE_HUD_POSITION_INVENTORY root when all nine ownership rows are known empty. Unknown or invalid inventory state fails open. When ownership returns, replay is allowed again.

This is a source-level candidate, not live acceptance. The latest run still failed before this change. The candidate Stink Bomb lookup override already initializes disabled; live startup and explicit Add/Remove behavior remain separate checks. That HUD-root guard alone did not hide the open selector menu (`EUIInventoryMenu`); a separate visual render guard was added in the later 2026-11-07 follow-up documented above.

Source: native/d3d9proxy/ui_hud_position.h, BridgeHudPositionReplayList; user observation recorded in docs/test-reports/gizmo86-runtime-results-2026-11-07.md. Next acceptance: launch the rebuilt candidate, remove the last owned item and check the persistent HUD wheel; grant one item again and confirm it returns. Also capture whether a separately open selector menu closes.
