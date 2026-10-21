# Project organization and retained artifacts

Updated 2026-10-20 while consolidating the Gizmo 86 workspace. Source and unique research remain intact; only generated caches and superseded package copies were moved.

## Canonical locations

- src/, native/, and scripts/ contain source and tools. scripts/research/ keeps small source probes with their provenance.
- docs/ is the written research index and status record. Large captures and extracted media stay as files under artifacts/; the docs link to them rather than duplicating them.
- artifacts/publish/Gizmo86/win-x64/ is the current desktop release. Launch Gizmo86.exe; it starts the app payload from Data/. Keep portable Settings/ and user logs/ beside it.
- artifacts/publish/Cli/win-x64/ is the current CLI release.
- artifacts/candidate-builds/ contains deliberately retained experimental snapshots. They are evidence for individual runtime attempts and are not cumulative app versions to merge.
- artifacts/research/ contains unique traces, memory captures, videos, and extracted research output. Preserve unique captures; deduplicate only after whole-file hashes and linked metadata prove they are redundant.
- artifacts/workspace-archive/ is a recoverable archive from the earlier workspace cleanup. It is intentionally retained.

## 2026-10-20 consolidation

- The superseded Desktop package now lives at artifacts/archive/legacy-publish-20261020/Desktop/win-x64/. Older documentation references were updated to its archive location. It is retained for rollback/history and is not the current release.
- The older loose runtime payload beside the current root launcher was moved intact to artifacts/archive/legacy-publish-20261020/Gizmo86-root-runtime-payload/. The current root Gizmo86.exe, Data/, portable Settings/, and logs/ remain in place. The current Core/helper hashes were unchanged by the move.
- Twelve ignored, untracked .NET bin/ and obj/ cache directories under src/ and scripts/research/ were removed. Their contents are rebuildable; 5,766,065,281 bytes (about 5.37 GiB) were cleared. No tracked files were in those directories.
- Untracked build/, .tmp-stclair-bind-check/, and scripts/research/rig-layout-tests/ were preserved because they contain current diagnostics or source research. No Git commit or push was made for this cleanup.

## How to handle future versions

Do not merge binaries from candidate folders: builds with different hashes represent different runtime behavior. Keep one current package in the canonical publish folders, move superseded complete packages into artifacts/archive/ with a date and clear label, and keep logs/captures next to a short description in docs/. Before removing any research bundle, verify the entire bundle and its provenance, not only its main DLL hash.