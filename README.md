# Gizmo 86

Pitfall - The Lost Expedition Toolkit

Cross-platform desktop project for exploring and eventually modding the PC edition of *Pitfall: The Lost Expedition*.

## Current state

This is the first setup. The scanner fingerprints a selected PC game installation and lists its `.arc` files without changing them. A read-only archive reader parses the entry table of a `.arc` container, streams a single entry, and is verified against the installed game and an extracted reference tree. A `TXFL` texture codec decodes all four PC formats and is verified against the loose texture tree's 1,703 `TXFL` files; DXT1 encode is verified for round-trip stability, header identity, and pixel parity against the reference converter. A CLI and Avalonia desktop shell use the same core library. `.TNT` is an app-managed mod package: the container, its manifest, a deterministic build and a strict validating reader are implemented, but nothing installs a package, no mod has been applied to a game yet, and the game is not known to read `.TNT` at all. Texture replacement is not accepted yet because the repeatable in-game check on a disposable copy has not run.

The installed game used for initial research is `D:\Games\Pitfall - TLE`. Game assets are not stored in this repository.

## Build and run

The scaffold targets .NET 9 because that SDK is installed on the development machine. The roadmap targets .NET 10 LTS before a release. Avalonia 12.1.3 is used for the desktop shell.

```powershell
dotnet build Gizmo86.sln
dotnet run --project src/Gizmo86.Cli -- scan 'D:\Games\Pitfall - TLE'
dotnet run --project src/Gizmo86.Cli -- arc list 'D:\Games\Pitfall - TLE\Game\data\fonts.arc'
dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures'
dotnet run --project src/Gizmo86.Cli -- arc rebuild 'D:\Games\Pitfall - TLE\Game\data'
dotnet run --project src/Gizmo86.Cli -- texture info 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body'
dotnet run --project src/Gizmo86.Cli -- texture decode 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures\quickclaw_body' 'quickclaw_body.rgba' 'quickclaw_body.ppm'
dotnet run --project src/Gizmo86.Cli -- texture encode 'quickclaw_body.rgba' 'quickclaw_body.txfl' --name quickclaw_body --width 256 --height 256
dotnet run --project src/Gizmo86.Cli -- package inspect 'C:\path\to\mod.TNT'
dotnet run --project src/Gizmo86.Cli -- package build 'C:\out\mod.TNT' --game 'D:\Games\Pitfall - TLE' --recipe 'C:\path\to\recipe.json'
dotnet run --project src/Gizmo86.Desktop
dotnet test Gizmo86.sln
```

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
executable path and size. Verified on this machine: the CLI is one 0.19 MB file
and the desktop app is one 26.93 MB file, each of which runs on its own.

Both are **framework-dependent**, so the target machine needs the .NET 9
runtime installed. To publish without that requirement, add `--self-contained`
to the arguments in `scripts/publish.ps1`; the executable grows by roughly
100 MB. The script prunes the SkiaSharp and HarfBuzz native `.pdb` symbol
files, which are never loaded at runtime and are larger than the executable.

The equivalent command on macOS or Linux, where PowerShell may not be
installed:

```bash
dotnet publish src/Gizmo86.Desktop -c Release -r osx-arm64 \
  --self-contained false -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true
```

## Safety and scope

- The scanner is read-only.
- The archive reader is read-only.
- Never write experiments into the user's only installed game copy.
- A `.TNT` file is an app-managed package. The game is not known to load `.TNT` directly, and building one applies nothing.
- See [ROADMAP.md](docs/ROADMAP.md) for the complete staged plan and acceptance gates.

