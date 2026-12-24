# Gizmo86 1.0.2-rc.156 — Files and startup safety check

This local candidate includes the standalone `Splash.arc`, `brush.arc`, `damp.arc`, and `fade.arc` image support, focused parser regressions, and the profile native-settings transaction fixes. Use the root `Gizmo86.exe` from a copied package folder. Do not launch Pitfall or use the tester's existing saves/settings for this check. The HTML version lets you mark results and copy a JSON report.

## Checks

- **Clean-folder launcher:** copy the complete `Desktop` package folder, run its root launcher, confirm 1.0.2-rc.156 appears, and exit. Keep `Data` beside the launcher.
- **Clean startup settings safety:** default/legacy profile startup should not apply native game settings. Fixture tests cover the missing-journal no-writer path, default/legacy behavior, explicit launch overrides, failure recovery, and concurrent launch. Do not press Apply now or launch a game in this check.
- **Standalone image catalog and preview:** under Files → Assets → Images, find `Splash.arc` (BMP 512×512), `brush.arc` (BMP 64×64), `damp.arc` (grayscale Targa 128×128), and `fade.arc` (grayscale Targa 128×128). Preview them; they are images, not ARC containers.
- **Thumbnail pane sizing:** drag the browser divider through several widths with Small, Medium, and Large thumbnails. Check that columns resize smoothly and the pane snaps to a whole number of cards when released.
- **Packaged image export:** export the four files as raw, PNG, and JPEG into a new disposable output folder. Confirm 12 outputs plus the manifest, raw files match their sources byte-for-byte, and converted files open at the listed dimensions.
- **Corrupt/unsupported input:** source regression tests cover truncated, mismatched, oversized, and unsupported data. The packaged UI should clearly report a corrupt known image and must not show it as a readable image or ARC archive.

Graphics application/restoration and live gameplay timing, cheats, controls, inventory, and save behavior remain separate live-game checks. They are intentionally not part of this run; they require an isolated Windows account/settings hive and a disposable game/save. Timing is local practice only; no leaderboard submissions.

For implementation, source-test, CLI-export, and package evidence, see `CORE-RELEASE-CHECKLIST.md`.
