# PC load-request observer - 2026-11-16

## Provenance and measured ABI

Lead: archived DaveUltra/PTLE ModLoader call-site design, documented in RANDOMIZER-LEVEL-SELECT-RESEARCH.md. No third-party implementation copied. Independent Capstone inspection of artifacts/research/runtime-r00b-20261005/module.bin (SHA-256 5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909, flat base 0x400000) shows the call at 0x5ECC70 pushes a flag from owner+0xA8, then a destination value from owner+0xA4, and invokes 0x5EBA90 with owner in ECX. The target stores its first argument to owner+0x60, consumes the low byte of its second argument and returns ret 8. These are not two CRC arguments: the second is a byte-valued transition option. Its exact gameplay meaning is unresolved. The previous-area CRC is not established by this call signature.

## Implementation

level_load_observation.h wraps this one call site, logs up to 128 requests with sequence, QPC/frequency, monotonic milliseconds, destination and flag, then forwards the original arguments once. It never selects or redirects a level, applies a seed, or changes previous-area data. Calls beyond the log cap are still forwarded. Logging a request does not prove the load completed or that the requested route is traversable.

Installation is inside the existing fingerprint-validated engine bridge, with additional exact live-byte checks for the 38-byte caller block and the complete 275-byte loader body ending ret 8. Only the CALL displacement is changed; opcode, original body and return behavior remain intact. The observer is skipped in the existing runtime-hooks-off baseline or on any signature mismatch. An independent focused review confirmed historical signature bytes and x86 argument order. Observer source compiled in a staged i386 helper with required exports; no game launch or current-process argument observation obtained. Current published test package predates this source addition.

## Next evidence

On a normal PC transition, retain the PC level load request log line and correlate destination with CurrentLevel after loading. Include load-save, new-game, ordinary doorway and return visit cases; verify loading/focus timers and source/destination identities. Preserve native arguments and save behavior. This supports future seeded loader mapping and precise loading-boundary timing; it does not enable playable randomization. Runtime-eligible route counts remain unchanged until actual proofs are recorded.