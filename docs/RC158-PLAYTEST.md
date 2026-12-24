# Gizmo86 RC158: Windows playtest

This is a test build, not a finished release. No live ghost capture or playback is enabled.

## Start here
1. Close any running copy of Pitfall and Gizmo. Open **Open RC158 Playtest.cmd** in the handoff folder. It starts the new Gizmo86.exe with separate Gizmo test data. In **Profiles**, confirm the game path points to the supplied disposable **Game** folder, not your installed game. If it doesn't, select the supplied copy before launching.
2. Leave profile launch overrides off. Do not click **Apply now** or **Apply controls** on your normal Windows account: the copied game and isolated Gizmo data do not isolate Pitfall's native Windows settings. Do not load or import your real save.
3. Click **Launch Pitfall**. Click the game to give it focus, then press **Escape** as needed to pass the intros and the title prompt. Note whether you reach **New Game / Load Game / Options**, what Gizmo reports, and whether **Quit** closes the game and resets Gizmo's status.
4. If it stalls, stop there. Send me the last screen, whether Escape worked at all, and whether Windows called it “Not Responding.” Don't launch a second copy.

## If startup passes
- [ ] **Keyboard/controller:** In Gizmo Settings > Controls > Gamepad, try the Xbox face buttons, both sticks and D-pad. Check the diagram and dead zone. Then test basic movement and actions in a disposable new game if comfortable. Record whether it was the desktop preview or the game itself.
- [ ] **Speedrun:** In Speedrun > Focus, check that current time is readable. Enter a manual target and verify it is visibly distinct from imported comparison times. If telemetry connects, check whether timing resumes across a level transition and pauses correctly in the book menu.
- [ ] **Inventory:** In Gizmo, check that original and custom items use the same row layout with a horizontal divider. The in-game wheel should look like stock Pitfall. Try any live ownership toggle only in the disposable game; restore it and note whether the game reflected it.
- [ ] **Assets:** Export one image into a new folder with **PNG only** selected. Confirm no raw copy is written. Repeat with **Original** explicitly selected. Try resizing the asset thumbnail panel.
- [ ] **Profiles:** Switch between test profiles with the game closed. Check that the selected profile's Gizmo settings and save snapshots are independent. Live Windows setting overrides/restoration need a separate Windows user; skip those here.
- [ ] **Ghost file tools:** Offline animated files only. Open a test .gzg, select and scrub a visit, then export an edited copy if you have a compatible retake. Do not count offline playback as in-game ghost support.

Reply with **Pass / Issue / Skip** for what you try. The first thing I need is whether Escape reaches the menu and what Gizmo reports.
