# Gizmo86 UI redesign handoff — 2026-11-13

## Design direction

Keep the existing Avalonia desktop app and its native game/file integration. Use a restrained charcoal and stone palette with quiet warm-gold accents, consistent card surfaces, clearer text contrast, and compact control sizing. Keep game textures subtle behind the content so they support the identity without lowering readability.

## Layout updates

- Kept the main workspaces in the requested order: Game, Settings, Files, Memory.
- Reworked the persistent header around the Gizmo86 wordmark and the always-available Pitfall launch action.
- Standardized button, text-entry, numeric, checkbox, tab, card, and dropdown styling in the shared window theme.
- Changed muted helper text from low-contrast named grays to readable theme colors.
- Split the crowded Game > Player screen into Resources, Inventory & abilities, Character, and Other cheats pages. Existing bindings, commands, and message entry controls are retained.
- Kept the character preview large in its Character page.
- Grouped the rest of the existing workspaces with consistent nested page navigation and cards.
- Kept the launch action clickable regardless of whether the game path is ready; the hint still explains launch state.
- Retained the existing Gizmo86 application icon.

## Review build

Windows x64, self-contained package:

`artifacts/candidate-builds/ui-redesign-20261113/Desktop/Gizmo86.exe`

Launch that executable to review the redesign. Settings and logs are kept in adjacent portable folders; app dependencies are in `Data`.

## Verification state

The Release publish completed and emitted the self-contained Windows package. This confirms the updated Avalonia markup compiled. I did not open Gizmo or Pitfall, so visual spacing, navigation feel, and live behavior still need your review.

This is an isolated candidate build in the working copy. It has not been copied to the main project or pushed to Git.