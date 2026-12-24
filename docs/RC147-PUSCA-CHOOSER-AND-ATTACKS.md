# RC147 chooser and Pusca integration notes — 2026-11-30

## Evidence and implementation

The supplied RC146 session log records page-key changes and replacement artwork, but no `item chooser selection ... routed` entries. That means the prior lookup-only mapping did not intercept the confirmation path. RC147 therefore updates the actual nine menu-node row descriptors during the chooser's native update: later-page cells point to the item rows shown in those cells, page one restores the stock descriptors, and closing the chooser restores them before discarding the cached mapping. The cache is tied to the active menu owner and its verified node/widget pairs. Bounded log entries report remaps and focused row hashes.

The same log shows a final 5.453-second period without a completed Present. It contains no exception code, faulting instruction, or dump path. Treat that as a render/game stall observation, not a proven crash diagnosis.

The inventory/asset research found these attack profile IDs in the PC data: Rapid Shot `0x3496F0BE`, Fireball `0x53E3A6F3`, and Heat Seeker `0x43172012`. This confirms requestable profiles, not fully initialized player attacks. The Pusca Heat Seeker effect script emits attached particles but has no decoded target acquisition setup. Fireball's authored boss route references unresolved generator resource `0x6176EED2`. No undocumented target or damage fields were guessed.

Fireball's existing `Harry_Fireball` held model is scaled on a validated copy of the held-item transform. This is render-only; it does not modify the launched projectile. Rapid Shot and Heat Seeker continue to suppress the wrong generic TNT hand mesh because no matching hand models have been verified. Their particle assets are present, but the data does not yet establish a safe player-held particle attachment API.

The custom HUD overlay now checks both a ready player and that the player's world pointer matches the committed game world before painting its extra item icons. This is intended to prevent stale session icons being drawn while a new level is loading; the packaged checklist asks for live confirmation.

## Remaining work

- Confirm chooser row remapping and correct selection in the live game.
- Trace projectile construction/owner/target initialization separately for the three attacks before altering homing or damage behavior.
- Obtain a crash dump or an exception-bearing log from any repeated crash. The current attachment is insufficient to identify cause.

All native source changes and this note are local. No source ARC or save file is modified.

## Package result

RC147 was published successfully at `artifacts/releases/Gizmo86-v1.0.2-rc.147-win-x64/Desktop/Gizmo86.exe`. The package includes the managed desktop app, x86 helper, interactive playtest, manifest, and checksums. Native helper exports `Direct3DCreate9` and `Direct3DCreate9Ex` were verified by the publisher. This confirms build/package integrity, not live gameplay behavior. The release folder now retains RC145–RC147.
