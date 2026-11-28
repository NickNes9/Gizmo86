# Gizmo86 project consolidation — 2026-11-28

## Canonical product

- Working source: `Gizmo86-rc.85-source` (the folder name is historical; it is the current working tree).
- Current latest packaged candidate: `artifacts/releases/Gizmo86-v1.0.2-rc.94-win-x64`.
- Kept the three newest candidates, RC92–RC94, following the existing three-candidate limit.
- RC94's package manifest lists 287 files; the inventory review found all listed files present with matching sizes and SHA-256 values.
- No new release candidate was built during this consolidation.

## Source changes staged for a future build

- `src/Gizmo86.Next/AssetThumbnailGrid.cs`: removed the extra scrollbar-width allowance from thumbnail sizing so the pane snaps to the selected column count and can show a fourth column when it fits.
- `src/Gizmo86.Next/SpeedrunWorkspace.cs`: equal displayed times now remain neutral even if the secondary frame counts differ.
- These source edits have not been built or gameplay-verified and are not part of RC94.

## Consolidated research and history

- Moved 41 loose PC asset/dataset export folders (819 files, 104,164,101 bytes) into `artifacts/research/exports-20261116/`. Near-duplicate material/font exports were retained as separate revisions.
- Copied the unique Nov 13–14 research notes and raw evidence from the older gameplay-callers tree into `docs/research/archive/` and `artifacts/research/legacy-20261113/`.
- Preserved the old source snapshot, all 165 Superpowers notes, selected release review/checklist documents, the inventory-wheel helper binaries, and historical verification evidence under `artifacts/research/archive/2026-11-28/legacy-20261113/`.
- Preserved the test-copy's unique logs, level export, and the 61 changed source files without overlaying them on current source under `artifacts/diagnostics/`, `artifacts/research/`, and `artifacts/research/archive/2026-11-28/legacy-test-copy-20261116/`.
- Archived compact source/research snapshots from the retarget, priority-fixes, health-zero, level-target, and D3D9On12 work folders under `artifacts/research/archive/2026-11-28/legacy-builds-2026-11-28/`.
- Existing Ghidra workspaces were moved into `artifacts/research/archive/2026-11-28/existing-ghidra-workspaces/` without opening or using Ghidra.
- `artifacts/research/archive/2026-11-28/SHA256-manifest.csv` records the paths, sizes, and SHA-256 hashes of the consolidated research and archive payloads.
- The older Nov 13 verification report is historical evidence only: it recorded 1,136 passed, 38 failed, and 12 skipped. It is not a current clean test result.

## Retired duplicate outputs

- Removed generated `bin` and `obj` folders from the four source projects (eight folders, about 2.29 GiB); these are regenerable build outputs.
- Removed the stale RC84 package after preserving its playtest checklist at `docs/archive/RC84-PLAYTEST.html`.
- Removed the obsolete restore-cache folder, empty wireframe build folders, and old wireframe helper output.
- Retired eight superseded full build/source copies after archiving their useful source, docs, evidence, and research. Their old candidate packages and generated publish/staging output were not retained; RC92–RC94 are the kept candidate packages.

## Left outside the product

- `gizmo86-runtime-test-20261118` is a Pitfall game-data copy, not a Gizmo build; it was left untouched.
- `.ghidra-gizmo86-profile` was left in place to avoid changing a local tool profile path.
- No source tests or builds were run for this cleanup. The app edits above still need a later build and visual/runtime check before release.
