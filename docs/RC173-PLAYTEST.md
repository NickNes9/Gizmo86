# Gizmo86 RC173 — V1 core acceptance

**Candidate:** `1.0.2-rc.173`  
**Runnable entry point:** `artifacts/releases/Gizmo86-v1.0.2-rc.173-win-x64/Desktop/Gizmo86.exe`  
**Purpose:** Verify the core Windows product after the RC172 test, not optional editors or experimental extras. Results are local practice only; do not upload times.

Open `PLAYTEST.html` from the candidate folder or use the local checklist linked with this build. It is interactive: statuses and notes persist in that browser, and **Copy report** copies a JSON result to paste back here.

## RC172 results carried forward

the tester marked 19 checks Pass, 5 Issue and 9 Not checked in RC172. The candidate checklist preserves those outcomes where the report confirmed them. The following RC172 issues have source/fixture changes in RC173 and are deliberately reset to **Not checked** until the packaged UI is confirmed:

- Fresh-profile launch and per-profile save handoff.
- Files loose-tree/archive choices, thumbnail minimum width, and supported loose-asset previews.
- World-map area names: Heart of the Jungle, Native Territory, Lost Caverns, and Mountains.

## Tonight’s test order

1. Start the **root** `Gizmo86.exe` from the extracted RC173 folder; confirm the displayed version and responsiveness.
2. On a **copied Pitfall install** with a disposable Gizmo profile, verify a new profile starts fresh without loading the install’s existing save, can create its own progress, and restores the original install save after confirmed exit. Repeat with a second disposable profile only if the first completes safely.
3. In Files, switch Archives → Loose files & folders → a named archive. Check the tree stays within Files, the source list includes available archives, the pane retains at least three Small columns when space permits, and a supported loose image/model previews.
4. Open the world map and confirm all four area names. Then, only if launch stayed responsive, test one reversible inventory/cheat action, a natural level transition/timer, and the existing map/statistics workflows.
5. Record every remaining unmarked item. Stop gameplay if the copied game becomes **Not Responding**; record the screen and elapsed time and do not launch another instance.

## Important remaining checks / ship gates

- **Startup responsiveness:** historical RC170 copied-game hang remains unresolved; do not claim the core launch flow is ready until a disposable copied install reaches and responds at title/menu.
- **Taskbar after Alt+Tab:** RC172 note says “taskbar broken” without enough detail. Report whether it is hidden, covered, unclickable, or something else.
- **Save isolation:** source tests are not live proof. This needs two disposable profiles on one copied install and confirmation that the original install save is restored unchanged.
- **Settings restore:** test only in a separate Windows user/Sandbox. A Gizmo profile does not isolate Pitfall’s shared native settings.
- **Player kill attribution and idol progress:** prior results were mixed or unmarked; verify only on a disposable save.
- **Keyboard/controller behavior and inventory unknown-state guard:** source/fixture evidence exists, but the RC173 UI and gameplay readback still need checks. Pad checks can be skipped if no Windows-recognized pad is connected.
- **Alternate realtime cutscenes:** some separate actors were previously invisible. Test only if alternate characters are part of the V1 promise.
- **Pitfall’s own menu Exit:** remains unmarked; Gizmo Exit Pitfall was reported Pass in RC172.

## Scope excluded from the V1 core gate

Level Editor, Multiplayer and Particle Editor remain work in progress. Pogo, Magic Crystal, Pusca attacks, extended item chooser, mod loader and optional boost/debug polish remain incomplete/optional and should not hold the core candidate unless they regress a core workflow.

## Evidence boundary

The profile save store has 16 focused fixture tests passing, and the Debug app/test-host builds succeeded before this package. The RC173 package verifier must pass before use. Those results do not prove live-game launch, visual layout, actual inventory edits, native settings restoration, cutscene appearance, controller hardware, or map progress. No primary save, installed-game settings or external leaderboard should be used for this acceptance run.
