2026-10-18 U18 live retarget follow-up: the disposable log confirms StClaire attached to the 76-bone player pose, while the user still reported floppy fingers. Runtime hand/finger translations now remain at player scale, and active experimental model choices are reapplied when a replacement player actor has a valid resource. In-game confirmation remains pending; see [U17 player animation retargeting](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md).
2026-10-17 U16 cross-rig retarget profile: [RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md](RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md) now records cached source/target bone maps and segment-ratio translation retargeting in preview/FBX sampling. Live game pose-hook ABI remains unknown; no runtime retarget is claimed.

2026-10-16 U14 humanoid bone translation profiles: [RUNTIME-U14-HUMANOID-BONE-TRANSLATIONS.md](RUNTIME-U14-HUMANOID-BONE-TRANSLATIONS.md) documents the generated Harry-to-character local offset candidates, coverage across 32 rigs, missing/unsupported entries, and the remaining bind-pose/skin-palette gate.
2026-10-15 U13 humanoid rig translation: [RUNTIME-U13-HUMANOID-RIG-TRANSLATION.md](RUNTIME-U13-HUMANOID-RIG-TRANSLATION.md) records the Harry-to-humanoid bone crosswalk, user-excluded backpack/sling joints, per-segment rest-position offsets, exact rig matches, missing-spine and parent-chain differences, and the matrix/bind-data gap before true animation retargeting.
2026-10-15 U11 humanoid mesh retargeting: [RUNTIME-U11-HUMANOID-MESH-RETARGETING.md](RUNTIME-U11-HUMANOID-MESH-RETARGETING.md) documents the source-to-Harry joint-index remap, 24 candidate meshes, inferred Nicole rigs, the reversible disposable profile, hash guard, and remaining visual acceptance.
2026-10-15 U12 skeleton preview: [RUNTIME-U12-SKELETON-PREVIEW.md](RUNTIME-U12-SKELETON-PREVIEW.md) records the character-archive reference-pose position evidence, the orange overlay and rig chooser implementation, and the user's model deformation categories for later proportion remapping. Build/UI verification remains pending.
2026-10-14 U09 humanoid rig compatibility: [RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md) compares the full-quality Harry, Nicole, Native Athlete, and supplied humanoid candidates; exact named-bone matches, partial NPC rig overlap, Nicole clothing-state assets, and runtime resource-key limits are documented. Read-only research; no game files or memory changed.
2026-10-15 all six full-quality Nicole/Nichole clothing-state models are staged in Gizmo as experimental live player-resource choices with verified uppercase-name CRC-32 keys. The parachute-only `nicholewchutemodel` remains excluded. No game files or memory were modified; live appearance and persistence still need disposable-copy tests. See [RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md) and [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md).
# Research and discovered facts

2026-10-16 U15 skin binding and animation preview: [RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md](RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md) records skin palettes/weights, Nicole Player palette inference, full-corpus compressed-channel decoding, runtime-confirmed quaternion order, model-space pivot deformation, fixed-root/parent propagation, auxiliary-controlled runtime interpolation, and weighted animation blending. Gizmo previews a base clip with sparse Override/Additive overlays; nonuniform scales, cross-rig validation, and live visual acceptance of combinations remain open.

2026-10-15 first additional player-model choices: [RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md) records two exact-Harry-rig model resources, verified keys and bundle evidence, and the new experimental live choices in Gizmo. The built-in launch flags do not select them; gameplay testing and area-transition persistence remain pending. NPC retargeting remains the next wider compatibility step.

2026-10-14 taskbar exit follow-up: [GAME-RUNTIME.md §7](GAME-RUNTIME.md#7-pitfall-exit-can-leave-the-windows-taskbar-unresponsive) records the visible-but-unresponsive taskbar report, the current windowed-device log, and Gizmo's Force Quit/input-release and windowed-only launch safeguards. Runtime acceptance after both normal and forced exits is pending.

2026-10-14 U08 live memory capture and character resource trace:
[RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md) records the eleven identified cheat flags and their code paths to player resources; a same-process snapshot sequence proves the launch-time Nicole flag is reset before the title menu, then restored by manual code. Static decoding identifies the existing actor resource refresh routine and its three normal player-creation callers. Gizmo requests that routine through the fingerprinted in-process helper and verifies the new active resource key. In the latest user test, Nicole became visible only after movement input; resource verification and visible redraw are tracked as separate outcomes. Arbitrary resource replacement remains unproven.

2026-10-14 U08 Memory Watch: [MEMORY-WATCH.md](MEMORY-WATCH.md) describes the separate Start/Pause/Stop live scanner and persistent launch/manual snapshot comparison systems. A live game session produced one automatic baseline and eleven manual full-memory snapshots. No memory writes were performed.

2026-10-14 launch and live cheat controls: [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md) describes saved selections, exact-build launch application, automatic live application, and the in-process character-resource refresh. The visible model still appears after movement input in the latest user test; whether that is caused by the keyboard-poll refresh hook remains unverified.

2026-10-14 U07 PC cheat catalog and control-editing plan:
[RUNTIME-U07-CHEATS-CHARACTER-SWAP.md](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md) and
[U07-CHEAT-CATALOG.md](U07-CHEAT-CATALOG.md) record the eleven PC codes from the user's
configuration screenshot, verified against the read-only live keyboard registry, console
fallback translations, and the earlier narrow Cheat Engine candidate checks. The new U08
capture supersedes the earlier per-code outcome uncertainty; it does not supersede the
automated replay's inconclusive status. U04 control labels are established; app binding
writes remain subject to their existing runtime acceptance gate.
2026-10-12 Avasam repository review: [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md#follow-up-repository-review-2026-10-12) records the new source review of Avasam/Pitfall and Avasam/PitfallARCTool, plus new boundaries for ptle-tools. Parser leads remain unverified against our PC corpus; no code was run or adopted.

2026-10-12 current project/tools review: [PROJECT-REVIEW-2026-10-12.md](PROJECT-REVIEW-2026-10-12.md) maps newer OpenCode work to Ghidra/REA/community tools, identifies incorrect/truncated D3D9 diagnostic vtable replacement, records autosplitter equipment-state candidates and updates REA main's DLL support boundary. Inspection/documentation only; no code repair, tests, build, game writes or tool installation.

2026-10-09 Ghidra assessment: [GHIDRA-ASSESSMENT.md](GHIDRA-ASSESSMENT.md) confirms official x86-32 language/PE-loader and headless capabilities, distinguishes Ghidra from REA's adapter limits, and proposes a direct-analysis alternative within the same bounded pilot. Research/documentation only; no installation or binary analysis run.

2026-10-09 REA assessment: [REA-ASSESSMENT.md](REA-ASSESSMENT.md) reviews morluto/rea's CLI/MCP and Ghidra bridge, experimental Windows x86 boundary, release uncertainty and applicability to script/rig/level/runtime research. Documentation only; optional future REA-P0–P3 pilot, no installation, execution or app dependency. Existing OpenCode implementation and acceptance states are preserved.

2026-10-07 U05 note: [RUNTIME-U05-ENGINE.md](RUNTIME-U05-ENGINE.md).

2026-10-07 U04 complete: [RUNTIME-U04-BINDINGS.md](RUNTIME-U04-BINDINGS.md) holds the proven slot-to-action table. All forty slots are named - eighteen actions over twenty, with `k0_17` unbound and `k0_19` unassigned - read from the launcher's own Player Controls page and matched against the **live** registry, which is not the Revert-to-Defaults file (that one puts WASD in slots 0-3 and toggle item on 9 where the live install has the arrows and slot 18). Bindings stay read-only until a write is shown to be picked up by the game. Gamepad `0` stays unresolved on purpose: button 0 is the A button, so a zero is either a binding or the unassigned marker and no pad has been attached to tell them apart.

2026-10-12 R03 startup image and menu underline: [RUNTIME-STARTUP-IMAGE-TRACE.md](RUNTIME-STARTUP-IMAGE-TRACE.md) records the fullscreen submission at 0x69C74C and its source-aspect Fit hook in the disposable copy pending visual acceptance. [RUNTIME-STARTUP-UNDERLINE-TRACE.md](RUNTIME-STARTUP-UNDERLINE-TRACE.md) records the menu traces (five text owners, fifteen distinct mesh/material candidates), logger hardening, the Direct3D WRITEONLY constraint, bounded UP-draw diagnostics, and the corrected PID13220 texture capture. The latest capture contains 151 UP-draw records with no wide, thin underline candidate; its three 256x256 textures and sampled UV regions map to page/model surfaces, not the visible underline. The first texture-capture run lacked the menu-phase detector and produced no candidates; both logs are preserved. No underline fix has shipped. The same entry documents why a PC startup-skip control cannot yet be applied: the intro is scripted engine content and the named skip action has no validated dispatch.

2026-10-07 U02: [RUNTIME-REVERT-DEFAULTS.md](RUNTIME-REVERT-DEFAULTS.md) is the Revert-to-Defaults probe that establishes proven original defaults (resolution index 0, distance 50, launcher default bindings) and corrects the GAME-RUNTIME §18 claim about `options`. Restore defaults now stages the proven values plus Gizmo-owned Video Fit, and reports the graphics/options boundary.

2026-10-06 settings/export revision: [SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md) is the current implementation-ready plan for functional settings sections, unified Apply/defaults, global Launch, fullscreen/input/engine controls, later starting inventory and requested JPEG/FBX export. [SETTINGS-REORGANIZATION-RESEARCH.md](SETTINGS-REORGANIZATION-RESEARCH.md) records the current distance-verification defect and ownership/state gaps; [EXPORT-FORMAT-RESEARCH.md](EXPORT-FORMAT-RESEARCH.md) records actual PNG/DDS limits and primary FBX references. These additions are planning only; the defect is not fixed by this documentation.

2026-10-06 launcher implementation: basic Launch Pitfall and Fit/Crop/Stretch choices are published; [LAUNCHER-PLAN.md](LAUNCHER-PLAN.md) retains the broader profile/ownership/mode work. World/book/fonts/HUD/Video Fit have user acceptance at 1280x720; menu underline and startup image remain open. Read the current acceptance entries in [RUNTIME-ASPECT-FOV.md](RUNTIME-ASPECT-FOV.md) rather than older pending statements below.

2026-10-14: the supported-build health/canteen memory paths are now editable live on the Cheats page, with a game-thread LifeMeter refresh request. Widescreen HUD placement defaults to Modern for legacy configs and remains toggleable. Runtime acceptance of immediate bar refresh and the 16:9 positions is pending; see [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md), [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), and [RUNTIME-HUD-TRACE.md](RUNTIME-HUD-TRACE.md).
2026-10-15: a disposable 1280x720 run reproduced the HUD returning to 4:3 positions on refresh because the installed helper lacked the cached-list replay correction. The shipping i386 helper was rebuilt and published. The same launch selected Nicole but did not complete cheat application; a later run froze during the main-menu-to-gameplay transition after a launch-time live actor refresh entered `.processing`. The launch path now restores the previously successful post-init timing: wait for lifecycle `0x2C/0x2C` to stabilize on the title screen, then apply the flags without refreshing an actor during loading. The user accepted the HUD position; Nicole launch and FPS confirmation remain pending. See [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md), [RUNTIME-HUD-TRACE.md](RUNTIME-HUD-TRACE.md), and [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md).

2026-10-06: [RUNTIME-ASPECT-FOV.md](RUNTIME-ASPECT-FOV.md) records the camera callback, measured 16:9 projection and optional FOV multiplier. UI and video sizing remain separate open work. [RESEARCH-LINKS.md](RESEARCH-LINKS.md) consolidates used sources; [ADDITIONAL-RESEARCH-LINKS.md](ADDITIONAL-RESEARCH-LINKS.md) records further public tools and platform-specific limitations.

2026-10-05: [RUNTIME-R00C.md](RUNTIME-R00C.md) resolves PC projection consumer, identifies FOV/aspect/near/far defaults and records a read-only Wii DOL comparison at the user-supplied DATA partition. Live aspect/HUD acceptance remains open. [EXPORT-AS-PLAN.md](EXPORT-AS-PLAN.md) defines requested per-family format selection; planning only, converters are not newly implemented.

R00B (2026-10-05): [RUNTIME-R00B.md](RUNTIME-R00B.md) records preserved captures, matching module overlaps, a collector VirtualQuery/VirtualQueryEx defect and concrete ChangeFOV/shader leads. No game launch/runtime patch/active cheat controls claimed.

R00 initial map (2026-10-05): [RUNTIME-R00.md](RUNTIME-R00.md) records freshly measured EXE fingerprints/PE layout, established option masks, wrapper source gaps, withdrawn action ordinals and the unresolved unpacked-capture provenance. Next: bounded same-session world/UI diagnostic capture before projection or cheat hooks. No game launch or patch this session.

Runtime/admin planning addition (2026-10-05): track R in `tasks/plan.md` separates monitor resolution, projection/aspect, UI/input/text scaling, frame pacing, effects and cheat/debug controls. It starts with existing GAME-RUNTIME/native proxy evidence; no new executable analysis results or patch support are claimed by the plan.

V1 planning synthesis (2026-10-05): [../tasks/plan.md](../tasks/plan.md) reconciles current model previews, metadata-only loose audio, unresolved archive audio, binary scripts and native rig/animation work. It includes an Open Code handoff prompt and historical evidence pointers. No implementation/builds/tests were performed for this planning pass.

Latest model findings: [MODEL-SURFACES.md](MODEL-SURFACES.md) records the complete Q source audit, structured triangle-strip layout, shader/texture identity link, real-game parsing results and preview limitations. It supersedes the face/texture exclusions in the earlier handoff.

This repo's knowledge base. Anything learned about the game, its data, or its
formats is written down here — **as it is discovered**, never left in a session
or a chat. Future sessions read this file to find where a topic's knowledge
lives instead of re-deriving or re-researching it.

## The rule

- A new fact (behavior observed, field meaning settled, probe result, spec
  detail, a `why`) is recorded the moment it is learned, not at the end of a
  milestone.
- Findings live in the most specific doc for their topic:
  - a format spec or the game's data → `docs/formats/<format>.md`;
  - platform differences → `docs/formats/platforms.md`;
  - asset identity / name evidence → `docs/formats/assets.md`;
  - end-to-end behavior of the game (what the game reads at load, what it
    validates) → `docs/formats/index.md` style topics; add a section where
    it belongs;
  - release status and roadmap context → `docs/ROADMAP.md`;
  - design decisions for upcoming work → the `docs/superpowers/specs/` and
    `docs/superpowers/plans/` documents they belong to.
- Every claim carries provenance: where the bytes came from (file, platform,
  build), and how the claim was verified (parity numbers, probe runs, in-game
  checks). A fact without provenance is a guess.
- When a topic is closed (a question answered, a red herring dismissed), the
  original open question is answered in place and linked from here — the dead
  end is part of the record, because it keeps future sessions from walking it
  again.
- Anything verified that is currently only in this table of contents is a gap:
  create the doc it belongs to, or it will be re-derived.

## Collection inventory and importer leads

[COLLECTION-RESEARCH.md](COLLECTION-RESEARCH.md) records the 2026-09-30 read-only inventory of 103,874 collection files, Q geometry/material importer limitations, extraction/audio tools, binary files with misleading text suffixes, Blender/FBX references and unresolved validation gates. Complete generated inventory: `artifacts/research/collection-inventory.json`.

[COLLECTION-LAYOUT.md](COLLECTION-LAYOUT.md) (2026-10-05) extends that pass with three new measurements, the examination of four previously-unread leads, and a folder layout that was then **approved and executed**. The collection is **103,879 files** and the delta since the 2026-09-30 inventory is exactly the five `_PROGRAMS` Gizmod files already assessed in EXTERNAL-REFERENCES §4; **`PC\` and `_PITFALL\PC\` are byte-identical, as are both `Extracted` trees** (exhaustive path+size comparison, 400- and 200-file SHA-256 samples, ~2.5 GiB / 24,428 files duplicated — kept, never deleted); and **the `.blend` files carry a live link graph** — all 11 scanned as raw bytes, 69 of `AllPitfallAssets.blend`'s 133 `//` references are dead because every rip folder (`RIPPC`, `PITFALLIMPORT`, `RIP/_NinjaRipper`) is absent from the collection entirely, while the working links pin seven items into a fixed relative arrangement that any reorganisation must preserve. The four leads: **`PITFALL.zip` is not game data** (1,891 entries — the archived authored-3D set plus the collection's only `.psd`/`.indd` sources); **`PC_TEX\` is 15 semantic categories over 1,454 PNGs**, the only human-meaningful asset taxonomy that exists, since `levels.arc` names are 2–4 char codes; **`Pitfall Data\list.txt` is 32,670 developer-authored names** (twice the retail set, with `_00000001` alternates retail does not ship); and **`Extracted\q698zc\` is decoded audio with real names, not CRCs** — the collection's only named decoded-audio reference corpus, carrying two unexplained count gaps against `audiostr.arc` (67 vs 68) and `samples.arc` (2,100 vs 2,084). **Execution evidence:** 9 top-level groups, 78 move operations, 0 failures, **103,879 files and 29,588,248,623 bytes unchanged before and after**, extension census identical, the 18,396-file duplicate pair re-hashed **500 of 500 identical at its new path**, and the Blender link graph re-verified intact. The manifest's collision check also surfaced **two further duplicate pairs** — `DXT1TexuresArc.rar` and `ObjectScriptV0.txt`, each present twice and byte-identical — while re-confirming that the two `Randomizer.asi` builds are byte-different at identical size. Nothing was deleted; every duplicate is kept and separated by origin.

The roadmap now prioritizes complete reading/preview/export in V1. Modding stays deferred beyond that release. **Modern game settings are no longer deferred** — a Game Settings milestone was started 2026-10-02, and the runtime probing behind it is recorded in [GAME-RUNTIME.md](GAME-RUNTIME.md) (the packed EXE, and the app-local DLL interception that makes windowed mode and resolution overrides reachable).

## Current release evidence

- [Stage 1 report](STAGE1-REPORT.md): 2026-09-30 audit, Windows browser/export fixes and verification evidence.
- [Active roadmap](ROADMAP.md): Windows stage order and mandatory stop points. Earlier planning is preserved as [historical reference](ROADMAP-REFERENCE.md).
- `.geb` is not classified as a model stream by this release: the previous README label conflicted with audio research. Consult format evidence before implementing a decoder.

## Index of knowledge — where each topic lives

| Topic | Where it is recorded | State |
| --- | --- | --- |
| Archive container layout, header, entry table, read + write | `docs/formats/arc.md` | read side settled, writer done |
| **`storedTimestamp` is a Windows FILETIME, and it dates the 2003-12-18 build** — all 16,322 entries fall in one 2 h 15 min window, 17:08:03 → 19:23:06 UTC, with per-container windows that chain (textures ends 18:54:01.5468752, sounds begins 18:54:01.6718756), a **1/128 s quantum** (16,004 of 16,322 are exact multiples of 78,125 ticks, the 318 exceptions being the first writes at full 100 ns precision), and **only 16,191 distinct values in a non-ascending order**, so the field is neither a key nor an ordering. Supersedes the old "no established meaning" note, which had the shape right and stopped there. | `docs/formats/arc.md` (§ `storedTimestamp` is a FILETIME, and it dates the 2003-12-18 build) | **resolved** 2026-10-05 over all 16,322 entries; a writer still carries the field verbatim |
| **Payload preambles are category-specific** — `animatio`/`characte`/`particle`/`shaders`/`fonts` payloads begin with a copy of their own ARC entry name; `textures` begins `TXFL` + name, so **TXFL's name field duplicates the ARC entry name** at the payload head; `models` has 8 bytes then the name **recapitalised** (`a03-…` in the table, `A03-…` in the payload); `sounds` has 8 bytes then the name; `audiostr`/`samples`/`scripts`/`levels`/`quickdat`/`datasets`/`binaries` have neither. | `docs/formats/arc.md` (§ Payload preambles are category-specific) | measured 2026-10-05, 250 entries sampled per container |
| **`binaries.arc` is three console memory-card icons and nothing else** — `memory card icon_ps2.ICN` (43,624 B) plus `xbox_memcard_icon_small.xbx` (4,096 B) and `xbox_memcard_icon.xbx` (10,240 B), the Xbox pair carrying the magic `XPR0`. A PC install ships PS2 and Xbox save icons, which is further evidence for the cross-platform archive set. | `docs/formats/arc.md` (§ Payload preambles), `docs/formats/platforms.md` | measured 2026-10-05 |
| **The collection's two QuickBMS scripts corroborate this repository's record layout and index geometry, and one of them misdescribes the header** — `maxis_ind.bms` confirms the `2 × categoryCount` divisor, the name/section pair table, **8-character archive-name truncation**, the **two-separate-blocks** entry layout (not interleaved), and `storedCrc`-in-hex as an output filename; `sims2_arc.bms` confirms the record layout field for field against `fonts.arc` (measured record sizes land exactly on this repo's `21 + name.Length`) but assumes a **12-byte header where this engine has 4**, so run against a Pitfall archive it would take its Sims-2 branch and misname every entry. `BINR`/`RNIB` is absent from all 2,164 files under `Game\data`. Neither has ever been run against this engine. | `docs/formats/bms-scripts.md` | measured 2026-10-05; the strongest external corroboration the collection holds, and a scoped contradiction |
| **1,096 of 16,322 ARC entry names contain a genuine embedded space** (`a17-animplat-blimp balloon idle`, `91_HARRY_291 alt NORM`, `scene 66 mx`, `0_jm_rain splasha`) across 12 of 15 containers — asset names are not single tokens, so no search or normalisation path may assume they are. Separately, **1 entry of 1,797 in `models.arc` has a trailing space**, and **zero** loose `PC\` filenames in any category do. | `docs/formats/bms-scripts.md` (§ Two claims of mine that this measurement refuted) | measured 2026-10-05; refutes a padding hypothesis that two probe bugs had manufactured |
| Archive name truncation to 8 chars, categories | `docs/formats/arc.md`, `docs/formats/index.md` (§ Category to archive mapping) | settled |
| Export name collision fold: what it renames, what it preserves verbatim, the manifest `relativePath` rule, and the leading-space limit | `docs/formats/arc.md` (§ Entry names and the filesystem) | settled, live-verified 2026-09-29 |
| Export manifest read-side contract: why a read is a trust boundary, the refused shapes, and the one known gap | `docs/formats/arc.md` (§ Reading an export manifest is a trust boundary) | settled, gated 2026-09-29 |
| `index.ind` manifest: layout, red herring, positional parity | `docs/formats/index.md` | read side settled and verified |
| Does the game read `index.ind` at load? Same-size edit rules | `docs/formats/index.md` (probe section + open questions 1–2) | answered by disposable-copy probe |
| `storedCrc`: global asset identity, not a checksum; name evidence | `docs/formats/index.md` (§ What the CRC field is), `docs/formats/assets.md` | settled |
| TXFL: header, DXT1/DXT3/BytePalette payloads, mipmap flag | `docs/formats/txfl.md`, `docs/superpowers/specs/2026-09-28-txfl-codec-design.md` | codec done |
| Whole-game `gizmo86 export`: 20 archives / 16 readable / 4 skipped, 16,322 entries, the decoded-output format matrix, and the 811-`.dds` check | `docs/formats/txfl.md` (§ Decoded outputs, § How these claims were verified), `docs/formats/dds.md` | read side closed; the external-viewer `.dds` check is outstanding |
| Encoded outputs: which library writes each of the three formats the tool exports, why Six Labors was removed, what verifies PNG, and the PNG compression-level trade | `docs/formats/txfl.md` (§ Encoders) | settled, live-verified 2026-09-29 |
| The game's own BMPs: `brush.arc` 64x64 and `Splash.arc` 512x512, both 24-bit `BI_RGB`, the declared `biSizeImage` and pixels-per-metre of each, the 40-byte `BITMAPINFOHEADER`'s own eleven field offsets (which run to 54, not to the 34 this repository's rule reads), and the `biBitCount` 0 / `BI_JPEG` or `BI_PNG` rule | `docs/formats/arc.md` (§ The game's own BMPs) | bytes re-verified 2026-09-30; the repo's own BCL codec round-trips both files byte-exactly, but neither is replaceable yet. `Gizmo86.Core` carries **no imaging package** — see § Known gaps |
| The four non-archives in `Game\data` are exported verbatim under one `Images` category: whole-game raw is 16,326 artifacts, their SHA-256 and CRC-32, and why `storedCrc` on those rows is the file's own CRC-32 and not an archive's | `docs/formats/arc.md` (§ The four non-archives are exported) | settled, live-verified 2026-09-30 |
| **Preservation is a checked fact:** `gizmo86 verify` re-reads the install and an export independently and compares SHA-256 on all 16,326 files, and the four states it reports apart — mismatched, missing, extra, roundtrip — and why it is its own verb rather than a flag on `export` | `docs/formats/arc.md` (§ `verify`: preservation as a checked fact) | settled, live-verified 2026-09-30: 16,326 of 16,326, exit 0 |
| The two 8-bit greyscale files: a Targa 2.0 container whose image is greyscale, `18 + 16,384 + 26 = 16,428` closing on the length, `image_type` 3 and `pixel_depth` 8 agreeing, and why the 26 trailing bytes are a footer rather than padding | `docs/formats/arc.md` (§ The game's own greyscale images, § This repository's own greyscale codec) | settled, live-verified 2026-09-30 |
| **The two game bitmaps are stored TOP-DOWN despite a positive `biHeight`,** which the BMP format says means bottom-up. Settled by looking: the installed `Splash.arc` previewed through this repository's own pipeline renders the PITFALL logo, the ACTIVISION and ASPYR marks and every line of body text inverted, and a game's own title screen is not shipped that way. `brush.arc` cannot carry the evidence — one distinct channel triple across all 4,096 pixels. Both halves of the BMP codec had reversed the rows, so two reversals made the round trip byte-exact while every preview was upside down; that is the trap, and it is the same one still open for the greyscale files | `docs/formats/arc.md` (§ The rows are stored TOP-DOWN) | settled 2026-09-30 by running the app; `gizmo86 verify` still 16,326 of 16,326, 4 codec round trips |
| **Open: which way up the game draws the rows of `damp.arc` and `fade.arc`.** A decoder and a writer agreeing on the wrong order round-trip exactly, so neither `verify` nor the byte-exact codec test can settle it; the descriptor's origin bit is the only evidence and it is one declaration, not a measurement. The identical question for the two bitmaps is now **answered** — see the row above, which is also the method this one still needs | `docs/formats/arc.md` (§ Open questions for the writer, question 6) | **unresolved** — needs a screenshot of a known asymmetric frame on a disposable copy |
| The read-only catalog browser (`Game Data` tab): what it covers (16 parsable archives — 15 of them with entries — 16,322 entries, four standalone images, nothing in `Geb\`/`Dee\`/`smo\`), what its one preview provider claims (1,703 of 16,322) and does not, the 128px thumbnail bound, the 2,048-entry cache and what a full one costs in bytes, and the decode timings behind all of it | `docs/superpowers/specs/2026-09-29-catalog-browser-texture-previews-design.md` (§ Slice 1 — built), `README.md` (§ The Game Data tab), `docs/ROADMAP.md` (§ 3f) | built and measured 2026-09-30 against the installed PC game; **run at run time the same day** — the run found and fixed a grey-band scroll bug, the inverted bitmaps, and added the command-line path argument that made the run scriptable |
| Byte order per platform (PC/PS2 little-endian, GC/Wii big-endian) | `docs/formats/platforms.md` | settled |
| Asset categories list, entry counts, per-format notes | `docs/formats/assets.md` | settled |
| Structured Text views for scripts, shaders, particles, character rigs, animation clips, sound cues and stream references; corpus counts and remaining opaque binary families | `docs/formats/text-views.md`, `docs/formats/particles.md`, `docs/formats/character-rigs.md`, `docs/formats/animations.md`, `docs/formats/scripts.md` | implemented and corpus-checked 2026-10-17; particle semantics unresolved |
| Movies discrepancy (index lists 4, `movies.arc` is 0 bytes) | `docs/formats/index.md` (§ The Movies discrepancy is real) | settled |
| V1 read-side / V2 mod roadmap and tickets | `docs/ROADMAP.md` | current |
| Probe harness and evidence (boot behaviour, launch screenshots) | `C:\Users\Nick\AppData\Local\Temp\opencode\probe\` (uncommitted), summarized in `docs/formats/index.md` | empirical |
| **The installed game is *Pitfall: The Lost Expedition*, not *Pitfall* (1986/1998)** — settled by `README.md:3-5`, `docs/formats/txfl.md:3-4`, the asset names (`quickclaw_body`, `harry_run_01`, `native_athlete_torso`) and the install path. This is why every community source for PTLE is a candidate source for *our* bytes. | `README.md`, `docs/formats/txfl.md` | settled 2026-10-02 |
| **Level display names live in `quickdat.arc` → `Levels`, as UTF-16LE** — 75 strings in 31,324 bytes; the tracker's 37 curated map names are a reworded subset (27 verbatim), and the game's list carries levels no tracker lists. Also in `quickdat\ui`, `bootstrap` (UTF-16) and `global` (ASCII). **`levels.arc`'s own entry names are 2–4 char codes** (`a01`, `s19`, `gym`) plus 27 `0-<developer>` names — **0 of 37 display names appear in `levels.arc`**. | `docs/EXTERNAL-REFERENCES.md` (§1) | measured 2026-10-02; 75-vs-90 gap open |
| `PC\quickdat\files.list` is a 72-name semantic index of game subsystems (`havokbridgedata`, `mapdata`, `eventqdata`, ~33 `B*` creature prefabs) — free labelling vocabulary for Stage 5 | `docs/EXTERNAL-REFERENCES.md` (§1) | extracted, not yet used |
| Helco's `TexConvert` decodes **13** texture formats, not our 4: `NintendoC4/C8/CMPR/CMPRAlpha`, `SonyPalette4/8/RGBA32`, `TwoPalette4/8`. `TextureHeader.cs` matches our TXFL spec field for field, and describes the 3 bytes we call "reserved" as a field its author *could not place*. | `docs/formats/txfl.md`, `docs/EXTERNAL-REFERENCES.md` (§3) | reference read; not tested |
| Helco ships `pit-model.bt` and `pit-character.bt` — 010 Editor templates for the model and skeleton formats, aimed squarely at Stage 4/5. Every field is annotated as a guess, and it is **one author, so it is not independent confirmation** of the `q/` importers. | `docs/EXTERNAL-REFERENCES.md` (§3) | hypothesis only; unvalidated |
| **A Gizmod plugin ABI exists for this PC build**: `.asi` plugins exporting `gizmodInstance` + `pluginInstance`. `Randomizer.asi` is headless file-I/O + shuffle, `CheatLab.asi` an in-game Win32 overlay, `WindowedMode.asi` a windowed-mode patch. Two different 108,544-byte Randomizer builds exist. **No loader was found in the install or the collection, and there is no source or licence.** | `docs/EXTERNAL-REFERENCES.md` (§4) | ABI symbols measured 2026-10-02; loader existence open |
| **`Game\KBhook.dll` (2,560 B) exports `MyKeyboardProc`/`SetCurrentHook` and imports `CallNextHookEx`+`GetAsyncKeyState` but *not* `SetWindowsHookEx`** — so the EXE installs the hook and the DLL is the callback. The port already calls into a separate DLL. Relevant to the deferred modern-settings milestone. | `docs/EXTERNAL-REFERENCES.md` (§4) | measured 2026-10-02 |
| **The install ships its own Bink decoder** (`Game\binkw32.dll`, 377,856 B, full BinkSDK exports incl. `BinkOpen`/`BinkDoFrame`/`BinkCopyToBuffer`), and a different 73,216-byte build sits in `_PROGRAMS\Gizmod`. A possible Stage 3 movie path — **not** a plan, and licence review gates any bundling. | `docs/formats/external-media.md`, `docs/EXTERNAL-REFERENCES.md` (§5) | observed, never called |
| **The game EXE is packed, so it can be neither rebuilt nor usefully patched**: `.text` entropy 7.943 of 8.0, two sections (`.text` + `.rsrc`), and an import table holding `kernel32.dll` and nothing else. Rebuild is impossible — no source exists; patching means dumping the unpacked engine, editing that, and re-injecting, version-specific per build. | `docs/GAME-RUNTIME.md` (§1) | measured 2026-10-02 |
| **An app-local `d3d9.dll` beside the EXE *is* loaded by this game** — baseline resolves `d3d9.dll` from `SYSTEM32`; with a 3,072-byte export-less stub beside the EXE the loaded path becomes the game folder and the game fails with `#32770` "Entry Point Not Found". Dynamic resolution does *not* defeat the application-directory search order. The load-bearing enabler for windowed mode, a resolution override, and a `binkw32` intro skip — and reverting is deleting one file. | `docs/GAME-RUNTIME.md` (§3) | decisive probe 2026-10-02 |
| **`D3D9On12` translates the API but cannot add resolutions** — it is a D3D9→D3D12 mapping layer, so the engine's five modes are untouched; only a hook that rewrites the backbuffer (dxwrapper) adds resolutions. Microsoft documents app-local use as meaning windowed mode, and notes the open-source build has no exclusive fullscreen. | `docs/GAME-RUNTIME.md` (§3) | source-verified 2026-10-02 |
| **Two wrong conclusions were reached in one session by reasoning instead of measuring**, both recorded so they are not repeated: "only `kernel32.dll` is imported, so a `d3d9.dll` proxy cannot work" and "`Kbhook.dll` is loaded by name, so no ASI loader can work". Both refuted above / in EXTERNAL-REFERENCES §4. | `docs/GAME-RUNTIME.md` (§3 Correction worth keeping) | 2026-10-02 |
| **There is no intro flag to set** — the game's registry key holds only `Install\path` and `Settings\{version, pad0, resolution, options, distance, k0_0…k0_19, gp0_0…gp0_19}`, with no other Aspyr keys under `HKCU\Software`. | `docs/GAME-RUNTIME.md` (§4) | full key dump 2026-10-02 |
| **Synthetic key injection does not reach this game** — 13 `ESC` presses at the title screen reading "Press [Esc] to Begin" did nothing at all, and `ESC` every 2s during the video did not skip it. Closes the cheap "just send a key" answer; the port reads input via DirectInput and its own `Kbhook.dll`. Note this only proves *this injection method* fails — the control case shows the key was not delivered at all, so "Esc does not skip the intro" is **not** established. | `docs/GAME-RUNTIME.md` (§4) | measured 2026-10-02 |
| **Correction 2026-10-13 — supersedes the old “no video files” conclusion:** the PC install contains six `.smo` Bink 1 movies (`BIKi`) plus 68 `.dee` Bink streams. A disposable cold-launch-to-CREDITS run logged successful opens of `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, then later `003.smo` and `004.smo`. The earlier extension/`BIKF`/`BIWF` scan missed `.smo`/`BIKi`. The exact role of each clip and a safe startup-only skip remain unverified; the scripted `play intro` trigger and 3D story content are separate leads. | `docs/GAME-RUNTIME.md` (§§4–5), `docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md`, `docs/RUNTIME-BINK-TRACE.md`, `docs/formats/external-media.md` | runtime traced 2026-10-13; earlier conclusion withdrawn |
| **Startup timeline and window identity** — legal screen ~0–8s, scripted engine-rendered intro ~10-90s, title "Press [Esc] to Begin" ~90–120s+; window class `PITFALL CLASS`, client 1600x1200 at (0,0). | `docs/GAME-RUNTIME.md` (§4) | screen-grabbed 2026-10-02 |
| **Three measurement traps on this engine, each of which produced a wrong intermediate conclusion** — 64-bit `Process.Modules` reports 7 of the real 77 modules; `PrintWindow` returns an all-white bitmap so the window rect must be screen-grabbed; `Add-Type` embedded C# needs `using System.Runtime.InteropServices`, rejects a method named `Main`, and treats an unused local as an error. | `docs/GAME-RUNTIME.md` (§ Method) | 2026-10-02 |
| **The installed game was provably untouched by all probing** — disposable 1,176 MB copy; registry export SHA-256 identical before and after (`D04038308AF91052…`); full recursive SHA-256 over all 2,164 files, 0 differing, 0 extra, 0 missing. | `docs/GAME-RUNTIME.md` (§ Safety) | verified 2026-10-02 |
| **Display extensions are not filenames.** The browser lists `quickclaw_body.txfl`; the stored name is untouched and nothing writes the suffix to a file. Appended only when the *format* has a real extension and the *name* has none, so `brush.arc` stays `brush.arc` and the one dot-named texture, `a_aj_trench_edge.no_alpha`, keeps its bare name. Live census over all 16,322 entries: the set handed out is exactly `{".txfl"}`, 1,702 of 1,703 textures. | `docs/formats/assets.md` (§ Display extensions are not filenames), `docs/formats/txfl.md` (§ Entry names and the filesystem) | census pinned 2026-10-02 by `LiveAssetExtensionCensusTests` |
| Four external sources (two Archipelago packs, `Avasam/ptle-tools`, `_PROGRAMS\Gizmod`) reviewed with provenance and explicitly marked research-only; what each gives, what it does not, and the six open questions they create | `docs/EXTERNAL-REFERENCES.md` | recorded 2026-10-02 |
| **`distance` is the engine's `dist`** — recovered from the unpacked image, the setting names around `config.cfg` are `fog`, **`dist`**, `res`, `quality`, `shadows`, `fsaa`, `rt`. `dist` sits directly beside `fog`, so it is a distance setting of the same family, consistent with view distance. The user's guess was right; it is still not measured, since nothing outside the 3D renderer has changed with it. No `config.cfg` exists on disk — the PC release uses the registry, and the file is the engine's vocabulary rather than its PC storage. | `docs/GAME-RUNTIME.md` (§13, §10) | measured 2026-10-02 |
| **The engine looks for a second disc** — `A:\|PTLE CD2` and `CD #2 not found` sit beside the settings key, the window class and the keyboard-hook exports. This is the first explanation for the absent cutscenes that does not rely on the index manifest: disc 2 is where the four cutscenes live, and this install is disc 1. | `docs/GAME-RUNTIME.md` (§5, §13) | measured 2026-10-02 |
| **The engine carries a live tweak facility** — `d:\tweak.txt` naming `_slingCameraPitch`, `_slingCameraRadius`, `_slingCameraTilt`, `_maxSneakSpeed`, `_maxGroundSpeed`. An absolute `d:\` path means a developer's machine, so it was never a supported user feature here, but it shows the engine's variables are externally reachable by name. | `docs/GAME-RUNTIME.md` (§13) | measured 2026-10-02 |
| **The settings key, window class and keyboard-hook exports share one string block** — `KeyboardProc`, `SetCurrentHook`, `PITFALL CLASS`, `Shell_Traywnd`, `Software\Aspyr Media\PITFALL The Lost Expedition\Settings` and the window title all sit together. Confirms the engine reads and writes that registry key itself. | `docs/GAME-RUNTIME.md` (§13) | measured 2026-10-02 |
| **The engine's action names are real, but §12's table layout claim is withdrawn.** The engine has 759 all-caps string pointers in its private regions and the action names are among them — `NAVIGATE_*`, `SELECT`, `START_GAME`, `STRIKE`, `CROUCH`, `SNEAK`, `SUBMERGE`, `LOOK_AROUND`, `DEBUG_MENU`, `DEBUG_PHYSICS`, `DEBUG_SCREEN_SHOT`, `SKIP_CINEMATIC`, `TOGGLE_QUICK_ITEM0-3`, `ENABLE_CHEAT`, `DISPLAY_LEGEND`, `SKIP_THIS_INTRO_SCREEN`, **`SKIP_ALL_INTRO_SCREENS`**. What does *not* hold: any claim of ordinal IDs, index ranges, or a 60-entry contiguous array. `NULL_CMD` sits at `0x8489D4` and `END_OF_LIST` at `0x8489F0` — 28 bytes apart, one record. They are adjacent strings in a pool pointed at from elsewhere, so the `k0_*` ordinal mapping is open again and is better resolved from the launcher's dialog resources instead. | `docs/GAME-RUNTIME.md` (§12, §14) | measured 2026-10-02 |
| **The write path is `Start.exe`, and the engine only reads** — the unpacked engine imports exactly four registry functions: `RegCloseKey`, `RegQueryValueExA`, `RegOpenKeyExA`, `RegOpenKeyA`. There is no `RegSetValueExA`, `RegCreateKeyExA` or `RegDeleteValueA` anywhere in the module or its six private regions. The game's own `Start.exe` (487 KB, 32-bit GUI, **unpacked**, 81.7% non-zero, no packer signature) imports the full write set and targets a sibling `...\Install` key. So the engine has no write path to find, and `AspyrGameSettingsWriter` in `Gizmo86.Core` is correctly the writer. | `docs/GAME-RUNTIME.md` (§14, §15) | measured 2026-10-02 |
| **The game ships its own complete settings vocabulary** — `Start.exe` is the Configuration Utility and holds every label as UTF-16: `Screen resolution` with exactly five options `Low (640 x 480)` … `Extreme (1600 x 1200)`, which independently confirms the five in `AspyrGraphicsSettings`; `Miscellaneous options` with `Detailed Shadows`, `Enable hi-res water`, `full screen anti-aliasing`, **plus `High quality models`, `Enable distance clipping` and `Enable fog`**. There are six checkboxes, not the three we exposed, and `options=50` is `0b110010` so all three unknown options are off in the live install. Their bits are still unproven but the names are now known. | `docs/GAME-RUNTIME.md` (§15) | measured 2026-10-02 |
| **All seven graphics checkboxes are identified, and there were seven rather than six** — driving the launcher's real dialog with `BM_GETCHECK`/`BM_SETCHECK` on enumerated child windows found `Particles` (id 1007) on a second, non-default tab, at x=578 in a 561-wide dialog. A resource-only scan cannot tell that from a visible control, which is why the September reading found six. The bits, each toggled and diffed against the restored key: `Enable fog` = bit 0, `Detailed Shadows` = 1, `Particles` = 2, `High quality models` = 3, `Enable hi-res water` = 4, `full screen anti-aliasing` = 5, `Enable distance clipping` = 8. `UndecodedBits(50)` is now 0 and the settings page offers all seven as real toggles. `Enable distance clipping`'s own dialog neighbours — a `msctls_trackbar32` labelled `Near` and `Far` — are what make bit 8 that option rather than a fog flag. | `docs/GAME-RUNTIME.md` (§16) | measured 2026-10-02 |
| **The launcher's control ids are mapped** — `Player Controls` pairs each label with its edit control: `Up:` 1019→1015, `Jump:` 1094→1110, `Strike:` 1115→1112, `KB10:` 1098→1099, `GP12:` 1138→1137, and the rest of the twenty. The **binding-slot mapping is still open**: these are control ids, and what is missing is which registry name each id writes, which needs the launcher's `WM_COMMAND` handler traced. | `docs/GAME-RUNTIME.md` (§17) | measured 2026-10-02 |
| **`k0_0..k0_19` and `gp0_0..gp0_19` are the twenty control-binding slots** — the launcher's `Player Controls` page carries `KB10:`, `KB12:`, `GP12:`, `Run:`, `Jump:`, `Strike:`, `Crouch:`, `Sneak:`, `Look:`, `Pause:`, `Item Up:`/`Down`/`Left`/`Right`, `Toggle Item:`, `Gamepad Axis`, `Select a gamepad device:` and *"Click one of the edit fields and press any key on your keyboard to assign it to this action."* The labels line up with the engine's own action names (`Strike`/`Crouch`/`Sneak`/`Look` against `STRIKE`/`CROUCH`/`SNEAK`/`LOOK_AROUND`), and `pad%i` is the gamepad label format. The launcher owns the label-to-slot mapping and is the only writer, so reading the bindings "as the launcher has them" is well defined. | `docs/GAME-RUNTIME.md` (§15) | measured 2026-10-02 |
| **`distance` is the launcher's Near/Far slider - decoded** - the trackbar `Slider1` (id 1086) between the statics `Near` (1087) and `Far` (1088) has range **1..100** and reads **50**, which is the shipped `distance` value. Driving it writes that value one-to-one (1, 25, 75, 100 all landed exactly). So `distance` is the **far clip distance on a 1-100 scale**, not a graphics option, and it has its own slider gated behind bit 8 `Enable distance clipping`. This closes the question left open since §10, and the finding that nothing outside the 3D scene changed with it is consistent with a renderer clip distance. Note `TBM_SETPOS` takes the position in `lParam` and the redraw flag in `wParam`; passed the other way round it pins the control to the minimum and looks like an unresponsive slider. Separately, toggling bit 8 does **not** make the slider visible — `IsWindowVisible` is false either way — so that behaviour is not available to a settings page. | `docs/GAME-RUNTIME.md` (§18, §10) | measured 2026-10-02 |
| **Bits 6 and 7 are not written by the game** — setting all seven checkboxes at once and saving gives `options = 319` (`0b1001111111`): bits 0-5 and 8, and nothing else. `Revert to Defaults` returns `50`, the same bits 1, 4, 5 the shipped install holds. Since the dialog has exactly seven checkboxes and none maps to 6 or 7, **no control in the game's own Configuration Utility reads or writes bits 6 or 7**. That is not the same as "they mean nothing" — it means the only writer on this install never sets them, so any bits 6/7 arriving from elsewhere would be preserved by `AspyrGameSettingsWriter`, which masks only the seven identified bits. The engine cannot be the source either: it imports no registry write API at all (§14). | `docs/GAME-RUNTIME.md` (§18, §14, §16) | measured 2026-10-02 |
| **`distance` is not a checkbox** — it is a separate registry value, and the launcher's related label is `Enable distance clipping`. Since `distance=50` sits in the 0–100 range it is a magnitude rather than a flag, so its exact meaning stays open; the label is the clue, not the answer. | `docs/GAME-RUNTIME.md` (§10, §15) | measured 2026-10-02 |
| **The engine's strings and its code are in different places** — strings in the module image, the code that uses them in six executable private regions (largest 11,649,024 bytes). Four wrong search methods produced a false "not found" first: disassembly RVA (code uses absolute addresses), module dump alone, and searching without the image base; the method was only trusted after it was validated against a log string known to be referenced, which *also* returned zero. Dumping module + regions from one session makes every string resolve to exactly one pointer. | `docs/GAME-RUNTIME.md` (§12) | measured 2026-10-02; tooling in `scripts/research/` |
| **The engine can be dumped from a running process and is readable** — `.text` has `VSize` 0x55A000 against `rawSize` 0x1B6400, a 3x gap that is the packer's signature; `ReadProcessMemory` returns 5,672,960 bytes, 80.2% non-zero, with **27 `PITFALL` strings where the file has none**. Five executable regions also sit outside the image. This supersedes the earlier "the executable has no readable strings", which was true of the file and false of the process, and it opens the engine for disassembly and for **in-memory patching that touches no game file**. | `docs/GAME-RUNTIME.md` (§11), `scripts/research/dump_engine.cs` | measured 2026-10-02 |
| **`play intro` has zero hits in the engine binary** — it lives in `scripts.arc`, i.e. the intro is level data the engine consumes, not a literal in the code. So skip-intro must change the data that schedules it or find the function that consumes it; neither is located yet. | `docs/GAME-RUNTIME.md` (§11) | measured 2026-10-02 |
| **`distance` has no established meaning** — probed at 0, 50, 100 and 200 by write-run-restore-and-hash-verify; the game accepts the whole range and nothing visible changed. A first run at `0` appeared to kill the game, which would have read as "0 is rejected" until a re-run **survived**: the death was not reproducible and is not attributable to `distance`. The name suggests view distance, which is a guess and not a measurement. | `docs/GAME-RUNTIME.md` (§10) | probed 2026-10-02; **negative result, recorded so it is not re-derived as fact** |
| **Reaching the main menu is blocked on input injection** — the game waits at "Press [Esc] to Begin". `SendKeys` was shown not to work (13 presses, no change). `PostMessage` is **not established**: the probe's embedded C# failed to compile and `ErrorActionPreference` swallowed it, so no result exists. Skip-intro and the outstanding UI/text check are both behind this. | `docs/GAME-RUNTIME.md` (§10) | 2026-10-02; the `PostMessage` test must be retried and must fail loudly |
| **The game's 32-bit limit is one header flag, not engine patching** — `Machine = 0x014C` (nothing converts a 2004 x86 binary), but `IMAGE_FILE_LARGEADDRESSAWARE` is unset and lives in the COFF header at **file offset 318**, while the header ends at 624 and the first section's raw data starts at `0x400` — the packer compressed the sections and left the header alone. Setting it is one byte (`0x0F` → `0x2F`, Characteristics `0x010F` → `0x012F`). Verified on the real executable on a disposable copy: exactly one byte differs, file size unchanged, the game still runs. | `docs/GAME-RUNTIME.md`, `src/Gizmo86.Core/GameSettings/LargeAddressAwarePatch.cs` | measured and verified 2026-10-02 |
| **The engine DOES scale to the backbuffer** — a 1920x1080 run filled every edge of the window with the character and vine drawn at the new size, no bars. So the window size and the backbuffer size are the same thing in practice, and the UI-and-text degradation the user remembered is a *scaling* problem (the interface and its bitmap text scale with the surface), not a layout problem. | `docs/GAME-RUNTIME.md` (§9) | measured 2026-10-02, screenshot-checked |
| **Dynamic resizing is NOT possible from a `d3d9` proxy** — `IDirect3DDevice9::Reset` called from outside the game returns **`D3DERR_INVALIDCALL` (0x8876086c)** because the game holds resources in the swap chain, and a shim cannot release them. Measured with a background thread 8s after device creation; the 119-slot device wrapper it would have needed was therefore not written, and the probe was removed rather than shipped. The resolution choice is a **launch-time** setting instead. True dynamic resize needs the plugin route and an ASI loader, still unlocated. | `docs/GAME-RUNTIME.md` (§9) | measured 2026-10-02; design abandoned on the evidence |
| **Desktop visual acceptance, re-run 2026-10-02 against the published EXE**: texture preview genuinely draws (`textures.arc` → `1,703 / 1,703`, `kh_healingfont_frosty` 256x256 Dxt1), thumbnails grid populates with checkerboard alpha, Metadata/Hex/Text panes work, the inventory window settles at `18,486/18,486 items • 2,164 physical files`, and the **native game-folder picker completes end to end** (`#32770` "Choose a folder to browse"). Plus three defects: the inspector tabs **wrap at the default window size**, `TreeViewItem` exposes no `ExpandCollapsePattern`, and virtualized tree-row UIA rects are wrong. | `docs/DESKTOP-ACCEPTANCE.md` | verified 2026-10-02; the search box and the **export** destination picker remain untested |
| **Phase A: the engine calls `Direct3DCreate9` and never the `Ex` interface, and calls `CreateDevice` exactly once with no `Reset`** — no `QueryInterface` was logged at all, so the ~120-method `IDirect3D9Ex` never needs proxying and the shim is a 17-method wrapper. Overriding size at creation is therefore sufficient, with no `IDirect3DDevice9` wrapper and no `Reset` interception. | `docs/GAME-RUNTIME.md` (§8), `native/d3d9proxy` | measured 2026-10-02 on a disposable copy |
| **The game requests EXCLUSIVE FULLSCREEN at 1600x1200, not a windowed presentation** — `Windowed=0`, `SwapEffect=DISCARD`, `BackBufferCount=2`, `X8R8G8B8`, HAL, `BehaviourFlags=0x44` (`SOFTWARE_VERTEXPROCESSING|NOWINDOWCHANGES`). This **corrects** the design spec's claim that the game "presents in a 1600x1200 window at (0,0)"; it was doing a real mode switch, which is also *why* force-killing it breaks the taskbar. | `docs/GAME-RUNTIME.md` (§8) | measured 2026-10-02; supersedes the spec's wrapper hypothesis |
| **Windowed `D3DPRESENT_PARAMETERS`, revised** — non-zero width/height required when the backbuffer format is explicit, and `D3DFMT_UNKNOWN` is rejected. But **`DISCARD` with `BackBufferCount != 0` is not universally an error**: the engine's own call used `DISCARD` with count 2 and got `S_OK`, so the `INVALIDCALL` seen in the control test is conditional and must not be encoded as a rule. | `docs/GAME-RUNTIME.md` (§6, §8) | measured, then corrected 2026-10-02 |: texture preview genuinely draws (`textures.arc` → `1,703 / 1,703`, `kh_healingfont_frosty` 256x256 Dxt1), thumbnails grid populates with checkerboard alpha, Metadata/Hex/Text panes work, the inventory window settles at `18,486/18,486 items • 2,164 physical files`, and the **native game-folder picker completes end to end** (`#32770` "Choose a folder to browse"). Plus three defects: the inspector tabs **wrap at the default window size**, `TreeViewItem` exposes no `ExpandCollapsePattern`, and virtualized tree-row UIA rects are wrong. | `docs/DESKTOP-ACCEPTANCE.md` | verified 2026-10-02; the search box and the **export** destination picker remain untested |
| **Force-killing the game breaks the Windows taskbar** — the game switches the display mode to 1600x1200 and `Stop-Process -Force` strands the compositor. Killing `ShellExperienceHost` **does not respawn** and logs nothing, so recovery needs an `explorer.exe` restart, which closes all File Explorer windows. `Shell_TrayWnd` stays visible and correctly sized (1829x48) throughout, so its presence proves nothing. Close with `CloseMainWindow` and treat a timeout as a finding. | `docs/GAME-RUNTIME.md` (§7) | measured 2026-10-02, twice |
| **The D3D9 proxy's vtable order is measured, not assumed** — `IDirect3D9::CreateDevice` is **vtable slot 16**, established by sweeping slots 3–20 one process per slot with a valid `CreateDevice` argument list; only slot 16 returned `S_OK` with a non-null device. MinGW-w64's declared order matches the real `d3d9.dll`. An assumption about "the Windows SDK order" would have shipped a proxy calling the wrong functions. | `docs/GAME-RUNTIME.md` (§6), `native/d3d9proxy/slotscan.c` | measured 2026-10-02 |
| **Windowed `D3DPRESENT_PARAMETERS` is narrow** — non-zero width/height required when the backbuffer format is explicit; `D3DFMT_UNKNOWN` and `D3DSWAPEFFECT_DISCARD` with `BackBufferCount != 0` both return `D3DERR_INVALIDCALL` (0x8876086C). This masqueraded as "wrong vtable slot" during the first sweep. | `docs/GAME-RUNTIME.md` (§6), `native/d3d9proxy/control.c` | measured 2026-10-02 |
| **Three build flags are load-bearing for the proxy** — `-DCINTERFACE` (else no real `lpVtbl` layout); `-Wl,--kill-at` (else exports are stdcall-decorated as `Direct3DCreate9@4`, so `GetProcAddress` for the real name returns NULL and the DLL loads while every call fails); `D3D_DISABLE_9EX` (MinGW declares `Direct3DCreate9Ex(UINT, IDirect3D9Ex**)->HRESULT` but the real export is `(UINT)->IDirect3D9Ex*`, and matching MinGW corrupts the stdcall stack). `build.ps1` asserts the machine type and the undecorated exports. | `docs/GAME-RUNTIME.md` (§6), `native/d3d9proxy/build.ps1` | measured 2026-10-02 |: texture preview genuinely draws (`textures.arc` → `1,703 / 1,703`, `kh_healingfont_frosty` 256x256 Dxt1), thumbnails grid populates with checkerboard alpha, Metadata/Hex/Text panes work, the inventory window settles at `18,486/18,486 items • 2,164 physical files`, and the **native game-folder picker completes end to end** (`#32770` "Choose a folder to browse"). Plus three defects: the inspector tabs **wrap at the default window size**, `TreeViewItem` exposes no `ExpandCollapsePattern`, and virtualized tree-row UIA rects are wrong. | `docs/DESKTOP-ACCEPTANCE.md` | verified 2026-10-02; the search box and the **export** destination picker remain untested |

## Known gaps in our own tooling

Facts about this repository's behaviour that are settled but not yet fixed, so a
future session does not re-derive them or trust a wrong answer. Fixing any of
these is a roadmap ticket, not a research question.

- **The desktop's UI-automation surface cannot address the file tree, and two
  false findings came from believing it could.** Measured 2026-10-02:
  `TreeViewItem` supports **Scroll, SelectionItem and ScrollItem only — no
  `ExpandCollapsePattern`** — so the tree cannot be expanded by keyboard or
  assistive technology, only by clicking the chevron. Worse for automation, an
  **off-screen virtualized row's `BoundingRectangle` describes the whole scroll
  content**, not the row: `textures.arc` reported `35,391 777x2220` inside a
  `777x1464` viewport, and the `TreeView`'s `ScrollPattern` reports
  `VerticalScrollPercent = -1`, so it cannot be scrolled by script either. A click
  computed from such a rect **silently lands on a different row** — one run
  "selected textures.arc" and actually selected `fade.arc`, then produced a
  plausible-looking screenshot of the wrong file. **`SelectionItem.IsSelected` and
  the row's own label text are reliable; `BoundingRectangle` is not.** Drive the
  tree with `VK_DOWN` plus a per-step selection assertion, or address only
  genuinely visible rows by pixel position and assert the size label after.

- **A desktop harness must set `PER_MONITOR_AWARE_V2` before any UI work, force
  the window `HWND_TOPMOST`, and log to a file rather than stdout.** All three are
  load-bearing, and each one produced a retracted false finding on 2026-10-02.
  Without DPI awareness every Win32 metric is virtualised and every screenshot is
  the whole 3200x2000 desktop downscaled to 1829x1143 — on this machine
  (`GetDpiForWindow` = 168, 1.75x) that made the layout look 1.75x too large and
  put the tab strip off-screen, when the real measurement is a
  layout/client ratio of **exactly 1.0000 x 1.0000**. Plain
  `SetForegroundWindow` also loses a race with the host UI reclaiming foreground
  as output streams, and **`PrintWindow` returns a blank bitmap** for this
  Avalonia/Skia window, so a real screen grab of a TOPMOST window is the only
  trustworthy capture. And a screenshot crop taken too shallow *created* a
  "clipped status line" that does not exist. The full method note, including two
  `Add-Type`/PowerShell traps (`$pid` is read-only; embedded C# has no `-f`
  operator), is in [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md) § Harness
  facts.

- **`TabControl`'s header panel cannot be replaced, and the obvious fix kills the window.**
  Setting `TabControl.ItemsPanel` to a `ScrollViewer` so a tab strip can scroll instead of
  wrap throws `InvalidCastException` out of `OnApplyTemplate` — the process stays alive with
  **no window ever appearing**, which reads as a silent hang rather than a crash. Avalonia
  casts the result of its `ItemsPanelTemplate` to its own `TabItemPanel`. Measured 2026-10-02
  while fixing the wrapping inspector tabs; a tab strip that does not fit has to be fixed by
  making it fit, not by replacing the panel. Full before/after in
  [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md).

- **A whole-install search cannot match probed format text without probing everything.**
  The search box searches every entry in every archive plus every loose file, and does it
  from data `Discover` already parsed. Format text is the one thing it will not match,
  because a format is only known after reading a payload's leading bytes — 16,322 of them on
  the installed game, per keystroke. So `quickclaw` finds 67 entries across 8 archives and
  `Dxt3` finds nothing globally, while both still filter correctly inside one archive, which
  is the no-search-text path. Pinned by `AWholeInstallSearchDoesNotMatchProbedFormatText` so
  the limit cannot be forgotten.

- **`Gizmo86.Core` carries no imaging package at all.** The decode-only
  `StbImageSharp` 2.30.16 was **removed on 2026-09-30**, together with the
  `DependencyHygieneTests` fact that guarded it. It had no caller anywhere —
  verified by searching the whole tree: no source file had a `using
  StbImageSharp`, and `TexturePreviewProvider`, the one consumer its package
  comment and two format docs promised, decodes the game's BMPs and greyscale
  images through `Gizmo86.Core.Images` (`BmpImage.Decode`, `GreyscaleImage.Decode`)
  instead. The old guard asserted only that the *reference* existed, so it
  protected nothing but itself, and while it stood it carried two claims the
  catalog browser contradicted. The package was Public Domain, pure managed and
  dependency-free, so keeping it was defensible; the reason it went is that every
  future session otherwise re-read the paragraph and re-decided. `gizmo86 verify`
  covers all 16,326 files without it, and `BmpImage`/`GreyscaleImage` read all four
  standalone images byte-exactly. `DependencyHygieneTests.NoProjectReferencesAnImagingPackage`
  and `NoSourceFileImportsAnImagingPackage` now guard the absence; adding a
  general-purpose decoder back means adding the caller in the same change and
  deleting those two facts with it.

- **The test project carries 22 Avalonia DLLs, 7.9 MiB, in its build output.**
  Measured 2026-09-30 in `src\Gizmo86.Core.Tests\bin\Debug\net10.0`: 22
  `Avalonia*.dll` totalling 8,280,576 bytes, plus 5 `Gizmo86.Desktop.*` files.
  This is the deliberate cost of the `ProjectReference` to the `WinExe` that
  carries the catalog browser's view models: referencing a WinExe from a test
  project is fine, the host loads the assembly as a plain library, and
  `new CatalogViewModel()` constructs headlessly with no Avalonia application
  running — which is the risk that reference existed to retire, and it is
  retired. The alternative (a separate test project, or moving the view models
  to a class library) was judged to cost more than 7.9 MiB of inert files in a
  test output, because the Avalonia-free boundary is already proved by
  `NoModelTypeDerivesFromAvaloniaOrExposesAnAvaloniaType` and
  `TheDrawableImageIsHeldByPreviewImageAndByNothingElseInTheApp`. It was also a
  deliberate accepted trade that no session will re-derive, which is why it is
  written here.

- **The catalog browser WAS run on 2026-09-30, and it settled three questions
  and found three defects.** The application was pointed at the installed game by
  a command-line path argument (added for the purpose, so no native folder picker
  is involved) and driven through its own accessibility tree, so the evidence is
  a screenshot rather than a test result.
  - **Settled:** `ContainerPrepared` and `ContainerIndexChanged` DO fire for a
    `ListBox` over a `VirtualizingStackPanel` in Avalonia 12.1.3, and a
    `LayoutUpdated` net fires after the pass that registers the new containers.
    Do not re-derive this from the code — run the app and say which.
  - **Found and fixed:** the preview pane's `HasImage` notification was a getter
    that recomputed the value without raising the name, which collapsed the image
    control from first layout for the life of the window, so **no preview had ever
    been drawn**; the thumbnail grid went grey on scroll (five bands populated,
    the next four empty, no error) because the generator events fire *during*
    realization; and `Splash.arc` and `brush.arc` rendered upside down because
    both halves of the BMP codec reversed the rows.
  - **Still not observed:** the app on macOS or Linux, and the greyscale Targa
    files, whose row order needs a frame captured from the running game.

- `gizmo86 export --dry-run --search <text> --category <X>` **filters** on the
  category and never validates it, so a category that names no archive reports
  `0 entries matching … in <X>` and exits 0 — the same output a real but empty
  category gives, the only difference being the token echoed back. `Movies` is
  exactly that real-but-empty case, and it is indistinguishable from a typo.
  A real (non-dry-run) export of the same category *rejects* it, exiting 1 with
  the list of the 16 readable categories — `Movies` included, because a 0-entry
  archive is still a category the tool can name. `CatalogSearch` filters where
  `AssetExporter` validates, and that asymmetry is why the Task 7 plan's
  `--search skeleton --category chars` step read as a data fact when it was a
  typo: `chars`, `characte` and `Movies` all answer `0 entries` with exit 0.
  Until it is fixed, **0 hits from `--search` prove nothing about a spelling** —
  confirm the spelling with a real export or with an unfiltered search. Follow-on
  ticket 3g in `docs/ROADMAP.md`, open as of 2026-09-29.

- **`ExportManifestJson.Deserialize` has no closed vocabulary for `format` or
  `conversion`.** Everything else on the read path is refused by name — a foreign
  `schemaVersion`, a null `source` / `artifacts` / artifact, an empty, rooted or
  `..`-bearing `relativePath`, a `sha256` that is not 64 lowercase hex, a
  `storedCrc` that is not 8 uppercase hex, a negative `size` — but a manifest may
  still name a format or converter this build does not write and it parses. That
  is deliberate, not missed: the closed vocabulary lives in `ExportConversions`
  and refusing an unknown name would break a manifest from a later exporter, so
  `schemaVersion` is the gate instead. A reader that needs a closed set must
  check it itself. The list and the full reasoning are in `docs/formats/arc.md`
  § Reading an export manifest is a trust boundary.

- **Why the manifest read side had to become a trust boundary, and was not one by
  design.** A consumer does not report a `relativePath`, it *joins it onto an
  output directory* and re-hashes whatever lands there, so the fields are acted on
  rather than displayed. `Path.Combine` discards its first argument the moment the
  second is rooted, which makes `"relativePath": "C:/elsewhere"` a path escape
  that resolves *outside* the export directory on the very platform that would
  reject it as malformed, and a `..` segment is the same escape written by hand —
  an unchecked manifest is a path-escape primitive handed to whatever reads it
  next. The same is true more weakly of the rest: a 63-character `sha256` fails
  its comparison silently and reports the export as corrupt with no cause, and a
  lowercase `storedCrc` is one number in a second spelling. Measured 2026-09-29
  with a `System.Text.Json` probe reproducing the shipped record shapes: before
  the gate, `{"schemaVersion":99,…}`, `"source":null`, `"artifacts":null`, a
  63-character `sha256`, `"storedCrc":"not-a-crc"`, `"size":-5` and
  `"relativePath":"../escape"` were **all accepted**, and only truncated JSON was
  rejected. The gate now refuses each of them by name.

## Probe and verification assets

- Disposable-copy probes live in `C:\Users\Nick\AppData\Local\Temp\opencode\probe\`
  (uncommitted; the installed game copy stays pristine). They exist to back
  claims about game behaviour that no amount of parsing can prove.
- A repeatable in-game check on a disposable copy is the threshold for calling
  an asset type replaceable (see `AGENTS.md`).
## Stage 2 complete install inventory (2026-09-30)

- [Stage 2 report](STAGE2-REPORT.md): physical files, nested ARC ranges, hashes, coverage, raw preservation, duplicates and PC reference comparison.
- [External media](formats/external-media.md): proven WAV GEB files and Bink DEE/SMO containers; reference PCM truncation and empty files; raw/source preservation caveats.
- [Testing](TESTING.md): CLI-first runner and complete-install verification. Earlier catalog coverage statements describe the original Game Data view/exporter; the new All install files browser/exporter has separate complete physical-file coverage.

## Files & Assets search scope

The search box follows the filesystem tree selection. With no selected tree item, it searches the loaded root: indexed entries from its archives and loose files beneath it. A selected folder limits matches to archives and loose files under that folder. A selected archive limits matches to that archive's indexed entries; a selected loose file limits matches to that file. Changing the tree selection refreshes any active query after the selected item has loaded.
# Live startup camera evidence

See [RUNTIME-R02A.md](RUNTIME-R02A.md): exact-process read-only sampling at windowed 4:3 and 16:9, unchanged startup camera aspect, active alternate projection branch, and planned startup-only skip toggle. Gameplay/world/UI acceptance remains open.
## Audio names, cues and streamed playback — 2026-10-05

[formats/pc-audio-links.md](formats/pc-audio-links.md): original-ID display aliases, sound cue reference schema across1813 cues/3301 pointers, all2084 sample wrappers, missing25 Geb fallbacks and all68 streamed audio decodes. Six-byte sound preamble and integer byte-rate order corrected. Implemented preview, not game archive editing.

## Windowed crop, window stacking and background input — 2026-10-06

[RUNTIME-DISPLAY-BRIDGE.md](RUNTIME-DISPLAY-BRIDGE.md) records the combined research build and live readback. [RUNTIME-CROP-TRACE.md](RUNTIME-CROP-TRACE.md) traces the stale selected display descriptor into later viewport calls; [RUNTIME-INPUT-TRACE.md](RUNTIME-INPUT-TRACE.md) locates the explicit topmost request and keyboard/controller polling. The descriptor now matches the output, the topmost flag is clear, and the background keyboard guard was observed executing with zeroed state. Manual rendered/gameplay acceptance remains pending. Original installed game and archives were not modified.

## HUD acceptance, launch character and frame pacing — 2026-10-15

The user accepted the modern HUD corner position as stable through health and item updates, and confirmed the severe FPS regression was fixed, with occasional lag remaining. The latest runtime trace showed about 9–12 HUD main-render callbacks per second, which is a proxy rather than direct FPS. The production helper's per-matrix and cached-list lookups were reduced. Raw 1280x720 captures are filed in [the HUD position evidence folder](runtime-traces/hud-position/README.md).

The latest saved-Nicole run froze during the main-menu-to-gameplay load. The helper log ends after the character-refresh request enters `.processing`, with no result, pointing to the live resource refresh during loading. Launch now waits for the verified post-initialization title-screen state and applies flags there without calling the live refresh path. The disposable EXE differs from the supported installed EXE by one DOS-stub byte before the PE sections; both exact hashes remain allowlisted. The new i386 helper (SHA-256 `3272FDAF03EE7E793B98779B447BC4FE2AF1E252FDB056F7C9564A1E486E1B8E`) remains installed in the disposable copy. Nicole and frame-rate acceptance need another run.
