# Session C — one-launch confirmation run

Prepared 2026-10-23 for the latest Windows x64 build. Live inventory HUD acceptance is complete for the empty-inventory state; the other results below retain their stated scope.

## Health follow-up — maximum clamp and detached bars

The `health-onehp-20261023` candidate was exercised. The user reports that 1/1 is not available in the visible game. The helper log nevertheless sampled 1/1 and later sampled 1/2, so run a timed readback to distinguish a transient write from a stable game value. The existing private HUD refresh still skips safely because the LifeMeter provider is null. Do not treat the old candidate as a fix for maximum-health display.

```powershell
$root = 'D:\AI\Projects\Gizmo86\artifacts\candidate-builds\health-onehp-20261023'
$cli = Join-Path $root 'Cli\Gizmo86.Cli.exe'
& $cli control status
& $cli control health read
& $cli control health set 1 1
& $cli control health read
Start-Sleep -Milliseconds 1000
& $cli control health read
& $cli control health set 9 10
& $cli control health read
```

Record the starting health and canteen values so they can be restored. For 1/1, compare the immediate readback with the read after one second; do not take a hit. For 9/10, confirm current and maximum memory values, then observe the meter before and after any game-side bar add/remove event. Record the position of the added bars and whether they remain detached. Confirm canteen values remain unchanged, then restore the starting health pair with `control health set <starting-current> <starting-maximum>`.

The existing candidate includes the matching x64 desktop and CLI, the existing 32-bit display helper staged beside the desktop app, and the selected game-install path. It is separate from the current published release. Its latest health result is documented in [the runtime trace](RUNTIME-HUD-TRACE.md#health-maximum-edit-and-detached-bars--2026-10-23).

## Before launch

1. Start Gizmo 86 from the published folder and confirm it shows the disposable game path.
2. If Gizmo is already open, use its existing instance. Do not start another copy.
3. The profile can be checked without changing anything:

```powershell
.\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control validate .\docs\session-c-confirmation.json
```

4. Apply it only when ready to launch this test run. This sends the listed settings and cheats to Gizmo and Pitfall:

```powershell
.\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe control apply .\docs\session-c-confirmation.json --launch
```

5. Load the usual disposable gameplay save. Keep this run focused; no gamepad testing is included because that issue is parked.

## In-game checks

Record each result beside its item in `docs/TEST-SESSION-PLAN.md`.

- 🟢 **Startup and FPS:** user reports startup and FPS passed.
- 🟢 **Keyboard/menu:** user reports the keyboard menu checks passed. Previously confirmed: Space does not act as Menu Back; Enter confirms menu choices.
- 🟢 **Telemetry:** user reports level and Harry position telemetry passed.
- 🟢 **Timers:** user reports the global timer and per-level visit checks passed.
- 🟢 **Inventory grant/readback:** user confirms Add/Remove passed. 🟢 **Empty inventory HUD:** with the guarded candidate installed, the user confirmed the panel appeared after granting Canteen, disappeared after removing the final item, and returned after granting Canteen again. Candidate helper skips HudInventory only when the verified build is in gameplay, all eight validated ownership rows are empty, and all six quick slots are null; it fails open on any mismatch or occupied slot. Candidate: artifacts/candidate-builds/inventory-empty-hud-20261023/d3d9.dll. This accepts the empty-inventory visibility behavior only; item-wheel use remains separate.
- 🟢 **Canteen meter refresh:** after Canteen was granted, the user used one charge on 2026-10-23 and confirmed its meter updated immediately. 🔴 **Health meter / max-health refresh:** current-health edits update immediately. Max health remains stale, and a bar add/remove rebuild places the bars at screen center. User reports 1/1 is unavailable; the helper log sampled 1/1 then later 1/2, so a timed readback is still needed. The safe private refresh is skipped because the LifeMeter provider pointer is null. `HarrySetMaxLife(int)` followed by `SetHarryCurHealth(int)` in script `a03` is a research lead, not yet a callable Gizmo action.
- 🟢 **Idol counter:** user reports Gizmo's idol counter updates almost immediately.
- 🟡 **Custom message:** user confirms it appears. Its visual style still differs from the native “Use [A/D] to grab treasure!” tutorial prompt; keep the current draw style for a later notice use.
- 🟢 **Timer CSV:** user reports timer CSV works.

## Parked or excluded

- Gamepad remapping, view-lock, and controller detection remain parked at the user's request. Last report: movement/camera via left stick, Run, Strike, and Pause work; item directions and dedicated camera-left/right actions do not.
- Camera-dependent FPS investigation remains parked.
- Do not repeat the known idol/Shaman cutscene crash reproduction.
- Do not test randomizer, multiplayer, shader injection, or other research-only features in this run.

## Later candidate acceptance — widescreen HUD and baseline performance

After the Session C run, the user confirmed the HudRefreshStable candidate kept the HUD in 16:9 without the earlier 4:3 jumps and gameplay stayed at a stable 60 FPS. This accepts the current widescreen HUD refresh/performance behavior for that candidate. It does not resolve the separate maximum-health redraw: current health still updates live, but max-health-only edits remain stale and newly added pips can appear at screen center. Keep the accepted renderer path unchanged while tracing the health-meter rebuild.

## Current readiness note

Live check completed 2026-10-23. The profile used the exact character choice Pitfall Harry, validated, applied, and started Pitfall through the published Gizmo CLI. During that check, the user confirmed the guarded candidate HUD behavior: Canteen grant showed the panel, removing the final item hid it, and granting Canteen again restored it. Original helper, config, and ownership record backups remain in artifacts/candidate-builds/inventory-empty-hud-20261023/. At candidate-build preparation, no Gizmo or Pitfall process was detected; use the separate 1 HP candidate package above for the next run.

