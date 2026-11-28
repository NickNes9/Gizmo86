# Live delayed character ghost

Updated 2026-11-19. The user clarified that the intended saved ghost is a portable recorded character performance: record a character running through one or more levels, save it, and replay it later—even in a separate Pitfall session or on another PC. The current saved JSON is only a position trace and does not meet that requirement.

## What the live ghost does

The Ghost page now has a live-ghost toggle and delay control from 0.5 to 8.0 seconds, defaulting to 5.0 seconds. When enabled, Gizmo sends a process-specific setting file with a short heartbeat. The native helper accepts only fresh settings, verifies the existing PC model-draw call site, and stops the effect when the control is disabled, stale, or invalid.

The draw hook recognizes the player's own model and animation palette, keeps up to 2,048 recent rendered poses in a bounded buffer, and submits the matching older pose as a second draw of the same model. Each saved pose includes the complete 64-byte-per-bone matrix palette plus the level, model, character, and frame identity. History is cleared when the level, character/model, or rig size changes. The second draw is render-only: it is not registered as an actor and receives no controls, collision, AI, or gameplay ownership.

The Ghost page reports whether it is waiting for gameplay, filling the delay buffer, following live, or whether the hook/settings were refused. Two opacity attempts, material alpha and a fixed-function texture stage, had no visible effect in the user's gameplay reports. On 2026-11-19 the user reported that the live clone stayed fully opaque at every slider setting. The cause is unresolved and transparency work is parked at the user's request.

The previous route plot was a top-down position graph and was removed from the Ghost page on 2026-11-19 at the user's request. The old JSON position-trace controls remain clearly labeled as position-only research data; they are not character animation replay.

## How this differs from saved-route ghost playback

The saved route contains position samples at roughly 100 ms intervals and optional raw Euler candidates, not animation data. The live mode captures a rendered skin-matrix palette in a bounded in-memory ring and replays it only during the current process and matching level/model. It cannot be saved and loaded on another PC, or replay an ordered multi-level run.

## Portable character-performance capture design

The saved performance should be a separate, versioned binary container—not the current XYZ JSON. At minimum, each rendered frame needs a monotonic timestamp, level CRC/visit, stable character/model/rig identity, world-space root transform, bone count, and the complete skin-matrix palette. Header metadata needs the supported game build/content fingerprint and capture format version. The writer should be bounded, buffered, and independent of the D3D draw callback so disk I/O cannot stall rendering. Files need strict size/count validation and must never be applied to a mismatching rig.

Playback should select frames by recorded time, draw a render-only copy from the recorded transform and palette, and keep it independent of Harry's current position. For multi-level runs, the recording must retain every observed level arrival and timestamp; playback must only transition through a verified level-load request, then resume when that level is ready. Cross-PC portability means matching supported game content and model/rig IDs, not assuming arbitrary game editions are interchangeable. Animation state names may be included for inspection, but the captured pose palette is what reproduces the visible animation.

The first implementation slice should persist native pose frames and prove a same-session save/load round trip in one level. Then add level-change playback, portability checks, other-character coverage, and only then treat multi-level ghost runs as complete. Position-only trace export can remain available as research data but must not be presented as the ghost recording.

## Limits and risks still to resolve

- The user's latest gameplay report confirms no visible transparency change. The build tested was not specified.
- The hook installation depends on the existing supported-PC executable fingerprint and exact caller/call-site signature. A mismatch must leave the original draw path untouched.
- The model draw path and 64-byte palette stride are supported by existing Gizmo research and the StClair retarget hook. A second draw in ordinary gameplay still needs live visual and frame-rate acceptance.
- Delay is capped at 8 seconds so the 2,048-frame ring can cover the requested delay at common high refresh rates. If the game submits multiple player draws per simulation frame or runs above the ring's capacity for that delay, the selected lag may be shorter.
- The next candidate replaces the texture-stage modulation with a constant Direct3D framebuffer blend factor, scoped to the delayed clone's primitive submissions. It restores the render states it changes. At 100% the helper omits the duplicate draw entirely. Partial opacity still needs a live check, especially if the game defers a draw outside the scoped clone submission.
- Only matching level/model/character/rig-size samples are replayed. A level transition or character change intentionally clears the history and requires a new warm-up period.

## Next acceptance run

1. Launch the candidate that includes these source changes, enter gameplay, and enable Show a delayed copy of the character in Pitfall at the default 5 seconds.
2. Move for at least six seconds. Confirm the second Harry follows the same path and animations about five seconds behind.
3. Change the delay while moving and confirm the gap changes without a restart.
4. Disable the checkbox. Confirm the duplicate disappears promptly and Harry continues normally.
5. Change level or character. Confirm the old-level pose is not drawn in the new area and the buffer warms up again.
6. Note FPS before and after enabling, whether the copy is correctly positioned, and any flicker, doubled geometry, shadows, or material issues.
7. Confirm Gizmo status changes from buffering to live and that closing Gizmo causes the helper to turn the ghost off shortly afterward.

## Sources

- Player draw hook and 64-byte palette handling: native/d3d9proxy/animation_retarget.h.
- Game-thread control polling and process focus guard: native/d3d9proxy/engine_bridge.h.
- Ghost controls and status display: src/Gizmo86.Next/RunWorkspace.cs; process heartbeat: src/Gizmo86.Next/Program.cs.
- Historical draw routine analysis and executable-identity caveat: docs/SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md, section Render-only recorded-run ghost candidate.
