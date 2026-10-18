# Pitfall PC event scripts

Research and implementation: 2026-10-17. Source archive: `D:\Games\Pitfall - TLE\Game\data\scripts.arc` (read-only).

## What is decoded

Gizmo's `scripts.arc` Text view now presents the event records as a readable **compiled-data disassembly**. It is not the original source code and does not execute the game scripts. The Hex view, SHA-256, and raw asset export continue to refer to the original bytes.

The reader recognizes the little-endian object count, then reads 10-byte type descriptors (`type CRC32`, 16-bit read version, 32-bit instance count) until descriptor counts cover the object table. A descriptor with count zero is a valid base-class row and is skipped without stalling. The object payloads end with the `0xB7` storable marker; the root object index follows them.

The installed archive contains 3,584 script entries. A read-only pass decoded an instruction block from all 3,584; none stopped partway or failed validation. The corpus had no out-of-range initial-stack references or unknown function-table calls; two opcode occurrences remain numerical and explicitly unknown. All 3,584 records end exactly after the parsed root-object index, with no trailing bytes. The leading count is 1–462, and each entry's type descriptor counts sum exactly to it. `ERScript`, `EScriptData`, `EStorable`, `EResource`, and the `ESD*` payload classes have hashes matching the published class names. The parser checks bounds, versions, type-table totals, extension words, C strings, and terminators before presenting decoded instructions.

For `ERScript` version 1 the view includes the resource name, packed instruction words, initial-stack object references, and the script string table. Supported value payloads include integer, float, string, resource-like IDs, vector, matrix, and pointer records. `EScriptData` read version 1 adds no base bytes; version 0 carries the unused 32-bit field described by the reference reader. The function table supplies human-readable names and signatures for known `Call` instructions.

## Instruction display

The low four bits of each word select the operation; the remaining bits carry its argument. Gizmo decodes `Exit`, `Copy`, `Create`, `Global` plus its extension word, `Pop`, `Cond`, `Jump`, and `Call`. The listing reports logical instruction numbers, byte offsets, decoded operands, and raw instruction words. `Jump` targets retain their numeric address.

Opcodes `0x9` through `0xF`, standalone extension words, unknown call indexes, and unsupported object schemas are not assigned invented meanings. Where a record schema is unknown, decoding stops at that object and reports the exact offset; the original bytes stay available in Hex and raw export. The parser can report trailing bytes for a future variant; none occur in this installed PC corpus.

## Provenance and limits

The format and engine function-name table were compared against the public [Helco/Pitfall reverse-engineering repository](https://github.com/Helco/Pitfall), especially its `ScriptDisassembler`, `ERScript`, `EScriptData`, and `ScriptTables.json`. Gizmo uses the public function-name table as embedded data; the decoder is a separate bounded implementation and fixes the reference reader's zero-count type-row loop for this corpus. Attribution and the upstream MIT text are in [`THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md).

The disassembly is read-only. Gizmo does not rewrite scripts, reconstruct editable source, infer meanings for unknown opcodes, or simulate engine behavior. The associated structured text views are documented in [text and structured asset views](text-views.md), with particle fields detailed in [particle definitions](particles.md).
