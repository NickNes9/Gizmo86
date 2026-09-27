# Gizmo 86

Cross-platform desktop project for exploring and eventually modding the PC edition of *Pitfall: The Lost Expedition*.

## Current state

This is the first setup. The scanner fingerprints a selected PC game installation and lists its `.arc` files without changing them. A read-only archive reader parses the entry table of a `.arc` container, streams a single entry, and is verified against the installed game and an extracted reference tree. A CLI and Avalonia desktop shell use the same core library. `.TNT` is reserved for app-managed mod packages; package creation, archive writing, texture replacement, and game launch are not implemented yet.

The installed game used for initial research is `D:\Games\Pitfall - TLE`. Game assets are not stored in this repository.

## Build and run

The scaffold targets .NET 9 because that SDK is installed on the development machine. The roadmap targets .NET 10 LTS before a release. Avalonia 12.1.3 is used for the desktop shell.

```powershell
dotnet build Gizmo86.sln
dotnet run --project src/Gizmo86.Cli -- scan 'D:\Games\Pitfall - TLE'
dotnet run --project src/Gizmo86.Cli -- arc list 'D:\Games\Pitfall - TLE\Game\data\fonts.arc'
dotnet run --project src/Gizmo86.Cli -- arc verify 'D:\Games\Pitfall - TLE\Game\data\textures.arc' --against 'C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures'
dotnet run --project src/Gizmo86.Desktop
dotnet test Gizmo86.sln
```

The live tests read the game installation and the extracted tree. They skip
automatically when either is missing; point `GIZMO86_FIXTURE_ROOT` and
`GIZMO86_LOOSE_TREE` elsewhere to use a different copy. The archive format is
documented in [docs/formats/arc.md](docs/formats/arc.md).

On macOS or Linux, supply the path to a copied PC installation when running the CLI or desktop app. The editor's platform support is separate from the Windows game's ability to launch on those systems.

## Safety and scope

- The scanner is read-only.
- The archive reader is read-only.
- Never write experiments into the user's only installed game copy.
- A `.TNT` file will be an app-managed package. The game is not known to load `.TNT` directly.
- See [ROADMAP.md](docs/ROADMAP.md) for the complete staged plan and acceptance gates.

