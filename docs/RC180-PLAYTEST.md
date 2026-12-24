# Gizmo86 1.20.0 RC180

Open the root `Gizmo86.exe` in this candidate folder and use `PLAYTEST.html` to record results. For gameplay checks, launch only a disposable Pitfall copy with a disposable profile/save. Keep the existing install, saves and settings untouched.

This candidate adds a Fit map control to the Local Map toolbar and enlarges the icon for loading through a selected entrance. It also includes the recent dropdown/header redraw work. Use the checks below to verify those UI changes and to collect live evidence for the input responsiveness and Supai 1 Power Gloves questions. The Supai check observes the game's existing state; it does not grant or force the ability.

1. **Local Map fit** — Open a level with local geometry. Find the fit icon in the Local Map controls. Click it after zooming and panning; the view should reset and fit the selected bounds. Toggle Collision bounds off and on and use Fit again. The map render should remain intact; the setting chooses the camera framing bounds.
2. **Entrance load icon** — On World Map select a level and entrance. Confirm the icon is larger and remains icon-only; its accessible action loads through the game's normal entrance flow.
3. **Dropdown redraw** — Open both map dropdowns and change selections, then switch World/Local views. Look for any white flash or repaint flicker.
4. **Overview header redraw** — In a disposable live game, leave Overview visible while the level timer and live values update. Check the header artwork for flashing.
5. **Input responsiveness** — In a disposable session, try a short forward run, jump and turn. Note monitor refresh, displayed game FPS, configured engine rate, and which action felt delayed. Keep the current settings for the first comparison; do not change multiple timing controls at once.
6. **Supai 1 Power Gloves overlay** — Enter Supai 1 on a disposable save that naturally reaches the relevant story state. Observe whether Harry has the Power Gloves and whether the Super Harry overlay is drawn. Record the live ability readout and exact timing/conditions. Do not force the ability if the game has not enabled it.

Use the HTML checklist's **Copy report** action to paste the results back. A UI/source or package pass does not substitute for the live gameplay checks.
