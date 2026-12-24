# Animated ghost runtime transport and managed selector

This source milestone adds the managed half of a future runtime capture/replay path. It does
not enable a Ghost page control, install a new game hook, capture a game, or render a saved
character inside Pitfall. RC157 is unchanged.

## Managed behavior implemented

- `AnimatedGhostRuntimePlayback` arms against ordinary level arrivals supplied by the
  runtime owner, consumes each arrival sequence once, follows repeated level visits in
  recording order, and exposes pause/resume/seek/signed-offset controls. It returns a pose
  only when level, visit sequence, exact build fingerprint and full character/model/rig/bone
  tuple match. It exposes the exact required rig before a renderer asks for a pose. It never
  requests a level change or writes gameplay state.
- `AnimatedGhostProfileStore` places immutable `.gzg` files below the selected profile's
  GUID-scoped folder, validates the complete recording before writing, uses a flushed
  same-directory temporary then no-overwrite rename, and limits each profile to 256 runs.
  `OpenPlayback` makes a recording in a receiving profile available to the selector. Existing
  recordings and profile saves are not replaced.
- `AnimatedGhostCaptureWireProtocol` is a bounded, versioned, length-prefixed named-field
  stream. Each packet is limited to 16 KiB. The header is `GZGC`, version 1, message type,
  zero reserved byte and the canonical 16-byte GUID text order. Integers and IEEE-754 matrix
  fields are little-endian. Start carries one QPC frequency, origin and 32-byte native build
  digest. Frames carry contiguous sequence, level key, visit ordinal, visit-start/run QPC,
  stable character/model/rig keys, bone count, separate root matrix and full palette. Finish
  carries the stop QPC, produced-frame count and same digest; Abort carries a bounded failure
  code. The receiver converts the one QPC epoch to GZGP's 100 ns ticks using wide integer
  arithmetic, then passes named samples through the existing strict assembler.
- `AnimatedGhostLocalCapturePipe` accepts one generated session-specific Windows named pipe
  using `PipeOptions.CurrentUserOnly`. Its async receiver observes cancellation during
  connection and transfer. `CaptureToProfileAsync` stores only after a matching clean finish,
  complete sequence drain, closed writer and EOF. Disconnect, malformed packets, queue abort,
  digest mismatch, sequence loss or extra bytes yields no recording file.

## Native bounded queue sender

`native/d3d9proxy/portable_ghost_wire.h` serializes the existing fixed native queue through an
all-or-fail sink callback intended for a non-render consumer. It emits managed GZGC v1 packets,
uses canonical GUID text byte order, limits packets to 16 KiB, and supports incremental draining
so a consumer can service the 32-frame queue during a recording. Finish requires caller-confirmed
producer quiescence plus matching drained sequence count and full build digest. Queue failures emit
Start + Abort; sink failure never emits Finish, so the managed receiver discards the incomplete
session. The serializer itself does no file access, pipe creation, allocation, waits, or D3D work.

`native/d3d9proxy/portable_ghost_pipe_worker.h` now provides the Windows transport adapter around
that sender for the standalone native fixture and a future trusted capture owner. It derives exactly
one endpoint from a nonzero canonical session GUID, accepts the expected managed server PID
explicitly, and checks that the connected named-pipe server has that PID. The managed server remains
the `PipeOptions.CurrentUserOnly` endpoint. The adapter has no global/default endpoint and does not
accept an arbitrary pipe path. Connect, writes, and draining run on its worker thread; the final-draw
producer thread is rejected from every waiting operation. Pipe writes are nonblocking retries on
that worker with cancellation and a strict deadline. Cancellation, broken pipes, timeouts, and queue
errors stop capture, wait for an owner-provided producer-quiesced signal, and cannot produce a clean
Finish. Clean Finish requires that same quiescence and an owner-supplied normalized session-relative
100 ns stop tick. The adapter does not convert QPC or invent timing.

This adapter is **not registered in the D3D helper**: no verified final world-root/visit clock
provider or live capture owner exists, and `BridgeGhostNativeCapture` remains null. It is not a
working in-game Record feature. Its actual OS-pipe handshake could not run in this execution
environment because current-user named-pipe connections are denied; no permission changes or
alternate connection path were attempted. The native-to-managed wire fixture still validates the
same GZGC packets without claiming an OS-pipe test.

Queue timestamps are normalized session-relative 100 ns ticks, so the sender describes them as
a 10 MHz counter with origin zero. It does **not** claim to forward raw `QueryPerformanceCounter`
values. A live provider still needs to prove how its QPC epoch maps to this normalized clock and
supplies matching natural-arrival timestamps.

## Source seams reviewed

The current native helper already has useful inputs, but does not yet publish them to this
transport:

- The fingerprinted `BridgeTimingCommitStore` at `0x509326` reads a guarded destination
  world object and key, records QPC immediately around the final controller world-pointer
  store, then calls `BridgeTimingSetWorld` and logs a `TIMING_WORLD_COMMIT`. This is the best
  current source candidate for a natural arrival's level key and commit timestamp; a visit
  ordinal would increment once per accepted new world commit, including a repeated key in a
  new instance. It is not yet registered as a ghost provider.
- The final-substitution draw observer receives the engine frame token, final model key,
  effective palette rig/bone count and final palette pointer. Existing code uses the global
  `0x91779C` frame token to deduplicate per-frame animation/contact work. A QPC sample can be
  taken at the final draw seam, but no live capture has established the desired cadence or
  impact.
- The player position vector at actor `+0x320` has strong layout evidence from the preserved
  `EIPlayer` size and field assertions. Its XYZ-as-world-position interpretation is still
  waiting for a disposable live comparison. The matrix-builder argument passed to
  `0x61B860` is range-checked and read by an optional retarget handoff trace, but there is no
  usable run trace here proving its coordinate convention or how the final draw palette
  composes with it. Do not substitute an identity matrix, root bone, telemetry Euler guess,
  or raw render context to make a recording appear valid.
- `BridgeGhostNativeCapture` is intentionally null. No live native producer is bound to a shared
  context or from the D3D hook to the local pipe. The bounded sender and pipe worker now compose in
  an isolated native source fixture only; the live queue producer must remain nonblocking and
  bounded, and a full queue must abort rather than lose a pose.

## Verification and limits

The Core test project builds. The focused launch-helper/profile/ghost source run on 2026-12-03:
**70 passed, 0 failed, 1 skipped**. The skip is the real same-user named-pipe test; this execution
environment denied pipe access, and no permission changes or alternate connection path were
attempted. The updated i686 capture/sender/pipe-preflight fixture reports **12 checks passed**. Its
emitted three-visit GZGC binary was accepted by the managed protocol reader, including the non-Harry rig and exact
build digest. The earlier native queue JSON fixture was also supplied to the managed assembler.
Synthetic cases cover A/B/A visits, duplicate arrival tokens, exact build/rig rejection, raw
root/palette preservation, playback controls, QPC conversion, profile separation, bounded packet
size, incremental drain, overflow Abort, and refusal to Finish after sequence loss.

With the native wire fixture supplied, the follow-up focused animated-ghost test class reports
**7 passed, 0 failed, 3 skipped**. The skips are the managed current-user pipe check and two
native-to-managed pipe-worker checks, all blocked by the execution host's same-user pipe policy.
No alternate path or permission adjustment was used.

Still required before runtime capture/playback can be enabled:

1. A normal supported-build live trace proving the world-root matrix and its relationship to
   the palette, plus a per-final-draw QPC stamp and the matching world-commit visit start.
2. Register the new pipe adapter behind an owner that proves the capture build, exact same-epoch
   world root and arrival/frame clock, then quiesces the draw producer before a clean finish. Test
   the registered owner and OS-pipe handshake on an allowed disposable install.
3. A non-player character/model/rig resource acquired independently from the current player,
   held safely for playback, and released only after render use ends. Prove the renderer's
   D3D-thread/resource lifetime and see the character at the recorded world placement.
4. Cross-session live proof: capture on one disposable profile/save, load the portable file
   into another profile, observe natural matching arrivals only, verify no forced transitions
   or gameplay writes, and demonstrate play/pause/scrub/offset and stop.

No RC157 package or game process was modified or started for this source-only step. See the
master release checklist for the separate visible-window, physical-controller and live-game
acceptance items.
