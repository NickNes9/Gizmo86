# Research and software links

A deduplicated index of external software, repository, and API references already cited or used by this project. It records the use/status documented in the repository; a link is not an endorsement, dependency decision, or permission to redistribute. The cited collection was inspected read-only. For source claims and provenance, see [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md), [COLLECTION-LAYOUT.md](COLLECTION-LAYOUT.md), and [RESEARCH.md](RESEARCH.md).

## Community repositories and tools

2026-10-12 application map: [PROJECT-REVIEW-2026-10-12.md](PROJECT-REVIEW-2026-10-12.md) relates these tools to current source and remaining tasks, including a diagnostic ABI defect, Helco reader audit candidates, PC autosplitter equipment-state leads and expanded REA main DLL admission. No third-party tool executed.

2026-10-09: [NSA/Ghidra](https://github.com/NationalSecurityAgency/ghidra) — executable disassembly/decompilation and reusable analysis projects, including direct headless scripting. Suitable candidate for PC x86/PE research independently of REA; no new installation or execution. [Assessment and workflow](GHIDRA-ASSESSMENT.md).

New research reference (2026-10-09): [morluto/rea](https://github.com/morluto/rea) — external CLI/MCP analysis tooling with a Ghidra bridge; promising for targeted native-executable queries and saved evidence. Windows x86 source/package support must be confirmed before a pilot. Inspected only, not installed, executed or added as an app dependency. Detailed sources and staged plan: [REA-ASSESSMENT.md](REA-ASSESSMENT.md).

| Source | Purpose | Recorded use and status |
| --- | --- | --- |
| [Helco/Pitfall](https://github.com/Helco/Pitfall) ([pinned ERModel.cs](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERModel.cs)) | PTLE tooling, including `TexConvert`, format code, model templates, and a Unity importer. | `TexConvert` produced the reference `quickclaw_body.dds`/`.png`; TXFL field layout and Morton ordering were compared/read, and `ERModel.cs` plus related model references informed research. It is reference material, not an independent specification; format hypotheses require validation against this game's bytes. Not executed as part of the documented read-only repository review. Current local reference outputs: `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research`; current converter executable: `C:\Users\Nick\Downloads\Sort\PITFALL\05-third-party-tools\texture\TexConvert.exe` (collection inventory; not run in that review). |
| [DaveUltra/ptle](https://github.com/DaveUltra/ptle) | PC engine/entity headers, virtual-table and memory notes, Ghidra database, and ASI mod source. | Inspected on 2026-10-06 for camera/UI class layouts and WindowedMode source. Its window/global addresses agree with independent local evidence. Useful research, not blanket validation of all patches; no downloaded plugin was installed. |
| [Avasam/ptle-tools](https://github.com/Avasam/ptle-tools) | Community PTLE tools/notes monorepo and submodule index. | Follow-up source review recorded the PC-to-Dolphin texture-pack pipeline, NTSC GameCube-only DMW codes, level/transition metadata leads, and submodule provenance. Its output is for Dolphin, not PC replacement. The root repo is LGPL-2.1 and submodules have separate licenses. See [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md#follow-up-repository-review-2026-10-12). No tools executed. |
| [Avasam/Pitfall](https://github.com/Avasam/Pitfall) | MIT fork of Helco's PTLE asset-conversion and parser project. | Read-only review of TexConvert, ERModel, script/function tables, level and animation parsers, plus the WIP model converter. Good parser leads; not independent from Helco and not a complete textured/animated model pipeline. See [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md#follow-up-repository-review-2026-10-12). No code executed. |
| [Avasam/PitfallARCTool](https://github.com/Avasam/PitfallARCTool) | GPL-3.0 fork of UltiNaruto's ARC tool. | Source reviewed for ARC and IND handling. Distinct from the UltiNaruto submodule pinned by ptle-tools; BE offset handling and the index-update command need disposable validation before use. See [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md#follow-up-repository-review-2026-10-12). Not executed. |
| [blupeecounter/pitfall-tracker](https://github.com/blupeecounter/pitfall-tracker) | PopTracker item-tracker pack for the PTLE randomizer. | URL supplied by the user. Reviewed as a derived level/location list. Its 37 level labels were compared with the game's `quickdat\Levels`; only a partly reworded subset matched, so the game's data remains authoritative. Reference only. |
| [blupeecounter/PTLE-Manual-Archipelago](https://github.com/blupeecounter/PTLE-Manual-Archipelago) | Python Archipelago manual pack for PTLE; includes rule/data validation. | URL supplied by the user. `DataValidation.py` was considered as a validation-pattern example. The pack is not a source for ARC/TXFL/model/audio formats. Reference only; no project dependency. |
| [PopTracker](https://github.com/black-sliver/PopTracker) | Platform used by the pitfall-tracker pack. | Cited to identify the pack ecosystem; no PopTracker runtime or project integration is recorded. Reference only. |

## Local collection software and binaries

Collection root at the time of the 2026-10-05 layout: `C:\Users\Nick\Downloads\Sort\PITFALL`.

| Current path | Purpose | Recorded use and status |
| --- | --- | --- |
| `05-third-party-tools\game-plugins\Gizmod\Randomizer.asi` | Gizmod randomizer plugin build. | PE headers/imports/exports were inspected read-only. It exports `gizmodInstance` and `pluginInstance`; it imports file/text and shuffle routines, with no graphics imports. Not executed. No source, licence, or compatible loader was found/documented. |
| `05-third-party-tools\game-plugins\loose\Randomizer.asi` | Separate loose Randomizer plugin build. | Same size as the Gizmod copy (108,544 bytes) but a different SHA-256; preserve as a distinct build. No source, licence, or origin URL recorded; not executed. |
| `05-third-party-tools\game-plugins\Gizmod\CheatLab.asi` | CheatLab plugin. | Read-only PE inspection indicates a Win32 in-game menu/overlay and hotkey timer; not executed. No source, licence, or loader recorded. |
| `05-third-party-tools\game-plugins\Gizmod\WindowedMode.asi` | Windowed-mode plugin. | Read-only PE inspection found window visibility and rectangle-adjustment imports; not executed. No source, licence, or loader recorded. |
| `05-third-party-tools\game-plugins\Gizmod\binkw32.dll` | Smaller Bink DLL distributed with the Gizmod files. | Exports were inventoried; it differs from the installed game's Bink DLL. Not called or redistributed. Licence and relationship to the plugin set remain unknown. |
| `D:\Games\Pitfall - TLE\Game\binkw32.dll` | Bink decoder shipped with the installed PC game. | Export table and relationship to loose `.dee`/`.smo` media were inspected. It has not been called by the project. Stage 14 planning defers choosing a decoder/playback path pending compatibility and licence research; do not bundle the game DLL. |

The collection records that its plugin folder had no installer, source, README, or licence, and the installed game scan found no known ASI loader. This is evidence about the inspected copies, not proof that no loader exists elsewhere.

## Linked software documentation and technical references

| Reference | Purpose | Recorded use and status |
| --- | --- | --- |
| [FFmpeg CLI documentation](https://ffmpeg.org/ffmpeg.html) | Stream selection and codec command-line arguments. | Used as the documented reference for the audio-link workflow; CLI decoding/mapping is distinct from in-app playback. |
| [FFmpeg Bink demuxer source](https://raw.githubusercontent.com/FFmpeg/FFmpeg/master/libavformat/bink.c) | Bink container/header details. | Used to check header fields and recognition bounds; not used as a playback dependency. |
| [Python `wave`](https://docs.python.org/3.12/library/wave.html) | Standard-library WAV reader. | Used for WAV verification; no external Python package. |
| [Avalonia supported platforms](https://docs.avaloniaui.net/docs/supported-platforms) | Desktop UI platform support. | Cited in historical architecture guidance for the cross-platform Avalonia shell. |
| [Avalonia StorageProvider](https://docs.avaloniaui.net/docs/services/storage/storage-provider) | File/folder picker API. | Cited for the desktop folder-picker implementation. |
| [WPF overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) and [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) | Framework/platform and .NET support references. | Cited for the historical recommendation of a .NET 10/Avalonia desktop app over Windows-only WPF. |
| [.NET `EnumerationOptions`](https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions?view=net-10.0) and [`Directory.Move`](https://learn.microsoft.com/en-us/dotnet/api/system.io.directory.move?view=net-10.0) | Filesystem traversal and publication semantics. | Cited in the Stage 2 implementation report. |
| [VirtualQuery](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualquery), [VirtualQueryEx](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualqueryex), and [memory-protection constants](https://learn.microsoft.com/en-us/windows/win32/memory/memory-protection-constants) | Windows memory inspection API references. | Cited by runtime capture/collector notes. |
| [SetCooperativeLevel](https://learn.microsoft.com/fil-ph/previous-versions/windows/desktop/ee417921%28v%3Dvs.85%29) and [foreground DirectInput device behavior](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee415221(v=vs.85)) | DirectInput cooperative-level and foreground/background behavior. | Cited while documenting the game's keyboard-device flags and focus handling. |
| [AdjustWindowRectExForDpi](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-adjustwindowrectexfordpi) | Client-to-outer window sizing. | Cited for the D3D9 proxy's DPI-aware window sizing path. |
| `github.com/microsoft/win32metadata` — mention only; no direct URL in the source note | Windows bitmap compression constants. | Cited by name for `BI_RGB`/`BI_RLE8` values in `formats/arc.md`; exact source page is not recorded. No URL is inferred. |

## Scope and gaps

Newly researched resources, with platform distinctions and verification limits: [ADDITIONAL-RESEARCH-LINKS.md](ADDITIONAL-RESEARCH-LINKS.md).

This index consolidates direct URLs found in the scanned project guidance, external-reference/research/layout docs, runtime and format notes, and task records. Some repositories are named only by owner/repository slug; their direct URLs, licences, and any more specific usage are explicitly left unknown rather than guessed. Historical planning and reference links may be superseded; consult the linked research document for the evidence and date behind each status.
