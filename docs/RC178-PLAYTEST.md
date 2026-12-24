# Gizmo86 1.1.0-rc.178 playtest

This candidate contains the shared v3 input-control polish after RC177: text and multiline fields share the v3 focus outline; single-line fields, dropdowns, and numeric fields share a DPI-scaled height; dropdown menus keep the v3 row style and arrow. The package is for local testing only. Use the included `PLAYTEST.html` to record results and copy a report.

Start with the app-only checks. For gameplay writes, use only a disposable game copy, profile, and save. The prior disposable launch attempt stopped before a game process appeared with Windows “Illegal System DLL Relocation.” If that recurs, mark live checks Blocked and stop; do not change Windows security settings or use the original install/save.

## Known incomplete or not established by this candidate

- Animated ghost recording/playback remains disabled; route traces are not animated replays. Clone transparency remains incomplete.
- Custom Magic Crystal/Pusca projectiles, expanded in-game item chooser selection, and randomizer live behavior remain open.
- Player-attributed kill credit, alternate-character realtime cutscenes, and extended roster visuals need live confirmation.
- Multiplayer, Level Editor, Particle Editor, Atlases, and Save Editor remain Work in Progress.
- Passing a package or UI check does not prove live Pitfall behavior. Keep practice timing separate from official records.

## App and controls

- [ ] Open the root `Gizmo86.exe`; confirm the window and version show 1.1.0-rc.178.
- [ ] At compact width (about 1055×662), navigate Game, Settings, Multiplayer, and Files. Check active-page highlight, readable text, and consistent neutral-gray v3 styling.
- [ ] Focus and type in Filter assets, a profile-name/seed field, and the Speedrun reference field. Check the inset, outline, caret, placeholder, and focus highlight; clear the text afterward.
- [ ] Open several dropdowns (profile, display resolution, asset source). Check field height, triangle, selected row, disabled contrast, mouse selection, and keyboard Up/Down/Enter.
- [ ] Check numeric fields and their arrows in Display and a non-live page. Confirm they align with text fields and keep their existing values/limits.
- [ ] Trigger a long status message or inline confirmation. The bottom status strip must remain in its own row and not cover controls or content.
- [ ] Confirm WIP pages are labeled clearly and do not imply unfinished functionality is available.

## Files and assets

- [ ] Switch Files → Assets between archive browsing and Loose files & folders. The tree opens in the same browser without replacing the preview layout or collapsing the pane unexpectedly.
- [ ] Resize the thumbnail pane. Verify the minimum small-width setting shows three full thumbnails and switching source does not reset the layout.
- [ ] Preview representative model, texture, font, animation, sound, movie, script, and level assets. Unsupported assets/rigs should be identified as unsupported.
- [ ] Check model view modes and viewport sizing. Model-only options stay with models; resizing should not create unexplained square cropping.
- [ ] Preview audio: waveform is centered, elapsed/total time follows play and scrub, and Stop or a new clip resets it. For video, controls/waveform stay below the image.
- [ ] Export selected supported formats to a disposable folder. Check manifest, cancel, and overwrite confirmation; raw output must only appear when explicitly selected.
- [ ] Open read-only memory captures and Credits & Sources. Confirm there is no memory-write control and the credit includes Richard Ham and David Crane.

## Maps, inventory, and single-player tools

- [ ] World Map fit shows every level, four named areas, readable route leads, and distinct undiscovered/visited/current/completed node states.
- [ ] Local Map zoom, pan, Z cut, player marker, route, and location badges remain legible. A collected idol should be marked/removed only when an observed pickup event supports it.
- [ ] Check idol/Shaman counts and progress without assuming they came from the native save unless verified.
- [ ] Inventory and Player Abilities appear together. Original and Modded items are distinct; unknown ownership is not presented as Owned or editable. Gizmo itself has no Magic Crystal inventory icon.
- [ ] On a disposable save/session, change one standard item or ability, confirm live readback, and restore its original value.
- [ ] On a disposable session, try one reversible cheat and disable it again. Stop if the game freezes or becomes unresponsive.
- [ ] If testing Kill All, use an ordinary disposable level. Check enemies die and respawn after level reset; do not treat this as proof of player-kill credit.

## Timing, profiles, and controls

- [ ] Speedrun Focus shows current time, state, and visited splits. Check the “Include level loading time” option across one transition and the book-menu pause option; record exact behavior.
- [ ] Import a practice CSV with matching and missing splits. Only matching visits should compare; equal times should have no faster/slower delta. Do not submit or alter leaderboard records.
- [ ] Switch between two disposable profiles and back. Confirm profile selection persists and switching alone does not apply native settings or overwrite saves.
- [ ] Inspect resolution sorting, window mode, frame pacing, and launch settings. Apply native settings only in a genuinely isolated settings context; otherwise mark Blocked.
- [ ] Remap and restore one keyboard action. If a controller is connected, check button, signed axis, stick-click, and POV capture; otherwise Skip hardware input.

## Disposable Pitfall session — only if the copy launches safely

- [ ] Launch only the disposable game/profile. Record whether a responsive menu appears. If Windows reports “Illegal System DLL Relocation” or the window hangs, stop and mark the remaining live checks Blocked.
- [ ] If it reaches a responsive menu, test Alt+Tab away/back and normal Exit through Gizmo separately. Do not launch a second game process.
- [ ] On a disposable save, verify one standard inventory action and one reversible cheat in game, then restore them. Never use the original save.

