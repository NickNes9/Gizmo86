# Gizmo 86

Pitfall - The Lost Expedition Toolkit

Cross-platform desktop project for exploring and eventually modding the PC edition of *Pitfall: The Lost Expedition*.

## Current state

The scanner fingerprints a selected PC game installation and lists its `.arc` files without changing them. A read-only archive reader parses the entry table of a `.arc` container, streams single entries, and extracts whole archives (`arc extract`); it is verified against the installed game and an extracted reference tree. A `TXFL` texture codec decodes all four PC formats, exports each one to an 8-bit RGBA PNG (`texture export`, BCL-only, no image library) or an ASCII P3 PPM, and is verified against the loose texture tree's 1,703 `TXFL` files and pixel-parity against the reference converter's PNG. DXT1 encode is verified for round-trip stability and header identity. A CLI and an Avalonia desktop browser use the same core library: pick any folder, browse a recursive file tree, and open an `.arc` to list every entry with its actual name, size, offset, CRC, and a content-sniffed format (TXFL, PNG, or data). The browser is read-only; the game install is not required to browse. `.TNT` is an app-managed mod package: the container, its manifest, a deterministic build and a strict validating reader are implemented, but nothing installs a package, no mod has been applied to a game yet, and the game is not known to read `.TNT` at all. Texture replacement is not accepted yet because the repeatable in-game check on a disposable copy has not run. Reading the game's archives is proven lossless end to end: a whole-game export is every asset the game keeps in its sixteen `.arc` containers — 16,322 entries plus the four files the game keeps behind `.arc` names, 16,326 in all — and `verify` re-reads both sides and compares SHA-256 on every one, with codecs for all four of those files round-tripping byte-exactly. That guarantee covers those files only: `Game\data` also holds 2,137 further files (`.geb` model streams under `Geb\`, `.dee`, `.smo`, `index.ind`, an `.ico` — 338 MB) that are neither exported nor verified, because this repository does not read those containers yet. This project's current focus is reading and exporting the game's assets, not repacking them.

The installed game used for initial research is `D:\Games\Pitfall - TLE`. Game assets are not stored in this repository.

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
dotnet run --project src/Gizmo86.Cli -- verify 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-verify"   # export the whole game, then check every file against the install
dotnet run --project src/Gizmo86.Cli -- package inspect 'C:\path\to\mod.TNT'
dotnet run --project src/Gizmo86.Cli -- package build 'C:\out\mod.TNT' --game 'D:\Games\Pitfall - TLE' --recipe 'C:\path\to\recipe.json'
dotnet run --project src/Gizmo86.Desktop
dotnet test Gizmo86.sln
```

`arc extract` never overwrites an existing output file: it stops at the first
clash, so re-running into the same directory is safe on any platform. On
Windows, a name that ends in a space or dot is truncated by the filesystem; when
that would make two distinct entries land on one file name, extraction refuses
up front (printing the entry names) instead of writing half the archive. On
macOS and Linux the names are written exactly as parsed, and a trailing space or
dot is a separate, valid file name.

`verify` is the command that backs the preservation claim. It exports the whole
game into `--out`, then re-reads the install and the export independently and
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

On macOS or Linux, supply the path to a copied PC installation when running the CLI or desktop app. The editor's platform support is separate from the Windows game's ability to launch on those systems.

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

The equivalent command on macOS or Linux, where PowerShell may not be
installed. The `--self-contained true` matches the script's default:

```bash
dotnet publish src/Gizmo86.Desktop -c Release -r osx-arm64 \
  --self-contained true -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true
```

## Safety and scope

- The scanner is read-only.
- The archive reader is read-only.
- Never write experiments into the user's only installed game copy.
- A `.TNT` file is an app-managed package. The game is not known to load `.TNT` directly, and building one applies nothing.
- See [ROADMAP.md](docs/ROADMAP.md) for the complete staged plan and acceptance gates.

