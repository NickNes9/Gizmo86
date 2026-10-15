# Windows release package

The Desktop release is assembled by `scripts/publish.ps1 -Target Desktop` at
`artifacts/publish/Gizmo86/<rid>`:

```text
Gizmo86.exe                 Small Windows launcher; this is the user-facing entry point.
Settings/
  README.txt                Explains portable preference storage.
  last-folder.txt           Created after the user browses to a game-data folder.
Data/
  Gizmo86.Desktop.exe       Actual Avalonia application, started by the launcher.
  ...                       Flat self-contained .NET and native dependency payload.
```

The .NET dependency manifest expects its assemblies and native runtime files beside the real
application, so `Data` stays flat. The launcher sets the child process working directory to
`Data` and passes `GIZMO86_SETTINGS_DIR` pointing to the sibling `Settings` directory. If the
release is in a read-only location, such as Program Files, it falls back to the legacy
`%LOCALAPPDATA%\Gizmo86` directory. The old last-folder preference is read as a fallback on first
portable launch; future saves go to the selected Settings directory.

Game configuration remains game-specific, and recovery backups remain in the existing per-user
backup directory. `-Clean` removes only `Data`, preserving `Settings` across updates.

`Gizmo86.png` is the source icon. Its multi-size ICO is stored at
`src/Gizmo86.Desktop/Assets/Gizmo86.ico` and is embedded in the root launcher, the app executable,
and the Avalonia title bar/taskbar icon.
