# Gizmo 86 build and release inventory — 2026-11-04

The initial inventory of generated builds, packaged releases, caches, and retained evidence in `D:\AI\Projects\Gizmo86` was read-only. Subsequent 2026-11-04 package moves and publish steps are recorded below. Folder sizes are approximate.

## Current source state

- Git branch: `main`.
- Working tree remains dirty on `main`, with source and documentation changes uncommitted. The updated main working tree has now been rebuilt into the canonical Desktop/CLI packages; no separate branch merge was needed.
- There was no separate feature branch to merge. The built package uses the current main working tree; the source edits remain uncommitted and were not pushed.
- The rebuilt Desktop and CLI now share Core prefix `DBA1B49F6E0DA321` (full SHA-256 is in the release notes). Older Core prefixes `6301ED2ED6C69F27` and `3A5D8C7E0418031F` belong to superseded packages now retained in the dated archive.

## Artifact storage buckets

| Folder | Approx. size | Files | Treatment |
|---|---:|---:|---|
| `artifacts/candidate-builds/` | 10.84 GiB | 11,406 | Dated experimental snapshots. Several preserve different helper/Core combinations and runtime findings; not cumulative app versions. |
| `artifacts/workspace-archive/` | 9.15 GiB | 61,907 | Earlier cleanup archive. Preserve. |
| `artifacts/research/` | 7.01 GiB | 4,024 | Extracted data and research evidence. Preserve; deduplicate only with hashes and provenance. |
| `artifacts/publish/` | about 2.51 GiB | canonical Desktop and CLI | Rebuilt 2026-11-04 from the reviewed main working tree. Desktop logs remain 2.32 GiB and are preserved. |
| `artifacts/archive/` | about 1.47 GiB | 1,858 | Legacy release data and the 2026-11-04 superseded-payload archive. Preserve for rollback/history. |
| `artifacts/builds/` | empty | 0 | No active candidate after consolidation; the superseded candidate is preserved under the 2026-11-04 archive. |
| `artifacts/verification/` | 0.18 GiB | 384 | Verification evidence. Preserve. |
| `artifacts/share/` | 196.41 MiB folder + 88.05 MiB zip | current portable package | One clean 2026-11-04 package containing Desktop, CLI, and a README; no personal settings or logs. |
| `artifacts/performance-ab-20261024/` | 0.01 GiB | 98 | Profiles, helper variants, captures, and results for the FPS A/B investigation. Preserve until research is summarized and linked. |
| `artifacts/helper-source-build-temp/` | under 0.01 GiB | 3 | `control.exe`, `d3d9.dll`, `slotscan.exe`; diagnostic/helper output, not source. Retain until its provenance is checked. |

## Packaged releases and publish variants

| Path | Contents and state | Recommendation |
|---|---|---|
| `artifacts/publish/Gizmo86/win-x64/` | Current launcher layout, 228-file Data payload, preserved Settings (5 files) and logs (2,376.6 MiB); no loose duplicate runtime files. Core prefix `DBA1B49F6E0DA321`. | Current canonical Desktop build from 2026-11-04; launch the root `Gizmo86.exe`. Awaiting runtime acceptance. |
| `artifacts/publish/Cli/win-x64/` | 194 files, 89.52 MiB; Core prefix `DBA1B49F6E0DA321`, built 2026-11-04. | Current companion CLI, rebuilt from the same source as Desktop. |
| `artifacts/archive/release-cleanup-20261104/schema-publish-experiments/win-x64-schema11/` | 231 loose files, 206.7 MiB; no launcher. | Superseded experimental payload, moved intact to the dated archive. |
| `artifacts/archive/release-cleanup-20261104/schema-publish-experiments/win-x64-schema12/` | 231 loose files, 206.7 MiB; no launcher. | Superseded experimental payload, moved intact to the dated archive. |
| `artifacts/archive/release-cleanup-20261104/schema-publish-experiments/win-x64-schema13/` | 231 loose files, 206.7 MiB; no launcher. | Superseded experimental payload, moved intact to the dated archive. |
| `artifacts/share/Gizmo86-Windows-x64-20261104/` and `.zip` | 425 package files, 196.41 MiB folder; 88.05 MiB zip. Desktop and CLI launcher/Core hashes match the canonical publish outputs. | Current clean Windows x64 share build. Previous 2026-10-26 package is preserved under `artifacts/archive/release-cleanup-20261104/share-20261026/`. |
| `artifacts/archive/legacy-publish-20261020/` | Legacy publish snapshot, 461 files, about 311 MiB. | Preserve as rollback/history. |
| `artifacts/archive/release-cleanup-20261104/previous-candidate/settings-preflight-hardening/` | Previous candidate, Core prefix `3A5D8C7E0418031F`. | Superseded by the 2026-11-04 canonical rebuild; preserved intact. |

The 231 unused loose runtime files formerly beside the Desktop launcher were moved intact to `artifacts/archive/release-cleanup-20261104/Gizmo86-root-runtime-payload/`; `manifest.csv` records their SHA-256 hashes. The canonical root now contains only `Gizmo86.exe`, `Data/`, `Settings/`, and `logs/`. Portable Settings and all user logs were preserved.

The repeated `Gizmo86.Desktop.exe` hash across many snapshots is not enough to call them duplicates: the Desktop host is often unchanged while `Gizmo86.Core.dll` or the native shim differs. For example, the three `frame-pacing-*` candidates share a Core hash but use different shim hashes. The full-folder hashes and documentation links have not yet been reconciled, so no candidate snapshots are approved for deletion in this inventory.

## All 43 dated candidate snapshots

Sizes are approximate MiB. Small entries often hold only a helper, log, or profile rather than a complete app package.

| Candidate folder | MiB |
|---|---:|
| `fps-low-throughput-20261025` | 377.0 |
| `fps-present-diagnostics-20261024` | 0.6 |
| `fps-present-watchdog-20261024` | 207.4 |
| `fps-thread-cpu-20261025` | 207.4 |
| `fps-watchdog-credits-20261024` | 2,690.3 |
| `frame-pacing-fields-20261024` | 207.4 |
| `frame-pacing-fix-20261024` | 207.4 |
| `frame-pacing-timeout-20261024` | 207.4 |
| `health-hud-diagnostic-safe-20261025` | 376.4 |
| `health-inventory-fps-20261025` | 376.6 |
| `health-onehp-20261023` | 376.3 |
| `inventory-empty-hud-20261023` | 1.4 |
| `inventory-health-watch-20261025` | 376.4 |
| `inventory-selector-stink-fix-20261025` | 376.4 |
| `inventory-switch-stink-20261024` | 0.6 |
| `inventory-wheel-next-run-20261024` | 207.4 |
| `inventory-wheel-refresh-fps-20261024` | 207.4 |
| `item-selector-controls-20261025` | 376.6 |
| `one-run-character-hud-inventory-20261025` | 197.3 |
| `one-run-followup-20261025` | 197.3 |
| `one-run-report-fix-20261025` | 197.4 |
| `player-shadow-trace-20261020` | 300.1 |
| `ps2-arc-preview-20261104` | 206.3 |
| `ps2-arc-preview-fixedpoint-20261104` | 206.3 |
| `speed-control-20261020` | 375.9 |
| `speedrun-frames-next-run-20261024` | 207.4 |
| `stclair-center-pivot-20261020` | 106.4 |
| `stclair-contact-probe-diagnostic-20261020` | 206.5 |
| `stclair-contact-rebase-20261020` | 206.5 |
| `stclair-contact-solver-20261020` | 206.5 |
| `stclair-cutscene-visibility-20261025` | 376.6 |
| `stclair-cutscene-visibility-scene-components-20261025` | 377.2 |
| `stclair-ground-contact-20261020` | 106.3 |
| `stclair-height-torso-20261019` | 0.1 |
| `stclair-mapped-parent-20261018` | 0.8 |
| `stclair-motion-20261018` | 1.4 |
| `stclair-retarget-20261018` | 1.0 |
| `stclair-root-motion-20261020` | 206.4 |
| `stclair-root-order-restore-v3-invalid-20261020` | 206.4 |
| `stclair-root-transform-order-20261020` | 106.4 |
| `stclair-root-travel-20261020` | 107.1 |
| `stclair-target-local-20261019` | 107.7 |

## Other build and temporary folders

### Root `build/` (775 files, about 1.40 GiB)

This is mixed diagnostic material, not a disposable .NET cache. It contains source backups, test harness source, helper DLLs, capture logs, and several self-contained runtime bundles. Preserve until each source/evidence file has been checked and useful findings are moved into `docs/`.

| Folder | MiB |
|---|---:|
| `stclair-root-channel-trace-20261020` | 1,080.7 |
| `stclair-clip-diagnostic` | 291.1 |
| `stclair-contact-probe-20261020` | 45.8 |
| `stclair-mask-pivot-sol-20261020` | 7.0 |
| `stclair-height-20261020` | 2.4 |
| `stclair-pivot-rebase-20261020` | 1.1 |
| `stclair-handoff-trace-20261020` | 0.9 |
| `stclair-contact-solver-20261020` | 0.9 |
| `stclair-vertical-contact-20261020` | 0.9 |
| `stclair-contact-probe-diagnostic-20261020` | 0.7 |
| `d3d9-root-transform-order-20261020` | 0.5 |
| `stclair-root-pose-trace-20261020` | 0.5 |
| `stclair-ground-contact-20261020` | 0.5 |
| `stclair-contact-rebase-20261020` | 0.5 |
| `native-retarget-verify-final` | 0.5 |
| `native-retarget-verify` | 0.5 |
| `stclair-contact-rebase-tests-20261020` | 0.2 |
| `stclair-vertical-contact-test-20261020` | 0.2 |
| `retarget-test-verify` | 0.1 |
| `retarget-test-root-frame-v420261020` | 0.1 |
| `stclair-ground-contact-tests-20261020` | 0.1 |
| `retarget-test-root-frame-20261020` | 0.1 |
| `retarget-test` | 0.1 |
| `prepublish-stclair-pivot-source` | 0.1 |
| `stclair-pivot-rebase-source-backup-20261020-164941` | 0.1 |
| `motion-test` | 0.1 |

### Source build caches and scratch

Before cleanup, ignored `bin/` and `obj/` folders under `src/` totaled 3,818 MiB (about 4.00 GB decimal / 3.72 GiB): Desktop `bin` 1,897.4 MiB; Core.Tests `bin` 1,149.6 MiB; CLI `bin` 751.7 MiB; all listed `obj` and Core `bin` folders together about 16.1 MiB. These were reproducible build outputs. `TestResults/` was empty.

Other scratch should not be swept by name alone: `.tmp-stclair-bind-check/` contains two extensionless data files (13.5 and 11.8 KiB); `.superpowers/` has 165 files / 3.5 MiB including UI previews and textures. The candidate snapshots and small helper scratch also have linked diagnostics to inspect before removal.

## Consolidation plan

1. Reviewed the runtime-sensitive diffs in settings/input, D3D9 pacing and HUD/inventory hooks, asset detection, model preview, and export. The full working tree remains the source of truth on `main`; no binaries were mixed across snapshots.
2. **Done 2026-11-04:** rebuilt and published Desktop and CLI from the same current working tree to `artifacts/publish/`. The root portable Settings and user logs were preserved. The build is ready for runtime acceptance; it has not been launched in-game in this pass.
3. **Done 2026-11-04:** created the single current clean package at `artifacts/share/Gizmo86-Windows-x64-20261104/` and its ZIP. It includes Desktop and CLI, excludes personal Settings and logs, and the previous share package was archived.
4. **Done 2026-11-04:** removed eight reproducible `src/**/bin` and `src/**/obj` folders plus empty `TestResults/` (about 3,818 MiB), and archived the schema-only payloads, previous candidate, old share, and root loose runtime duplicates. No evidence was deleted.
5. Do not merge historical binaries. After checking document references and preserving unique logs/profiles/backups, either retain them in one dated archive index or delete only snapshots proven redundant by full-file hashes. Keep `research/`, `verification/`, `workspace-archive/`, and user logs intact.

Source review and the Windows x64 `publish.ps1 -Target All -Clean` build completed successfully on 2026-11-04. The share folder and ZIP have matching launcher/Core/CLI binaries; the archive layout was verified. No unit tests or live game run were performed. The working-tree changes have not been committed or pushed.
