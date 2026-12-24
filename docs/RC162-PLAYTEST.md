# Gizmo86 RC162 Windows verification

This local candidate includes RC161, the corrected standalone rig match, and non-PC disc reader validation. These are verification steps, not passed results.

- Profiles: in isolated app data, confirm the copied game directory, create a new profile, cancel and rename inline, and confirm a new empty profile cannot launch using the default save. Do not test against the installed game.
- Files: Quick Browse should offer only present sound, sample, stream and animation archives without auto-selecting entries. Select one of each available audio kind; verify the player row, waveform, play/pause and seek. Confirm a matching animation rig previews correctly, and a mismatched clip remains metadata-only.
- Regressions: run the WinForms fixture suite and independently check the local release manifest. Smoke-test the packaged app. Keep RC160 intact.
- Still open: live Alt-Tab and click-away stability, clean exit without R6025, and in-game Focus/Local Map. Use only a disposable copy; do not change original files, saves or native settings.

- Animation: open 02-a_final-harry, click Preview clip, verify animated Harry at two scrub positions and visible transport. Check that an incompatible clip remains metadata only.
- Non-PC source: test synthetic ISO/Xbox nested ARC browse and malformed media error without a game launch.

