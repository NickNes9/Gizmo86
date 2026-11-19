# Runtime modernization: stability, frame pacing, and threading

Updated 2026-11-14. This plan is for Pitfall runtime behavior, not the Gizmo UI.

## What the evidence says

- The installed game executable is a 32-bit x86 PE32 process and already has the Large Address Aware bit. Gizmo's x64 build does not change Pitfall's architecture or make its simulation multi-core.
- The supported executable and a disposable copy differ only in the PE Large Address Aware bit: supported is enabled (4 GB user address space on 64-bit Windows), disposable is disabled (2 GB). Keep the executable hash constant in performance/stability captures. This is memory headroom, not a frame-rate or threading switch.
- Community PC Ghidra notes identify a candidate world-entity update loop at `PTLE+0x227EB0`, with indirect per-entity tick dispatch. Use this to guide runtime stack analysis; its cost and safety are not established for the supported binary.
- That RVA falls in the supported EXE's `.text` virtual span but outside its raw on-disk bytes. Verify it in the initialized process image before interpreting samples or adding a hook.
- The same notes describe player update calls that can spawn TNT and separate entity/world insertion functions. This suggests the update traversal may mutate shared world state; do not parallelize ticks until list mutation, collision registration, and ordering are traced.
- The game creates a Direct3D 9 device through Direct3DCreate9; the proxy logs and forwards the game's device behavior flags. We have no source-level proof of the game's complete worker-thread inventory.
- The camera-specific 15–16 FPS regression was reproducibly caused by Gizmo's cached HUD replay hook group. The trace-free hud_replay_fast profile restored the user's reported 60 FPS on that view and the user later confirmed stable 60 FPS with widescreen HUD behavior. This is a confirmed helper-path result, not proof of a universal 60 FPS guarantee.
- The 165 Hz/VSync-on run stayed at 60 FPS, and VSync-off runs stalled. The current limiter controls presentation cadence; it does not demonstrate that the game's simulation loop can run above its internal update rate.

## Threading decision

Do not force D3DCREATE_MULTITHREADED by default. Microsoft describes it as making Direct3D calls thread-safe and notes the extra critical-section ownership can degrade performance. It is useful when a program calls D3D from threads that need concurrent access; it does not parallelize game logic. Direct3D also constrains which thread may create/reset/check/release a device, so moving calls across threads casually can deadlock.

Do not change process affinity or priority as a substitute for profiling. Windows already schedules runnable threads across available logical processors. A single CPU-bound game thread will still limit throughput even when the rest of the CPU is idle.

## Work sequence

### Stage 1 — preserve the stable baseline

- Use a trace-free x86 helper with the accepted hud_replay_fast path.
- Keep VSync on and use the previously stable 60 FPS baseline.
- Record helper/config hashes, the same level and camera angle, displayed FPS, Gizmo CPU/RAM/GPU cards, and any watchdog lines.
- Keep the game executable fixed by SHA-256; the supported and disposable copies have different Large Address Aware settings and therefore different address-space limits.
- Keep the earlier view-dependent captures separate from new measurements; they used different profiles and sampling methods.

### Stage 2 — identify any remaining bottleneck

- Capture the same slow and smooth views with per-thread running and waiting time and sampled stacks.
- When the supported binary's initialized code mapping is confirmed, check whether samples pass through the documented entity-update dispatcher and its virtual tick calls. Do not move that loop or its entity calls to worker threads based on the static note alone.
- Compare game-thread CPU time, Present duration, frame-time distribution, and GPU engine activity.
- The earlier Windows Performance Recorder attempt returned `0xc5585011` before creating a trace; Microsoft documents this error when WPR is not run elevated. The capture helper now has a CPU-only mode for a non-elevated per-thread CPU/wait sample. ETW findings count as valid only if an ETL is produced and includes the Pitfall process.
- Measure game-update cadence independently from successful Present cadence. This separates an engine update cap from a graphics presentation cap.

### Stage 3 — isolate high-refresh compatibility

- Keep the game's existing simulation behavior and compare only presentation settings.
- Do not use VSync-off as the default high-refresh route; the user's prior runs stalled even with the game foregrounded.
- If the game continues updating at 60 while presentation is higher, stop before raising simulation frequency. A simulation-rate change requires locating the clock/timestep code and checking physics, animation, input, timers, and cutscenes against the new rate.
- If stable VSync-on presentation remains at 60, log the actual adapter refresh, selected presentation interval, FPS limit, and completed Present count. That evidence will show whether the cap is the engine, driver, or helper.

### Stage 4 — only pursue game threading with source or trace evidence

- Existing D3D9 runtime logs show behavior flags 0x44: the game already requests D3DCREATE_MULTITHREADED together with hardware vertex processing.
- Do not add a duplicate thread-safety flag or treat it as a way to parallelize game simulation.
- Use a valid ETW/WPA capture to identify game worker threads, per-thread running/ready/wait time, sampled stacks, Present duration, and GPU activity.
- Only investigate moving a game subsystem across threads if the trace and source establish independent work, ownership, ordering, and synchronization.
- Parallelize Gizmo asset indexing or conversion only for their own responsiveness; this does not raise Pitfall gameplay FPS.

## Modern compatibility path

Windows includes Microsoft's D3D9On12 mapping layer, which can be requested through explicit `Direct3DCreate9On12` entry points. The x86 proxy contains an opt-in experiment selected by `gizmo86-runtime-experiments.ini`; it preserves the existing presentation hooks, verifies the created device through `IDirect3DDevice9On12`, and retries native D3D9 if mapped device creation fails. No Gizmo UI was added, and native D3D9 remains the default. The development machine's x86 and x64 system D3D9 DLLs both export those entry points; that local result does not guarantee availability on every supported Windows build. Microsoft does not promise a Pitfall performance gain and recommends shipping applications use the OS implementation rather than bundling a separately built older copy. The proxy compiled into isolated r1/r2 packages; the D3D9On12 backend remains unaccepted until the same-scene runtime comparison passes.

The isolated r2 package also contains a VSync pacing adjustment: when synchronized presentation is active and the configured cap is at or above the detected adapter refresh, the helper skips its extra QPC wait. This avoids duplicate pacing in the tested configuration without changing the game update loop. It needs a native 60-cap versus 165-cap VSync-on comparison before acceptance. The package, exact proxy hash, and run order are recorded in `C:\Users\Nick\Documents\ChatGPT\Personal Projects\Gizmo86-runtime-on12-candidate-20261114-r2\package\Gizmo86\ACCEPTANCE-PLAN.md` and `candidate-manifest.json`.

DXVK provides another D3D9-to-Vulkan implementation and exposes refresh-rate and presentation controls. Its maintainers do not officially support its Windows use and document driver, overlay, fullscreen, variable-refresh, latency, and DLL-loading caveats. A DXVK DLL would also replace the local `d3d9.dll` entry point that Gizmo uses for widescreen and gameplay hooks. Treat it as a second, isolated experiment only; do not bundle it or promote it as a universal performance fix.

Neither translation layer addresses the game's simulation cadence by itself. Pitfall already requests a multithread-safe D3D9 device; the unresolved question is its actual update and presentation cadence. Keep VSync on at the accepted 60 FPS baseline until a trace and a same-scene controlled comparison show a safe alternative.

## Candidate actions

| Order | Action | Outcome |
|---|---|---|
| 1 | Preserve the accepted no-trace HUD fast path | Prevents recurrence of a known proxy-side frame cost |
| 2 | Collect valid thread/Present/GPU evidence on the current machine | Separates game CPU, helper, driver, and wait costs |
| 3 | Measure update rate separately from Present rate | Determines whether 60 FPS is an engine limit |
| 4 | Capture and analyze per-thread/Present/GPU timing | Identifies whether the limit is game CPU work, presentation wait, or GPU work |
| 5 | Compare the compiled opt-in D3D9On12 x86 candidate against native D3D9 | Tests the OS mapping path while preserving Gizmo hooks |
| 6 | Consider DXVK only after D3D9On12, in an isolated x86 copy | Tests Vulkan translation with explicit support and hook-conflict limits |

## Sources

- Microsoft Learn, [D3DCREATE flags](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dcreate)
- Microsoft Learn, [Multithreading Issues (Direct3D 9)](https://learn.microsoft.com/en-us/windows/win32/direct3d9/multithreading-issues)
- Microsoft Learn, [D3DPRESENT intervals](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent)
- Microsoft Learn, [D3DPRESENT_PARAMETERS](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent-parameters)
- Microsoft Learn, [CPU Analysis with Windows Performance Analyzer](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis)
- Microsoft Learn, [GPUView](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/using-gpuview)
- Microsoft, [D3D9On12 mapping layer](https://github.com/microsoft/D3D9On12) and [D3D9On12 API overview](https://devblogs.microsoft.com/directx/coming-to-directx-12-d3d9on12-and-d3d11on12-resource-interop-apis/)
- DXVK project, configuration: https://github.com/doitsujin/dxvk/blob/master/dxvk.conf; repository: https://github.com/doitsujin/dxvk.
- DXVK maintainers, [Windows support notes](https://github.com/doitsujin/dxvk/wiki/Windows).
- Project evidence: docs/RUNTIME-THREADING-RESEARCH.md, docs/RUNTIME-PERFORMANCE-RESEARCH.md, and the user's 2026-10-24 camera-angle comparisons.
## Threading audit update — 2026-11-14

Existing captures show the game creates its D3D9 device with behavior flags 0x44: `D3DCREATE_MULTITHREADED` (0x04) plus `D3DCREATE_HARDWARE_VERTEXPROCESSING` (0x40). The proxy preserves those flags. Therefore a Gizmo option to add D3DCREATE_MULTITHREADED would duplicate the game's existing request and is not a route to parallel gameplay work. Keep the native flags unchanged. The unresolved question is whether the game has independent worker threads and which thread or wait controls the slow frames; answer that with a valid ETW/WPA trace before changing timing, threading, or presentation behavior.

## Next capture

Use scripts/capture-pitfall-runtime-trace.ps1 -CpuOnly for a bounded 75-second per-thread CPU/wait sample in the same slow/smooth/slow camera sequence without elevation. For CPU/GPU ETW and sampled stacks, run the script without -CpuOnly from an elevated PowerShell window. Bring back the CSV (and ETL for WPR mode) plus its matching D3D9 proxy log. Do not change VSync, frame limit, resolution, overlays, or helper profile during this capture.
## Trace analysis readiness — 2026-11-14

The host has WPR, `tracerpt`, and `logman`, but WPA/GPUView/PresentMon were not found in PATH or the usual Windows Kits and Intel locations. No ETL is present in the project. The capture helper records per-thread CPU samples in both modes; `-CpuOnly` avoids the WPR elevation requirement, while full CPU/GPU ETW requires elevation and WPA for analysis. Treat CPU-only output as a thread-usage clue, not function-level attribution. The D3D9 flag audit also rules out a simple multithreading toggle: the game already requests `D3DCREATE_MULTITHREADED`, which provides API synchronization rather than parallel game logic.
