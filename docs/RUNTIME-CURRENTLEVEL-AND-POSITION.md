# Current level and Harry position telemetry

Updated 2026-10-21 from a read-only source audit and telemetry implementation. Runtime values have not yet been accepted in gameplay.

## Current level

The embedded PC script table identifies table 2, function 34 as GetCurLevel(), with no arguments and a resource return. A focused source search found Gizmo has script asset readers/disassemblers and the function catalog, but no PC event-script VM dispatcher or execution-result reader. Decoded scripts call it and compare the returned resource with level-specific resource constants. This is enough to define a future Gizmo telemetry value such as:

CurrentLevel=<level resource key>

The preserved PC headers provide a native read path: EInstance declares `ERLevel* m_world` at offset `+0x0C`, and the player actor inherits EInstance. ERLevel inherits EResource, whose `m_crc` field is also at `+0x0C`. The community type table identifies ERLevel's vtable at absolute `0x8A5D08`; the supported executable's existing vtable checks establish the same module-relative convention, giving ERLevel vtable RVA `0x4A5D08`. A guarded reader can validate the actor, read `actor+0x0C`, validate the ERLevel vtable, and return the level CRC from `world+0x0C` without invoking script VM code.

Gizmo polls a guarded read-only snapshot once per second while the matching Pitfall process is open. It exposes `CurrentLevel` and `CurrentLevelName`, raises `CurrentLevelChanged(previous, current)` when the validated ERLevel CRC changes, and returns level, name, XYZ, and freshness through `control status`. The one-shot CLI route `control telemetry read` remains available for explicit captures. The retail level CRC/name table is now included in Gizmo; live values and ordinary area changes still need acceptance in gameplay.

`GetCurLevel` remains an event-script VM function, not a native function address or verified external calling convention. Do not call it directly or replay a whole event script from Gizmo. The native actor-to-world route avoids that call entirely.

Gizmo's speedrun timers now use this telemetry. The global elapsed timer and per-level visit splits persist in Gizmo settings rather than the game save. Splits append on each observed loaded-level entry, so a repeat visit gets a new row. They pause when level telemetry is no longer fresh; the exact transition/loading behavior still needs live acceptance. See the timer note.

## Harry XYZ position

The existing PC player monitor already identifies the player actor through a supported-build module RVA and exact vtable check. The actor root is at module RVA 0x517034, its expected vtable is module RVA 0x47D300, and the health/canteen service independently validates the player object and its hotbar at +0x93C.

The preserved PC mod source directly asserts sizeof(EICharacter) == 0x2F0 and sizeof(EIPlayer) == 0xB30 in check.cpp. EIPlayer declares three Vector4f matrix rows before m_positionPlayer; Vector4f is 0x10 bytes, so the field lands at 0x2F0 + 0x30 = actor +0x320. The existing health maximum at +0x634 and hotbar pointer at +0x93C independently agree with the following EIPlayer field layout used by Gizmo. This is strong structural evidence for the offset, beyond the field name alone.

The read-only telemetry reader applies the exact executable/player/gameplay guards and reads the 16-byte vector at actor +0x320. It rejects non-finite/out-of-range values and rechecks the player and level pointers before returning. The world-space XYZ interpretation still needs confirmation in live gameplay. Compare `control status` or `control telemetry read` while standing and walking; keep the fourth component as raw investigation data, not a map coordinate. The initial 1 Hz polling rate is for level changes; a map may need a higher coordinate sample rate after performance is observed.

The script table also lists table 6, function 64 as GetHarryPos(), with no arguments and a vector return. Like GetCurLevel, this is a VM entry rather than a safe native call. Once the interpreter dispatch is traced, compare its returned vector to the +0x320 candidate during the same gameplay movement capture. Agreement would strengthen the world-coordinate mapping.

## Recommended implementation order

1. Run `control status` or `control telemetry read` in gameplay; record the CurrentLevel CRC/name and XYZ while standing.
2. Walk a known path and read again; verify position changes smoothly and follows visible movement.
3. Change area twice in the same process; verify the CurrentLevel CRC/name changes for each transition and remains stable after loading.
4. Verify the global timer pauses during loading and a fresh visit split starts once telemetry recognizes the loaded level. Return to an earlier area and verify a new visit is appended.
5. Keep the top-down map and custom hints gated on the live level/position checks; these timers do not depend on save-slot identity because their totals are stored in Gizmo.

## Evidence

- src/Gizmo86.Core/Scripts/ScriptTables.json: table 2 / function 34 GetCurLevel; table 6 / function 64 GetHarryPos.
- src/Gizmo86.Desktop/PcLaunchCheatService.cs: player root, vtable and resource guards.
- src/Gizmo86.Desktop/PcLiveResourceAmountService.cs: independent player and hotbar validation.
- artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/ptle/EIPlayer.h and check.cpp: preserved field declaration and explicit EICharacter/EIPlayer size assertions that place m_positionPlayer at +0x320.
- Archived EInstance.h, EResource.h, ERLevel.h, and types.cpp: inherited player-world pointer, level CRC, and ERLevel vtable layout for the read-only CurrentLevel path.
- docs/RUNTIME-TIMER-FEASIBILITY.md: level-source and save-identity boundary.

The new route reads memory only. It does not write game state or invoke script VM functions. No returned level or coordinate has yet been compared with live gameplay observations.

## 2026-10-21 user acceptance and 100 ms refresh

The user confirmed CurrentLevel, Harry XYZ, readable level names, and the current level-aware connections. The desktop now schedules guarded snapshots every 100 ms with an overlap guard; process discovery remains once per second. This new refresh cadence compiles and still needs observation in the updated app. See [acceptance and tracking notes](USER-ACCEPTANCE-2026-10-21.md). Earlier unverified-status statements above are historical.
