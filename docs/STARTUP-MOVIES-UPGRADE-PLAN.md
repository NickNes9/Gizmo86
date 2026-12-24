# Skip startup movies — proposed Upgrade test installation

**Status: review only. No installation or launch has been performed.**
Keep RC196, Fresh, and all existing saves unchanged. The new build is a Debug
verification build, not a release candidate.

## Exact inputs

Paths below are relative to `Gizmo86-rc.85-source`.

| Artifact | SHA-256 |
|---|---|
| `artifacts/verification/startup-movie-gate-test/managed/Gizmo86.Desktop.exe` | `C9C2BBCD2601BD7A84AD8C0F8E937EE07055524344A913A4F40AD18D51061579` |
| Matching `managed/Gizmo86.Desktop.dll` | `730E1724F939BC501704AA8CA5BB0D863E92AC82D987F837E8EF1D3A2012D09B` |
| Matching `managed/Gizmo86.Core.dll` | `63CAA0A98F7226932D87198C82740BE8D663A71CC29F0CA0C3FFB2B73F473DAE` |
| `artifacts/verification/startup-movie-gate-test/native/d3d9.dll` | `ACA0CF58492AC84B1A173ED2912D58797AD766AC3557AB816E24DCD9FA15F49D` |

The managed output lacks the helper. After approval, stage the **entire**
managed output in a new directory and copy the native DLL alongside the app as
`gizmo86-d3d9-shim.dll`. The app needs the .NET 10 Windows Desktop runtime.
Do not replace the RC196 executable or copy only the EXE.

## Target and prerequisites

The only proposed game target is `artifacts/verification/rc196-live-acceptance/Upgrade/Game`.
The associated isolated user data is `artifacts/verification/rc196-live-acceptance/Upgrade/User`.
The current on-disk `d3d9.dll` is the RC195 helper, SHA-256
`4CB38E5B7BDA35D4BB2EED65A7A9E79B400A57037FA6531044DD8822B42B8B98`.
The current `gizmo86-d3d9.ini` has SHA-256
`DDAC25B70019CD9AC294F92BD9B4B2E48AFF8CE529C995EDD3540FA6EFDEE85F`.

Pitfall must exit normally before replacing the DLL. Close the associated
Gizmo instance after it completes save/settings recovery. Confirm no game
process is using this target. The reported successful exit is useful evidence;
recheck before any future write. Never force-close the game. Do not use the
Fresh fixture, installed game, shared native settings, or RC196 package.

## Warning and ownership

the tester reports 1280×720, Crash Site, a successful empty-slot save and normal exit.
The persistent warning is separate. The app compares the expected bundled
helper hash with the file at the loaded module's path on disk. It does not
hash the mapped memory. The RC196 bundled helper is
`8662D6C2608C3D64009E453FB4AF1122007438D8153BB4AD1A6568C21F65C9A8`,
different from the RC195 file on disk.
The Upgrade ownership record is under `User/Gizmo86/backup/display-ownership`,
but the successful matching journal found here is under `recovery/settings-apply`
and names a `recovery/display-ownership` record. The launch-time upgrade checks
the backup root and can return no upgrade. This explains a plausible failure
of automatic migration; it does not prove which DLL was mapped during play.
An independent synthetic test confirmed ownership alone returns no upgrade,
while a matching completed journal permits the upgrade and preserves the INI.
See `artifacts/verification/upgrade-warning-synthetic/Program.cs`.
Do not suppress the warning or invent ownership records.

## Proposed steps after approval

1. Confirm normal game exit and completed Gizmo recovery. Recheck the target,
   supported executable fingerprint, ownership record and hashes. Stop if
   any differ unexpectedly or a process is still using the target.
2. Make a new timestamped backup outside the target. Include the existing
   `d3d9.dll`, INI, associated ownership and recovery journals, isolated
   profile data, and the complete `Game/Save` directory. Record SHA-256 and
   absent files. Preserve the freshly saved progress and verify the backup.
3. Stage the complete matching Debug app and renamed helper in a new folder.
   Point any later test launcher at this folder with the isolated user-data
   root. Leave the original launcher and RC196 package unchanged.
4. Use the existing guarded `OwnedDisplayPreparation.Prepare` transaction
   against Upgrade, with the matching helper and current display values.
   Set only `skip_intro=1` in the proposed config. Review the generated
   config before committing. Stop if other settings would change, ownership
   cannot be verified, or the transaction cannot preserve the before-image.
   Commit and verify the helper, config and ownership together, retaining
   the recovery journal. This file-only preparation must not invoke the
   native settings writer or launch the game. The ordinary UI display override
   can write shared native settings, so it is outside this plan.
5. Only after separate approval for live testing, launch the matching app
   and test startup. Confirm copyright and title remain, the five startup
   movies are skipped, and no helper mismatch appears. Check a later movie
   remains playable. Real-time cutscene auto-skip remains disabled.

## Rollback

After confirming game exit and recovery, compare current hashes with the
recorded post-install hashes. Restore the backed-up helper, INI and ownership
as one set only if they still match the installed state. Preserve any newer
files or changed saves separately and stop for review if hashes differ.
Restore a save only with explicit approval; the backup is a safety copy.
Verify restored hashes and retain both the backup and transaction journal.
The staged Debug folder can remain unused. RC196 and Fresh stay untouched.
