# Gizmo86 RC171 — Core Release Playtest

This checklist covers changes after RC170 and core release workflows that still need user-visible acceptance. Recently accepted animation preview, centered sound waveform, different-install guard, loose-movie discovery, and signed-axis source behavior are not repeated unless a row below explicitly exercises them.

Use only a copied game and disposable Gizmo profile/save for gameplay or inventory edits. Do not use a primary save or change shared Pitfall settings in your everyday Windows account. Native display/profile apply-and-restore checks require a separate Windows user or Sandbox; otherwise mark Skip and explain. Timing is local practice only. Do not upload or submit leaderboard data.

## New in RC171

- [ ] Files → Assets → Export stays inside the main window. At a compact window width, the format choices wrap without clipping; widening the window uses the extra space.
  Notes:
- [ ] Open the inline Export panel and use Tab/Shift+Tab. Focus reaches scope, each format, manifest, export, and close in order; closing returns to the Files page normally.
  Notes:
- [ ] In Settings, use keyboard navigation at compact width. Game and profiles, Display, Controls, and Advanced remain readable, visible, and in that order.
  Notes:
- [ ] In Files → Assets, switch from a non-default archive to Loose files & folders and back. Quickly navigate away during loading, then return. The current page/source stays valid and the previous archive selection is restored.
  Notes:
- [ ] Loose files and folders remain a source inside Files → Assets. Expand a folder, preview a supported file, and confirm there is no separate loose-files page or broken back navigation.
  Notes:

## Files and display

- [ ] Browse selected PC game data without opening a heavy archive automatically. Preview a texture and model; unsupported animation rigs remain clearly identified.
  Notes:
- [ ] Export a selected texture, model, and audio asset into a disposable folder with explicit formats. Confirm Cancel on overwrite leaves the existing file unchanged.
  Notes:
- [ ] Browse a supported source archive and nested valid archive. Malformed or unsupported input gives a clear diagnostic without crashing the browser.
  Notes:
- [ ] Resolution choices list Native first, then fixed sizes from smaller to larger, while keeping the current/custom size selectable.
  Notes:
- [ ] Play a copied `.smo` video. Check for usable motion and confirm its waveform/player controls stay below the video.
  Notes:
- [ ] In sound preview, check the displayed duration and scrub directly on the waveform; there should be no redundant seek slider.
  Notes:

## Profiles, launch, and window behavior

- [ ] Open the RC171 root `Gizmo86.exe` from the copied package folder. Confirm the app opens and reports RC171.
  Notes:
- [ ] Create/use two disposable Gizmo profiles. Confirm each retains its own game path, settings draft, and save copy.
  Notes:
- [ ] In a separate Windows user or Sandbox only, confirm an explicit profile settings draft applies when launching Pitfall and is restored after exit. A default/legacy profile must leave native settings untouched. Skip without an isolated Windows session.
  Notes:
- [ ] In a separate Windows user or Sandbox only, apply and restore a display setting. Confirm the selected mode returns after closing the game. Skip without an isolated Windows session.
  Notes:
- [ ] From Gizmo, launch the properly copied helper game that includes its adjacent original `KBhook.dll`. Confirm the selected copy starts; note whether it reaches a responsive title/menu.
  Notes:
- [ ] Keep the copied game foreground for at least 30 seconds after its window appears. Check keyboard input and whether Windows marks it Not Responding. If it hangs, record elapsed time and visible screen; do not start a second copy.
  Notes:
- [ ] After reaching a responsive menu, Alt+Tab away and return. Check whether the window accepts input and continues rendering.
  Notes:
- [ ] Exit through Pitfall’s own menu and confirm it closes normally.
  Notes:
- [ ] In a separate run, request Exit Pitfall from Gizmo and confirm a clean close without a runtime error. Do not repeat if Windows marks the game Not Responding.
  Notes:

## Gameplay, inventory, controls, and timing

- [ ] With another Pitfall installation running, confirm original and custom inventory ownership shows Unknown and edits are disabled. Observe only; do not launch, exit, or change ownership.
  Notes:
- [ ] With the selected install offline, confirm ownership is Unknown, edits are disabled, and the explanation is clear.
  Notes:
- [ ] In a verified disposable session, confirm original-item ownership comes from live readback and unavailable custom-item state is not guessed.
  Notes:
- [ ] On a disposable save, toggle one standard inventory item off and on. Confirm live ownership readback, wheel icon, and item action, then restore the starting state. Do not test Pogo, Magic Crystal, or Pusca here.
  Notes:
- [ ] On a disposable save, try one supported general single-player cheat, then restore its prior value. Leave boosts and developer/debug options out of this core check.
  Notes:
- [ ] With a Windows-recognized controller, capture a negative stick direction on a disposable profile. Confirm the sign remains negative and Look/stick-click bindings are unchanged. Skip without a controller.
  Notes:
- [ ] Change one keyboard binding on a disposable profile, verify the action in the copied game, and restore the original binding.
  Notes:
- [ ] On a disposable save, check practice timing across a level transition, with the Speedrun page closed, and with optional book-menu pause enabled. Confirm selected clock precision and pause behavior.
  Notes:
- [ ] Import a local speedrun CSV. Confirm only matching splits compare and equal splits show neutral/no delta. Do not upload or submit timing data.
  Notes:

## Already accepted recently — no retest requested

- RC167: different-install launch guard and loose `.smo` movie discovery.
- RC168: centered sound waveform.
- RC162/RC165: supported animation preview, seek, and play/pause behavior.
- RC157: Xbox A and left-stick signals were received by the physical-input preview; this does not verify other controller brands.
