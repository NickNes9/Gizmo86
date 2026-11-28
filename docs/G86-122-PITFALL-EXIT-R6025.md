# G86-122: Pitfall exit and R6025

## Source trace

- The current WinForms app's `ExitPitfall()` is in `src/Gizmo86.Next/Program.cs`.
- It identifies the selected game's process by executable path, rechecks the path immediately before acting, and logs an exit event.
- Before this change, the button called `Process.Kill()`. That is an abrupt process stop: it bypasses Pitfall's window-close and normal shutdown path. It cannot diagnose or repair a pure-virtual call raised during that shutdown path, and it risks losing unsaved progress.
- The older Avalonia implementation in `src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs` also contains a verified-process `Kill()` path. It is not the active `Gizmo86.Next` window implementation, and was deliberately left unchanged to keep this patch scoped.
- The native helper's `DllMain` skips explicit proxy teardown during process termination (`reserved != NULL`) and only does that cleanup for explicit `FreeLibrary` detach. This is intentional to avoid teardown under the loader lock; it is not evidence that the game's R6025 is fixed.
- The active helper build compiles `proxy.c` in C mode with LLVM-MinGW and static linkage (`native/d3d9proxy/build.ps1`). The inspected `DllMain` and its two attach-time workers use Win32 APIs; they do not register a C++ pure-call handler or contain a C++ shutdown/destructor path that can deterministically explain R6025. The startup-window worker is bounded to 125 passes; the taskbar worker is bounded to 2,000 ms. These observations make the helper's visible shutdown code an unsupported R6025 attribution, not proof that all injected hooks are safe.
- Existing Crystal native-item cleanup restores a validated stock vtable before calling the game's destructor (`native/d3d9proxy/crystal_native_item.h`, `BridgeCrystalNativeDestroy`). That is a separate inventory-object safeguard. There is no crash dump, call stack, or event record tying it to the reported exit dialog, so this issue does not attribute R6025 to Crystal or change inventory code.

## Change

The current Exit Pitfall button now requests `CloseMainWindow()` from the verified game process. If Windows reports that the close request was not accepted, Gizmo leaves the game running and tells the user to save and close it in-game. There is no forced-kill fallback. Exit logging records whether the close request was accepted.

## Evidence and limits

The user's report identifies a Microsoft Visual C++ R6025 pure-virtual-call dialog during an earlier Exit Pitfall attempt. The source history records the dialog as reported but contains no matching dump or stack. Earlier Windows Error Reporting records described in `docs/GIZMO-PRIORITIES-2026-11-26.md` were access violations (`0xC0000005`) at a different offset; they do not establish the cause of R6025.

This source change restores the game's normal close path and avoids abrupt process termination. Source inspection did not reveal a deterministic R6025 cause in the active app/helper shutdown path, and no stack is available to justify changing a hook or destructor. It does **not** establish that the game's pure-virtual call is repaired; a normal close could still reproduce the dialog. No build or runtime check was performed for this scoped change. To finish root-cause diagnosis, a future run must record whether the dialog appears after this close request and capture its process/module or a crash dump/stack. Save in-game before that check.
