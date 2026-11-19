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

### Native-art candidate inspection (2026-10-24)

The preserved PC texture export was inspected with Gizmo's `texture export` reader. `book_page_just_border1` (texture entry 1289, 66,607 bytes) is a full parchment handbook page with a decorated footer; `book_card` (entry 966, 17,442 bytes) is a dark square card surface; `book_card_bg_plane` (entry 1396, 1,131 bytes) is an 8×8 plain background; and `book_ui_loading_border` (entry 1053, 9,263 bytes) is a thin divider. None is identified by the game data as the bottom-center tutorial hint panel, so none is being substituted into the custom overlay. The `font_pitfall_harry_s24_p0` texture is a 512×512 glyph atlas, but the `fonts.arc` records still do not provide a decoded codepoint-to-atlas map or advances/kerning. These are useful references, not a verified implementation asset/font pairing.

**Provenance:** the original entries are from the preserved PC `Game/data/textures.arc` export under `artifacts/workspace-archive/PersonalProjects-20261016/Gizmo86-stage1-raw-export/Textures/`. Texture names, archive-entry IDs, lengths, and signatures are indexed in `Gizmo86-stage2-raw-export/inventory.json`. The PNG previews were produced locally by `Gizmo86.Cli texture export`; the archive payloads and installed game were not modified. The remaining step is to identify the actual UI owner/material used by `EUIDDHintCardMenu`, plus the text-run font mapping, from matching-build renderer evidence before styling the overlay.

### G86-48 style follow-up (2026-11-06)

No source styling change is justified yet. The current extracted inventory and existing renderer notes do not identify a native bottom-center tutorial plaque asset/material or provide a decoded text font mapping with advances and vertical metrics. The available parchment/card textures are named handbook/menu assets, not proven hint-panel resources; the `font_pitfall_harry_s24_p0` atlas alone cannot safely be treated as a system font or laid out with guessed measurements. Therefore `GameMessageOverlayController` keeps its current notice panel until those exact resources and measurements are established.

**Safe next evidence:** identify the `EUIDDHintCardMenu` owner's material/texture and capture its screen-space bounds and alpha from the matching installed build; decode the `fonts.arc` glyph IDs, atlas rectangles, advances, bearings, baseline/line height, and pair positioning used by the “Use [A/D] to grab treasure!” tutorial prompt. Then compare an overlay capture against that prompt. This source-only pass did not launch the game, alter game data, or run tests/builds.
### User reference clarification — 2026-11-07

The visual target is Pitfall's tutorial prompt “Use [A/D] to grab treasure!” — its native prompt box, font, and position. Do not use the separate “Crash Site” level-title plaque as the style reference. The current dark bordered overlay remains useful for a separate notice use, but it is not an accepted gameplay-hint treatment. The app-only checklist now names the correct prompt. The exact `EUIDDHintCardMenu` material and font metrics are still not established, so the native-style fix remains open and no guessed texture/font substitution is shipping.

## Native-font prerequisite checkpoint - 2026-11-16

See FONT-RECONSTRUCTION-RESEARCH.md, corrected native layout section: completed the two-profile metadata reader/export and corrected the earlier 256-record interpretation to 255 declared characters. This supplies measured atlas spans and spacing fields; it does not fix the overlay style. No guessed native-call ABI or font/texture substitution was enabled.

Further static owner trace in the same historical PC image: initializer 0x59D440 looks up the definition (literal `UIDDHintCardMenuDef` at 0x89B954) through 0x63A720, resolves the selected record with 0x63A8D0, and stores it at owner+0xB0. Routine 0x59D530 stores its second argument at +0xB4, obtains a resource of type 0x87764092 through 0x621120, and creates an item via 0x5DEE40. Routine 0x59D630 reads record+4 for its 0x444730 construction call. The resource type, record field meanings and their relation to tutorial font/material remain unresolved; these addresses are source leads, not approved callable functions. Original data unchanged and no game launched.

## Gameplay hint path separated from the hint-card menu - 2026-11-17

DaveUltra's Ghidra function index identifies the script entry points. The preserved European PC image (SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`, base `0x400000`) shows both script paths, `0x5411D0` and `0x5412D0`, dispatching through the active main game's virtual slot `+0x1C` after checking game type 1. The EMainGame constructor at `0x514920` installs vtable `0x888E80` for that slot, which resolves to `0x51AF90`. That routine explicitly looks up `DialogStrings` at `0x51B038`, resolves a row at `0x51B0CD`, and logs `EMainGame::QueueDialog` / `EDialogEventData` on failures. The exported PC QuickData `ui` resource (SHA-256 `1707c0f062dc3f314fd3b96617fa6502a15189239170ee7757d0ef01023c5936`) contains the swim-fast key at file offset `0xEB93`.

The separate `EUIDDHintCardMenu` lookup really does use `UIDDHintCardMenuDef` (QuickData string at `0x102CA`; relocated pointer in the table descriptor at `0x9D38`). Its `0x59D530` call passes the exact stored CRC for `fonts.arc/pitfall_harry` (`0x87764092`); it is a resource key, not an unidentified type. The surrounding QuickData keys include topics such as butterflies, camera, cave-ins, and crystal walls. This identifies the font on the card route; it doesn't prove that the queued gameplay dialogue uses the same font or plaque. Continue from the consumer of `EDialogEventData` and its draw path before reusing any texture. No native function was invoked and no game files were modified.

## Gameplay plaque and font identified - 2026-11-17

The gameplay path **does** use the Pitfall Harry font and the `book_card` texture. Earlier sections left those unconfirmed because the hint-card menu was the only renderer traced at the time. The following trace is from the same preserved European PC module and the locally exported PC archive index:

| Evidence | What it shows |
| --- | --- |
| `QueueDialogHint` at `0x5411D0` / `0x5412D0` passes the hint flag to EMainGame; `0x51B1F9–0x51B20E` writes dialog mode 3 for that flag | Native gameplay hints have their own layout mode within the general dialog renderer. |
| `0x51B295` enqueues the event; `0x516BD0` dequeues it, `0x516C27` constructs `EDialog`, and `0x516CD9` supplies the event text, mode and timing to `EDialog_Setup` | The resource loads below belong to the gameplay dialog consumer, not just the hint-card menu. |
| `EDialog_Init` at `0x443090` loads CRC `0x87764092` into `EDialog+0x08` | Font: `fonts.arc/pitfall_harry`; atlas: `textures.arc/font_pitfall_harry_s24_p0`. |
| `0x4431BA–0x443207` loads CRCs `0xA6468109` and `0x8A8AE230` into `+0x64` and `+0x68` | The exact stored texture names are `blankwhite` and `book_card`. |
| `0x444300–0x444417` binds `+0x68` and submits the mode-3 background quad at UVs spanning 0–1, with white tint and opacity multiplied by 0.65 | Use `book_card` for the plaque. Its prior resemblance to a handbook card was not sufficient evidence to select it; the gameplay draw now proves the association. |
| `0x443688–0x4436AC` uses a normalized bottom margin of 0.075 (reference at 0.925), adjusted by the text and vertical layout. `0x443653–0x443665` centers the text horizontally. | Baseline for viewport placement. Do not hardcode the reference screenshot's pixel coordinates. |

`0x443BA0` draws the background before the text and passes the current dialog color to the text renderer. The texture and font identity are static findings; exact fade timing and viewport/scaling parity still need a live reference capture. Existing overlay style is unchanged. A client-side implementation can now load these two resources from the selected PC install; it does not need to enqueue a forged script context or distribute game assets. Credit: DaveUltra's Ghidra project for named functions, the preserved PC module described above for the control flow, and the PC ARC inventory for stored CRC verification.

## PC hint style implemented - 2026-11-17

Printable ASCII custom messages now draw in the Pitfall Harry bitmap font over the original `book_card` texture. Gizmo reads the font and texture archives from the selected game executable's data directory and caches the decoded art for that install while Gizmo is open. The notice panel is retained for unavailable assets and characters outside the verified printable range. The message response identifies which treatment is in use. Focus pauses the display countdown as before, and a new game process does not inherit a hint from the prior process.

The view uses centered lines, a bottom anchor at 92.5% of client height, a 65% plaque opacity multiplier, and a short fade at either end. Padding, multiline wrapping, ink tint, and fade timing are Gizmo approximations. Glyph cell orientation was checked against Gizmo's own decode of the PC atlas and a glyph montage: the decoded rows are in metadata order, but the pixels within each 42-pixel cell must be flipped vertically. The archive list confirmed all three named inputs in the stock PC install; the Desktop project compiled with zero warnings and errors. No Pitfall gameplay or overlay capture was performed for this change. Next acceptance: compare a custom copy of “Use [A/D] to grab treasure!” with the native hint at the same resolution; check punctuation, placement, clipping, alt-tab, fade, and pointer pass-through.
