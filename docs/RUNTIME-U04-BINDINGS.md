# U04 — keyboard and gamepad binding slots

2026-10-07. What the launcher trace established, and the one step that needs a human.

## Proven from `Start.exe` (read-only static analysis)

`Game\Start.exe` is 32-bit, unpacked, 81.7% non-zero. The registry key path is a single narrow
string at `0x424d4c` (`Software\Aspyr Media\PITFALL The Lost Expedition\Install`), referenced
from exactly three places, all in one function: `0x404463`, `0x4044ef`, `0x404536`.

### The value names are built at run time

The binding names do **not** appear in the binary as strings — neither narrow nor UTF-16. They
are formatted, which is why a string search finds nothing:

| Format string | VA | Expands to |
| --- | --- | --- |
| `k%i_%i` | `0x424b10` | `k<player>_<slot>` |
| `gp%i_%i` | `0x424b08` | `gp<player>_<slot>` |

The first integer is the **player**, the second is the **slot**. This install only ever shows
player 0, which is why the live key names are `k0_0..k0_19` and `gp0_0..gp0_19`.

### The slot order is the loop order

Two 20-iteration loops write the tables:

| Loop | VA range | Table | Format |
| --- | --- | --- | --- |
| keyboard | `0x4043ab`–`0x4043f3` | `[esi + 0x2bf8]`, stride 4, `cmp 0x14` | `k%i_%i` |
| gamepad | `0x4043f5`–`0x40443d` | `[esi + 0x2c48]`, stride 4, `cmp 0x14` | `gp%i_%i` |

Both start the counter at 0 and increment once per value, so **slot index *i* is
`k0_i` / `gp0_i`**. The gamepad table sits exactly `0x50` (20 × 4) after the keyboard table,
which is what a 20-entry `DWORD` array looks like.

That settles the part the earlier research called open: the value-name ↔ index mapping is not a
guess, it is the loop. What is still unknown is **which action each index represents**, because
that mapping lives in the UI, not in the save path.

## The Player Controls page, as measured live

`scripts/research/read-player-controls.ps1` switches tabs and reads the dialog:

- **19 keyboard edit fields** in a column at x ≈ 745, **17 gamepad edit fields** at x ≈ 895,
  paired with `Up:`, `Down:`, `Turn Left:`, `Turn Right:`, `Item Up:`, `Item Down:`,
  `Item Left:`, `Item Right:`, `Toggle Item:` (keyboard side) and `Jump:`, `Crouch:`, `Run:`,
  `Look:`, `Sneak:`, `Strike:`, `Look Left:`, `Look Right:`, `Pause:` (gamepad side), plus
  `KB10` (id 1099), `KB12` (id 1119) and `GP12` (id 1137).
- **The fields render nothing through `GetWindowText`** — before a click, after a click, and
  after a keystroke. The launcher draws the key itself, so the displayed value cannot be read
  as text.
- The "Select player to customize" combo has exactly **one** entry, and the gamepad device
  combo has **zero** on this machine, so gamepad rows cannot be filled here at all.

## Automated capture attempts, and why they failed

| Attempt | Result |
| --- | --- |
| `PostMessage` WM_KEYDOWN to the field | field unchanged, no slot changed |
| `SendInput` click + key, 19 keyboard fields with 19 distinct keys, dialog confirmed foreground, then Save | clicks and keys delivered; **no registry value changed** |
| read-back after click and after key | still empty |

So the capture path does not respond to synthesized input the way it responds to a human, and
the save produced no diff. The probes are kept
(`scripts/research/capture-binding.ps1`, `scripts/research/probe-field-click.ps1`) with a
snapshot-and-restore of the whole `Settings` key in both; every run ended by rewriting the
pre-run values.

## The complete table — settled 2026-10-07

The last seven readings closed it: **crouch = C, strike = Left Ctrl, run = Z, look = V,
sneak = X, look left = E, look right = Q.** Each one matches a distinct slot in the live
registry, and the values they match are the ones already shown in the table above. So the
slot order is the page's row order, with no gaps and no unused slot in the middle of the
actions.

| Slot | Action | Live key | Value |
| --- | --- | --- | --- |
| `k0_0` | up | Up | 200 |
| `k0_1` | down | Down | 208 |
| `k0_2` | turn left | Left | 203 |
| `k0_3` | turn right | Right | 205 |
| `k0_4` | item up | W | 17 |
| `k0_5` | item down | S | 31 |
| `k0_6` | item left | A | 30 |
| `k0_7` | item right | D | 32 |
| `k0_8` | jump | Space | 57 |
| `k0_9` | crouch | C | 46 |
| `k0_10` | strike | Left Ctrl | 29 |
| `k0_11` | run | Z | 44 |
| `k0_12` | look | V | 47 |
| `k0_13` | sneak | X | 45 |
| `k0_14` | look left | E | 18 |
| `k0_15` | look right | Q | 16 |
| `k0_16` | pause | Escape | 1 |
| `k0_17` | *unlabelled* | unbound | -1 |
| `k0_18` | toggle item | Numpad 8 | 72 |
| `k0_19` | *unlabelled* | not assigned | 0 |

Eighteen actions over twenty slots. The two spare rows are `k0_17` (holds `0xFFFFFFFF`, the
launcher's unbound marker) and `k0_19` (holds 0). Neither appears as a labelled row on the
page, and both are kept in the app rather than filtered out: the launcher still writes them.

### Why this was hard, and the mistake that nearly hid the answer

The page draws each key itself, so `GetWindowText` returns nothing for every field and no
automated probe could read a single row. Every mapping claim rested on the user reading keys
off the screen by eye. That made the **registry values** the load-bearing evidence: each key
names one value, and each value lives in one slot.

**The live registry is not the defaults file.** An earlier pass matched the readings against
`artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt`, which is
the output of the launcher's own *Revert to Defaults* button. This install has been rebound
since, and the two tables disagree exactly where it matters:

| Slot | Defaults file | Live registry |
| --- | --- | --- |
| `k0_0..k0_3` | 17/31/30/32 (WASD) | 200/208/203/205 (arrows) |
| `k0_4..k0_7` | 200/208/203/205 (arrows) | 17/31/30/32 (WASD) |
| `k0_8` jump | 80 (Numpad 2) | 57 (Space) |
| `k0_9` | 72 (Numpad 8) | 46 (C) |
| `k0_17` | 57 (Space) | -1 (unbound) |
| `k0_18` | 76 (Numpad 5) | 72 (Numpad 8) |

Matching the wrong table puts **toggle item on slot 9 and jump on slot 17** — which is exactly
the "off by one, and not believable" result recorded above, and the reason that pass stalled.
Only the live table is what the dialog shows, so only the live table identifies a row. Both
tables are now kept, separately labelled: `GameInputBindings.KeyboardDefaults` for what a fresh
player starts from, and the live values above for what this install holds.

### The gamepad table, and one thing that stays ambiguous

The gamepad carries the same eighteen rows in the same order, on the second page of the same
two-column layout. That is the launcher's own row layout rather than an inference from the
values — but it has **not** been read back against a physical pad, because the device combo
is empty on this machine. The button names come from the DirectInput enumeration, nothing more.

One value stays deliberately unresolved: **gamepad 0**. Button 0 is the A button on a pad, so
a 0 is either a real binding or the launcher's unassigned marker. This install holds 0 in
`gp0_12`, `gp0_17` and `gp0_19`, and nothing measured so far distinguishes the two readings.
`GameInputBindings.GamepadButtonName` returns `"0 (A button, or unassigned)"` rather than
choosing. The keyboard table has no such ambiguity — no DirectInput scan code is 0, so there 0
can only mean unassigned.

### What this does and does not license

`GameSettingsVocabulary.ControlBindings` returns the measured action labels. The Controls page
stages keyboard key and gamepad button choices in the same Apply transaction as graphics and
display settings. The user reports a controller connected, and Windows exposed an Xbox-compatible
HID; no gamepad assignment has yet been checked for its in-game response. An Apply captures all
forty `k0_i` and `gp0_i` registry values, including missing entries and registry kinds; on failure
it restores and verifies the captured table. Keyboard writes accept known DirectInput scan codes,
`unbound` (-1), or `not assigned` (0). Gamepad writes accept DirectInput button values 0–19 or
`unbound` (-1), and read back every slot. Existing gamepad value 0 stays labelled as ambiguous
between A and the launcher's empty marker. The two unlabelled rows remain disabled and travel
through the transaction unchanged.

### U04 implementation status — 2026-10-21

The staged keyboard editor and transactional registry writer are implemented. Tests against a
temporary HKCU key cover all-forty-value capture, key write/readback, unsupported values, and
restoring both present and missing values. This proves Gizmo's registry transaction, not the
game's runtime response. Acceptance remains pending: on the disposable game copy, change one
keyboard action, confirm the game uses it, open `Start.exe` to ensure it displays and preserves
the assignment, then restore and read back the original Settings key. The earlier synthesized
Start.exe probes did not trigger its custom-drawn fields; complete this acceptance with a human
input path or a separately verified capture method. Gamepad editing is now implemented, but
the controller's in-game response and existing zero values remain unverified.

## Current status and remaining acceptance — 2026-10-21

Keyboard editing, registry readback, and full binding-table rollback are implemented as described
above. The CLI now accepts sparse `keyboardBindings` and `gamepadBindings` maps, while `control status`
returns the loaded values for labeled rows. Before a gameplay run, save that status, apply one harmless
mapping on the disposable copy while Pitfall is closed, check its response in-game, then close Pitfall
and restore the saved value. Confirm persistence in `Start.exe` where the changed keyboard action is
visible. Gamepad editing still needs one response check on the connected controller.
