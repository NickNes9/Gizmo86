# Gizmo86 V1 release plan — 2026-11-18

## Goal

Ship one dependable Windows x64 package around the new WinForms app, keep the release instructions unambiguous, and record the limits that still need runtime evidence. After V1 packaging, start safe level-load/randomizer research without wiring unverified memory writes into the release app.

## Scope and status

| Area | V1 outcome | State |
| --- | --- | --- |
| Asset thumbnails | Make the thumbnail browser visible by default, preserve first-item selection, and forward thumbnail selection into the asset preview. | Implemented and included in the Windows package; visual acceptance pending. |
| 3D model visibility | Keep a model surface visible even when a CPU RGBA bitmap is not produced; show a CPU-rendered preview when GPU support is unavailable. | Implemented and included in the Windows package; visual acceptance pending. |
| GPU model preview | Render triangles, depth, texture sampling, wireframe mode, and lighting with OpenGL 3.3 through OpenTK when the driver exposes a hardware renderer. Fall back to software rendering for unsupported/software-only contexts and mesh-bounds overlays. | Implemented and included in the Windows package; hardware-renderer acceptance pending. |
| Gameplay statistics | Show sampled jump entries, punch/strike sequences, hit-reaction entries, health restored, and recognized enemy dead-flag transitions. | Five observational counters are implemented and included in the Windows package. Player/health values remain sampling estimates; enemy transitions can include scripted deaths and miss short-lived entities. Live acceptance pending. |
| Official Windows app | Set the new WinForms app assembly name to `Gizmo86.exe`; package it self-contained for Windows x64 with the optional 32-bit display helper, release notes, manifest, and hashes. | Canonical app and publisher selected; package built and archive-verified. |
| Single canonical package | Publish one versioned ZIP in `artifacts/releases/`; remove obsolete generated build outputs only after the new archive and remote release are verified. Preserve source history, game data, and research evidence. | Package built and checksummed; 23.5 GB of candidate, publish, share, and staging outputs removed. The dated `artifacts/archive/` was preserved. GitHub release asset remains pending account sign-in. |
| GitHub | Add one V1 release asset and update source/docs on the existing main branch without rewriting history. Review legacy release assets before removal. | Source is pushed to `main` through commit `7012fbe`; no existing GitHub releases were found. The browser is signed out, so the ZIP asset upload remains pending sign-in. |
| Manual level loading | Research level-load entry points, distinguish a level from its entrance/entry ID, and prototype a guarded manual load in an isolated candidate only after V1. | Deferred post-V1; current research is in [RANDOMIZER-LEVEL-SELECT-RESEARCH.md](RANDOMIZER-LEVEL-SELECT-RESEARCH.md). |

## Counter meaning and evidence limits

The runtime samples telemetry at about 100 ms while Pitfall is connected. Player-state entries use the historical state catalog in [PLAYER-STATE-TELEMETRY-2026-11-16.md](PLAYER-STATE-TELEMETRY-2026-11-16.md). A jump is an observed transition into a jump state; a punch count is currently an observed strike sequence, not a verified hit. A hit count is a transition into one of Harry's known hit-reaction states. Health restored is the sampled increase in current health; it cannot identify whether that increase came from an item or another game effect. A transition shorter than the polling interval may be missed, and multiple changes between reads may be merged.

The enemy observer validates the target process and bounded entity index, then records a false-to-true `EIBeast` dead-flag transition for a whitelist of combat types. Its function bytes, vtable state-machine slots, inherited type records, and `+0x610` flag offset were cross-checked against the exact supported disposable executable and a preserved read-only memory snapshot. It cannot attribute deaths to Harry, can include scripted/environmental deaths, and can miss an entity that disappears between 500 ms polls. The UI calls these **Enemy defeats observed** until a live run confirms the ordinary defeat boundary. See [RUNTIME-GAMEPLAY-STATISTICS.md](RUNTIME-GAMEPLAY-STATISTICS.md). Source credit: DaveUltra and contributors to [DaveUltra/ptle](https://github.com/DaveUltra/ptle).

## GPU preview design

The viewport uses the official OpenTK WinForms `GLControl` package. Its default context requests OpenGL 3.3 Core, which matches the shader profile used here; the app reports the selected renderer and does not label a software renderer as GPU acceleration. When initialization, shader compilation, or rendering fails, the existing software renderer remains the fallback. See the upstream [OpenTK GLControl project](https://github.com/opentk/GLControl) and [context settings](https://github.com/opentk/GLControl/blob/master/OpenTK.GLControl/GLControlSettings.cs).

## Release procedure

1. Build and publish `src/Gizmo86.Next/Gizmo86.Next.csproj` using `scripts/publish-v1.ps1`.
2. Confirm the archive contains the app host, its self-contained dependencies, the optional display helper, `README.txt`, `release-manifest.json`, and `checksums.sha256`.
3. Save the package hash, add one GitHub release asset, and update the source/docs commit on `main`.
4. Inventory generated build folders and GitHub releases. Remove only superseded generated release outputs/assets; preserve source, archives, game files, research, and the new package.
5. Report package path, hash, code/build evidence, runtime evidence that is still pending, and any unresolved feature.

The release ZIP itself does not install or modify Pitfall. Applying a display setting is a separate action inside Gizmo and follows the existing ownership checks for game-folder files.

## Local package evidence — 2026-11-19

- Package: `artifacts/releases/Gizmo86-v1.0.0-win-x64/Gizmo86-v1.0.0-win-x64.zip`
- Size: 59,346,174 bytes; contains 293 entries and no `.pdb` files.
- Release manifest: version `1.0.0`, runtime `win-x64`, 291 pre-manifest payload files.
- All 292 entries listed in `checksums.sha256` matched their ZIP contents.
- SHA-256: `E86D413366817B42814D747EE3B721A367099D569B33E9E98239B3BD156FA19D`.
- Source commit on `main`: `7012fbe`.
- This proves a successful Windows publish and archive integrity. It does not prove the GPU is selected on this computer or replace user visual/gameplay acceptance.
