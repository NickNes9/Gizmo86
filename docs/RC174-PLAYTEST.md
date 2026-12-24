# Gizmo86 RC174 playtest

Start the package from `Desktop/Gizmo86.exe`. Use the interactive `PLAYTEST.html` to mark Pass, Issue, Skip, or Blocked and copy the report. Use a copied game and disposable profile/save for gameplay changes. Native settings checks require a separate Windows account or Sandbox.

## Start here · Gizmo only

- [ ] **Open the root launcher.** Open Gizmo86.exe and confirm the footer says 1.0.2-rc.174.
- [ ] **Footer never covers controls.** Narrow the window and open an inline confirmation, such as resetting keyboard bindings. Check that the page stays above the footer. Cancel and check that the footer shrinks. Repeat with a longer overwrite prompt using disposable export files.
- [ ] **Compact Profiles and Save Editor.** Narrow Settings → Game and profiles until the actions wrap. New, Rename and Delete should stay together. Files → Save Editor should be marked WIP.
- [ ] **Archive, loose tree, and thumbnails.** Use Small thumbnails and set a pane width that fits three or more columns. Switch to Loose files & folders, expand two folders quickly, then return to the archive and confirm the width and columns are restored.
- [ ] **Loose Movies fallback and playback.** In Files → Assets choose Movies on the copied PC install. It should list loose clips even when movies.arc is zero bytes. Play 001c.smo and confirm switching to a folder stops playback.
- [ ] **Audio and selected-format export.** Play and scrub a short sound. Check elapsed/total and the centered controls. Export an image with PNG only to a disposable folder, then test Cancel on overwrite.
- [ ] **World labels and local zoom.** Fit World Map, check names and hover a crowded marker. Open a Local Map, zoom far in and pan. After it redraws, look for sharper geometry, aligned pins, and pins unaffected by the Z cut.
- [ ] **Compact Speedrun Focus.** Import a practice CSV, narrow the window, and confirm unvisited CSV targets still show their times. Confirm comparable equal splits show a dash and check that the split list scrolls.
- [ ] **Recorded route visit and scrub.** Load a position trace with repeated visits to one level. Pick the later visit in Ghost, scrub, pause, and check the Route marker on the Local Map follows that visit. This is the map route check.
- [ ] **Controller diagram and physical mapping.** If a Windows-recognized pad is available, check A, both sticks, stick clicks, triggers, and diagonal D-pad. Compare the diagram with the detected-input list. Skip if unavailable.

## One disposable Pitfall session

- [ ] **Fresh and existing profile saves stay separate.** On a copied install, switch to a fresh profile, switch away before launching, and confirm it still has no imported save. Then start fresh, save progress, exit, and switch back. Compare profile slot summaries and the installed save.
- [ ] **Responsive startup and normal exit.** Launch the copied game, confirm it reaches a responsive menu, then close it through Gizmo. If it hangs, record the last screen and stop the run.
- [ ] **Display, focus and restore.** In an isolated Windows account, check resolution/window mode and Alt+Tab, then verify settings restore after exit. Skip native overrides without Windows settings isolation.
- [ ] **Inventory and Player Abilities.** Check Unknown while offline or pointing at another install. In the disposable session, toggle one Original item, verify readback, restore it, and check ability buttons reflect the current state.
- [ ] **Automatic edits and readback.** In a disposable save, change health or canteen and check the HUD/value. Attempt an edit immediately before a level transition and check it does not apply in the next visit. Check Heal to full when stationary.
- [ ] **Natural level transition and book pause.** Cross a normal exit and check the old split ends and the next one starts. Verify the book pause setting and millisecond display toggle.
- [ ] **Statistics and safe clear.** Make one ordinary kill and, separately, use Kill All in a disposable level. Check the counters remain distinct and Clear applies only to the selected profile/save.
- [ ] **Observed idol progress.** Pick up one known idol on a disposable save and check the map updates. Record the level and slot. This checks Gizmo's pickup observation; native slot attribution is still open.
- [ ] **Grant required gear on entry.** Optional. Use a separate disposable run with grant-only mode. Enter a mapped level without its required item and verify the grant. Restore vanilla afterward.

## Still open

Native idol slot attribution, animated ghost playback and clone transparency, some alternate-character cutscenes, and full controller hardware mapping remain unverified or incomplete. Save Editor, Multiplayer, Level Editor, Particle Editor, and Atlases are WIP.
