# Project organization and retained artifacts

Updated 2026-11-17. Source and unique research remain intact; generated caches and superseded package copies are preserved in dated archives. The latest isolated app candidate is documented below; the older share ZIP remains historical.

## Canonical locations

- `src/`, `native/`, and `scripts/` contain source and tools. `scripts/research/` keeps small source probes with their provenance.
- `docs/` is the written research index and status record. Large captures and extracted media stay under `artifacts/`; docs link to them rather than duplicating them.
- `artifacts/publish/Gizmo86/win-x64/` and `artifacts/publish/Cli/win-x64/` are fresh publish outputs. Use the isolated dated candidate below for acceptance so the executable and checklist stay paired.
- `artifacts/builds/` is reserved for at most one unpublished candidate; it is empty after the 2026-11-04 source rebuild. The superseded candidate is preserved in the dated archive.
- `artifacts/candidate-builds/` contains isolated builds for specific runtime attempts. The [current candidate pointer](../artifacts/candidate-builds/CURRENT.md) is authoritative; the current test candidate is `pc-arc-jbsp-raw-sample-font-pairs-20261117-r6`. It includes the paired Files/JBSP/font/OBJ-export and in-game debug/free-camera/entity-bounds/AABB-overlay checklists plus raw-array and font-pair inspection. The standard publish and older candidates remain available for comparison. Dated folders are build history, not cumulative versions to merge.
- `artifacts/share/` contains the 2026-11-04 portable Desktop + CLI ZIP. It is historical and does not include the later 2026-11-07 candidate changes.
- The [G86 Jira board](https://nicknes.atlassian.net/secure/RapidBoard.jspa?rapidView=34) in the G86 / Gizmo86 project is the only project Kanban. Do not recreate or use a local HTML Kanban board.
- `artifacts/research/` contains unique traces, memory captures, videos, and extracted research output. The 17 PC gameplay memory snapshots formerly repeated in three candidate packages and one scratch build are consolidated at `artifacts/research/runtime-memory-captures-2026-10/`; the manifest records SHA-256 values and former paths. Preserve unique captures; deduplicate only after whole-file hashes and linked metadata prove they are redundant.
- `artifacts/workspace-archive/` is a recoverable archive from the earlier workspace cleanup. It is intentionally retained.

## Current candidate — 2026-11-17

The current candidate for the next acceptance is artifacts/candidate-builds/pc-arc-jbsp-raw-sample-font-pairs-20261117-r6/. Launch Desktop/Gizmo86.exe; CLI/Gizmo86.Cli.exe is included. It carries forward PC JBSP partition preview and OBJ export, and adds a bounded raw first-array sample in Text/JSON plus tentative paired font-key candidates. Use JBSP-TEST.html for Files, font, partition, OBJ, raw sample, and font-pair checks, then FREE-CAMERA-TEST.html for in-game behavior, bounds readout, and overlay alignment. See [the r6 report](RELEASE-CANDIDATE-2026-11-17-r6.md). Raw JBSP semantics, font glyph mapping, exact collision meaning, and live acceptance remain pending.
The older [wireframe acceptance checklist](../artifacts/candidate-builds/release-candidate-20261116-wireframe-debug-r1/ACCEPTANCE-PLAN.html), [model-preview checklist](../artifacts/candidate-builds/release-candidate-20261116-model-preview-framing-r1/ACCEPTANCE-PLAN.html), and [PC ARC gameplay checklist](ui/single-run-runtime-checklist-2026-11-16.html) remain available for their candidate scopes. Package/build success does not establish live acceptance. PC-only ARC coverage remains incomplete for semantic QuickData fields, Unicode/kerning/TTF fonts, large animated FBX memory safety, full level geometry, and broad visual acceptance.

## 2026-11-04 build inventory and consolidated release

See [ARTIFACT-INVENTORY-2026-11-04.md](ARTIFACT-INVENTORY-2026-11-04.md) and [RELEASE-NOTES-2026-11-04.md](RELEASE-NOTES-2026-11-04.md) for the package state, build identity, and acceptance limits. The runtime-sensitive source areas were reviewed, and the canonical Desktop and CLI packages were rebuilt from one main working tree. `artifacts/share/Gizmo86-Windows-x64-20261104.zip` is the historical clean share package; the [current candidate pointer](../artifacts/candidate-builds/CURRENT.md) identifies the latest build. Runtime/game acceptance remains pending; portable Settings, user logs, research, verification captures, and historical evidence remain preserved.

## 2026-11-04 consolidation result

The Desktop and CLI packages were rebuilt from one source state. The old share package, three schema-only publish payloads, previous candidate, and loose runtime duplicates beside the root launcher were moved intact to `artifacts/archive/release-cleanup-20261104/`. A SHA-256 manifest accompanies the loose runtime files. The root `Settings/` and `logs/` directories were preserved. The historical share package was awaiting live acceptance at that time.

## 2026-10-20 consolidation

- The superseded Desktop package from that cleanup lives at `artifacts/archive/legacy-publish-20261020/Desktop/win-x64/`. It remains rollback/history and is not the current release.
- The then-older loose runtime payload was moved intact to `artifacts/archive/legacy-publish-20261020/Gizmo86-root-runtime-payload/`. The current root `Gizmo86.exe`, `Data/`, portable `Settings/`, and `logs/` remained in place at that time.
- Twelve ignored, untracked .NET `bin/` and `obj/` cache directories under `src/` and `scripts/research/` were removed then; their contents were rebuildable. No tracked files were deleted.
- Untracked `build/`, `.tmp-stclair-bind-check/`, and `scripts/research/rig-layout-tests/` were preserved because they contain diagnostics or source research. No Git commit or push was made for that cleanup.

## How to handle future versions

Do not merge binaries from candidate folders: builds with different hashes represent different runtime behavior. Keep one current package in the canonical publish folders, move superseded complete packages into `artifacts/archive/` with a date and clear label, and keep logs/captures next to a short description in docs. Before removing any research bundle, verify the entire bundle and its provenance, not only its main DLL hash.


