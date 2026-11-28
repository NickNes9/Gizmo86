# Gizmo86 release-readiness goal — 2026-11-13

## Goal

Prepare one coherent Windows x64 candidate from the latest source, retain the accepted behavior, close source-level issues that can be finished safely, and make every remaining acceptance gap visible before calling anything a release. The installed Pitfall data remains read-only. Runtime patches stay behind their documented build and evidence gates.

## Audit findings

- The writable candidate folder is not the canonical Git checkout. The protected `D:\AI\Projects\Gizmo86` source is newer in eight existing source files and contains two additional source files; 16 documentation/data files also differ. Publishing the older candidate unchanged would omit later work.
- The candidate contains the UI redesign from this session and two candidate-only research notes. Preserve those while bringing in current source and documentation.
- The roadmap identifies unresolved live-game acceptance: final-item inventory wheel/selector behavior, Stink Bomb gating and removal, maximum-health meter redraw/layout, gamepad gameplay actions, and roster defects. These cannot honestly be closed with a compile alone.
- App-only items still needing acceptance include statistics CSV with populated gameplay data, randomizer manifest round-trip, read-only developer telemetry while attached, and the PS2 book/icon preview appearance.

## Work plan

1. **Reconcile the candidate with the latest source.** Sync the current source/docs from the protected main folder into this writable copy without deleting candidate evidence. Preserve the updated UI shell and candidate-only research. Review the latest UI bindings after sync so no current commands disappear.
2. **Complete one source-level closeout stage.** Take the highest-confidence functional fix in the roadmap that can be implemented without changing or guessing game memory behavior. Add focused regression coverage only where it protects a real code change.
3. **Run the release checks.** Build the Windows x64 Desktop and CLI packages, run the core regression suite and the safe read-only CLI verification flow, then record results and any failures. Do not launch or patch the installed game in this pass.
4. **Assemble one review package.** Include Desktop, CLI, portable Settings, clear launch instructions, a file/hash manifest, and a checklist that distinguishes accepted, implemented, failed, and untested features.
5. **Close live acceptance separately.** Use one-game-run checklist items for the known HUD, inventory, controls, roster, and attached-memory checks. Do not label those features released until the relevant live results are recorded.

## Current stage

### Stage 1 — source reconciliation: complete (2026-11-13)

- Brought the candidate up to the latest readable main-source implementations for the PE inspection command, sampled health-zero event tracking, health/level telemetry wiring, and model-surface rasterizer.
- Merged the current `SetInstanceFlags` research entry into the candidate’s expanded function atlas, retaining the candidate’s statistics entries.
- Preserved the candidate UI redesign, movement-estimate telemetry, and refreshed bounded caller-input analyzer.
- Synced the current research and test-session documents while keeping the candidate’s schema-2 caller manifest and fingerprinted lookup together.
- Added dated provenance notes to the research index, asset/function lookup, free-camera research, and runtime-function plan. The note distinguishes statically recovered script arguments from executed behavior or a callable native route.
- Compared SHA-256 hashes for the six source files copied from main and the fifteen synced research/test documents. All six source files match; eleven documents match, while four research documents intentionally differ because they now include the candidate-specific refresh notes.
- Confirmed the one-run checklist artifacts, UI redesign notes, release plan, and static lookup artifact are present. Confirmed the global launch button remains bound to `LaunchGameCommand` without disabling it based on `CanRunLaunchAction`.

No Pitfall gameplay session or game-memory write was performed during source reconciliation.

### Stage 2 — source-level closeout: complete (2026-11-13)

- Added focused PS2 model-preview coverage for blending the uniform semi-transparent book-card plane while retaining per-pixel cutout behavior for mixed-alpha textures.
- Fixed the single-candidate Nicole rig inference path: palette indices beyond the NPC rig now get the existing named-joint proof before the preview rejects the source rig.
- Updated stale keyboard binding and timer CSV expectations to match the accepted duplicate-warning behavior and the current frames columns.
- Added a test-only recovery-root injection for display settings. Production calls still use the existing `%LOCALAPPDATA%\Gizmo86\backup` location; tests use a workspace-owned temporary folder.
- Refreshed the installed-archive census for PS2 ICN and Xbox XPR0 classification: 1,798 model-kind entries and 1,705 texture-kind entries. Added a read-only test for the three `binaries.arc` icons and documented why the recognized extensions are kept on their original names.
- Focused regression set passed: 36/36. Full available suite passed: 1,152 passed, 12 skipped, 0 failed. The registry-writing `GameSettingsWriterTests` class was excluded because this session denies HKCU writes; 12 loose-reference tests skipped because the extracted `GIZMO86_LOOSE_TREE` was not configured.

### Stage 3 — release verification: complete (2026-11-13)

- Release-published the Desktop and CLI for self-contained `win-x64`.
- Rebuilt the Direct3D helper from source and verified it is i386 with undecorated `Direct3DCreate9` / `Direct3DCreate9Ex` exports. Built and verified the x64 Windows launcher.
- Ran the candidate CLI against `D:\Games\Pitfall - TLE`: scan identified 16 of 20 archive-looking files as ARC archives (the four known bitmap files are correctly reported as non-ARCs), dry-run catalog export succeeded, and read-only inventory captured 2,168 physical files / 16,322 contained assets.
- Confirmed package file hashes and PE architectures. The app itself and the installed game were not opened in a visual/gameplay session.

### Stage 4 — isolated review package: complete (2026-11-13)

- Candidate package: `artifacts/candidate-builds/release-candidate-20261113/`.
- Launch `Desktop/Gizmo86.exe`; optional CLI is `CLI/Gizmo86.Cli.exe`.
- Package includes the app data payload, the x86 display helper, portable Settings/log folders, this release checklist, and `build-manifest.csv` with SHA-256 hashes.

### Stage 5 — empty-wheel render-path closeout: implemented, needs gameplay acceptance (2026-11-13)

- Static source review found the HUD main layer directly submits measured item-tile transforms outside the already guarded inventory render callbacks.
- Added a narrowly scoped guard that collapses only the measured single-tile transform when all nine validated inventory rows are empty. Unknown states fail open, and no game-memory fields are written.
- Rebuilt the x86 helper successfully. The isolated follow-up candidate is `artifacts/candidate-builds/release-candidate-inventory-wheel-20261113/`.
- This extends source coverage; it does not establish that the user-visible wheel is fixed. Verify disappearance after removing the final item and restoration after granting one item in Pitfall.

### Stage 6 — refreshed UI and combined review package (2026-11-14)

- Reorganized and restyled the desktop shell while preserving Avalonia and existing view models/bindings. The review build was opened and visually inspected across the main workspaces; selected tab accents use the same warm brass palette.
- Updated the root README because it still described models, animations, and audio preview as future work. The replacement describes current capabilities without promising universal decoding or gameplay randomization.
- Added a release-status document separating prior user reports, known failures, source implementation, and current acceptance needs. Expanded the package checklist to cover the desktop UI, file/CLI workflows, and a safe single-game run.
- Added the CLI to the same candidate after confirming its `Gizmo86.Core.dll` hash matches the Desktop build. Added .NET runtime and NuGet dependency license notices, third-party attribution, and a `CURRENT.md` pointer so the review package is easy to identify.
- Smoke-checked the packaged CLI randomizer preview: the same fixed seed/profile reproduced the same 62-level order, a different profile changed its fingerprint, and the output clearly remained preview-only with zero runtime-eligible routes. This verifies only the offline CLI preview contract.
- Exercised the packaged CLI's read-only Bink inventory search on the installed PC copy: 2,168 physical files, 16,322 contained assets, 74 Bink media entries, and the Bink DLL correctly left raw-only/unresolved.
- Original UI review package: `artifacts/candidate-builds/ui-redesign-20261114/`. The refreshed candidate and regression closeout are recorded in Stage 7.
- The candidate is not a public release. The final-item inventory-wheel guard, health-meter redraw, native message styling, gamepad behavior, high-refresh/VSync safety, character edge cases, populated statistics, and selected PS2 previews remain open as listed in `docs/RELEASE-STATUS-2026-11-14.md`.

## Release status

The Windows review candidate has passed source/build/CLI checks, but it is not an accepted public release. The inventory render-path extension is source-implemented and needs one gameplay check. Other user-visible items still need a fresh app or game check: final-item wheel/selector behavior, live Stink Bomb removal, maximum-health redraw/layout, native message styling, reliable gameplay gamepad controls, St. Claire/Nicole cutscene visibility, populated statistics capture/export, and PS2 ICN/book preview appearance. High-refresh-rate and VSync-off behavior remain risky and are not recommended for the acceptance run. The full interactive acceptance list is in the candidate package.

### Stage 7 — current-source regression and clean review package (2026-11-14)

- Published self-contained Windows x64 Desktop and CLI outputs from current source into isolated staging. NuGet reported `NU1900` because vulnerability metadata was unreachable; publishing completed with restored local packages.
- Built Core, Desktop, and Core.Tests in Release. The xUnit in-process runner completed 1,164 tests with 0 failures and 0 errors; 12 loose-tree reference tests skipped because `GIZMO86_LOOSE_TREE` was not configured. `GameSettingsWriterTests` was excluded because it writes to the Windows registry.
- The SDK `dotnet test` command did not complete build orchestration in this managed environment; its `--no-build` run discovered zero tests. The successful count above comes from directly invoking the generated xUnit runner executable.
- Packaging review found the previous candidate included `Desktop/Settings/last-folder.txt`, which contained a local PS2 asset path. The refreshed candidate leaves portable settings empty and includes no game assets or personal settings.
- The refreshed candidate and transfer archive are `artifacts/candidate-builds/release-review-20261114/` and `artifacts/candidate-builds/Gizmo86-Windows-x64-review-20261114-r2.zip`. This remains a pre-release review build: no game was launched and the known live issues above remain open.

### Stage 8 — per-action gamepad unbind and settings-doc accuracy (2026-11-14)

- Added a **Clear** button to each editable gamepad action. It stages the game's `(none)` value for that row through the existing Apply flow, so stale Look-axis assignments can be removed without forcing the user through all-action auto-detect.
- Corrected `AspyrGameSettingsStore`'s stale XML documentation: the store stays read-only, while explicit writes are implemented in `AspyrGameSettingsWriter` and verified/rolled back by `GameSettingsApplication`.
- Recorded the change in `docs/RUNTIME-U04-BINDINGS.md` and updated release guidance to clear Look before controller acceptance when it is not intentionally mapped.
- Published the refreshed self-contained x64 Desktop and CLI package. The candidate manifest contains 436 listed files; all listed hashes match the assembled files, and the transfer archive contains 437 entries including the manifest. ZIP SHA-256: `89B8831A341D20268BDEA34B67D432F15C632D7241D1AAD7AEF103882A93561C`.
- Tests were not rerun for this small UI-only change. The previous regression count remains documented under Stage 7 and is not represented as a test run of revision 3. The gamepad still has no fresh in-game acceptance; this change only makes configuration safer and easier to inspect.
- Current package and exact executable are listed in `artifacts/candidate-builds/CURRENT.md`.

### Stage 9 — current interactive release acceptance form (2026-11-14)

- Audited the existing one-run HTML form and replaced its 2026-11-07 build/CLI paths and inaccurate claim that the production helper carries a bounded render-owner trace.
- Updated the form for review revision 4, the gamepad Clear action, safe VSync-on/60 FPS guidance, current known passes, and unresolved acceptance gaps. It retains browser autosave and JSON report download.
- Added the interactive form to the package root as `RELEASE-CHECKLIST.html`; kept `RELEASE-CHECKLIST.md` as a quick overview. The binary payload is unchanged from revision 3.
- Candidate folder: `artifacts/candidate-builds/release-review-20261114-r4/`. Its 437 manifest-listed files were checked against the ZIP; 438 ZIP entries include the manifest, with 0 content hash mismatches. ZIP SHA-256: `47CACE4F09F5CBC6CE7855D99158DBEDE18AA9119D17557BC54597A5584F7DAA`.

### Stage 10 — pass-through final-inventory trace (2026-11-14)

- Corrected a mismatch between the trace-build promise and the native helper: `InventoryWheelTrace` previously suppressed empty-inventory HUD/selector draws, so it could not reveal which path kept the wheel visible.
- The diagnostic configuration now bypasses the inventory HUD, mapping, selector, cached-list, and measured `HudMain` tile suppressions. It forwards the original render work and logs bounded ownership state, nine-item mask, validation reason, selector gate, and relevant render/matrix path.
- The full-table ownership scan is trace-only; the normal production helper retains its earlier short-circuit scan to avoid adding work to the per-frame render path.
- The normal production build keeps the existing guarded behavior unchanged. The trace build is packaged separately from the public/release review package so diagnostic logging is not mistaken for a release fix.
- Candidate: `artifacts/candidate-builds/release-review-20261114-r5-inventory-trace/`. Native helper build produced an i386 DLL with the expected undecorated D3D9 exports. The package has 437 manifest entries and 438 ZIP entries; both directory-manifest and ZIP-content audits found zero hash mismatches. No game was launched; only the next gameplay capture can show whether this trace identifies the visible draw path.
- The native helper compiled successfully with the trace enabled and was verified as i386 with undecorated D3D9 exports. No automated tests or game launch were performed for this trace-only change; the review build remains pre-release until the listed gameplay and app acceptance gaps are resolved.

### Stage 11 — release-review r6 telemetry unit correction (2026-11-14)

- Corrected the Pitfall process working-set value from the ambiguous decimal label `MB` to the accurate binary unit `MiB`; the value is calculated by dividing the byte count by 1024².
- Rebuilt the self-contained Windows x64 Desktop app from current source and packaged it as `artifacts/candidate-builds/release-review-20261114-r6/`. The CLI, Core, launcher, and normal x86 display helper carry forward from r4; the r5 diagnostic helper remains separate.
- The package contains 437 manifest-listed files; the transfer archive has SHA-256 `72AA45A0103999943F9354168E963B4C4AAEF9257FB130E923920488EAF63770`.
- No automated tests, UI launch, or game launch were performed for this display-unit correction. The value still needs a user glance in Game → Overview, and the other open runtime issues keep this a pre-release review build.

### Stage 12 — release entrypoint and graphics guidance correction (2026-11-14)

- Replaced the top-level README's stale UI-redesign candidate path with the maintained `artifacts/candidate-builds/CURRENT.md` entrypoint.
- Clarified the graphics settings guidance. The UI preserves the requested 1–240 FPS range and VSync toggle, but warns that high-refresh and VSync-off behavior are experimental. Removed the claim that VSync-off with the limiter disabled is verified uncapped behavior.
- Published Desktop and CLI together from current source as release-review r7 after detecting and correcting a Core DLL mismatch during package assembly. The normal display helper was carried forward. The package remains pre-release; no game or app launch and no automated tests were performed for this wording/release-entrypoint change.
- Remaining live issues are unchanged: inventory wheel and Stink Bomb live removal, max-health HUD, native message styling, gamepad actions, high refresh, character edge cases, populated event counters, and PS2 book shading acceptance.

### Stage 13 — visible build identity and clean review package (2026-11-14)

- Added a persistent build identifier under the Gizmo86 wordmark and changed Memory → Developer Tools to show the same identity. This helps distinguish review candidates when an old app window is still open.
- Extended `scripts/publish.ps1` with an optional informational version, then clean-published Desktop and CLI as `review.2026.11.14.r8`.
- Assembled isolated `artifacts/candidate-builds/release-review-20261114-r8/`, refreshed the one-run checklist with the latest user observations, and generated the file-hash manifest and Windows transfer ZIP.
- Build and package integrity are confirmed. No app launch, Pitfall launch, automated tests, or live gameplay acceptance were performed. r8 remains a pre-release review candidate with the known runtime gaps listed in `docs/RELEASE-STATUS-2026-11-14.md`.

### Stage 14 — release guardrail and candidate refresh (2026-11-14)

- Added a visible warning to Controls that gamepad gameplay is not accepted yet, summarizes the reported failure and unintended Look-mode lock, and gives the safe recovery steps (clear Look when unused, connect before launch, apply, restart Pitfall). This is guidance only; it does not claim to repair controller input.
- Corrected the acceptance notes so Stink Bomb's disabled startup is described as requested/source-initialized behavior that still needs live confirmation, rather than a user-confirmed result.
- Clean-published Desktop and CLI together as r9; preserved r8 and the separate r5 diagnostic package. Refreshed `CURRENT.md`, the interactive checklist, package instructions, release status, and the transfer archive.
- Build and package integrity were checked. Per the user's preference, the app/game were not launched and automated tests were not run. r9 remains pre-release until the open live issues in the checklist are resolved or explicitly accepted.

### Stage 15 — PS2 icon shading follow-up and r10 review package (2026-11-14)

- Revisited the exact hash-pinned `memory card icon_ps2.ICN` after the user reported that the brown cover still had a hard triangular shadow. The source asset has 450 triangle-list vertices at 86 exact positions; duplicated positions carry varied normals, with 27 triangles showing a corner-normal pair dot product below 0.95.
- Added renderer-only `PreviewNormals` smoothing for coincident ICN corners with similar directions (dot >= 0.85). It preserves sharp directional breaks, leaves authored `Normals` unchanged for FBX/export, and applies only to the preview data supplied by `Ps2IconReader`.
- Clean-published self-contained Windows x64 Desktop and CLI as `review.2026.11.14.r10`, then assembled `artifacts/candidate-builds/release-review-20261114-r10/` with clean portable Settings/log folders and an updated interactive checklist that asks the user to inspect the shadow correction.
- Package manifest contains 439 files; all 439 hashes and sizes match. The ZIP contains 440 entries including the manifest and has SHA-256 `8C1D996ED69C931B8AE8ACF439ABB208D0844D35DC6E1E7C12391E8150440A68`. Desktop and CLI Core SHA-256 match at `34FBBB87287F0445451658D8E0CC9BCCBF08AB09B5E6644545996F3A42B1E2DD`.
- The publish/build succeeded. No automated tests were run and neither Gizmo nor Pitfall was launched, so the rendering change is source-level only and still needs the user's visual check. The candidate remains pre-release with the open runtime issues listed in `docs/RELEASE-STATUS-2026-11-14.md`.

### Stage 16 — layout-independent empty inventory tracking and r11 (2026-11-14)

- Source audit found that the cached HUD-list enqueue hook identified inventory roots only when widescreen placement was enabled, although empty-wheel hiding is independent of that setting.
- Removed the layout gate from root identification. The existing guard still suppresses only known inventory roots when all nine ownership values validate as empty; unknown inventory state fails open.
- Built the normal x86 display helper and self-contained x64 Desktop/CLI as `review.2026.11.14.r11`, then staged a separate release review package with the change and an updated one-run checklist.
- Built the normal x86 helper plus self-contained x64 Desktop/CLI. Desktop and CLI Core hashes match; manifest size/hash audit reports 439 files with 0 mismatches, and the ZIP has 440 entries. ZIP SHA-256: `69466BF3C6100B34AB14FA4ABC4B71EE953CC2A334EF48CE8CF0F09456C40470`.
- No automated tests, Gizmo launch, Pitfall launch, or visual inspection were performed. Final-item wheel behavior remains unaccepted until the user checks r11 in-game.

### Stage 17 — portable review-package documents (2026-11-14)

- Removed the creator-machine executable paths and local PS2 ARC directory from the interactive checklist. Launch and optional health-watcher paths now resolve from the extracted package folder, and the report records the executable path relative to the package.
- Replaced checkout-relative status and test-plan material inside the ZIP with self-contained review documents. The PS2 preview step asks the reviewer to use their own ARC files and mark the check Not tested if unavailable.
- Kept the app binaries at build identifier `review.2026.11.14.r11`; this is a package portability correction, not a new app build.
- Regenerated the SHA-256 manifest and created `artifacts/candidate-builds/Gizmo86-Windows-x64-review-20261114-r11-portable.zip`. The audit verified all 439 listed files and all 440 ZIP entries with zero mismatches. ZIP SHA-256: `59AA0473D6D0E9EA4B1BEA11BDFE9C3A9DBBC145F3C75383232DA3C19F72F4A7`.
- Preserved the prior archive under a name that marks its local-path checklist as superseded. No automated tests or app/game launch were performed.

### Stage 18 — whole-app UI organization and r12-ui review candidate (2026-11-14)

- Refined the shared dark-stone and warm-gold visual system, game-texture balance, typography, surfaces, focus states, and file-tree selection feedback.
- Reorganized Game, Settings, and Memory section navigation into matching side rails. Files retains its horizontal section tabs so the folder tree, entry list, and inspector keep their working width. Existing commands, bindings, and Avalonia application structure remain intact.
- Added an app-only UI review item and a concise design contract to the package. Updated current-build links and release guidance.
- Built the Desktop and CLI packages as `review.2026.11.14.r12-ui`; their Core hashes match. The Desktop XAML build completed with zero errors. NuGet reported `NU1900` because the vulnerability metadata endpoint was unreachable; restored packages were sufficient to publish.
- No automated tests, Gizmo launch, or Pitfall launch were performed. The new layout still needs the user's visual review; gameplay behavior is unchanged and the existing open runtime issues remain.

### Stage 19 — r13 UI fit and clean portable state (2026-11-14)

- A visual pass of the packaged r12 app found the Randomizer preview list could push its Load/Save manifest actions to the lower edge of a standard window. The list is now bounded so those actions remain visible while longer results scroll within the list.
- Removed the saved browse folder and speedrun timer history from the candidate portable Settings directory. No settings outside the candidate package were changed.
- Published Desktop and CLI as `review.2026.11.14.r13-ui`; their Core hashes match. The packaged app was visually reopened, and the Randomizer bottom actions were confirmed visible. No Pitfall session or automated tests were run.
- Candidate: `artifacts/candidate-builds/release-review-20261114-r13-ui/`. It contains 440 manifest-listed files; the ZIP has 441 entries with 0 mismatches. ZIP SHA-256: `E065201F949E7DA9C162594693CAD9D249F0D85E2C80FFDC39918DB6C6082242`.
- r13 is a cleaner review build, not a finished public release. Known runtime acceptance gaps remain in the current release status.

### Stage 20 — r14 Graphics layout review candidate (2026-11-14)

- Widened the Graphics settings card to use the available page width up to its existing 850 px cap.
- Refreshed the current-package index and release notes. Published Desktop and CLI as `review.2026.11.14.r14-graphics-fit`; no gameplay bindings or logic changed.
- The 440-file manifest matches all 441 archive entries, including the manifest. ZIP SHA-256 is `10201B433576E2E7D069C05565C2066532355D3253BF69F555A4A06FA0B66008`.
- This remains a review build. Pitfall was not launched and no automated tests were run; existing runtime acceptance gaps remain open.

### Stage 21 — layout-independent cached inventory replay suppression (2026-11-14)

- A fresh hook audit found that cached HUD list enqueue/replay interception and cached-root identification were gated by modern widescreen HUD placement, while empty-inventory visibility is also expected in Original layout.
- Keep the verified enqueue/replay hooks enabled in both layouts; keep opcode-0x0C matrix translation limited to modern widescreen placement. Unknown game state continues to fail open.
- Rebuilt the standard x86 display helper and self-contained Windows x64 Desktop/CLI as `review.2026.11.14.r15-inventory-guard`; prepared a new acceptance checklist comparing Original and Modern HUD placement.
- Helper compile validated i386 PE architecture and undecorated `Direct3DCreate9`/`Direct3DCreate9Ex` exports. Package integrity is recorded in the current candidate index.
- This is a source/build correction only. No Pitfall run or automated tests were performed; the user's final-item wheel report remains unaccepted until a runtime check.

### Stage 22 — release blocker audit and safe health-refresh boundary (2026-11-14)

- Re-read the current HUD diagnostics and release checklist before attempting a maximum-health fix. The supported game build exposes verified health storage, but the only inspected LifeMeter update slot consumes a separate script-managed boss-meter provider. The provider is null in the prior trace, and the disassembly image is not fingerprint-linked to the supported executable.
- No guessed call, provider write, child-array walk, or screen-position patch was added. Existing HUD hooks only classify known meter transforms; they do not attribute the detached health pips or identify a player-health rebuild function.
- This audit leaves maximum-health redraw and detached-pip placement open. A fix requires a bounded, read-only capture on the exact supported game build that correlates health-only changes, LifeMeter children, and final draw ownership, followed by verification of any candidate game-thread update routine before calling it.
- Rechecked the controller capture path: `DirectInputGamepadCapture` enumerates buttons, named axes, and POV directions, maps them to Pitfall's documented axis/button code range, and stages them for the existing `pad0`/`gp0_*` settings transaction. No source evidence justifies rewriting the game action map. This confirms the capture/persistence path, not Pitfall's runtime response; the reported nonworking gameplay controls remain an acceptance and device-path blocker.
- The r15 candidate remains the latest app build. The package checklist now directs the reviewer to test r15's production inventory guard first and keep the r5 pass-through trace as a follow-up diagnostic. The refreshed 440-file package manifest and 441-entry ZIP were hash-checked with zero mismatches; the app binaries and native helper are unchanged. The next release gate is live acceptance of the r15 inventory guard and the remaining checklist items; runtime-only defects must not be labeled complete from source inspection.
