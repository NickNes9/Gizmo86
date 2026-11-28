# Gamepad path audit for release review

Date: 2026-11-14. This is a source-path audit, not live gameplay acceptance.

## User-visible status

The latest reported gamepad behavior is still incomplete: keyboard actions work, but gamepad actions do not respond reliably in Pitfall; earlier observations reported Pause and left-stick camera movement while other gameplay actions failed. Gizmo's controller discovery and capture UI working does not mean Pitfall accepts the saved mapping.

## Settings path traced

1. DirectInput discovery identifies a controller by its instance GUID. The UI displays its friendly name and retains the GUID for the launcher's `pad0` setting.
2. Auto-detect stages the captured input in the pending gamepad action row. Game-supported values are `0` for `(none)`, `1–10` for the launcher's named axes, and `11–30` for buttons 1–20. Opposite movement actions can share one axis code; the action supplies the direction.
3. Apply writes and reads back `pad0` and the twenty `gp0_0`–`gp0_19` values as a settings transaction. Pitfall must be restarted to read the new configuration.
4. The current UI provides a per-action Clear control for removing stale Look assignments without changing other rows.

This confirms that Gizmo has a coherent capture-to-settings persistence path in source. It does not establish that the selected GUID is the one Pitfall sees at runtime, that every DirectInput device maps identically, or that the game responds to those values. The source review did not reveal a justified static rewrite of Pitfall's action map; changing the axis/button table without a new runtime capture would be a guess.

## Evidence and next diagnostic

Source reviewed: `DirectInputGamepadDiscovery.cs`, `DirectInputGamepadCapture.cs`, `GameInputBindings.cs`, `AspyrGameSettingsWriter.cs`, `GameSettingsApplication.cs`, and `GameSettingsViewModel.cs`. The stored-value semantics and slot order are documented in [U04 bindings research](RUNTIME-U04-BINDINGS.md). No current registry snapshot, live controller state, or gamepad gameplay trace was obtained during this audit.

For the next controller check, connect the pad before launch, select the detected controller in Gizmo, clear Look if it is not intended, Apply, restart Pitfall, and record which physical inputs respond. If it still fails, save the selected device GUID and the full `gp0_*` table from a read-only settings snapshot along with Gizmo's gamepad capture status. This distinguishes a failed settings selection from a game-side mapping/runtime failure without inferring button names from one controller.
