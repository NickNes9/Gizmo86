# PC save-variable research — 2026-11-24

## Current Gizmo state

Gizmo persists application settings and play-session/statistics data outside Pitfall's native
save files. There is no PC native save-manager bridge or named save-variable API in the current
`src/` or `native/d3d9proxy/` code. The game-save editing work remains unimplemented.

## Archived Gizmod lead

The locally preserved DaveUltra PC source contains a distinct `SaveManager` wrapper that prefixes
custom names with `systemName + '.' + name`. Its native save manager exposes typed integer and
float getters/setters, including global/current-instance and `(levelCRC, instanceID, nameHash,
imm)`-scoped overloads. The archived source locates the manager at global `0x920058` and describes
TreeMap-backed values that are inserted or updated. Its changelog says namespaced custom values can
persist in the save.

These addresses and function details are research leads only. They are not tied to Gizmo's exact
supported European PC executable fingerprint and have no current Gizmo signature/ABI validation.
Do not call the archived addresses directly or write save data from Gizmo's background process.

## Safe investigation sequence

1. On the exact supported PC executable, identify the live save-manager pointer and instance
   identity using a bounded, read-only game-thread request.
2. Verify a typed getter with a known existing value, then confirm its level/global scope and
   missing-key behavior. Preserve distinctions among missing, wrong-type, and unreadable values.
3. Only after those reads match a known game save, try one namespaced integer sentinel on a backed
   up disposable save, using Gizmo's one-shot game-thread request channel.
4. Save, reload the level, exit and relaunch Pitfall, and verify the sentinel's intended lifetime.
   Compare the native save before and after; retain a tested rollback copy.
5. Add writes only for bounded, allowlisted `gizmo86.<feature>.<key>` names with an explicit value
   type. Leave `imm`/instance scope disabled until its meaning and serialization behavior are
   established.

The game save's serialization callback and durability semantics are not identified yet. No save
manager hook, write path, test save, build, or runtime capture was created for this research.
Ghidra was not used.
