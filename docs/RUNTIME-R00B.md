# R00B — recovered captures and FOV trace

2026-10-05. Offline analysis only: no game launch, live memory access, game patch, registry write, build or tests. Luna audited the collector; the parent traced the module.

### 2026-11-20 action-descriptor addendum

The initializer referenced below was later disassembled instruction by instruction. It builds
60 consecutive 8-byte CRC32-name/action-code descriptors from VA `0x8489D0`; the descriptor
area starts at `0x90E1B8`. Measured codes include `DEBUG_MENU=0x17`, `DEBUG_PHYSICS=0x18`,
`DEBUG=0x1F`, `ENABLE_CHEAT=0x2C`, and `SKIP_ALL_INTRO_SCREENS=0x37`. These are semantic
action codes, not physical keys. The old 76–135 ordinal claim remains false. The descriptor
reader, key binding, and runtime reachability are still unknown; the complete code table and
provenance are recorded in [GAME-RUNTIME §14](GAME-RUNTIME.md#2026-11-20-addendum-debug-actions-within-the-descriptor-initializer).

## Recovery and provenance

Found captures in `C:/Users/Nick/AppData/Local/Temp/opencode/engine-dump` using GAME-RUNTIME's Safety-section workspace clue. Preserved four inputs, inventory.json, an analysis-only PE and six disassembly extracts in ignored `artifacts/research/runtime-r00b-20261005/`. Do not commit/distribute proprietary captures.

Reproduce: `python scripts/research/runtime_capture_inventory.py --captures <directory> --out <new-directory>`. The utility is offline and refuses existing output. Pointer occurrences are byte evidence, not automatically instructions or patch signatures.

| Input | Bytes | SHA-256 |
| --- | ---: | --- |
| module.bin | 5,672,960 | 5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909 |
| regions.bin | 15,859,712 | 244abc753549a87f85287fd29825e8123d05ee6081c2fd3f7427cbc09966485b |
| region-map.txt | 2,616 | d233abcaf8e355230a67f65ae988fff80b57db7d97bb84b5cdbf540c5efe939a |
| base.txt | 14 | 71fdfb796eff428f8ab85403265e171f76746c618f49ad3a87c9a35187de5ef0 |

Base file: 0x400000. Timestamps and dump-both.ps1 suggest sequential same-process captures on October 2, but no contemporaneous PID/build manifest exists. Snapshot is not atomic. All 17 mapped module overlaps (2,265,088 bytes) match exactly; this supports byte correspondence, not target-map completeness/protections.

Surviving disposable EXE hash: `1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f`. Against today's installed original, exactly one byte differs: PE Characteristics at 0x13e, 0x0f→0x2f (field 0x010f→0x012f), enabling Large Address Aware. Capture header also has 0x012f. Consistent with the patched disposable copy, not proof of its fingerprint at capture time. No code-section difference between those disk files was found.

## Legacy collector invalidates region claims

Both collector copies called **VirtualQuery** on their own mappings, then ReadProcessMemory on the game handle at those addresses. Correct target enumeration needs **VirtualQueryEx(handle, ...)**. They also counted PAGE_READWRITE as executable and PAGE_NOACCESS as readable, mislabelled mapped regions, ignored read errors and flattened unrelated regions.

Primary API sources: [VirtualQuery](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualquery), [VirtualQueryEx](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualqueryex), [protection constants](https://learn.microsoft.com/en-us/windows/win32/memory/memory-protection-constants).

Historical assertions of six private executable regions, target protections and complete coverage are unproven. Successful reads still targeted game memory, so matching overlap bytes remain useful. Never infer target allocation identity from this map or search across flattened boundaries.

Repo dump-all.cs now uses VirtualQueryEx, explicit protection classes, guard exclusion, mapped/private labels, read-failure notes and a 128 MiB total limit. It still explicitly covers below 2 GiB with a 32 MiB region limit, not complete LAA/x64 memory. **Not built/run this session**; old compiled/temp tools unchanged. Fresh captures still require exact PID/path/build, per-range results and a full manifest.

## Concrete ChangeFOV chain

All VAs below refer to recovered base 0x400000; RVA=VA−0x400000. These are offline anchors, not validated live hooks.

| VA | Observed bytes/instructions |
| --- | --- |
| 0x883794 | ChangeFOV string |
| 0x8eef10 | Registration-like record: name pointer, `f` signature pointer, 0x20, function pointer 0x53aa40 |
| 0x53aa40 | Calls 0x65c140 on argument, dereferences result, loads global 0x90f0ac into ECX and calls 0x649f80 |
| 0x649f80 | Normalizes float with +180/−180 constants, writes object+0x5d58, calls 0x647280 with zero |
| 0x647280 | Reads +0x5d64/+0x5d60, combines +0x5d5c/+0x5df8 and +0x5d58/+0x5df0; invokes subobject +0x10 via vtable+0x24 |

180.0 and −180.0 were decoded at 0x86ad98 / 0x8a6e3c. Degrees are plausible; horizontal/vertical policy remains unproven. Global 0x90f0ac holds 0x03f21030, whose object/vtable is outside trustworthy module-only evidence. No call/write was made. FOV serialization token 0x8c5198 has a push reference starting 0x7f5d47, a second camera lead.

## Shader and admin leads

Embedded declarations near RVA 0x4fd124: vsProjectionMatrix(c72), vsViewProjectionMatrix(c76), vsWorldMatrix(c80), vsWorldViewMatrix(c84), vsWorldViewProjectionMatrix(c88). Trace shader uploads; these declarations do not prove active pass use, and SetTransform cannot be assumed sufficient.

ENABLE_CHEAT at 0x870328, DEBUG_MENU at 0x870498 and DEBUG_PHYSICS at 0x870488 are entries in the initializer sequence. Each name is passed to the CRC32 function, and its hash/code pair is written into the 60-entry descriptor area. A later static trace found VA 0x5DEB34 walking that area and inserting the pairs through the helper at 0x6F3C00. The later input-query route, physical binding and runtime reachability remain unproven; descriptors and registry insertion are not proof of working cheats or toggles.

## Next task

Resolve the subobject/vtable call from 0x647280 and trace projection construction/upload. A fresh read-only object capture on a disposable run may be needed. Correctly capture exact PID/build and target ranges; compare world and UI passes at baseline 4:3 and widescreen before selecting patches.

Recovery and offline anchor tracing are complete. Live world/UI capture and a proven aspect/HUD hook remain open. Routine asset work can proceed independently in Open Code.
