# PC instance AABB overlay candidate — 2026-11-17

## What changed

Gizmo now exposes an off-by-default `Show instance AABBs (debug)` Graphics setting. When enabled, the matching 32-bit PC helper reads the active level's registered-entity index and draws candidate `EInstance+0x3C` bounds as red D3D9 line boxes. This is a debug experiment and does not modify the game objects.

## Guard and limits

- The helper requires the existing normalized executable fingerprint, the expected image base, and the exact 57-byte entity-registration function signature used by Developer Tools' read-only entity reader.
- The observer runs on a background thread at 500 ms intervals. It caps entity traversal at 4,096 entries and displayed bounds at 192.
- It verifies the active character type, level vtable/CRC, initialized lifecycle, and entity-list header before and after traversal. An invalid pointer, changed identity, failed read, or transition clears the published box list.
- Reads use `ReadProcessMemory` against the current process. No AABB, entity, tree, flag, or Havok field is written.
- D3D9 `SetTransform` is observed only to cache plausible view and perspective matrices. The `EndScene` renderer captures/restores device state and uses depth-tested red lines. The setting remains off by default.
- The source field is described as a candidate engine AABB. Its world-space alignment and exact relation to collision response are unverified; this feature must not be described as a true Havok or mesh-collision display.

## Build and evidence

- Candidate package: `artifacts/candidate-builds/pc-instance-aabb-overlay-20261117-r4`.
- The package carries the accumulated r3 Files/JBSP/font, wireframe, effector, free-camera, and entity snapshot work. Earlier candidates and the standard publish are untouched.
- Native helper build succeeded as i386 and retained both undecorated D3D9 exports.
- Desktop Release build succeeded with zero warnings/errors. `InstanceBoundsDebugRoundTripsAndDefaultsOff` passed 1/1. The manifest verifies 431 payload files (432 package files including the manifest).
- Pitfall was not launched. Box visibility, world alignment, level-transition behavior, and any performance cost remain for the paired `FREE-CAMERA-TEST.html` acceptance run.

## Merge status

The source repository has only `main`, tracking `origin/main` at `31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`. Other dated folders are built packages rather than source branches. The working tree contains many uncommitted changes across unrelated project tasks, so no wholesale commit or push was made. No additional source version was ready for a safe merge.

## Provenance

The field and tree layout come from DaveUltra's user-supplied `PTLE Ghidra PC.gzf`, specifically the exported bound-tree/level-loader function analyses. Only the selected function subset was byte-cross-checked against the preserved matching European PC image. See [the full bound-tree research](PC-BOUND-TREE-DEBUG-VISUALIZATION-2026-11-17.md) for addresses, source distinction, and unresolved collision semantics.
