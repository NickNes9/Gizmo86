# Gizmo extension interface — research only

Updated: 2026-11-24

## Finding

Gizmod's project is a native mod loader: it loads individual `.asi` modules into Pitfall's process. Its README requires installing files into the game folder and running an installer as administrator. That is a useful comparison for feature organization and event APIs, but copying this loading model into Gizmo would couple desktop extensions to the game's address space and enlarge the risk of crashes, stale pointers, and executable-version mismatch.

Gizmo has a different existing boundary: the desktop app performs user-facing workflows and validated Windows process checks, while the x86 D3D9 helper owns in-game callbacks and guarded native operations. Existing one-shot requests use per-process named shared-memory channels. The supported runtime is currently Windows x64 desktop + 32-bit game helper. This boundary should remain the extension seam.

## Recommended design if extensions proceed

1. Begin with declarative extensions, not arbitrary code execution. An extension manifest can add a named workspace/action, settings, and documented event subscriptions using a versioned schema.
2. Keep game-affecting work in a fixed set of typed helper commands. Each command continues to validate process identity, supported executable fingerprint, current game state, and native object lifetime before it touches the game.
3. Route app extensions out of process over a versioned named pipe or equivalent local IPC. A worker may request approved operations; it never receives raw game pointers or unrestricted process memory access.
4. Publish a bounded event stream with stable event IDs, timestamps, level ID, and versioned payloads. Start read-only (level loaded, item collected, purchase result, damage/death, enemy transition, projectile fired, ability unlock), then separately review any write-capable request.
5. Require an explicit per-extension capability grant, with disable/uninstall and a visible compatibility status. Reject unknown API versions and executable fingerprints by default.
6. Keep extension data in an app-owned directory and expose a save-data API only after the save format/version and rollback policy are documented.

## What not to implement yet

Do not load arbitrary native or managed DLLs into Pitfall. Do not expose arbitrary address writes, executable patching, unrestricted file access, or unsandboxed script evaluation to an extension. Do not make a plugin ecosystem a prerequisite for the current Gizmo feature set.

## Decision

Treat this as future architecture research, not an implementation commitment. First stabilize the current typed helper requests and event evidence. A small external worker API can be prototyped later if there is a concrete extension that cannot be expressed with a declarative manifest and existing typed operations.

## Sources

- DaveUltra, PTLE Mods README (mod installation, `.asi` modules, administrator installer): https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/README.md
- DaveUltra, Gizmod changelog (plugin interface, event-driven API, save and inventory interfaces): https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/CHANGELOG.md
- Gizmo implementation boundary: `native/d3d9proxy/engine_bridge.h`, `native/d3d9proxy/live_map_teleport.h`, `native/d3d9proxy/live_item_randomizer.h`, `src/Gizmo86.Desktop/PcLiveResourceAmountService.cs`.

This note describes an architecture recommendation based on those local Gizmo sources and the linked public README/changelog. It has not been implemented or validated as a security boundary.