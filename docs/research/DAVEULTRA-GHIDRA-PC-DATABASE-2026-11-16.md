# DaveUltra PC Ghidra database

Updated 2026-11-16. The user identified the supplied PTLE Ghidra PC database as DaveUltra's.

## Provenance and staging

The original download remains at C:\Users\Nick\Downloads\Sort\PITFALL\PTLE Ghidra PC.gzf. A hash-verified copy is staged under ignored artifacts at artifacts/research/ghidra/daveultra-ptle-pc/PTLE Ghidra PC.gzf. The large database and portable analysis tools are kept outside source history.

| Property | Value |
| --- | --- |
| Size | 36,747,390 bytes |
| Database SHA-256 | 2B2927D9EBE9F85009E8BEDE91565DF7E81C0DAB25666D189869235991AD3D1C |
| Program name | PITFALL The Lost Expedition.exe |
| Format / architecture | Portable Executable, x86 32-bit, little-endian, Windows |
| Image base | 00400000 |
| Ghidra database | 22,762 functions; 157,659 symbols |
| Embedded EXE MD5 | a5e0a8e6e5de54d9d2bba7d368eaa3a7 |
| Embedded EXE SHA-256 | 9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea |

The database was imported into an isolated Ghidra 12.2 project using its portable Java 25 runtime. The original download was not modified. Bounded exports are in ignored artifacts/research/ghidra/daveultra-ptle-pc/analysis/.

## What it contains and where it helps

This is an analyst's Ghidra project, not game source code or a patch. It contains labeled functions, cross-references, inferred types, disassembly and decompiler output. Its strongest value is as a navigation map for targeted reverse engineering.

| Area | Labels or finding in this database | Use for Gizmo |
| --- | --- | --- |
| Resource lookup | ResourceArchive, FindAsset, FindAsset_String, LoadAsset, LoadAssetByName, ResourceArchive_HashName | Leads for investigating how game systems locate resources by CRC or name. These labels alone do not establish the on-disk ARC container format. |
| Level loading | LoadLevelFromStream reads a 32-bit block size, then a `JBSP` block; `FUN_006b4b50` computes five runtime pointer slots from record counts and measured strides | Led to a bounded structural JBSP reader. The full PC `levels.arc` corpus independently matched the block-size equation in 90/90 entries. A separate corpus pass validates a subset of partition/polygon/plane/vertex fields for an experimental spatial-partition preview; this does not verify runtime addresses or decode the rendered level. |
| Level text | GetLevelDescription reads the QuickData resource at CRC 6FD2A39F and searches for the LevelDescription chunk | A lead for tracing level-name metadata and future level-aware features. Not verified against the installed EXE. |
| Inventory | Script_HarryAddInventoryItem calls UnlockItem; UnlockItem calls GetItemByHash and Item_UnlockAndAddInHotbar; SetQuickItem writes a hotbar slot and can unlock/add the item | A useful call chain for understanding the game's own item grant path and a future runtime crosswalk. Do not reuse its addresses directly. |
| Player abilities | Script_HarryBlockAction and Script_HarryUnBlockAction update the global movement/action bitfield | Confirms that the named script functions lead to a bitfield control path in this database; exact behavior and bit assignments require current-build validation. |
| Health / HUD | EIPlayer_SetHealth clamps current health to zero through m_healthMax; EIPlayer_GetMaxHealth reads m_healthMax; EUIHudLifeMeter and EUIHudInventory_Tick identify likely HUD owners | Helps separate player-state changes from HUD layout/update logic when locating equivalent functions in a matching build. |
| Resource descriptions | GetLevelDescription calls FindAsset and ERQuickdata_FindChunkByName | Suggests a concrete path from a level CRC to a named QuickData chunk. |

These findings are static observations from DaveUltra's database. They are hypotheses for the locally installed game until confirmed against its executable and runtime.

## Executable identity and address limits

The installed PC game at D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe has SHA-256 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F and MD5 031dda6913c8e35a57b28a5c949bc6c5. Neither matches the database's embedded executable hashes. A direct PE section comparison found four sections (`.text`, `.rdata`, `.data`, `.rsrc`) in the database executable and two (`.text`, `.rsrc`) in the installed executable. Their raw `.text` sizes are `0x468000` and `0x1B6400`, respectively, and their raw `.text` SHA-256 values differ (`772C4299E6DC565CEE8C93B6FEA1B97B058126E05E057F3E572D47763B0CF111` vs `81D1319B6090E5818B2C7CD50D3601F9F00FE0450C5517B1A5FD28BE7E506F6F`). A prior targeted byte comparison also found no matching instruction bytes for the sampled health and inventory functions; sampled HUD addresses were outside the installed file's raw `.text` byte extent. These observations confirm that the files are not byte-identical and that direct address reuse is unsafe. They do not identify whether the difference is regional, a release/build change, or executable packing, and do not prove high-level behavior differs.

Therefore:

- Treat names, signatures, addresses, call references and pseudocode as build-specific research leads.
- Do not change Gizmo runtime hooks or memory addresses from this database alone.
- Re-identify equivalent functions in the installed executable or a live process before using any offset.
- The level-loader analysis produced a bounded structural JBSP reader and optional exact block extraction. Ghidra's pointer-setup function itself does not decode the records. A separate empirical pass across the installed 90-level corpus now validates a subset of polygon/partition fields for a spatial-partition preview; the full rendered level surface, Havok world, entity stream and other record meanings remain undecoded. The ARC archive-container parser itself remains governed by measured PC archive data.
- The GZF is not an ARC archive, not a game executable to launch and not a runtime dependency for Gizmo.

## Cross-platform memory-watch references

Avasam's [Dolphin memory watches and Action Replay notes](AVASAM-PTLE-DOLPHIN-MEMORY-WATCHES-AND-AR-CODES-2026-11-16.md) add GameCube research context. The FR and US watch files preserve many identical player-relative pointer offsets while using different absolute addresses. Those files and their Action Replay/Gecko patches are console-specific; they are behavioral leads only and are not PC runtime addresses.

## Safe analysis and sources

Ghidra versions before 12.2 are affected by the official packed-GZF memory allocation advisory; 12.2 is listed as patched. The staged copy was inspected with Ghidra 12.2. No system-wide Ghidra install or PATH change was made.

- DaveUltra, user-supplied PTLE Ghidra PC.gzf (2026-11-16; original retained).
- National Security Agency, [Ghidra 12.2 release](https://github.com/NationalSecurityAgency/ghidra/releases/tag/Ghidra_12.2_build), published 2026-10-22.
- National Security Agency, [GZF packed database memory-allocation advisory](https://github.com/NationalSecurityAgency/ghidra/security/advisories/GHSA-q538-hhhf-5jxp), affected versions earlier than 12.2; patched in 12.2.
- National Security Agency, [Ghidra 12.2 Java requirement](https://github.com/NationalSecurityAgency/ghidra/blob/Ghidra_12.2_build/Ghidra/application.properties), Java minimum 25.

## Level-bound follow-up — 2026-11-17

A read-only headless pass exported five targeted functions to the ignored local report `artifacts/research/ghidra/daveultra-ptle-pc/analysis/bound-tree-target-functions.md`; the repeatable script is alongside the existing analysis scripts. The original GZF and Ghidra project were opened read-only.

- `FUN_006b4b50` only derives five in-memory array pointers from the `JBSP` header counts and lengths. It confirms the measured offsets/strides but does not decode their record meanings. See [the independent JBSP partition corpus study](PC-JBSP-PARTITION-PREVIEW-2026-11-17.md) for the later empirical field mapping and its limits.
- `EBoundTreeNode` reads an AABB followed by serialized references for its parent, left child and right child. `ERLevel_SetBoundTreeFlags` recursively walks those two children and applies a flag to non-tree leaves.
- `EInstance_SetBounds` copies local bounds for unattached objects and calls `ERLevel_UpdateInstanceBounds` when the instance belongs to a world. This identifies a promising bounds-update path for future collision visualization research.
- `ERLevel_Restart` rebuilds each bound tree from its per-tree instance list. The builder partitions instances into a hierarchy, copies each internal node's AABB into a new `EBoundTreeNode`, links parent/left/right nodes, and maps leaf nodes back to their `EInstance` objects. This makes the tree a strong candidate for broadphase visualization; exact collider meaning and live-game visibility remain unproven.

The preserved DaveUltra CheatLab source provides two related leads: `Effector Debug Draw` sets a global flag that its author describes as showing transition/cutscene trigger volumes, and its free-camera prototype hooks a matrix helper, writes a fixed view matrix, and changes FOV/clip values. Both rely on fixed PC addresses and hard-coded controls. A separate preserved runtime image has since confirmed the effector flag route against the configured game executable, so the working Gizmo source now offers that setting behind exact fingerprint and code-signature checks. The free-camera behavior remains unvalidated and disabled.

This is not yet a collision-overlay implementation. The exported data does not establish which JBSP arrays refer to these trees or whether a leaf AABB equals the game's actual collision shape. The exact-function crosswalk below validates a selected group of addresses against this PC executable; it does not make every address in DaveUltra's different-hash database valid, nor prove a safe hook point. The current read-only entity snapshot gives us per-instance bounds to inspect, but live visualization and coordinate-space confirmation still require a gameplay run.

### Executable identity check — 2026-11-17

Gizmo's configured disposable game copy is `D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe` (SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`). The original copy at `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe` has SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`. A byte comparison found exactly one difference, at file offset `0x13E`: COFF characteristics `0x012F` vs `0x010F`, the `IMAGE_FILE_LARGE_ADDRESS_AWARE` flag. Therefore, these two user-installed copies have identical game code and differ only in that PE flag.

The Ghidra database's embedded executable SHA-256 remains `9488B76DB09521080D5C0B7B0Dbe681BD070842B9BF671B4C8FD573243C6CBEA`; it still does not match either user copy. Earlier sampled function comparisons did not match, so database addresses were not treated as generally reusable. A later targeted instruction-by-instruction crosswalk is recorded below and establishes an exact match only for the selected spatial-tree routines.

### Matched preserved runtime image — 2026-11-17

An independently preserved module-memory capture is tied by its adjacent manifest to the same executable file hash as Gizmo's configured disposable PC game copy:

- Runtime image: `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-camera-r02a/engine-display-capture-01/module.bin`
- Runtime image SHA-256: `4CDD8C6A6B4E51BEFC71ED0845FA36171455644A73C3900506071B81BDBC5BEE`
- Recorded executable SHA-256: `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`
- Image base: `0x400000`

Reading the captured image at the corresponding virtual addresses confirmed the call bytes `E8 C1 49 2A 00` at `0x449B9A`, the matrix helper prologue at `0x634AA0`, and a zero-valued boolean at `0x920F3C`. The source project's exact normalized executable fingerprint matches the recorded game file; the optional Gizmo toggle therefore checks that fingerprint, both code signatures, and writable memory before setting only that byte. A mismatch is logged and leaves the game untouched. This is static evidence from a preserved runtime snapshot, not live confirmation that the overlay is visible in a current gameplay run.

This evidence validates only the built-in effector-volume switch for this exact PC executable. It does not validate every Ghidra address or the CheatLab free-camera patch.

### Exact spatial-function crosswalk — 2026-11-17

To test whether the supplied Ghidra analysis could be used safely for more than general research, a read-only Ghidra script exported instruction bytes for the level-bound functions. Each instruction was compared at the same virtual address against `module.bin`, using the image base `0x400000` and the adjacent capture manifest that ties this module image to the configured disposable executable hash.

- **24 functions and 1,903 decoded instructions matched byte-for-byte at the same addresses**, including `EInstance_SetBounds` at `0x00613B80` and the bound-tree build, traversal, query, and level-entity functions from `0x00625C20` through `0x00704870`.
- The matched set covers `ERLevel_LoadEntities`, `ERLevel_SetBoundTreeFlags`, `ERLevel_InitEntities`, `ERLevel_FUN_006264A0`, `EInstance_SetBounds`, `FUN_00625EE0`, `FUN_00626AB0`, `FUN_00626BB0`, `FUN_00626C30`, `FUN_00626D90`, `FUN_00626F30`, `FUN_00627040`, `FUN_00627120`, `FUN_006271E0`, `FUN_0062C160`, `FUN_0062C4B0`, `FUN_006B5670`, `FUN_006B66E0`, `FUN_006B6880`, `FUN_00704410`, `FUN_007044D0`, `FUN_007046B0`, `FUN_00704750`, and `FUN_00704870`.
- The database's type records describe `ERLevel.m_arrayBoundTrees` at `+0x38` and `m_numBoundTrees` at `+0x3C`. Each `BoundTree` record is `0x3C` bytes with its root at `+0x04`. An `EBoundTreeNode` is `0x2C` bytes, with six-float `m_bb` at `+0x08` and parent/left/right pointers at `+0x20/+0x24/+0x28`.
- `EInstance` embeds `EInstance_Data` at `+0x04`; the type record places `m_bounds` at `+0x38` within that data, so the candidate instance AABB begins at object offset `+0x3C`. The exact-build-matched `EInstance_SetBounds` body supports using this field offset for guarded read-only research.

The Gizmo Developer Tools entity snapshot now includes plausible finite AABBs read from that instance field. This gives us data to inspect in a gameplay run, but it is **not** an in-game draw overlay. The coordinate space and whether an instance AABB equals its actual collision shape remain unconfirmed. Internal tree AABBs are broadphase bounds, not proof of exact colliders. The function match justifies targeted code analysis for this executable; it does not make arbitrary patching or the unverified free-camera patch safe.
