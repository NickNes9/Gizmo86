# Runtime display/focus correction prototype — 2026-10-05

User scope: arbitrary output resolutions/aspects, windowed input/focus, widescreen/FOV and unstretched UI. This is the first measured substage: engine dimensions and background focus acquisition. **Full aspect/FOV/UI settings remain pending.** Installed game and organized collection are untouched.

## Findings and corrected hypotheses

Fresh disposable-copy startup capture in `C:/Users/Nick/Documents/ChatGPT/Personal Projects/gizmo-camera-r02a/live-api-capture-01` records exact PID/build, module/user32 paths/export addresses and a5672960-byte exact module image. Main snapshot SHA256 b2a088da5217de2a62a83f67f5268224576d1c95d2b6a73d0f6c21008876c3af. New read-only inventory script discovers focus API addresses in the remote32-bit user32 export directory and identifies instruction references; no stale heap addresses are used.

At preferred base400000, game API slots869230/86926c hold SetForegroundWindow/SetFocus; FF15 callers are verified in the live snapshot. The loop at68f231 checks keyboard-hook module/global state, then calls SetFocus at68f24b and SetForegroundWindow at68f258 on game HWND93ed60. The delay call immediately before it passes50. This explains a plausible repeated focus acquisition path and matches the reported typing behavior; user input acceptance is still required.

**Do not force93ed64 true.** Its full meaning is unresolved; it controls this loop and other engine paths. An early commentary called it a fullscreen/window-mode flag too strongly. Similarly940d90 participates in multisampling setup; it is not a confirmed native window-mode toggle. Neither byte is modified. Original KBhook.dll has only GetAsyncKeyState and CallNextHookEx imports; its MyKeyboardProc suppresses Win keys, Alt keys and certain shortcuts. It does not itself call a focus API. No replacement keyboard DLL is made.

Global dimensions940d98/940d9c and renderer mode at926790+28/+2c still contain1600x1200 while the backbuffer/client is1280x720. Registry initialization6e8d12/6e8d18 writes the global dimensions. Device setup6983f0 copies its mode descriptor to this+28; CreateDevice at697fb2 passes renderer+ed4 presentation parameters and renderer+74 device output. Later engine fields therefore retain the original resolution if only a local copy of presentation parameters is overridden.

Initial viewport/render target were already1280x720 in the previous diagnostic. This new mismatch is **engine state**, not proof that the initial GPU viewport was1600x1200. The previous native D3D vtable-copy diagnostic crashed and remains withdrawn.

## Prototype implementation

New engine_bridge.h, opt-in INI `engine_display=1`, defaultoff. Runs after successful device creation on the research copy. Checks exact original EXE SHA2560cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7, PE32/preferred base/image size/timestamp, focus/mode instruction bytes, writable field bounds, actual HWND/device ownership, original dimensions and original API-slot values. Any failed prerequisite refuses engine changes.

It synchronizes global and renderer mode dimensions, then the owning caller's presentation parameters. Two verified game API slots are redirected to guarded wrappers: background focus/foreground acquisition targeting this game process returns failure; normal foreground use forwards to user32. No other process's APIs are patched. Callback DLL is pinned for this process lifetime, so callbacks cannot point into an unloaded module. Changes last only for that game process; disabling needs restart.

The proven game keyboard hook is unhooked only after checking the installed KBhook MyKeyboardProc pointer matches the game's stored callback. Handle is zeroed only on successful OS removal; SetCurrentHook is informed when available. This allows normal desktop shortcuts. DirectInput/background mouse behavior is not assumed fixed by this alone.

## Live readback

Prototype1280x720 run stayed alive through capture and closed gracefully. Evidence in engine-display-capture-01 and engine-display-launch-01.log:

- globals, renderer mode and stored presentation dimensions all1280x720;
- stored presentation Windowed=1;
- game keyboard hook handle0;
- uncertain93ed64 unchanged0;
- repeated background SetFocus/SetForegroundWindow calls were refused and logged.

Capture SHA2564cdd8c6a6b4e51befc71ed0845fa36171455644a73c3900506071b81bdbc5bee. Registry export after run SHA256 d04038308af91052ece9b679326b965ececb1c4efdfbaf3efef3cef253c94370 matches the pre-run baseline. No disk EXE/archives were patched. CryptoAPI link added to native build; opt-in bridge is not enabled by the current app's standard mode configuration.

## Remaining acceptance and next work

### User acceptance result — 2026-10-05

User reports cropping unchanged. Switching to another program no longer pulls focus back, confirming that part of the guard behavior. However, the game remains above other windows and consumes inputs typed outside the game. Therefore focus acquisition is improved, but background input and window stacking remain failed acceptance criteria. Engine dimension synchronization did not resolve the visual crop. Do not mark this prototype accepted or integrate it as a complete windowed fix. Next read-only capture extends API inventory to SetWindowPos, key polling and window rectangle/style APIs; separate static traces investigate background input and cached render coordinates.

### Follow-up evidence and correction

`input-window-capture-01` (main-image SHA256 `4c729cc1bd7e27ac463538b43e97142b0d53ad13b50ee512bad4337097ed358b`) resolves SetWindowPos at game slot `0x86923C`. The call at `0x60D68F` explicitly pushes `HWND_TOPMOST` (-1), with flags 0 and dimensions from `0x940D98/9C`. The bridge now verifies this instruction sequence and original API pointer, redirects only the game's slot, and converts topmost requests for its own window to HWND_NOTOPMOST. It also removes an existing topmost flag. Background requests do not activate the window. Compilation succeeded; this source change awaits installation and live acceptance.

`display-input-capture-01/state.json` captures the display object's heap record from a fresh disposable-copy process (PID 68628). Global dimensions were 1280x720, but selected descriptor was `[1600,1200,60,21]`. Owner `0x920E00` has vtable `0x8A9710`; descriptor pointer is stored at +0xD4, count +0xD8 (56), selected index +0xDC (0). Its logical dimensions +0xC/+0x10 are 640x480 and must stay intact. The heap pointer is run-specific.

The renderer reads width/height from this descriptor at `0x699DC9` onward and submits it to SetViewport at `0x699E38`; cinematic viewport code also reads it before SetViewport at `0x69B237`. The prior bridge updated only the renderer's copied mode and missed this source descriptor. The correction validates owner type, bounded count/index, writable descriptor and original dimensions, then synchronizes its first two DWORDs with the output size. Refresh rate/format and logical UI dimensions remain intact. Source implemented; live readback and visual acceptance pending.

Same capture resolves DirectInput8Create to game slot `0x869014` (mirror `0x8E28F0`) and JMP thunk `0x797C50`. Expanded user32 capture found no direct main-image key polling pointers among GetAsyncKeyState/GetKeyboardState/GetKeyState. This does not prove all input paths; DirectInput cooperation and device polling are being traced. Microsoft documents automatic background release for foreground cooperative devices: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee415221(v=vs.85) .

### Combined build installed; acceptance checkpoint — 2026-10-06

The follow-up implementation and installation are complete. Read [RUNTIME-CROP-TRACE.md](RUNTIME-CROP-TRACE.md) and [RUNTIME-INPUT-TRACE.md](RUNTIME-INPUT-TRACE.md) for the detailed traces. DirectInput already requests foreground cooperation, so those flags are preserved. Two verified relative call sites in the game update are redirected to pinned DLL callbacks: keyboard call `0x663BBE` and controller call `0x663BAD`. Background keyboard polling clears the same current/previous 256-byte buffers as the engine's error path and skips acquisition/state reads. Background controller polling returns null, matching its existing failure result. Foreground calls use the original routines, with another focus check after polling. No DirectInput or native D3D vtables are modified.

The combined DLL SHA256 is `6626871742c58643a1d45e91bfd5e874561e0ac3c3599de3d42134e54f90d71d`. It is installed in the research copy's `Game/d3d9.dll`, mirrored in `proxy-engine-display/d3d9.dll`, and saved at project `native/d3d9proxy/out/d3d9.dll`. Previous research DLL is retained as `proxy-engine-display/d3d9-before-descriptor-input.dll`. Project source is `native/d3d9proxy/engine_bridge.h`. The current Gizmo app does not enable the opt-in bridge through its standard configuration, and the installed original game remains untouched.

Two bounded startup captures completed and each owned research process was closed normally:

- `display-input-capture-02-fixed`: selected descriptor `[1280,720,60,21]`, globals `[1280,720]`, logical dimensions `[640,480]`, topmost false, both input calls resolve inside the research DLL, foreground input path logged.
- `display-input-capture-03-background`: restored the previously active desktop window successfully; foreground PID differs from the game, topmost remains false, both keyboard buffers are zero, and log records `keyboard input blocked (background); cleared current/previous state`. Repeated attempts to reacquire focus were refused.

These confirm corrected source dimensions, normal stacking state and execution of the background keyboard guard. They do not establish final rendered appearance, every input device, or controls after a gameplay transition. No unit suite was added/run for this native runtime milestone. The research game is closed and ready for manual acceptance at 1280x720 windowed.

User must check menu/gameplay crop and typing in another app, plus intentional click/Alt-Tab return and keyboard/mouse controls. Do not claim the visible crop or complete input behavior fixed until that passes. If accepted, integrate custom dimensions/window mode into Gizmo settings with valid mode/range checks and fail-closed build compatibility. Camera aspect still needs its own proven update path, and FOV override must respect camera/cinematic lifecycle. HUD/text/input scaling is separate. Do not advertise any-resolution/any-aspect support from one1280x720 run.

Separate requested viewer adjustment: see-through wireframe now draws all front/back edges without filled faces or depth occlusion. No tests/checks added for this simple change. Desktop publish completed at artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe and the former bin publish location. Final native prototype build includes callback-module lifetime pinning; its manual crop/focus acceptance is pending.
