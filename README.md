# Gizmo 86

Pitfall: The Lost Expedition Toolkit

Gizmo86 is a Windows companion app for exploring, previewing, exporting, and controlling supported parts of the PC edition of *Pitfall: The Lost Expedition*.

## V1 Windows app

The official V1 app is the WinForms application in `src/Gizmo86.Next`. It is packaged as `Gizmo86.exe`; the Avalonia desktop is not included in the V1 release. The app provides game telemetry and controls, speedrun timers, route recording, runtime debug options, and a PC asset browser with thumbnails, 3D model previews, and exports.

The 3D model viewport uses a native Windows OpenGL surface with OpenTK bindings when a hardware driver is available. Models are prepared off the UI thread and uploaded once. Orbit, pan, and zoom update the camera without reopening the archive. The software renderer uses the same viewport resolution during motion and at rest, up to 2,048 pixels per side. Animation, skeleton overlays, and mesh bounds use the software renderer.

Gameplay statistics are observations, not authoritative full-run totals. Jump and strike-state transitions are polled; hit reactions and health changes are sampled. Enemy defeats are counted from dead-flag transitions on recognized combat-enemy types. Scripted/environmental deaths may be included, and short-lived transitions can be missed between scans.

## Download and run

Download the single Windows x64 ZIP from [Gizmo86 GitHub Releases](https://github.com/NickNes9/Gizmo86/releases), extract the complete folder, and run `Gizmo86.exe`. The package includes its .NET runtime. Keep its DLL files beside the executable. Select your PC Pitfall installation and click **Launch Pitfall**. Gizmo applies pending settings and prepares the included display helper before starting the game.

Build the release ZIP on Windows with the SDK pinned in `global.json`:

```powershell
.\scripts\publish-v1.ps1 -Version 1.0.0
```

The build creates one ZIP under `artifacts/releases/`, with a release manifest and SHA-256 list. Packaging does not change the installed game.

Release candidates such as `1.0.2-rc.16` publish directly to their `Desktop`
folder. Pass `-Archive` when you need a ZIP to share a candidate.

The V1 scope and remaining limitations are recorded in [the release plan](docs/GIZMO86-V1-RELEASE-PLAN-2026-11-18.md). Randomized level loading, item randomization/placement, other console editions, and broader gameplay-event telemetry remain later-stage work. See [the roadmap](docs/ROADMAP.md), [the randomizer research](docs/RANDOMIZER-LEVEL-SELECT-RESEARCH.md), and [the statistics research](docs/RUNTIME-GAMEPLAY-STATISTICS.md).

## Archived Stage 1 implementation notes

The detailed asset-browser measurements below describe the original Avalonia Stage 1 implementation and are retained as historical research, not as V1 application instructions.

## Files and asset browser

The desktop uses one filesystem tree for navigation. Open any folder to see its real files and folders; expand folders lazily. Selecting an `.arc` opens its entries in the middle pane, where they can be searched by name or format, listed as details or thumbnails, and previewed on the right. Selecting a loose file shows its detected format, metadata, hash, text/hex inspection and a preview when a supported decoder can read it. The right pane includes Preview, Metadata, Hex and Text views.

Selected asset, archive and catalog export controls remain available, with optional PNG/DDS conversions; **All install files** opens the complete raw inventory/export view. Source files remain read-only and exports go to a separate folder. Folder scans are lazy in the tree; the archive catalog only discovers top-level `.arc` files in the selected folder.

**What it previews, measured 2026-09-30 against the installed PC game** with a
throwaway harness over `Gizmo86.Core` — every game file opened `FileAccess.Read`
with `FileShare.Read`, and nothing under `Game\data` written:

- Discovery reports **20 `.arc` files**: four carrying a note, which are the four
  images the game keeps behind `.arc` names, and sixteen that parse — **15 of
  them holding entries, with `Movies` parsing cleanly and shipping none**. That
  is **16,322 entries** in all.
- One provider ships. It claims `Texture` and `Image` and nothing else, so on
  this install it claims the **1,703 entries of `textures.arc`** and none of the
  other archives' **14,619**.
- All **1,703** textures return an image — a sweep of the whole category at the
  128px thumbnail bound returned `Ready` 1,703 times, in 4.3 s, 4.6 s and 6.4 s
  over three sessions. The four standalone images render too:
  `brush.arc` at 64x64, `Splash.arc` at 512x512, `damp.arc` and `fade.arc` at
  128x128.
- One 512x512 texture (`native_athlete_torso`), five warm runs each, median per
  session: **65.8 ms, 71.0 ms and 79.9 ms** at full size (individual samples
  43.6–90.7 ms — a range, not a figure to quote as a constant) and **5.1 ms,
  6.4 ms and 6.9 ms** at the 128px bound. A full-size preview of a large texture
  is therefore tens of milliseconds, and a thumbnail is single-digit. **A second,
  unreconciled set exists** for the same measurement — 63.9, 38.4 and 37.8 ms
  full-size and 7.8, 4.7 and 4.6 ms at 128px, recorded in `TexturePreviewProvider`
  by commit `430428f` — and neither set was re-measured afterwards; see the
  comment at the top of that file. Judge a regression against the set it was
  measured against.
- Thumbnails are encoded at a **128px** bound and cached **2,048** at a time,
  keyed by archive, entry name and offset, which covers every entry that can
  produce one. Over the whole texture category the encoded PNGs came to
  **28,966,748 bytes** — median 15,391, largest 55,509 — so 2,048 at the median
  is 31,520,768 bytes, about **30 MiB**, and the entire texture category is
  27.6 MiB. The bound is a count of entries because that is what the grid asks
  for. The design estimated 3–6 KB of PNG per entry and about 8 MB for the whole
  category; measured, it is 15 KB at the median, so that estimate was low by
  roughly three and a half times and this measurement is what replaced it.

**Two limits, both about coverage rather than about the UI.**

- **The catalog covers the sixteen archives and the four standalone images.**
  `Game\data` also holds **2,137 files in `Geb\`, `Dee\` and `smo\`** — 2,061
  `.geb`, 68 `.dee`, 6 `.smo`, plus `index.ind` and an `.ico`, 338 MB, counted
  2026-09-30 — that nothing in this repository reads yet. The catalog does not
  list them, and nothing about it should be read as saying the folder is covered.
- **A format with no provider says so instead of failing.** Selecting such an
  entry shows "No preview available" and names the format, with the bytes
  untouched. That is the audio categories (`Samples` 2,084, `Sounds` 1,813,
  `AudioStreams` 68), the 3D ones (`Models` 1,797, `Animations` 1,518,
  `Characters` 268), scripts and shaders (`Scripts` 3,584, `Shaders` 2,404,
  `ParticleTypes` 650), and the remainder (`Datasets` 266, `Levels` 90,
  `QuickDatas` 72, `Binaries` 3, `Fonts` 2): **14,619 of the 16,322 archived
  entries, 89.6%.**

**The desktop app was run against this code on 2026-09-30**, pointed at the
install by a command-line path argument rather than the native folder picker,
and driven through its own accessibility tree. It found three real defects, all
since fixed:

- the preview pane's `HasImage` was never raised, so `IsVisible` was read once
  at bind time and the image stayed collapsed for the life of the window — no
  preview had ever been drawn;
- the thumbnail grid went **grey on scroll** — five bands populated, the next four
  empty with captions and no error — because `ContainerPrepared` and
  `ContainerIndexChanged` fire *during* realization, so a read taken inside one
  misses the band being built. A `LayoutUpdated` net, gated on the range actually
  moving, is the fix, and that generator-event question is now answered by
  observation rather than argument;
- `Splash.arc` and `brush.arc` rendered **upside down**, because both halves of
  the BMP codec reversed the rows on the format's bottom-up rule. Two
  reversals are the identity, so `verify` and every round-trip test stayed green
  throughout. See [docs/formats/arc.md](docs/formats/arc.md).

After the fixes, on the installed game: the catalog loads **16,322** entries;
`textures.arc` lists **1,703**; a 128×128 DXT1 texture draws in the pane; the
grid fills its first screenful with no scrolling and every band stays populated
across the scroll checks, with working set oscillating rather than climbing; and
`Splash.arc` renders right-side up at 512×512. Those figures come from one
archive in one session and are not a budget: `textures.arc` in a maximised
window, 1,703 entries, working set 331–360 MB over nineteen wheel notches and
350–365 MB over a later run of six, against 301 → 370 MB climbing before the
fix. Evidence that the grid is bounded, not a number to design against.

Still not observed: the app on macOS or Linux, and the greyscale Targa files,
whose row order needs an asymmetric still frame captured from the running game —
still.

`gizmo86 verify` remains a read-side guarantee: it says an export is
byte-identical to the install, not that the game plays a rebuilt archive. Nothing
in this slice makes any asset replaceable.

## Build and run

The solution targets .NET 10 (SDK 10.0.401; `global.json` pins the SDK and enables
the Microsoft.Testing.Platform runner that `dotnet test` uses on .NET 10).
Avalonia 12.1.3 is used for the desktop browser.

```powershell
dotnet build Gizmo86.sln
dotnet run --project src/Gizmo86.Cli -- scan 'D:\Games\Pitfall - TLE'
dotnet run --project src/Gizmo86.Cli -- arc list 'D:\Games\Pitfall - TLE\Game\data\fonts.arc'
dotnet run --project src/Gizmo86.Cli -- arc extract 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --out '.\extracted\textures'   # whole archive
dotnet run --project src/Gizmo86.Cli -- arc extract 'D:\Games\Pitfall - TLE\Game\data\fonts.arc' --entry systemfont --out '.\extracted\fonts'   # one entry
dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures'
dotnet run --project src/Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data'
dotnet run --project src/Gizmo86.Cli -- texture info 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body'
dotnet run --project src/Gizmo86.Cli -- texture decode 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body' 'quickclaw_body.rgba' 'quickclaw_body.ppm'
dotnet run --project src/Gizmo86.Cli -- texture export 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body' 'quickclaw_body.png'
dotnet run --project src/Gizmo86.Cli -- texture encode 'quickclaw_body.rgba' 'quickclaw_body.txfl' --name quickclaw_body --width 256 --height 256
dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-export" --formats raw
dotnet run --project src/Gizmo86.Cli -- verify 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-export"   # check the existing export without rewriting it
dotnet run --project src/Gizmo86.Cli -- package inspect 'C:\path\to\mod.TNT'
dotnet run --project src/Gizmo86.Cli -- package build 'C:\out\mod.TNT' --game 'D:\Games\Pitfall - TLE' --recipe 'C:\path\to\recipe.json'
dotnet run --project src/Gizmo86.Next
dotnet test Gizmo86.sln
```

### Generated files

The official app is the self-contained Windows x64 package described above. Build staging and candidate output can be regenerated; preserve the selected package under `artifacts/releases/`, `artifacts/research/`, and `artifacts/workspace-archive/`.

`arc extract` never overwrites an existing output file: it stops at the first
clash, so re-running into the same directory is safe on any platform. On
Windows, a name that ends in a space or dot is truncated by the filesystem; when
that would make two distinct entries land on one file name, extraction refuses
up front (printing the entry names) instead of writing half the archive. On
macOS and Linux the names are written exactly as parsed, and a trailing space or
dot is a separate, valid file name.

`verify` is the command that backs the preservation claim. It reads an existing
export in `--out`, then re-reads the install and the export independently and
compares SHA-256 on every file, so "the export preserved the game" is measured
rather than assumed. A clean run prints one line and exits 0:

```
16,326 files, 16,326 matched, 0 mismatched, 0 missing, 0 extra, 4 non-archive codec round trip(s)
```

Any difference is printed by name with both hashes, and the run exits 1 —
`mismatched` means present and different, `missing` means the install has a file
the export never produced, `extra` means a file in the export with no game file
behind it, and `roundtrip` means the file is preserved byte for byte but the
codec cannot re-encode it. It also decodes and re-encodes the four files the game
keeps behind `.arc` names (`brush.arc`, `Splash.arc`, `damp.arc`, `fade.arc`) so
their codecs are covered by the same command. It only reads the install; a green
run says the export is faithful, not that the game plays a rebuilt archive, and no
asset type is replaceable yet. See
[docs/formats/arc.md](docs/formats/arc.md#verify-preservation-as-a-checked-fact).

The live tests read the game installation and the extracted tree. They skip
automatically when either is missing; point `GIZMO86_FIXTURE_ROOT` and
`GIZMO86_LOOSE_TREE` elsewhere to use a different copy. The archive format is
documented in [docs/formats/arc.md](docs/formats/arc.md), the texture format in
[docs/formats/txfl.md](docs/formats/txfl.md), and the mod package format in
[docs/formats/tnt.md](docs/formats/tnt.md). `package build` writes a file; it
does not apply it to the game.

The portable core is retained for later platform work. Only the Windows x64 release is verified in Stage 1.

### Publishing the official Windows package

The canonical app is `src/Gizmo86.Next`; publish its complete portable folder as one ZIP:

```powershell
.\scripts\publish-v1.ps1 -Version 1.0.0
```

It writes the self-contained Windows x64 ZIP under `artifacts/releases/`, with the app launcher, runtime dependencies, optional display helper, release manifest, checksums, and third-party notices. `scripts/publish.ps1` delegates to the same publisher for compatibility.

macOS/Linux releases are deferred. The active release and verification target is Windows x64.

## Safety and scope

- The scanner is read-only.
- The archive reader is read-only.
- The Game Data tab is read-only: it opens the game's archives for reading and holds no write handle on them.
- Never write experiments into the user's only installed game copy.
- A `.TNT` file is an app-managed package. The game is not known to load `.TNT` directly, and building one applies nothing.
- See [ROADMAP.md](docs/ROADMAP.md) for the complete staged plan and acceptance gates.


## Complete PC inventory (Stage 2)

After choosing the install folder, **All install files** opens global search, original-file/contained-asset metadata, bounded text/hex inspection and selected/all raw export. Recognized formats can still lack usable previews; the existing Game Data view provides the currently implemented texture previews.

The Windows CLI also supports `inventory <install> --search <text>`, `--inspect <exact-id>`, `--json <new-report>`, `--out <new-directory>` and `--verify <existing-export>`. Use [TESTING.md](docs/TESTING.md) for automated checks. Verified coverage and remaining limits: [Stage 2 report](docs/STAGE2-REPORT.md). Format findings: [PC external media](docs/formats/external-media.md).
