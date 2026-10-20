# StClair held items and remaining contact issues

## Status, 2026-10-20

The user accepted the mask/root-pivot fix and version-4 profile pairing: running, crouching, rolling and double jump are substantially correct. Remaining reports: tiny foot penetration, a positional snap when ledge animation completes, and canteen on the wrist. Preserve accepted root math; these are separate verification targets.

## Canteen attachment evidence

Read-only disassembly of `artifacts/research/runtime-r00b-20261005/module.bin`, loaded at 0x00400000, using Capstone:

- Canteen constructor 0x0042CD40 installs vtable 0x0086DCB0 and loads model E51C8F72.
- Update 0x0042CE00 passes owner+0x470 to item vtable+0x18. Setter 0x0042D3E0 copies the 64-byte frame to item+0x30.
- Player 0x004B5CEA..0x004B5D15 fills owner+0x470 with bone-frame getter 0x0061E410, using index owner+0xCCC. The constructor resolves that index by name R_HandHold. Harry bone 71 is parented to right hand 58, which maps to StClair right hand 50.
- Item draw vtable slot 0x0086DCC0 is 0x00507120, ret 8. It copies item+0x30 to render-owned matrix storage before model draw. Its 0x00507380 call copies owner+0x270 render state and retains no item pointer.
- Getter 0x0061E410 composes the native bind frame with the existing component palette; it does not build or alter the animation pose.

The separate StClair body palette does not update Harry gameplay sockets. The new canteen-only draw hook transports the grip frame using row-vector affine matrices:

`targetItem = sourceItem * inverse(sourceHandFrame) * targetHandFrame`

Both hand frames use the native getter with normalized model scale, with the target obtained from a temporary component containing the native StClair rig and current target palette. A temporary item copy changes only its render matrix. Gameplay items, source palette, root motion and collision are untouched. Invalid owner/resource/palette/mapping/affine input falls back to original draw. Hook installation validates the exact vtable slot; failure does not disable body retargeting. Other held items have not been generalized without socket evidence.

## Contact and ledge evidence still needed

RetargetTrace builds now capture at most 300 contact samples, no faster than 200 ms apart. Each sample logs actor external matrix, component scale, paired native pelvis/toe/foot/hand frames, frame token and sample number. Shipping builds omit this capture. This is measurement only; no new height constant or ledge correction has been introduced.

The static bind sole offset is about -0.0015658317 game units. It cannot establish whether an animated sole contacts terrain or whether the ledge endpoint rebases the root/external actor transform. Compare captured source and target frames and weighted mesh sole vertices before changing accepted placement mathematics.

## Verification

The diagnostic helper compiles for i386 with required Direct3D exports. A focused native regression checks grip transport to a rotated/scaled target frame, unchanged transport between identical hand frames, and singular-frame fallback. Live canteen placement and contact capture remain pending.

## Live result and second capture

The user confirmed: "Captured - canteen sits correctly". The installed diagnostic helper E09901FC76D144CE251393F10252841186A9D60C5601E4DEC91AC00D0904A222 logged hold=71 and hands=58/50. Canteen placement is visually accepted for this StClair test.

The first native capture completed its 300 paired samples before a clear ledge transition. Preserve it as `build/stclair-contact-probe-20261020/confirmed-canteen-first-capture.log`.

A separate read-only CLI recorder captured 2482 paired source/target palettes over 120 seconds from the disposable PID 86884, validating helper SHA256, exact process/helper paths, actor/resource/rig and palette/frame consistency before and after each read. `ledge-live.jsonl` records full palettes. The user repeated and confirmed the ledge snap during this capture. The recorder initially matched both system and proxy d3d9 modules; corrected selection uses the exact disposable helper path. No game memory was written. The recording is not a simulation-thread atomic snapshot: the shared global pose scratch buffer can belong to another model outside the hook and must NOT be interpreted as the player pose. The palette reads likewise require corroboration at the native hook before attributing individual-frame discontinuities.

`analysis/Program.cs` replays original models.arc harrymodel and stClair against captured native skin matrices, including all four byte weights and original palette indices. Sole candidates are the same primarily foot/toe-weighted vertices as the packet contact measurement. The output is `ledge-soles.csv`. Stable standing sections show target soles about 0.15-0.18 units below Harry's, despite only about 0.032 units of pelvis-height difference. The user-confirmed transition is around 33.5-36.7 seconds; target/source root vertical separation reaches about 0.65 units before returning near zero, and the sole difference changes substantially with posture. This establishes that a single constant whole-body lift cannot correct both reported behaviors. It does not by itself prove the correct contact constraint or justify replacing the accepted roll pivot.

Remaining work: identify/verify the active foot-versus-hand contact anchor and the animation-to-actor handoff at ledge completion; derive correction from the native posed rig/mesh. Do not ship a guessed constant lift or alter the accepted roll center to fit one stance. The canteen draw fix is independent and does not modify those paths.

## Pose-derived sole-contact candidate, 2026-10-20

GZRT v5 carries four model-space skinned points: Harry's left/right lowest vertices primarily weighted to each foot/toe chain, and the matching StClair vertices, with all four byte skin influences preserved. It also carries Harry's mean sole height relative to the animated root, so the native helper derives a source ground plane from the actor transform and the source rig's authored geometry.

On each native palette build, the helper skins those exact points through the current source and target palettes. A source foot is considered supporting when it stays within `max(0.025, 1.5% of source-rig height)` of the derived plane and moves no faster than `5% of source-rig height per second`. The last supported source-to-target point delta is eased over 60 ms; the strongest planted foot sets the overall blend. That translation is applied equally to every target bone matrix, preserving relative pose and the accepted roll/pelvis pivot. When the source foot lifts or moves quickly, its last supported delta fades to zero instead of following the airborne point. Root animation and collision are untouched.

Verification: managed GZRT v5 packet test passes 1/1; native harness passes 79 assertions, including byte-weighted skinning, grounded ramp-in, airborne fade-out, and fast-moving-foot release. The 32-bit diagnostic helper builds with retarget trace enabled; trace output is rate-limited to five samples per second and records ground/source/target sole heights. This is a candidate only. No live gameplay result has been claimed; ledge completion snap, standing foot penetration, and changed-floor behavior need the next in-game check.

## Live ledge trace and vertical-only contact candidate, 2026-10-20

After restoring the pre-rebase helper, the user reported that the broad snap after ordinary animations was gone, while the ledge-hang snap and a very small ground penetration remained. The live trace in `D:\Games\Pitfall - TLE - disposable\Game\gizmo86-d3d9.log` shows the contact solver supporting one foot across frames `0000200f` through `0000204a`. It applied a whole-palette correction whose logged X/Y components grew from `(0.49246,-0.13883)` to `(0.61172,-0.97118)` game units, while Z stayed between `-0.04197` and `+0.03211`. This is strong evidence that the heuristic can treat a slowly moving foot near the derived plane as planted during an action and shift the entire render model sideways; it is a plausible cause of the ledge snap, pending visual confirmation.

The disposable follow-up helper applies only the vertical component of the weighted sole delta. Horizontal source/target foot differences remain useful trace data but no longer translate all target bones. This preserves actor-space root travel, the accepted center pivot, roll and jump behavior, the motion slider, collision, and the existing static mesh-derived offset (`-0.0015658317`). The trace also shows standing source soles around `Z=15.95..16.00` while the first latched ground reference is `15.7959`; the current tolerance rejects those standing samples. The vertical-only candidate therefore does not claim that the tiny idle penetration is fixed; if it remains visible, the ground-reference mismatch needs a separate evidence-led correction.

The revised native harness passes 81 generic assertions, including horizontal-placement preservation during support and release. The diagnostic i386 helper builds with undecorated Direct3D exports, SHA-256 `C978C506AB20F545F8F27272F080E3B699BA7146E7204CFB9F31DD89A87D17F3`. It was applied through Gizmo CLI to the disposable install; the installed game helper hash matches. Gameplay retest of ledge completion and standing foot height is pending.

## User retest and handoff-discontinuity probe, 2026-10-20

The user tested the vertical-only helper and reports the ledge snap and slight standing penetration are unchanged. This rejects the sideways foot-correction hypothesis as the visible snap's cause. In the candidate log, only seven vertical corrections were emitted in the initial 300-sample window; later idle samples repeatedly failed the support gate because the latched plane was `Z=15.7953` while source soles were about `Z=15.99..16.02` (roughly 0.20 units away, beyond the 0.0896 tolerance). That ground reference cannot support a reliable idle correction, and the trace does not prove the cause of the remaining snap.

A new diagnostic build adds `-RetargetHandoffTrace`. It bypasses the experimental sole solver only in that trace build and watches the game actor matrix plus source/target root and center-pivot frames every native pose build. When their residual changes abruptly, it records the discontinuity and the following eight frames. This is intended to distinguish a game actor reposition from a target-palette retarget jump, including the ledge animation handoff. The i386 helper builds with undecorated Direct3D exports; SHA-256 `793C3F30391DBBEA943F49DECF9DC2B69450B01A44FD2541C49EF18B56337B28`.

The diagnostic helper is staged in the candidate Gizmo app's `Data` folder, with its previous app helper backed up at `build/stclair-handoff-trace-20261020/previous-candidate-app-helper.dll`. The disposable game's installed helper still has the vertical-only candidate hash `C978C506AB20F545F8F27272F080E3B699BA7146E7204CFB9F31DD89A87D17F3`; the new probe has not been applied. Gizmo CLI returned `Access to the path is denied` when connecting to the control pipe, so the next in-game capture requires a working control connection. Do not claim the new probe has gameplay results until its hash is installed and the user reproduces the ledge finish.
