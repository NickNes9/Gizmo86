# Gizmo86 RC170 — Core Release Playtest

This checklist covers the RC170 changes and the core V1 workflows that still lack user-visible acceptance in the master release checklist. It deliberately leaves out areas already confirmed in recent candidates, including the RC167 different-install launch guard and loose-movie discovery, RC168 sound-waveform centering, and the previously accepted animation playback checks.

Use a copied game and disposable Gizmo profile/save for any live-game edits. Do not use an original save or change the current Windows user's shared Pitfall settings. Display apply/restore is only safe in a separate Windows user or Sandbox; otherwise mark that check Skip with a note. Timing runs are local practice only.

## RC170 changes

- [ ] In Files → Assets, choose **Loose files & folders** from the source dropdown. Expand the selected game folder tree, preview and export a loose movie from its real folder, then return to archives. Confirm this remains inside Assets and there is no Loose movies navigation page.
  Notes:


- [ ] Resolution choices show Native first, then fixed sizes from smaller to larger. The current/custom resolution remains available.
  Notes:
- [ ] Video preview plays at a usable, smooth rate and keeps its waveform/player row below the picture. Focus on the prior low-FPS report; audio playback was already reported as fine.
  Notes:
- [ ] Audio preview shows its duration and uses the waveform itself to scrub. Confirm there is no redundant seek slider. Waveform centering was already marked Pass in RC168; do not spend time rechecking that placement.
  Notes:

## Inventory status and controller capture

- [ ] When another Pitfall install is running, all original and custom ownership rows show Unknown and disable edits; no stale Owned values or misleading launch prompt appear. Observe only.
  Notes:
- [ ] When the selected install is offline, ownership is Unknown and edits are disabled, with an offline explanation.
  Notes:
- [ ] In a verified disposable session, ownership comes from live readback; an unavailable custom-item channel is described as waiting. Do not change ownership during this readback check.
  Notes:
- [ ] With a Windows-recognized controller, capturing a negative stick direction preserves its sign and does not replace Look or a stick-click binding. Use a disposable Gizmo profile; skip if no controller is available.
  Notes:

## Windows app and profile workflows

- [ ] Open Gizmo from the RC170 root `Gizmo86.exe` in the copied package folder. Confirm the app opens and shows the expected version.
  Notes:
- [ ] Using two disposable Gizmo profiles, confirm each retains its own selected game path, settings draft, and save copy. Do not import or overwrite a primary save.
  Notes:
- [ ] In a separate Windows user/Sandbox only, confirm a profile's explicit settings apply at launch and restore after game exit; a default/legacy profile should leave native settings untouched. If that isolated Windows session is unavailable, Skip.
  Notes:
- [ ] If a disposable copied game is available, launch that selected copy from Gizmo and confirm the correct game starts. Skip if the selected install or save is not disposable.
  Notes:
- [ ] In a separate Windows user/Sandbox only, apply and restore display settings and confirm the game returns to the chosen mode. If that isolated Windows session is unavailable, Skip; do not apply settings in the everyday account for this checklist.
  Notes:
- [ ] Close the disposable game through Gizmo and confirm it returns to Game closed without a runtime error. Skip if another Pitfall install is running.
  Notes:

## Speedrun and game controls

- [ ] On a disposable save, check a local practice timer through a level transition, while the Speedrun page is closed, and with the optional book-menu pause enabled. Confirm the displayed clock basis and pause behavior match the selected options.
  Notes:
- [ ] Import a local reference CSV and confirm only matching splits get a comparison; equal splits show neutral/no delta. Do not submit or upload timing data.
  Notes:
- [ ] Change one keyboard binding in a disposable profile, verify the chosen action in the copied game, then restore the original binding.
  Notes:

## Files, exports, cheats, and inventory actions

- [ ] Browse the selected PC game data without automatic heavy-archive opening. Preview one texture and model, and open a supported animation clip; unsupported rigs must remain clearly metadata-only.
  Notes:
- [ ] Export a selected texture, model, and audio asset into a disposable output folder using explicit formats. Confirm canceling an overwrite preserves the existing file.
  Notes:
- [ ] Browse a supported source archive and one nested valid archive. A malformed/unsupported entry should show an honest diagnostic and must not crash the browser.
  Notes:
- [ ] With a disposable save, toggle a standard inventory item off/on. Confirm live ownership readback, wheel icon, and item action, then restore the starting state. Do not test Pogo, Magic Crystal, or Pusca here.
  Notes:
- [ ] With a disposable save, test one supported general cheat (for example, health/canteen) and restore the original value. Leave boost and developer/debug options out of this core check.
  Notes:

## Already accepted recently — no retest requested

- RC167: different-install launch guard and loose `.smo` movie discovery.
- RC168: sound waveform centered in its preview.
- RC165/RC162: supported standalone animation preview, seek, and play/pause behavior.

