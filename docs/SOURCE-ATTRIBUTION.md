# Research source attribution

Use this record format for new findings in `docs/`. Credit the person, project, or organization that supplied the information, and make clear what evidence supports the claim. A link alone is not enough when the source has an identifiable author or project name.

## Record each source

For each research claim, include:

- **Claim:** the specific statement this source supports.
- **Credit:** author, creator, project, studio, organization, or publisher as shown by the source.
- **Source:** document/page/tool title and a direct URL, or the game's relative path plus archive/member name.
- **Accessed:** date inspected; for local game data, include the tested game edition/build when known.
- **Verification:** how we checked it (for example, direct file parsing, byte comparison, a controlled runtime observation, or comparison with a second source).
- **Limits:** what the source does not establish, and whether the conclusion is confirmed, inferred, or still a hypothesis.
- **Evidence:** link to saved captures, logs, scripts, tables, or another research note when available.

Suggested compact form:

```text
Claim:
Credit:
Source:
Accessed:
Verification:
Limits:
Evidence:
```

## Local game data

Credit the game title and edition, then give the path relative to the game data root, archive name and member, and the extraction/parser used. Keep original bytes read-only. A decoded string or call is evidence of stored data; it does not by itself prove the PC runtime behavior.

## External and community references

Credit the page's named author or community project, the page title, and a direct link. Record the access date. Say exactly which part informed the note, and independently verify gameplay or format claims against the PC data/runtime before treating them as facts. Do not present a search-results page as the source when a direct page is available.

## Future in-app credits

The Gizmo **Files → Credits & Sources** view lists the game-data creators, DaveUltra, Avasam and creepy koala, Helco, Blupee and Cyb3R, the PS2 Developer Wiki, DISC-Manchester, caol64, XboxDevWiki, nickheyer, and Microsoft, with direct HTTPS links where applicable. It separates credit from proof status: a credited guide may inform an investigation without verifying its claim. The in-app page is a concise discovery list; this document remains the detailed claim-by-claim source ledger. Check license and redistribution terms before bundling third-party text, images, or code; link or summarize material instead.

## 2026-10-21 — DirectInput full-input auto-detect and layout monitor

**Claim:** DirectInput exposes attached device input objects, including buttons, axes, and POV hats, and accepts a custom data format for reading their states.
**Credit:** Microsoft Corporation.
**Source:** [IDirectInputDevice8::EnumObjects](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417889%28v%3Dvs.85%29), [DIDATAFORMAT](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416606%28v%3Dvs.85%29), [IDirectInputDevice8::SetDataFormat](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417925%28v%3Dvs.85%29), Microsoft Learn's [DirectInput and XUSB device mapping notes](https://learn.microsoft.com/en-us/windows/win32/xinput/directinput-and-xusb-devices), [joystick polling guidance](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee418631%28v%3Dvs.85%29), and [axis data interpretation](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee418270%28v%3Dvs.85%29), and [IDirectInputDevice8::GetProperty](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417908%28v%3Dvs.85%29).
**Accessed:** original references 2026-10-21; GetProperty added 2026-10-24.
**Verification:** the read-only DirectInput monitor enumerates buttons, axes, and POV hats, sets a matching custom data format before acquisition, polls state, and cancels cleanly. The connected Xbox One controller enumerated as 16 buttons, five axes, and one POV hat. The auto-detect capture now centers axes from the reported range midpoint or the documented normal 0..0xFFFF range if no range is available, and applies the configured deadzone consistently. User-provided Start.exe screenshot and saved `gp0_*` values cross-match the axis/button code ranges used by the editor: axis choices are included in the same action table as buttons, and the Gamepad Axis panel is a live readout.
**Limits:** the isolated probe read neutral state; physical stick/D-pad movement and in-game response remain unverified. DirectInput's device layout can vary by controller and driver. Applying a binding through Gizmo does not prove Pitfall responds to it.
**Evidence:** [U04 bindings and auto-detect status](RUNTIME-U04-BINDINGS.md); [research links](RESEARCH-LINKS.md); [isolated probe output](../artifacts/research/gamepad-capture-probe).

## 2026-10-22 — PC level-transition, item-switch, and item-randomizer research

**Claim:** an archived PC mod implements level-transition interception through a mutable `LoadLevelEvent`, reapplies an item-switch Boolean after level load, and randomizes pickups by intercepting collection events and granting the mapped item through game-owned routines.
**Credit:** DaveUltra's [Pitfall: The Lost Expedition repository](https://github.com/DaveUltra/ptle). Its `Mods/PTLE_Mods/src/Randomizer/main.cpp` header credits the original Randomizer mod to Avasam and creepy koala (`@wossnameGitHub`).
**Source:** archived local files under `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/`, specifically `ModLoader/dllmain.cpp`, `Randomizer/main.cpp`, `Randomizer/rando/item_rando.cpp`, and `CheatLab/command_palette.cpp`.
**Accessed:** 2026-10-22.
**Verification:** read-only inspection of the copied source shows the load wrapper dispatching a mutable event and passing the updated area CRCs to the original loader; the Randomizer listener registers for load/loaded events; item-rando registers collection listeners and routes replacement grants through the archived game's item-unlock routine. CheatLab documents `true` as item swapping disabled and `false` as enabled at its fixed Boolean address. The installed PC EXE was also fingerprinted as SHA-256 `1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f`; its packed PE section map shows the cited RVAs lie beyond the bytes stored on disk.
**Limits:** this does not show that the archived source matches either collected `Randomizer.asi` build or the currently supported Pitfall executable. The fixed addresses, event ABI, entrance behavior, and item-switch effect are not validated in the running game. No source was copied or executed; these are design leads only.
**Implementation note (2026-10-24):** Gizmo's candidate applies the source-derived Boolean through the validated game-thread helper. Its persistence rule follows the user's runtime report that switching became available after item five and their request to fix empty/removal behavior: preserve the unlock while at least one inventory row remains, relock when all nine rows are empty, and synchronize the Stink lookup gate with its owned row. Those persistence and removal rules are Gizmo design choices, not claims established by DaveUltra's source. Live acceptance remains pending; no upstream code was copied.
**Evidence:** [level/randomizer research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md); [inventory research](RUNTIME-U06-INVENTORY.md); [statistics feasibility](RUNTIME-GAMEPLAY-STATISTICS.md); [research links](RESEARCH-LINKS.md).

## 2026-10-22 — Developer/debug console research

**Reuse note:** On 2026-10-22, the public repository root showed no LICENSE file, and the archived source snapshot/README contained no license statement. GitHub documents that default copyright applies without a license; no CheatLab source was copied. Independently implement accepted workflows and credit DaveUltra. Recheck upstream or obtain permission before any reuse. Sources: [repository](https://github.com/DaveUltra/ptle), [GitHub licensing guidance](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository).

**Claim:** the installed PC game has registered debug/developer name leads and a tweak-file path, but this evidence does not establish an accessible vanilla console or debug menu. An archived PC community mod creates a Win32 Cheat Palette window; its loader's `showConsole` option opens a log console.
**Credit:** Edge of Reality / Beenox / Aspyr for the shipped PC game; DaveUltra for the [Pitfall: The Lost Expedition PC repository](https://github.com/DaveUltra/ptle) and archived CheatLab/ModLoader source; GameFAQs contributors for the [PC-labelled cheat page](https://gamefaqs.gamespot.com/pc/920721-pitfall-the-lost-expedition/cheats).
**Source:** installed executable `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe`; engine research notes [RUNTIME-R00B](RUNTIME-R00B.md), [RUNTIME-R00](RUNTIME-R00.md), and [GAME-RUNTIME §§12–14](GAME-RUNTIME.md); archived local mod source at `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/CheatLab/` and `src/ModLoader/config.ini`.
**Accessed:** 2026-10-22; installed EXE SHA-256 `1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f`.
**Verification:** hashed the installed EXE read-only and checked that `D:\tweak.txt` and a `tweak.txt` under the installed game folder are absent. Cross-read existing same-build engine-recovery notes and directly inspected the archived C++/INI source without compiling, installing, or running it. Opened the public DaveUltra repository overview and GameFAQs page.
**Limits:** string/registration evidence does not prove a reachable handler. The tweak parser and accepted variables are unknown. The archived CheatLab source revision and hardcoded addresses are not matched to the installed EXE. Its source-level close path ends with `ExitProcess(0)`, which may terminate the whole game; this was not runtime-tested. GameFAQs is user-contributed and its PC-labelled page contains console-platform sections; it is not a PC keyboard-code specification. No live game behavior was tested.
**Evidence:** [developer/debug research](DEVELOPER-DEBUG-RESEARCH.md); [engine confidence limits](RUNTIME-R00.md); [PC cheat catalog](U07-CHEAT-CATALOG.md); [research links](RESEARCH-LINKS.md).

## 2026-10-23 — PTLE community tracker and Manual Archipelago review

**Claim:** the PopTracker pack contains static per-level maps with manually placed pixel-coordinate locations and community-authored access/visibility requirements; its readme treats automatic PC/Archipelago/level tracking as future work. The companion repository defines a Python Archipelago Manual world with region, item, location, and requirement data; it is not a PC memory reader or game patch.
**Credit:** repository owner `blupeecounter`; the PopTracker manifest names `Cyb3R` as package author, and the Manual game's data names `Blupee` as creator.
**Source:** [blupeecounter/pitfall-tracker](https://github.com/blupeecounter/pitfall-tracker), especially [map locations](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/locations/locations.jsonc), [map definitions](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/maps/maps.jsonc), and [autotracking entry](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/scripts/autotracking.lua); [blupeecounter/PTLE-Manual-Archipelago](https://github.com/blupeecounter/PTLE-Manual-Archipelago), especially [regions](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/regions.json), [items](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/items.json), [locations](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/locations.json), and [setup guide](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/docs/setup_en.md).
**Accessed:** 2026-10-23; both repositories' default `main` branches inspected read-only through GitHub.
**Verification:** directly read repository metadata, file trees, README/manifest, map/location/item data, and relevant Lua/Python source files. Repository metadata reports no recognized license for either project; no license file was present in the inspected trees.
**Limits:** community routes, marker coordinates, and randomizer requirements are not independently verified against the installed PC build. The tracker labels itself early-stage; its SNES address is a generic example. The Manual setup guide is incomplete. No code, map images, or location dataset was copied or bundled.
**Evidence:** [PTLE tracker and Manual Archipelago review](research/PTLE-TRACKER-ARCHIPELAGO.md).

## 2026-10-23 — Avasam PTLE world, transition, and DMW research

**Claim:** world_infos.json provides an archive-name/CRC crosswalk that matches the local PC archive inventory (90/90 asset names) and current Gizmo PC CRC table (62/62 CRCs). transition_infos.json supplies a community candidate graph (62 areas, 132 directed exits). The US DMW watch set provides names for telemetry concepts such as current area/loading, player position/state, inventory, abilities, FPS, and effectors.

**Credit:** Avasam, Avasam/ptle-tools. The separate randomizer spreadsheet was user-supplied; its author was not identified from available metadata.

**Source:** [Avasam/ptle-tools](https://github.com/Avasam/ptle-tools), [world_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json), [transition_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json), [Dolphin Memory Watches](https://github.com/Avasam/ptle-tools/tree/main/Dolphin%20Memory%20Watches%20%28DMW%29), [PR #51](https://github.com/Avasam/ptle-tools/pull/51), and [Pitfall TLE Randomizer Logic Mapping](https://docs.google.com/spreadsheets/d/1NKVnWaJ3GNRyg4xnFV_zQFu2xYZjqSfS3P9DpTJUlq4/edit?gid=0#gid=0).

**Accessed:** 2026-10-23.

**Verification:** read the JSON and PR diff, checked spreadsheet validation fields, parsed the US DMW file (113 named entries), and compared community asset names/CRCs with docs/PC-LEVEL-LIST.md and src/Gizmo86.Desktop/ViewModels/PcLevelNames.cs.

**Limits:** matching names and CRCs establish a useful crosswalk, not that unused entries are loadable. Transition requirements and spreadsheet logic remain community candidates, not verified PC behavior. PR #51 is open/unmerged and its memory handling is Dolphin/GameCube-specific. DMW watch addresses and codes are NTSC GameCube-specific and are not PC memory addresses. No third-party code or data was copied.

**Evidence:** [randomizer and level-select research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md); [external reference audit](EXTERNAL-REFERENCES.md).
## 2026-10-23 — health maximum script-call lead

**Claim:** the decoded PC script corpus contains a candidate engine-native health-maximum path: `a03` calls `HarrySetMaxLife(int)` followed by `SetHarryCurHealth(int)`. This is not yet a validated Gizmo call route.
**Credit:** Edge of Reality / Beenox / Aspyr for the game; Helco's Pitfall reverse-engineering function table for the script call names/signatures; DaveUltra for the [PTLE PC research repository](https://github.com/DaveUltra/ptle).
**Source:** the installed `scripts.arc` fingerprint and Gizmo's generated [asset/function lookup](../artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json); archived `Mods/PTLE_Mods/src/CheatLab/command_palette.cpp` directly assigns `m_healthMax` and `m_healthValue`; the [DaveUltra repository README](https://github.com/DaveUltra/ptle) lists a PC Ghidra project under Memory Research.
**Accessed:** 2026-10-23.
**Verification:** read-only lookup of decoded script entries shows `HarrySetMaxLife(int)` in `a03` and `a62-win the game`; `a03` calls `SetHarryCurHealth(int)` immediately afterward. Read-only inspection of archived CheatLab confirms its max/current writes are direct memory assignments with no adjacent HUD call. The repository overview says it contains a PC Ghidra project, but that database was not opened for this finding.
**Limits:** VM table indices are not external function addresses. The native ABI, runtime registration pointer, and safe game-thread/VM invocation are unverified. No VM call was made and no source was copied.
**Evidence:** [health HUD trace](RUNTIME-HUD-TRACE.md#health-maximum-edit-and-detached-bars-2026-10-23); [script/control research](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md).

## 2026-10-24 — process resource display

**Credit:** Microsoft for the .NET `System.Diagnostics.Process` API documentation.
**Sources:** [`Process.TotalProcessorTime`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.totalprocessortime?view=net-10.0) and [`Process.WorkingSet64`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.workingset64?view=net-10.0).
**Use:** the Game Overview's Pitfall CPU and RAM values use these documented process properties. GPU is collected from matching process-specific `GPU Engine` 3D counters through PDH; the Windows counter value is checked for a valid status before display. The documentation notes that working set includes pages currently resident in physical memory and can include shared data; the Gizmo reading is not a private-bytes measurement.
**Verification:** one-second process CPU-time deltas are normalized by elapsed time and logical processor count; RAM displays the working set in MiB; GPU displays the busiest 3D engine instance. UI/build acceptance and comparison against Task Manager are pending.

## 2026-10-24 — VFC glyph-name Unicode suggestions

**Credit:** Adobe Type Tools contributors for the Adobe Glyph List For New Fonts (AGLFN).
**Source:** [AGLFN table](https://github.com/adobe-type-tools/agl-aglfn/blob/master/aglfn.txt), whose header explains its glyph-name/Unicode-value fields and intended name mappings.
**Accessed:** 2026-10-24.
**Use:** Gizmo adds an explicit, bounded mapping for the observed VFC glyph names and labels those code points as suggestions in the exported manifest and HTML gallery. Only the mappings needed for that sample are implemented; the third-party table itself is not bundled.
**Limits:** the VFC's own character map has not been decoded. An AGLFN name match is not proof of the font's actual encoding, and does not establish metrics, kerning, or that the VFC corresponds to the in-game atlas.


## 2026-10-25 — health-meter provider-path review

**Credit:** Helco for the decoded script function names/signatures; DaveUltra for the archived PC reverse-engineering notes and module-analysis materials; Edge of Reality / Beenox / Aspyr for the game code being studied.
**Sources:** Helco’s decoded `Pitfall/ScriptTables.json` function table, as recorded in the earlier health-script lookup, plus DaveUltra’s saved `module.bin` and `module-analysis.pe` under `artifacts/research/runtime-r00b-20261005/`; see the [health HUD trace](RUNTIME-HUD-TRACE.md).
**Use:** identifies the saved image’s `SetBossMeterInstance`, `SetBossMeterVisibility`, health setter, and LifeMeter slot 67 relationships. This led Gizmo to stop treating slot 67 as a general player-health refresh and instead collect a diagnostic snapshot.
**Limits:** the saved module image is not hash-linked to the supported executable. These findings do not authorize external native calls, and they do not prove the unresolved health HUD redraw behavior is fixed.

## 2026-10-25 — FBX axis metadata diagnosis

**Claim:** the fresh PC character exports store the original skeleton vertically along +Z; the legacy `(x, y, z) -> (x, z, -y)` option serializes it along +Y. The exporter's FBX `GlobalSettings` must therefore declare +Z-up/-Y-front for stored coordinates and +Y-up/+Z-front for transformed coordinates.
**Credit:** ufbx project maintainers for the independent ASCII FBX parser and Autodesk for the official FBX SDK/global-settings documentation.
**Source:** [ufbx](https://github.com/ufbx/ufbx); Autodesk [FbxGlobalSettings API](https://help.autodesk.com/cloudhelp/2018/ENU/FBX-Developer-Help/cpp_ref/class_fbx_global_settings.html) and [ASCII FBX format example](https://help.autodesk.com/cloudhelp/2020/ENU/FBX-Developer-Help/files/welcome_to_the_fbx_sdk/FBX_Developer_Help_welcome_to_the_fbx_sdk_what_is_autodesk_fbx_technology_html.html).
**Accessed:** 2026-10-25; ufbx Python binding 0.0.5 was installed only in a temporary inspection directory.
**Verification:** parsed fresh StClair exports from both axis modes, compared their declared axes with the serialized bone positions, and verified all 36 non-coincident-child bone frames remained aligned. The writer correction changes only the declared axes and front-axis sign.
**Limits:** Blender 5.2.3 rejects the ASCII FBX output, so the correction still needs a visual import check with a compatible tool or a future binary exporter. The third-party parser is not a Gizmo dependency.
**Evidence:** [FBX axis metadata correction](FBX-RIG-ANIMATION-EXPORT.md#fbx-axis-metadata-correction--2026-10-25); [import report utility](../scripts/research/Inspect-FbxUfbx.py).

## 2026-10-25 — explorer off-screen tick/culling patch lead

**Credit/source:** AABB (Axis-aligned Bittenbinder) and Avasam, as named in user-provided Discord screenshots. No server, message permalink, or date is visible in the capture.
**Claim:** The discussion reports a polymorphic call at vtable byte offset `+0x19C` in `EIEBeast_Tick`, associated by the author with the `ElExplorer` class, and a proposed fixed-address function-pointer replacement at `0x87659C` that always returns true. The author believes this makes explorers tick out of frame.
**Use:** Research lead only for explorer update/culling and state-machine behavior.
**Limits:** The executable/build, address type, ABI, runtime class scope, caller branches, state effects, and gameplay impact have not been independently verified. The screenshots call the off-frame explanation a best guess and identify breakpoint evidence as the confidence gap. No code or address from the screenshots has been applied to Gizmo or the game.
**Follow-up source:** Avasam, [DaveUltra/ptle PR #66, commit `64030a6dd778a091d310afaf0f3bc82ae6d711f8`](https://github.com/DaveUltra/ptle/pull/66/changes/64030a6dd778a091d310afaf0f3bc82ae6d711f8), `Mods/PTLE_Mods/src/ModLoader/dllmain.cpp`. The open, unmerged PR replaces an unconditional return-true vtable patch with an `EIExplorer_ShouldTick` wrapper that forces ticking only for the `explorer.fall` FSM state and delegates other states to the original method. Its description says “Untested.” The comment's “state 9” label and the code's state-name condition still need reconciliation. No code was copied or applied.

## 2026-11-04 — PS2 ICN and Xbox XPR0 save icons

**Credit:** PS2 Developer Wiki contributors for the published ICN field layout; caol64 for the independent parsing and rendering analyses; DISC-Manchester for the PS2 icon parser cross-check; XboxDevWiki contributors and nickheyer for XPR0 resource and NV2A format-register documentation.
**Sources:** [PS2 ICN Files](https://www.psdevwiki.com/ps2/ICN_Files), caol64's [ICN parsing analysis](https://babyno.top/en/posts/2023/10/parsing-ps2-3d-icon/) and [rendering walkthrough](https://babyno.top/en/posts/2023/10/rendering-ps2-3d-icon/), [DISC-Manchester/PS2-ICON-PARSER](https://github.com/DISC-Manchester/PS2-ICON-PARSER), [XboxDevWiki XPR](https://xboxdevwiki.net/XPR), and [discoxip `xpr.go`](https://github.com/nickheyer/discoxip/blob/v1.0.0/pkg/texture/xpr.go).
**Accessed:** 2026-11-04.
**Use:** independently checked the ICN header, signed fixed-point position/normal/UV fields, per-triangle vertex ordering, RGBA fields, texture-type flags, 16-bit texture and RLE stream, plus the XPR0 resource table and texture format register. Comparing the local icon preview with the supplied reference corrected the visible texture channel order to R/G/B from bits 0–4/5–9/10–14; the unreliable high texture alpha bit is forced opaque. The parsed normals and RGB vertex tint are now applied by the preview renderer and retained in FBX geometry layers. Gizmo's readers and writer changes are original implementations; third-party code was not copied.
**Limits:** local-game measurements are limited to the three `binaries.arc` entries. ICN preview/export still uses static shape 0; morph animation is not represented in the converted preview/FBX. The PC archive does not include `icon.sys`, so the model's original multi-light values cannot be reproduced exactly. XPR conversion is limited to DXT1/DXT3 and the tested save-icon resource shape; unsupported XPR variants remain available as raw exports.
**Evidence:** [console save-icon format notes](formats/console-save-icons.md); local archive measurements in [ARC format notes](formats/arc.md).

## 2026-11-07 — FontLab VFC/VFJ parser investigation

**Credit:** FontLab for its official format documentation; kateliev for vfjLib; LucasFonts for vfbLib.
**Sources:** [FontLab format overview](https://help.fontlab.com/fontlab/9/articles/understanding-font-formats/index.html), [FontLab format table](https://help.fontlab.com/fontlab/9/articles/font-and-metadata-formats/index.html), [vfjLib](https://github.com/kateliev/vfjLib), and [vfbLib](https://github.com/LucasFonts/vfbLib).
**Use:** distinguish FontLab's VFC compact binary working format from VFJ JSON and legacy VFB. FontLab documents VFC/VFJ input and output and TTF/OTF production export; the two open-source projects found target VFJ and VFB respectively.
**Limits:** neither vfjLib nor vfbLib is a VFC reader. No third-party code was installed or copied. A focused search found no open-source VFC parser, but this is not an exhaustive proof that none exists. Gizmo's existing VFC raster extractor remains sample-specific.

## 2026-11-13 — supported PC executable explorer-address mapping

**Credit:** the local *Pitfall: The Lost Expedition* PC executable; the explorer patch lead remains credited to AABB, Avasam, and the linked DaveUltra/ptle PR #66 above.
**Source:** `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe`, 1,850,880 bytes, SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`.
**Accessed:** 2026-11-13.
**Verification:** read-only PE header/section parsing and static disassembly at the PR's candidate helper address. The image base is `0x400000`; the screenshot's `0x87659C` maps inside the `.text` virtual range but beyond its stored raw bytes. The candidate `0x4846A0` lies in a high-entropy `.text` region and does not disassemble as meaningful x86 from the file.
**Limits:** this is an on-disk layout check only. It does not prove that either address is populated or callable after startup, identify the runtime vtable/class, or establish behavior. Runtime inspection is still required before any Gizmo control is considered.
**Evidence:** [developer/debug research](DEVELOPER-DEBUG-RESEARCH.md#supported-executable-address-mapping-2026-11-13).

## 2026-11-13 — PE image address mapping

**Credit:** Microsoft for the published PE/COFF image format specification.
**Source:** [PE format](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format).
**Accessed:** 2026-11-13.
**Use:** informed a new read-only Gizmo CLI parser for PE32/PE32+ image headers, section tables, preferred VA/RVA translation, and file-backed versus zero-filled virtual section ranges. The implementation is original and uses bounded reads; no third-party parser code was copied.
**Limits:** the CLI maps on-disk metadata only and does not inspect process memory, runtime page protections, rebasing, or unpacked code. The source change has not been built or run.
**Evidence:** [developer/debug research](DEVELOPER-DEBUG-RESEARCH.md#reusable-offline-pe-address-mapper-2026-11-13); implementation: `src/Gizmo86.Cli/PeImageCommand.cs`.

## 2026-11-13 — windowed D3D9 refresh-rate requirement

**Credit:** Microsoft.
**Source:** [D3DPRESENT_PARAMETERS structure](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent-parameters).
**Accessed:** 2026-11-13.
**Claim:** `FullScreen_RefreshRateInHz` must be zero when `Windowed` is true.
**Verification:** compared the documented requirement with `native/d3d9proxy/proxy.c`, where Gizmo forces D3D9 presentation to windowed mode. The configured and no-config safe-default paths now explicitly clear the field, and the CreateDevice log includes its applied value.
**Limits:** this source establishes a presentation-parameter requirement, not a refresh-rate selection mechanism or a diagnosis/fix for Pitfall's previous stalls. The source change has not been built or run.
**Evidence:** [D3D9 frame pacing notes](RUNTIME-PERFORMANCE-RESEARCH.md#d3d9-windowed-refresh-rate-normalization-2026-11-13).

## 2026-11-14 — Pitfall runtime threading and compatibility research

**Credit:** Microsoft for the Direct3D 9 and Windows Performance Toolkit documentation; DaveUltra and contributors to the PTLE community reverse-engineering repository; Edge of Reality / Beenox / Aspyr for the game executable being studied.
**Sources:** Microsoft [D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate), [Direct3D 9 multithreading issues](https://learn.microsoft.com/en-us/windows/win32/direct3d9/multithreading-issues), [D3DPRESENT intervals](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent), and [Windows CPU analysis](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis); DaveUltra [PTLE repository](https://github.com/DaveUltra/ptle) and [CheatLab source at commit 246f0483](https://github.com/DaveUltra/ptle/blob/246f0483b837bed01ca1575c2808095f6dd4e1a3/Mods/PTLE_Mods/src/CheatLab/main.cpp); local game executable at D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe, SHA-256 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F.
**Accessed:** 2026-11-14.
**Use:** distinguishes D3D API thread-safety from parallel game simulation, documents windowed presentation constraints, and reviews a community mod that moves only its command UI/message loop onto a worker thread while leaving the player tick hook inline. The executable import table and plain timer/thread API strings were also inspected read-only.
**Limits:** Microsoft documentation describes API behavior but not Pitfall's internal calls. The packed executable's import table cannot establish that the game lacks worker threads. The community mod is not an engine profiler, and no code was copied. Runtime stacks are still required for attribution.
**Evidence:** [runtime threading research](RUNTIME-THREADING-RESEARCH.md), [runtime modernization plan](RUNTIME-MODERN-SYSTEMS-PLAN-2026-11-14.md), and [runtime performance findings](RUNTIME-PERFORMANCE-RESEARCH.md).

## 2026-11-14 — PC entity-update dispatcher profiling lead

**Credit:** DaveUltra and contributors to the PTLE community reverse-engineering repository.
**Sources:** [PC function notes](https://github.com/DaveUltra/ptle/blob/master/Memory%20Research/PC/Functions.txt), entry `PTLE+0x227EB0`; [PC structure notes](https://github.com/DaveUltra/ptle/blob/master/Memory%20Research/PC/Structures.txt), entity-list and tick-entry fields.
**Accessed:** 2026-11-14.
**Use:** the notes describe a linked-list traversal that dispatches entity updates indirectly through a per-entity virtual function at `+0x2C`. They report that disabling the dispatcher stops movement while rendering and pause input continue. Other notes describe player update code that can spawn TNT and separate world-insertion functions. This gives runtime profiling a candidate location and suggests why its live update traversal may have shared-state dependencies.
**Limits:** community reverse-engineering notes only. The address lies in the supported executable's `.text` virtual range but is not backed by on-disk `.text` bytes. It has not been independently mapped to the initialized supported executable, sampled in a live trace, or proven to be the source of the FPS drop. No patch or multithreaded change was made.
**Evidence:** [runtime threading research](RUNTIME-THREADING-RESEARCH.md#current-runtime-audit--2026-11-14).
## 2026-11-14 — D3D9 translation and high-refresh compatibility research

**Credit:** DXVK maintainers and contributors for the open-source D3D9-to-Vulkan implementation and its configuration documentation.
**Sources:** [DXVK repository](https://github.com/doitsujin/dxvk) and [DXVK configuration reference](https://github.com/doitsujin/dxvk/blob/master/dxvk.conf).
**Accessed:** 2026-11-14.
**Use:** assessed DXVK as a possible isolated modernization path for the x86 D3D9 game. Its configuration documents refresh-rate overrides and warns that forcing high refresh can break physics or rendering in some titles.
**Limits:** no DXVK files were downloaded or installed, no game or proxy was changed, and no performance result is claimed. The current Gizmo helper owns the local d3d9.dll entry point, so a direct DXVK DLL replacement would bypass its game hooks. The path needs an isolated x86 compatibility and chain-loading design before any live comparison.
## 2026-11-14 — Windows CPU/GPU runtime capture helper

**Credit:** Microsoft Windows Performance Toolkit maintainers for WPR profiles and command-line behavior.
**Sources:** [WPR command-line options](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/wpr-command-line-options), [recording for basic system diagnosis](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/recording-for-basic-system-diagnosis), [CPU analysis](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis), and [Windows application performance guidance](https://learn.microsoft.com/en-us/windows/apps/performance/disk-memory) for the documented administrator requirement and `0xc5585011` error.
**Accessed:** 2026-11-14.
**Use:** prepared a bounded capture using the built-in GeneralProfile and GPU profiles, saving an ETL for later WPA analysis. The sidecar records the exact executable path/hash and main-module base; it also computes the runtime VA for the community entity-update RVA as a stack-inspection lead. A new `-CpuOnly` mode preserves per-thread CPU/wait sampling without WPR or elevation.
**Limits:** neither capture mode was run. CPU-only mode cannot provide sampled stacks or a GPU timeline; ETW mode still requires an elevated PowerShell session. No game session, WPR session, Windows policy, or settings were changed.

## 2026-11-14 — supported and disposable Pitfall executable address-space flag comparison

**Credit:** Microsoft for the PE/COFF format and Windows memory-limit documentation; the local game executable copies were inspected read-only.
**Sources:** [PE format](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format) and [Windows memory and address-space limits](https://learn.microsoft.com/en-us/windows/win32/memory/memory-limits-for-Windows-releases).
**Accessed:** 2026-11-14.
**Use:** compared the supported and disposable PC executables. They have the same size and PE timestamp and differ by one byte at file offset `0x13E`, which sets or clears `IMAGE_FILE_LARGE_ADDRESS_AWARE` in the COFF characteristics. Microsoft documents up to 4 GB of user virtual address space for a flagged 32-bit process on 64-bit Windows and 2 GB when the flag is cleared.
**Limits:** this is virtual address space, not physical RAM, and does not increase FPS or introduce multithreading. The comparison did not launch either copy or modify either file.
**Evidence:** [runtime threading research](RUNTIME-THREADING-RESEARCH.md#supported-versus-disposable-executable-flag-comparison--2026-11-14).

## 2026-11-14 — Windows D3D9On12 and DXVK runtime options

**Credit:** Microsoft DirectX maintainers for D3D9On12 and the D3D12 Translation Layer; DXVK maintainers and contributors for their D3D9-to-Vulkan implementation and Windows support guidance.
**Sources:** [Microsoft/D3D9On12](https://github.com/microsoft/D3D9On12), [Microsoft D3D9On12 API overview](https://devblogs.microsoft.com/directx/coming-to-directx-12-d3d9on12-and-d3d11on12-resource-interop-apis/), [DXVK Windows notes](https://github.com/doitsujin/dxvk/wiki/Windows), and [DXVK README](https://github.com/doitsujin/dxvk).
**Accessed:** 2026-11-14.
**Use:** compared two possible modern Windows graphics paths. D3D9On12 is an OS mapping layer requested through explicit creation entry points; Microsoft says it ships as an OS component and advises against shipping a separately built older override. The development machine's x86 and x64 system D3D9 DLLs both export `Direct3DCreate9On12` and `Direct3DCreate9On12Ex`. DXVK may work on Windows but its maintainers do not officially support that use and document compatibility, driver, overlay, fullscreen, latency, and DLL-loading caveats.
**Limits:** neither source predicts Pitfall's performance. The local export check does not establish compatibility across users' Windows builds. No DLL was downloaded, installed, or executed; no game, proxy, or settings were changed. Both remain isolated research candidates. The current Gizmo proxy owns the local D3D9 entry point, so any translation experiment must preserve or deliberately compare the runtime hooks.
**Evidence:** [runtime threading research](RUNTIME-THREADING-RESEARCH.md#windows-native-d3d9-to-d3d12-mapping-option--2026-11-14) and [runtime modernization plan](RUNTIME-MODERN-SYSTEMS-PLAN-2026-11-14.md#modern-compatibility-path).

## 2026-11-14 — opt-in D3D9On12 proxy experiment

**Credit:** Microsoft DirectX maintainers for the D3D9On12 creation API and translation-layer specification.
**Sources:** [Microsoft D3D9On12 repository](https://github.com/microsoft/D3D9On12), [Direct3D 9-on-12 device-creation specification](https://github.com/microsoft/DirectX-Specs/blob/master/d3d/TranslationLayerResourceInterop.md).
**Use:** implemented an x86 proxy option read from `gizmo86-runtime-experiments.ini`. The option requests the OS D3D9On12 mapping layer, verifies `IDirect3DDevice9On12` on successful creation, and retries native D3D9 if mapped device creation fails. No UI toggle or non-Microsoft mapping binary is included; native remains the default.
**Limits (at initial implementation):** no FPS, stability, compatibility, or threading improvement was claimed. The proxy was later compiled into isolated r1/r2 candidates, but has not been exercised in Pitfall. The candidate still requires matched native-versus-On12 runs and a preserved proxy log before acceptance.

## 2026-11-14 — D3D9 synchronization and synchronized presentation

**Credit:** Microsoft DirectX documentation maintainers.
**Sources:** [D3DPRESENT](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent), [D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate), and [Top Issues for Windows Titles — excessive synchronization](https://learn.microsoft.com/en-us/windows/win32/dxtecharts/top-issues-for-windows-titles).
**Use:** informed the r2 frame-pacing adjustment and the multithreading research note. The docs explain that synchronized Present is bounded by adapter refresh, while `D3DCREATE_MULTITHREADED` adds locking overhead for thread-safe API access.
**Limits:** this describes Direct3D behavior, not measured results for Pitfall. The r2 proxy compiled, but its pacing change and optional D3D9On12 backend have not been accepted in gameplay. No FPS or stability gain is claimed.

## 2026-11-14 — D3D9On12 is a graphics mapping layer, not game simulation threading

**Claim:** Microsoft's D3D9On12 maps validated D3D9 driver-interface commands to D3D12 and uses the D3D12TranslationLayer immediate context. Selecting it does not itself parallelize Pitfall's gameplay updates.
**Credit:** Microsoft DirectX maintainers.
**Source:** [Microsoft D3D9On12 repository and architecture](https://github.com/microsoft/D3D9On12), especially the README sections “How does it work?” and “Why open source?”.
**Accessed:** 2026-11-14.
**Verification:** reviewed the source description and compared its creation model with Gizmo's local `native/d3d9proxy/proxy.c` opt-in call to `Direct3DCreate9On12`.
**Limits:** the source establishes the translation architecture, not Pitfall's frame rate, system compatibility, or D3D9On12's internal scheduling behavior. No game run or performance capture was performed; the runtime candidate remains unaccepted.
**Evidence:** [runtime threading research](RUNTIME-THREADING-RESEARCH.md#d3d9on12-does-not-provide-a-gameplay-threading-switch--2026-11-14).

## 2026-11-16 — DaveUltra PC Ghidra database

**Credit:** DaveUltra for the PC Ghidra database supplied by the user.
**Source:** user-provided `PTLE Ghidra PC.gzf`, staged under ignored `artifacts/research/ghidra/daveultra-ptle-pc/`.
**Use:** candidate annotated static-analysis reference for targeted PC engine function, call-graph, state and structure research.
**Limits:** the packed database has not yet been imported or matched to the installed executable; no labels, addresses or structures have been adopted. The original file remains in the user Downloads folder.
**Evidence:** [DaveUltra PC Ghidra database report](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md).
