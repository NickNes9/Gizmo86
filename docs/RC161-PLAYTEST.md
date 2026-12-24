# Gizmo86 RC161 Windows verification

This local candidate includes RC160, inline profile editing, and the asset preview changes. These are verification steps, not passed results.

- Profiles: in isolated app data, confirm the copied game directory, create a new profile, cancel and rename inline, and confirm a new empty profile cannot launch using the default save. Do not test against the installed game.
- Files: Quick Browse should offer only present sound, sample, stream and animation archives without auto-selecting entries. Select one of each available audio kind; verify the player row, waveform, play/pause and seek. Confirm a matching animation rig previews correctly, and a mismatched clip remains metadata-only.
- Regressions: run the WinForms fixture suite and independently check the local release manifest. Smoke-test the packaged app. Keep RC160 intact.
- Still open: live Alt-Tab and click-away stability, clean exit without R6025, and in-game Focus/Local Map. Use only a disposable copy; do not change original files, saves or native settings.
