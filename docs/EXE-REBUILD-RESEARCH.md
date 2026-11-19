# Pitfall PC executable: decompilation, modification, and x64 path

Updated 2026-10-23 after read-only header and project-source review.

## Current executable

Installed file: D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe

| Field | Observed value |
|---|---|
| SHA-256 | 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F |
| Size | 1,850,880 bytes |
| PE machine | 0x014C — x86 |
| Optional-header magic | 0x010B — PE32 |
| COFF characteristics | 0x012F |
| Large Address Aware | Yes; bit 0x0020 is set |
| Sections | .text and .rsrc |
| CLR directory | Zero; native executable |

The LAA flag is already present in the current installed EXE. It lets a compatible 32-bit program use addresses above 2 GB on supported Windows configurations. It does not turn the game into a 64-bit program. The earlier RESEARCH.md entry describes an older input binary with characteristics 0x010F and the one-byte change that produced 0x012F; retain that historical result while distinguishing it from the current installed file.

Adjacent binkw32.dll, KBhook.dll, and the local D3D9 proxy are x86 too. A 64-bit EXE cannot load those 32-bit DLLs in-process.

## What each route can produce

| Route | What it can do | What it cannot establish |
|---|---|---|
| **Decompile / reverse engineer** | Disassemble x86 instructions and produce C-like pseudocode, function relationships, likely structures, and call paths. Use this to understand a targeted engine routine or file reader. | It does not restore original source, comments, exact types, the original build system, asset authoring projects, or proof that a path executes in a given scene. Pseudocode is an analyst's reconstruction. |
| **Binary patch or proxy / plugin** | Change selected behavior while the original x86 engine remains responsible for the rest. Gizmo already has a source-buildable x86 D3D9 proxy, and project/community material includes tool and mod code. Changes must be exact-build-specific, guarded, reversible, and tested on a disposable copy. | A proxy or mod DLL is not a rebuilt game engine. Absolute addresses and internal ABIs can break across EXE versions. |
| **Full source rebuild** | Recompile the original engine if its complete source, dependencies, build inputs, and rights are available. | The inspected Gizmo and DaveUltra material contains research and mod/tool source, not the complete original game engine or its original build inputs. No full-source rebuild path is currently available. |
| **Native x64 port** | A reconstructed or recovered engine could eventually target 64-bit. | Changing the PE machine/header flag is not a port. A port requires source-level treatment of pointer widths, calling conventions, assembly, data layouts, dependencies, renderer integration, and all x86 in-process plug-ins. With the current material this is a major engine-reimplementation project. |

## Existing Ghidra lead

The archived PC reference includes:

artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Memory Research/PC/Ghidra/PITFALL The Lost Expedition.exe.gzf

The file is 36,060,485 bytes, SHA-256 F119502B8C6DDBA72418694C0F44F12F1E3782CF23EAA9B7189612480645E836. Its outer header names a Ghidra Program. This review did not open, import, or modify it. Its internal executable identity, architecture configuration, analysis coverage, and annotations remain unverified.

The next useful step is to work from copied files: verify the database's stored program identity and image base against the EXE hash and known base, inspect function coverage, then compare one previously measured routine. Do not patch or export a reconstructed engine from that first inspection.

## Recommendation

Keep the near-term work on reversible x86 hooks and data-level changes. Use Ghidra for targeted engine understanding. Treat a native x64 engine as a separate long-term port project, and only reopen it if complete source/build materials appear or the reverse-engineering pilot demonstrates enough reconstructable behavior to justify a rewrite.

## Sources and provenance

- Installed executable header and SHA-256 verified read-only on 2026-10-23.
- Ghidra official project overview: https://github.com/NationalSecurityAgency/ghidra
- Microsoft PE format: https://learn.microsoft.com/en-us/windows/win32/debug/pe-format
- Microsoft 64-bit programming guidance for game developers: https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/DxTechArts/sixty-four-bit-programming-for-game-developers.md
- DaveUltra PTLE source repository: https://github.com/DaveUltra/ptle; archived project files inspected locally contain mod/tool material rather than the full original engine build.
- GHIDRA-ASSESSMENT.md: existing bounded analysis proposal and pseudocode limitations.
- No installed game, Ghidra database, source, or executable was changed or launched.
