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

## Until that table exists

- `GameSettingsVocabulary.ControlBindings` keeps `Label: null` for all forty slots.
- The settings page shows the raw binding values, which is honest, and no assignment is
  writable.
