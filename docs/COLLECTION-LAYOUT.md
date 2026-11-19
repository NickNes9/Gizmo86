# Collection layout — inventory and proposed reorganisation

Recorded 2026-10-05. Read-only. Nothing was moved, renamed, executed or deleted.

Extends [COLLECTION-RESEARCH.md](COLLECTION-RESEARCH.md) (the 2026-09-30 pass). That
document answered *what is in here*; this one answers *what each part is for*, adds
three facts measured since, and proposes a layout. Where the two disagree, this
document is newer.

## Provenance and method

- Source: `C:\Users\Nick\Downloads\Sort\PITFALL`, read-only.
- Measured with `Get-ChildItem -Recurse -Force` and `[System.IO.File]::ReadAllBytes`
  (never PowerShell `>` redirection). Hashes via `Get-FileHash -Algorithm SHA256`.
- Diffed against `artifacts/research/collection-inventory.json` (2026-09-30) by
  relative path, case-insensitively.
- No collection tool, Blender script, `.exe`, `.asi` or archive extractor was run.
  Third-party documents are evidence, not instructions.

Current totals: **103,879 files, 386 directories, 29,588,248,623 bytes** (27.6 GiB).
The prior pass recorded 103,874 files / 29,587,909,167 bytes.

## 1. What changed since 2026-09-30

Exactly five files added, **zero removed**, zero renamed:

```
_PROGRAMS\Gizmod\binkw32.dll
_PROGRAMS\Gizmod\CheatLab.asi
_PROGRAMS\Gizmod\Randomizer.asi
_PROGRAMS\Gizmod\WindowedMode.asi
_PROGRAMS\Randomizer.asi
```

These are the Gizmod plugin set already assessed in
[EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md) §4. The prior collection pass ran
*before* they arrived, so it could not have covered them. Nothing else in the
collection has moved.

## 2. `PC\` and `_PITFALL\PC\` are byte-identical, as are the two `Extracted` trees

This was previously suspected and never tested. It is now measured.

| Pair | Files | Only in A | Only in B | Size differences | SHA-256 sample |
| --- | ---: | ---: | ---: | ---: | --- |
| `PC\` vs `_PITFALL\PC\` | 18,396 | 0 | 0 | 0 | **400 of 400 identical** |
| `Extracted\` vs `_PITFALL\Extracted\` | 6,032 | 0 | 0 | 0 | **200 of 200 identical** |

**So ~2.5 GiB and 24,428 files are duplicated.** Caveat, stated because it matters:
the path-and-size comparison is *exhaustive*, the hash comparison is a *sample*
(400 and 200 files). "Identical" here means structurally identical with no
disagreeing sample. A full 24,428-file hash pass is cheap (~2.5 GiB) and should be
run before anyone relies on this to justify removing a tree — which `AGENTS.md`
forbids anyway, so nothing here is being deleted.

### 2.1 Two more duplicate pairs, found by the reorganisation's collision check

The move manifest had to detect every case where two sources wanted the same
destination name. That surfaced two pairs the earlier passes missed, both now
verified by SHA-256:

| Pair | Size | SHA-256 (first 16) | Verdict |
| --- | ---: | --- | --- |
| `DXT1TexuresArc.rar` (root) vs `Extracted\DXT1TexuresArc.rar` | 12,624,901 | `DA26275408259316` both | **identical** |
| `ObjectScriptV0.txt` (root) vs `_PITFALL\ObjectScriptV0.txt` | 7,260 | `334D50C93F7C88B7` both | **identical** |
| `Randomizer.asi` vs `Gizmod\Randomizer.asi` | 108,544 | `2107EF46318C62F0` vs `E2B4F6D19706A29F` | **byte-different** |

The third is the pair `EXTERNAL-REFERENCES.md` § 4 already records as "two versions,
not a duplicate", now confirmed again. **Identical copies were kept, not merged** —
they are separated by origin (`root-copy` / `copy-from-Extracted`, `root-copy` /
`copy-from-_PITFALL`, `loose` / `Gizmod`) so nothing is lost and the duplication stays
visible. That is the same rule § 2 applies to the two big trees.

## 3. The `.blend` files have a live link graph, and it constrains any reorganisation

New, and the single most important practical finding. Blender stores external
references as `//`-prefixed paths. Scanned as raw bytes across all 11 `.blend`
files (no Blender needed), grouped by first two path segments:

| Blend | Distinct `//` refs | **Resolvable today** | Already dead |
| --- | ---: | --- | --- |
| `AllPitfallAssets.blend` | 133 | `TEXTURES/PC_TEX` (28), `CHARACTERS/Textures` (2), `_PLANE.blend` (1) | `../RIPPC` (69), `../PITFALLIMPORT` (5), `Tex_00xx_0.dds` |
| `_PLANE.blend` | 36 | `TEXTURES/PC_TEX` (23) | `plane_tex/*` |
| `QuickclawPrint.blend` | 5 | `TEXTURES/PC_TEX` (2), `CHARACTERS/Textures` (2) | `//../../../../Desktop/` |
| `QuickclawPrint (2).blend` | 5 | same as above | same |
| `CHARACTERS/Pitfall_Characters.blend` | 79 | `Textures/<character>/*` (72, its own child dir) | — |
| `RIG/center.blend` | 37 | `../CHARACTERS/Textures/*` (34) | — |
| `RIG/character_rigs.blend` | 35 | `../CHARACTERS/Textures/*` (34) | — |
| `RIG/character_rigs1.blend` | 38 | `../CHARACTERS/Textures/*` (34) | 4 x `DATA FILES/Blender/_TUTS/Chair Tut/...` |
| `RIG/monky.blend` | 8 | — | `NewRIPS/_NinjaRipper/*` (6) |
| `old_assets.blend` | 124 | — | `../RIPPC`, `../RIP`, `RIP/_NinjaRipper` |
| `_RENDERS/pitfall_cake.blend` | 15 | — | `../../RIP/_NinjaRipper`, `../Desktop`, `../My Documents` |

Two things follow.

**A. The dead references are dead for a settled reason.** Every `.blend` contains
`//../../../../Desktop/`, and the absolute forms read
`D:\Nick Documents\Desktop\PITFALL\TEXTURES\PC_TEX\...`. These files were authored
on a machine where the collection sat at `D:\Nick Documents\Desktop\PITFALL\`; it now
sits at `C:\Users\Nick\Downloads\Sort\PITFALL\`. The *relative* entries were
repaired at some point; the *absolute* ones never were. Every rip folder
(`RIPPC`, `PITFALLIMPORT`, `NewRIPS/_NinjaRipper`, `RIP/_NinjaRipper`) is **absent
from the collection entirely** — so `AllPitfallAssets.blend`'s 69 largest texture
references were never going to resolve here, and that is a collection gap, not a
path bug.

**B. The live graph pins seven items into a fixed relative arrangement.** To lose
nothing:

```
<level>
├── AllPitfallAssets.blend      ─┐
├── QuickclawPrint.blend        │ need TEXTURES\ and CHARACTERS\ as siblings
├── QuickclawPrint (2).blend    │ at their own level
├── _PLANE.blend               ─┘
├── TEXTURES\
├── CHARACTERS\          ← RIG\*.blend reach it as "..\CHARACTERS\Textures\"
└── RIG\                 ← must stay a sibling of CHARACTERS\
```

Move any one of these out of that arrangement and working links break. They are
recoverable in Blender (repoint one folder), but that is a Blender session per file
and it is avoidable for free. **Any layout must keep these seven together.**

## 4. Complete inventory

Every top-level entry, and every entry one level below it. That covers the tree
exhaustively; 103,879 individual asset names are not listed because they are the
game's own asset names, already enumerated in `artifacts/research/*.json`.

Size is MB. "Files" is recursive and includes the `files.list` in each category.

### 4.1 Directories at the root

| Directory | Files | MB | What it actually is |
| --- | ---: | ---: | --- |
| `_PITFALL` | 77,427 | 23,753 | Grab-bag: disc images, other editions, prototypes, other franchise titles, plus two full duplicate trees |
| `Extracted` | 6,032 | 1,561 | Third-party **decoded output** (PNG/WAV/MPG/MP4) |
| `PC` | 18,396 | 969 | The target platform's extracted game tree — the most important folder here |
| `_PROGRAMS` | 76 | 254 | Third-party binaries: extractors, rippers, emulator, plugins |
| `RIG` | 83 | 112 | Fan-authored FBX/OBJ rigs and Blender projects |
| `TEXTURES` | 1,697 | 66 | Decoded PNGs in the game's own semantic folders (`PC_TEX/WOOD/BOARDS`, `…/ITEMS`) |
| `_RENDERS` | 35 | 65 | Fan renders, screenshots, `p.txt` cheat/control notes |
| `CHARACTERS` | 82 | 19 | Per-character PNG/PSD texture sets + one Blender project |
| `Pitfall Design Docs` | 10 | 18 | Six DOCX design docs, two FLV, one PDF, one DOC |
| `q` | 18 | 1 | Nine Blender importer scripts + worked Quickclaw example |
| `Pitfall PC Research` | 4 | <1 | **This project's own origin docs** — see §4.3 |

### 4.2 Loose files at the root (21)

| File | MB | Disposition |
| --- | ---: | --- |
| `AllPitfallAssets.blend` | 147.8 | In the pinned link set (§3). Fan library, not game truth. |
| `old_assets.blend` | 251.8 | Fan library. All 124 links dead. |
| `_PLANE.blend` | 22.2 | In the pinned link set. |
| `QuickclawPrint (2).blend` | 9.8 | In the pinned link set. |
| `QuickclawPrint.blend` | 1.4 | In the pinned link set. Smaller predecessor of the above. |
| `PITFALL.zip` | 194.7 | **Measured 2026-10-05: 1,891 entries, and it is not game data.** It is the *authored 3D* half of the collection archived — 1,770 PNG, 111 extensionless, 4 `.blend`, 2 `.gif`, 2 `.psd`, 1 `.ico`, 1 `.indd`. Top entry is `AllPitfallAssets.blend` at 154,976,296 bytes, **byte-size-identical to the loose root copy**, followed by `CHARACTERS/Pitfall_Characters.blend` and `CHARACTERS/Textures/<character>/*.png` + `.psd` with NORMAL/METALLIC/ROUGHNESS maps. It belongs with the Blender group and is a *fourth* copy of two `.blend` files. |
| `Pitfall The Lost Expedition Official Strategy Guide.pdf` | 68.1 | Text source: level walkthroughs, puzzle solutions. |
| `Pitfall TLE Textures.zip` | 66.5 | **1,704 entries = 1,703 textures + the ZIP's own folder entry.** Decoded PNGs of `textures.arc`. This is the arithmetic behind the "1,704 vs 1,703" texture discrepancy, and it is not a discrepancy at all. Names carry spaces: `0_jm_rain splasha.png`. |
| `DXT1TexuresArc.rar` | 12.0 | **Present twice** — root and `Extracted\`. Decoded `textures.arc`. |
| `Demo_loading_screens.zip` | 3.2 | **37 entries, and they are `.dds` + `.png` pairs** — `a05`, `a28`, `a29`, … So this is a small DDS corpus for [`dds.md`](formats/dds.md), not the minor UI clutter it first looked like. |
| `PTLE_Clear_UI_Graphics_Mod.zip` | <0.01 | 3 entries: `PTLE/`, `PTLE/GPH.txt` (**0 bytes**), `PTLE/metadata.json` (**1,861 bytes, never read**). Per `New Text Document.txt` it is a *Dolphin* graphics mod dropped into `Documents\Dolphin Emulator\Load\GraphicMods`. So `metadata.json` is a machine-readable **graphics-mod manifest** — the closest existing example to a `.TNT` recipe, and it is in the collection unopened. |
| `font_pitfall_harry_s24_p0.png` | 0.03 | Decoded in-game font atlas. Useful for UI/text scaling work. |
| `Pogostick.obj` | 0.04 | OBJ of the pogo stick. Same source as `RIG\OBJ\`. |
| `Pitfall-Regular.vfc` | 0.36 | FontLab Compact binary working-font project, not a Valve font cache. Contains named glyph records; exact correspondence to the game font remains unverified. See [font reconstruction research](FONT-RECONSTRUCTION-RESEARCH.md). |
| `LevelsPC.py` | 0.01 | Level-geometry hypothesis script. See `q\`. |
| `ObjectScriptV0.txt` | 0.01 | Model importer v0. `.txt` suffix, Python source. Duplicate of `_PITFALL\ObjectScriptV0.txt`. |
| `todo.txt` | <0.01 | Five fan bug/wishlist notes. Design colour, no format value. |
| `pit.txt` | <0.01 | **Genuinely valuable prose.** Cut features, dev history, original story, dev Q&A. Names removed mechanics and the title history. |
| `New Text Document.txt` | <0.01 | GameCube Action Replay codes + a Dolphin graphics-mod note. Console-only. |

### 4.3 `Pitfall PC Research\` — the origin of this project

`README.md` (2026-09-26) and `PLAN.md` in that folder are the first-pass research
and the original M0–M6 plan that became Gizmo86. `quickclaw_body.dds` +
`quickclaw_body.png` are a reference decode of one TXFL texture.

**These two documents predate and overlap `docs/` in this repo.** `README.md` has
one claim already superseded here: it reports the ARC writer producing an
18,634-byte `fonts.arc` that its own extractor rejects. `docs/formats/arc.md` now
records a working writer. `PLAN.md`'s `.ptlemod` proposal was superseded by `.TNT`.
Treat these as historical input, not current truth — and `AGENTS.md` says research
belongs in `docs/`, so the durable parts should be copied in rather than left here.

### 4.4 `PC\` — the target tree (move intact)

| Category | Files | MB | Note |
| --- | ---: | ---: | --- |
| `datasets` | 267 | 484.8 | Largest. Section-labelled containers. |
| `models` | 1,798 | 225.9 | `harrymodel`, `quickclaw`. Stage 4. |
| `WAV` | 2,062 | 134.3 | Already-decoded audio, *inside* the game tree. |
| `samples` | 2,085 | 38.6 | Encoded audio. Stage 3. |
| `textures` | 1,704 | 37.6 | `TXFL`. Already fully proven against `textures.arc`. |
| `animatio` | 1,519 | 31.3 | Stage 5. |
| `levels` | 91 | 12.2 | `files.list` = 90 names, 27 of them developer names. |
| `scripts` | 3,585 | 1.3 | Binary bytecode, **not** text. |
| `quickdat` | 73 | 0.9 | 72-name subsystem index. |
| `characte` | 269 | 0.8 | |
| `sounds` | 1,814 | 0.3 | Definitions, not waveforms. |
| `shaders` | 2,401 | 0.3 | |
| `particle` | 651 | 0.2 | |
| `Magic Numbers.txt` | 1 | <0.01 | `GC → LFXT`, `PC → TXFL`. Confirms the byte-order/platform note. |

Every category carries a `files.list` (15 in total). These are the free semantic
indexes; `quickdat\files.list` is already recorded as a Stage 5 labelling
vocabulary.

### 4.5 `_PITFALL\` (23,753 MB — 80% of the collection)

| Subfolder | Files | MB | What it is |
| --- | ---: | ---: | --- |
| `_ISO` | 1,210 | 18,191 | Disc images. See below. |
| `Pitfall Hacking Software` | 35,450 | 2,554 | The community extraction dump. |
| `Extracted` | 6,032 | 1,599 | **Byte-identical duplicate** of root `Extracted\` (§2). |
| `GC` | 16,337 | 1,011 | GameCube extracted tree — 16 categories, same names as PC. |
| `PC` | 18,396 | 969 | **Byte-identical duplicate** of root `PC\` (§2). |

`_ISO` in detail:

| Image | Files | MB | Relevance |
| --- | ---: | ---: | --- |
| `wii\` | 200 | 3,198 | `DATA\` + `UPDATE\`. Big-endian comparison source. |
| `Pitfall - The Big Adventure (Europe)` | 2 | 5,456 | **A different game entirely.** Pitched as a WiiWare title. Near-zero value to Gizmo86; 5.5 GB of it. |
| `Pitfall - The Lost Expedition (USA)(PS2)` | 30 | 2,559 | PS2: byte-reversed magic, `SonyPalette` formats. |
| `Prototypes\` | 941 | 1,982 | Jun/Nov 2003 builds + `Pitfall Demo`. Different content — early cuts. |
| `Pitfall - The Lost Expedition (USA-GC)` | 1 | 1,392 | GC disc. |
| `Pitfall Beyond the Jungle` | 3 | 931 | **A different game entirely.** 1988 Virtual Coast title. |
| `Pitfall - The Lost Expedition (USA)Wii` | 1 | 924 | Wii disc. |
| `gc\` | 25 | 918 | GC disc, unpacked (`files\`, `sys\`). |
| `Pitfall - The Lost Expedition (PC 2004)` | 1 | 825 | **The target disc.** SHA-256 already recorded as `CE9F8027…`. |
| `Pitfall GBA` | 6 | 6 | Handheld. Different engine era. |

`Pitfall Hacking Software` in detail:

| Subfolder | Files | MB | What it is |
| --- | ---: | ---: | --- |
| `Pitfall Data\` | 35,096 | 2,070 | Extraction dump, 21 categories + `list.txt` + `DATA\` (16,294 files) + `DATA_EXT\` |
| `Other Data\` | 313 | 392 | Mixed |
| `quickbms\` | 10 | 37 | QuickBMS + **`maxis_ind.bms`** and **`sims2_arc.bms`** |
| `Rippers\` | 17 | 31 | ninjaripper, 3DRipperDX, Noesis, MFAudio, PSound, brresviewer, Scarlet + DLLs/PDBs |
| `TexConvert.exe` | 1 | 14 | Helco's texture converter, older build |
| `ind_parse\` | 11 | 9 | README-advertised `index.ind` / single-ARC extractor |
| `Pitfall-master.zip` | 1 | <0.01 | 8 members only |
| `PitfallTLE_US_GC.dmw` | 1 | <0.01 | Dolphin cheat codes, GC |

**`maxis_ind.bms` is the significant find.** QuickBMS scripts are *authored
knowledge* of a binary layout — the script text states field offsets, types and
conditions explicitly, which is a different and stronger kind of evidence than a
reverse-engineered importer that only produces output. `sims2_arc.bms` suggests the
ARC container descends from a Maxis/Sims 2 archive. Neither has been read yet.

### 4.6 `Extracted\` (1,561 MB) — third-party decoded output

| Subfolder | Files | MB | What it is |
| --- | ---: | ---: | --- |
| `q698zc\` | 2,167 | 593 | `audiostreams [final wav]` + `i_sample [final wav]`. Decoded audio, source unnamed. |
| `GC audiostr\` | 69 | 468 | GameCube audio streams decoded to WAV. |
| `Movies\` | 6 | 282 | The only real decoded cutscenes in the collection. |
| `GC samples\` | 2,085 | 137 | GameCube samples decoded to WAV. |
| `PC Textures\` | 1,703 | 66 | `textures.arc` decoded to PNG. |
| `png.zip` | 1 | 41 | Another copy of a PNG set. |
| `DXT1TexuresArc.rar` | 1 | 12 | **Duplicate** of the root RAR. |

### 4.7 `_PROGRAMS\` (254 MB) — third-party binaries

| Item | MB | Note |
| --- | ---: | --- |
| `Pitfall Press Kit ISO\` + `Pitfall Press Kit\` | 236 | Marketing art and logos. Reference imagery only. |
| `dolphin-x86-4.0.2.exe` | 9.3 | GameCube/Wii emulator. Needed to rip console formats. |
| `vgmstream-win.zip` | 5.0 | 18 members incl. `test.exe`. Licence review pending. |
| `foo_input_vgmstream.fb2k-component` | 3.4 | foobar2000 component wrapper. |
| `ninjaripper1.7.1_with_new_script.7z` | 3.1 | Model ripper. |
| `3DRipperDXSetup.1.8.2.exe` | 2.0 | Model ripper. |
| `PitfallARCTool_v1.0\` | 1.8 | .NET 5; needs `DOTNET_ROLL_FORWARD=Major`. Our ARC writer supersedes it. |
| `Gizmod\` (4 files) + `Randomizer.asi` | 0.3 | Plugin ABI evidence. See EXTERNAL-REFERENCES §4. |
| `ARC\` | 0.1 | |
| `io_import_rip-2-8(.zip)` | <0.01 | Blender RIP importer source. |

### 4.8 `RIG\`, `CHARACTERS\`, `_RENDERS\`, `TEXTURES\`, `q\`

- `RIG\` — `center.blend`, `character_rigs.blend`, `character_rigs1.blend`, `monky.blend`;
  `Rigs\` 14 `*_rig.fbx` (one per character, incl. `harry_rig`, `nicole1_rig`,
  `stclaire_rig`); `Anim\` 6 FBX (`walk`, `running`, `T-Pose`, `f_idle`, …) plus
  `unused\`; `OBJ\` 14 `*.obj`; `centerfold*.png` ×3.
- `CHARACTERS\` — `Pitfall_Characters.blend`; `Textures\` 81 files in 22 per-character
  folders (`Harry`, `Nicole`, `Quickclaw`, `Pusca`, `Native`, `StClaire`, …).
- `TEXTURES\` — `PC_TEX\` 1,454 PNGs in 83 **game-semantic** folders (`WOOD/BOARDS`,
  `ITEMS`, `CHARACTERS/Quickclaw`, `VEHICLE`); `sort\` 227; `HarryLoadRun\` 14;
  `Pitfall_Harry.ico`.
- `_RENDERS\` — 34 PNG/JPG renders plus `pitfall_cake.blend`, `cheats.png`,
  `pitfall_font.png`, `p.txt`.
- `q\` — `working_v1..v6.py`, `Pitfall Import Model.py`, `ObjectScriptV1.3.1.txt`,
  `ObjectScriptV2_UV.py`, `rig test 1.txt`, `quickclaw` ×4 (binary), `quickclaw_rig`,
  `quickclaw_body.png`, `quickclaw_head.png`.

**`TEXTURES\PC_TEX\`'s 83 semantic folders are a free asset taxonomy** the game does
not otherwise expose — `levels.arc` entry names are 2–4 char codes and
`index.ind` carries only a CRC. This is the closest thing to a categorised asset
list in the collection, and it is already partly cross-referenced from the Blender
library. Not yet mined.

## 5. The four unexamined leads, examined 2026-10-05

The § 8 list below was written before these were read. All four have now been
measured, and three of the answers change the proposed layout.

### 5.1 `quickbms\maxis_ind.bms` and `sims2_arc.bms` — read, and split verdict

Full comparison, including two retracted hypotheses of mine, is in
[`formats/bms-scripts.md`](formats/bms-scripts.md). In short:

- `maxis_ind.bms` **confirms five** things this repository derived by measurement:
  the `pairTableDwords = 2 × categoryCount` divisor, the name/section pair table,
  **8-character archive-name truncation**, the **two-separate-blocks** entry layout
  (CRC run then offset/size run, *not* interleaved — the finding `index.md` calls
  its hardest-won), and the use of `storedCrc` in hex as an output filename.
- `sims2_arc.bms` **confirms the entry record layout field for field** against
  `fonts.arc`, with measured record sizes landing exactly on this repository's
  `21 + name.Length` prediction — and **contradicts the header**, because it assumes
  a 12-byte header where this engine has 4. Run against a Pitfall archive it would
  take its Sims-2 branch and produce wrong names.

Neither has ever been run against this engine. They are the strongest external
corroboration the collection holds, and one of them misdescribes the header.

### 5.2 `PITFALL.zip` is not game data — it is the authored-3D half, archived

1,891 entries: **1,770 PNG, 111 extensionless, 4 `.blend`, 2 `.gif`, 2 `.psd`, 1
`.ico`, 1 `.indd`.** Root entry `AllPitfallAssets.blend` at 154,976,296 bytes, the
same byte size as the loose copy. Then `CHARACTERS/Pitfall_Characters.blend` and
`CHARACTERS/Textures/<character>/` with PNG *and* PSD sources plus NORMAL /
METALLIC / ROUGHNESS maps.

So it is a **fourth copy** of two `.blend` files plus the character texture sources,
and it groups with `06`, not with game data. Two of its members are `.psd` and one is
`.indd` — the only layered/source artwork anywhere in the collection.

### 5.3 `TEXTURES\PC_TEX\` — 15 semantic categories, and `Pitfall Data\list.txt` — 32,670 developer names

Two separate free taxonomies, both previously unmined.

**`PC_TEX\` is 15 top-level folders over 1,454 PNGs** (the "83 folders" in § 4.8 counts
every level):

| Folder | Files | Sub | | Folder | Files | Sub |
| --- | ---: | ---: | --- | --- | ---: | ---: |
| `GROUND` | 484 | 10 | | `STATUES` | 70 | 0 |
| `MASK` | 161 | 2 | | `EFFECT` | 65 | 0 |
| `VEGETATION` | 146 | 0 | | `WOOD` | 61 | 5 |
| `UI` | 102 | 3 | | `WATER` | 56 | 0 |
| `OBJECTS` | 98 | 6 | | `VEHICLE` | 43 | 0 |
| `CHARACTERS` | 75 | 22 | | `SKY` | 35 | 4 |
| | | | | `ANIMALS` | 30 | 0 |
| | | | | `ITEMS` | 14 | 0 |
| | | | | `LAVA` | 14 | 0 |

The game exposes no category information anywhere else: `levels.arc` entry names are
2–4 character codes, and `index.ind` carries only a CRC. This is the only
human-meaningful grouping of the asset set that exists.

**`Pitfall Data\list.txt` is 32,670 lines of `\Data\<name>` and is a developer's
own build list, not the retail set.** It is twice the size of the install's 16,326
entries and its names are *people*: `0-alan`, `0-andy`, `0-beasties`, `0-brad`,
`0-bunn`, `0-derek`, `0-evan`, `0-geoff`, each with `_00000001`, `_00000002`, …
numbered variants. Extension census: `.dat` 6,170, `.vag` 2,086, **`.txf` 1,703** —
exactly `textures.arc`'s count — `.sdb` 692, `.nfc` 571, `.har` 401, `.pf_` 315,
`.boo` 255.

This is a **richer naming source than `files.list`**, it is untruncated, and the
`_0000000N` suffixes mark alternates the retail disc does not ship. It has never
been read.

### 5.4 `Extracted\q698zc\` is decoded audio with real names — and two count gaps

| Subfolder | Files | MB | Names |
| --- | ---: | ---: | --- |
| `audiostreams [final wav]` | **67** | 451.1 | `10_harry_030.wav`, `b05 native admit mx.wav`, `interior ruins ambient.wav` |
| `i_sample [final wav]` | **2,100** | 142.0 | `01-squishy.wav`, `02_bitten_01.wav`, `02_bitten_03 alt.wav` |

**Zero CRC-shaped filenames** — so these are decoded *by real asset name*, not
through `index.ind`. Whoever produced them had a name mapping. That makes this the
collection's only **named decoded-audio reference corpus**, which is what Stage 3
audio work actually needs.

Two count gaps, both checkable and both worth recording rather than assuming:

- `audiostreams [final wav]` holds **67** files against `audiostr.arc`'s **68**
  entries. One is missing.
- `i_sample [final wav]` holds **2,100** files against `samples.arc`'s **2,084**.
  Sixteen *extra*.

Neither gap is explained. The 16 extra could be alternates (`… alt`) that no archive
entry names; the 1 missing could be the empty or 0-byte entry.

### 5.5 Also new: `Other Data\modeldata_raw` is 369.6 MB in 8 files

`_PITFALL\Pitfall Hacking Software\Other Data\` holds exactly two things:
`modeldata_raw` (**8 files, 369.6 MB**) and `Pitfall Harry sounds` (305 files,
22.8 MB). An 8-file, 370 MB raw model dump is the single largest unexplored lead for
Stage 4/5 in the whole collection, and nothing in `docs/` mentions it.

## 6. Layout — proposed, approved, and **executed 2026-10-05**

Grouped by **what a thing is for**, not by what it is. Nothing was deleted; `PC\` and
`Extracted\` moved as whole trees.

```
PITFALL/
├── 01-target-platform-data/          the bytes Gizmo86 actually decodes
│   ├── pc-extracted/                 <- PC\            18,396 files   969 MB
│   └── pc-disc-image/                <- _ISO\(PC 2004)\…iso  (PITFALL.zip moved out — §5.2)
│
├── 02-other-editions/                cross-platform format comparison only
│   ├── gamecube/                     <- _PITFALL\GC\, _ISO\gc\, _ISO\(USA-GC)\
│   ├── wii/                          <- _ISO\wii\, _ISO\(USA)Wii\
│   ├── playstation-2/                <- _ISO\(USA)(PS2)\
│   ├── gameboy-advance/              <- _ISO\Pitfall GBA\
│   └── prototypes-and-prehistory/    <- _ISO\Prototypes\
│
├── 03-third-party-decoded/           goldens to check OUR codecs against
│   ├── textures/                     <- TEXTURES\PC_TEX\, Extracted\PC Textures\,
│   │                                     Pitfall TLE Textures.zip, DXT1TexuresArc.rar
│   ├── audio/                        <- Extracted\q698zc\ (§5.4: NAMED, 67 + 2,100),
│   │                                     Extracted\GC samples\, Extracted\GC audiostr\
│   ├── movies/                       <- Extracted\Movies\
│   └── dds-samples/                  <- Demo_loading_screens.zip  (37 .dds+.png pairs, §4.2)
│
├── 04-format-research/               hypotheses — inputs, never evidence
│   ├── blender-importers/            <- q\, LevelsPC.py, ObjectScriptV0.txt
│   ├── quickbms-scripts/             <- _PITFALL\…\quickbms\   (READ — §5.1, formats/bms-scripts.md)
│   ├── extraction-dump/              <- _PITFALL\…\Pitfall Data\  incl. list.txt (§5.3)
│   ├── raw-model-dumps/              <- _PITFALL\…\Other Data\modeldata_raw\  (§5.5, 370 MB)
│   └── prior-notes/                  <- Pitfall PC Research\, PC\Magic Numbers.txt,
│                                         todo.txt, pit.txt, New Text Document.txt
│
├── 05-third-party-tools/             never run without licence review
│   ├── archive/                      <- _PROGRAMS\ARC\, PitfallARCTool_v1.0\,
│   │                                     ind_parse\, Pitfall-master.zip
│   ├── texture/                      <- TexConvert.exe
│   ├── audio/                        <- vgmstream-win.zip, foo_input_…,
│   │                                     MFAudiov11.zip, PSound201.zip
│   ├── model-ripping/                <- Rippers\, ninjaripper, 3DRipperDX, noesis,
│   │                                     ScarletConvert, io_import_rip-2-8
│   ├── emulator/                     <- dolphin-x86-4.0.2.exe
│   └── game-plugins/                 <- _PROGRAMS\Gizmod\, Randomizer.asi,
│                                         PitfallTLE_US_GC.dmw
│
├── 06-blender-and-linked-textures/   §3 pinned set — these seven move TOGETHER
│   ├── AllPitfallAssets.blend  QuickclawPrint.blend  QuickclawPrint (2).blend
│   ├── _PLANE.blend
│   ├── PITFALL.zip                    <- §5.2: 1,891 entries, the ARCHIVED form of this
│   │                                     same authored set + the only .psd/.indd sources
│   ├── TEXTURES\                   <- keeps //TEXTURES\PC_TEX links alive
│   ├── CHARACTERS\                 <- keeps //CHARACTERS\Textures + RIG's ..\CHARACTERS
│   └── RIG\                        <- must stay a sibling of CHARACTERS\
│
├── 07-reference-renders/            <- _RENDERS\, Pogostick.obj, Pitfall-Regular.vfc,
│                                       font_pitfall_harry_s24_p0.png
│
├── 08-documentation/                <- Pitfall Design Docs\, strategy guide PDF
│
└── 99-duplicates-preserved/         kept, never deleted (§2)
    ├── PC-mirror-of-01/             <- _PITFALL\PC\
    └── Extracted-mirror-of-03/      <- _PITFALL\Extracted\
```

Two rules the layout encodes:

- **Game data never mixes with anything else.** `01` holds only the target
  platform's bytes. Decoded output, tools and fan art are all elsewhere, so a
  question like "is this our byte or a third party's decode?" is answered by the
  path.
- **Nothing that claims to be a decoded asset sits next to the asset it decodes.**
  `PC\textures\` (extensionless `TXFL`) and `Extracted\PC Textures\` (PNG) are 1,561
  files apart in one folder today and become 3 folders apart.

Three corrections to the first draft of this layout, all from § 5:

- **`PITFALL.zip` moved out of `01`** into `06`. It is not the PC disc and not game
  data; it is a zip of the authored 3D set plus the only layered (`.psd`) sources.
- **`Demo_loading_screens.zip` moved out of `07`** into its own `03/dds-samples/`. It
  is 37 `.dds` + `.png` pairs, i.e. a DDS corpus, not fan art.
- **`PTLE_Clear_UI_Graphics_Mod.zip` moved out of `08`** into `05/game-plugins/`. Its
  `metadata.json` is a machine-readable graphics-mod manifest, so it belongs with
  the other runtime-mod artefacts rather than with documentation.

### Known consequences of this layout

1. **The 7 pinned items in `06` must not be split further.** Verified requirement, §3.
2. **7.4 GB is `_ISO` images, of which ~6.4 GB is Big Adventure + Beyond the Jungle** —
   two games that are not Pitfall: The Lost Expedition. Lowest-value bytes in the
   collection by a wide margin. Still not deleted.
3. `06` is not alphabetically or thematically tidy — `TEXTURES\` and a 195 MB zip sit
   with `.blend` files because that is what preserves the link graph and keeps the
   authored set together. Deliberate; noted so a future session does not "tidy" it.
4. **`PC\WAV\` stayed inside `01`, not in `03`.** It is decoded audio sitting in the
   game tree, so it is the one place the two rules collide. Kept with the tree it
   came from, because `index.md` § "What the CRC field is" uses its CRC-shaped
   filenames as evidence and splitting it would separate that evidence from its
   archive. It is now at `01-target-platform-data\pc-extracted\WAV\`.
5. **`TEXTURES\` is in `06`, not `03\textures\` — this corrects a double-listing in the
   first draft of this layout**, which put it in both. Only `TEXTURES\PC_TEX` is
   actually linked (`//TEXTURES/PC_TEX/…`, 51 references across three `.blend`
   files), but keeping the whole folder with the blends is simpler to keep working
   than to split on a link-by-link basis, and the folder name `06-blender-and-linked-textures`
   says why it is there. `03\textures\` therefore holds only the *decoded* sets.

### Execution record — what was actually done

Applied 2026-10-05 after explicit approval. Method: a generated manifest of 45
destination rules covering 78 source entries, validated before anything moved.

| Gate | Result |
| --- | --- |
| every source exists, none nested in another | 78 entries, **0 problems** |
| every one of the 103,879 files mapped | **0 unmapped** |
| no two files to the same destination (case-insensitive) | **3 collisions found**, all resolved by hashing the pair and separating by origin (§ 2.1) |
| no destination inside a directory being moved | **0** |
| no destination already existing | **0** |
| move operations | **78 attempted, 78 succeeded, 0 failed** |
| file count | 103,879 → 103,879 (**delta 0**) |
| total bytes | 29,588,248,623 → 29,588,248,623 (**delta 0**) |
| extension census after | identical to before — 65,150 extensionless, 15,505 `.wav`, 6,180 `.dat`, 5,216 `.png`, 2,104 `.vag`, 1,735 `.txf` |
| duplicate pair re-tested at new paths | `01\pc-extracted` vs `99\PC-mirror-of-01`: 18,396 files, 0 only-in-A, 0 only-in-B, 0 size diffs, **500 of 500 SHA-256 identical** |
| Blender link graph re-checked after the move | all 8 pinned paths **present** — 5 `.blend` files, `TEXTURES\PC_TEX`, `CHARACTERS\Textures`, `RIG` |

**One defect occurred and was corrected.** The apply step moved each *directory*
source as `destination\leafName`, so 25 destinations came out one level deeper than
the manifest specified — `01-target-platform-data\pc-extracted\PC\` rather than
`01-target-platform-data\pc-extracted\`. No data was at risk (count and bytes were
identical throughout) and the link graph was unaffected, but the layout was wrong.
A second explicit pass lifted each single-child directory out, renamed it to the
destination, and re-verified count, bytes and the link graph. Only the 25
single-directory destinations were touched; `05\archive` (4 children),
`05\model-ripping` (9), `06` (9), `07\press-kit` (2) and `04\prior-notes` (4) were
correctly left alone because a single-child rule would have been wrong there.

Final shape: **9 top-level groups, 103,879 files, 29,588,248,623 bytes**, 7 empty
directories pruned, nothing deleted.

## What is still unexamined

§ 5 closed the first four items on this list. What remains, in value order:

1. **`Other Data\modeldata_raw\` — 8 files, 369.6 MB, never opened.** The largest
   unexplored lead in the collection and the most directly relevant to Stage 4/5.
2. **`PTLE_Clear_UI_Graphics_Mod.zip` → `metadata.json`, 1,861 bytes, never read.** A
   graphics-mod manifest in a documented third-party format.
3. **`Pitfall Data\list.txt`'s 32,670 names cross-referenced against the install's
   16,326 entries** — would quantify what a developer build held that retail does not.
4. **`PC_TEX\`'s 15 categories × `textures.arc` entry names** — would turn a fan
   folder tree into a usable asset taxonomy.
5. **`q698zc`'s two count gaps**: 67 decoded audiostreams vs 68 entries, and 2,100
   decoded samples vs 2,084 entries.
6. **A full 24,428-file hash pass** to upgrade § 2 from sampled to exhaustive.

No roadmap stage moves, no gate changes, and no existing research claim is revised
by this document. It adds inventory, one duplicate measurement, one link-graph
measurement, the examination of four previously-unread leads, and a proposal. The
format-level results went to their own documents: `arc.md` (a `storedTimestamp`
resolution and the payload-preamble table) and `formats/bms-scripts.md` (new).

**The reorganisation was then approved and executed** — see § 6 "Execution record".
Three of the six items below are now the shortest remaining path to new knowledge:

1. **`04-format-research\raw-model-dumps\` — 8 files, 369.6 MB, never opened.** The
   largest unexplored lead in the collection and the most directly relevant to
   Stage 4/5.
2. **`05-third-party-tools\game-plugins\loose\PTLE_Clear_UI_Graphics_Mod.zip` →
   `metadata.json`, 1,861 bytes, never read.** A graphics-mod manifest in a
   documented third-party format.
3. **`04-format-research\extraction-dump\list.txt`'s 32,670 names cross-referenced
   against the install's 16,326 entries** — would quantify what a developer build
   held that retail does not.
4. **`06-blender-and-linked-textures\TEXTURES\PC_TEX\`'s 15 categories ×
   `textures.arc` entry names** — would turn a fan folder tree into a usable asset
   taxonomy.
5. **`q698zc`'s two count gaps**: 67 decoded audiostreams vs 68 entries, and 2,100
   decoded samples vs 2,084 entries.
6. **A full 24,428-file hash pass** to upgrade § 2 from sampled to exhaustive.



