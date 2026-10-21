# Custom on-screen gameplay messages

Updated 2026-10-21. Gizmo can show a user-written message over Pitfall without changing game memory or relying on the unstable D3D9 FPS hook. This is separate from Pitfall's built-in tutorial hints.

## Use from the command line

With Gizmo 86 running and the selected Pitfall installation open, run:

```text
gizmo86 control message "Press Space rapidly to swim fast!" 8
gizmo86 control clear-message
```

The duration is optional and defaults to 6 seconds. It can be set from 1 to 30 seconds. Messages accept 1–240 readable characters; line breaks are allowed. A new message replaces the current one. The clear command hides it immediately.

## Display behavior

- Gizmo keeps the message queued until the selected Pitfall executable is foreground.
- A transparent, topmost, non-activating window is positioned over Pitfall's client area, with the message in a dark, bordered panel near the top center.
- The overlay is click-through so it does not take mouse or keyboard input from the game.
- It hides when Pitfall loses foreground and resumes when the game returns. Its visible-time countdown starts or resumes only while the game is foreground.
- The overlay is owned by Gizmo and does not modify Pitfall's gameplay state.

## Implementation and current verification

The CLI and desktop overlay code built successfully, and the user saw the message over the live Session B game. The user rejected the dark bordered panel for gameplay hints and specified the native tutorial prompt treatment, using Pitfall’s “Use [A/D] to grab treasure!” as the reference. Preserve the current panel drawing for a separate future notice use. Exact client-area alignment, DPI scaling, focus changes, and mouse/keyboard pass-through were not checked. The FPS and baseline control checks are recorded in [Session B](SESSION-B-ONE-LAUNCH.md).

The CLI sends a bounded message request through Gizmo's existing named-pipe control protocol. The desktop app validates the text and selected game path, tracks the Pitfall window and foreground process, and owns the overlay lifetime. The CLI and desktop projects are included in the solution build.

## Separate follow-up: built-in hints

Pitfall's `QueueDialogHint(string)` and QuickData contain authored hints, including `Press [SWIM prompt] rapidly to swim fast!`. Those are game-authored hints, not required for custom messages. The QuickData key-to-text record link and safe game-event triggers remain unresolved. A UI composer and game-event or hotkey triggers can be added later; the current first pass is manually triggered through the CLI.

Static source follow-up (2026-10-21): the swim-fast script calls `QueueDialogHint` (table 6/function 352) with key `a100 swimming fast hint`; its stop/kill scripts call `DismissDialogHint` (function 353). In the archived PTLE mod source, `Mods/PTLE_Mods/src/Randomizer/main.cpp:276-292` hooks a version-specific native routine at `0x5412D0`, reads the argument through `EScriptContext::m_scriptStack`, patches the text briefly, and invokes the original with that context. This is evidence of a script-context hook pattern for that mod build only. It does not make function 352 a callable address for Gizmo, establish ABI compatibility with the installed executable, or show how to display arbitrary text. The archived PC virtual-table list names `EUIDDHintCardMenu` (`Virtual tables.txt:303`) but Gizmo does not currently use it. Keep the native-call route closed until the exact installed-build entry point, context lifetime, UI-thread behavior, and dismissal lifecycle are proven.

The D3D9 FPS overlay remains a separate path. One later isolated run displayed 15 / 54 / 15 FPS without crashing; pause and area-transition stability still need acceptance, so it stays disabled by default.
