# Gizmo86 RC168 — focused acceptance checklist

RC168 contains the source updates since the RC167 UI check. This list covers only the new controller capture, inventory status presentation, and media layout changes. It is for a local test only; nothing is uploaded.

## Inventory status consistency

- [ ] **Different Pitfall install is visible:** With Pitfall running from a different install than the folder selected in Gizmo, open Inventory. Original items, Pogo, Magic Crystal, and Pusca rows should all show **Unknown** and be disabled. No row should retain stale **Owned** or suggest that launching the selected copy will resolve the mismatch. Do not click any ownership control, Launch, or Exit in this state.
  Notes:
- [ ] **Selected install is offline:** When no game is running from the selected folder, all original and custom ownership values should be **Unknown** and disabled. The status should say the selected game is not running; a launch prompt is appropriate only for this proven offline state.
  Notes:
- [ ] **Verified session readback remains clear:** If a disposable copied-game session is already available, confirm original and custom rows show the helper's actual ownership values. If a custom helper channel is absent, the row should say it is waiting for that channel rather than claiming ownership. Do not change item ownership for this check.
  Notes:

## Files media layout

- [ ] **Video waveform stays below the picture:** In Files > Source Files > Loose movies, preview a copied `.smo`. Confirm the video remains unobstructed and the waveform/player controls sit in their own row below it.
  Notes:
- [ ] **Sound waveform is centered:** In Files > Assets, select a sound cue, PCM sample, or audio stream. Confirm its waveform is centered in the preview area, with playback controls below it.
  Notes:

## Controller capture

- [ ] **Negative-axis capture keeps its sign:** In Settings > Controls, using a controller Windows already recognizes, capture a negative stick direction on a disposable Gizmo profile. Confirm the displayed binding keeps its negative direction and does not replace the separate Look action or stick-click binding. Skip if no controller is available; do not install drivers for this check.
  Notes:

## Safe test notes

- Use a disposable Gizmo profile for the controller binding.
- Do not edit the installed game, primary saves, or native game settings.
- The RC167 different-install launch guard and movie discovery were already observed; this list checks the new inventory rows and layout changes.
- A pass here is user-visible acceptance. It is separate from source compilation and package hash verification.
