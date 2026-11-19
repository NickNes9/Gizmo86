# Idol counter HUD refresh research

**Status: 🔴** The PC idol value can be edited and verified in memory. The game’s visible idol display still does not refresh immediately after a direct edit.

## Source evidence

The local asset/function lookup was generated from the installed PC archives on 2026-10-20 and includes the embedded engine function catalog. Searching IdolCount finds:

- Table 6, function 340: SetHarryIdolCount(int).
- Table 6, function 371: IncHarryIdolCount().

The decoded s58-treasure grab script calls IncHarryIdolCount() after its treasure-particle work and before the sound effect. No decoded script calls SetHarryIdolCount. The table identifies script-level functions, but does not provide a callable PC address or establish the function’s calling convention.
A read-only search of the installed PC executable for the exact setter and increment names found no plain-text occurrences, so it did not reveal a native registration address. This does not prove the functions are absent; they may be registered through another table or generated names. Offline follow-up on 2026-10-23 searched archived C/C++ headers and source files under artifacts/research for IdolCount, Idol HUD, SetHarryIdol, IncHarryIdol, and related field names; no matches were found. This rules out an obvious declaration in that archived set, not a dynamic registration or an undocumented game-thread route.

Gizmo’s current editor writes the verified idol byte at the AutoSplitter pointer chain and checks that it reads back. It does not call either engine function. The user observed that setting 18 changed memory while the display stayed stale; spending 10 at the Shaman then made the display show 8 after two natural pickups.

## Why the current HUD refresh is not enough

The existing GIZMO86HUD1 helper invokes a verified LifeMeter update method on the game thread. That path refreshes the health meter. The render traces identify LifeMeter and HudInventory as separate game objects, with distinct vtables (0x8A04D8 and 0x89F840). The known HudInventory slot 13 hook is a render entry, not a confirmed idol-counter update method.

The idol display’s owner and update routine have not been identified. Calling the health meter update cannot be treated as proof that the idol counter was refreshed.

## Next runtime step

1. Trace one natural idol pickup and one Shaman purchase on the game thread while recording HUD object calls and the visible counter.
2. Resolve how the script dispatcher maps table 6 / function 340 and 371 to native routines in this exact executable.
3. Identify the object or script routine that updates the visible idol display and confirm its ABI and thread requirements.
4. Only then add a guarded shim request for that game-thread call; keep the direct memory write as a separately verified operation.
5. Recheck the displayed count immediately after editing, then spend a known amount and confirm both the memory value and display agree.

Do not substitute LifeMeter or the HudInventory render hook for the missing update routine. The caller address and target HUD method remain unknown, so no guessed native call has been added.

## Ability flag status

The six handbook move fields and the separate 32-bit Power Gloves field are documented in PC-ITEM-CODES.md under PC player move unlocks. The user confirmed the Rising Strike and Smash Strike toggles work. Super Sling, Breakdance, Heroic Dash, Heroic Dive, and Power Gloves still need individual in-game checks. Ordinary Dash/Run and crouch/sneak action gates remain separate, with their PC runtime fields unresolved.

## 2026-10-21 Gizmo display polling

The user reports Gizmo does not update its own idol count after pickups. Gizmo previously read this value only on explicit Read. The desktop now includes the established PC idol chain in its read-only telemetry snapshot every 100 ms, with an address consistency check around the byte read. Overview displays the observed game value while pending editor input is preserved until Set count or explicit Read. Both `control status` and `control telemetry read` include `idolCount` when a guarded sample is available, making pickup changes observable from the CLI. The updated-app pickup/purchase observation remains pending. The native game HUD refresh problem is separate and remains open. See [acceptance and tracking notes](USER-ACCEPTANCE-2026-10-21.md).

## 2026-10-23 transition-safe telemetry update

The runtime reader now samples the independent idol pointer chain immediately after opening the verified game process, before requiring an initialized player actor, valid world pointer, or plausible XYZ. The desktop applies this observed value even when the combined level/position snapshot is temporarily unavailable. This covers transition frames where the player telemetry can fail while the global counter remains readable. It retains the existing read-only process access, verified executable check, and stable pointer-chain check. The normal 100 ms monitor cadence is unchanged. This improves Gizmo's counter refresh only; it does not refresh Pitfall's own HUD after a direct edit. A live pickup and Shaman-purchase check with this candidate remains pending.
