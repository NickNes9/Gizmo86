# PC save data and Gizmo-owned placement state

Updated 2026-12-07. Read-only investigation into Pitfall save structure, per-level pickup state, and using the game's own save system for Gizmo placement records. No save file was modified and no game was launched during this update.

## Findings

The PC save file is structurally understood only at a coarse level. The installed copy at <local-path> - TLE\Game\Save\save.dat was 394,240 bytes (0x60400) when inspected. That size is consistent with a 0x400-byte prefix followed by four 0x18000-byte regions. Candidate region starts are 0x400, 0x18400, 0x30400, and 0x48400; the first region's apparent data begins at 0x800. Some header words differ between two historical saves, but their meaning, slot selection, checksums, and serialization rules are not established. A standard CRC32 over bytes 4 through end did not explain the first header word. This is not enough evidence to edit or generate save.dat safely.

A better lead is the game's native save-variable manager. The archived DaveUltra PTLE PC source at <local-path> (in the original project tree, outside this checkout) defines ESaveGameMan accessors keyed by level CRC, instance ID, and a CRC32 hash of a variable name, with integer and float values. Its helper SetVar selects one of two internal maps using an imm boolean. The meaning of that flag, map-to-file serialization, and mapping to a user-visible save slot are not documented by the inspected source.

The same source tree's EInstance wrappers call that manager for object variables. A separate historical PC module trace shows EITreasureIdol initialization reading its "grabbed" variable through the native instance getter. This is strong evidence that the game uses save variables to remember authored pickup state. It does not prove that arbitrary Gizmo-created entities can persist through the same path.

The archived Gizmod SaveManager wrapper uses the manager to store namespaced mod values in the game save and passes instance ID zero for plugin-wide values. That demonstrates a community mod's intended game-save integration, but the wrapper does not resolve active-slot selection for Gizmo or establish a stable per-placement record format.

The archived TreasureHunt example creates idols at chosen XYZ coordinates and assigns generated IDs. Its collection listener stores collected IDs in a process-local set, which resets with the process. It therefore demonstrates placement and same-session tracking, not persistence across a game restart. See RANDOMIZER-PICKUP-PLACEMENT.md for the ID collision and world-registration analysis.

## File observations and provenance

- Inspected game save: <local-path> - TLE\Game\Save\save.dat, 394,240 bytes, SHA-256 8A0A2BB6883B0B16618E144EED3A4352DB3C96E46CC21C48F7B8D8565EF1D31D. Read-only inspection; the game was not running.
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

These read-only archived community source files in the original project tree were used for the API observations; they are research references, not current-build ABI guarantees. The paths below are not inside this checkout:

- <local-path> — hashed per-level/per-instance variables and integer/float accessors.
- ...\src\shared\ptle\EInstance.h — instance save-variable wrappers and object identity fields.
- ...\src\shared\ptle\EITreasureIdol.h — authored idol collection state interface.
- ...\src\shared\gizmod\save\SaveManager.h and SaveManager.cpp — plugin-namespaced values stored through the game's save manager.
- ...\PTLE_Mods\TreasureHunt\main.cpp — chosen XYZ placements, generated IDs, and session-only collected-ID tracking.
- [RUNTIME-R00B.md](RUNTIME-R00B.md) — provenance caveats for the historical module capture used to observe the idol's “grabbed” read.

## Follow-up audit: save maps, flag, and slot identity

A second read-only pass through the archived DaveUltra PC source confirms that its custom ESaveGameMan helper reads and writes use imm=false for m_saveLocation1 and imm=true for m_saveLocation2. This selects between two in-memory TreeMaps; the source does not define what imm means. The native EInstance wrappers do not pass that helper flag: in the captured R00B binary, the engine GetVar/SetVar bindings select the manager map using a global flag at 0x920084 and manager offsets +4 or +0x10. The flag's runtime meaning and which map the native serializer persists remain unknown.

The archived ESaveGameMan.h declares five unnamed virtual methods, including two buffer-shaped signatures, but the archived source provides no implementations that establish their roles. A source-wide search found no serialization/file-I/O implementation or UI logic mapping these maps to a save slot. Gizmod's SaveManager wrapper retrieves a presumed current manager from a fixed global and exposes namespaced get/set calls, but no slot number, path, or identity.

Evidence: archived shared/ptle/src/ESaveGameMan.cpp lines 62-133; shared/ptle/ESaveGameMan.h lines 14-24 and 42-51; shared/gizmod/save/SaveManager.cpp lines 11-52; Randomizer/rando/item_rando.cpp around lines 302 and 310. The helper's map selection is high-confidence for this archived source. Any interpretation of imm, the binary's global map-selection flag, persistence semantics, or active slot remains unproven, and fixed addresses are not current-build authorization.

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

## PC save checksum and populated-slot payload

The R00B save writer at `0x571589` clears file word `+0x00`. It writes the CRC32 of the NUL-terminated string `1.0.12.18-1` (excluding the terminator) at `+0x04`. It then calls `0x6F8DA0` on all `0x60400` bytes and writes the result at `+0x00` (`0x57181F–0x571839`). Both copied containers below confirm the standard CRC32 result with the first four bytes zeroed. The version hash is `0x3B764EF9` in both. Bytes `+0x08–0x3FF` are zero in these copies. SHA-256 identifies the copies independently of the game's checksum.

| Disposable source | SHA-256 | Stored CRC32 | Populated slots |
| --- | --- | --- | --- |
| `artifacts/verification/rc157-interactive-20261203-183537/Game/Save/save.dat` | `7278106cc3ee64eff8076f40ebee9cf8c0079a8df1bc085faee7871d6f2c1802` | `BF525257` | 1, 2, 3 |
| `artifacts/verification/rc158-ghost-inline-smoke/baseline-data`, snapshot `1e33be844d124a109191a7807243abba.dat` | `8a0a2bb6883b0b16618e144eed3a4352db3c96e46cc21c48f7b8d8565ef1d31d` | `7726678F` | 1 |

Static evidence comes from the archived `artifacts/research/runtime-r00b-20261005/module-analysis.pe` in the original project directory. Nine matching-size files under the current checkout's verification directory collapse to the two distinct hashes above. The copies are not a controlled before/after pair.

Each populated payload contains the following sections, in this order. Integers are little endian. Names below describe the byte layout.

1. A 32-bit count, then that many 12-byte records: key, type word, and value word. The keys are strictly increasing. The observed type words are `D6AD6E9D` and `3C988052`. Every populated slot has six records of the second type, including values that have plausible float interpretations.
2. A byte `0B`, a 32-bit count, then a sorted keyed table of typed records. Each record has a 32-bit key, a one-byte tag, six observed bytes `00 00 01 00 00 00`, the value, and a 32-bit `900DBEEF` terminator. Observed tags `i`, `f`, and `r` occupy one value word and `v` occupies three. Some `r` values are arbitrary 32-bit IDs. The three `v` words can be read as floats.
3. Four counted arrays in the order `i`, `r`, `v`, `m`. They use the same record prefix, with `FFFFFFFF` in the key field in every observed array element and no individual terminator. The `m` records have sixteen value words matching 4×4 identity matrices in these samples. One `900DBEEF` terminates the arrays, followed by zero padding to the slot boundary. The gameplay meaning of the array counts is unresolved.

| Copy / slot | Play time | Fixed records | Typed records | Array counts (i/r/v/m) | Parsed bytes |
| --- | --- | ---: | ---: | --- | ---: |
| RC157 / 1 | 00:22:02 | 672 | 136 | 417 / 35 / 44 / 10 | `0x4B43` |
| RC157 / 2 | 00:00:45 | 198 | 8 | 527 / 48 / 49 / 10 | `0x330B` |
| RC157 / 3 | 00:01:36 | 234 | 22 | 513 / 48 / 49 / 10 | `0x34F3` |
| RC158 / 1 | 00:08:51 | 328 | 77 | 468 / 42 / 45 / 10 | `0x3A37` |

The writer at `0x5715CA–0x5715E3` computes slot header `+0x0C` from a float accumulated across level records and converted to an integer after scaling. The writer at `0x5715E7–0x571718` derives `+0x10–0x1C` from three pairs of counters across levels, including a five-point weight applied to one pair. This identifies summary fields and a weighting rule. The exact gameplay labels remain unconfirmed.

### Read-only inspector and next field capture

`python scripts/inspect-pc-save.py <copied-save.dat>` returns JSON with slot headers, raw keys, tags, value words, decoded values for known int32/float32 records, and offsets relative to each slot's payload. Add `--compare <second-copy.dat>` to compare the keyed sections in matching populated slots by key, so an insertion does not appear to change every following byte. Array contents remain available in each individual dump. The inspector recognizes the observed version and checks bounds, keys, typed record headers and terminators. It is independent of profile launch and does not change save-import behavior.

Executed on the two distinct copied containers. Both checksums and all four populated payloads parsed to their terminators with zero nonzero tail bytes. The existing slot-1 comparison has 379 changed fixed-table keys and 74 changed typed-table keys. Four temporary malformed derivatives were also rejected: truncated file, incorrect checksum, oversized record count, and unknown typed tag. The last two were given correct checksums to exercise the payload checks.

For the first named field, capture three snapshots from the same disposable slot and checkpoint: baseline, a save/reload at the same point with no pickup, and a save after collecting exactly one identified idol. Compare by key in the same slot to remove changes also present in the control. Repeat with a different idol or an independent authored instance lookup before assigning the field. Run equivalent isolated captures for one inventory grant and one health upgrade. Checksum and framing alone do not establish safe editing or slot transplant behavior.

The inspector's `--pickup CONTROL AFTER --slot N` mode now performs the three-way comparison. It reports control changes, changes seen only after the pickup, and overlaps, along with array and slot-header changes. A fixture derived in temporary storage exercised that split, rejected identical control/pickup captures and rejected unexpected changes in another slot. Capture instructions are in [the disposable capture folder](../artifacts/verification/pc-save-idol-capture/README.md).

### One-idol capture — 2026-12-06

the tester supplied `baseline.dat`, `control.dat`, and `idol.dat` in the capture folder. All three checksums passed. Slot 1 is the only populated slot. The [comparison JSON](../artifacts/verification/pc-save-idol-capture/comparison.json) records the three container hashes and metadata.

| Stage | Play time | Slot header `+0x14` | File CRC32 |
| --- | --- | ---: | --- |
| Baseline | 00:08:51 | 9 | `7726678F` |
| Control | 00:08:49 | 9 | `767F727D` |
| After one idol | 00:09:52 | 10 | `F99892C8` |

The byte-level comparison confirms file offset `0x414` (slot header `+0x14`) was the only changed byte outside playtime and the file CRC32. The complete slot-1 payload (`0x800–0x183FF`) has SHA-256 `d792b4c40226a6ade5707a22f4d1511b1c96a0103abb0c28d32273f6dcfd4eda` in all three exports. There was no movement in either keyed table, any typed array, or the padding.

This identifies a slot-level counter that responds to a pickup. The native writer's five-point weighting makes a currency balance or weighted progress total plausible, but this capture alone does not distinguish those meanings. A single Shaman purchase and a gold idol capture would help distinguish balance from lifetime progress.

the tester confirmed the pickup was in Altar of Huitaca and remained gone after quitting and reloading slot 1. The supplied XYZ `(9.98, -25.69, -29.25)` matches the ordinary idol at `(9.982772, -25.693918, -29.247406)` within 0.006 game units. The matching ID is `0xF6FD4063`, level `a04`, CRC `0x70EBFCA3`. Source: the version-3, length-checked `EITreasureIdol` group in `artifacts/research/level-export-test-copy-20261113/Levels/a04`. The only other ordinary idol in that group is over 218 units away. The instance ID does not appear as a literal key or value word in either keyed table of the three exports.

Collected-idol persistence is established gameplay behavior. The unresolved question is where the instance state is encoded. Gizmo's `ExportSave` hash-verifies the selected snapshot and copies the entire file without serializing its fields. The archived native load branch at `0x572474–0x5724A3` passes the selected slot's payload directly to the save manager and does not pass the header counter through that call. This rules out Gizmo's export selectively dropping the placement record and gives no support for deriving a specific idol from the header counter alone. A useful next technical capture is to associate the exact file written by Pitfall with the captured and reloaded snapshot, then follow the authored idol's `grabbed` variable through the native serializer. Repeating the observation that collected idols stay gone would add no new evidence.

### Read-only recheck — 2026-12-07

Re-ran the existing three-way inspector against the checked-in `baseline.dat`, `control.dat`, and `idol.dat`. All three containers parsed and passed their stored CRC checks. The slot header counter is still 9 for baseline/control and 10 after the pickup; the keyed tables and typed arrays are unchanged across all three captures. This confirms the earlier conclusion but finds no per-idol key in this save capture. No save was written or modified.

The three capture files and inspector remain unchanged. A read-only audit of the original project tree confirmed the archived C++ files are available at the path listed above; the earlier note that the archive was missing was wrong and is corrected here.

### Per-instance flag found in an older disposable save — 2026-12-07

A separate read-only inspection of `artifacts/verification/rc157-interactive-20261203-183537/Game/Save/save.dat` found key `0x37A0FA5F` in slot 1's first keyed table. It is type `0xD6AD6E9D` (`int32`) with value `1`, at payload offset `0x5B0` (file offset `0xDB0`). Slots 2 and 3 do not contain this key; slot 4 is empty. The file hash is `7278106CC3EE64EFF8076F40EBEE9CF8C0079A8DF1BC085FAEE7871D6F2C1802`, matching the disposable-copy preflight manifest. The manifest says `sameUser: true`; it is still a copied fixture, not the tester's installed save.

The static combine routine and this record agree on `CRC32(LE32(level CRC), LE32(instance ID), LE32(CRC32("GRABBED"))) = 0x37A0FA5F`. It is evidence that the authored Altar idol's `grabbed=1` variable exists in that older copied save. It is a positive single-save observation, not a controlled before/after capture, and does not prove all builds use the same persisted layout.

The Gizmo map still must not merge all four in-game slots into one collected state: there is no verified active-slot reader in the current UI/runtime contract, and doing so could hide an idol for a different slot. Gizmo's own pickup observer does persist a marker after matching an idol-balance increase to one nearby unique placement; `MapProgressStore` stores that observation under the active profile and selected `save.dat` identity, so it can survive a Gizmo restart. That marker is an observation ledger, not a decoded Pitfall flag. It can also be wrong if the same profile-owned `save.dat` is used to play a different native slot. To render native persisted flags safely, Gizmo still needs an unambiguous active native slot (or an explicitly slot-scoped map view), plus bounded checksum/version/table validation before reading the table. The static and copied-save evidence below is not sufficient to infer the active slot during gameplay.

### Static idol variable trace — 2026-12-07

Using Capstone on the archived <local-path> (without Ghidra and without launching the game), the idol code provides a concrete native variable name and key derivation:

- At 0x5977B0, the idol initialization path calls the instance GetVar wrapper with the string at 0x89A2A0, "grabbed", and uses its returned boolean to set the in-memory collected state.
- At 0x597F30, the pickup path calls the instance SetVar wrapper with the string at 0x89A2E8, "grabbed", and integer value 1.
- The instance-key helper at 0x65F950 reads the instance ID from instance+4 and the level CRC from the object's world chain (*(instance+0xC)+0xC). The GetVar/SetVar wrappers then hash those values together with the variable-name hash.
- HashStr_CRC32 at 0x6F8EC0 uppercases ASCII letters and returns a CRC32 result; CombineHashes at 0x65F9A0 packs three 32-bit values and sends the 12 bytes to the raw CRC32 routine at 0x6F8DA0.
- For the authored Altar idol (levelCRC=0x70EBFCA3, instanceID=0xF6FD4063), the normalized "grabbed" name hash is 0x86A9BB5D and the combined candidate key is 0x37A0FA5F.

The candidate key and the raw instance ID were searched in both byte orders across baseline.dat, control.dat, and idol.dat; neither appears in any file. This agrees with the previous finding that all three slot-1 payloads are byte-identical. It does not show that the gameplay flag is absent: the static capture is historical, and the supplied snapshots may not be the exact native file written after that pickup. A later static pass resolved the save-manager serializer below. Do not edit bytes or infer the idol flag from the slot counter.

### Static save-manager serializer — 2026-12-07

Using Capstone on the same archived PE image, the save-manager vtable and generic map reader/writer are now traced:

- The constructor at `0x660020` allocates a `0x1C`-byte manager, installs vtable `0x8A9180`, and initializes two TreeMap members at `this+4` and `this+0x10`. Vtable slot `+4` is load (`0x660290`); slot `+8` is save (`0x660460`).
- The save method's first boolean selects which map it serializes: false selects `this+4`, true selects `this+0x10`. The archived PC save helper at `0x5E3AA0` passes true for this selector and also enables the extra global-save section, so that call writes `this+0x10` plus the additional global fields. The loader at `0x5E3AF0` passes true to load the global section and then copies the loaded map state into the second map. The meaning of the selector/global flag at runtime is still not named by the binary.
- The generic map writer (`0x6C7E80`) writes a 32-bit entry count, then each 32-bit key and its value through a type-specific callback, followed by marker byte `0x0B`. The matching reader (`0x6C7DF0`) reads the count and key/value records, then consumes the same marker.
- A value record begins with a 32-bit type token. The reader callback (`0x660410`) resolves that token through the type registry and calls the resulting object's deserialize virtual. The writer callback (`0x660680`) obtains the token from the value object's type descriptor, writes it, then calls the object's serialize virtual. This supports a typed key/value interpretation of the first table in the PC payload.
- For the two observed `ESaveGameVar` classes, the type-specific virtual bodies read/write exactly four bytes from the value object at `this+4`. Token `0xD6AD6E9D` is `int32`; token `0x3C988052` is `float32`. The read-only `scripts/inspect-pc-save.py` report now retains the raw word and adds `decodedValue` for these known kinds; unknown tokens remain raw and explicitly unknown. Running it on copied `baseline.dat` decoded 322 integers and 6 floats, including raw `0x3F000000` as `0.5`. This identifies the word representation, not the semantic name of each key.
- The native save wrapper dispatches through the save slot with its buffer and capacity. The manager routine can also serialize additional global save state when its second flag is enabled. Exact ownership of the later typed sections and their relation to the idol variable remain unproven.

Cross-check against the supplied parsed saves: all three first tables contain 328 records, with 322 using type token `0xD6AD6E9D` and 6 using `0x3C988052`. These match the type-token fields in the archived native `ESaveGameVar` integer and float `ETypeInfo` records at `0x920030` and `0x920008`, respectively. This identifies the first table as the native save-variable map for these captures, with each value stored as a 32-bit word. It still does not identify those hash keys as named gameplay variables without additional key/name evidence.


The decoded Altar candidate key `0x37A0FA5F` is still absent from the supplied three files. Because the native PC save helper chooses `this+0x10` and the map writer stores keys directly, this rules out that literal key being present in the serialized second map in those captures. It does not establish which map the idol's `SetVar` call selected at pickup time: that depends on a separate global selector at `0x920084`. Nor does it rule out a different save file than the one supplied or another persistence path. The remaining useful capture is the exact `Game\\Save\\save.dat` before and after the confirmed pickup, copied after Pitfall has fully exited; compare the exact file written by the game, not only an exported or profile-staged snapshot. No save bytes were changed.

### Save-menu slot-index candidate — 2026-12-07

A read-only Capstone disassembly of the archived R00B PC image shows both the save handler (`0x571490`) and load handler (`0x572430`) obtaining an index from `this+0x10`, then reading the integer at offset `+0x154` from that pointed-to state object. Both routines use that index in the slot-region calculation and copy one of four `0x18000`-byte regions. In the save routine, the resulting payload begins at `0x800 + slotIndex * 0x18000`; in the load routine it uses the same calculation. This is a concrete candidate for the menu's selected save slot.

This does **not** establish a gameplay-time active-slot reader. The methods belong to the save/load UI flow, and static evidence does not prove the pointed-to object remains alive, is reachable through a stable current-build pointer, or retains the chosen slot after loading into a level. Separately, global `0x920084` is written as 1 and 0 around save-variable manager calls; surrounding code dispatches between the manager's two internal maps. It is not evidence of the four user-facing save slot index and must not be used as one.

Next proof requires a read-only runtime observation on the exact supported executable using a disposable save with distinguishable slot contents: record the selected menu slot, enter gameplay, and verify whether the candidate field remains accurate through level transitions and reload. The archived R00B addresses are not a current-build ABI guarantee. Until that live ownership/lifetime gate is established, the local map must not merge slot flags or label a persisted idol state as belonging to the selected save.

### Slot-state reset follow-up — 2026-12-07

A second bounded disassembly pass confirms the candidate is initialized as part of save-menu state: the routine at `0x56E820` clears the four `0x24`-byte slot-summary records at `this+0x1B8` and writes zero to `this+0x154`. The save/load routines later read that index from the nested object and use it to select a `0x18000`-byte slot region. This reinforces the menu interpretation; it does not show a gameplay-owned active-slot value or a safe runtime pointer after the menu exits. No native save was read or modified during this pass.

### User-confirmed Altar pickup persistence — 2026-12-07

the tester confirmed that the Altar of Huitaca idol remains gone after collection, consistent with the game's long-standing save behavior. The reported map position is X 9.98, Y -25.69, Z -29.25. This confirms expected gameplay persistence for that pickup, but does not identify the active native slot at runtime. The authored instance/key trace is not present in the supplied controlled save triplet; map pin state should not be presented as native-flag-backed or active-slot-specific until an exact saved flag and active slot are both proven.

### Candidate-key cross-check against controlled idol captures — 2026-12-07

Ran `--lookup-instance-variable 0x70EBFCA3 0xF6FD4063 GRABBED` on `baseline.dat`, `control.dat`, and `idol.dat`. The candidate key `0x37A0FA5F` is absent in slot 1 in all three; slots 2–4 are empty. The slot summary counter changes 9→10 after the pickup while the slot payload remains byte-identical. A separate older RC157 disposable save does contain `GRABBED=1` at that key, but the mismatch means that record is not a proven explanation for the controlled pickup's persistence across builds/saves. Do not use it to hide map pins or claim a causal native flag. The active slot remains unknown in gameplay; the next useful proof is a version-matched exact save capture that contains a changed authored flag, or a trace of the save-manager map.

### Cross-check against authored idol placements

The existing placement reader scanned the copied RC170 stock `levels.arc` (SHA-256 `78739192C1D284BE8788135481A1EDBA345BF23DC65E00C70CAD4398423A71EA`). It decoded 81 of 90 entries and found 71 distinct authored idol keys with no collisions in that catalog. The controlled baseline, control and after-pickup copies each have the same seven matches in slot 1, including four `int32=1` records. The older RC157 copy has 14 matches in slot 1 (seven true and seven false), none in populated slot 2, and two in slot 3 (both false). All matches were in the first keyed table. This supports the derived-key interpretation for more than one placement and shows why slot selection matters. The Altar pickup still did not add its candidate key in the controlled capture, so live slot attribution and the missing Altar write remain open.

The scanner, join script, and results are in [idol-save-slot-crosscheck](../artifacts/verification/idol-save-slot-crosscheck/). The scan opened copied files read-only. Files → Save Editor is a WIP placeholder.
