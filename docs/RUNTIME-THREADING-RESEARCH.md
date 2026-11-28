# Pitfall PC multithreading feasibility

## Current runtime audit — 2026-11-14

The active proxy uses Direct3D 9, not Direct3D 9Ex. Its CreateDevice hook currently logs and forwards the game's BehaviorFlags unchanged. The proxy does not create a worker pool for game simulation and does not rewrite the game's thread model.

The useful measured performance result is not an engine-threading result: same-scene A/B captures showed 15–16 FPS with the normal cached HUD replay path and 56–61 FPS with that replay interception bypassed. Further isolation implicated the opcode 0x06 cached-list replay wrapper. The optimized, fingerprint-checked hud_replay_fast path removes repeated memory-region checks on that known path. The user later reported stable 60 FPS and no visible 4:3 HUD jump with the corrected profile. This supports a helper-overhead fix for that specific regression; it does not establish that every level or machine is now at 60 FPS.

The D3D9 D3DCREATE_MULTITHREADED flag only requests thread-safe Direct3D API calls and Microsoft warns that its extra locking can reduce performance. Existing runtime logs show the game already passes behavior flags 0x44, which include that flag (0x04) and hardware vertex processing (0x40). Do not add or force it; this does not parallelize game simulation.

The D3D9Ex-specific software vertex processing threading flag is not applicable to this game path. Changing Gizmo's own bitness, process priority, affinity, or the graphics API flag would not convert the closed-source 32-bit game into a parallel simulation. The executable is PE32 with Large Address Aware already set; a 64-bit rebuild requires source or a substantial engine replacement.

### Frame-rate boundary

The shim's FPS limiter waits before Present; it can cap presentation but cannot by itself raise the game's simulation/update rate. The user observed a 165 Hz/VSync-on run remaining at 60 FPS, while VSync-off configurations produced severe stalls and a frozen FPS display. Keep VSync on and the cap at the known stable value during baseline work. Do not treat 165 Hz as supported until the update loop and Present cadence are measured separately.

### Next evidence-led steps

1. Keep the accepted HUD fast path and production (trace-free) native build as the baseline.
2. On a repeatable scene, capture Present cadence, render-thread CPU time, waiting time, GPU 3D activity, and game thread stacks. The earlier WPR attempt failed on this machine before producing an ETL, so do not claim stack attribution from those older samples.
3. Separate game-update frequency from Present frequency. If updates remain at 60 while Presents increase, a cap change requires understanding the game timing/delta-time code before any patch.
4. Existing captures show D3DCREATE_MULTITHREADED is already set. Do not run a redundant flag A/B; use a valid per-thread ETW/WPA trace to establish whether game workers exist and where frames spend time.
5. For a verified CPU-bound game thread, identify the hot function and its state ownership before changing update ordering. Avoid speculative affinity, priority, global timer, or thread injection changes.

**Sources:** Microsoft Learn, [D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate), [Direct3D 9 multithreading issues](https://learn.microsoft.com/en-us/windows/win32/direct3d9/multithreading-issues), [D3DPRESENT intervals](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent), and [Windows CPU analysis](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis). Project measurements and code paths are recorded in [RUNTIME-PERFORMANCE-RESEARCH.md](RUNTIME-PERFORMANCE-RESEARCH.md).

Updated 2026-10-23 from read-only source and executable review.

## Conclusion

There is no safe “use more cores” switch established for the closed-source game. The available evidence does not show whether its engine already creates worker threads, and it does not attribute the view-dependent slowdown to a specific thread or function.

The D3D9 D3DCREATE_MULTITHREADED flag would make calls to the graphics API thread-safe. It does not distribute the game’s simulation, animation, visibility, physics, or draw-list generation over more cores. Microsoft documents synchronization overhead for this flag and warns that it can reduce performance. The game’s D3D9 proxy currently forwards the original BehaviorFlags unchanged in native/d3d9proxy/proxy.c, P9_CreateDevice.

## Current evidence

- The installed game is x86 PE32, machine 0x014C, optional-header magic 0x010B.
- Its current COFF characteristics are 0x012F; the 0x0020 Large Address Aware bit is already set. This expands the address space available to a compatible 32-bit process. It is not an x64 conversion and does not create worker threads.
- A read-only comparison of the supported executable and the disposable comparison copy found exactly one differing byte, at file offset 0x13E: the COFF characteristics. The supported copy has 0x012F (Large Address Aware set); the disposable copy has 0x010F (flag cleared). Their sizes and PE timestamps match. On 64-bit Windows, Microsoft documents a 4 GB user virtual-address limit for a 32-bit process with this flag, versus 2 GB when cleared. This can change memory headroom and is a possible stability variable, but it does not add threads or explain FPS by itself. Keep the executable identity fixed in any comparison; do not patch the supported executable as a performance experiment.
- DaveUltra's PC Ghidra notes identify a candidate central entity-update dispatcher at `PTLE+0x227EB0`. The notes describe a loop over a linked list of world entities and an indirect per-entity tick call through the entity vtable at `+0x2C`; the companion structure notes identify the list link and entity-data pointer. The notes say disabling the dispatcher stops movement while rendering and pause input continue. This gives us a concrete runtime profiling lead, not proof that it causes the observed slow frames or that it can safely be parallelized. The notes are community reverse engineering and are not yet matched to the supported executable hash or a live trace.
- The candidate RVA `0x227EB0` is inside the supported executable's `.text` virtual range, but beyond its on-disk `.text` raw data (`VirtualSize=0x55A000`, `RawSize=0x1B6400`, RVA starts at `0x1000`). There are no stored instructions at this RVA to verify statically from the supported file. The address therefore needs confirmation against the initialized runtime image before any sample attribution or hook work.
- The same community notes describe Harry's update path as handling movement and spawning objects such as TNT, and separately document entity/world insertion for projectiles and effects. **Inference:** work inside the update traversal can mutate shared world state. Because the dispatcher walks a live linked list, moving per-entity ticks to worker threads could race entity creation/removal, collision registration, or update ordering. A dependency and ownership audit is required before any parallel update experiment.
- The same-session camera comparison reported 15 / 54 / 15 FPS. The slow-view sample showed 24.7% GPU 3D and the smooth view 34.4%. Pitfall's busiest thread was observed, but the second sample has no per-thread CPU time or sampled stack. The cause remains unisolated.
- Gizmo86 itself already publishes a Windows x64 build. This is separate from the x86 Pitfall process and does not change the game’s threading.
- The packed executable and its runtime-resolved imports do not provide a complete thread inventory from static imports alone.

## Practical path

First capture thread count, per-thread running/waiting time, and sampled stacks at the same lagging and smooth camera angles. Compare those with Present waits, GPU engine activity, and helper timings. Use DaveUltra's entity-update dispatcher notes to guide stack inspection, but verify the mapped address and call path against the initialized supported build before attributing cost or installing any probe. Use the pass-through comparison in RUNTIME-PERFORMANCE-RESEARCH.md to isolate proxy overhead.

Only consider parallelizing a game subsystem if a trace identifies expensive independent work and the game's update ordering, shared state, ownership, and synchronization are understood. A D3D9 thread-safety flag is not a performance experiment for that question. Gizmo's own independent asset decoding or indexing can use background work on its own merits, but that would not speed up Pitfall gameplay.

## Sources and provenance

- Local executable header: D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe, SHA-256 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F; read only on 2026-10-23.
- native/d3d9proxy/proxy.c forwards BehaviorFlags to the real D3D9 CreateDevice.
- Microsoft: Threading Differences between Direct3D Versions: https://learn.microsoft.com/en-us/windows/win32/direct3d11/overviews-direct3d-11-render-multi-thread-differences
- Microsoft: D3DCREATE flags: https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate
- Microsoft: CPU analysis in Windows Performance Recorder/Analyzer: https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis
- Microsoft: PE format: https://learn.microsoft.com/en-us/windows/win32/debug/pe-format
- Microsoft: Windows memory and address-space limits: https://learn.microsoft.com/en-us/windows/win32/memory/memory-limits-for-Windows-releases
- DaveUltra: PC function notes, `Functions.txt` (`PTLE+0x227EB0` entity update dispatcher): https://github.com/DaveUltra/ptle/blob/master/Memory%20Research/PC/Functions.txt
- DaveUltra: PC structure notes, `Structures.txt` (entity list and tick-entry layout): https://github.com/DaveUltra/ptle/blob/master/Memory%20Research/PC/Structures.txt
- No game, settings, source, or binaries were changed or launched.

### Read-only executable import audit — 2026-11-14

Re-read the installed file D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe. SHA-256 remains 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F. llvm-readobj reports COFF-i386, 32-bit address size, and COFF characteristics 0x012F (including Large Address Aware). Its visible static import table contains only kernel32.dll with LoadLibraryA, GetProcAddress, VirtualAlloc, and VirtualFree.

A bounded raw-byte scan found none of the plain ASCII or UTF-16 names CreateThread, _beginthread, timeGetTime, QueryPerformanceCounter, GetTickCount, Sleep, WaitForSingleObject, or SetThreadPriority. This does not prove that the game has no threads or timing calls: the image is packed, and LoadLibraryA/GetProcAddress allow late resolution after unpacking. Static import inspection therefore cannot answer the thread-count or engine-clock question. A runtime thread/stack trace or unpacked image is needed.

No game was launched and no executable bytes were changed.

### Supported versus disposable executable flag comparison — 2026-11-14

The supported executable at `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe` has SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`. The disposable copy at `D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe` has SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`. A byte comparison found a single differing byte at offset `0x13E`, which changes the PE COFF characteristics from `0x012F` to `0x010F` and clears `IMAGE_FILE_LARGE_ADDRESS_AWARE` in the disposable copy. Both files are 1,850,880 bytes and have the same 2004-09-08 PE timestamp.

On 64-bit Windows, the flag gives a compatible 32-bit process up to 4 GB of user virtual address space; with the flag cleared, the limit is 2 GB. Address space is not the same as physical RAM, and this flag does not make the game 64-bit or multithreaded. It is a plausible memory-stability difference worth retaining as a controlled variable, not an FPS fix. No executable was modified or launched for this comparison.
### Community mod threading example — DaveUltra PTLE CheatLab

The public DaveUltra/ptle repository README documents a PC Ghidra project, a Cheat Engine table, known virtual tables, and a mod SDK. Its CheatLab plugin source creates a worker thread for the command-palette window and message loop. Separately, it detours EIPlayer_Tick and calls the original function inline before applying its cheat changes. This demonstrates a practical separation: a mod's command UI can run on its own thread while gameplay mutation remains on the game tick. It is not evidence that Pitfall's simulation is already multi-threaded or that moving gameplay work to a second thread is safe.

This source is useful for function-address and ownership research because the static executable is packed and exposes almost no imports. The next credible engine-threading evidence should come from its PC Ghidra project or a runtime trace, not from adding a generic thread to the proxy.

**Source:** [DaveUltra/ptle repository](https://github.com/DaveUltra/ptle); [CheatLab main.cpp at commit 246f0483b837bed01ca1575c2808095f6dd4e1a3](https://github.com/DaveUltra/ptle/blob/246f0483b837bed01ca1575c2808095f6dd4e1a3/Mods/PTLE_Mods/src/CheatLab/main.cpp).
**Limits:** read-only source review. No community code was copied, and no claim is made about the internal engine thread count.
The same repository exposes a 36,060,485-byte Ghidra project archive named PITFALL The Lost Expedition.exe.gzf under Memory Research/PC/Ghidra. The matching filename is only a lead: verify its analyzed executable identity against the local SHA-256 before trusting function names or addresses. No project archive was downloaded or imported in this pass.
**Project archive:** [PC Ghidra project listing](https://github.com/DaveUltra/ptle/tree/master/Memory%20Research/PC/Ghidra).
### Game-selected D3D9 threading flag — 2026-11-14

Several existing runtime captures report `CreateDevice ... behaviour=0x00000044`, including the HUD-cache, HUD-renderer, UI-anchor, and taskbar/Bink captures under `artifacts/research`. The flag value is the combination of `D3DCREATE_MULTITHREADED` (0x04) and `D3DCREATE_HARDWARE_VERTEXPROCESSING` (0x40). The proxy forwards these behavior flags unchanged. Pitfall already requests thread-safe Direct3D API access.

This is not evidence that gameplay simulation, physics, animation, visibility, or command generation runs across CPU cores. The flag only asks the D3D runtime to make API calls thread-safe; Microsoft notes the extra global-lock ownership can reduce performance. Do not add a second opt-in flag or force it on. Keep the game's existing request intact.

The actionable next step is a valid WPR/WPA capture of the same slow and smooth camera views, with per-thread sampled stacks, running/ready/wait time, D3D Present duration, and GPU engine activity. The earlier WPR attempt did not produce an ETL, so no thread-level bottleneck conclusion is available yet.

Sources: [Microsoft D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate); [Microsoft D3D9 multithreading issues](https://learn.microsoft.com/en-us/windows/win32/direct3d9/multithreading-issues); [Microsoft CPU analysis with WPA](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis).

### Repeatable CPU/GPU capture helper — 2026-11-14

The host exposes WPR built-in profiles GeneralProfile, CPU, and GPU. A bounded 75-second capture helper is available at scripts/capture-pitfall-runtime-trace.ps1. Run it from an elevated PowerShell window while Pitfall is open in the target save. It first checks that WPR is idle, captures GeneralProfile plus GPU to file, stops automatically after 75 seconds, and confirms the ETL exists and is non-empty. It does not cancel or take over an existing WPR recording. Keep the matching gizmo86-d3d9.log beside the ETL for correlation.

The capture sequence allows 15 seconds for focus/scene settle, then 15 seconds each on the slow, smooth, and slow camera views. It now also writes a per-thread CPU-time CSV once per second, labeled by scene phase. Correlating those thread IDs with the proxy's Present-thread ID can show whether CPU time is concentrated on one thread or distributed across several. The companion `scripts/summarize-pitfall-thread-samples.ps1` reports each phase's CPU use relative to one logical core and writes a sidecar summary. This CSV has no call stacks and cannot prove what a busy thread is doing; WPA remains needed for sampled stacks, ready/wait time, context switches, and GPU events. It is capture instrumentation only; no trace has been run by this change.

The trace helper samples the running Pitfall process once per second and records cumulative CPU time, per-sample CPU delta, thread state, and wait reason when available. It also records the exact executable path and SHA-256, main-module base, and runtime VA corresponding to the community entity-update RVA so runs of the supported and disposable copies cannot be confused and trace addresses can be interpreted against the loaded image. It does not change process priority, affinity, game memory, or frame pacing. A same-scene capture with the matching D3D9 proxy log is still required before drawing a performance conclusion.

### Executable identity and capture targeting — 2026-11-14

The installed supported game is named `PITFALL The Lost Expedition.exe`, not `PITFALL.exe`. Its SHA-256 is `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`, matching the executable fingerprint already used for supported-build memory research. The disposable copy has a different SHA-256 (`0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`). Because there are multiple copies, the capture helper now selects the actual Pitfall process by its executable name and saves the image path and SHA-256 to a metadata sidecar; the thread-summary script repeats those identifiers in its report. This prevents measurements from being attributed to the wrong executable.
### Modern-threading guidance and trace-tool readiness — 2026-11-14

Microsoft's D3D9 documentation confirms two important constraints for this project:

- `D3DCREATE_MULTITHREADED` makes D3D API calls thread-safe. It adds synchronization overhead and can reduce performance; it does not parallelize game simulation. Pitfall's captured `0x44` flags already include it together with hardware vertex processing.
- D3D9 requires `CreateDevice`, `Reset`, `TestCooperativeLevel`, and the final device `Release` to run on the window-message thread. Moving these calls into a helper worker is a deadlock risk, so a generic threading patch is not a safe performance experiment.

This leaves engine-level parallelization dependent on identifying game-owned worker threads and safe task boundaries in the game code. No thread injection, affinity, or priority changes are justified before a trace.

Host readiness check: `wpr.exe`, `tracerpt.exe`, and `logman.exe` are available. `wpa.exe`, GPUView, and PresentMon were not found on PATH or in the usual Windows Kits / Intel install locations, and there are no ETL captures in the project artifacts. The 2026-10-24 WPR failure `0xc5585011` is consistent with missing elevation: Microsoft documents that this error can occur when WPR is not run as administrator. The capture helper now checks for elevation before ETW mode and offers `-CpuOnly`, which records per-thread CPU deltas and wait-state snapshots without WPR or an elevated shell. That mode can identify CPU-time distribution but cannot provide sampled stacks or GPU timelines. Until a valid ETL is captured and opened in WPA (or a compatible analyzer), function-level thread attribution remains unknown.

**Next step:** keep the accepted, trace-free 60 FPS/VSync-on profile. Run `scripts/capture-pitfall-runtime-trace.ps1 -CpuOnly` for the 75-second same-scene slow/smooth/slow thread sample without elevation. For sampled stacks, scheduling details, and GPU timelines, run the same script without `-CpuOnly` from an elevated PowerShell window and open the ETL in WPA. Keep the matching `gizmo86-d3d9.log`; compare per-thread CPU, ready/wait time, sampled stacks, D3D Present spans, and GPU engine activity before changing threading or presentation behavior.

**References:** [Microsoft D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate), [Microsoft D3D9 multithreading issues](https://learn.microsoft.com/en-us/windows/win32/direct3d9/multithreading-issues), [Microsoft WPA CPU analysis](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis).

### Windows-native D3D9-to-D3D12 mapping option — 2026-11-14

Microsoft's open-source D3D9On12 project documents a D3D9 mapping layer included as an OS component in Windows 10. It translates the D3D9 device work through Microsoft's D3D12 Translation Layer. Microsoft also exposes explicit `Direct3DCreate9On12` / `Direct3DCreate9On12Ex` entry points so an application can request that path.

Local feasibility check on the development machine: both `C:\Windows\SysWOW64\d3d9.dll` (the x86 path used by Pitfall) and `C:\Windows\System32\d3d9.dll` export `Direct3DCreate9On12` and `Direct3DCreate9On12Ex`. This establishes that the entry points exist on this machine only; it does not establish their presence on every target Windows build or a successful game run.

#### Isolated proxy experiment implemented — 2026-11-14

The x86 proxy now has a native-only sidecar, `gizmo86-runtime-experiments.ini`, with one supported key: `d3d9on12=1` opts into `Direct3DCreate9On12`; omitting the file or setting `d3d9on12=0` keeps the ordinary D3D9 driver. The sidecar is independent of Gizmo's generated settings file, so Apply Settings does not erase the experiment. The proxy logs the requested backend and queries a successfully created device for `IDirect3DDevice9On12`.

If Windows does not export the On12 entry point or it returns no D3D9 object, the proxy uses native D3D9. If the mapped object is returned but both configured and safe windowed device creation fail, the proxy retries device creation through native D3D9 at the adapter's current size, with multisampling disabled. This fallback never retries exclusive fullscreen. The existing D3D9 presentation hooks stay in the same proxy path.

This is a more relevant first graphics-translation experiment for a Windows-only release than adding a generic thread. It could change driver/runtime behavior, but available documentation does not promise a performance gain for Pitfall. Microsoft documents that a D3D9On12 device exposes `IDirect3DDevice9On12` and that a null D3D12 device in an enabled override applies to adapters not matched by another override. The proxy uses the OS mapping entry point; it does not bundle an alternate D3D9On12 implementation. Microsoft explicitly advises shipping applications not to override the OS implementation with a separately built older copy.

Keep it as an opt-in candidate, never the default, until the same save and camera are compared against native D3D9 with identical VSync, cap, display mode, helper hooks, and executable hash. Capture Present cadence, game-thread CPU/waits, GPU activity, device-reset behavior, and gameplay correctness. If device creation or reset crosses the window-message thread, stop; D3D9's thread-affinity requirement still applies. The proxy has since compiled into isolated candidates, but it has not been exercised in Pitfall, so the backend remains unaccepted.

### DXVK on Windows — support boundary

DXVK remains a possible second experiment, but its maintainers state that Windows use is not officially supported and list driver, overlay, DLL-loading, fullscreen, variable-refresh, and frame-latency caveats. The official README primarily documents its Linux/Wine path. Do not bundle it or recommend it as a universal performance fix. Its local `d3d9.dll` would also collide with Gizmo's current proxy entry point unless a separate, x86-compatible chaining arrangement is implemented and validated.

**Sources:** Microsoft, [D3D9On12 repository](https://github.com/microsoft/D3D9On12), [D3D9On12 API overview](https://devblogs.microsoft.com/directx/coming-to-directx-12-d3d9on12-and-d3d11on12-resource-interop-apis/), and [D3D12 Translation Layer specification](https://github.com/microsoft/DirectX-Specs/blob/master/d3d/TranslationLayerResourceInterop.md); DXVK maintainers, [Windows support notes](https://github.com/doitsujin/dxvk/wiki/Windows) and [project README](https://github.com/doitsujin/dxvk). Research and an opt-in proxy implementation only: no translation DLLs were downloaded or bundled, and no Pitfall runtime result is claimed.

### D3D9 multithreading and frame-pacing candidate update — 2026-11-14

Microsoft's D3D9 `D3DCREATE_MULTITHREADED` flag makes API calls thread-safe and adds synchronization overhead; it does not parallelize game simulation or rendering work automatically. Pitfall already passes behavior flags `0x44` (multithread-safe plus hardware vertex processing), and the proxy forwards them unchanged. A safe route to more game-process threads therefore requires profiling and modifying the game's own work scheduling, not adding another generic thread or forcing this flag.

The isolated r2 proxy includes a targeted pacing adjustment: when the actual device uses synchronized presentation and the configured FPS cap is at or above the detected desktop adapter refresh, the helper skips its additional QPC wait. Microsoft documents that `D3DPRESENT_INTERVAL_ONE` completes at most one Present per adapter refresh period. Lower caps and VSync-off continue through the existing limiter. This avoids duplicate pacing in the specific high-cap/VSync-on case; it does not change the game update loop and does not establish that gameplay can run above 60 updates per second.

The r2 executable is based on the unchanged release-candidate-20261114-runtime-baseline-r1 app package. Its replacement x86 D3D9 proxy compiled and was copied into a separate candidate folder. Native D3D9 stays the default; the D3D9On12 path stays opt-in through the sidecar. No game, automated suite, WPR trace, or performance capture was run. The change needs a same-scene 60-cap then 165-cap VSync-on comparison; only after that should the optional On12 path be compared.

Candidate: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\Gizmo86-runtime-on12-candidate-20261114-r2\package\Gizmo86\Desktop\Gizmo86.exe`. Proxy SHA-256: `A06BD7FF7AD5730530161C415B75C212F48D6ED76463EB37BA88FCD42422AC0A`.

**Sources:** Microsoft Learn, [D3DPRESENT](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent), [D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate), and [Top Issues for Windows Titles — excessive synchronization](https://learn.microsoft.com/en-us/windows/win32/dxtecharts/top-issues-for-windows-titles). These establish API behavior and general cautions; they do not predict Pitfall's measured performance.

### D3D9On12 does not provide a gameplay-threading switch — 2026-11-14

Microsoft's D3D9On12 source describes a driver mapping layer: the D3D9 runtime validates commands, passes them through the D3D9 driver interface, and D3D9On12 translates them to D3D12 calls. The implementation uses the D3D12TranslationLayer's immediate context. This can change the graphics compatibility and driver path on newer systems, but it does not move Pitfall's simulation, physics, animation, or entity updates onto more CPU cores. Its performance value for this game is unknown until a controlled comparison.

The source also says D3D9On12 is an operating-system component and advises shipping applications not to replace it with a separately built older copy. Keep Gizmo's experiment on the Windows-provided mapping path and native D3D9 as the default. The existing `d3d9on12=1` candidate is only a local opt-in test.

**Credit and verification:** Microsoft DirectX maintainers, [D3D9On12 source and architecture](https://github.com/microsoft/D3D9On12), inspected 2026-11-14; compared the documented creation path with the local `native/d3d9proxy/proxy.c` implementation. This is a source-level conclusion only. No Pitfall run or performance capture was made, and no improvement is claimed.

## 2026-11-28 — PC engine time-step candidate

At a 165 FPS cap with VSync on and a reported 165 Hz display, the latest capture still shows about 60 Present calls and input polls per second. Gizmo's limiter reports zero wait. The last eight sample windows show 0.48–1.44 ms inside Direct3D Present per frame.

In the saved R00B runtime image, the float at VA 0x917794 is 1/60. The routine at 0x6157E0 divides its input or a clamped value by that float and stores a bounded integer at 0x8FB964. Its caller at 0x615BCE can multiply that integer by the same float and store the result at 0x8FB968. A separate branch bounds the incoming delta using multiples of 0x917794. These are engine time-step calculations. Determine which branch gameplay uses and whether the main loop waits on the same interval before treating the constant as a render cap. Changing it prematurely could alter simulation timing.

Next capture target: correlate the branch, the incoming and outgoing deltas, and the game thread's wait stacks with frame submissions in a steady gameplay scene.

### Low FPS and simulation delta

R00B disassembly at 0x615BCE–0x615CE4 shows two paths writing the shared timing value at 0x8FB968:

- With the timing-object flag at +0x05 set, the engine publishes an integer multiple of 1/60 second. It also computes a nominal rate as 50 or 60 divided by that integer. This is arithmetic inside the timing routine, not a demonstrated render throttle.
- With that flag clear, the engine bounds the incoming delta to 1–15 nominal steps, then averages it with the two previous values at +0x20 and +0x24. It publishes that average. After the history settles, a steady 30 FPS input could produce roughly 33 ms here versus roughly 17 ms at 60 FPS. The exact value depends on where the input delta comes from.

The shared value has readers throughout the executable. This establishes a possible connection between lower FPS and how far motion advances in an update. It does not establish whether collision uses that value or subdivides movement. To resolve that, compare the timing flag, input delta, published delta, and movement/collision update count at 60 and 30 FPS in one reproducible scene. Record the same movement against a wall or ledge on both runs. If the published delta grows while collision checks remain once per frame, that supports the clipping explanation. If collision runs multiple fixed steps, investigate contact resolution and state ordering instead.

### Native main-loop frame wait

RC114 changed the nominal simulation step to 8.33 ms, and the captured game still submitted roughly 60 frames per second. The R00B main-loop update at 0x6159F0 checks elapsed time at 0x615B10 against the separate float at 0x8A56A0 (16.57 ms). Below that deadline it subtracts elapsed seconds, converts the remaining duration to milliseconds, and calls Sleep at 0x615B32. Both references to the deadline in the saved image are in this wait. RC115 changes that deadline to 8.33 ms only with a 120 FPS cap and VSync off, after checking the executable fingerprint, instruction bytes, and original constant. The simulation-step experiment has been removed. The uncapped work between frames and gameplay behavior above 60 FPS still need live measurement.

### RC120 world-update pacing result

The live capture confirms about 120 Present calls and input polls per second with about 60 world dispatches per second in steady gameplay. The user confirmed normal speed but reported missed jumps, uneven control response, and intermittent Harry flicker.

The skipped dispatcher does more than call the entity tick. It runs world preparation, calls 0x6B48A0 before iteration, invokes entity vtable slot +0x2C in two paths, and calls 0x6B48C0 and 0x6252D0 before returning. The capture does not identify which of those operations the flicker depends on. The input poll continues on skipped frames. A button edge can therefore be overwritten by a later poll before a world update consumes it, which is a credible explanation for missed jumps and still needs a targeted trace.

Keep this as research. Investigate the game action edge consumer and the work surrounding the entity ticks before introducing a configurable tick-rate control. Validate a quick tap, a held jump, directional changes, and player visibility together.
