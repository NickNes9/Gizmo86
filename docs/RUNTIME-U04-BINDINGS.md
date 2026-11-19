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

## Historical rebound table — captured 2026-10-07

The last seven readings in that session were **crouch = C, strike = Left Ctrl, run = Z,
look = V, sneak = X, look left = E, look right = Q.** They matched the registry snapshot
captured at the time. This is a historical rebound configuration, not the current settings
read later on 2026-10-21.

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

**Historical snapshot only:** an earlier pass matched the readings against
`artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt`, which is
the output of the launcher's own *Revert to Defaults* button. At that time, the live snapshot
and defaults differed exactly where it mattered:

| Slot | Defaults file | Live registry |
| --- | --- | --- |
| `k0_0..k0_3` | 17/31/30/32 (WASD) | 200/208/203/205 (arrows) |
| `k0_4..k0_7` | 200/208/203/205 (arrows) | 17/31/30/32 (WASD) |
| `k0_8` jump | 80 (Numpad 2) | 57 (Space) |
| `k0_9` | 72 (Numpad 8) | 46 (C) |
| `k0_17` | 57 (Space) | -1 (unbound) |
| `k0_18` | 76 (Numpad 5) | 72 (Numpad 8) |

That snapshot led to the warning about matching the wrong table. The settings are mutable: on
2026-10-21 the current values no longer match this historical rebound table. Keep this record
as evidence of that earlier configuration, not as the active player's current bindings.

### Current keyboard layout and registry cross-check — 2026-10-21

The user-provided Start.exe screenshot shows the keyboard layout below. A read-only read of the
current `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings` key matches those
visible rows exactly and matches `KeyboardDefaults`. This supersedes the 2026-10-07 rebound
snapshot above as the current configuration:

| Slot | Action | Current key | Stored value |
| --- | --- | --- | ---: |
| `k0_0` | Up | W | 17 |
| `k0_1` | Down | S | 31 |
| `k0_2` | Turn Left | A | 30 |
| `k0_3` | Turn Right | D | 32 |
| `k0_4` | Item Up | Up arrow | 200 |
| `k0_5` | Item Down | Down arrow | 208 |
| `k0_6` | Item Left | Left arrow | 203 |
| `k0_7` | Item Right | Right arrow | 205 |
| `k0_8` | Jump | Numpad 2 | 80 |
| `k0_9` | Crouch | Numpad 8 | 72 |
| `k0_10` | Strike | Numpad 4 | 75 |
| `k0_11` | Run | Numpad 6 | 77 |
| `k0_12` | Look | Numpad 1 | 79 |
| `k0_13` | Sneak | Numpad 3 | 81 |
| `k0_14` | Look Left | Numpad 7 | 71 |
| `k0_15` | Look Right | Numpad 9 | 73 |
| `k0_16` | Pause | Escape | 1 |
| `k0_17` | Unlabelled | Space | 57 |
| `k0_18` | Toggle Item | Numpad 5 | 76 |
| `k0_19` | Unlabelled | Not assigned | 0 |

The screenshot displays the labeled movement, item, and numpad action rows; the remaining
entries come from the same current read-only registry snapshot. The screenshot and registry
agree that toggle item is Numpad 5 and Jump is Numpad 2. The row-order mapping remains the same;
only the previously recorded live key assignments had changed between sessions.

### Controller hot-plug recovery guidance — 2026-11-07

The latest combined gameplay report had no gamepad connected, so it does not change the prior
runtime status: gamepad gameplay remains unaccepted. Earlier user observation says a controller
connected while Pitfall is already running may not register. The Controls page and one-run
checklist now make the recovery sequence explicit: connect the controller before launch, select
its DirectInput device in Gizmo, apply the bindings, then restart Pitfall. This is setup guidance,
not a confirmed fix to the game's controller mapping. If the pad is connected before launch and
mapping still fails, record the selected device GUID, raw axis/button labels, and each action that
responds; do not infer universal button names from one controller's indices.

### The gamepad table

#### Controller selection correction — 2026-10-21

The earlier device-name assumption was wrong: `pad0` stores the DirectInput instance GUID,
formatted as uppercase `XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX` without braces. Local static
inspection of the user's `Start.exe` identifies the GUID formatter at `0x4013D0`–`0x401419`,
its accessor at `0x401424`, selection copying that string at `0x4046B7`–`0x4046CB`, and the
`pad%i` registry write at `0x404373`–`0x4043A2`. The connected device probe reports instance
`E6460860-2D23-11F0-8001-444553540000`; the broken setting instead held its display name.
Gizmo now shows the friendly name but saves the GUID, and recognizes earlier name-based
selections for migration. Sources: user's installed PC launcher, current read-only registry
capture, and local DirectInput probe; no external contributor is claimed for this correction.

The same capture found Jump and preserved input slot 17 both using Space (`57`). The user
reported Space going back while loading a save. A backed-up recovery restored Jump to KP2
(`80`) and preserved slot 17. Red conflict detection and Apply validation now include preserved
input slots, with an explicit menu-conflict message. The exact semantic label for slot 17
remains unproven; its existing value must be preserved. Repair backups are under
`artifacts/research/controls-recovery-20261021/`. Registry changes take effect after restarting
Pitfall; in-game gamepad and menu acceptance is pending.

The user clarified that Apply was greyed out. Controls-only changes now save through a captured
registry transaction independently of display-helper eligibility; this also permits saving the
next-launch controls while Pitfall is running. Mixed display/control edits still use the original
full transaction. A visible Apply hint explains active capture, invalid settings, missing install,
or unchanged values. Three focused isolated-registry tests pass: saving controls preserves display
values, a failed controller write restores earlier changes, and the Space/menu collision is
rejected before writing. The new path is built; live UI/game acceptance remains pending.

The gamepad carries the same eighteen rows in the same order, on the second page of the same
two-column layout. The user's Configuration Utility screenshot lists available inputs as `LX`,
`LY`, `LZ`, `PVX`, `PVY`, `RX`, `RY`, `RZ`, `S1`, and `S2`, followed by button choices. Saved
values cross-match the screenshot: `1–10` are those axes in that order, `11–30` are `Button 1`
through `Button 20`, `0` is `(none)`, and `-1` is unbound. For example, saved Jump value `11`
matches `Button 1`; Up `2` and Turn Left `1` match `Axis LY` and `Axis LX`. The screenshot's
**Gamepad Axis** panel displays live values; it is not a separate setting needing another
registry value.

The stored axis code identifies the axis; the action row supplies its direction. Up and Down can
both use `Axis LY`, so opposite directions do not require separate codes. The user's confirmed
signs are **−LX = left** and **−LY = up**. Button labels remain controller-neutral; physical
button meanings depend on the controller and driver.

### What this does and does not license

`GameSettingsVocabulary.ControlBindings` returns the measured action labels. The Controls page
stages keyboard keys and gamepad axes, POV directions, and buttons in the same Apply transaction
as graphics and display settings. On 2026-10-21, Windows' Raw Input device list exposed a HID gamepad collection
(usage page `0x0001`, usage `0x0005`, VID `0x045E`, PID `0x02FF`). The CLI session did not receive
button reports through XInput, WinMM joystick polling, or a 20-second Raw Input listener. Device
enumeration alone does not prove button input or a game's response. Gizmo's bindings remain
controller-neutral numeric slots; practical compatibility is limited to controllers the game
itself exposes through its DirectInput path. No gamepad assignment has yet been checked in-game.
An Apply captures all
forty `k0_i` and `gp0_i` registry values, including missing entries and registry kinds; on failure
it restores and verifies the captured table. Keyboard writes accept known DirectInput scan codes,
`unbound` (-1), or `not assigned` (0). Gamepad writes accept the measured axis/button/none codes
or `unbound` (-1), and read back every slot. The two unlabelled rows remain disabled and travel
through the transaction unchanged.

### U04 implementation status — 2026-10-21

The staged keyboard editor and transactional registry writer are implemented. Tests against a
temporary HKCU key cover all-forty-value capture, key write/readback, unsupported values, and
restoring both present and missing values. This proves Gizmo's registry transaction, not the
game's runtime response. Acceptance remains pending: on the disposable game copy, change one
keyboard action, confirm the game uses it, open `Start.exe` to ensure it displays and preserves
the assignment, then restore and read back the original Settings key. The earlier synthesized
Start.exe probes did not trigger its custom-drawn fields; complete this acceptance with a human
input path or a separately verified capture method. Gamepad editing supports the measured axes,
POV directions, and buttons. Runtime response still needs a fresh test with `pad0` selected.

## Current status and remaining acceptance — 2026-10-21

Keyboard editing, registry readback, and full binding-table rollback are implemented as described
above. The CLI now accepts sparse `keyboardBindings` and `gamepadBindings` maps, while `control status`
returns the loaded values for labeled rows. Before a gameplay run, save that status, apply one harmless
mapping on the disposable copy while Pitfall is closed, check its response in-game, then close Pitfall
and restore the saved value. Confirm persistence in `Start.exe` where the changed keyboard action is
visible. Gamepad editing now includes axis and button codes; it still needs a response check through Pitfall's DirectInput path. Broader
compatibility should be accepted only after checking more than one controller/driver family; the
current Windows HID enumeration is not sufficient evidence.


### Live runtime result — 2026-10-21

The consolidated gameplay check passed the keyboard movement, jump, crouch and run actions; the user reports the gamepad movement, jump and pause actions did not respond. The selected test controller was found by read-only Windows probes as **Controller (Xbox One For Windows)**: XInputGetState returned connected for user slot 0, joyGetPosEx succeeded for WinMM id 1, and a DirectInput8 EnumDevices(DI8DEVCLASS_GAMECTRL, DIEDFL_ATTACHEDONLY) call listed the device (VID 045E, PID 02FF). These probes establish OS-level device enumeration, not that Pitfall consumed a physical button press.

At the time of this test, the active game Settings key had an empty `pad0` string. The screenshot's **Gamepad Axis** section is a live axis readout; axis choices are stored in `gp0_*` alongside button assignments. This explains why the earlier editor could not configure sticks: it exposed only button codes. Existing live mappings were read and left unchanged during that test; Pitfall was not restarted.

**Evidence and attribution:** the original disposable gameplay run, settings read from the game-owned HKCU key, user-observed actions, and read-only XInput, WinMM, and DirectInput probes. Device API references are indexed in [RESEARCH-LINKS.md](RESEARCH-LINKS.md). Follow-up: select the controller in Gizmo, stage a harmless axis/button mapping, verify the game response, and restore the original table.

### Full-input auto-detect — 2026-10-21

The Controls page enumerates attached DirectInput devices by instance GUID and display name, exposes the selected device through `pad0`, and adds **Auto-detect inputs** for the eighteen labeled gamepad actions. The wizard accepts an axis, cardinal POV/D-pad direction, or button, waits for neutral between actions, and stages the full set until **Apply settings**. Canceling or encountering an unsupported control leaves the binding rows unchanged. The existing registry transaction still handles `pad0` and all binding values together, with rollback on failure.

The capture path enumerates buttons, axes, and POV objects, builds a matching `DIDATAFORMAT`, sets it before acquisition, and polls DirectInput state in the background. Saved codes are `1–10` for `LX, LY, LZ, PVX, PVY, RX, RY, RZ, S1, S2`, `11–30` for buttons 1–20, `0` for `(none)`, and `-1` for unbound. Microsoft's custom-format and polling references are in [RESEARCH-LINKS.md](RESEARCH-LINKS.md).

**Test full layout** remains read-only. The prior gameplay run had an empty `pad0` and reported no gamepad movement, jump, or pause response. In-game acceptance using the selected device and the correct axis/button mappings is still pending.

**Evidence and attribution:** implementation in `src/Gizmo86.Desktop/DirectInputGamepadDiscovery.cs`, `src/Gizmo86.Desktop/DirectInputGamepadCapture.cs`, and `src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs`; Microsoft DirectInput documentation linked from [RESEARCH-LINKS.md](RESEARCH-LINKS.md); user-observed gamepad failure on 2026-10-21. Desktop build succeeded with zero warnings and zero errors. This verifies compilation only, not that Pitfall accepts captured values.

### Startup callback repair — 2026-10-21

The user reported Gizmo would not launch. A packaged startup reproduced MarshalDirectiveException in DirectInputGamepadDiscovery.EnumDevices: the COM declaration treated the delegate as a legacy _Delegate interface. Both EnumDevices and capture EnumObjects now accept an explicit native function pointer, created from the callback delegate and kept alive during enumeration. Discovery and capture report marshalling failures instead of terminating startup. The Windows x64 package rebuilt successfully. Launching the root Gizmo86.exe produced one responsive Gizmo86.Desktop process with a nonzero main window handle and title Gizmo86. This proves startup/window creation; physical controller capture remains awaiting acceptance. Exception evidence: artifacts/research/gizmo-startup-20261021/startup-exception.txt.

### Native capture ABI repair — 2026-10-21

The user reproduced a native dinput8.dll fast-fail (0xc0000409) when starting Auto-detect. The capture interface incorrectly used IID_IDirectInputDevice8A (54D41080) while declaring Unicode device-object structures. The correct Unicode IID_IDirectInputDevice8W is 54D41081; the enumeration callback now reads the borrowed structure through a pointer instead of marshaling a writable ref back to native memory. Button filtering also recognizes the push/toggle button type bits instead of requiring the combined filter mask.

Credit: Microsoft Corporation, [Windows SDK dinput.h in win32metadata](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/um/dinput.h), inspected 2026-10-21. It defines the separate A/W interface IDs and the object masks. Verification: the CLI probe in artifacts/research/gamepad-capture-probe links the production capture/discovery sources, enumerates one attached controller, creates a hidden capture window, reaches the waiting-for-input stage, then cancels after two seconds and releases the device cleanly (exit 0). This tests native initialization, enumeration, acquisition, state reads, cancellation, and cleanup; it does not verify a physical button mapping or Pitfall response.

### Full controller layout and mapping — 2026-10-21

The Controls page has **Test full layout**, which continuously reads the selected DirectInput device's buttons, axes, and POV hat and displays each live state. **Auto-detect inputs** stages the game's `gp0_*` axis, POV, or button codes for each action; only **Apply settings** writes them.

The isolated probe against the connected Xbox One controller found 16 button objects, five axes (`X Axis`, `Y Axis`, `Z Axis`, `X Rotation`, `Y Rotation`), and one `Hat Switch` POV object. Gizmo labels familiar DirectInput axes with the game's names (`LX`, `LY`, `LZ`, `RX`, `RY`), reports direction relative to the neutral sample where the device does not expose an axis range, and shows the POV hat as `PVX/PVY`. The initial sample was neutral (`32767` for the axes, centered for the POV, buttons released). The probe also polled and canceled safely.

The user's screenshot shows `Up`/`Down` on `Axis LY` and `Turn Left`/`Turn Right` on `Axis LX`; the user confirms **negative LX = left** and **negative LY = up**. Its **Gamepad Axis** section is a live-value panel, not another setting. Saved codes cross-match the displayed vocabulary: `1–10` are `LX, LY, LZ, PVX, PVY, RX, RY, RZ, S1, S2`; `11–30` are buttons 1–20; `0` is none; and `-1` is unbound. The axis code identifies the control while the action determines its direction, so Up and Down can share `LY`.

The isolated probe read neutral state but did not move physical controls. Test full layout and Auto-detect now read axes and POV directions, but physical stick/D-pad capture and in-game response still need acceptance.

**Evidence and attribution:** implementation in `src/Gizmo86.Desktop/DirectInputGamepadCapture.cs`, `src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs`, and `src/Gizmo86.Desktop/MainWindow.axaml`; isolated output in `artifacts/research/gamepad-capture-probe`; user-provided screenshot of `Start.exe` Player Controls; Windows SDK `dinput.h` and Microsoft Learn pages for [DirectInput and XUSB controller mappings](https://learn.microsoft.com/en-us/windows/win32/xinput/directinput-and-xusb-devices), [joystick polling](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee418631%28v%3Dvs.85%29), and [joystick axis values](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee418270%28v%3Dvs.85%29), accessed 2026-10-21. Desktop build succeeded with zero warnings/errors; the probe enumerated all controls, displayed calibrated neutral readings, and canceled cleanly. It does not prove physical directional movement or Pitfall gameplay response.

### Keyboard capture and unlabelled-slot correction — 2026-10-22

Two separate issues caused the reported behavior. The keyboard capture path used `MapVirtualKeyW(..., MAPVK_VK_TO_VSC_EX)` and tried to infer the extended-key bit from its result. A local Win32 probe showed this API returns the same base scan code (`0x48`) for both `VK_UP` and `VK_NUMPAD8` on this system, so the Up arrow could be saved as Numpad 8. Capture now resolves navigation keys from their virtual-key identity to their DirectInput scan codes: Up/Down/Left/Right are `0xC8/0xD0/0xCB/0xCD`, while Numpad 8 remains `0x48`. Space and Escape are explicitly retained as `0x39` and `0x01`.

This paragraph supersedes the initial slot-17 interpretation above. The user later confirmed Space had been triggering Menu Back, then confirmed that the Space/Menu Back problem is fixed and Enter confirms menu choices. Keyboard slot 17 is labeled Menu Back in Gizmo and defaults to unbound so Space can be used for gameplay. Pause is slot 16. The user requested that Pause and Menu Back may intentionally share one key. Gizmo does not mark this pair red; other duplicate assignments remain red warnings but do not block saving or launching. Gamepad slot 17 remains unnamed.

Focused regression coverage checks all four arrows, Numpad 8, Space, Escape, and that the unlabelled `k0_17` value does not block Space on Jump. All 11 keyboard-binding tests and 22 launcher-vocabulary tests pass; the Desktop build succeeds. Live acceptance is still needed: capture Up, Numpad 8, Space, and Escape in Gizmo and confirm their displayed names, then test Space for Jump and menu behavior in Pitfall. `scripts/publish.ps1 -Target Desktop` rebuilds the Windows x64 release at `artifacts/publish/Gizmo86/win-x64`. Local Win32 probe and the user's observation are the evidence for these findings; no external source was used.

### Controller availability and saved mappings — 2026-10-22 (superseded by 2026-10-23 snapshot)

The current `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings` snapshot has
`pad0=E6460860-2D23-11F0-8001-444553540000`, matching the controller instance GUID recorded in
the prior connected-device probe. All labeled `gp0_*` actions have nonzero, valid assignments:
movement uses `LY`/`LX`, item directions use `PVY`/`PVX`, and Jump/Crouch/Strike/Run/Sneak/Pause/
Toggle Item use buttons 1, 3, 2, 6, 5, 8, and 7 respectively. Thus the current saved profile is
not blank and the persisted controller selection is in the expected GUID format.

However, a fresh run of the production DirectInput discovery/capture probe on 2026-10-22 returned
`Devices: 0`. A same-session XInput check returned Windows error 1167 (`ERROR_DEVICE_NOT_CONNECTED`)
for all four user slots. No Pitfall or Gizmo process was running during those checks. This means
there was no connected controller available to Gizmo or Pitfall at the time; the saved `pad0` is
only a remembered device identifier and does not prove the device is currently attached. The
immediate current cause of absent gamepad input is therefore device unavailability, while the
earlier in-game failure with `pad0` empty remains a separate, historically documented selection
problem. Neither result proves whether the game responds with the device connected and the current
table loaded.

Next runtime acceptance: connect the controller, confirm **Test full layout** shows changing stick,
POV/D-pad, and button readings, Apply the selected device and mappings, fully restart Pitfall, and
test movement, Jump, and Pause. If DirectInput still lists no device while XInput reports connected,
investigate the controller driver/API compatibility path rather than rewriting valid `gp0_*` codes.

At that time, keyboard slot 17 was treated as unlabeled; the user later confirmed its Space value
triggered Menu Back. The correction is recorded below.

### Auto-detect crash report and managed containment — 2026-10-23

The user reported that gamepad auto-detect closes Gizmo. No Gizmo crash dump was found under the
Windows local CrashDumps folder. Reading the Application Error log was denied by Windows, so the
native exception code and faulting module are unknown. The existing standalone DirectInput probe
had previously enumerated the controller, acquired it, read state, and canceled cleanly; that
does not cover the Avalonia command path or prove that this report is resolved.

Static review found the capture command is started without awaiting it at the command boundary and
only selected managed exceptions were caught. The capture path now reports any ordinary managed
exception in the Controls status and checks queued action indexes before using them. This does not
catch a native access violation or process corruption. The next test must distinguish an app exit
from a stalled capture, confirm a button and an axis can be staged, and capture the Windows fault
details if Gizmo exits. No controller or game was launched during this review.

### User gameplay report and control-map correction — 2026-10-23

After the next test run, the user reported that moving either joystick direction was shown as the
same axis, the button-click controls were not clearly distinguished, and in Pitfall only the left
stick's view control and Pause worked. Moving the stick left the game in view mode. The user also
confirmed that Space invokes menu Back and Enter is needed to confirm menu choices.

With Pitfall closed, a read-only query of the game's current HKCU Settings key found the expected
controller GUID in `pad0`; all controls have stored values. The current map is not the user's
earlier Player Controls screenshot: Up/Down and Turn Left/Right match, but Item Up/Down are `RY`,
Item Left/Right are `RX`, Look is `RY`, Look Left/Right are `LZ`, and several button assignments
differ. In particular, `gp0_12` (Look) is Axis RY, while the earlier screenshot shows Look as
`(none)`. This is a plausible source of the unwanted view-mode behavior, but has not yet been
confirmed in-game. The `pad0` GUID shows a device selection is saved; it does not alone prove that
the current controller was connected during this latest game run.

The capture path previously retained only the axis ID, discarding its sign. It now carries the
observed sign through auto-detect and displays labels such as `Axis LX · − Left` versus
`Axis LX · + Right`; button clicks remain discrete `Button N` codes. The game stores one code per
axis and expects opposite action rows to share that code, so the sign is an observed capture label,
not an additional registry number. Keyboard slot 17 is now labeled Menu Back based on the user's
runtime observation, included in duplicate validation, and defaults to unbound. This lets the user
clear the stored Space value without binding Enter to Back. The user-provided layout is preserved
as a sparse, reversible test patch at [controller-layout-from-user-screenshot.json](controller-layout-from-user-screenshot.json); it sets Look to none, uses the button/axis values shown in the screenshot, and clears keyboard Menu Back.

**Evidence and attribution:** the user's 2026-10-23 gameplay report and earlier screenshots;
read-only `reg query` of `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings` while
the game was closed; implementation in `GameInputBindings.cs`, `DirectInputGamepadCapture.cs`,
`GameSettingsViewModel.cs`, and `MainWindow.axaml`. No settings were written and no application
or game was launched during this diagnosis. Runtime acceptance still needs the updated build,
capture test, and in-game check with the reference patch or a correctly captured controller map.

Verification: the full Core test suite passed (1,169 passed, 12 skipped, 0 failed); the published
CLI accepted the sparse test patch with `control validate`. The synchronized Windows x64 packages
were rebuilt at `artifacts/publish/Gizmo86/win-x64` and `artifacts/publish/Cli/win-x64`.

### Look action leaves the camera in view mode — 2026-10-23

The user reports that pressing V / Look leaves the camera locked in view mode. The current keyboard table maps k0_12 (Look) to V; the prepared controller layout sets gamepad Look (gp0_12) to none, so the keyboard and gamepad paths must be checked separately. The source-backed control references describe Look as a hold action: releasing it should exit the look view. A persistent view after release is therefore still an unresolved runtime input/camera issue, not accepted behavior. Do not remove the Look binding as a permanent fix; it is a useful camera control. For the next run, test hold/release V, tap V a second time, then test the gamepad with Look unbound and note which action restores the normal camera.

**Evidence and attribution:** user report dated 2026-10-23; current binding table documented above; [GameFAQs camera controls](https://gamefaqs.gamespot.com/ps2/589540-pitfall-the-lost-expedition/faqs/62102) says to press and hold the platform-equivalent Look button; [PC setup guide](https://www.speedrun.com/ptle/guides/godzr) documents the PC control configuration. Those guides establish expected hold behavior, not the cause of this PC runtime symptom.

### V enters Look mode and it cannot be exited — 2026-10-23 follow-up

The user reproduced the issue: pressing V enters camera view mode and the mode remains active. A read-only HKCU snapshot showed k0_12=47 (keyboard Look is V), k0_17=4294967295 (Menu Back is unbound), and gp0_12=0 (gamepad Look is none). This isolates the current trigger to keyboard Look; it does not explain why the camera fails to return. Available PC setup notes describe Look as hold-to-look, so persistent mode is unexpected. The script function table contains CameraTransitionToLookAround and CameraTransitionToDefault / CameraQueueTransitionToDefault, but their names alone do not establish a safe runtime call path. Do not invoke them until calling convention and game-thread context are verified.

A reversible diagnostic patch is provided at controller-disable-look-diagnostic.json. It targets only the disposable install and temporarily clears keyboard Look plus gamepad Look; it has not been applied. If applied on a fresh run, it prevents the mode from being triggered through those actions while testing the other controls. Restore prior bindings after diagnosis; this is not a permanent fix.

### Temporary Look unbind after failed reset — 2026-10-23

The user tried the documented simultaneous camera-left/right reset (E+Q on the active keyboard map); the PC game froze. After restarting, entering Look again and trying E/Q did not restore the normal camera. Do not recommend the E+Q reset for this PC setup again.

With Pitfall closed, the reversible diagnostic config was applied through Gizmo's CLI. It changed only k0_12 from V (47) to unbound (DWORD 4294967295); camera-left and camera-right remain E (18) and Q (16), and gamepad Look remains unbound (0). The previous full Settings key was exported to %TEMP%\Pitfall-Settings-before-Look-unbind-20261023-194858.reg for restoration. This prevents V from entering the stuck mode on the next game launch; it does not fix the game's Look exit behavior. Runtime acceptance is pending. A later attempt to launch was refused when the process guard detected an existing game process, so no duplicate was started.


**Evidence and attribution:** user report dated 2026-10-23; read-only HKCU settings values listed above; [PC control setup notes](https://www.myabandonware.com/game/pitfall-the-lost-expedition-fr9); [platform-equivalent camera controls](https://gamefaqs.gamespot.com/ps2/589540-pitfall-the-lost-expedition/faqs/62102). The behavior of the PC executable remains unverified by source.


### Duplicate binding warnings and launch behavior — 2026-10-23

Requested behavior: Pause and keyboard Menu Back may use the same key. This intentional pair is not marked red. Other duplicate bindings remain red warnings but are allowed through the control save path. When the only staged changes are control bindings, Launch saves those controls before starting Pitfall; unrelated pending settings still require Apply. UI and core source updated and published to artifacts/publish/Gizmo86/win-x64 and artifacts/publish/Cli/win-x64 on 2026-10-23; runtime acceptance is still pending.

### Settings preflight hardening — 2026-11-04

Before either combined settings Apply or controls-only Apply writes files or registry values, the Core now rejects an undefined presentation enum, a non-finite or out-of-range FOV scale, unsupported raw keyboard/gamepad binding codes, incomplete binding arrays, and a selected gamepad identifier longer than 259 characters. Empty device identifiers remain valid for disabling controller selection. Duplicate bindings are deliberately not rejected here; the UI's red duplicate indicators remain warnings, with the Pause/Menu Back exception handled by the UI. The FOV bounds come from `DisplayShim` (0.5–2.0), and binding codes are validated through `GameInputBindings`' existing supported-value tables. This is a preflight validation change only; it does not prove that changed controls or display options behave correctly in the live game.

**Evidence and attribution:** Core implementation in `GameSettingsApplication.cs`, `DisplayShim.cs`, and `GameInputBindings.cs`; project-maintainer requirement that duplicate bindings remain non-blocking and malformed settings should not reach the writer. `Gizmo86.Core` Release compilation succeeded on 2026-11-04 (0 warnings, 0 errors); in-game acceptance remains pending.
