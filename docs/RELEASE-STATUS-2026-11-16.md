# Release candidate status — 2026-11-16

## Current combined candidate — model-preview framing r1

- Candidate: artifacts/candidate-builds/release-candidate-20261116-model-preview-framing-r1
- Desktop app: artifacts/candidate-builds/release-candidate-20261116-model-preview-framing-r1/Desktop/Gizmo86.exe
- CLI: artifacts/candidate-builds/release-candidate-20261116-model-preview-framing-r1/CLI/Gizmo86.Cli.exe
- The one-run checklist now includes preview fit with hidden helpers and Helpers-only mode.
- Publish and i386 D3D9 helper builds succeeded. Focused tests passed 2/2. Pitfall gameplay acceptance is still open.
- See the candidate README and build-manifest.json for details and hashes.
- Version comparisons: docs/VERSION-CONSOLIDATION-2026-11-16.md

## New isolated candidate — startup-reporting r1

- Candidate: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1
- Desktop app: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1/Desktop/Gizmo86.exe
- CLI: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1/CLI/Gizmo86.Cli.exe
- Package README, manifest and acceptance plan are in the candidate folder.
- This build adds startup error details at %LOCALAPPDATA%/Gizmo86/logs/startup.log.
- Publish and 32-bit helper builds succeeded. No automated tests or live gameplay acceptance were run for this addition.
- Full version comparison: docs/VERSION-CONSOLIDATION-2026-11-16.md



- Candidate: artifacts/candidate-builds/release-candidate-20261116-pc-arc-runtime-r1
- Desktop app: artifacts/candidate-builds/release-candidate-20261116-pc-arc-runtime-r1/Desktop/Gizmo86.exe
- CLI: artifacts/candidate-builds/release-candidate-20261116-pc-arc-runtime-r1/CLI/Gizmo86.Cli.exe
- Acceptance checklist: docs/ui/single-run-runtime-checklist-2026-11-16.html
- Package notes and SHA-256 manifest: candidate README.md and build-manifest.json

## Build state

The current working tree was published as self-contained Windows x64 Desktop and CLI packages. The native D3D9 helper rebuilt as i386 and contains the required Direct3D exports. The candidate uses an isolated folder and clean portable settings.

## Acceptance state

No automated test suite was run. The user completed the candidate's app and gameplay checks; their itemized results are below. Font/QuickData preview/export and a small static FBX export are user-reported OK. The full animated FBX memory improvement and the health/inventory/StClair candidate fixes remain unaccepted.

### User run results — 2026-11-16

The user ran this candidate and reported OK for the representative PC ARC preview/raw-export pass, font-atlas and QuickData preview/export, static FBX export, CPU/GPU/RAM monitor, launch, fixed-seed preview, CurrentLevel/XYZ telemetry, player-state readout, level-entity index and timers. The broad ARC result was not itemized by archive/entry, so it is useful acceptance evidence but not a per-family audit. Full report: [gizmo86-one-run-test-report-2026-11-16-pc-arc-runtime-r1.json](test-reports/gizmo86-one-run-test-report-2026-11-16-pc-arc-runtime-r1.json).

The same run reported max-health +1 did not refresh the HUD; Stink Bomb appeared enabled in Gizmo but was absent in-game; removing all items left the item wheel visible; custom message styling still differs from the game UI; and Statistics captured no events. Gamepad controls, the FPS/HUD comparison, optional runtime capture and StClair cutscene visibility were skipped. These are not counted as asset-format failures.

## Known boundaries

QuickData references are candidates rather than decoded semantics. Font atlases are texture previews; glyph Unicode/kerning/TTF remain open. Static FBX streaming reduces output-buffer copies, but large animation sets remain unverified. Console editions are outside this PC-only pass.
