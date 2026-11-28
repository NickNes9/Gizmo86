# High-refresh investigation — 2026-11-28

## Status

The current high-refresh and pacing work is complete for this phase. Pitfall ran at normal gameplay speed with responsive controls after the update/pacing changes, and the user confirmed the menu-speed correction works. The current setup can exceed 60 FPS, but it does not sustain the configured 165 FPS in gameplay. Further engine/render-path attribution is follow-up research, not a reason to keep changing the timing model without evidence.

## What the current capture shows

Source: the user's Gizmo session-events log from RC125, captured at 1600×900 with a 165 FPS cap, VSync on, and a reported 165 Hz display. In steady gameplay, repeated samples show about 103–108 Presents per second, or roughly 9.26 ms per frame.

Across those samples:

- The measured Present thread used about 8.1–8.85 ms of CPU time per 9.26–9.58 ms frame.
- Gizmo's measured frame-update work was about 0.54–0.57 ms; the world-dispatch hook was about 0.72–0.79 ms.
- Time inside the D3D9 `Present` call was about 0.49–0.63 ms. This is CPU time spent in that call, not GPU execution time.
- The extra frame-limiter wait was about 0.18–0.19 ms in those windows. Native `Sleep` calls were observed, but elapsed time was usually near zero in these samples.

These measurements do not establish that the whole computer, CPU, or GPU is saturated. They do show that one measured thread is busy for most of each frame. Therefore, low overall CPU utilization (the user observed roughly 6–7%) does not rule out a serialized game/driver thread limiting frame rate. The capture does not identify which unmeasured engine or driver work consumes that thread, and it does not include GPU utilization or GPU frame-time measurements.

## Interpretation and limits

- The 165 Hz display and VSync setting permit up to the display cadence; they do not guarantee that the game can produce 165 complete frames each second.
- The 103–108 FPS result varies by scene and should not be generalized to every level or camera view.
- Low `Present` call time is not a GPU benchmark. GPU queue time, draw/geometry cost, and driver scheduling were not captured.
- The frame-rate phase is considered complete at the current quality level. No claim is made that the game cannot be optimized further or that the PC needs an upgrade.
- The engine-rate control is a simulation-rate experiment distinct from the render cap. Preserve the accepted behavior: menus stay at normal speed, gameplay speed remains normal, and controls remain responsive.

## Best next investigation if resumed

Use a repeatable save, level, camera, resolution, and VSync/cap profile. Capture per-thread CPU samples/stacks, per-core utilization, GPU engine utilization and GPU frame time, PresentMon frame pacing, and temperatures/clocks. Compare one controlled graphics setting at a time. Then separate game simulation, render submission/driver, GPU execution, and thermal or power limits before proposing another patch.

Until that capture exists, keep the current build settings and avoid changing simulation delta, world-update frequency, or the main-loop deadline again: earlier attempts changed gameplay speed or control responsiveness.
