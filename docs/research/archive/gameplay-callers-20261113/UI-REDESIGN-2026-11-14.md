# Gizmo86 UI redesign — 2026-11-14

## Design direction

Keep Gizmo86 a focused desktop toolkit for Pitfall players and modders. Use a restrained charcoal and moss palette with a bronze accent, subtle game-texture backdrop, clear type hierarchy, and compact controls. Preserve the app's existing feature logic and Avalonia desktop framework.

## Changes

- Unified the workspace navigation around the top row: Game, Settings, Files, Memory.
- Standardized the left section rail across all four workspaces. Files now uses the same section navigation as Game, Settings, and Memory.
- Refined the shared palette, selected states, labels, focus borders, status panels, and card surfaces.
- Reduced default button, text-entry, selector, and toggle heights, plus page gutters and card padding, to keep more controls visible at once.
- Shortened the default window height so the settings action bar fits within the Windows work area on the reviewed display.
- Added a Controls page heading for a clearer context when editing keyboard and gamepad mappings.
- Matched the inventory and export dialogs to the main app's palette and control sizing.

## Review and build

- Built as `review.2026.11.14.r20-ui-unification`.
- Preview executable: `artifacts/candidate-builds/ui-unification-20261114-r20/Desktop/Gizmo86.exe`.
- Opened the preview and visually reviewed Game → Overview, Settings → Display, Settings → Controls, and Files → Assets.
- The preview remained on Game → Overview afterwards. Pitfall was not launched.
- No automated test suite was run. This work is a Desktop UI preview; it does not replace the complete r19 Desktop + CLI release-review package or close the remaining gameplay acceptance items.

## Framework decision

Avalonia already supports the required desktop window, navigation, and control layouts. The redesign did not identify a framework limitation that would justify a UI rewrite, so keeping Avalonia avoids a large migration and preserves the existing app behavior.
