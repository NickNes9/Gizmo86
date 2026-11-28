# Gizmo86 1.0.2-rc.93 one-run playtest

Open PLAYTEST.html from the RC93 Desktop folder. The interactive checklist covers the 26 Jira cards currently in In Progress. Cards already confirmed by the user are pre-marked and are not asking for another run. Research-only or PC-out-of-scope work is pre-marked Skip.

## Run order

1. Open the RC93 Gizmo86.exe; check the app layout and any controls-only save without changing unrelated settings.
2. Select D:\Games\Pitfall - TLE - disposable as the game folder before launching. Do not use the main Pitfall install for the bind-pose roster check.
3. Launch Pitfall once. Perform only the unverified checks: chooser pages, player-attributed kill counter, gravity modes if a safe object is available, randomizer fixed-seed preview, open statistics/timer checks, and the roster sweep.
4. If available, inspect one Blender export and the animation frame count in Files. Skip PS2-only, item-placement, and full placed-level graph checks.
5. Mark each card Pass, Issue, or Skip and add notes. Use Copy report and paste the JSON back into chat.

Previously confirmed and not repeated: kill-all behavior with respawn after level reset, NPC/map teleport, accepted map icons, max-health HUD update, standard telemetry/timers, and general model shading/export. Wireframe and expanded item selection are pre-marked Pass based on prior reports. Known message-style and player-kill-counter issues are pre-marked Issue; no repeat is needed unless visibly changed.

This is a test candidate, not an accepted public release. It has no ZIP. Build success does not prove live-game behavior.