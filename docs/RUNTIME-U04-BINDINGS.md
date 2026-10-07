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

## The one remaining step, and it is a 30-second human one

Open `D:\Games\Pitfall - TLE\Start.exe` → **Player Controls** → player 1, and read off the key
shown in each row. A single screenshot is enough. The default values are already known and
distinct (`k0_0`=17 W, `k0_2`=30 A, `k0_1`=31 S, `k0_3`=32 D, `k0_4..k0_7`=200/203/205/208
arrows, `k0_16`=1 Escape), so matching what is displayed against the table
(`artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt`) gives the
label ↔ slot table outright, with no further automation.


## What the user's control list settles, and what it does not

The user read the page and listed the actions: **keyboard** — up, down, turn left, turn right,
item up, item down, item left, item right, toggle item, jump, crouch, strike, run, look, sneak,
look left, look right. **Gamepad** — the same eighteen with pause added.

The eight movement slots fall out immediately and match the proven defaults exactly:

| Slot | Default key | Action |
| --- | --- | --- |
| `k0_0` | 17 = W | up |
| `k0_1` | 31 = S | down |
| `k0_2` | 30 = A | turn left |
| `k0_3` | 32 = D | turn right |
| `k0_4` | 200 = Up arrow | item up |
| `k0_5` | 208 = Down arrow | item down |
| `k0_6` | 203 = Left arrow | item left |
| `k0_7` | 205 = Right arrow | item right |

Eight out of eight, in the order given, which is real evidence that **slot order follows the
page's row order**.

The tail does **not** follow. Carrying the same rule onto slots 8-16 lands jump/crouch/strike/
run/look/sneak/look-left/look-right on Numpad 8, 4, 6, 1, 3, 7, 9 and Escape, which is not
believable, and the live control dump explains why: the page is **two columns**, not one long
list. The keyboard column's rows stop at "Toggle Item:" (ids 1015, 1034/1016, 1061/1017, 1063/1018,
1065/1025, 1101/1027, 1103/1031, 1105/1035, 1107/1109, 1135) while the x≈895 column carries
Jump, Crouch, Strike, Run, Look, Sneak, Look Left, Look Right and Pause. Two rows also hold two
controls a few pixels apart (x 745 and 747, x 895 and 896), so the page shows a second set of
fields for the same labels.

So the action **names** are settled and the slot **order** is probably the page order, but which
column a given action's key lives in is not. Three keys from the user settle it:

1. the key shown next to **toggle item**,
2. the key shown next to **jump**,
3. the key shown next to **pause**.

With those, the remaining seventeen rows follow deterministically from the default value table.
Until then `GameSettingsVocabulary.ControlBindings` keeps `Label: null` and the page shows raw
values, because a plausible-looking table that is off by one slot is worse than an honest gap.

## Three anchors from the user, 2026-10-07 — the row layout is now parallel, not a single list

The user read three keys off the page: **toggle item = Numpad 8, jump = Space, pause = Escape**.
Each matches a distinct slot in the proven default table, which fixes three rows outright:

| Slot | Value | Key | Action |
| --- | --- | --- | --- |
| `k0_9` | 72 | Numpad 8 | toggle item |
| `k0_16` | 1 | Escape | pause |
| `k0_17` | 57 | Space | jump |

Two things follow. First, the rows are **not** in the order the page is read top to bottom:
toggle item is row 9, not row 8. Second, the gamepad column shares the **same row layout** —
`gp0_9` = 12 (button), `gp0_16` = 19 and `gp0_17` = 0, which is the ordinary DirectInput
button order where 0 is the A button and 19 the Start button. One row, one action, two devices.

That leaves nine keyboard slots for seven unnamed actions, all on the numpad:

| Slot | Value | Key |
| --- | --- | --- |
| `k0_8` | 80 | Numpad 2 |
| `k0_10` | 75 | Numpad 4 |
| `k0_11` | 77 | Numpad 6 |
| `k0_12` | 79 | Numpad 1 |
| `k0_13` | 81 | Numpad 3 |
| `k0_14` | 71 | Numpad 7 |
| `k0_15` | 73 | Numpad 9 |
| `k0_18` | 76 | Numpad 5 |
| `k0_19` | 0 | unbound |

against the unnamed actions **crouch, strike, run, look, sneak, look left, look right** — and
there is one slot more than actions, so either a row is unused or two actions share a row.

Reading seven more keys off the page completes the table. Nothing is exposed in the app until
every row is either named or explicitly marked unused.

## The page structure, corrected by the user

The user corrected the shape of the dialog: **two pages, one for the keyboard and one for the
gamepad, and each page has two columns.** The gamepad page carries Pause as well.

That also explains why the automated capture never wrote anything, and why the control dump
looked like nonsense:

- `EnumChildWindows` walks the whole dialog, and a tab control keeps **every page's controls as
  children** whether or not the page is showing. `TCM_SETCURSEL` changes the selection but does
  not show the new page, so the dump was reading the keyboard page's controls and the gamepad
  page's controls **interleaved**, both laid out at the same coordinates. That is the whole
  reason for the pairs a couple of pixels apart (`1034`/`1016` at x 745/747, `1121`/`1037` at
  895/896) — one of each pair belongs to each page, not to two columns.
- The click-and-key probe was aimed at those coordinates, so it was pressing keys into whichever
  page the coordinates happened to be over, and the save had nothing new to write.

So the model is now: **20 keyboard slots on the keyboard page, 20 gamepad slots on the gamepad
page, each page laid out in two columns.** The three anchors still hold, and they place rows
in a way a two-column layout explains:

| Slot | Key | Action | Position in a 20-row page |
| --- | --- | --- | --- |
| `k0_9` | Numpad 8 | toggle item | last row of the left column |
| `k0_16` | Escape | pause | 7th row of the right column |
| `k0_17` | Space | jump | 8th row of the right column |

## What is still needed

The seven unnamed actions — **crouch, strike, run, look, sneak, look left, look right** — hold
the eight remaining keyboard slots, and every one of those slots is a numpad key (Numpad 1-7 and
9, with Numpad 8 already taken by toggle item). Reading the key beside each of those seven rows
on the keyboard page completes the table; the gamepad page then follows from the same row order.
## Until that table exists

- `GameSettingsVocabulary.ControlBindings` keeps `Label: null` for all forty slots.
- The settings page shows the raw binding values, which is honest, and no assignment is
  writable.
