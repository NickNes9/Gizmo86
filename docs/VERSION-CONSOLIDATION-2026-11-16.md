# Version consolidation and merge notes — 2026-11-16

## Current combined test candidate

- Candidate: artifacts/candidate-builds/release-candidate-20261116-wireframe-debug-r1
- Executable: artifacts/candidate-builds/release-candidate-20261116-wireframe-debug-r1/Desktop/Gizmo86.exe
- Its acceptance plan covers the wireframe mode being off by default, enabled in gameplay, and disabled again.
- Focused config test passed 1/1. Desktop publish, x86 helper, and x64 launcher builds succeeded.
- The full suite reported 1,177 passed, 8 failed, and 12 skipped; see the candidate test results. Live Pitfall gameplay remains unverified for this candidate.
## Result

The Git repository has one local branch, main, tracking origin/main at 31e8f62d9ce4. There were no other Git branches to merge. The working tree already contained extensive user project changes, so I preserved them and did not create a commit or push.

I manually brought one small, useful feature from the older gameplay-callers source snapshot into the current source: startup failure reporting. A new isolated candidate was published from the active working tree:

- Candidate: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1
- Executable: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1/Desktop/Gizmo86.exe
- CLI: artifacts/candidate-builds/release-candidate-20261116-startup-reporting-r1/CLI/Gizmo86.Cli.exe
- Build manifest and per-file SHA-256 values: candidate build-manifest.json
- Test plan: candidate ACCEPTANCE-PLAN.html
- Desktop launcher SHA-256: A42E1F55D9DF8551D23DC6AEB77EA57061D0C1B31CED7FC0F16B0BD170D6F351
- Desktop app assembly SHA-256: 96DC6C1B568926A39DA298385E9443035D07ADD65A65294899A5C1DC25633CB0

The startup reporter catches startup exceptions, writes full exception details to the local startup.log, and shows the user where to find it. Normal startup behavior is unchanged. The candidate uses clean portable settings and does not reuse previous run logs.

## Other versions reviewed

- The 2026-11-16 PC ARC runtime candidate was already the newest published source package before this merge. Its published executable matched its candidate executable byte for byte. It remains intact as the user-tested comparison build.
- The 2026-11-14 runtime baseline and older dated candidates are build history, not source branches. They were not merged over the newer main working tree.
- The 2026-11-13 gameplay-callers snapshot is an older full source copy. Its startup error reporter was adapted to the current Program entry point. Its older UI build-label header was not copied because the current UI has a different structure and already displays the Gizmo assembly version in Developer Tools.
- The 2026-11-13 health-zero and level-target copies share 315 source files and differ from each other in only two. Compared with the current source, they have no files absent from main and have 20 differing files. They are older snapshots rather than clean patches, so merging them wholesale would replace newer code.
- The 2026-11-16 priority-fixes folder contains staged old/current variants. Its animation_retarget.finish-new and ui_hud_position.finish-new contents match the current native implementations line for line. Its older FPS overlay would add another full pacing period after an already-late frame; the current version correctly rebases at the present frame. Its proxy copy also omits the current adapter-identity diagnostic. No merge was needed.
- The 2026-11-14 D3D9On12 package remains an isolated experiment. It is not merged into the default runtime because earlier trials stalled severely with high frame caps and VSync disabled.
- The 2026-10-20 retarget candidate remains isolated. Its own manifest says no new live routes were enabled and records an expected regression in one integrated mask test; newer retarget changes are already in main.
- Gizmo86-test-copy has the same product source as the active checkout; its only source-project difference is a local test-project file that references prebuilt DLL paths. That is machine-specific and was not copied into the portable project.
- The Ghidra research folder contains analysis artifacts, not an alternate application source tree. Gizmo86-build contains build output only.

## Build verification

The standard Windows x64 Desktop and CLI publish completed successfully. The D3D9 helper rebuilt as a 32-bit i386 DLL with the expected Direct3D exports. The candidate has 429 files and a hash manifest. No automated tests or live gameplay checks were run for the startup-reporting change.

## Cleanup boundary

No source tree, distinct runtime capture, test report, or historical candidate package was removed during the source-version merge review. The subsequent byte-verified cleanup below only moved a canonical set of memory snapshots and removed their duplicate copies.

## SHA-256 verified memory-capture deduplication

After the initial version comparison, a content audit found the same 17 compressed gameplay memory snapshots (2.27 GiB) repeated byte-for-byte in the `fps-watchdog-credits`, `one-run-finish-first`, and `one-run-finish-first-r2` package trees. Six additional copies of those same snapshots were inside the `build/stclair-root-channel-trace-20261020` scratch output. Full SHA-256 hashes and lengths matched before cleanup. One copy of each snapshot now lives under [`artifacts/research/runtime-memory-captures-2026-10`](../artifacts/research/runtime-memory-captures-2026-10/README.md); its manifest records each hash and former location. Forty duplicate copies were removed from the old generated packages/scratch output, reclaiming an estimated 5.16 GiB net. Other files, logs, source, test reports, and candidate packages were left untouched. This does not delete or deduplicate any distinct memory capture.

## Follow-up: in-game wireframe candidate

The source now has a disabled-by-default Graphics setting for D3D9 wireframe rendering. When enabled, the x86 helper intercepts `SetRenderState` and forces `D3DFILL_WIREFRAME`; Gizmo writes this only after the user enables the setting and applies it. It outlines rendered polygons, including menu/HUD geometry. It is not a collision-volume overlay and does not identify collision semantics.

- Candidate: `artifacts/candidate-builds/release-candidate-20261116-wireframe-debug-r1`
- Desktop publish, x86 helper build, and x64 launcher build succeeded.
- Focused config round-trip test: 1 passed.
- Full suite: 1,177 passed, 8 failed, 12 skipped. Failures are listed in the candidate's `AUTOMATED-TEST-RESULTS.md`; the suite baseline was not separately captured, so they are not called pre-existing.
- No live Pitfall run has verified the wireframe view yet. Collision boxes, depth-complexity view, and a usable free camera remain separate work.
- The working tree contains extensive unrelated edits, so this follow-up is packaged as a candidate and is not committed or pushed.

## Follow-up merge check — 2026-11-17

The user authorized merging any other versions that were ready. I rechecked the repository: the only local branch is `main`, tracking `origin/main` at `31e8f62d9ce4`; no separate feature or release branch is available to merge. The dated directories under `artifacts/candidate-builds` are packaged builds, not Git branch tips. The newest wireframe candidate already carries the current working-source changes for startup failure reporting, model-preview framing, and wireframe mode. Older candidates remain available for comparison, and the prior snapshot review found no safe additional source patch to copy from them.

No Git commit or push was made. The checked-out tree has extensive independent edits, so committing it wholesale would mix unrelated work. The candidate remains the coherent test package; the source changes are still uncommitted in the working tree.

## 2026-11-17 source follow-up

The repository still has no additional branch or clean patch to merge. A focused Files-viewer improvement was added to the current working source: `Part bounds` draws red per-part mesh AABBs and follows posed vertices, while respecting helper visibility. It is documented separately from runtime collision boxes in `docs/IN-GAME-DEBUG-RENDERING.md` and Jira `G86-68`. The refreshed standard publish at `artifacts/publish/Gizmo86/win-x64/Gizmo86.exe` now contains this source update. The x64 Desktop package and 32-bit D3D9 helper built successfully on 2026-11-17. No automated tests or live app/game acceptance were run for the new Part bounds control. No commit or push was made.

## Refreshed standard publish — 2026-11-17

The standard Windows x64 publish was rebuilt from the current working tree. It includes the `Part bounds` Files model-preview option alongside the existing wireframe and model-framing changes. The package has a full SHA-256 manifest at `artifacts/publish/Gizmo86/win-x64/build-manifest-2026-11-17.json`; its README and `TEST-CHECKLIST.html` identify the current feature scope. Build completed successfully. Focused Core regressions for opt-in rendering and helper visibility passed 2/2 after moving a stack buffer outside the per-part loop. Live UI/gameplay acceptance remains pending. The working tree remains dirty and no Git commit or push was made.

## User-requested version merge recheck — 2026-11-17

- Rechecked local and remote-tracking refs: `main` is the only branch, at `31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`; `origin/main` points to the same commit. There are no feature branches or clean patches to merge.
- The dated `artifacts/candidate-builds` folders are packaged executable snapshots, not source branches. The older source-copy comparisons above show that importing them wholesale would roll back newer fixes; no additional source merge was safe.
- The current main working tree has broad, uncommitted project edits. No commit or push was made because there is no isolated merge and staging the whole tree would combine unrelated work.
- The current source now includes an opt-in built-in game effector/trigger-volume debug setting, guarded by the configured PC executable fingerprint, two code signatures, and a writable-range check. It does not implement a general collision-volume view.
- The standard Windows x64 package was rebuilt as `gizmo86-publish-20261117-effector-debug-r1`; its checklist now includes the trigger-volume option. The x64 publish and i386 helper built successfully. Focused test discovery returned zero tests, and live Gizmo/Pitfall acceptance is still pending.

## Full candidate-package duplicate audit — 2026-11-17

- The complete trees were rechecked before deduplication: `stclair-root-order-restore-v4-20261020` and `stclair-root-transform-order-20261020` each had 234 files and 111,516,209 bytes, with every relative path, length, and SHA-256 matching; neither tree contained reparse points.
- Kept `stclair-root-transform-order-20261020` as the canonical historical package because the detailed retarget note names it. Removed the byte-identical `stclair-root-order-restore-v4-20261020` copy after updating references and inventory; no unique source or package data was lost.
- No other complete candidate folder was identical. The source repo still has only `main`/`origin/main` at the same commit; no merge, commit, or push was made.

## 2026-11-17 preview and font metadata follow-up

- Model preview framing and per-part bounds now use triangle-referenced vertices, so unused vertex-buffer outliers do not shrink the rendered surface or inflate its red box. Parts without triangles keep the all-position fallback. Focused preview regressions pass 4/4; Desktop Release builds with zero warnings/errors.
- `pitfall_harry` Files Text metadata now labels candidate printable ASCII values for map keys 32–126 based on the visible atlas ordering. The runtime text-byte mapping is still unverified; `systemfont`, extended characters and packed pair-key meaning remain unresolved.
- Standard package: `artifacts/publish/Gizmo86/win-x64/Gizmo86.exe`, build `gizmo86-publish-20261117-preview-font-r2`.
- Desktop Release compiled with zero warnings/errors; focused preview regressions passed 4/4. The package checklist covers part bounds, font labels, wireframe and built-in effectors. Live app/game acceptance remains pending.
- The updated per-file SHA-256 manifest and candidate pointer are `artifacts/publish/Gizmo86/win-x64/build-manifest-2026-11-17.json` and `artifacts/candidate-builds/CURRENT.md`. No Git commit or push was made.

## 2026-11-17 free-camera candidate

- The prior branch and artifact audit found no separate source version ready to merge. The new implementation is built from the current working source; historical packages remain preserved.
- Added a disabled-by-default free-camera experiment under Graphics settings. The 32-bit helper validates the PC fingerprint, call instructions at VA `0x449B9A` and `0x449BC4`, and the original matrix builder prologue before patching. It reuses Pitfall's matrix builder and does not write guessed camera-manager, FOV, or clip fields.
- Candidate: `artifacts/candidate-builds/free-camera-experiment-20261117-r1`; one-run test sheet: `FREE-CAMERA-TEST.html`; source evidence and limits are in `docs/SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md` and `docs/IN-GAME-DEBUG-RENDERING.md`.
- Desktop and CLI Windows x64 publishes, the x64 launcher, and i386 helper built successfully. Focused `DisplayShimTests` passed 24/24. The package has 431 SHA-256-verified files.
- Pitfall gameplay acceptance remains pending. No source commit or push was made; the candidate manifest identifies the base commit and notes that current working-copy changes are included.

## 2026-11-17 JBSP partition preview follow-up

- Rechecked source refs: `main` remains the only source branch and matches `origin/main`; there was no other source version ready to merge. Existing dated folders remain packaged snapshots, not patches.
- Added a separately labeled Files preview for empirically reconstructed JBSP spatial-partition polygons, with bounded range/owner/plane/vertex checks. The view opens in wireframe and restores the user's previous preview mode when leaving it.
- Revalidated all 90 extracted PC level blocks through the new decoder: 30 have previewable polygons, 60 valid blocks are empty, and no non-empty block failed. Counts: 730 polygons, 2,888 source vertices, 1,428 preview triangles.
- Candidate: `artifacts/candidate-builds/pc-jbsp-partition-preview-20261117-r1`; paired Files and free-camera checklists and a 428-file SHA-256 manifest are included. Desktop/CLI self-contained publishing, launcher, and i386 helper builds succeeded. Focused reader tests passed 6/6 and the Desktop Release build completed without warnings/errors.
- This view is not the rendered level surface, assembled entity scene, Havok collision data, or an in-game collision overlay. Live app/game acceptance remains pending. No commit or push was made.

## 2026-11-17 follow-up — read-only bounds observer candidate

A fresh Git check found only main and origin/main, both at
31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0. The project’s other dated versions
are packaged snapshots, not mergeable branches; no additional source merge was
available. Existing r2 and standard-publish packages remain untouched.

A new isolated pc-jbsp-bounds-observer-20261117-r3 package carries the current
Desktop source with a read-only per-instance AABB snapshot in Developer Tools.
The source evidence is documented in
docs/research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md and
docs/IN-GAME-DEBUG-RENDERING.md. These bounds are not proven exact collision
shapes, and r3 does not draw them in the game. FREE-CAMERA-TEST.html now
includes the readout for the next one-run acceptance; JBSP-TEST.html still
covers the Files feature set.

The r3 package includes the refreshed Desktop assembly, the unchanged launcher,
D3D9 helper and CLI payload, and per-file SHA-256 manifest. No automated tests
or live game acceptance were run for this increment. Source remains uncommitted;
no commit or push was made.

## 2026-11-17 follow-up — in-game instance-bounds candidate

- Rechecked Git branches: only `main` and `origin/main` exist, still at
  `31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`. The dated candidate folders are
  packaged snapshots, not branches or clean patch sets. There was nothing
  additional safe to merge; all previous candidates remain unchanged.
- Added the opt-in `Show instance AABBs (debug)` setting and a read-only D3D9
  renderer for up to 192 candidate per-instance AABBs. The observer is limited
  to the matching PC executable and checks the live player/world/level and
  entity-list header before and after its bounded read. It refreshes at 500 ms,
  draws red depth-tested lines, and never writes game memory. The exact world
  coordinate interpretation and collision semantics still need live acceptance.
- Candidate: `artifacts/candidate-builds/pc-instance-aabb-overlay-20261117-r4`.
  The earlier candidates and standard publish were preserved. The build has a
  431-entry SHA-256 manifest and paired runtime/Files checklists (432 files
  total including the manifest).
- Native x86 helper compiled with the expected D3D9 exports. Desktop Release
  built with zero warnings/errors. Focused config round-trip passed 1/1.
  Pitfall was not launched; overlay visibility, alignment, and performance are
  not verified. No commit or push was made because the working tree contains
  many unrelated project changes.

## 2026-11-17 follow-up — PC ARC export and r5 candidate

- The only source branch remains `main` at the same base commit as `origin/main`;
  the dated folders are packaged builds, not independent source branches. No
  source merge was available. This candidate was rebuilt from the accumulated
  working tree, with its uncommitted state called out in the manifest.
- Added `.jbsp.obj` export for measured partition polygons. Empty valid levels
  continue to export raw and exact JBSP data without invented geometry. Restored
  Nicole's known NPC rig association before the existing player-rig fallback
  when player-palette joints exceed the NPC rig.
- Updated the measured PC ARC census: `binaries.arc` contributes one PS2 ICN
  model and two Xbox XPR0 textures. Timer CSV assertions now match the frame
  columns and millisecond format; duplicate input bindings remain allowed as
  the UI warning policy specifies.
- Full Core suite passed: 1,195 passed, 12 optional loose-texture tests skipped,
  0 failed. The Release solution built with 0 warnings and errors.
- Candidate: `artifacts/candidate-builds/pc-arc-jbsp-obj-preview-20261117-r5`;
  paired checklists and a per-file SHA-256 manifest are included. Live app/game
  acceptance remains outstanding. No commit or push was made.
## 2026-11-17 follow-up - r6 raw JBSP and font-key inspection

- Rechecked source branches: only `main` and `origin/main` exist, both at base commit `31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`. Other versions are dated package snapshots rather than mergeable source branches, so no source merge was available.
- Added a bounded raw sample for JBSP's first array in the text and JSON paths, retaining record offsets and three raw words while avoiding an unsupported semantic label. Added tentative paired font-key-half printable-ASCII candidates.
- Built the cumulative isolated candidate at `artifacts/candidate-builds/pc-arc-jbsp-raw-sample-font-pairs-20261117-r6`. Previous candidates and the standard publish remain unchanged.
- Verification and caveats are recorded in [the r6 release report](RELEASE-CANDIDATE-2026-11-17-r6.md). No live gameplay acceptance, source commit, or push was performed.
## Candidate package payload audit — 2026-11-17

- Completed a read-only SHA-256 comparison of every file under each candidate Data payload. Of 78 candidate directories, 69 contain a game-data payload and 9 do not.
- All 69 game-data trees have distinct relative-path, length, and hash fingerprints. There are no exact duplicate Data payloads to merge or remove.
- Shared launcher or Desktop assembly hashes are not sufficient evidence for combining packages: the payloads differ, and candidates may have different runtime configurations or test scopes.
- The source ref check remains unchanged: only main and origin/main were present at the same base commit; no separate source branch or patch was ready to merge.
- No candidate packages were changed or deleted. Keep the isolated candidates as historical/test builds until a separately verified content review identifies safe duplicates. This is an inventory result, not a source merge.
