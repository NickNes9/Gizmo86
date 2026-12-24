# Gizmo86 1.1.0-rc.176 playtest

Start `Desktop/Gizmo86.exe` from a fresh extracted folder. The app-only checks use a disposable Gizmo data folder. For gameplay checks, use only the disposable Pitfall installation and a disposable profile/save. Keep the original install and original saves untouched. The latest disposable launch attempts failed before the game process started with Windows `Illegal System DLL Relocation`; if that message appears, mark startup Blocked and stop. Do not change Windows security settings to work around it.

The interactive `PLAYTEST.html` stores results in this browser and has a Copy report button. This candidate includes the v3 UI and compact profile-action changes, the Speedrun table v3 fix and loading-time control, Files/Assets improvements, and the existing core game workflows. The animated ghost remains unavailable; position-route playback is distinct from animated ghost playback. Save Editor, Multiplayer, Level Editor, Particle Editor, and Atlases are work in progress.

## Close to acceptance

The package/launcher, v3 page styling, display controls, Assets browse/preview/export, maps, practice timing, standard inventory, reversible cheats, Kill All, and background statistics have source or earlier-run evidence. This RC asks you to confirm the package and current UI together; old passes do not certify regressions introduced later. The user-facing core still needs the game-session checks below.

## Known open or unavailable

- The copied game has failed before process start with `Illegal System DLL Relocation`; live inventory, cheats, map pickups, and game timing cannot be accepted until the disposable install reaches a responsive menu.
- Animated ghost recording/playback is disabled pending a trustworthy supported-build transform/palette trace, same-epoch visit/frame timing, safe render-resource lifetime, and a cross-profile playback proof. Position-route playback is a separate feature.
- Ordinary player-attributed kill credit, native settings apply/restore in an isolated Windows user, alternate-character realtime cutscenes, and controller hardware input still need explicit proof.
- Clone transparency remains incomplete. Magic Crystal/Pusca behavior and extended in-game chooser pages are known optional gaps. Save Editor, Multiplayer, Level Editor, Particle Editor, and Atlases are Work in Progress.

## Gizmo app checks

- [ ] Open the root launcher and confirm the version label is `1.1.0-rc.176`.
- [ ] Resize to roughly 1055×662 and check the approved Jost/Manrope gray style, selected navigation states, circular checkboxes, dropdown arrows, fixed-height buttons, and non-overlapping footer on Overview, Map, Cheats/Inventory, Randomizer, Speedrun, Settings, and Files.
- [ ] In Settings → Game and profiles, confirm the Active profile selector and New/Rename/Delete actions fit together. Rename a disposable profile, switch away and back, and confirm it remains selected. Do not change the original install or saves.
- [ ] In Settings → Display, check the available resolutions and window/fullscreen options, then apply one reversible change to the disposable game profile. Confirm restoration on exit only if native settings are isolated from the original Windows user; otherwise mark that part Blocked.
- [ ] In Files → Assets, change archive ↔ Loose files & folders. Confirm the same page and preview remain in place, the pane width/thumbnail choice returns, and Small thumbnails can show at least three columns.
- [ ] Browse a model and a texture. Confirm Preview is the default, model-only controls appear only for models, and texture Flip V is on by default with Fit/1:1 and Linear/Nearest options.
- [ ] Export one selected asset to a disposable output folder. Check the chosen format, output manifest, cancel behavior, and overwrite confirmation.
- [ ] Preview a sound cue or sample. Check centered waveform controls, elapsed/total time, scrub, pause/resume, Stop, and clip switch. For video, confirm the waveform never covers the picture.
- [ ] Open the World Map and fit all nodes. Open a Local Map, zoom/pan, confirm player/markers stay visible above the Z cut, node states are distinguishable, and teleporting to a selected local-map NPC pin works.
- [ ] In Speedrun Focus, check current time, state, visits and comparable delta. Toggle Include level loading time; check the label and pause-on-book option. Import a practice CSV and confirm only matching splits show deltas.
- [ ] In Controls, remap one disposable keyboard binding and restore it. If a supported pad is connected, check a button and signed stick axis without changing other bindings.
- [ ] Open Files → Save Editor and confirm it is clearly labeled Work in Progress. Confirm the other unfinished editors and Multiplayer also say Work in Progress.

## Disposable Pitfall checks

- [ ] Launch the copied game from Gizmo and verify it reaches a responsive menu. If Windows reports `Illegal System DLL Relocation`, mark Blocked and stop; do not retry with altered security settings.
- [ ] If launch succeeds, verify normal close through Gizmo. Record the menu state and whether the window responds to focus loss/return.
- [ ] On a disposable profile/save, change one standard inventory item and verify in-game readback. Restore the original value afterward.
- [ ] Try one reversible cheat, then turn it off. Confirm a normal level reset restores ordinary gameplay state.
- [ ] Use Kill All in a disposable level and confirm ordinary enemies respawn on leaving/re-entering. Check that statistics distinguish Gizmo-requested kills from ordinary observed defeats.
- [ ] Defeat one ordinary enemy without Kill All. Confirm the ordinary player-attributed kill statistic increments; do not count a first hit or Gizmo-requested death as a player kill.
- [ ] Keep Statistics closed while making a safe observation, then reopen it and confirm its retained counters update.
- [ ] Cross one ordinary level transition. Compare speedrun timing with Include level loading time off and on; press Escape to open the book and verify the selected pause option.
- [ ] Pick up one known idol in a disposable save and confirm Gizmo's observed map pin/count updates. Record the level and save slot.
- [ ] Load a position-route file with a repeated visit, select the visit, scrub, pause and confirm the Local Map route follows it. This checks route playback only.
- [ ] Confirm the Ghost page clearly labels animated recording/playback unavailable and clone transparency incomplete; do not treat the route trace as an animated ghost.
- [ ] If more than one disposable profile is available, switch between them after the game is closed and confirm each profile keeps its own save copies and settings draft.
- [ ] If native settings can be isolated under a separate Windows user/session, verify a selected profile's explicit overrides apply only at Launch and restore after normal exit. Otherwise record Blocked; do not test against the original shared settings store.
- [ ] If alternate characters are in this test build, view one realtime cutscene and record whether the selected character or Harry appears. This remains a reported issue until checked on this package.

## Known limits

Animated ghost capture/playback still requires a supported-build final world-root/palette trace, same-epoch frame/visit timing, a safe retained render resource, and a live cross-profile playback check. The disposable game has not yet reached a menu on this Windows setup. Native settings isolation requires a separate Windows user/HKCU session. Controller input depends on a Windows-exposed device. Clone transparency remains marked incomplete.

