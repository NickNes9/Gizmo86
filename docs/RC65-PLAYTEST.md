# Gizmo86 RC65 playtest

Extract the Windows ZIP, run Gizmo86.exe, select your PC Pitfall installation, and click **Launch Pitfall**. Use a spare save.

- [ ] Change one display setting and launch directly. Confirm the setting took effect.
- [ ] Increase max health by one with current health unchanged. Check pip size and position and whether the backing strip extends.
- [ ] Reduce max health twice, including once below current health. Check that current health is capped, surplus pips disappear, and the strip contracts without changing areas.
- [ ] Remove the last equipped quick-slot item with another item held in reserve. Check that the wheel hides, the selector still opens, and equipping a reserve item brings the wheel back.
- [ ] Change a resource value in Gizmo without applying it. Exit Pitfall, relaunch, and load gameplay. Confirm Apply edits stays disabled until you make a new edit.
- [ ] If anything fails, note the level, values before and after, and what appeared on screen. Open Game Log and use Save log to export the session and helper output. Review the file before sharing it.

Release gaps: max-health pip exit animation and native inventory transitions are still open. RC65 also needs live verification of HUD layout, wheel visibility, and launch settings.


Local launch evidence: on 2026-11-20, Launch Pitfall from a fresh RC65 extraction started Pitfall and connected to PID 28720 with no separate Apply action. The installed d3d9.dll SHA-256 matches the helper inside the RC65 ZIP. The captured session log shows no gameplay level after this launch. The HUD and reconnect checklist items remain open.
