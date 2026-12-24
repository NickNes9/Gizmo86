# Release shortlist work — 2026-11-30

This note tracks the six release-priority areas discussed for this work session. A source change or code review is not gameplay acceptance; items needing a Pitfall run remain open until observed in-game.

## 1. Exit Pitfall / R6025 — G86-122

**Source state:** `Gizmo86.Next` validates the selected Pitfall process and its owned main window, posts `WM_CLOSE` asynchronously, queries the exit code from the retained Windows process handle, and logs elapsed time until the process exit is observed. It deliberately does not force-kill the game. This avoids blocking Gizmo on Pitfall's window thread while the game is loading and avoids the .NET `Process.ExitCode` failure seen when attached to an externally started game. The elapsed value is diagnostic and bounded by process-poll timing.

**Remaining:** the R6025 pure-virtual-call root cause is not established. No matching dump or call stack is available, and the source review does not justify changing native shutdown/destructor behavior. A later close attempt must record whether the dialog recurs and capture its module/stack if it does.

## 2. Independent Magic Crystal — G86-117

**Source state:** the feature remains a Coconut-backed projectile adapter (`0x984B0C66`), with the held and thrown model using the same Crystal resource and render scale. If throw-time identity is not ready, the exact factory candidate is retained and the impact hook retries a guarded bind before the native teleport. This is not an independent Crystal projectile. The actual launch particle emitter is also unresolved.

**Remaining:** identify a supported native projectile class and launch effect, then verify one complete aim/throw/model/effect/impact sequence. Do not substitute a guessed class or change ordinary TNT/Coconut behavior. The asset census and prior trace limits are recorded in `MAGIC-CRYSTAL-INVENTORY.md`.

## 3. Clean Windows install and settings ownership — G86-97 / G86-94

**Source state:** the publisher creates a self-contained Windows launcher and `Data` payload with a manifest and checksums. Settings apply validates Gizmo's ownership record, preserves external changes, can restore only exact previously owned bytes after confirmation, journals recovery, and verifies the result before launch.

**Change in this work:** unexpected failures in the asynchronous apply/launch workflow now go through Gizmo's visible status and event-log path instead of escaping the UI handler. The bottom status line now ellipsizes long messages and exposes the full text on hover, while the event log retains the complete diagnostic.

**Remaining:** clean-folder launch, first apply, restore/retry, and recovery-folder behavior still need one supported Windows runtime session. This source review does not establish a clean-install pass.

## 4. Gameplay statistics — G86-106

**Source state:** `Gizmo86.Next` samples the game from its application-wide live pulse, not only while the Statistics page is open. The observer covers player state/movement, health, idol balance, inventory ownership, projectile launches, ability changes, and enemy deaths. Projectile launch events are classified into TNT, Sling, and Magic Crystal counters from the factory argument; unrecognized types stay in an explicit unclassified bucket. Kill All command-confirmed counts are stored separately from native enemy-death events. The UI and retained run ledger expose evidence-source limitations rather than claiming every death is player-attributed.

**Evidence:** the local session event log contains 13 player-attributed kill records and 53 Kill All-attributed death records across prior sessions; Kill All remains explicitly excluded from player kills. The latest Nov 30 run recorded movement/jump observations but no enemy deaths. This supports the implemented event path without asking the user to repeat already-confirmed kills.

**Remaining:** confirm the separate TNT and Sling totals against a live run; preserve the observed-source labels and classify any new enemy/projectile types only from evidence. Existing user-confirmed checks should not be repeated without a code change or regression reason.

## 5. Gamepad failure containment — G86-10

**Change in this work:** the active WinForms Controls page now catches controller discovery and capture failures, logs their type/message, and reports that no bindings changed. Captured bindings are committed only after a complete input reading returns.

**Limit:** this contains managed/COM/driver exceptions from those optional UI operations. It cannot catch or prove safety against a native access violation inside a faulty driver. A controller-present run is still needed before claiming broad hardware compatibility.

## 6. V1 coverage and release readiness — G86-80

The current publisher and runtime safeguards are source-present, but the unresolved Crystal behavior, R6025 diagnosis, and clean-install/gamepad acceptance prevent calling the entire release surface verified. This note is the current source/evidence crosswalk; it does not close Jira items or claim an RC has been built.

## Work performed in this pass

- Added safe error reporting and event logging around DirectInput discovery/capture in the active Controls page.
- Added a final exception boundary around the settings apply/launch UI workflow.
- Made long apply/launch messages readable via a bounded status line with full-message hover text.
- Reconciled existing source behavior and evidence limits for exit, Crystal, statistics, packaging, settings ownership, and controller handling.
- Unified the held/thrown Crystal render scale and added an exact-candidate impact-time identity retry for the guarded teleport.
- Replaced the attached-process exit-code read with `GetExitCodeProcess`; documented the remaining R6025 evidence gap.
- Added close-request-to-observed-exit timing so a slow shutdown during loading can be measured from the event log.
- No release candidate was built and no runtime behavior was claimed as verified in this pass.
