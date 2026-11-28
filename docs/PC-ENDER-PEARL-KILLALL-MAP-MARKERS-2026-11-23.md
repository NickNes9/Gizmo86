# PC Ender Pearl, Kill All, and map markers — 2026-11-23

## Scope

This pass addresses the reported non-working Kill All command, Gizmod-style TNT teleporting, Torch/Sling requirement badges, and the local-map Z-cut behavior. Randomizer behavior is unchanged.

## Kill All: match the PC Gizmod action

DaveUltra's PC `CheatLab/command_palette.cpp` implements ordinary enemy removal by calling `EIBeast_SetDead(beast)` and clearing `EInstance::m_flags` bit 0, the visible flag. The prior Gizmo request only entered a dying state; the user's report showed `dying=1`, `dead=0`, and unchanged health, so the helper had not reached the terminal death path.

Gizmo's game-thread command now calls the guarded PC `EIBeast_SetDead` entry (`0x00418820`) for recognized, unique, live ordinary combat actors, checks that the game's dead flag was set, then clears and verifies the visible bit. The exact SetDead body and executable fingerprint are validated before installation. The command leaves explorers, shamans, friendly NPCs, named bosses, Supai, Pusca, Pit Monsters and crocodiles out of scope; already dead or dying actors are skipped. Malformed entity-index data still refuses the command before it begins changing targets. This is a static implementation match, not a gameplay result.

The verified PC `EINative` class (`0x0088AFE8`, guarded slot-50 handler at `0x00525D90`) is included in the recognized combat set and Kill All candidate filter. The desktop status now describes the SetDead flag and visibility change rather than claiming a health write. Partial results count a target as soon as its dead flag is confirmed, even if visibility cleanup fails. These are source changes; ordinary Native behavior and enemy respawn still require gameplay confirmation.

Source: [DaveUltra/ptle PC CheatLab command palette](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/CheatLab/command_palette.cpp).

## Ender Pearl: Harry-owned TNT impact teleport

Gizmod's implementation remembers a thrown projectile, intercepts its hit, copies Harry's transform, replaces its translation with the projectile's impact transform, calls `EIHarry_Teleport`, then forwards the original hit.

Gizmo adapts the same call sites (`EIProjectile_Throw` and `EIProjectile_HitInstance`) with guarded x86 call-site checks. It tags projectiles entering the same two throw call sites used by Gizmod only when their source is the active Harry object; the separate Sling `Shoot` path is not hooked. The projectile fields are laid out from DaveUltra's PC `EIProjectile`/`EIStaticModel` headers and compile-time size/offset assertions: `m_worldTransform` at `+0xC0` and owner at `+0x250`. A bounded short-lived projectile table allows multiple throws without confusing stale/reused pointers. On the first recognized impact, the helper verifies the player, projectile, level/world and addresses, transfers only the impact position into Harry's current transform, teleports, and always forwards the game's original hit routine. The mode is exposed in Cheats and starts off. A process-specific shared control channel allows changing it while Pitfall is running.

The mode currently keeps the retail TNT appearance. Replacing that visual is deliberately separate: the inspected source identifies the teleport behavior, but no alternate projectile model has yet been verified as a safe render-only substitution. No model or archive data is modified.

Source: [DaveUltra/ptle PC CheatLab command palette](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/CheatLab/command_palette.cpp).

## Torch/Sling map badges and spider-web positions

Requirement chips now use Gizmo's embedded Torch and Sling inventory-image assets where those item requirements are known; other requirement labels remain text. This preserves the existing evidence rule: community requirement metadata is attached only to a statically joined PC map pin and remains marked as unverified in PC gameplay.

The PC placement reader now recognizes the `EIWebEffector` records named `WebTorchSensor##`. Their position fields are serialized in the level placement stream, so these produce direct Torch-required spider-web pins rather than guessed points. Two such records occur in Punchau Shrine (`a70`): `WebTorchSensor01` at `(-240.797, -1.162, -14.027)` and `WebTorchSensor02` at `(-309.491, -12.150, -10.520)`. The same layout was cross-checked in these extracted PC level resources:

| Level resource | Sensor names | Placement-stream SHA-256 |
| --- | --- | --- |
| `0jacobm` | `WebTorchSensor01`, `02`, `03` | `04adfac9e62876f86158944e370daef1dda1d6315b397b4dbb6095ad14e0cfc4` |
| `a04` — Altar of Huitaca | `WebTorchSensor01`, `02` | `145d61e08314621f2f0feb09372491937402c7ec210b2ad9fc5ba6ff8e434783` |
| `a14` — Battered Bridge | `WebTorchSensor01` | `f2df2d5adaa852288c217507251c69094472664ff5325f936615de2a69c361eb` |
| `a55` — Jungle Trail | `WebTorchSensor01` | `9135fb9ef1bc6f390c2f2623e4de7c60191eac51f99946ed46766a2b99232c13` |
| `a70` — Punchau Shrine | `WebTorchSensor01`, `02` | `86be338214e1d465beeb3199f4b9054447b7f9ef57e2d6a0bfea492533500f43` |

Provenance: local read-only PC level resources under `01-target-platform-data/pc-extracted/levels/`, SHA-256 values recorded in [`pc-level-requirements-research.json`](data/pc-level-requirements-research.json), decoded by [`PcLevelPlacementReader`](../src/Gizmo86.Core/Assets/PcLevelPlacementReader.cs). These records prove the placed sensor coordinates and names, not that every web or Sling gate in every level has been decoded.

## Z cut

The Z-cut remains in `LocalLevelMapRenderer`'s static-geometry clipping stage. The map draws Harry, idol/NPC/exit pins, and requirement badges afterward as independent overlays; those overlays no longer inherit the geometry height filter. Pins remain available to the existing map selection logic regardless of their Z coordinate.

## Verification status

- Source now follows the inspected Gizmod behavior for Kill All and Ender Pearl, with additional build checks and target validation.
- Torch/Sling art is loaded from embedded image resources; known Torch web sensors use coordinates decoded from PC placement records.
- Z filtering is scoped to rendered level geometry; markers are drawn after it.
- No gameplay acceptance is claimed here. Kill All must still be observed against ordinary enemies, and Ender Pearl should be checked with a disposable save. A future TNT visual replacement needs a verified asset/render path before it is safe to claim.
- No randomizer logic or game archive was changed.
