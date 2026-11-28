# Magic Crystal inventory progress

## Native aim and wheel artwork

The current source uses the stock throwable item's aim and release states on a separate Crystal inventory object. The release scopes projectile substitution to that object and passes the game's aim position and direction to the existing impact teleport. Normal TNT uses the original factory and throw calls. Equip the Crystal with the item controls, then hold the usual TNT aim input and press the usual throw input.

The HUD draws the Crystal artwork at its assigned quick slot when Pitfall renders the item wheel. The overlay follows the configured HUD aspect adjustment and uses measured wheel spacing. Confirm all four slot positions in gameplay, together with aiming, impact, and ordinary TNT. The F8 shortcut was removed.

## RC79 report

The RC79 session log confirms that Gizmo created an item object and the game assigned it to a quick slot. It does not confirm that the stock selector population callback ran. RC79 also displayed Gizmo's custom corner icon, which was separate from the game inventory wheel. The accompanying Windows Error Reporting record shows an access violation in Pitfall (0xC0000005, exception offset 0x001073BA) immediately after the reported Equip attempt.

## Root cause found and fix

The PC item base layout in DaveUltra's EItemBase.h places the Harry owner pointer at offset 0x20. Gizmo's custom constructor zero-initialized the object and set its model, but left that owner pointer null. The equip path then read through that missing owner and crashed.

The updated constructor binds the live Harry pointer at item + 0x20. The ensure/equip path refreshes and validates that pointer before calling the native item switch. The custom corner icon is no longer drawn; the stock selector callback now logs when it actually appends the Crystal row.

## Evidence and remaining verification

- Local RC79 log: D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log, lines around Magic Crystal Add.
- Local Windows Error Reporting: C:\ProgramData\Microsoft\Windows\WER\ReportArchive\AppCrash_PITFALL The Lost_d437950705c69b16b3e4aaed4389aa1dc26c3a4_883e468d_a37a6474-17f8-409b-9137-c957e4336eac\Report.wer.
- Item owner layout reference: https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EItemBase.h
- The new build still needs gameplay confirmation that the Crystal appears in the native wheel, can be equipped without a crash, and throws the teleporting projectile.

## 2026-11-27 current source state

- The Inventory page now exposes Magic Crystal as one ownership checkbox. It does not offer separate Gizmo Equip or Throw actions; Pitfall's normal item selector, aim, and release controls are used.
- The custom item keeps the stock throwable item's aim/release state machine. During an armed Crystal throw, the native projectile factory requests the supported first-impact Coconut class, and a guarded render-entry hook substitutes the Crystal asset only for the tracked instance. At first impact, the helper skips the Coconut target-hit/effect handler, then asks the native player teleport routine to move Harry there. Ordinary TNT requests and their impact effects are unchanged outside that Crystal sequence.
- The held item and thrown render transforms are scaled to 0.1 while leaving collision dimensions alone. That implements the requested ten-times reduction in source; the user's later report still said the in-hand model was too large, so the current appearance is not accepted as correct.
- The recent user report also said the Crystal icon flashed, the thrown object still looked like TNT/Coconut, and Harry did not teleport. Current tracing has owner, six-slot ownership, factory candidate, release observer, impact identity, and failed post-collision teleport logs, but there is no fresh log from a run of this exact source to identify which guard failed. Do not claim the Crystal behavior is fixed until that trace shows model binding and impact teleport success.
- No build or gameplay run was performed for this follow-up.
