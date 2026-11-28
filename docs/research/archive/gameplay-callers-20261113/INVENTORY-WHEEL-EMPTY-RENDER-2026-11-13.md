# Empty inventory wheel render path — 2026-11-13

## User report

The latest gameplay result says removing the final item leaves the item wheel visible. The empty-inventory renderer guards have existed in earlier candidates, but that result was not accepted as fixed. The report does not include the exact game/helper hash, so it is treated as a current user observation rather than proof against a specific DLL.

## Source finding

The helper already suppresses `HudInventory`, `EUIHudInventoryMapping`, `EUIInventoryMenu`, and a validated cached `HudInventory` replay when all nine ownership rows are confirmed empty. Unknown or mismatched game state intentionally fails open.

The same source also identifies a separate path: `HudMain` directly submits measured item-tile matrices, outside those inventory render callbacks. Before this change, the widescreen matrix classifier recognized those tiles for positioning, but the empty-inventory visibility check did not cover them. This is a source-derived gap, not a claim that it was the sole cause of the reported wheel.

## Change

`native/d3d9proxy/ui_hud_position.h` now handles only the classified, single item-tile transform submitted from `HudMain`. If the build fingerprint, live-player readiness, all nine table indices, and all nine Boolean ownership values validate and every item is unowned, the helper submits a copied matrix with its three scale axes collapsed. It does not write game memory, mutate the original matrix, hide unrelated `HudMain` children, or suppress rendering when the inventory state is unknown. The guard is independent of the widescreen-position setting.

The helper logs `HUD main inventory tile suppressed` once when this path is used. That log line distinguishes this new path from the existing inventory-render and cached-replay guards.

## Follow-up source correction — r15 candidate (2026-11-14)

A focused audit found that the cached-list replay interceptor itself was installed only when modern widescreen HUD placement was enabled. In Original HUD mode, the separate `HudInventory`, mapping, and selector guards remained active, but a previously cached inventory list had no replay-level empty-state suppression. The replay callback also gated cached-root identification on the modern-placement setting.

The r15 source removes the placement gate from cached-root identification and keeps cached-list enqueue/replay hooks available whenever cached replay is enabled. It installs the opcode-0x0C matrix transform only when modern widescreen placement is selected. When the ownership table cannot be validated, the render path still fails open. This covers an unhandled source path; it does not prove that this was the sole cause of the user's observed wheel or that the issue is fixed in gameplay.

The normal x86 helper compiles with the expected PE machine and undecorated D3D9 exports. The r15 app package and one-run checklist compare final-item removal under Original and Modern HUD placement. Live acceptance remains pending.

## Existing installed-game log reviewed — 2026-11-14

The only `gizmo86-d3d9.log` found in the installed game folder is `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log`, 42,906 bytes, last modified 2026-10-20 20:26:14. It records the earlier widescreen HUD and cached-inventory render path, but has no final-item suppression event, selector render trace, or later empty-wheel guard result. It predates the current release candidate and is not evidence for r9.

The helper currently installed beside the game is also stale: `D:\Games\Pitfall - TLE\Game\d3d9.dll` is 414,208 bytes, dated 2026-10-20, SHA-256 `F864B6C0102715FEC3C90461DF62EDEF0BD613D5E252E50A9F6128ECE266B11D`. The r9 package ships a different 438,272-byte helper, SHA-256 `4CA607504E5E9E9A1325621C5DD91DF81EA16B981692DB8857E804213F2836ED`. This confirms the r9 helper has not been staged into the game by a launch of that candidate; the prior in-game wheel failure cannot be used to judge r9's render guard.

The installed PC executable is a PE32 image whose `.text` virtual size is much larger than its on-disk raw size. The helper's fixed-address signatures are checked in the running image, so they cannot be validated by treating those virtual addresses as direct file offsets. A fresh in-game helper log is still required to tell whether the current guard hooks install and which draw owner remains visible.

## Verification and acceptance

- The shipping x86 D3D9 helper compiled from the updated source.
- The build reports PE machine `0x014C` and exports undecorated `Direct3DCreate9` and `Direct3DCreate9Ex`.
- Pitfall was not launched, so this is not yet live acceptance. A user run must confirm the wheel and selector disappear after final-item removal, then return after granting an item. If the wheel remains, capture `gizmo86-d3d9.log`; whether the new log line appears will show if this render path ran.

## Provenance

- User gameplay report recorded in `docs/test-reports/gizmo86-runtime-results-2026-11-07.md` and the current release acceptance notes.
- Existing direct-child path and matrix classification are in `native/d3d9proxy/ui_hud_position.h` (`BridgeHudPositionHudMainMatrixGroup` and `BridgeHudPositionEnqueueMatrix`).
- The nine ownership row identities and strict validation are in `native/d3d9proxy/live_inventory.h` (`BridgeInventoryHasAnyOwnedItem`); item row hashes/indexes are documented in `docs/PC-ITEM-CODES.md` and `src/Gizmo86.Core/Control/GizmoInventoryProtocol.cs`.
