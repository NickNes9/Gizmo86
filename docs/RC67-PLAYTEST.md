# Gizmo86 RC67 playtest

Extract the Windows ZIP, run Gizmo86.exe, select your PC Pitfall installation, and click **Launch Pitfall**. Use a spare save.

- [ ] Change one display setting and launch directly. Confirm the setting took effect.
- [ ] Increase max health by one with current health unchanged. Check pip size and position and whether the backing strip extends.
- [ ] Reduce max health twice, including once below current health. Check that current health is capped, surplus pips disappear, and the strip contracts without changing areas.
- [ ] Remove the last equipped quick-slot item with another item held in reserve. Check that the wheel hides, the selector still opens, and equipping a reserve item brings the wheel back.
- [ ] Change a resource value in Gizmo without applying it. Exit Pitfall, relaunch, and load gameplay. Confirm Apply edits stays disabled until you make a new edit.
- [ ] If anything fails, note the level, values before and after, and what appeared on screen. Open Game Log and use Save log to export the session and helper output. Review the file before sharing it.

Release gaps: max-health pip exit animation and native inventory transitions are still open. RC67 also needs live verification of HUD layout, wheel visibility, and launch settings.



Optional separate launch for direct-level research: choose New Game from the retail menu and reach the opening area. Keep the log from that run. RC67 observes the front-end messages and leaves normal startup behavior in place.

The helper log now records wheel suppression and resumption. For the optional New Game capture, keep both the front-end messages and the stock New Game start marker.
