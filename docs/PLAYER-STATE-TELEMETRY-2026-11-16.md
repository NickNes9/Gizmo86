# Native player state telemetry - 2026-11-16

## Evidence

Historical source: artifacts/research/runtime-r00b-20261005/module.bin; SHA-256 5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909; flat base 0x400000. Function metadata names from Gizmo86.Core/Scripts/ScriptTables.json (Helco/Pitfall attribution); native structure/caller lead from DaveUltra/PTLE EIPlayer.h. Independent native disassembly confirms the behavior below.

The native state getter at 0x4C1220, EIHarry slot +1A4, returns a signed SHORT at actor+3DC. IsHarryJumping passes 9 to the common comparison helper at 0x4E91D0; IsHarryDying passes 55. CrocEatingHarry directly compares the same getter against 37. The 48-byte state table at 0x8EAB38 has 146 contiguous rows with matching index values and bounded ASCII names. These names describe states, not historical counters.

Important limitation: the registered KillHarry wrapper at 0x4E9860 performs a constant true assertion check and returns without changing Harry. It is a no-op in this captured implementation and must not be used as a functioning death/control API solely on its name.

## Implemented

Developer Tools now displays the current player state number and game-owned ASCII name. Read-only optional telemetry checks the live getter vtable target/body, signed field, row index, image-bounded name pointer, printable NUL-terminated text, and state consistency across the read. Existing actor/world/lifecycle checks cover the enclosing sample. Unrecognized profiles do not disable XYZ/level telemetry. The normal ~100ms cadence can miss brief states and is not used to count jumps/deaths.

Native player_state_observation.h provides an opt-in -PlayerStateTrace build. It wraps EIHarry slot +198 (0x4B1D60) with exact complete-body/getter signatures, reads before/requested/after, preserves the native BYTE return, records QPC timing and nested depth, and caps logging at 256 changed call results. It never requests an action, alters a state, or increments a user-facing kill/death counter. Direct calls bypassing the vtable and field writes elsewhere may escape observation. Nested call results must not be naively summed as independent actions. Normal builds exclude this hook.

Desktop Release compilation: 0 warnings/errors. Opt-in i386 trace compilation succeeded (452608 bytes, required Direct3D exports) and focused independent ABI review found no defect. No game/controller run, state-name display acceptance, or statistic acceptance obtained. Published test package predates these changes; no new release build in this batch.

## Next combined capture

Inspect idle/walk, single jump then landing, roll, attack/rising strike, canteen/sling if available, one ordinary hit, then a single controlled death/respawn if practical. Correlate UI state and optional state-switch log against actual actions. Crocodile/quicksand/fall causes require separate observed cases. Enemy kill attribution and projectile-shot events remain unresolved.

## Historical state catalog

| Index | Game name |
| --- | --- |
| 0 | idle |
| 1 | idlezen |
| 2 | idlescratch |
| 3 | idledance |
| 4 | idledbit |
| 5 | idledance2 |
| 6 | idlestartle |
| 7 | idletired |
| 8 | walkrun |
| 9 | jumping |
| 10 | landing |
| 11 | falling |
| 12 | quickturn |
| 13 | climbing |
| 14 | flailing |
| 15 | slingidle |
| 16 | slingwalk |
| 17 | slingsuper |
| 18 | slingintro |
| 19 | slingaim |
| 20 | slingstrike |
| 21 | hanging |
| 22 | crouhidle |
| 23 | switchweapon |
| 24 | weaponintro |
| 25 | weaponexit |
| 26 | jumpintro |
| 27 | doublejump |
| 28 | superjumpout |
| 29 | superjumpoutintro |
| 30 | vinedisumount |
| 31 | freeze |
| 32 | hit |
| 33 | swimhit |
| 34 | shock |
| 35 | shockland |
| 36 | idleturn |
| 37 | crocbite |
| 38 | pushing |
| 39 | strikecharge |
| 40 | strikecharge |
| 41 | strikespinintro |
| 42 | strikespinloop |
| 43 | strikespinoutro |
| 44 | strikespinend |
| 45 | lookaround |
| 46 | holdidle |
| 47 | strikerisingkick |
| 48 | strikedown |
| 49 | strikejump |
| 50 | strikecrouch |
| 51 | crouchstandup |
| 52 | crouchintro |
| 53 | sneakintro |
| 54 | swimming |
| 55 | dying |
| 56 | icepicking |
| 57 | vineswing |
| 58 | ladderclimb |
| 59 | ladderdistop |
| 60 | laddermounttop |
| 61 | scorpgrab |
| 62 | breakfromscorp |
| 63 | crocgrab |
| 64 | crocbuckharry |
| 65 | thrashbycroc |
| 66 | throwthrash |
| 67 | eatenbycroc |
| 68 | risewithcroc |
| 69 | breakfromcroc |
| 70 | crocstruggleloop |
| 71 | launchfromcroc |
| 72 | killedbycroc |
| 73 | vineclimb |
| 74 | throwintro |
| 75 | throwidle |
| 76 | throwrelease |
| 77 | thrownfromground |
| 78 | thrownfrombeast |
| 79 | droppedfrombeast |
| 80 | beastdroppedland |
| 81 | beastgrab |
| 82 | begingrab |
| 83 | grab |
| 84 | vineintro |
| 85 | snaptolever |
| 86 | leveridle |
| 87 | levermove |
| 88 | walktotarget |
| 89 | submerge |
| 90 | dubjumpstrike |
| 91 | dubjumpstrikeland |
| 92 | sinking |
| 93 | pickspin |
| 94 | pickspinintro |
| 95 | pickspinoutro |
| 96 | dizzyidle |
| 97 | vineclimbTOIDLE |
| 98 | vineclimbIDLE |
| 99 | ballroll |
| 100 | shieldwalk |
| 101 | shieldidle |
| 102 | shieldstrike |
| 103 | shieldjump |
| 104 | shieldjumploop |
| 105 | shieldjumpland |
| 106 | shieldhit |
| 107 | raftintrofalling |
| 108 | raftintroland |
| 109 | raftwater |
| 110 | raftland |
| 111 | swimufo |
| 112 | crushedIntro |
| 113 | crushedMiddle |
| 114 | crushedPopUp |
| 115 | tikiballintro |
| 116 | tikiballroll |
| 117 | tikiballexit |
| 118 | cinematic |
| 119 | dizzywalk |
| 120 | coughwalk |
| 121 | coughidle |
| 122 | batidle |
| 123 | batwalk |
| 124 | toss |
| 125 | frozenintro |
| 126 | frozendroped |
| 127 | frozenland |
| 128 | frozenexit |
| 129 | bigshockintro |
| 130 | bigshockdroped |
| 131 | bigshockland |
| 132 | bigshockexit |
| 133 | backflipstart |
| 134 | backfliploop |
| 135 | backflipland |
| 136 | canteenempty |
| 137 | bumphead |
| 138 | hitknockbackintro |
| 139 | hitknockbackloop |
| 140 | hitknockbackland |
| 141 | slingpunch |
| 142 | dyingquicksand |
| 143 | celebratepurchase |
| 144 | deathfall |
| 145 | facetarget |