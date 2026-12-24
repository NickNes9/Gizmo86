# Gizmo86 1.0.2-rc.151 — launcher and mod-manager acceptance

## Start point

Run the root `Gizmo86.exe` from the complete RC151 candidate folder. It should start `Data\Gizmo86.Desktop.exe`; keep the `Data` directory beside the launcher. This candidate is local only. It has not been published, and previous candidate folders are retained.

## In Gizmo

- Confirm the window identifies itself as `1.0.2-rc.151` and closes normally.
- Open **Files → Credits & sources** and confirm the thanks line says **Richard Ham**.
- Open **Files → Mods**. Confirm the page says it only inspects packages and records preferences; it does not load or apply mod content in Pitfall. Toggle a test package and check that its status still says **Enabled · not applied**.
- If the source folder is available, point the Mods page at `examples\community-mods`. The `.croc` example should show Pusca metadata. It is only a declaration example and does not enable the attacks.

## Pusca trace still needed

The existing local log has launch records for Rapid Shot, Fireball, and Heat Seeker, but no correlated Pusca impact/health-change records. Do not infer damage or homing behavior from launch records alone.

With a disposable save and one ordinary enemy, test Rapid Shot, Fireball, and Heat Seeker separately. For Heat Seeker, aim away from the enemy before release. Record whether each projectile reaches the target, whether the enemy reacts, and whether its health changes. Attach the newest `gizmo86-d3d9.log` from beside the game's display helper. Include the level and last action if Pitfall exits unexpectedly.

Use `PLAYTEST.html` to mark results and copy the report. The build/package checks performed while preparing RC151 are recorded separately in the work report; the checklist is for app and gameplay acceptance.
