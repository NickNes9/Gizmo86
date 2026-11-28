# Gizmo86 progress from RC61 to RC70

Updated 2026-11-23.

## Build

RC70 was published as an extracted Windows x64 folder package:
artifacts/releases/Gizmo86-v1.0.2-rc.70-win-x64/Desktop/Gizmo86.exe

The package contains 287 files in its release manifest, the x86 D3D9 helper, release checksums, and the one-run playtest checklist. It does not include a ZIP. The app and native helper build completed successfully. No gameplay acceptance is claimed.

## What changed since RC61

The archived RC61–RC69 package manifests show changes to the app and Core assemblies and the D3D9 helper across successive candidates. RC62 and RC63 have no embedded playtest checklist, so their exact feature-by-feature deltas cannot be reconstructed from the release archives alone.

The later candidate checklists document the progress trail: RC64–RC67 focused on max-health HUD sizing/placement, the final-item wheel, launch settings, and front-end load observation; RC68 added a Heal check and the temporary Give 5 idols check; RC69 removed that obsolete idols check and added Local Map pin selection/coordinates/panning and level-selection behavior.

RC70 includes the newer source work after RC69:
- A guarded game-thread LifeMeter refresh request after Gizmo changes health or canteen values. Max-only pip animation, placement, and backing-strip resize still need game confirmation.
- Improved sampled combat observations and player-kill attribution gates. Counts are observations; polling may miss brief states.
- A Local Map action to validate and teleport to a live Explorer or Shaman using a one-shot, process/level/entity-checked game-thread request.
- Session-only seeded Vanilla + Grant Items and Vanilla + No Items policies for the supported inventory pool.
- Local Map badges for researched item/skill requirements, with community route requirements clearly marked unverified and unknown joins preserved.
- Read-only DirectInput8 function notes based on the existing investigation material. No Ghidra database was edited and no DirectInput runtime patch was added.

Kill All currently writes lethal health before asking the verified enemy death routine to run. The project notes date that source change before RC69, so it is not presented as a new RC70 feature. The live-inventory guard hides the wheel only when all recognized ownership entries validate as empty; Stink Bomb is not enabled automatically. Infinite Jump remains disabled because the previous approach froze gameplay.

## What still needs gameplay confirmation

- Max-only health increase and decrease: correct pip animation/position/size and backing-strip expansion/contraction.
- Removing the final item hides the wheel; granting/equipping again restores it.
- One ordinary melee kill (and optionally a player-fired projectile kill) increments player-attributed kills exactly once.
- Kill All visibly defeats ordinary enemies and they respawn after leaving/re-entering.
- Explorer and Shaman teleport lands safely and leaves controls responsive.
- Fixed-seed Grant Items mapping, No Items behavior, disable/reset behavior, and non-inventory rewards.
- Requirement badges appear where the join is reliable; community exit notes remain visibly unverified.

The complete one-run instructions are in docs/RC70-PLAYTEST.md and are copied into the RC70 package as PLAYTEST.md. Already accepted stable FPS, basic keyboard, telemetry, timers, custom message display, and ordinary level switching are intentionally omitted from retesting.