# Gizmo86 1.0.2-rc.155 — Core Windows release check

This local candidate advances RC151. Run the root launcher from the complete folder and keep the Data folder beside it. Use a disposable save for gameplay or inventory writes; use a disposable game copy for settings that modify installed game files. Results are local practice evidence only. Do not submit timings to an external leaderboard.

## Core areas

- **Launcher and package:** launch from the package root, confirm the version, close normally, then launch once more. The package verifier checks the manifest, hashes, launcher/app x64 architecture, and x86 game helper.
- **Graphics/window:** check window mode, size/resolution, VSync, frame cap, engine rate, and restore defaults on a disposable game copy.
- **Pitfall launch/running state:** use the existing app wording, **Launch Pitfall** and **Game closed/running**. The earlier phrase “node running” did not match a workflow in the app or docs; report if it meant something else.
- **Speedrun timing:** verify local timers update with the Speedrun page closed, pause in the book menu if enabled, and record level transitions. Compare the local CSV and native timing trace; keep the run marked practice.
- **Files and PC assets:** browse representative model, texture, and audio entries; preview them and export selected assets to a disposable folder.
- **General cheats:** in a disposable save, check live health/canteen values, make a reversible change, and restore them.
- **Game controls:** change one keyboard binding, verify it, and restore defaults. Test a gamepad only if available.
- **Standard inventory:** in a disposable save, turn standard items off/on; check readback, wheel icon, and behavior, then restore initial ownership.
- **.croc and credit:** confirm the Mods page says content is not applied and Credits still spell **Richard Ham**.

Boost items, debug tools, and Pusca damage/homing are optional checks, not core release blockers.

For the complete area-by-area implementation and evidence record, see CORE-RELEASE-CHECKLIST.md in the package.
