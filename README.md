# Gizmo 86

Pitfall - The Lost Expedition Toolkit

Windows desktop release, with a portable core, for exploring and eventually modding the PC edition of *Pitfall: The Lost Expedition*.

## Current state

Stage 1 is a Windows x64 browser and exporter. Choose the installed game folder or its `Game/data` folder to browse 16 ARC containers and four standalone images. Texture previews cover the four supported PC TXFL formats. Other archive assets can be inspected and exported as original bytes; decoded model, animation, audio and video viewers are future stages.

The desktop now includes archive search, selected/archive/catalog export, optional PNG/DDS, progress/cancellation, and Preview/Metadata/Hex/Text tabs. SHA-256 covers the complete selected payload; hex and genuine UTF-8 text show a bounded 4 KiB prefix. Export creates a fresh folder and stages its content before publishing. Existing output files are never overwritten by the catalog exporter.

Catalog export covers 16,322 ARC entries plus four standalone images (16,326 source assets). Earlier inventory identified 2,137 other data files (`.geb`, `.dee`, `.smo`, `index.ind`, `.ico`) outside this coverage. Their roles must be established by format evidence rather than inferred from extensions.

`.TNT` build/read code exists, but there is no installer or accepted in-game replacement workflow. The installed game remains untouched. V1 prioritizes complete reading, linked previews and usable exports, including 3D/animation. Texture editing and other modding move to V2 or later; modern graphics settings are a separate deferred milestone. See [the roadmap](docs/ROADMAP.md) and [collection research](docs/COLLECTION-RESEARCH.md). Stage 1 evidence and before/after findings are in [the report](docs/STAGE1-REPORT.md).

### Run the Windows release

Open `artifacts/publish/Desktop/win-x64/Gizmo86.Desktop.exe`. It is a self-contained build; a separate .NET runtime is not required. It is generated output and is not committed to Git. The CLI is `artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe`. The CLI can also script the running app with `control status`, `control validate`, `control apply`, `control launch`, and `control stop`; see [Gizmo control CLI](docs/GIZMO-CONTROL-CLI.md) for the JSON format.

Rebuild both from source with `./scripts/publish.ps1 -Target All -RuntimeIdentifier win-x64` using the SDK pinned in `global.json`. Only Windows x64 is currently verified. ARM64 publishing is available explicitly but untested; Linux/macOS release work is deferred.

The payload is a folder rather than one executable, and there is exactly one of it: `<name>/<rid>/`, republished in place, so the local build is always the current one. Republishing rewrites only the files whose content actually changed, which is why the script does not clear the output folder unless you pass `-Clean`.

The framework assemblies stay flat inside the payload on purpose. A self-contained .NET host resolves assemblies through the paths listed in `<app>.deps.json`, so moving those files into subfolders after publish breaks startup. Publishing a trimmed build instead would cut the file count substantially, but four call sites serialize JSON by reflection (`ExportManifestJson`, `InstallInventory`, `ModManifestJson`, `ModBuildRecipe`) and trimming reports `IL2026` on all of them; that needs source-generated `JsonSerializerContext` types first, so trimming is not enabled.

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
dotnet run --project src/Gizmo86.Desktop
dotnet test Gizmo86.sln
```

### A runnable .exe

Use the Windows release path and publishing script above. Everything under `artifacts/` except `artifacts/research` is regenerated output and can be deleted at any time; the stale Stage 1 build folders that used to sit there are gone. `artifacts/research` is kept because `docs/RESEARCH.md` cites it as the complete collection inventory.

The EXE accepts an optional game-folder argument, for example:
`Gizmo86.Desktop.exe "D:\Games\Pitfall - TLE"`. Without one, use **Choose data folder…**.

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

### Publishing a single-file executable

The desktop app cannot be copied out of `bin\` on its own: Avalonia needs about
35 managed assemblies plus native Skia libraries under `runtimes\`. To get one
portable file, run the publish script:

```powershell
.\scripts\publish.ps1                 # both targets
.\scripts\publish.ps1 -Target Desktop # or Cli
```

It writes to `artifacts\publish\<target>\<runtime-identifier>\` and reports the
executable path and size.

Both target the .NET 10 runtime, and `scripts/publish.ps1` publishes
**self-contained** by default: the runtime is packed inside the single
executable, so the CLI and desktop app run on any supported PC with no separate
.NET install. The script prunes the SkiaSharp and HarfBuzz native `.pdb` symbol
files, which are never loaded at runtime and are larger than the executable.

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
