# Windows release package

The Windows package has one user-facing entry point and a separate, flat managed payload:

```text
Gizmo86.exe                 Small native Windows launcher
Data/
  Gizmo86.Desktop.exe       Gizmo application started by the launcher
  ...                       Self-contained .NET runtime and dependencies
  gizmo86-d3d9-shim.dll     Optional 32-bit Pitfall display helper
Settings/                   Created by the launcher when the folder is writable
README.txt
release-manifest.json
checksums.sha256
THIRD-PARTY-NOTICES.txt
```

The managed payload stays flat under `Data` because its dependency manifest and native runtime
files resolve beside `Gizmo86.Desktop.exe`. The launcher starts that executable with `Data` as its
working directory. It sets `GIZMO86_SETTINGS_DIR` to the sibling `Settings` folder; when the package
is read-only, it falls back to `%LOCALAPPDATA%\Gizmo86`.

Quality checks that must isolate Gizmo-owned profiles, logs, timers, and preferences may set
`GIZMO86_USER_DATA_DIR` to a fully qualified disposable directory before starting the launcher.
The app uses that root for both its `Gizmo86.Next` and `Gizmo86` data folders. This does **not**
redirect or isolate Pitfall's Aspyr registry settings, the game directory, or game saves; tests that
would apply native game settings still require a separate Windows user/HKCU session. An invalid
relative value is rejected rather than silently falling back to the current user's data.

Create a runnable release-candidate folder with:

```powershell
./scripts/publish.ps1 -Version 1.0.2-rc.N
```

That produces `artifacts/releases/Gizmo86-v1.0.2-rc.N-win-x64/Desktop/` with the launcher and the
complete `Data` payload. A non-RC version creates the distributable ZIP. The publisher builds both
the `win-x64` managed application and the x64 launcher, embeds the existing icon, includes the
32-bit display helper, writes the file manifest and checksums, and checks that the archive contains
both launch targets. The launcher build requires LLVM-MinGW on the Windows build machine.

The managed app may also be run directly from `Data/Gizmo86.Desktop.exe` for diagnosis, but the
supported user entry point is the root `Gizmo86.exe` so portable preferences and clean-install
behavior are initialized consistently.
