# PC save data and Gizmo-owned placement state

Updated 2026-11-19. Read-only investigation into using Pitfall's own save system for per-level spawned pickups and other Gizmo placement records. No save file was modified and no game was launched.

## Findings

The PC save file is structurally understood only at a coarse level. The installed copy at D:\Games\Pitfall - TLE\Game\Save\save.dat was 394,240 bytes (0x60400) when inspected. That size is consistent with a 0x400-byte prefix followed by four 0x18000-byte regions. Candidate region starts are 0x400, 0x18400, 0x30400, and 0x48400; the first region's apparent data begins at 0x800. Some header words differ between two historical saves, but their meaning, slot selection, checksums, and serialization rules are not established. A standard CRC32 over bytes 4 through end did not explain the first header word. This is not enough evidence to edit or generate save.dat safely.

A better lead is the game's native save-variable manager. The archived DaveUltra PTLE PC source in artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source defines ESaveGameMan accessors keyed by level CRC, instance ID, and a CRC32 hash of a variable name, with integer and float values. Its SetVar implementation selects one of two internal maps using an imm boolean. The meaning of that flag, map-to-file serialization, and mapping to a user-visible save slot are not documented by the inspected source.

The same source tree's EInstance wrappers call that manager for object variables. A separate historical PC module trace shows EITreasureIdol initialization reading its "grabbed" variable through the native instance getter. This is strong evidence that the game uses save variables to remember authored pickup state. It does not prove that arbitrary Gizmo-created entities can persist through the same path.

The archived Gizmod SaveManager wrapper uses the manager to store namespaced mod values in the game save and passes instance ID zero for plugin-wide values. That demonstrates a community mod's intended game-save integration, but the wrapper does not resolve active-slot selection for Gizmo or establish a stable per-placement record format.

The archived TreasureHunt example creates idols at chosen XYZ coordinates and assigns generated IDs. Its collection listener stores collected IDs in a process-local set, which resets with the process. It therefore demonstrates placement and same-session tracking, not persistence across a game restart. See RANDOMIZER-PICKUP-PLACEMENT.md for the ID collision and world-registration analysis.

## File observations and provenance

- Inspected game save: D:\Games\Pitfall - TLE\Game\Save\save.dat, 394,240 bytes, SHA-256 8A0A2BB6883B0B16618E144EED3A4352DB3C96E46CC21C48F7B8D8565EF1D31D. Read-only inspection; the game was not running.
- A historical archived save has the same length and a different SHA-256, 2893D92F7AA3A691773966AC951CC13176E22194076AE2529C2E5AA760C6D24A. It is not a substitute for the installed save.
- The native API source and Gizmod wrapper are archived community code by DaveUltra; the wrapper comments and project headers also credit Avasam and other contributors. These source files are not a guarantee that their fixed addresses or ABI match the currently supported executable.
- The EITreasureIdol "grabbed" observation came from a historical R00B module capture without a contemporaneous PID/build manifest. It is static evidence, not live confirmation for the installed game.

## Recommended design

Keep placement definitions in Gizmo until the game-side persistence path is proven. Each placement needs a level CRC, stable placement ID, entity/reward type, coordinates, rotation, and a collected flag. On pickup, allow the game's normal collection routine to run, then persist the collected flag using a game-owned save variable keyed by that level and stable ID. On loading the level or save, omit placements already recorded as collected. A save from before collection should still restore the pickup.

If the native manager proves usable, prefer calling its variable API from a verified game-thread helper and let Pitfall serialize the value into its active save. Do not write guessed bytes directly into save.dat. Namespaced variable names should prevent collisions. Never assume the two internal maps are save slots until the serialization code proves it.

## Remaining proof before implementation

1. Match the native manager functions, object layout, and calling convention to the exact supported executable and loaded module.
2. Trace how the manager's two maps are serialized and restored; determine what imm means and how the current save slot is selected.
3. Use a backed-up disposable save to set and read one harmless test variable. Confirm it survives level changes, returning to the menu, closing the game, and restarting into the same slot.
4. Confirm the collectible path can write a stable per-placement marker and that a collected pickup remains absent after a full restart. Check that an earlier save still restores it.
5. Keep save backup/restore explicit and verify the file hash before and after each controlled trial.

Until those steps pass, this remains a research direction rather than an implemented save editor. The native-save route is promising; direct binary save editing is not yet safe.

## Primary source references

These are the archived community source files used for the API and pickup observations; they are research references, not current-build ABI guarantees:

- [DaveUltra ESaveGameMan.cpp](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/ptle/src/ESaveGameMan.cpp) — hashed per-level/per-instance variables and integer/float accessors.
- [DaveUltra EInstance.h](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/ptle/EInstance.h) — instance save-variable wrappers and object identity fields.
- [DaveUltra EITreasureIdol.h](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/ptle/EITreasureIdol.h) — authored idol collection state interface.
- [Gizmod SaveManager.h](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/gizmod/save/SaveManager.h) and [SaveManager.cpp](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/gizmod/save/SaveManager.cpp) — plugin-namespaced values stored through the game's save manager.
- [TreasureHunt main.cpp](../artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/TreasureHunt/main.cpp) — chosen XYZ placements, generated IDs, and session-only collected-ID tracking.
- [RUNTIME-R00B.md](RUNTIME-R00B.md) — provenance caveats for the historical module capture used to observe the idol's “grabbed” read.

## Follow-up audit: save maps, flag, and slot identity

A second read-only pass through the archived DaveUltra PC source confirms that ESaveGameMan helper reads and writes use imm=false for m_saveLocation1 and imm=true for m_saveLocation2. This is only a selection between two in-memory TreeMap objects. The available source does not define what imm means. The Randomizer uses both values for different level variables, but that usage does not explain whether the maps represent immediate, temporary, checkpoint, or any other persistence category.

The archived ESaveGameMan.h declares five unnamed virtual methods, including two buffer-shaped signatures, but the archive provides no implementations or callers that establish their roles. The matching engine functions are fixed-address bindings in ESaveGameMan.cpp; the function bodies are in the binary. A source-wide search found no serialization/file-I/O implementation or UI logic mapping these maps to a save slot. Gizmod's SaveManager wrapper retrieves a presumed current manager from a fixed global and exposes namespaced get/set calls, but no slot number, path, or identity.

Evidence: archived shared/ptle/src/ESaveGameMan.cpp lines 62-133; shared/ptle/ESaveGameMan.h lines 14-24 and 42-51; shared/gizmod/save/SaveManager.cpp lines 11-52; Randomizer/rando/item_rando.cpp around lines 302 and 310. The helper's map selection is high-confidence for this archived source. Any interpretation of imm, persistence semantics, or active slot remains unproven, and fixed addresses are not current-build authorization.

## 2026-11-27 PC container metadata and profile-backed saves

### Native writer evidence

A read-only disassembly of the saved PC R00B module at `artifacts/research/runtime-r00b-20261005/module-analysis.pe` narrowed the outer container layout. This is static evidence for that captured module, not a live trace of the installed executable.

- The native writer allocates and writes a `0x60400` byte buffer to `Save\\save.dat`.
- It builds four `0x24`-byte slot metadata records, copied at offsets `0x400 + slot * 0x18000`.
- The native code stores hours, minutes, and seconds in the first three 32-bit words of each record. It forms these from a total-seconds value by repeated division by 60.
- The writer sets byte `+0x20` of the currently written slot record to zero. In the inspected installed save, the populated slot has zero there and the three empty slot records have one. The reader therefore treats zero as populated and one as empty; other flag values remain unknown.
- The chosen slot payload begins at `0x800 + slot * 0x18000` and is bounded at `0x17C00` bytes. The writer calls helper `0x5E3AA0` with that buffer and capacity; the helper dispatches through the save-manager object at global `0x920058`, vtable offset `+8`, with two enabled flags. The matching load path calls `0x5E3AF0` with the same payload capacity and dispatches through that object's vtable offset `+4`. This identifies the native save-manager serialization boundary and the read/write directions, but not the serialized map layout or gameplay fields.
- Header words at offsets `+0x0C` through `+0x1C`, the leading `0x400` bytes, any integrity/checksum scheme, and the serialized gameplay payload are still unknown. The tool keeps those bytes opaque.

The installed file was re-read without modification: 394,240 bytes (`0x60400`), SHA-256 `8A0A2BB6883B0B16618E144EED3A4352DB3C96E46CC21C48F7B8D8565EF1D31D`. Slot 1's metadata decodes as 00:08:51; slots 2–4 have the observed empty flag. This does not prove that an arbitrary edited header or payload is accepted by the game.

### Gizmo profile/save handling added in source

`Gizmo86.Core.GameProfiles.PcSaveContainerReader` now reads the known outer structure without writing it. The profile page can show the four in-game slots, confirmed play time, byte length, SHA-256, and the remaining raw header words. Import accepts only the known `0x60400`-byte PC container.

`GizmoProfileStore` provides unlimited named save snapshots under the user's local Gizmo data folder. Each profile stores its launcher path and a general JSON settings bag; the WinForms profile page currently saves/restores the game's captured registry settings and Gizmo display draft there. Before launch, Gizmo verifies the selected snapshot hash, copies the install's existing save into a timestamped backup, and atomically places the selected snapshot at `Save\\save.dat`. After Pitfall exits, Gizmo captures changed bytes as a new auto-save snapshot, preserving older copies. If Gizmo closes before the game, a pending capture is recovered on the next start after Pitfall is no longer running.

These changes support choosing, importing, exporting, and launching from whole save-file copies. They do **not** yet edit inventory, progress, health, or arbitrary serialized values inside a save. Those fields need further native serialization analysis and a disposable-save differential trace before byte-level editing is safe. No game save was written during this source change.

### Save-manager serializer call chain

The writer's slot selection and payload call were rechecked in the R00B module without Ghidra. Save helper `0x5E3AA0` calls the save-manager virtual method at vtable `+8`; the paired helper `0x5E3AF0` calls vtable `+4`. The save path at `0x571490` passes a payload buffer with capacity `0x17C00` to the former, while the load path at `0x572430` passes the selected slot's payload buffer and the same capacity to the latter. The filename/open/read/write work remains in the surrounding save UI routines.

The matching archived `ESaveGameMan` declaration describes vtable `+4` as `func_unknown0(buffer, int, bool)` and `+8` as `func_unknown1(buffer, int, bool, bool)`, and declares two `TreeMap` members. Its helpers key variables by a combined hash of level CRC, instance ID, and CRC32 variable-name hash. `TreeMapNode` exposes a key hash and stored pointer; `ESaveGameVar` exposes one 32-bit value, but neither source provides the manager's serialization implementation or the binary record layout.

This narrows where field decoding should continue: resolve the exact manager implementation behind these two virtual methods, then identify the tree/map entry encoding and compare a disposable save before and after one controlled in-game change. The captured module has a stale runtime manager pointer and cannot resolve that object's live vtable target on its own. This remains static evidence for the captured R00B module and archived DaveUltra declarations; it is not a verified ABI for another executable build.
