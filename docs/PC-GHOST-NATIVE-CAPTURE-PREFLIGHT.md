# Native animated-ghost capture preflight (2026-12-03)

This is a source and data-fixture milestone, not a supported Record or Play button. The normal helper and current delayed live ghost do not change. The experimental build define `GIZMO_PORTABLE_GHOST_CAPTURE_PREFLIGHT` adds a private observer at the existing player draw, **after** model/palette substitution and **before** the original draw. Even this build has no bound context and cannot record in the game. The code does not install an additional hook, touch game files, play recordings, or change game state.

## Evidence and trust boundaries

- `native/d3d9proxy/animation_retarget.h` already proves player draw ownership by matching the incoming palette and active component bone count. Its early model-key variable is not the final identity when a cinematic or retarget route substitutes the model.
- The preflight verifies that the final ERModel still equals the actor's known render resource, has the expected resource layout, and carries the key reported by the verified actor. The actor/model keys are equal for this contract; this does not discover an independent character ID. It rejects mismatches instead of choosing a default character. It stores resource identifiers, not pointers.
- For a retargeted draw, use the effective render rig and bone count (not the animation component's source rig). The adapter rechecks the actual rig and count and the final palette memory extent. The normal game code still uses its original draw and delayed-ghost logic.
- A root matrix, frame token, elapsed 100 ns run ticks, visit-start tick and level-visit ordinal must come from a trusted, same-thread provider prepared outside the draw. Only a current, matching root/visit snapshot is accepted, using the same clock epoch for arrival, frames and stop. The trace position/Euler guesses, active pose root bone and raw render context are **not** verified world placement. No provider is registered and missing or stale proof is rejected. Do not infer root composition or multiply it into the palette until the supported renderer's coordinate convention is confirmed.
- A trusted non-render initialization step must supply both the result of the existing exact executable/call-site checks and the independently calculated SHA-256 of the supported build/content. The expected digest is from that compatibility contract, not supplied by an imported file. The digest is captured once per session, not derived on every draw. No manifest, digest lookup, or external command is implemented here.

## Producer handoff

`portable_ghost_capture.h` has a fixed 32-frame staging buffer, one draw-side producer and one non-render consumer, with lock-free counters on the i686 compiler. No allocations, disk calls, waits, or I/O run in the staging path. A full queue, out-of-order visit or non-monotonic clock, invalid pose, or exceeded GZGP size/time/count limits stops the producer observably and does not overwrite previously queued frames. A consumer must treat any failed session as incomplete, not serialize the surviving samples as an unbroken run. Multiple render calls for the same engine frame in a visit are reported as duplicates and do not consume a slot.

The local sample is **not** a file representation. `portable_ghost_wire.h` serializes named fields and exactly the used palette matrices through a bounded non-render sink, incrementally drains the 32-frame queue, and validates the final sequence count and build digest before Finish. Queue failure emits Abort; a sink failure cannot emit Finish. `portable_ghost_pipe_worker.h` now adapts this sender to the managed session pipe contract for tests/future owners, but no live capture owner is registered. The queue holds normalized session-relative 100 ns ticks; the sender describes them as a 10 MHz counter from origin zero, not raw QPC. A live provider must prove the mapping from its single QPC epoch and natural-arrival clock to this normalized timebase. After the draw producer quiesces, the owner must still supply the exclusive stop tick, accepted frame count and full digest exactly once. Non-render finalization converts visit-relative times without replaying through loading gaps. Use the canonical managed `AnimatedGhostCodec` for GZGP v1; legacy route JSON remains position-only.

## Verification

On 2026-12-03, i686 LLVM-MinGW compiled and ran `native/d3d9proxy/tests/portable_ghost_capture_test.c` against synthetic data: **11 checks passed** across capture gates, final-substitution rig checks, copied root/palette, malformed input, repeated visits, duplicate frames, overflow, clean stop, bounded packet framing, incremental drain, Abort, and sequence-loss rejection. `--emit-fixture` still emits the data-only JSON queue record; `--emit-wire <path>` emits an actual GZGC stream. That native-produced A/B/A stream was accepted by the managed receiver for a non-Harry rig. It remains synthetic and is not a live protocol session. Default and opt-in `proxy.c` syntax checks from the earlier preflight remain separately recorded. No saved game, installed executable or real renderer participated.

## Session pipe sender adapter follow-up (2026-12-03)

`portable_ghost_pipe_worker.h` now composes the bounded GZGC sender with the managed session pipe
contract for an isolated fixture/future capture owner. Endpoint selection requires a valid nonzero
32-hex session GUID and derives only that session's pipe name; the expected server PID is separately
required and checked after connection. The worker owns connect and all IPC writes, uses bounded
connect/write/quiescence waits, and rejects waits from the declared final-draw producer thread.
Cancel, disconnect, timeout and queue failure cannot send Finish; the producer must quiesce before
the worker can close cleanly. A successful Finish uses only the owner's normalized 100 ns stop tick.
No QPC conversion, world-root inference, or producer registration was added. The D3D helper still
keeps `BridgeGhostNativeCapture` null and runtime capture remains disabled.

The expanded i686 fixture reports **12 checks passed**. A native-generated synthetic A/B/A GZGC
wire stream is accepted by `AnimatedGhostCaptureWireProtocol` and the strict managed run assembler.
The actual managed named-pipe endpoint probe and two native-to-managed pipe-worker tests were
skipped because this host policy denies same-user pipe access. No access permissions or alternate
transport were changed. This is wire-format acceptance, not OS-pipe acceptance.

## Bounded final-draw transform trace (2026-12-08)

`native/d3d9proxy/build.ps1 -GhostCaptureTrace` now builds an explicitly named diagnostic DLL
without enabling portable capture or changing any player draw. On the supported fingerprint it
uses the existing signature-checked player model-draw callsite; the compile-time trace observes
only an already-identified player source draw after the model/palette substitution decision. It
records at most 120 samples, no faster than one per 100 ms, with the engine frame and level key,
actor/model/rig identity, a same-process QPC stamp and frequency, the raw actor matrix-builder
argument for that same actor/frame when present, the raw `actor+0x320` vector with a validity
flag, and palette bone 0 as raw floats. The helper's existing `world-commit` events carry their
QPC stamps and frequency, so a future isolated run can compare draw samples with natural visits
in the same counter epoch.

These values are explicitly raw inputs. The trace does not certify that `actor+0x320` is world
position, that the matrix-builder argument is the final renderer world transform, or that palette
bone 0 is the rig's placement root. It does not create `.gzg` data, infer missing visits, change
gameplay, or install another D3D hook. `BridgeGhostNativeCapture` remains null and live Record/Play stays
disabled until a disposable supported-build trace and a separate render-resource lifetime test
prove the composition and playback contract.

The diagnostic native helper compiled successfully with LLVM-MinGW as i386 and preserved the
expected undecorated `Direct3DCreate9` and `Direct3DCreate9Ex` exports. The latest diagnostic
compile is 707,072 bytes at
`artifacts/verification/ghost-transform-trace-native-v3/d3d9-ghosttrace.dll`. A separate build
without the new define produced the default 701,952-byte helper at
`artifacts/verification/ghost-transform-trace-default-check/d3d9-default-check.dll`; both
passed machine and export validation. No game process was launched and the installed game,
release candidates, profile data and saves were untouched. These compile checks are not runtime
trace results.

`scripts/Analyze-GhostCaptureTrace.ps1` reads those future helper logs without changing them. It
matches draw samples only to a preceding world commit with the same level key and QPC frequency,
reports elapsed time, frame/QPC ordering and raw matrices, and never labels those matrices as
world coordinates. Optional CSV output is new-file-only. A synthetic log check passed with two
commits, three samples, two valid matches, one correctly unmatched sample, a detected nonmonotonic
QPC sample, correct 50 ms conversion, and overwrite refusal; output is under
`artifacts/verification/ghost-capture-log-analyzer/`.

The archived RC158 helper session was also passed through the analyzer: it has four
world-commit timing records and zero final-draw trace records. It therefore cannot establish
the player transform or prove animated playback; it is timing-only evidence.

Remaining: establish the exact independent world-placement and clock/visit snapshot contract in an isolated supported game session; bind the generic sender to the existing same-user pipe listener through a verified native owner; wire the renderer using safe local, lifetime-managed model/rig resources; then verify portable recordings and actual animated playback across levels and at least two characters. Until then, do not claim native recording or replay works.
