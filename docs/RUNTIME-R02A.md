# R02A — live startup camera sampling

2026-10-05. Read-only process sampling on a fresh full copy of the installed PC Game directory at `C:/Users/Nick/Documents/ChatGPT/Personal Projects/gizmo-camera-r02a/Game`. No memory patch, injected code, synthetic input or installed game write. **Startup-only evidence: gameplay, title/menu and individual intro stages were not visually classified.** R02A remains open.

## Captures and provenance

`read_camera.py` opens only PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, verifies the exact executable path, checks the expected module base and rejects unexpected embedded type/consumer before reading bounded fields. Samples every 0.5 seconds; reads are not atomic. Exact PID, executable SHA-256, times, pointer values and failures are recorded in JSON. No stale captured heap address is reused.

The fresh copy EXE is the original installed build, not the older LAA-modified probe. Outputs currently reside in the scratch directory above:

| Run | PID | Samples | Output |
| --- | ---: | ---: | --- |
| First startup, older measurement proxy | 66176 | 60 | camera-4x3.json, measurement-proxy.log |
| Current proxy, windowed 960x720 | 66728 | 40 | window-4x3.json, window-4x3.log |
| Current proxy, windowed 1280x720 | 66616 | 40 | window-16x9.json, window-16x9.log |

First-run setup error: the legacy Temp proxy binary was a measurement build and ignored the INI; it created the engine's requested 1600x1200 fullscreen mode. The exact process was closed gracefully. The current repository proxy was then compiled into scratch and used for the two windowed runs. Its logs confirm configured=1, applied dimensions, Windowed=1 and CreateDevice success. Do not reuse the legacy binary for configured runs.

All three processes exited after a graceful close request. Registry exports before the first and after the last run have matching SHA-256 `d04038308af91052ece9b679326b965ececb1c4efdfbaf3efef3cef253c94370`. Copy/source file comparison is saved separately; no registry restoration was necessary.

## Live findings

The last sample of each run resolves an outer camera vtable 0x873658, embedded vtable 0x8a61f8, and slot+0x24 consumer 0x634aa0. The associated pointer is at **outer+0x230**, equivalently embedded+0x220.

Both configured output sizes retain FOV50, aspect1.33333337, near1 and far300 in outer state and associated submitted arguments. Transient FOV/aspect adjustments are zero in those last samples; far scale is1. **A 16:9 backbuffer did not correct the startup camera's 4:3 aspect.** This does not establish behavior of every sample, gameplay camera or UI pass.

Flag0x91768d is1 in the last samples, selecting the alternate projection builder0x6ee990. The previously characterized radians builder0x710e9c is therefore not sufficient evidence of this run's final projection matrix. Next: characterize the active alternate builder and locate the stored matrix, then capture a clearly identified gameplay state and compare its aspect behavior. No working FOV/aspect override is shipped.

## User-requested skip intro toggle

### User-identified main menu capture

The user identified the running research copy as the main menu (3D book/hands) and reported that the presentation is cropped. This is a user observation, not a captured-frame measurement. `menu-camera.json` records 20 samples over10seconds from the exact research-copy process. Last sample: outer0x03ee9030, recognized embedded vtable0x8a61f8/consumer0x634aa0, FOV50/aspect1.33333337/near1/far300, submitted arguments identical, transient adjustments0, far scale1, alternate projection flag1. This global camera's state does not prove it renders the book/hands or every menu element. Gameplay comparison remains pending; preserve the cropping report as a separate UI/presentation issue rather than claiming it is solved by an aspect change.

Plan an optional **Skip startup intro** preference, default off, limited to startup-only content; preserve title/menu initialization, credits, attract playback, `.dee` audio and in-level story cinematics. The 2026-10-13 cold-launch-to-CREDITS trace proves successful opens of six PC Bink `.smo` movies, but it does not classify the role of each clip. The old no-video conclusion is withdrawn in GAME-RUNTIME.md §5. Trace movie owner/selector, filename, timestamps and completion against visible startup/menu states before choosing a bypass; do not suppress every Bink movie or expose a control until it performs a verified startup-only action. Earlier injected Esc attempts failed for the tested injection methods.

## User-identified gameplay capture

The user entered controllable gameplay and reported the view is cropped there too, confirming the visual issue also occurs outside the menu. `gameplay-camera.json`: exact research-copy PID36000, original EXE SHA-256 `0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7`, 20 successful samples across10seconds. All samples retain the same global camera pointer0x03ee9030 and recognized embedded type/consumer. **Gameplay changes the camera state from menu50/1.33333337/1/300 to FOV40/aspect1.30999994/near1/far600**, with transient adjustments0 and far scale1. Thus50 is not a valid universal reset value, and runtime transitions change the camera fields without changing this object's address.

Stored projection matrix read at outer+0x180 (embedded+0x170): diagonal x2.09731102/y2.74747729, depth entries -1.00166941 and -1.00166941, perspective entry-1. All20 matrix diagonal ratios y/x are1.30999993, matching the submitted aspect. Alternate flag1 remains active. These are non-atomic memory samples of the identified object's stored matrix, not a GPU draw-pass trace. They demonstrate the existing gameplay projection still uses aspect1.31, not the configured1280/720 output ratio1.77778.

Static matrix-storage provenance: consumer0x634aa0 passes either builder's64-byte temporary to0x64a2f0, whose call0x6ec1a0 copies all16DWORDs to embedded+0x170. Alternate builder0x6ee990 initializes the matrix, derives the FOV scale and divides its horizontal coefficient by aspect. Luna's offline analysis identified this read location before sampling; the live sampler rechecks type/consumer before reading.

**Cropping is confirmed by the user in both menu and gameplay; its complete cause is not yet measured.** Incorrect aspect is proven in this camera, but viewport dimensions, actual client dimensions, scissor state, final presentation and menu layout must be distinguished before claiming an aspect change fixes clipping. Next bounded stage: record those dimensions/states and implement the smallest validated correction on the disposable copy. Preserve native cinematic FOV behavior and independent UI handling.

Remaining acceptance: cinematic lifecycle, GPU world/UI pass classification and reliable startup skip mechanism. No tests or app rebuild were performed; only the research proxy was built.

## Visible window dimensions and focus report

User relaunched the research copy and confirmed gameplay was visible, not minimized. Exact current process PID62896, HWND0x01a70d0c; proxy log records configured1280x720 backbuffer and successful windowed device creation. DPI-aware dimension reader reports window DPI168, **outer1280x720, client1256x656**. The current proxy passes desired client dimensions directly to SetWindowPos (outer dimensions), and only checks width. This is a proven sizing defect. Windows borders/title consume24horizontal/64vertical pixels in this run. A collector without DPI awareness reported717x374 logical client units, so coordinate awareness is essential; use the DPI-aware observation for physical sizing. An earlier zero-client measurement came from a minimized window, and a subsequently stale handle was rejected by PID verification; neither is a valid visible-window dimension.

User also reports the windowed game repeatedly takes keyboard/mouse control. Input capture/focus handling is a separate unresolved runtime issue: identify DirectInput cooperation, cursor clipping/capture, keyboard hook and activation behavior before choosing interception. Desired acceptance: switching to another app releases mouse/keyboard, game does not steal focus or consume background input, and deliberate return to the game restores controls. No claim that window sizing fixes this issue.

### Window sizing source fix prepared

Luna updated `native/d3d9proxy/proxy.c`: checks both client dimensions; derives the outer size from current style, extended style and menu using dynamically resolved GetDpiForWindow/AdjustWindowRectExForDpi; legacy AdjustWindowRectEx fallback when unavailable. Logs calculation/resize/read failures and resulting client dimensions. This follows the Windows API's client-to-outer rectangle contract: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-adjustwindowrectexfordpi . No camera, viewport or input hooks added.

Compiled just the updated proxy using installed LLVM-MinGW i686 into scratch `proxy-client-fix/d3d9.dll` (67584bytes). Not installed into the running copy yet; restart and actual client size/visual cropping acceptance pending. No unit tests or app rebuild. A PowerShell unquoted comma argument initially failed parsing before compiler execution, then correctly quoted invocation succeeded.

Input audit: existing proxy does not handle input focus/capture and uses SWP_NOACTIVATE during resizing. Docs identify KeyboardProc/SetCurrentHook and DirectInput, but no measured cooperative flags, cursor clip or foreground-grab cause. Next diagnostic must distinguish focus stealing from background input consumption; do not attribute the report to the keyboard hook merely because it exists.

### Corrected client-size run

User closed the research copy normally. Prepared DLL replaced only that copy's d3d9.dll (previous DLL preserved as scratch proxy-before-client-fix.dll), and PID4988 launched. CreateDevice succeeds at1280x720; proxy computes outer1304x784 at DPI168 and logs client1280x720. Independent DPI-aware GetClientRect/GetWindowRect confirms visible, nonminimized client1280x720/outer1304x784. Evidence: client-fix-launch.log and window-dimensions-after-fix.json.

**User visual acceptance fails:** crop still looks the same, apparently the top-left portion of the original picture. Window sizing defect is fixed, but it did not fix the main cropping. Next: inspect engine viewport/scissor/presentation rectangles and render targets. Original engine request1600x1200 vs overridden1280x720 is a candidate coordinate mismatch, not yet a proven drawing-call cause. Do not label crop fixed.

### Rendering diagnostic failed and rolled back

Optional first-device vtable-copy instrumentation was attempted for SetViewport/SetScissorRect/Present, forwarding unchanged calls with the real device as this. Research-only build launched PID57088. Before installing hooks, actual GetViewport returned1280x720 and GetRenderTarget/GetDesc returned1280x720. **Neither initial surface nor initial viewport is1600x1200.** Later state, screen-coordinate vertices and presentation behavior remain unknown.

After diagnostic installation the process exited with ApplicationError1000: c0000005, unknown module, fault offset0x2ae87401, PID0xdf00. No hooked rendering calls were logged. Do not infer a crop cause from this failed trace. Exact crash root cause remains unproven; swapping a native D3D device object's vtable is not accepted as safe for this runtime. Evidence preserved in scratch viewport-diagnostic-failed.log. Diagnostic removed from source and scratch configuration; last working client-fix DLL restored in research copy. Registry export hash still matches baseline. No installed game write.

Next diagnostic must use a supported forwarding interface or external debugger/call trace rather than modifying the real native device object. It must establish later viewport/scissor/presentation and screen-coordinate drawing without introducing a startup crash. Main crop, input focus and camera-aspect correction remain unresolved.
