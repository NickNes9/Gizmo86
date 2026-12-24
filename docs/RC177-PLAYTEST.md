# Gizmo86 1.1.0-rc.177 playtest

Run the app checks from the extracted package first. Keep the original Pitfall installation and saves untouched. For any gameplay write, use only the disposable game copy and a disposable save/profile. If the copied game cannot start cleanly, record the exact message and stop; do not change Windows security or shared system settings.

This candidate includes the fixed-height status/footer source change and the current v3 interface pass. Footer layout has build/source evidence; check it visually in this package. The animated ghost runtime remains unavailable, and its route trace is not an animated replay. Save Editor, Multiplayer, Level Editor, Particle Editor, and Atlases are work in progress.

## Near-ready V1 workflows to confirm

- Modern display options, core app navigation, Files/Assets browse-preview-export, maps, ordinary inventory editing, reversible cheats, and speedrun timing have earlier source or runtime evidence. This candidate checklist asks for a current-package smoke test; prior passes do not prove this package.
- The fixed footer should occupy its own reserved row, never cover content, and keep long confirmation text available by tooltip.
- Standard items and cheats should report unknown/unavailable when Gizmo cannot verify the selected running game. Never interpret an unknown state as owned or enabled.

## Known incomplete or blocked

- Animated ghost recording/playback is disabled pending trustworthy live transforms/palette identity, same-epoch visit/frame timing, retained render-resource lifetime, and cross-profile playback proof. Route traces are position-only.
- A previous copied-game launch failed with Windows “Illegal System DLL Relocation.” Startup, focus recovery, and clean exit need a fresh isolated live check; do not work around Windows protections.
- Native display-setting isolation, alternate-character realtime cutscenes, controller hardware, and ordinary player-attributed kill credit need live confirmation.
- Clone transparency is incomplete. Magic Crystal/Pusca behavior, extended chooser pages, and randomizer progression are optional/open follow-ups.

## Checklist

Use the interactive HTML checklist for statuses and notes; it saves in the browser and has a Copy report button.

### Launch and overall UI

- [ ] Launch the root Gizmo86.exe from this extracted folder; confirm 1.1.0-rc.177 is shown.
- [ ] At compact width (about 1055×662), open Game, Settings, Multiplayer, and Files. Check the selected page is highlighted, text is readable, and the Jost/Manrope neutral-gray v3 style is consistent.
- [ ] Check a long status/error message and an inline confirmation. The bottom strip must stay in its own row, not cover the map, viewport, buttons, or text. Hover/read the full confirmation if the visible line is truncated.
- [ ] Confirm Save Editor, Multiplayer, Level Editor, Particle Editor, and Atlases are clearly labeled Work in Progress.

### Game, maps, inventory, and cheats

- [ ] Game overview shows concise status and live values without duplicating technical readouts or speedrun time. Errors and detailed diagnostics should be in the log.
- [ ] World Map fits all levels, names the four areas, distinguishes undiscovered/visited/current/completed nodes, and keeps route leads readable.
- [ ] Local Map zoom/pan, player and markers remain visible at every Z cut, route leads show destinations, and location badges are legible. Verify a collected idol is removed/marked only when the game reports it.
- [ ] Open a level with known idol/Shaman totals. Check counts and level/area progress are clear and do not claim save-derived completion unless verified.
- [ ] Inventory and Player Abilities are presented together. Original and Modded items are distinct; no Magic Crystal icon appears in Gizmo’s inventory editor. Unknown ownership must not look Owned or editable.
- [ ] On a disposable save, toggle one standard item, verify the in-game readback, then restore the original value. Check Stink Bomb can be cleared when its ownership is actually verified.
- [ ] Lock and unlock one supported player ability and verify the live state on a disposable session.
- [ ] Health values update and apply correctly; try one increase and decrease on a disposable save and verify the HUD pips and backing strip.
- [ ] Enable then disable one reversible cheat. Check Infinite Jump does not freeze; stop immediately if the game becomes unresponsive.
- [ ] Use Kill All in a disposable level; ordinary enemies die and respawn after leaving/re-entering. Confirm its counter remains separate from player-attributed kills.
- [ ] Defeat one ordinary enemy without Kill All. Confirm player-kill statistics increment only on defeat, not first hit; leave Statistics closed during an observation and reopen it.
- [ ] Try one custom gameplay message and one supported manual level/character action, if exposed. Record any stale or unknown status.
- [ ] Randomizer: confirm item-randomization and grant-required-items are distinct modes. Do not treat preview generation as a live randomized run.

### Speedrun and statistics

- [ ] Speedrun Focus shows current time, current state, visited splits and comparable deltas in the main view. Details remains available.
- [ ] Toggle Include level loading time and Pause in book menu. Cross one level transition and open/close the book; note each timing behavior.
- [ ] Import a practice CSV with matching and missing splits. Only comparable splits should show deltas; equal times should have no slower/faster delta.
- [ ] Check full precision and millisecond display options. Keep practice comparisons separate from official leaderboard records.
- [ ] Export statistics to a disposable file and confirm the CSV includes the available observation fields.

### Settings, profiles, controls

- [ ] Select a disposable profile, rename it, switch away/back, and confirm it persists. Verify profile switching itself does not apply native game settings.
- [ ] Check profile save-copy warning and keep/archive behavior. Do not delete a profile with valuable data.
- [ ] Inspect sorted resolution choices, window/fullscreen modes, frame pacing, and launch settings. Apply/restore only when the native settings store is isolated; otherwise mark that part Blocked.
- [ ] Remap one keyboard action and restore it. Confirm controls fit in two columns and reset asks for confirmation.
- [ ] If a controller is connected, confirm button capture, signed negative/positive axes, stick-click and POV input. Do not infer mappings for hardware not visible to Windows.
- [ ] Inspect Advanced toggles and session log. Ensure game state/readouts are not duplicated across pages without purpose.

### Files and asset tools

- [ ] In Files → Assets, switch between archives and Loose files & folders. The same browser/preview layout should remain; the tree should open in place without a separate page or layout flash.
- [ ] Change thumbnail size and pane width. Confirm the minimum small width shows three full thumbnails and the chosen width persists after switching sources.
- [ ] Browse representative model, texture, font, sound, animation, movie, script, and level assets. Unsupported rigs/formats must be labeled unsupported rather than shown as a successful preview.
- [ ] Check model controls only appear for models. Verify textured, shaded, wireframe, and textured-wireframe modes where available; viewport resizing must not crop to an unexplained square.
- [ ] Preview an image at Fit and 1:1; compare nearest and linear interpolation. Confirm Flip V defaults on for game textures.
- [ ] Preview a supported sound/stream. Waveform is centered, shows elapsed/total duration, allows scrub, and controls sit below video rather than over it.
- [ ] Export selected supported formats to a new disposable folder. Check manifest, cancel, and overwrite confirmation. No raw fallback should occur unless explicitly selected.
- [ ] Confirm memory captures are read-only and do not expose a write action. Confirm Credits & Sources includes Richard Ham and David Crane.

### Disposable Pitfall session — stop on an unsafe or failed launch

- [ ] Select only the disposable game path/profile and start Pitfall. Record whether a responsive menu appears. If “Illegal System DLL Relocation” appears or the window hangs, stop and record the message; do not alter Windows protections.
- [ ] If it starts, test focus loss/return and normal Exit through Gizmo separately. Do not run a second copy at the same time.
- [ ] On a disposable save, test one inventory action and one reversible cheat, then restore them. Never use the original save.
- [ ] Cross a level transition and check the selected speedrun loading-time and book-pause options.
- [ ] If a connected controller is used, check actual movement/jump input in game after mapping it in Gizmo.
- [ ] Confirm the Ghost page labels animated recording/playback unavailable. Test only position-route playback if a route fixture is available; do not call that an animated ghost.
- [ ] If alternate characters are available, check one realtime cutscene and record which model appears.

## Remaining release gates after this run

Responsive copied-game startup and clean exit; isolated native display settings; live map-pickup/save interpretation; inventory/cheat readback; ordinary player-kill attribution; physical controller; alternate-character cutscene; and animated ghost runtime remain separate acceptance gates. This checklist does not turn source/build evidence into live gameplay proof.
