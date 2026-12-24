# Gizmo86 portable animated recording, GZGP version 1

GZGP stores recorded rendered poses. It is not the legacy position/root-transform JSON route,
does not contain inputs or executable code, and cannot write game state. At this checkpoint
Gizmo can inspect and edit these files offline. Recording poses from Pitfall and rendering a
saved animated ghost in Pitfall remain separate native integration and acceptance steps.

## Binary contract

The suggested file suffix is `.gzg`. Values are little-endian. Integer widths below are exact;
there is no native compiler padding, string table, pointer, compression, or trailing payload.
All time values are 100 ns ticks, not machine-specific QPC ticks.

| Block | Fields in order |
| --- | --- |
| File header (44 bytes) | ASCII `GZGP`, u16 version (1), u16 flags (bit 0 = edited practice copy; other bits reserved), 32 raw SHA-256 bytes (supported build/content identity), i32 visit count |
| Visit header (28 bytes) | u32 level CRC, i32 positive strictly increasing visit ordinal, i64 start from run beginning, i64 positive duration, i32 frame count |
| Frame header (88 bytes) | i64 elapsed from visit beginning, u32 stable character key, u32 final model resource key, u32 effective rig resource key, i32 bone count, 16 float32 root matrix fields |
| Frame palette | Bone count × 16 float32 matrix fields |

Matrices are written in captured order as M11, M12, M13, M14, M21 … M44, with no transpose.
Store the world-space root separately from the native draw palette. A future renderer must
not multiply the root in a second time without knowing the palette convention. The root
convention and palette reproduction need disposable gameplay comparison before live support.
The limits are 256 MiB, 8,192 visits, 250,000 frames, 128 bones, and a 24-hour run timeline.
The parser rejects overlapping visits, repeated/non-increasing visit ordinals, non-increasing
per-visit frame times, zero resource keys, count/rig inconsistencies, nonfinite matrices,
unsupported versions/flags, legacy JSON, truncation, and trailing bytes.

The digest represents an independently verified local build/content contract; it cannot be
used as a file's authenticity claim, guessed from a filename, or copied from the imported
file as a runtime check. The v1 reader compares a supplied digest and exact resolved
character/model/rig/bone tuple when returning a pose to a future runtime bridge. The
offline file inspector uses the file identity only to find poses within that file and makes
no local build or renderer compatibility claim.

## Practice and inspection

The Ghost page starts with its inline Animated recordings inspector; only the standard file
pickers open another window. JSON route actions remain unchanged. Select a visit and scrub to inspect the captured pose's
time, identities, bone count, and root. This is data inspection, not a rendered animation.
Replacing a visit requires the same build, level, and recorded character/rig sequence; it
does not mutate the base recording or retake. Other visits are preserved, and later starts
shift by the changed duration. Appending a visit from a matching-build take adds the visit
after the original run with a fresh ordinal. Edited copies are always marked, and exports
create a complete new file or leave the destination untouched.

## Native handoff

The existing delayed draw path is not a GZGP exporter. In
`native/d3d9proxy/animation_retarget.h`, the pre-substitution model key and component
rig identify source state on retargeted draws. A capture producer must resolve the final
model actually submitted and the effective palette rig/count after successful routing.
Never use the actor/model pointer, vtable, bone count alone, or a guessed Harry key as
portable identity. Read the level/visit from ordinary observed gameplay. Capture to owned,
bounded storage off the disk path; serialize separate verified fields only after transport
has delivered them. For rendering, the first supported gate should skip an unresolved
or different local tuple. Cross-character display with a different current player needs
validated model and rig retention plus a render-context and pose-space proof; decoding a
portable palette does not establish either.

Sources: `AnimatedGhostCodec.cs`, `AnimatedGhostPlayback.cs`,
`AnimatedGhostPracticeEditor.cs`, `AnimatedGhostRecordingTests.cs`,
`AnimatedGhostFileWorkflowTests.cs`, and
[PC ghost replay research](PC-GHOST-REPLAY-RESEARCH.md).

## Native staging to managed performance

`AnimatedGhostCaptureAssembler` implements the consumer side of the named fields from
`BridgeGhostPoseSample` and `BridgeGhostPoseCompletion`. The adapter accepts only a
contiguous, single-session drain. It verifies the independently provided build digest,
level/visit start clock, final model and effective rig, shape and finite matrix values, and
the eventual file budget before retaining a frame. It does not add an unbounded queue.
Visit start ticks come from the native producer; a completed earlier visit's pose coverage
ends at its final accepted sample (capped at the next visit start), so loading gaps remain
gaps. Final duration uses the clean stop recorded by the owner.

After the producer quiesces, the owner must drain all accepted records and supply the exact
native completion digest, accepted frame count and stop tick. Overflow, malformed records,
discontinuous clocks, exceeded limits, or an incomplete drain discard the whole capture.
The standalone i686 fixture exercises the actual native staging records and terminal
metadata, then passes those fields to the managed assembly/file round-trip test. Its JSON
is a test fixture, not a production transport or a new supported input file.

To enable live recording, first prove the world-space placement matrix and verified
visit clock are captured for the exact final draw on a disposable game installation;
demonstrate stable identities and coordinates across at least two rigs and a repeated
level. Connect a bounded, quiesced producer/consumer handoff, including disconnect and
overflow tests, without I/O on the draw thread. Verify a clean stop and independent
cross-session readback, no writes to game saves/settings, and no measurable draw-time
regression. Live replay additionally needs independently verified local model/rig
acquisition, exact matching, and visible render-only playback across levels.

## Reproducing the fixture check

Run from the Gizmo86 workspace using the isolated native test output, not the installed game:

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT='1'
$env:GIZMO86_NATIVE_GHOST_FIXTURE=(Resolve-Path 'artifacts/verification/ghost-native-preflight-d2c589f2bdbf4d7d899d04eee0f92fe2/native-ghost-queue.json').Path
dotnet build src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --nologo --no-restore -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'Core test build failed' }
& .\src\Gizmo86.Core.Tests\bin\Debug\net10.0\Gizmo86.Core.Tests.exe --filter-class 'Gizmo86.Core.Tests.AnimatedGhostCaptureAssemblerTests' --filter-class 'Gizmo86.Core.Tests.AnimatedGhostRecordingTests' --filter-class 'Gizmo86.Core.Tests.PlayerRouteTracePracticeEditorTests'
```

Result: 25 passed, 0 failed, 0 skipped. The standalone i686 C fixture is generated
by `portable_ghost_capture_test.exe --emit-fixture`; its JSON is test evidence, not
a shipping IPC protocol. See [native preflight](PC-GHOST-NATIVE-CAPTURE-PREFLIGHT.md)
for the native build steps. The exact named samples were also written using the built
Core assembler and codec to
`artifacts/verification/ghost-native-preflight-d2c589f2bdbf4d7d899d04eee0f92fe2/animated-ghost-acceptance.gzg`.
A separate process loaded that 840-byte file through the built desktop import workflow:
visits 8/9/8, starts 100/1000/2000, coverage 301/201/500, stop 2500, retargeted
effective rig 27, and final bone matrix M44 = 4.5. Its SHA-256 is
`CAE3371B2AD60AF48275A8F0AD30E2B49E6390B02B6AECE2218CD046D486BBA3`.
This tiny-timeline synthetic fixture is not a visual, live-capture, or gameplay test.
