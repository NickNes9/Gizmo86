# Release priorities goal - 2026-11-16

Tasks remain in Jira G86. This extends the existing project plan; it does not replace earlier incomplete work. User requests work across all eleven areas, ordered by release impact and difficulty, with careful use of remaining Sol allowance. No automatic numerical token budget or promise of five hours of continuous execution is inferred from account usage.

## Ordered work

1. G86-43 inventory: finish empty selector and wheel lifecycle. Source correction already applied. Review cached rendering and progression behavior before a combined build. Acceptance: empty inventory hides both HUD and menu; grant restores HUD; fifth-item unlock works across reloads.
2. G86-25 health: identify the natural player-health rebuild path using existing captures and disassembly. Acceptance: max-only growth/shrink rebuilds pips and holder in the correct corner without current-health changes or level reload. Do not call the known boss-provider method as a substitute.
3. G86-32 gamepad: trace signed axis/button encoding through capture, persistence, and game consumption. Acceptance: opposite directions and stick clicks remain distinct; release returns inputs to neutral; no unintended Look latch.
4. Native messages: use actual font metrics, texture, and placement through the existing delivery path. Acceptance requires visual comparison to the native prompt.
5. G86-89 performance: preserve stable 60 FPS baseline, analyze high-refresh pacing and existing traces before changing engine scheduling. API thread safety does not imply parallel gameplay.
6. G86-40 randomizer: audit seeded runtime mapping and progression constraints; finish deterministic safe pieces before enabling arbitrary transitions.
7. Characters: isolate cutscene actor visibility and rig/resource ownership; preserve accepted StClair attachment behavior.
8. Statistics: expose only proven events; distinguish observed health/idol deltas from actual kill/death counts.
9. Pickup placement: establish spawn lifecycle, resource identity, coordinate and cleanup semantics before inserting entities.
10. G86-90 debug/script controls: prioritize verified functions with existing callers and exact supported-build ABI.
11. 64-bit/co-op: assess source and ownership requirements; no executable-header conversion or parallel entity ticks without evidence.

## Working method

Finish one measurable change at a time and continue under the user's explicit authorization. Batch several changes into one candidate build; avoid testing simple adjustments. For substantive native changes use focused compilation/validation where warranted. Preserve original source data and existing changes. Research notes record exact source and uncertainty. Reuse Jira issues; never restore the retired HTML Kanban. Mark implementation separately from gameplay acceptance. Use one economical Luna reviewer for the focused inventory audit; reserve Sol for native reasoning and integration.

## First batch

Inventory selector correction and review; health rebuild evidence; input encoding audit. Build after useful changes accumulate, with a precise executable path and combined checklist. No new gameplay success claimed until observed.
## Progress checkpoint

Inventory selector state correction and placement-independent cached-root suppression compile together. Full release packaging remains deferred. User recommends event-driven refresh immediately after inventory changes: BridgeInventoryApply is the shared game-thread integration point; actual native rebuild routine remains unverified.

Input audit: DirectInputGamepadCapture captures a GamepadInputCode plus DirectionLabel, but its documented native registry encoding stores the axis identifier and lets action slots select polarity. Therefore merely storing signed integers would invent an unsupported native format. Next trace the persistence and action consumer, with special attention to axis bindings on digital Look and item actions. No gamepad fix claimed.

Health progress: implemented signature-guarded native tick maximum-change invalidation based on disassembly evidence. Compiled with expanded group diagnostics and inventory corrections; gameplay unaccepted. See HEALTH-RENDER-GROUPS-2026-11-16.md. No full app package published.

Combined batch published 2026-11-16 to artifacts/publish/Gizmo86/win-x64/Gizmo86.exe with BUILD-NOTES-2026-11-16.md and hash manifest. Desktop compilation zero warnings/errors; source/packaged helper hashes match. No game launch. publish.ps1 now builds the helper once per publish instead of accepting stale existing output. Input capture ABI fix included. Native message, randomizer, stats and further engine work remain open.

Native message/font progress: measured 256 glyph records in both PC fonts and exact 180-entry signed pair-adjustment table in Systemfont. Added fingerprint-gated read-only metadata exporter and output; source semantics still unresolved, so overlay style remains unaccepted. Jira G86-1/G86-48 updated. Existing combined executable remains unchanged by this research batch.

Randomizer progress: source adds fingerprint/signature-guarded PC load-request observation at the existing native call boundary. It forwards unchanged destination/flag and logs up to 128 requests with QPC timing. ABI reviewed; staged observer compiled. Published package predates observer; no runtime eligibility or playable randomizer claimed. Details PC-LOAD-REQUEST-TRACE-2026-11-16.md.

Statistics progress: native 146-state catalog, guarded live state/name readout in Developer Tools/control telemetry, and opt-in native state-switch result trace. Desktop compile and i386 trace compile passed before final additive control-JSON fields. No runtime counters claimed. Existing package unchanged. See PLAYER-STATE-TELEMETRY-2026-11-16.md.

Character progress: corrected shared-model palette routing to require the actual player source palette and source bone count. Added exact native caller signature checks and early forwarding when no StClair profile can use the hook. Independent ABI/ownership review passed. Cutscene visuals and FPS untested; not marked accepted. See RUNTIME-U18-STCLAIR-CUTSCENE-VISIBILITY.md.

Performance progress: corrected late-frame recovery that added a full limiter wait after the game was already behind. Source-only pending next batch. Native 60 Hz cap and VSync-off severe stall remain unresolved; no game process was running for this source pass.

Read-only host query reports desktop 3200x2000 at 165 Hz on Intel, plus RTX4070 Laptop GPU. Added actual selected D3D adapter identity logging without changing selection. This does not prove game GPU or performance. Late-frame pacing correction independently reviewed; next batch compilation/packaging pending.

Pickup work: read-only registered entity inspection implemented in CLI/control API and Developer Tools. Loaded registration signature, map traversal, identity/world and post-read consistency checks; explicit non-atomic/no-spawn status. Backend/CLI compile passed before UI exposure; final package pending. Collision-free live placement remains open.

Batch 2 Windows Desktop+CLI self-contained publish succeeded. Normal native helper451072 bytes, expected i386 exports; packaged/helper hashes matched. Includes entity UI/control reader, player-state telemetry, character palette isolation, late-frame recovery, adapter logging and load observer. docs/ui/single-run-runtime-checklist-2026-11-16.html and packaged TEST-CHECKLIST.html target this build, fresh browser storage key and 60 FPS/VSync-on baseline. Gameplay unaccepted. No user data or old checklist results deleted.

Font checkpoint/correction: completed Core fingerprint-gated PC metadata reader and CLI `font inspect-game` JSON export. Native loader proves 255 declared character records, correcting the earlier 256 interpretation. Both original resources exported; Core+CLI build zero warnings/errors; independent review found no concrete parser/overwrite bug. Exact field widths and raw pair table are documented; native message styling remains open. This source increment is not in the already published batch2 Desktop package. No new task or feature area added. User narrowed continuation to the existing eleven-area list; do not expand scope. Goal tool currently reports usageLimited, so only the in-flight font increment and its documentation were wrapped up; no claim that the broader objective is complete.

Explicit three-fix follow-up: reviewed inventory guards, native health dirty-byte lifetime and StClair source-palette isolation. Added bounded post-tick/preserved-draw observations, published one combined build and focused nine-check sheet. No new feature area or gameplay acceptance. See THREE-FIXES-HANDOFF-2026-11-16.md.
