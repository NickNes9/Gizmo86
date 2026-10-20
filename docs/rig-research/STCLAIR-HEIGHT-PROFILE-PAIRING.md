# StClair height: matched app/profile package

2026-10-20. Build pairing repaired; gameplay height acceptance pending.

## User observation

The user accepted the new helper's crouched roll. Standing legs intersect the ground, and ledge grab appears too low. Preserve the accepted roll algorithm while investigating height.

## Evidence

The latest disposable-game log at Game/gizmo86-d3d9.log (last write 2026-10-20 13:32:54) recorded profile version 2 with 76 source bones, 64 target bones, and 35 mappings. The installed Game/d3d9.dll hash is B5E165FAF79EB63C44FAEE03617D00C456E24283626167ED36D6F737A16034AE, the accepted mask/pivot helper.

The isolated test app still contained Core hash 90B43033CB4458E0703EFC0CF6B86FF1EFBF069EA8D4A6A66FF310581D643AF7. A read-only console probe invokes that app's private BuildRuntimeRetargetPacket method without initializing its UI. It produced version 2: Harry root flags 0x0001 (fixed root), target pelvis flags 0x0002 (no center marker). Root travel/height references were absent. This establishes a package mismatch; it does not establish that all remaining pose/contact issues are caused by that mismatch.

## Repair

Published the current Desktop/Core source into the same existing test app's Data folder at build/stclair-root-channel-trace-20261020/Gizmo86. No additional app copy or app process was created. Previous app assemblies are preserved under build/stclair-height-20261020/previous-app.

The exact packet probe against the rebuilt app produces version 4, source root flags 0x0081 (fixed-root metadata plus enabled root motion), and target pelvis flags 0x0102 (center pivot plus target-local channel). Root translation scale is 1.0. It carries the idle root reference and measured sole-contact offset.

Rebuilt Core hash: 2C6FD2DEBAF7599AA5B405D09B292F7249A6B6E42407818A4A537141CA627DDA.
Rebuilt Desktop hash: 84E9CC0E25B1007B9C02E0282CD6D4F912B4E58FA6684EF59F417AF4DE06444B.
The helper remains byte-identical: B5E165FAF79EB63C44FAEE03617D00C456E24283626167ED36D6F737A16034AE.
StClair remains selected at 100%, targeting the disposable install.

No manual standing/ledge lift, animation-state special case, rotation change, or slider change was added. Profile version 4 enables root channels absent from the tested version 2 profile; visual roll and contact acceptance must therefore be rechecked even though the helper algorithm is unchanged. Normal publish and game installation were not written during this repair.

## Next live observation

Use the rebuilt existing test app, load the usual gameplay save, and verify that the new log reports version=4 before judging standing, ledge grab, crouch, or roll. If height remains wrong, capture complete source/target root, pelvis, feet, hands, and external character transform in the same frames; distinguish authored root movement from terrain/ledge contact before adding height offsets.

## Launcher tracking correction

native/launcher/launcher.c proves that root Gizmo86.exe starts Data/Gizmo86.Desktop.exe and then exits normally. The root launcher's exit alone is not a crash or evidence the desktop child failed. CLI workflows must track/reuse the desktop child PID/path and GIZMO86_SETTINGS_DIR, and must not start another app when a pipe request times out.