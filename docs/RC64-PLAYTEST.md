# Gizmo86 RC64 playtest

Extract the Windows ZIP, run Gizmo86.exe, select your PC Pitfall installation, and click **Launch Pitfall**. Use a spare save.

- [ ] Change one display setting and launch directly. Confirm the setting took effect.
- [ ] Increase max health by one with current health unchanged. Check pip size and position and whether the backing strip extends.
- [ ] Reduce max health twice, including once below current health. Check that current health is capped, surplus pips disappear, and the strip contracts without changing areas.
- [ ] Remove the last equipped quick-slot item with another item held in reserve. Check that the wheel hides, the selector still opens, and equipping a reserve item brings the wheel back.
- [ ] Change a resource value in Gizmo without applying it. Exit Pitfall, relaunch, and load gameplay. Confirm Apply edits stays disabled until you make a new edit.
- [ ] If anything fails, note the level, values before and after, and what appeared on screen. Keep the game log for comparison.

Release gaps: max-health pip exit animation and native inventory transitions are still open. RC64 also needs live verification of HUD layout, wheel visibility, and launch settings.

Local package audit: all 287 payload entries matched the embedded manifest hashes and lengths. The executable produced a main window from a fresh extraction. ZIP SHA-256: B79E353EC53BDB0DAA96180CF0F43DDD4C4D28D66BC6DD95B506ED8D6D6E2E68. This startup check did not launch Pitfall.
