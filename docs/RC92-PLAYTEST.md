# Gizmo86 1.0.2-rc.92 one-run playtest

Use the interactive PLAYTEST.html for statuses, notes, and a Copy report button. It saves progress in the browser and emits a gizmo86-one-run-test-report JSON that can be pasted into chat.

## Suggested order

1. Open the candidate from its Desktop folder. With Pitfall closed, check the app layout, keyboard capture, controls-only save behavior, Randomizer preview, and Files/model workflows.
2. Launch Pitfall once. Use the same profile/save for the item chooser, messages, abilities, object gravity, map completion, timers, widescreen layout, and optional alternate-character check.
3. Return to Gizmo, check Developer Tools and export any statistics CSV if there is a new event worth recording.
4. Mark unavailable or research-only work as Skip; add a short note when the feature is not exposed.

The checklist covers the 27 Jira G86 issues whose current status is exactly **In Progress**:

| Jira | Checklist topic |
| --- | --- |
| G86-80 | V1 asset coverage and package entry point |
| G86-4 | Single current Windows build |
| G86-39 | Overview and Cheats separation |
| G86-7 | Actionable launch blocker |
| G86-8 | Keyboard key capture labels |
| G86-5 | Save controls without display-helper changes |
| G86-93 | Developer Tools workspace |
| G86-41 | Jira remains the project board |
| G86-54 | Live item chooser and page behavior |
| G86-45 | Item switching beyond four slots |
| G86-48 | Custom gameplay message appearance |
| G86-46 | Ability flags |
| G86-110 | Object-gravity modes |
| G86-109 | In-game wireframe |
| G86-56 | Gameplay event ledger follow-up |
| G86-106 | Gameplay statistics and level progress |
| G86-65 | Timer frames and equal-time comparison |
| G86-40 | Seeded randomizer preview |
| G86-84 | Widescreen UI and safe areas |
| G86-36 | Playable humanoid roster |
| G86-78 | FBX export and Blender alignment |
| G86-72 | Skeleton association and hierarchy |
| G86-74 | Skin weights and bind pose |
| G86-75 | Animation association and timing |
| G86-12 | PS2 ARC browsing and previews |
| G86-79 | Placed-level graph preview |
| G86-59 | Pickup-placement readiness |

Research-status tickets are not counted as In Progress. The checklist includes a couple of rows that can be skipped because the work is research-only and has no player-facing action yet.

## Do not repeat

The prior RC91 report passed background statistics capture, jump/double-jump distinction, movement estimates, strike-state capture, survival observations, enemy defeats, generic projectile observation, static Map object counts, and area exploration. Those same checks are not asked again. Stink Bomb remove/default behavior also passed in the prior reported run; only revisit it if it visibly regresses.

## RC92-specific follow-ups

- Speedrun equality: an equal time should have a neutral/blank difference (—), not a “slower” label.
- Map completion: manually mark a level complete/incomplete and check the level/area completion totals persist for the same Gizmo profile/save.
- Pitfall's native save completion flags are not decoded; the Map completion marker is stored by Gizmo and does not edit the game save.
- Separate Sling/TNT shot counters remain unclassified. Do not treat estimated or generic projectile counts as type-specific counts.
- The Randomizer remains a deterministic preview; this build does not apply progression logic or mutate live gameplay.

Build executable: artifacts/releases/Gizmo86-v1.0.2-rc.92-win-x64/Desktop/Gizmo86.exe
