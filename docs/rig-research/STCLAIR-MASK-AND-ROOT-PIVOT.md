# StClair runtime mask and paired pelvis correction - Sol investigation

Date: 2026-10-20. Source fix integrated; live-game acceptance pending. Published package and installed game helper are unchanged.

## Proven root cause: mask 1 does include translation

Read-only provenance: `artifacts/research/runtime-r00b-20261005/module.bin`, loaded image base 0x00400000. Exact disassembly is saved beside this report in `runtime-mask-evidence.txt`.

At 0x0061BEF4 the normal matrix path tests bit 0 (value 1); clear skips the entire local deformation and inherits its parent. At 0x0061BF1E bit 1 (value 2) controls the scale operation at 0x0061BF23..35. With mask=1, the path still unconditionally reads the pose translation at 0x0061BF97..A1, adds the rig pivot, and uses it at 0x0061C00B. The alternate branch at 0x0061BCD4 likewise uses translation without a bit-2 guard. Its extra bit-4 branch concerns a specialized scale/basis path; it is not permission to consume the ordinary scale vector.

Therefore the prior interpretation in U17 and the live trace summary was incorrect. `srcMask=00000001` means an active transform with rotation AND translation; those changing root translations are not stale based on that mask. The current helper drops them under `if (components & 2u)`, and reads scale under the wrong bit 4. This directly removes the translations that make Harry crouch and roll around his animated center. The trace had exactly the evidence needed; the previous interpretation masked it.

The candidate consumes translation when bit 0 is set and scale when bits 0+1 are set. It leaves mask-zero records neutral, preserves the motion slider, and retains current A*D alignment order. The trace bitsets are corrected too. It does not alter packet format or app settings.

## Paired rig center correction

Once Harry's actual root translation is preserved, the full target pelvis compensation becomes a second problem: it adds an entire pelvis-centered shift on top of the shift already authored in the animation. For a same-rig retarget this incorrectly changes an otherwise exact root trajectory.

Let D be Harry's current idle-relative root rotation, t his complete root displacement, A the current static facing alignment, c the existing sole/contact offset, ps Harry's pelvis relative to his root, and pt the target pelvis relative to its root. Define delta=pt-ps. Keep R=A*D and use T=A*t+c+A*delta-(A*D)*delta. This preserves Harry's center motion while correcting only the extra lever arm introduced by the target proportions. If ps=pt the correction is exactly zero, so identical rigs reproduce their authored path. It does not freeze the target pelvis in actor space independently of Harry.

The candidate obtains both pelvis and root indices from the existing profile mappings; the target center marker must be unique. It does not guess indices or use manual offsets. Without a valid mapped pair it adds no center correction.

## Earlier candidate limitation

The existing `stclair-root-transform-order-20261020` package/helper predates center-pivot work. Its real fixture at `build/retarget-test-root-frame-v420261020/stclair-ground-contact-v4.profile` has target pelvis flags=2, not CENTER_PIVOT (256). Its 85 assertions therefore do not verify composition of its D*A order with pelvis correction. That candidate is not the recommended next test.

## Offline verification

- Full before-source fails the new regression: `FAIL mask1 consumes translation`.
- Mask-only correction with old full-target center compensation fails independently: `FAIL target center y held using difference only`.
- Combined candidate passes 603 native assertions. These include mask=1 with nonzero root travel and unused NaN scale; mask=3 scale; mask=0 stale/nonfinite bytes; exact same-rig trajectory preservation; full 360-degree roll sampled every 5 degrees using actual Harry/StClair pelvis heights; and full 3D measured pelvis coordinates with StClair's noncommuting -90-degree facing.
- Helper builds as i386, 403968 bytes, Direct3DCreate9 and Direct3DCreate9Ex undecorated exports present. SHA256 B5E165FAF79EB63C44FAEE03617D00C456E24283626167ED36D6F737A16034AE.

These assertions establish the corrected mask semantics and algebra. They do not prove animation blending, terrain, ledge contact, or visual game acceptance. No apps were launched and no live helper was installed.

## Files

`animation_retarget.h` is the candidate; `animation_retarget.before.h` preserves the source used. `native/` is a full isolated build source copy with the candidate header. `helper/gizmo86-d3d9-shim.dll` is the built helper. `harness.c` and `harness.exe` contain the 603 checks; `harness-before` and `harness-mask-only` prove each original issue. `runtime-mask-evidence.txt` preserves instruction evidence.

## Multiple Gizmo instances

Program.cs contains no process mutex/single-instance gate. Every Start-Process invocation opens an app. The control server uses one global fixed named-pipe name with maxNumberOfServerInstances=1; starting a copied candidate while another Gizmo is running can leave control commands reaching the old instance or failing. The workflow must inspect the existing exact executable path/PID, close the intended instance explicitly, confirm it exited, then start exactly one approved path once. Prefer reusing the existing instance; never start an app just because a control command timed out. Adding an app-wide mutex can be considered separately; no launcher code was changed here.