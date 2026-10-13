# Current project and research-tool review

2026-10-12. The initial review inspected current source, research documents, recent Git history and selected public references without editing app/native code. A later source-only repair is recorded below. No build, test suite, installation, game launch or registry/asset write was performed.

## Current state found

OpenCode has advanced the implementation beyond the old initial handoff:

- `GameSettingsViewModel` carries presentation mode, FOV multiplier and staged defaults through the unified settings flow.
- `ExportAsWindow` exposes Original/PNG/compatible DDS/JPEG/static FBX, quality, scale, axis mapping and V flip. `FbxWriter` implements the requested (x,z,-y) axis mapping. FBX is ASCII with sidecar PNG, not embedded textures or animated export.
- `FBX-ASCII-COMPATIBILITY.md` records why Assimp-only verification missed Blender's threaded ufbx scalar-count requirement, and records user feedback for UV/axis changes. Preserve that importer-specific evidence.
- `GameScriptReader` reports entry metadata/type tags and textual plausibility; it does not decode native script bodies or opcodes. Skeleton/rig/clip playback remain open.
- `RUNTIME-U04-BINDINGS.md` contains a later slot/action table after its earlier unresolved narrative; checklist/handoff entries still say a human action mapping is needed. Separate the now-recorded mapping from still-unproven write/game acceptance.
- Recent history ends at `dc5d16e104f708a866e56b049d6c47c2700f0bd5` with startup/command/device tracing attempts. Those changes are newer than the headline handoff. Git status failed with “must be run in a work tree” even with explicit paths; history was readable. No clean-tree claim or Git repair is made here.

Most of this review remains source/document analysis. The draw-trace section below adds one controlled runtime diagnostic; it is not visual acceptance. Existing unchecked acceptance items stay unchecked.

## Device draw diagnostic: slot repair and controlled runtime capture

At the initial review, `native/d3d9proxy/draw_trace.h` declared slot13 as DrawPrimitive and allocated/copied only21 pointers before replacing the device's lpVtbl. Against the declared IDirect3DDevice9 ABI this was wrong:

| Zero-based slot | Actual method |
| --- | --- |
| 12 | ShowCursor |
| 13 | CreateAdditionalSwapChain |
| 15 | GetNumberOfSwapChains |
| 20 | SetDialogBoxMode |
| 81–84 | DrawPrimitive, DrawIndexedPrimitive, DrawPrimitiveUP, DrawIndexedPrimitiveUP |

The standard table has 119 entries. Redirecting slot 13 to a DrawPrimitive-signature function mismatches the ABI, and replacing the table with 21 entries leaves later calls outside the allocated table. A first-call log cannot establish method identity or make this valid. [Primary header declaration](https://github.com/mingw-w64/mingw-w64/blob/master/mingw-w64-headers/include/d3d9.h).

The include/install are gated by GIZMO_DRAW_TRACE in engine_bridge.h; ordinary builds omit this diagnostic. The packaged helper was not rebuilt or byte-inspected here, so exclusion in a particular existing DLL is not independently confirmed.

### Repair and runtime evidence

`native/d3d9proxy/draw_trace.h` derives the table size from `sizeof(struct IDirect3DDevice9Vtbl)`, checks for 119 entries, and uses the actual slots 81–84 with correctly typed signatures. Vertex-buffer draws log their arguments and bound texture without dereferencing engine buffers; UP draws inspect at most four submitted positions after a readable-range check. The diagnostic caps detailed records at 96 per method and then reports totals.

The first opt-in build replaced the device's `lpVtbl` with a full-table copy. Both the hooked build and a copy-only build then ended with access violation `0xC0000005` before a draw callback. That approach is discarded: the game expects the original vtable address to remain attached to the device.

The current implementation patches draw methods in the original table after temporarily changing its page protection, then restores that protection. The narrow build (`build.ps1 -DrawTraceIndexedUpOnly`) patches only slot84 (`DrawIndexedPrimitiveUP`). It compiled as i386 (110,080 bytes) and verified undecorated `Direct3DCreate9` and `Direct3DCreate9Ex` exports. The four-method in-place build has not yet been runtime-tested.

One 12-second run on `D:\Games\Pitfall - TLE - disposable` used 1280x720 windowed output with `engine_display=1`, `camera_aspect=1`, `ui_scale=1`, and video `fit`. It stayed running until closed. Slot 84 recorded 97 repeated full-window quads from caller `0x0069C752`, with first-four position bounds `0,0..1280,720`; the bound texture was 512x512. The video trace then reported `001b.smo`, 640x480, in Fit mode. A prior bridge-disabled comparison reported the same repeated quad at `0,0..1600,1200`, confirming that the display bridge updates the engine's draw coordinates to the selected window size. This does not prove the startup still's own source aspect is preserved; identifying and fitting that still remains open. No screenshot-based acceptance or test suite was performed.

The disposable folder was returned to its initial state after the capture; the installed game was untouched. The diagnostic DLL, settings and logs are archived at `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-draw-trace-build` (`d3d9.drawtrace-indexedup.dll`, `drawtrace-bridge.ini`, and `drawtrace-indexedup-02-bridge.log`). The UI callsite hooks can observe the same indexed-UP submission, so correlate by caller/address rather than summing the two traces.

## Tools mapped to remaining work

| Tool/reference | Best use now | Boundary |
| --- | --- | --- |
| Direct Ghidra | Reusable annotated PC executable analysis; functions, callers, data readers and dispatch | First compare a known function on matching bytes; static inference needs data/runtime corroboration |
| REA | Optional agent interface and saved targeted query evidence on top of Ghidra | Pin package, confirm Windows x86 support and native artifact; no Gizmo runtime dependency |
| DaveUltra/ptle | Existing PC Ghidra project, virtual tables, headers/SDK and mod source | Match executable/hash/base before importing knowledge; do not assume REA reuses that existing database |
| Helco/Pitfall | Audit ScriptDisassembler, AnimationConvert, LevelConvert and core reader code before rebuilding readers | Directories are visible, but body files could not be fetched in this pass; no working-converter claim. ModelConvert is labeled WIP |
| Avasam/ptle-tools | Index extraction/texture tools and console comparison material | PC versus Dolphin/Wii boundaries stay explicit |
| Avasam PC autosplitter | Seed read-only inventory/loading/zone observations | Version-sensitive state addresses are not native grant functions or proof of safe writes |
| Collection Blender importers/Q lineage | Compare already documented strip/material behavior and level geometry layouts | Reuse solved models; level mesh import alone is not a proven placed scene graph |
| PitfallARCTool/QuickBMS/TexConvert | Independent extraction/texture reference outputs | Extraction success does not validate repacking; avoid replacing working native readers with subprocesses |
| FFmpeg/vgmstream, ufbx/Blender | Codec/importer-specific comparisons where a concrete gap remains | Keep already working audio and FBX paths; Assimp alone is insufficient Blender evidence |
| Gizmod/Randomizer/CheatLab/WindowedMode | Later source/ABI research into item/state/transition mechanisms | Classified local copies exist; do not execute unknown plugins, replace Bink or infer a compatible loader |
| Tracker/Manual Archipelago | Names, locations and later progression vocabulary | Derived game lists are not binary formats, a PC engine SDK or a save/load implementation |

Primary references checked: [DaveUltra README](https://github.com/DaveUltra/ptle), [Helco tree/README](https://github.com/Helco/Pitfall), [Avasam tools](https://github.com/Avasam/ptle-tools), [PC autosplitter source](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl). Existing local tool details remain in [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md) and [RESEARCH-LINKS.md](RESEARCH-LINKS.md); collection files were listed only, not run.

### New useful inventory lead

The PC autosplitter names eight equipment states: sling, torch, pickaxes, TNT, shield, raft, gas mask and canteen, at module-relative expressions 0x4EEBA4 through0x4EEC68 with stride0x1C. It also reads loading/zone and pointer-based health/idol state, with documented instability. These are candidate observations to validate against our exact build; do not treat them as absolute live VAs or equate setting a bool with granting equipment. [Autosplitter](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl).

This narrows U06's starting search. Its current “no established ownership flag/runtime location” means not validated locally; community candidates do exist. Next: trace reads/writes around the candidate equipment structure in matching static analysis, then plan a read-only before/after acquisition observation. Quantities, dependencies, save persistence and new-game grant semantics remain open.

### REA update since the previous assessment

Current main's Windows guide now admits native x86/x64 PE applications **and DLLs**, unlike the EXE-only boundary reviewed on2026-10-09. This makes static Gizmod/ASI inspection a future candidate too. The guide still distinguishes main from releases through5.0.0; current npm availability and actual local readiness remain unverified. [Current Windows guide](https://github.com/morluto/rea/blob/main/docs/windows-ghidra-p0.md).

Local PATH lookup found node.exe, but no java/rea/ghidraRun command. This is not proof of absence from disk; private/bundled installations may exist. The old MinGW environment file points to a header location no longer present. Inventory actual installations rather than reusing stale paths.

## Recommended order

1. **Startup image and menu underline.** The slot84 trace identified the fullscreen image call at 0x69C74C; a source-aspect Fit wrapper is now built and staged in the disposable copy. Its first on-screen result still needs visual acceptance. The 8x8 underline theory was withdrawn; a bounded text-item owner trace is staged for the next main-menu capture. Keep underline alignment open until the live producer and positions are measured. Runtime-test the four-method trace separately before using it for broad captures.
2. **Known-answer Ghidra pilot**, reusing the existing camera/launcher function evidence and matching community database if available. Add REA only after direct analysis works and its packaged bridge is proven useful. Prefer persistent sessions and targeted saved queries over repeated cold imports.
3. **Audit Helco script/animation/level readers**, then choose one gap. Scripts are a useful V1 priority because the current reader is metadata-only; use Ghidra to resolve the missing dispatch/operand semantics after existing source is assessed.
4. **Rig/animation slice**, one character and one known clip, proving associations/bind pose/timing before wiring playback.
5. **Inventory/admin research later**, starting with validated PC autosplitter candidates and source/ABI references; retain V2 modding and reversible-write gates.

Each step needs its own implementation/research authorization and report. No tools installed and no pilot started in this review. Documentation maintenance should reconcile stale “next U01” and mapping-pending claims against the later source/evidence; preserve historical conclusions as dated history rather than deleting them.
