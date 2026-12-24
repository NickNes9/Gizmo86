# Frame-rate work status — 2026-11-29

## User-reported result

The user accepted the engine-timing experiment as “sorta complete” and asked to
record what is known for later investigation. Their latest reports say gameplay
felt normal with the engine-speed correction and ran around 70–74 FPS in the
level, while menus could exceed 100 FPS. A later report said the gameplay was
okay, but did not reach the monitor's 165 Hz rate. These are observations from
the user's machine, not a controlled hardware benchmark.

## Current interpretation and limits

- Present rate, engine simulation rate, and game/menu animation timing are
  separate controls. Increasing the presentation rate alone does not establish
  that simulation updates also run faster.
- The adjustable engine-speed experiment previously made gameplay move faster
  when set above the game's default. The correction keeps ordinary motion
  closer to normal, but the earlier higher setting also made menus run too fast;
  that menu path was later reported fixed.
- A lower gameplay rate than menu rate does not by itself prove a hardware
  limit. Pitfall can do more work per frame in a level than in menus, and
  Windows' system-wide CPU percentage can hide one busy game thread. The last
  report did not include a matched per-thread/GPU/frame-time capture, so the
  source of the remaining 70–74 FPS ceiling is still unknown.
- Do not raise simulation rate by scaling the delta again without a matched
  gameplay trace. That risks changing movement, physics, combat timing, or
  animation speed.

## Status

The user has accepted the current behavior for now; no additional runtime check
is requested as part of the current source-only work. Keep the remaining
high-refresh ceiling documented as an investigation item, not as a confirmed
hardware bottleneck or a completed high-refresh feature. A future investigation
would need simultaneous Present/update cadence, frame-time percentiles,
per-thread CPU and wait data, selected GPU, and the exact engine-speed and VSync
settings from the same scene.

No build or test was performed for this note.
