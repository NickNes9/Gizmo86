# Gizmo86 UI refinement — r16

## Intent

Make the whole desktop app feel like one clear tool: obvious workspaces, a persistent game launch action, readable status, compact controls, and page content that stays inside the available width. Keep the existing dark game-inspired treatment restrained so it supports the controls rather than competing with them.

## What changed

- Shifted shared colors from green-heavy black to neutral charcoal stone. Warm gold remains the cue for selection, focus, and primary action.
- Standardized the shared title hierarchy, surfaces, borders, hover states, and keyboard focus feedback.
- Reduced common control heights and tightened navigation/page spacing to cut visual clutter while preserving readable labels.
- Reserved width for the persistent `Launch Pitfall` action and capped the status text area.
- Set the 15 main vertical page scroll areas to use their available width, with vertical scrolling retained. Files keeps its horizontal section row and three-pane asset layout.
- Kept Avalonia because it already supports the current workspace shell, native controls, and file/model/audio preview surfaces. A framework rewrite would add risk without solving a demonstrated limitation.

## Scope and evidence

This is a presentation pass. It does not change commands, bindings, process access, game behavior, or the player data path. The desktop project compiled and the r16 app opened. The default window and a narrower window were visually reviewed; the launch action and overview cards remained visible within the captured window. The user's acceptance is still needed for Files, nested Player/Memory pages, keyboard focus, and overall preference.

No Pitfall process was launched and no automated test suite was run for this UI pass.
