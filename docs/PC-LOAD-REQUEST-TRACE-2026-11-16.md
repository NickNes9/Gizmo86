# PC load-request observer - 2026-11-16

## Provenance and measured ABI

Lead: archived DaveUltra/PTLE ModLoader call-site design, documented in RANDOMIZER-LEVEL-SELECT-RESEARCH.md. No third-party implementation copied. Independent Capstone inspection of artifacts/research/runtime-r00b-20261005/module.bin (SHA-256 5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909, flat base 0x400000) shows the call at 0x5ECC70 pushes a flag from owner+0xA8, then a destination value from owner+0xA4, and invokes 0x5EBA90 with owner in ECX. The target stores its first argument to owner+0x60, consumes the low byte of its second argument and returns ret 8. These are not two CRC arguments: the second is a byte-valued transition option. Its exact gameplay meaning is unresolved. The previous-area CRC is not established by this call signature.

## Implementation

level_load_observation.h wraps this one call site, logs up to 128 requests with sequence, QPC/frequency, monotonic milliseconds, destination and flag, then forwards the original arguments once. It never selects or redirects a level, applies a seed, or changes previous-area data. Calls beyond the log cap are still forwarded. Logging a request does not prove the load completed or that the requested route is traversable.

Installation is inside the existing fingerprint-validated engine bridge, with additional exact live-byte checks for the 38-byte caller block and the complete 275-byte loader body ending ret 8. Only the CALL displacement is changed; opcode, original body and return behavior remain intact. The observer is skipped in the existing runtime-hooks-off baseline or on any signature mismatch. An independent focused review confirmed historical signature bytes and x86 argument order. Observer source compiled in a staged i386 helper with required exports; no game launch or current-process argument observation obtained. Current published test package predates this source addition.

## Next evidence

On a normal PC transition, retain the PC level load request log line and correlate destination with CurrentLevel after loading. Include load-save, new-game, ordinary doorway and return visit cases; verify loading/focus timers and source/destination identities. Preserve native arguments and save behavior. This supports future seeded loader mapping and precise loading-boundary timing; it does not enable playable randomization. Runtime-eligible route counts remain unchanged until actual proofs are recorded.

## Caller capture plan — 2026-11-19

The local PC flat image (`artifacts/research/runtime-r00b-20261005/module.bin`, base `0x400000`) has 17 direct `CALL` references to the queue routine at `0x5ED5D0`. The caller addresses are:

`0x4A09BA`, `0x4A0A9F`, `0x4A0B40`, `0x4A2411`, `0x4A24F7`, `0x4A2597`, `0x4A438A`, `0x4A446F`, `0x4A4510`, `0x4A5A5B`, `0x4A5B41`, `0x4A5BE1`, `0x4A7F14`, `0x4A7FF9`, `0x4A8099`, `0x517E22`, and `0x53E114`.

`0x53E114` is inside the script command `Script_LoadLevel` at `0x53E0E0`. All 17 direct call instructions validate against the same target in the preserved flat image. The RC9 helper candidate checks the queue routine's exact 47-byte body and all 17 call targets before installing an observer at those call sites. Each `PC level load enqueue` line records a sequence, caller address/RVA, source, destination, option, owner and arrival-selector sample; it forwards the original arguments unchanged. The existing consumer observer still records when the engine accepts the queued request. The route checklist captures a save load, an ordinary transition in each direction and one distinct transition if available.

This identifies the direct callers exercised by that route and separates request creation from request consumption. It is not proof that computed/indirect calls do not exist, and it does not enable direct level changes. The immediate Map picker still needs a verified game-thread dispatch point, source/destination/entrance rules and a safe completion signal. Do not call `0x5ED5D0` externally until those runtime conditions are established.

Build-specific static evidence: Ghidra function labels from DaveUltra's database are not applied to the 16 non-script call sites without byte-level cross-checks against the target function bodies. The runtime trace will preserve their actual caller addresses for that mapping work. See [`DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md`](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md) for the database identity limits.

## RC9 live route results — 2026-11-19

The RC9 checklist and the local Pitfall log record the following transitions. The log confirms that the 17-site observer installed. Each enqueue was followed by the engine's load request for the same destination and flag.

| Transition | Enqueue caller | Destination | Arrival selector | Queue to request |
| --- | --- | --- | --- | ---: |
| Altar of Huitaca → Native Jungle | Script_LoadLevel at `0x53E114` | `0AF1CCFF` | `70EBFCA3` | 15 ms |
| Native Jungle → Altar of Huitaca | Script_LoadLevel at `0x53E114` | `70EBFCA3` | `0AF1CCFF` | 15 ms |
| Altar of Huitaca → Great Tree | Script_LoadLevel at `0x53E114` | `3292B6C9` | `70EBFCA3` | 16 ms |

All three use option 1 and owner `0x917028`. This confirms the same queue path across three natural transitions. The report marks menu reload as completed, but the log has no separate enqueue or consume record for it, so the menu caller remains unidentified. A manual Map action can use the natural transition path as its starting point. It still needs a verified dispatch point on the game thread and valid entrance data for each destination.

Evidence: user-supplied RC9 route report and local `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log`, lines 23–24, 323–325, 336–338 and 375–377.
