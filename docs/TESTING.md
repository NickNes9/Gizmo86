# Verification workflow

Use CLI checks as the default. From the project, run:

```powershell
./scripts/verify.ps1
./scripts/verify.ps1 -ExistingExport "C:/path/to/an/existing/export"
```

The runner builds, runs the core suite, scans the PC install, lists readable catalog containers and searches for a known texture. The optional preservation check compares an existing export against source bytes without writing either. Each step prints its name, output, duration and exit code. Logs and a machine-readable `summary.json` are saved in a unique `artifacts/verification/` folder. A failure stops the run and identifies its log. `-SkipTests` is for quick iteration; it is not a release gate.

These checks cover the current catalog, not every installed file. A successful search command is not proof that a named fixture was found; inspect its log. Use representative decoder/relationship regression tests as each format is added. Do not use screenshot automation for routine parser, export or preservation checks.

Desktop checks are reserved for layout, visual appearance, playback and real UI interactions. CLI success cannot prove those. Run a brief desktop check when those features change and at release checkpoints.

## Stage 2 complete-install checks

```powershell
./scripts/verify.ps1 -InventoryExport "C:/path/to/full-install-export"
./artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe inventory "D:/Games/Pitfall - TLE" --search "Bink"
./artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe inventory "D:/Games/Pitfall - TLE" --inspect "ReadMe.txt"
./artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe inventory "D:/Games/Pitfall - TLE" --out "C:/new-export-folder"
./artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe inventory "D:/Games/Pitfall - TLE" --verify "C:/new-export-folder"
```

Each invocation freshly reads the selected source tree. Full export includes files/ with original physical paths/extensions, payloads/ with contained byte ranges, and inventory.json mapping identities. New inventory.json reports can be saved using --json to a nonexisting file outside the source. Cancellation returns 130; invalid requests and differences return nonzero. Neither verifier regenerates output. The optional InventoryExport argument verifies an existing full export; it does not create one.
