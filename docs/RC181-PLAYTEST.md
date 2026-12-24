# Gizmo86 1.20.0 RC181

Open the root `Gizmo86.exe` in this candidate folder and use `PLAYTEST.html` to record results. Use only a disposable Pitfall copy and save for live edits. Keep the installed game, existing saves, and native settings untouched.

RC181 addresses the RC180 report: dropdowns closing during live refresh, the Overview header using a font file different from the HTML reference, small inventory click targets, and unclear ability state when a live flag cannot be verified. The Canteen and Sling grants were already confirmed by game readback in the session log. Input response and the Supai 1 Power Gloves overlay passed in RC180 and are not changed here.

1. **Map dropdowns stay open** — Open each World Map and Local Map dropdown. Leave it open across several live refreshes, then select an entry. The popup should stay visible until you select or dismiss it, and the selected map value should update afterward.
2. **Overview font** — Compare the header captions and level title with the HTML design at normal and compact window widths. They should use the same Jost face as the prototype and remain readable without flashing as values refresh.
3. **Inventory one-click action** — In a disposable live session, click once on the item circle, icon, or name for a known item (for example Canteen). It should add/remove once, show the new ownership readback, and leave the Inventory scroll position in place. Repeat once to restore the original item state if appropriate.
4. **Ability state and Dash** — In Inventory > Abilities, check the Dash row's status. If it shows **Locked** or **Unlocked**, click once on the checkbox, icon, or row and confirm the state changes and reads back. If it shows **Unknown**, it should explain that its live flag was not verified and make no write; copy that message and note the level/session. Do not try to force an unknown state.

The RC180 report passed Local Map fit, collision-bounds camera framing, entrance icon size, input response, and the Supai 1 Power Gloves/overlay check. Recheck only if convenient; these are not changed in RC181. Use **Copy report** in the interactive checklist to send back results. Package verification is not a substitute for visual or live-game acceptance.
