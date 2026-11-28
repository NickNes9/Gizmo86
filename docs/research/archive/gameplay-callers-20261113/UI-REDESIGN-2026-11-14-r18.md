# Gizmo86 interface redesign — r18

## Design intent

Make the whole app easier to scan while retaining its Pitfall identity: dark stone surfaces, restrained warm-gold selection, readable labels, consistent controls, and clear separation between Game, Settings, Files, and Memory.

## Changes

- Raised the shared type scale and improved muted-text contrast so helper copy and dense tool pages are easier to read.
- Standardized control heights, dropdown rows, panel corners, navigation spacing, disabled-control visibility, and keyboard focus borders.
- Expanded the main content column limits so Player, settings, timers, statistics, and source pages make better use of a wide window while retaining a readable maximum width.
- Kept the four top-level workspaces and their existing section structure. Files retains its wide three-pane asset browser.
- Applied the same dark background and clearer option hierarchy to the asset-inventory and Export As windows.
- Kept the persistent launch action and Pitfall textures; no commands, bindings, game-memory behavior, or feature logic changed.
- Retained Avalonia. It supports the existing native controls, media/model preview surfaces, and current layout without a demonstrated blocker.

## Build and review evidence

- Windows x64 self-contained Desktop publish succeeded as `review.2026.11.14.r18-ui-redesign`.
- The built app opened. Overview, Player → Resources, and Settings → Display were visually reviewed at the standard window size.
- The app build emitted NuGet warning `NU1900` because vulnerability metadata could not be fetched from nuget.org; restored packages were sufficient, and the publish completed.
- No automated tests were run for this presentation-only pass. Pitfall was not launched.

## Acceptance still needed

- Review Files and Memory, including asset-preview sizing and the nested Memory pages.
- Check Controls and the minimum supported window size for clipping or newly awkward scrolling.
- Confirm the texture remains subtle, disabled controls are clear, and keyboard focus is easy to follow.
- Overall visual preference remains with the user. This candidate is not proof that gameplay features are release-accepted.

## Candidate

`artifacts/candidate-builds/release-review-20261114-r18-ui-redesign/Gizmo86.exe`

## r19 Settings hint follow-up

The Settings footer now distinguishes an unchanged draft from pending edits and explains when Apply is needed to prepare Gizmo's display helper. This corrects the generic “save your changes” message when there are no draft edits. The change does not alter settings persistence or the Launch Pitfall action.

