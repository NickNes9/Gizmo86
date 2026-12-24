# Pitfall PC event scripts

Initial research and implementation: 2026-10-17. Opcode census added 2026-10-25. Source archive: `<local-path> - TLE\Game\data\scripts.arc` (read-only).

## What is decoded

Gizmo's `scripts.arc` Text view now presents the event records as a readable **compiled-data disassembly**. It is not the original source code and does not execute the game scripts. The Hex view, SHA-256, and raw asset export continue to refer to the original bytes.

The reader recognizes the little-endian object count, then reads 10-byte type descriptors (`type CRC32`, 16-bit read version, 32-bit instance count) until descriptor counts cover the object table. A descriptor with count zero is a valid base-class row and is skipped without stalling. The object payloads end with the `0xB7` storable marker; the root object index follows them.

The installed archive contains 3,584 script entries. A read-only pass decoded an instruction block from all 3,584; none stopped partway or failed validation. Every serialized initial-stack object reference was in range, and every decoded function-table call resolved. This does **not** mean a `Copy` instruction's operand is a direct index into that serialized array; see the opcode table below. Two occurrences of opcode `0xC` are labelled with Helco's reference enum name `NopC`; that name does not establish its runtime effect. All 3,584 records end exactly after the parsed root-object index, with no trailing bytes. The leading count is 1–462, and each entry's type descriptor counts sum exactly to it. `ERScript`, `EScriptData`, `EStorable`, `EResource`, and the `ESD*` payload classes have hashes matching the published class names. The parser checks bounds, versions, type-table totals, extension words, C strings, and terminators before presenting decoded instructions.

For `ERScript` version 1 the view includes the resource name, packed instruction words, initial-stack object references, and the script string table. Supported value payloads include integer, float, string, resource-like IDs, vector, matrix, and pointer records. `EScriptData` read version 1 adds no base bytes; version 0 carries the unused 32-bit field described by the reference reader. The function table supplies human-readable names and signatures for known `Call` instructions.

## Instruction display

The low four bits of each 32-bit word select the operation; the upper 28 bits carry the packed operand. `Global` is the one multiword instruction: its next word must have opcode `0x4` and is consumed as an extension, so it does not receive a separate logical instruction number. The listing reports the logical instruction number, byte offset, decoded operands, and raw word(s).

| Opcode | Name | What Gizmo decodes | Boundary |
| --- | --- | --- | --- |
| `0x0` | `Exit` | End instruction. | No additional runtime behavior is simulated. |
| `0x1` | `Copy` | Encoded stack operand, shown as `copy stack[n]`. | `n` counts from the active stack top, not from the serialized initial-stack array. A bounded static walk may resolve later call inputs when every control-flow path agrees; this is analysis only, not execution. |
| `0x2` | `Create` | Encoded data type. | Creates a VM value in the listing; it does not instantiate the game object. |
| `0x3` | `Global` | Data type plus the extension-combined global operand, shown in hexadecimal. | The viewer does not resolve the operand to a live engine address or variable. |
| `0x4` | `GlobalExt` | Required continuation word for the preceding `Global`. | If encountered as an instruction by itself, it is labeled unexpected. |
| `0x5` | `Pop` | Number of stack entries to discard. | Stack effects are modeled only for the bounded static call-input preview; no VM instruction is executed. |
| `0x6` | `Cond` | Encoded stack operand. | The condition is not evaluated. Its possible branch successors are both considered by static call-input analysis. |
| `0x7` | `Jump` | 8-bit mode and 20-bit encoded-word target. Modes `0` and `1` display as `if-not` and `if`; other modes keep their number. The target is cross-referenced to its logical instruction row or the end of the encoded stream. | Condition evaluation, branch execution, and path reachability are not inferred. Unknown modes remain unlabeled beyond their numeric mode. |
| `0x8` | `Call` | 8-bit function-table index plus 20-bit function index; known signatures get names from the embedded community table. When a bounded stack walk resolves every typed input identically on all paths, the row also shows `[static inputs: ...]`. | This is not VM execution. Unknown values, unsupported instructions, invalid stack states, and path disagreements suppress the annotation. Call return values remain unknown. Unknown indexes remain explicit. |
| `0x9`–`0xB`, `0xD`–`0xF` | Unknown | Raw opcode and operand, with the raw word retained. | No meaning is assigned without evidence. |
| `0xC` | `NopC` | Shows the native-verified no-op label and retains the raw word. | Confirmed for the preserved PC R00B module only; other editions/builds are not established. |

`Create` and `Global` type labels use these encoded data-type characters: `f` float, `i` integer, `m` matrix, `p` pointer, `s` string, `v` vector, `r` resource, `e` script, `t` particle type, `a` animation, `w` model, `h` shader, and `o` sound. The display's `stack[n]` preserves the encoded operand. The [pinned Helco `ERScript` source](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERScript.cs) describes `Copy` as reading a slot from the active VM stack, counted from its top. Gizmo now performs a bounded, read-only stack walk for call-input annotations: it follows both known conditional branches without evaluating conditions, applies `Copy`, `Create`, `Global`, `Pop`, and known call signatures, and annotates only when all reachable paths agree on each input's type and displayed value. Unknown opcodes, invalid stack shapes, unresolved branch destinations, or disagreements stop that inference. This is static dataflow analysis, not a VM emulator or proof that a particular path executes.

### Stack-operand bounds census — 2026-11-13

A reproducible numeric comparison of `Copy` and `Cond` operands against each script's serialized initial-stack count found 63,332 operand occurrences in the 3,584-entry PC corpus. 11,415 operands are greater than or equal to that entry's initial-stack count (11,404 `Copy`, 11 `Cond`), across 3,498 entries. This comparison is not a runtime trace; by itself it neither identifies a copied literal nor establishes execution frequency. For a concrete example, `o01` (stored CRC `0x0A1F2526`) serializes 23 initial values and uses `copy stack[24]` immediately before a `HarryBlockAction(string)` call. This is consistent with a changing runtime stack and demonstrates why the operand cannot be indexed directly into the serialized initial-value array.

The pinned [census](../data/pc-script-stack-operand-bounds.json) records the counts and source hashes. Regenerate it with [`Measure-PcScriptStackOperandBounds.ps1`](../../scripts/research/Measure-PcScriptStackOperandBounds.ps1); this only reads the generated lookup and writes a summary file.

Jump destinations count encoded instruction words, while the listing numbers logical instructions; a `Global` instruction consumes a second encoded word for its extension. Gizmo maps each destination across those two numbering systems and labels end-of-stream targets. A corpus scan of the current schema-19 snapshot found 4,562 jump destinations: 3,430 map to logical instruction starts, 1,132 point to the encoded stream end, and none point into a `Global` extension or outside the stream. This structural cross-reference does not execute conditions or establish which paths the game takes.

### Native conditional mode evidence

The saved PC R00B module (SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`) dispatches opcode `0x7` to `0x6C3310`. The handler extracts the upper 8-bit mode, then tests `[context + 0x17]`. Mode 0 reaches the jump at `0x6C335A` when that byte is zero; mode 1 reaches it when the byte is nonzero. The jump masks the 20-bit word destination and stores it at `[context + 4]`. These opposite tests establish the native `if-not` and `if` encodings for this module.

The copied PC stock `scripts.arc` from `artifacts/verification/rc170-kbhook-ab-20261204-235025/Game-stock/data/` contains `m05_bittenbinderfirstmeet` instruction #28 at offset `0xF2`, raw `0x00000307` (mode 0, word 48), and `b15-windonrocks2` instruction #8 at offset `0x79`, raw `0x010000B7` (mode 1, word 11). The level editor permits polarity changes on fully decoded supported conditional instructions with a valid existing target. It preserves the opcode and target bits and can combine an existing supported destination edit in the same project. Scripts with unsupported opcode layouts and other jump modes remain outside this edit. The structural and module evidence do not establish the resulting gameplay behavior of a particular edited script.

### Installed PC opcode census — 2026-10-25

The current schema-19 lookup disassembly contains 122,616 logical instruction rows across 3,584 scripts. Counts by low-nibble opcode are: `0x0` 103; `0x1` 60,035; `0x2` 13,892; `0x3` 1,462; `0x5` 7,612; `0x6` 3,297; `0x7` 4,562; `0x8` 31,651; `0xC` 2. Each `Global` row has one `0x4` continuation word; these 1,462 words are counted separately and are not logical instructions. No logical rows with `0x4`, `0x9`–`0xB`, or `0xD`–`0xF` appeared in this corpus. Zero observed rows do not prove those values are invalid in other game versions.

Regenerate the machine-readable [opcode census](../data/pc-script-opcode-census.csv) and its snapshot manifest with [`Export-ScriptOpcodeCensus.ps1`](../../scripts/research/Export-ScriptOpcodeCensus.ps1). It fingerprints the complete lookup snapshot used for the scan and preserves the distinction between logical rows and continuation words.

The 2026-10-25 lookup finds exactly two occurrences of opcode `0xC`, operand `0x000000D`, raw word `0x000000DC`, at byte offset `0x7D` in `b15-windonrocks2` and `0x7E` in `b15-windonrocks-1`. Both are parallel wind-action scripts: each has `if goto #0011`, then the `0xC` word, `create vector`, three copies of initial-stack slot 6, `SetXYZ`, two copies of slot 8, a copy of slot 3, and `AddRBToWindAction`. Their initial float values differ, but the opcode and operand are identical.

### Native verification of opcode `0xC` — PC R00B

The preserved, unpacked PC module at `<local-path>` (image base `0x400000`, SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`) resolves the ambiguity left by the reference enum. At `0x6C3062` the interpreter increments the active instruction index before dispatch. At `0x6C3071`–`0x6C308B` it reads the instruction word, masks its low nibble, and calls the handler through the table at `0x90013C`. Entry 12 is at `0x90016C` and contains `0x006C3450`.

The handler at `0x6C3450` is exactly `push ebp; mov ebp, esp; pop ebp; ret` (`55 8B EC 5D C3`). It does not read the instruction operand, inspect or change VM stack data, or write VM state. Since the interpreter has already advanced the instruction index, opcode `0xC` is a genuine no-op in this saved PC module; the upper 28-bit operand (`0xD` in the two corpus examples) is ignored. The corpus and native evidence together support calling it `NopC` for this PC build. This does not establish behavior for console editions or a different PC executable.

The installed corpus contains no logical instruction rows for the other numeric opcodes `0x9`–`0xB` and `0xD`–`0xF`; other standalone extension words, unknown call indexes, and unsupported object schemas remain unassigned. Where a record schema is unknown, decoding stops at that object and reports the exact offset; the original bytes stay available in Hex and raw export. The parser can report trailing bytes for a future variant; none occur in this installed PC corpus.

### Script function table coverage

The embedded metadata contains 1,043 function signatures in 11 tables. The current 3,584-script PC snapshot contains 31,651 `Call` instructions across 521 distinct table entries; 522 entries have no call site in this snapshot. The latter are not proven dead or invalid in other builds. The table boundaries and call-site counts are:

| Table | Entries | Called | Call sites | Main family, inferred from names/signatures |
| ---: | ---: | ---: | ---: | --- |
| 0 | 182 | 83 | 11,741 | VM values, operators, and math |
| 1 | 15 | 10 | 1,417 | Events and listeners |
| 2 | 40 | 24 | 2,384 | Instances and effectors |
| 3 | 39 | 9 | 50 | Moving platforms |
| 4 | 43 | 20 | 2,736 | Particles and emitters |
| 5 | 15 | 11 | 1,541 | Audio playback |
| 6 | 400 | 240 | 7,704 | Game, player, level, map, and camera functions |
| 7 | 103 | 71 | 3,303 | Character and enemy behavior |
| 8 | 97 | 24 | 397 | Physics and rigid bodies |
| 9 | 37 | 17 | 146 | Species-specific behavior |
| 10 | 72 | 12 | 232 | Useables, projectile generators, and lights |

These groups provide a search map for further native research, not proof of runtime behavior. The PC function atlas and usage summary expose names, signatures, script callers, offsets, and a subset of statically resolved inputs. The curated gameplay caller index covers 3,172 call sites; 853 have static input annotations. Native wrapper and side-effect analysis is currently confirmed for the particle assignment/emitter path described below; it is not complete for the rest of the 1,043 entries. A function's table/index is a VM identifier, not a native address or a safe Gizmo invocation interface.

The highest-value next families are table 6 (health, inventory, level/map, camera), table 7 (enemy state and damage), table 8 (breakables and rigid-body effects), and table 10 (useables and projectile generators). Static call counts can prioritize these: `SetInstanceFlags` has 2,086 calls; `LoadLevel` has 133; `HarryAddInventoryItem` 21; `HarryRemoveInventoryItem` 37; `SetMapIconState` 264; `SetBeastDead` only 2; `DamageBeast` 5; `BreakHavokBreakable` 115; `ProjGenSetActive` 123. These are call-site counts, not successful actions or execution frequencies. In particular, the small direct caller count for `SetBeastDead` is a reason to inspect its native implementation and surrounding state requirements rather than assuming it is a general kill operation.

## Provenance and limits

The format and engine function-name table were compared against the public [Helco/Pitfall reverse-engineering repository](https://github.com/Helco/Pitfall), especially its `ScriptDisassembler`, `ERScript`, `EScriptData`, and `ScriptTables.json`. The `NopC` label specifically comes from `Pitfall/Storables/ERScript.cs`'s enum; the reference parser's enum does not establish actual engine execution behavior. Gizmo uses the public function-name table as embedded data; the decoder is a separate bounded implementation and fixes the reference reader's zero-count type-row loop for this corpus. Attribution and the upstream MIT text are in [`THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md).

The disassembly is read-only. The level editor separately supports bounded fixed-size operand edits in `.croc` projects, while original script bytes remain available to browse and export. `gizmo86 lookup export-text <lookup.json> <out.txt> scripts` writes the indexed disassemblies into one searchable UTF-8 text file, with a source snapshot hash and per-entry CRC labels; see the current [full scripts and shaders text export](../../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt). The associated structured text views are documented in [text and structured asset views](text-views.md), with particle fields detailed in [particle definitions](particles.md).

## Searchable literal index

The current schema-19 asset lookup retains decoded `ESDString` initial-stack values in a typed `initialStackStrings` array with their stack indices. The separate `strings` field refers only to an explicit string table; it is empty for this PC archive corpus. Search can find initial-stack literals directly while the disassembly and raw bytes remain the authoritative decoded/raw views. See the [current asset lookup snapshot](../ASSET-FUNCTION-LOOKUP.md#exact-script-resource-key-cross-references--2026-10-25); the original field introduction is preserved in the historical [schema-17 notes](../ASSET-FUNCTION-LOOKUP.md#structured-script-literal-index--schema-17--2026-10-25).

## Exact archive resource-key cross-reference

### Particle assignment and emitter calls

In the preserved unpacked PC R00B module, the function table at `0x8FC390`
and `0x8FC3A0` maps the particle assignment overloads to `0x6C1E80` and
`0x6C1EC0`. Both wrappers pop a reference to the destination particle
variable and then the source. They write the source key into the destination
object. The ordinary two-argument `SpawnEmitter` wrapper at `0x65DA70`
reads the particle key and float and forwards them to `0x65D100` with the
current script context.

Gizmo follows these assignments through references copied from a local
particle variable. If all call inputs resolve, the listing attaches the
`particle.arc` match to the particle argument and retains its numeric ID.
Unknown writes and conflicting control flow limit the inference.

For example, `a50_rollinglog_dirt` creates a particle variable, assigns
`0xF78CFDD9` to it, then passes the variable and `0.7` to `SpawnEmitter`.
The key matches the dirt effect in `particle.arc` and the script itself in
`scripts.arc`. The typed emitter argument selects the particle archive
for the call annotation. This establishes the scripted binding. Projectile
impact effects can also be selected by the engine, so the Magic Crystal
impact still needs a separate trace.

When a script contains an `ESDResource` value, Gizmo can now compare that 32-bit key with the `StoredCrc` values in readable `.arc` entry tables. The disassembly preserves the raw key and lists every exact match as `archive: entry name`; if a key collides across assets or archives, every matching name remains visible. Keys with no exact match are explicitly reported. The scan reads archive tables only and is cached for script previews in the same data directory.

This is an exact-key cross-reference, not a decoded reference graph. Matching a script value to an entry's `StoredCrc` does not identify the VM type expected at that instruction, prove the resource is the one passed to a nearby call, or establish runtime behavior. In particular, a key that names both a model and an animation stays ambiguous until a stronger typed reference is decoded. Unreadable ARC tables are listed in the report so absence of a match is not mistaken for proof that the resource does not exist.

The CLI lookup builder stores these notes in each script's searchable `disassembly` field, so `lookup search` and the UTF-8 text export can find the matched archive names. The desktop script Text view uses the same read-only index. The JSON field layout is unchanged; the new snapshot fingerprints the same nine installed PC archives and adds only cross-reference text to script disassemblies.

For example, `stclair_setup` has initial-stack `ESDResource` keys `0x035980CA` and `0x90267F49`, then calls the function-table entry `SetIdleAnim(animation)`. The first key exactly matches `animatio.arc: stclair`, `characte.arc: StClair`, and `models.arc: stClair`; the second exactly matches `models.arc: TNT1`. These are all retained as key collisions. The function label and names are useful leads, but the index does not establish which value is the animation argument or why the second key names a model entry.
