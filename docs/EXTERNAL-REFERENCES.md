# External references and the mod-tooling folder — recorded 2026-10-02

**Status: research only. Nothing here is a roadmap item, and nothing was built,
installed or executed.** No game file was modified; the installed game was read
only, and no third-party binary was run. This document exists so a future
session does not re-derive these facts, and so the four sources are not mistaken
for what they are not.

Read with [RESEARCH.md](RESEARCH.md) (the index of where each topic lives) and
[ROADMAP.md](ROADMAP.md) (the stage order this report deliberately does not
touch).

New or updated research notes follow the repository's [source-attribution
standard](SOURCE-ATTRIBUTION.md), including direct credit, access date,
verification method, and limits of each source.

## Provenance

Everything below was obtained on 2026-10-02 by:

- reading this repository's own docs (`README.md`, `docs/formats/*.md`,
  `docs/ROADMAP.md`) to establish which game is actually installed;
- fetching the three public GitHub repositories through the GitHub REST API
  (`/repos/...`, `/repos/.../git/trees/main?recursive=1`,
  `raw.githubusercontent.com`) — read-only, no clone, nothing executed;
- a read-only filesystem inspection of
  `C:\Users\Nick\Downloads\Sort\PITFALL\_PROGRAMS\Gizmod` (4 files) using
  `[System.IO.File]::ReadAllBytes`, SHA-256 via `Get-FileHash`, and a
  hand-written PE import/export-table parser (PE32, `optmagic` 0x010B,
  `machine` 0x014C = i386 for all four);
- a read-only listing of `D:\Games\Pitfall - TLE`, byte scans of
  `Game\data\levels.arc`, and string scans of the collection's
  `PC\quickdat` and `PC\datasets` trees.

## The single most important correction: this is the right game

The game this repository targets is **Pitfall: The Lost Expedition** (the Aspyr
PC edition), not *Pitfall* (1986/1998). `README.md:3-5` and
`docs/formats/txfl.md:3-4` both already say so, and the asset names settle it
independently: `quickclaw_body`, `harry_run_01`, `book_overlay_null`,
`native_athlete_torso`, and 27 of the 37 level names checked below appear in this
game's own data. The install path is `D:\Games\Pitfall - TLE`.

This matters because it means **all four sources below target the same game this
repository is decoding**, not a sibling title in the same franchise. A format
note from any of them is a candidate fact about our own bytes. That is a very
different status from "a similar game by the same studio", and it is the reason
this report is worth having.

## 1. `blupeecounter/pitfall-tracker` — an Archipelago item-tracker pack

A [PopTracker](https://github.com/black-sliver/PopTracker) pack for the PTLE
randomizer, ~110 files, overwhelmingly PNG assets. All four top-level groups are
data, not code: `items/items.jsonc` (5.4 KB), `locations/locations.jsonc`
(96 KB), `maps/maps.jsonc` (5.5 KB), `layouts/*.jsonc`, plus `manifest.json`,
`locations/Tab_Change.lua` and ~10 small Lua scripts under `scripts/`.

**What it gives us.** `maps/maps.jsonc` is a curated list of **37 human-readable
level names**, and `locations.jsonc` associates gameplay locations with them. That
is a candidate labelling source for the 90 entries of `levels.arc`.

**What it does not give us, and the trap.** Those 37 names are the *game's display
names*, not archive entry names. Verified: **0 of 37** appear anywhere in
`Game\data\levels.arc`, even after normalising away spaces and punctuation. The
entry names there are 2–4 character codes — `a01`, `b01`, `s19`, `gym`,
`save_a3` (`PC\levels\files.list`, 598 bytes, 90 names) — and 27 of them are
developer names (`0-jason`, `0-sneath`, `0-kreitler`, `0-stanbeasts`, …).

**The authority is `quickdat.arc`, and it disagrees with the tracker.** The display
names live in the game's own data as **UTF-16LE** strings. Scanning all 340 files
of the collection's `PC\quickdat` + `PC\datasets` trees for ten of the tracker's
names:

| File | Encoding | Names found |
| --- | --- | --- |
| `quickdat/Levels` | UTF-16LE (plus some ASCII copies) | 6 of 10 |
| `quickdat/ui` | UTF-16LE | 6 of 10 |
| `quickdat/bootstrap` | UTF-16LE | 6 of 10 |
| `quickdat/global` | ASCII | 4 of 10 |

`quickdat\Levels` is **31,324 bytes** and yields **75** distinct UTF-16 strings.
Of the tracker's 37 names, **27 appear verbatim**; the other 10 differ only in
article/preposition/wording — and one differs by a typo in the *game's* data:

| Tracker name | `quickdat\Levels` string |
| --- | --- |
| `Altar of Huitiaca` | `Altar of Huitaca` (game's own spelling) |
| `Great Tree` | `The Great Tree` |
| `Statues of Ayar` | `Statues of the Ayar` |
| `Spinas Lair` | `Spinja Lair` |
| `Valley of Spirits` | `Valley of the Spirits` |
| `Teleporters` | `Teleport Room` |
| `Mama Oullo`, `Bittenbinders Camp`, `Fire Bombed Towers`, `St Claires` | no match at all |

And the game carries **levels the tracker omits**, including `Chameleon Temple`,
`Ruins of El Dorado`, `The Spruce Moose`, `Gates of El Dorado`,
`Ancient El Dorado`, `Monkey Temple`, `Flooded Cave`, `Scorpion Temple`,
`Mysterious Temple`, `The Altar of Ages`, `Raft Bowling`, `Ice Race`,
`Tuco Shoot`, `Penguin Temple`, `Cold Cave`, `Ekkeko Ice Cavern`,
`Ladder of Miles`.

**Conclusion to carry forward:** 75 game level names vs. the tracker's 37. Treat
`quickdat.arc` → `Levels` as the source of record and the tracker as a derived,
partly-reworded subset. Never quote the tracker as a level count.

**A useful by-product.** `PC\quickdat\files.list` (72 names) is a ready-made
semantic index of the game's subsystems — `Levels`, `harryparticledata`,
`havokbridgedata`, `mapdata`, `bookmapconnections`, `bookdata`, `bookbestiary`,
`bookjournal`, `cinematicsdata`, `eventqdata`, `savegametext`, `waterdata`,
`animatedplants`, `breakables`, `projectiles`, `animplatformdata`, `rumble`,
`bootstrapui`, `ui`, `credits`, `legalscreen`, `harrysave`, `belectriceel`,
`hogansalley`, `shaman`, `explorer`, `miscloddata`, and ~33 `B*` entries that are
creature prefabs (`Bats`, `BPenguin`, `BSupai`, `BHowlerMonkey`,
`BMegaMonkeyC`, `BPusca`, `BBushNinja`, …). That is a labelling vocabulary for the
72 `quickdat` entries that Stage 5's "parse dataset sections" work will want, and
it costs nothing to extract.

## 2. `blupeecounter/PTLE-Manual-Archipelago` — an Archipelago *manual*

Created 2026-09-29, Python, ~250 KB, no README on `main` (404). `__init__.py`
29 KB, `ManualClient.py` 61 KB, `Rules.py` 28 KB, `DataValidation.py` 30 KB,
`Helpers.py` 15 KB, `Options.py` 13 KB, plus `hooks/` (`World.py` 10 KB) and
`data/*.json`.

It is a *manual-only* randomizer: the player plays from a PDF manual, and the
pack's job is to cross-check the manual against the game's rules.
`DataValidation.py` is the interesting part — it is a **data validator** written
for exactly the failure mode this repository keeps hitting (a name in one table
that must agree with a name in another).

**Value to us: pattern, not data.** It demonstrates a validated-data-pack shape
(typed tables in `data/*.json`, a validator that refuses inconsistency, a
client) that is a reasonable model for Stage 5/6 coverage claims and for the
future `.TNT` recipe files. It contains **no format knowledge** about ARC, TXFL,
GEB, DEE, SMO, models or levels. Its `hooks/World.py` is Archipelago's
multiworld layer, unrelated to this game engine. Do not mine it for bytes.

## 3. `Avasam/ptle-tools` — the community monorepo, and the best source here

A monorepo of git submodules plus notes. Its own README is an index, so the value
is in what it points at.

**Already in our knowledge base.** Its `TexConvert` submodule is
[Helco/Pitfall](https://github.com/Helco/Pitfall), and
`docs/formats/txfl.md:36-41` already names it as the reference tool that produced
our `quickclaw_body.dds`/`.png` and whose `ZOrder2DIndex` our `Morton` ports. Re-reading
`Helco/Pitfall`'s `TextureHeader.cs` confirms our spec field for field — magic
`0x4C465854` vs. `0x5458464C` for the byte-reversed GameCube `LFXT`, NUL-terminated
name, `formatId`, `width`, `height`, `subFormat`, 3 skipped bytes, `flags`, `mipmaps`,
4 skipped bytes — and adds two honest details we should borrow in tone:
its comment reads *"not the correct layout but it is effective for our purposes"*,
i.e. the 3-byte block is **not** a known reserved block, it is a field the author
could not place. Our `txfl.md` calls the same bytes "reserved"; that is a mild
overstatement of our knowledge, not a wrong codec.

**New and valuable — the cross-platform texture matrix.** Helco's
`TexConvert/Formats/` decodes **13** texture formats, not our four:

| Group | Formats |
| --- | --- |
| Ours (PC) | `DXT1`, `DXT3`, `BytePalette`, `RGBA32` |
| GameCube/Wii | `NintendoC4`, `NintendoC8`, `NintendoCMPR`, `NintendoCMPRAlpha` |
| PS2 | `SonyPalette4`, `SonyPalette8`, `SonyRGBA32` |
| Also | `TwoPalette4`, `TwoPalette8` |

That is the answer to "what do the console copies add" — and the collection's
`_PITFALL/_ISO` has GameCube, PS2 and Wii copies to test it against.
`docs/formats/platforms.md` currently records only byte order per platform; a
palette-format table would be a natural next entry, and it is a Stage 3/4
cross-reference, not a Stage 3 blocker.

**New and valuable — 010 Editor binary templates for the two formats we have open
questions about.** `pit-model.bt` (1,884 bytes) and `pit-character.bt` (552 bytes)
are reverse-engineered structure templates with honest inline comments:

- `pit-model.bt`: `byte zero[6]; string name; byte zero; float floatOne;
  int subModelCount;` then sub-models of *variants*, each carrying
  `uint vertexFlags` whose bits gate the vertex attributes — bit 2 → `Vec2f uv[vertexCount]`,
  bit 4 and bit 8 → two `uint` per-vertex attribute arrays, bit 0x20 → `ushort indices[indexCount]`
  — and a trailing `byte materialType` (*"just a guess that this is material related"*).
  Positions are `Vec4f` per vertex.
- `pit-character.bt`: a `Bone` tree — `parent`, `childCount`, `children[]`,
  `pos[3]`, `rot[4]`, then two 4x4 matrices and a `string name` — under a
  `boneCount`.

This is directly aimed at our two largest open questions (Stage 4 "prove mesh
boundaries, positions, normals, UVs, topology, transforms and material records";
Stage 5 "decode native skeletons, weights, bind poses"). **It is a hypothesis
source, not evidence.** Two specific cautions, both of which our own
`COLLECTION-RESEARCH.md` has already learned the hard way about the `q/`
importers:

1. Every field is annotated with a guess (*"just a guess"*, *"bits are
   distributed too regularly to have meaningful data"*, *"no model in models.arc
   that has that one set"*, *"no bone count"*). These are observations that
   happened to parse, not a specification.
2. It has **no independent verification** — it is one author's template. Our
   `COLLECTION-RESEARCH.md:13` already records the analogous failure
   (`working_v6.py` and `Pitfall Import Model.py` are 0.9914-similar
   near-duplicates, so their agreement was not independence). **Do not treat the
   template's field set as a second confirming source.** Validate against our own
   `models.arc` bytes, on the 8-char-truncated entry names our `arc.md` documents.

Also in the monorepo: `PitfallARCTool` (UltiNaruto — same tool already in our
collection as `_PROGRAMS/PitfallARCTool_v1.0`), `DolphinTextureExtraction-tool`
(Venomalia), `Dolphin Memory Watches (DMW)` / Gecko codes, and
`Various technical notes/world_infos.json` + `transition_infos.json` (43 KB of
level/transition structure, likely another derived view like the tracker's).

**One methodological note worth stealing.** `PTLE-Supai-Restored` is a texture
mod whose README says *"The body had to be vertically flipped. The head required
manual adjustments to align the texture elements."* That is the same class of
evidence as our `arc.md` top-down BMP finding — a shipped-looking image that
renders inverted, so someone flips it. It is a **different game build and a
different platform texture**, so it is an analogy, **not** corroboration. It is
worth one line in `arc.md` because it independently shows that "vertically
flipped character texture" is a recurring, non-obvious failure mode in this
series, and therefore that our still-open greyscale Targa row order
(`RESEARCH.md` open question 6) is a reasonable thing to still expect.

## 4. `_PROGRAMS/Gizmod` — the finding that changes the V2 picture

Four files, no installer, no source, no README. Read-only PE inspection:

| File | Size | SHA-256 (first 16) | Exports |
| --- | ---: | --- | --- |
| `Randomizer.asi` | 108,544 | `E2B4F6D19706A29F` | `gizmodInstance`, `pluginInstance` |
| `CheatLab.asi` | 35,328 | `48A63D7627C5F585` | `gizmodInstance`, `pluginInstance` |
| `WindowedMode.asi` | 13,824 | `762ADE5C6CB4904F` | `gizmodInstance`, `pluginInstance` |
| `binkw32.dll` | 73,216 | `D2510B4713167DB9` | 176 BinkSDK exports |

**A Gizmod plugin ABI exists, all three plugins implement it, and it is two
exported symbols.** `.asi` is the classic `LoadLibrary`-able-plugin extension, and
`gizmodInstance` + `pluginInstance` is the contract. The import tables say what
each one is:

- `Randomizer.asi` links **only** KERNEL32 and the CRT — no USER32, no DirectX, no
  graphics. It imports `fopen/fread/fwrite/ftell/fseek`, `atoi`, `isspace`,
  `strncmp`, and `rand/srand/qsort`. That is a headless plugin that reads and
  writes files, parses text, and shuffles. It is the blupeecounter randomizer,
  matching `pitfall-tracker`'s stated purpose.
- `CheatLab.asi` imports `CreateWindowExA`, `AppendMenuA`, `CreateMenu`,
  `SetTimer`, `GetAsyncKeyState`, `RegisterClassExA`, `EnumChildWindows`,
  `CheckMenuItem`, `EnableMenuItem` — **an in-game Win32 overlay with a menu and
  a hotkey timer**.
- `WindowedMode.asi` imports only `IsWindowVisible` and `AdjustWindowRect` — a
  small windowed-mode patch.

**Two Randomizer builds exist.** `_PROGRAMS\Randomizer.asi`
(`2107EF46318C62F0`) and `_PROGRAMS\Gizmod\Randomizer.asi`
(`E2B4F6D19706A29F`) are **byte-different at identical size (108,544)** — two
versions, not a duplicate. No source for either.

**What this does and does not establish about modding.** It establishes that a
**third party already ships working code-level mods for this exact PC build**, on
disposable copies, without patching the executable — a `.asi` plugin plus a
loader. `docs/ROADMAP.md` describes V2 modding purely in terms of `.TNT`
("`.TNT` loader hardening, validated import/encoding, no-change ARC/index round
trips…") and never mentions a code-mod path. That is a gap in the roadmap's
framing, not a change to any gate.

It does **not** establish that Gizmod still works with this install, that its ABI
is stable or documented, or that we should adopt it. We have **no loader** (there
is no `dinput8.dll`/`winmm.dll`/ASI-loader proxy anywhere in
`D:\Games\Pitfall - TLE` — a full recursive scan for `*.asi`, `*.ini`, `*.cfg`,
`*.txt` and the usual proxy-DLL names found only `ReadMe.txt`), no Gizmod source,
and no licence. **The existence of a loader is an open question; the existence of
the ABI's two symbols is measured.** Under `AGENTS.md`, "an asset type is
replaceable" still requires a repeatable in-game check on a disposable copy — and
this evidence is about *plugins*, not about archive writes, so it does not
shortcut any gate.

**The game already side-loads a module of its own accord.** `Game\KBhook.dll`
(2,560 bytes, SHA-256 `DE680B99D7AF5CDDAF2B9`) exports `MyKeyboardProc` and
`SetCurrentHook` and imports `CallNextHookEx` + `GetAsyncKeyState` from `USER32.dll`
— nothing else, and notably **not** `SetWindowsHookEx`. Reading that shape: the
DLL is the *hook procedure*, and the EXE installs it. So the port is already built
to call into a separate DLL it does not contain the logic for. That is a real
architectural fact about the PC build, and it is directly relevant to the
deferred "Modern Windows game settings" milestone (input, window mode, hotkeys) —
`WindowedMode.asi` is the same `AdjustWindowRect` idea, done as a plugin.

## 5. The game ships its own Bink decoder

`Game\binkw32.dll` is **377,856 bytes** — the install carries its own Bink, which
matches `docs/formats/external-media.md`: all 68 `.dee` and six `.smo` files are
`BIKi` Bink 1 with DCT audio, and the six `.smo` are real 640x480/512x448 movies.

Its export table is the full BinkSDK, stdcall-decorated: `BinkOpen`, `BinkOpenWithOptions`,
`BinkGetSummary`, `BinkGetTrackData`, `BinkDoFrame`, `BinkNextFrame`, `BinkGoto`,
`BinkCopyToBuffer`, `BinkSetSoundTrack`, plus ~90 `_YUV_blit_*` / `_radmalloc`
helpers. `_PROGRAMS\Gizmod\binkw32.dll` is a **different, smaller build**
(73,216 bytes) of the same API.

**The consequence for Stage 3.** `external-media.md:31` says the app "does not
ship FFmpeg or implement Bink playback" and defers playback to Stage 3. It does
not say a decoder is *unavailable* — the decoder is a DLL already sitting in the
install, with a documented C entry point, callable in-process on Windows. That is
a cheaper and more authoritative path to movie preview than writing or bundling a
Bink decoder, and it costs one x86-only P/Invoke shim.

Stated honestly, this is an **observation, not a plan**: it has not been called,
the game and the Gizmod copy differ in size, calling into the game's own DLL
raises the question of whether we may redistribute it at all (we may not ship
game files, and `binkw32.dll` is a Microsoft component either way — the licence
needs reading before anything is bundled), and Bink remains a proprietary format
with its own decoder terms. **Licence review comes before any implementation**,
exactly as the roadmap already requires for vgmstream. Recorded here so the option
is not rediscovered from scratch.

## What none of this changes

- **No stage is unblocked and no gate moves.** Stage 3 is still awaiting approval;
  V2 modding is still deferred.
- **Nothing here makes any asset type replaceable.** Every item above is either a
  third-party claim, a derived data view, or an unread binary. The
  `AGENTS.md` threshold — encode/decode parity plus a repeatable in-game check on
  a disposable copy — is untouched.
- **No `.TNT` behaviour is validated**, and no archive-write claim is supported.
- **The install stays read-only.** The only reason `Game\` was read at all is the
  file inventory above.

## Open questions this report creates

1. Is there a Gizmod loader, and does it still work with this install? (No loader
   found on disk; none in the collection; no source, no licence.)
2. Does `quickdat.arc` → `Levels` account for all 90 `levels.arc` entries, or are
   the 2–4 character codes mapped to display names somewhere else? 75 strings
   against 90 entries is an unexplained gap.
3. Do Helco's 13 texture formats decode the collection's GameCube/PS2/Wii copies,
   and do the palette formats share the `BytePalette` tail-palette layout?
4. Do `pit-model.bt`'s `vertexFlags` bits 2/4/8/0x20 hold against our
   `models.arc` bytes — and can they be shown independent of the `q/` importers?
5. Does `pit-character.bt`'s bone layout match the 268 entries of `characte.arc`
   and the 1,518 of `animatio.arc`?
6. Can `binkw32.dll` be called from .NET on Windows to decode a `.smo` to frames,
   and what are the licence constraints on shipping any part of that path?

None of these were attempted. Each is a research question for a future stage,
recorded here so it is answered once rather than re-derived.

## Resolved 2026-10-02: the `q/` importers were consulted, and one warning was justified

Question 4 above asked whether `pit-model.bt`'s `vertexFlags` could be shown
against our own `models.arc` bytes rather than against the `q/` importers. It
was answered the other way round: the `q/` importers were read first, because
Stage 4 needed the vertex stride and this directory is where that stride is
known from.

`C:\Users\Nick\Downloads\Sort\PITFALL\q` - `working_v1.py` ... `working_v6.py`,
`Pitfall Import Model.py`, `ObjectScriptV1.3.1.txt`, `ObjectScriptV2_UV.py`,
plus `quickclaw.txt` and its two PNG textures as a worked example.

**The caution recorded above turned out to be correct.** `working_v6.py`'s
vertex and UV extraction was verified against our own bytes and holds: 16-byte
vertex records with a 4-byte pad, then 8-byte UV pairs, confirmed by the UV
range test in GAME-RUNTIME.md §19. But its topology section does **not** hold
as written - the `INDEX_MAGIC` block it treats as per-chunk carries indices up
to 255 next to a chunk declaring 119 vertices, so faces remain unresolved.

And consulting it exposed an error in our own work that four earlier measurement
sessions had missed. GAME-RUNTIME.md §18 published a "16-byte transform table"
from `models.arc` that was in fact the vertex list misread: the zero dword we
treated as a leading marker is *padding at the end* of each record. The
external reference is what made the UV-block test worth running, and the UV
block is what proved §18 wrong. That is the case for checking a prior claim
against someone else's, even an unverified one.

Still not treated as evidence, for the reasons already recorded: the six
`working_v*.py` files are near-duplicates of one author's progression, so their
agreement is not independence, and their inline fields are annotated as guesses.

`pit-model.bt`'s `vertexFlags` bits remain unverified - the format now has a
measured vertex layout, but nothing here tests the flags against it.

## Follow-up repository review (2026-10-12)

Public GitHub repository metadata, READMEs, and relevant source files were reviewed read-only. No repository was cloned, built, or executed. Treat parser behavior as an author's implementation and a research lead; only comparisons against the PC files in our corpus can establish a format claim. Forks are not independent corroboration of their upstream project.

### Avasam/ptle-tools: current use and boundaries

The monorepo's root README indexes Dolphin Memory Watches and Action Replay/Gecko codes, Dolphin graphics and texture packs, the PC-to-Dolphin texture pack generator, a Dolphin entrance-randomizer prototype, the PC LiveSplit autosplitter, and asset tools. The root repo is LGPL-2.1, while submodules carry their own licenses. Its .gitmodules pins PitfallARCTool to UltiNaruto/PitfallARCTool and TexConvert to Helco/Pitfall; these are distinct from Avasam's standalone forks listed below.

The [PC texture-pack generator](https://github.com/Avasam/ptle-tools/blob/main/Texture%20packs/Dolphin%20PC%20texture%20pack%20generator/README.md) extracts the PC install's textures, converts TXFL/LFXT through the upstream tools, maps asset names to Dolphin GX hashes using a GameCube extraction log, and splits texture channels for Dolphin. Its output is a Dolphin texture pack, not a PC replacement package. The README records known gaps: PC font shape differences, skipped LODs, some unused textures, and a GUI that is not complete. This pipeline is a useful reference for texture conversion and cross-platform name mapping, but none of its GX hashes or console output behavior should be applied as PC runtime facts.

The [DMW notes](https://github.com/Avasam/ptle-tools/blob/main/Dolphin%20Memory%20Watches%20(DMW)/README.md) explicitly scope the listed Action Replay/Gecko codes to NTSC GameCube. The user also supplied a pinned [US GameCube DMW file](https://github.com/Avasam/ptle-tools/blob/177a47c1a06eb75ffc70e2fc36c6d79c5aec16f7/Dolphin%20Memory%20Watches%20%28DMW%29/Pitfall%20-%20The%20Lost%20Expedition%20%28US%29.dmw); its exact watch entries were not fetched in this review. These are not PC addresses or PC cheat recipes. The [technical notes folder](https://github.com/Avasam/ptle-tools/tree/main/Various%20technical%20notes) contains derived world and transition tables that may help label levels; compare them with the game's own Quickdata and archive data before using them as authoritative metadata.

**Gizmo86 use:** keep this as a reference index for texture conversion, console comparison, and candidate level labels. Do not add a runtime dependency or port console memory codes from this repository.

### Avasam/Pitfall: parser and asset-conversion fork

[Avasam/Pitfall](https://github.com/Avasam/Pitfall) is an MIT-licensed fork of [Helco/Pitfall](https://github.com/Helco/Pitfall), so matching code or claims between them are not independent confirmation. Its [README](https://github.com/Avasam/Pitfall/blob/master/README.md) describes TexConvert options for image formats (BMP, DDS, GIF, JPEG, PBM, PNG, TGA, TIFF, WebP), vertical flipping, and combining split textures.

The [ERModel parser](https://github.com/Avasam/Pitfall/blob/master/Pitfall/Storables/ERModel.cs) is a useful code-level comparison for model parsing: it reads Vector4 positions and flag-controlled texture coordinates, colors, packed normals, and 16-bit indices. It labels flag 0x10 "half precision" but explicitly rejects that path, so it does not establish the component encoding. Gizmo86 compared the same `nichole_as_harry` model entry across PC and PS2 archives; the PS2 position and UV values match the PC floats when decoded as signed 16-bit fixed point divided by 4096. See [MODEL-SURFACES.md](MODEL-SURFACES.md#ps2-fixed-point-measurement) for the measured values. This comparison is the evidence for Gizmo86's PS2 decode; it does not prove every model variant shares the same component encoding.

The model export path is expressly [WIP](https://github.com/Avasam/Pitfall/blob/master/ModelConvert/ModelConvert.cs): it hardcodes a developer's local game-data path and filters for explorermodel_type3. The [Unity .pm importer](https://github.com/Avasam/Pitfall/blob/master/ModelViewer/Assets/Scripts/ModelImporter.cs) takes one material supplied in the Unity inspector. Neither path demonstrates a reusable Gizmo86 renderer that discovers and links model textures, materials, rigs, or animations.

For scripts, [ERScript.cs](https://github.com/Avasam/Pitfall/blob/master/Pitfall/Storables/ERScript.cs) and [ScriptTables.json](https://github.com/Avasam/Pitfall/blob/master/Pitfall/ScriptTables.json) provide an opcode/disassembly and function-table lead worth comparing with our PC script corpus. The [ERLevel parser](https://github.com/Avasam/Pitfall/blob/master/Pitfall/Storables/ERLevel.cs) documents PC null/empty sections and accepts read version 0, which is another comparison point. By contrast, [ERAnimation.cs](https://github.com/Avasam/Pitfall/blob/master/Pitfall/Storables/ERAnimation.cs) describes itself as a structural sketch: its compressed values are not decoded into animation playback. These files can guide validation, but do not establish a complete script or animation specification.

**Gizmo86 use:** prioritize the script function table and compare the model/level parser assumptions against known PC files. Do not adopt the WIP model converter as the app implementation or describe model animation/texture linking as solved.

### Avasam/PitfallARCTool: separate GPL fork

[Avasam/PitfallARCTool](https://github.com/Avasam/PitfallARCTool) is a GPL-3.0 fork of [UltiNaruto/PitfallARCTool](https://github.com/UltiNaruto/PitfallARCTool). The ptle-tools submodule points to UltiNaruto's repository, not this fork. The [README](https://github.com/Avasam/PitfallARCTool/blob/main/README.md) advertises ARC extraction (-x), ARC creation (-c), and an index.ind update command (-u). The implementation stores per-entry CRC, offset, size, name, and timestamp in [ARC.cs](https://github.com/Avasam/PitfallARCTool/blob/main/PitfallARCTool/PitfallTLE/FileFormats/ARC.cs), with index metadata in [IND.cs](https://github.com/Avasam/PitfallARCTool/blob/main/PitfallARCTool/PitfallTLE/FileFormats/IND.cs).

Two source-review cautions need disposable validation before relying on its writing path:

- ARC entry fields use endian-aware reader/writer classes, but the leading file-table offset is read and written through BitConverter in [ARC.cs](https://github.com/Avasam/PitfallARCTool/blob/main/PitfallARCTool/PitfallTLE/FileFormats/ARC.cs#L72-L115). Therefore the presence of a big-endian mode does not, by itself, prove correct big-endian ARC handling. PC is little-endian, but this is still a useful format check.
- The -u path in [Program.cs](https://github.com/Avasam/PitfallARCTool/blob/main/PitfallARCTool/Program.cs#L258-L265) imports and exports index.ind without calling IND.UpdateArchiveInfo(), although that method exists in [IND.cs](https://github.com/Avasam/PitfallARCTool/blob/main/PitfallARCTool/PitfallTLE/FileFormats/IND.cs#L187-L206). Static inspection therefore does not establish that -u refreshes index metadata after archive edits.

**Gizmo86 use:** use the fork as an ARC/index comparison reference. Keep Gizmo86's own reader and writer validation as the basis for the app; do not rely on this fork to write even a disposable archive until round-trip and game-load checks pass. Check GPL-3.0 obligations before copying or linking any code.

## 2026-10-23 follow-up — Avasam world/transition data and DMW

The user supplied links to the [Avasam/ptle-tools repository](https://github.com/Avasam/ptle-tools), its [world_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json), [transition_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json), [Dolphin Memory Watches folder](https://github.com/Avasam/ptle-tools/tree/main/Dolphin%20Memory%20Watches%20%28DMW%29), [PR #51](https://github.com/Avasam/ptle-tools/pull/51), and the [Pitfall TLE Randomizer Logic Mapping spreadsheet](https://docs.google.com/spreadsheets/d/1NKVnWaJ3GNRyg4xnFV_zQFu2xYZjqSfS3P9DpTJUlq4/edit?gid=0#gid=0).

**Credit:** Avasam / Avasam/ptle-tools for the repository data and PR. The spreadsheet was supplied by the user; its author was not identified in the metadata returned during this review.

**Verification:** inspected repository metadata, the JSON files, PR status and diff, spreadsheet tabs and validation columns, and the US DMW watch file. Compared the 90 world_infos.json asset names with docs/PC-LEVEL-LIST.md; all matched case-insensitively. Compared all 62 current Gizmo PC CRC/name entries against the community JSON; each CRC was present. Parsed 113 entries from the US DMW file. The spreadsheet has 33 unchecked and 8 checked entries in one validation column, 75 unchecked and 3 checked in the other, and an unfinished area-logic placeholder after 28 rows.

**Findings and limits:** the world file is a strong archive-name/CRC crosswalk, but display-name variants remain and it does not prove playability. The transition file is a 62-area/132-directed-exit candidate map; its requirements are community data pending PC verification. PR #51 remains open/unmerged and proposes a Dolphin memory scan for previous-area identity; its console-specific addresses are not PC addresses. The DMW README scopes the watch set to NTSC GameCube. Its named concepts (area/loading, position/state, inventory/selection, ability flags, FPS, effectors) can guide a PC telemetry search, but none of its memory addresses or codes should be used against the PC game. No third-party code or data was copied.

**Gizmo86 use:** see [randomizer/level-select research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md). Preserve the PC CRC/name table as the app's current source until individual aliases are intentionally reviewed; verify each candidate transition in PC resources or runtime before using it for randomization.
