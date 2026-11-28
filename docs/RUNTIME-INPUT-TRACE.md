# Gizmo 86 input, activation, and topmost trace (2026-10-05)

## Scope and provenance

Read-only review of the installed executable and saved research-copy startup captures. The installed executable at `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe` has SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`. The latest DirectInput state capture is `gizmo-camera-r02a/display-input-capture-01`; its main-module snapshot is 5,672,960 bytes, and `state.json` records the loaded DINPUT8 module and DirectInput call-slot metadata. No game process was started, stopped, or altered for this trace.

Inputs reviewed: `live-api-capture-01`, `input-window-capture-01`, and `display-input-capture-01` under `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo-camera-r02a`, plus `AGENTS.md`, `docs/RUNTIME-DISPLAY-BRIDGE.md`, `docs/RUNTIME-R02A.md`, `docs/GAME-RUNTIME.md`, and `docs/RESEARCH.md` under `D:\AI\Projects\Gizmo86`.

## Findings

### Focus reacquisition is a separate route

The captured loop at `0x68F231` checks keyboard-hook state at `0x917690` and byte `0x93ED64`; when enabled, it calls `SetFocus(game HWND)` at `0x68F24B` and `SetForegroundWindow(game HWND)` at `0x68F258`. The delay immediately before this loop is `Sleep(50)`. The foreground guards refuse these two calls, which blocks this observed focus-stealing route.

This loop does not set topmost state or control DirectInput device acquisition.

### The game explicitly makes its window topmost

The fresh manifest maps the main-image `SetWindowPos` call at `0x60D68F`. Its arguments in `display-input-capture-01/module.bin` are:

- `hWnd = [0x93ED60]` (game window)
- `hWndInsertAfter = -1` (`HWND_TOPMOST`)
- `x = 0`, `y = 0`
- `cx = [0x940D98]`, `cy = [0x940D9C]`
- `uFlags = 0`

This explicit topmost request is independent of foreground focus calls. The narrow fix is to guard this game's `SetWindowPos` call and translate only `HWND_TOPMOST` to `HWND_NOTOPMOST` for the owned game HWND. Preserve its coordinates, dimensions, and flags.

### DirectInput device setup

The fresh `state.json` maps `DirectInput8Create` to thunk `0x797C50`; a relative call at `0x6E9F9C` invokes it. The call uses version `0x800`, RIID pointer `0x8C3070`, output pointer `0x941070`, and null aggregation. The returned `IDirectInput8` interface calls `EnumDevices` at vtable offset `+0x10` with callback `0x6E88C0`.

The callback at `0x6E88C0` creates a keyboard device for `dwDevType == 0x13`. It stores the device at `0x941074`, applies data format `0x8C3080`, sets the cooperative HWND to `[0x93ED60]` and flags to `6`, then calls `Acquire`. The flags are `DISCL_NONEXCLUSIVE | DISCL_FOREGROUND`; they do not include `DISCL_BACKGROUND`. Microsoft documents that a foreground cooperative device is automatically unacquired when its associated window moves to the background ([SetCooperativeLevel](https://learn.microsoft.com/fil-ph/previous-versions/windows/desktop/ee417921%28v%3Dvs.85%29)).

### Keyboard polling and reacquisition

The keyboard poller at `0x6E8A80` copies current state into previous state, then calls `GetDeviceState` (device vtable `+0x24`) for `0x100` bytes into `0x940EC0`. If the call returns `DIERR_INPUTLOST` (`0x8007001E`) or `DIERR_NOTACQUIRED` (`0x8007000C`), it calls `Acquire` (`+0x1C`). A failure at that decision clears both `0x940EC0` and `0x940C90`. Otherwise it calls `GetDeviceState` again and returns without checking that second result. The main update at `0x663BBE` calls this poller every frame and ignores its return value. Thus the earlier claim that every failed retry clears both buffers was too broad.

### Other indexed DirectInput devices

The function at `0x6E8660` takes one cdecl index argument. It selects a device from `[0x940C88 + index*4]`, calls `Poll` (`+0x64`), and on failure calls `Acquire` (`+0x1C`) and retries. On success it copies a `0x110`-byte state block from `0x940B78 + index*0x110` to `0x940DA8 + index*0x110`, calls `GetDeviceState` (`+0x24`) into the first block, and returns that block's pointer. It returns null when the device is absent or an operation fails. The update at `0x663BAD` passes `[this+0x9C]` and stores the returned pointer at `[this+0xA0]`.

The callback also assigns cooperative flags `5` (`DISCL_EXCLUSIVE | DISCL_FOREGROUND`) to the other device types it accepts. The saved image's other apparent `GetDeviceState` vtable calls at `0x71D814`, `0x71D8BE`, and `0x739754` belong to unrelated routines by surrounding code; no additional DirectInput poller was identified.

## Minimal background-input guard

The captured DirectInput setup already uses foreground cooperation, so changing cooperative flags is not justified. To guarantee this engine does not consume stale or newly reacquired game input after focus loss, add a foreground check at both verified poll boundaries:

- For `0x6E8A80`, if the game HWND is not the foreground window, zero the same two keyboard buffers (`0x940EC0` and `0x940C90`) and return without calling `Acquire` or `GetDeviceState`. When foreground, call the original routine.
- For `0x6E8660`, if the game HWND is not foreground, return null without `Poll`, `Acquire`, or `GetDeviceState`. When foreground, call the original routine.

These signatures and failure outputs match the existing code paths: `0x6E8A80` is a no-argument cdecl helper whose return is ignored, and `0x6E8660` is a one-argument cdecl helper whose null result is already handled by its caller. A wrapper must preserve x86 callee-saved registers and avoid changing the existing foreground-cooperative configuration. This gate is defense-in-depth because DirectInput already has foreground cooperation; verify the reported behavior against the callback/hook state if it persists.

The user32 API-reference expansion contains no main-image calls to `GetAsyncKeyState`, `GetKeyboardState`, or `GetKeyState`. `Kbhook.dll` is a separate keyboard-hook path; the project notes identify its callback as suppressing Windows keys, Alt keys, and selected shortcuts, and the bridge's live readback recorded its handle as zero after verified unhooking. These facts do not support attributing general background keyboard consumption to that hook.
## 2026-10-24 — Stable gamepad axis auto-detect calibration

Auto-detect now takes each axis center from the midpoint of its reported DirectInput range instead of sampling the stick position when capture starts. If the driver does not report a range, it uses DirectInput's documented normal absolute range of 0..0xFFFF. The configured deadzone is applied consistently as a fraction of the full axis width: a 20% setting ignores the central 20%, or 10% of full travel on either side. This prevents a stick held off-center when the dialog opens from becoming the assumed neutral position and makes the fallback threshold consistent with the normal DirectInput scale.

This changes Gizmo's input-capture sensitivity only. It does not change Pitfall's stored binding codes or prove that the game responds to a captured binding. Recheck the sticks, D-pad, and stick-click distinction in the UI and then verify game response in a later authorized run.

**Source:** Microsoft Learn, [IDirectInputDevice8::GetProperty](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee417908%28v%3Dvs.85%29), accessed 2026-10-24.

### First-person mouse animates the player head — 2026-11-28

The earlier input-injection route was superseded. First-person no longer holds Pitfall's Look key, synthesizes Look Left / Right keys, or edits the controller state returned by `0x6E8660`. With first-person enabled, Gizmo captures the mouse and accumulates bounded yaw and pitch offsets for the active player's animated face bone. The player matrix-build hook applies the quaternion offset only while building that frame's pose, then restores the original animation channel. The first-person camera reads the resulting face-bone matrix, so the rendered head and view share the same pose. The existing mouse-look control-channel slot mirrors first-person state for compatibility; it is not a separate mode. Free camera keeps its own mouse camera movement.

The head pose is restricted to the verified 76-bone Harry/Nicole head index or the selected retarget profile's declared source face index. The hook is attached only to the current player component and only after the existing EIDY callback and matrix-builder signatures are verified. Unrecognized rigs and inactive rotation channels are left unchanged.

First-person camera smoothing still affects only vertical head position. Mouse capture is enabled automatically by first-person and released when the mode is disabled or the game loses focus. Vertical mouse input is inverted so moving the mouse down tilts the view up. The first-person poller reads mouse deltas only; it does not synthesize Q/E or alter controller movement state. Straight movement with first-person enabled still needs live confirmation.

**Runtime status:** source change; gameplay acceptance is still needed for mouse direction, head articulation, camera tracking, and actor/animation stability. Build and package status are recorded with the candidate that contains this change; the source implementation is not runtime proof.
