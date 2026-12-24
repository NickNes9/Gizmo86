# Gizmo86 RC172 — V1 Core Acceptance

This candidate consolidates the current core Windows workflows for one practical acceptance run. It is a **test candidate**, not a declaration that V1 is ready to ship. The interactive checklist is `RC172-PLAYTEST.html`; it saves progress locally in the browser and copies a JSON report without uploading it.

## Near-complete core workflows

These features are present in the current source and have source, fixture, or earlier user evidence. RC172 still needs the exact checks below because the new source changes and broad live workflows have not all been tested together in the packaged app.

| Area | Current evidence | Remaining acceptance |
|---|---|---|
| Windows app/package | RC171's 292-file package, manifest/checksums, architectures, and root launcher verified. RC172 will be verified by the publisher. | Open the copied RC172 root launcher and confirm its title/version. |
| Graphics and modern resolutions | Graphics controls and profile draft support exist; profile apply/restore has isolated fixture coverage. | Try resolution/window mode and display restore only in a separate Windows settings session; otherwise skip. |
| Files and PC assets | PC asset browse/preview/export and supported source archive readers have fixture coverage; recent user reports accepted browsing/export in earlier candidates. | Verify archive/loose navigation, model/texture/audio/video previews, overwrite cancel, and the new audio elapsed/total readout in RC172. |
| Profiles and saves | Separate profile save/settings storage and launch transaction passed focused two-profile, failed-launch, restore, interruption, and recovery fixtures. | Check the packaged profile UI and profile switching with disposable profiles; native settings apply/restore still requires isolated Windows settings. |
| Controls, standard inventory, cheats | The supported workspaces and memory/session guards exist; protocol/fixture tests cover the main safe paths. | Verify one keyboard binding, one standard item readback/action, and one reversible general cheat on a disposable game/save. |
| Maps and progress | Local/world map, markers, Z cut, route, and profile progress UI exist; several earlier map/timer checks passed. | Verify markers and pickup progress in gameplay, transition behavior, and local-map teleport in this candidate. |
| Statistics and speedrun | QPC timing, zone-transition splits, optional book pause, CSV comparison, and background observation are implemented; focused fixture and previous run evidence exist. | Confirm timing/statistics update in one gameplay session and equal/matching CSV splits compare correctly. |

## Known incomplete or not V1 core

- **Startup responsiveness remains unresolved:** RC170 became Windows Not Responding while frames continued. That does not establish a root cause. RC171 itself had no live game run. The game-start check below is a gate, not a claimed fix; stop if Windows reports the copied game as unresponsive.
- **Native settings isolation is not live-verified:** a separate Gizmo profile or copied game does not isolate Pitfall's per-user Windows settings. Apply/restore checks require a separate Windows user or Sandbox; skip them otherwise.
- **Alternate-character realtime cutscenes:** prior reports say some separate actors, including a Native Chief case, are invisible in cutscenes. Check the character test only if that feature is being claimed in V1; do not count the known report as a pass.
- **Extended item-chooser pages, Magic Crystal and Pusca attacks:** prior reports include page selection resolving to the first nine items, and custom projectile/model/damage/homing behavior incomplete. Boost items and their extra pages are optional and are not core release gates.
- **Level editor, multiplayer, and particle editor:** work in progress; not included in the V1 core acceptance scope.

## Safe test setup

Use a copied Pitfall installation and a disposable Gizmo profile/save for gameplay or inventory edits. Do not use a primary save. For native display settings, use a separate Windows user/Sandbox. Timing is local practice only; do not upload or submit results. If a required isolated setup is unavailable, mark the check Skip or Blocked and note why.

## Interactive checks

Open `RC172-PLAYTEST.html`, fill the run details, mark each result, and use **Copy report** to paste the JSON back. The first game-start check may block later gameplay checks if the game never reaches a responsive menu.

1. RC172 copied-folder root launcher and version.
2. Launch Pitfall from the selected disposable path; responsive menu/game start.
3. Pitfall's own Quit, then Gizmo's Exit Pitfall, as separate outcomes.
4. Modern resolution choices, window mode, and safe apply/restore.
5. Profile summary and draft-only behavior when switching profiles.
6. Two disposable profiles retain separate save/settings choices for the same install.
7. Files archive/loose-files/archive round trip and thumbnail pane restoration.
8. Model preview and LOD selection.
9. Texture preview and default vertical flip.
10. Audio waveform, elapsed/total time, scrub, pause/resume, stop, and clip switch.
11. Video motion and layout; no waveform drawn over the video.
12. Selected-format export and overwrite cancellation in a disposable output folder.
13. Supported source archive navigation and clear malformed/unsupported diagnostics.
14. Keyboard rebind and reset; controller negative-axis capture if a Windows-recognized controller is available.
15. Inventory unknown/offline guard, then standard original-item edit/readback/action on a disposable session.
16. Health edit/HUD update and one reversible supported general cheat.
17. Kill All scope/respawn and separate enemy/statistics counts.
18. Statistics continue updating with their page closed.
19. World/local map fit, area names, player icon/orientation, markers and Z cut.
20. Idol pickup progress/marker, level-change pin, local-map teleport and route reset on transition.
21. Practice timing/splits across a level transition, optional book pause, precision display, CSV match and equal-split display.
22. Alternate character ground contact and realtime cutscene actor, if in the claimed V1 scope.

