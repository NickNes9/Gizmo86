# Gizmo86 1.20.0-rc.182 playtest

Open the packaged `PLAYTEST.html` for the interactive checklist and one-run JSON export. The candidate includes the current map route filters/layout, material-name terrain colors, clarified Speedrun timing labels, and per-process infinite-jump diagnostics. It does not establish live gameplay success.

Use only a disposable game install, profile, and save. Keep practice timing separate from official records. Do not change the tester's original saves or native settings. Do not submit leaderboard times.

## Interactive checks

- World Map: square level-load control; TELEPORT/NORMAL/SHORTCUT filters; route line/arrow geometry; area-first labels; visited-plus-observed-collectibles progress.
- Local Map: terrain-color toggle and water visibility in a level with water geometry.
- Inventory and gameplay: standard item add/remove/equip readback; ability state/readback and effect; PogoStilt; infinite jumps and return to normal behavior.
- Controller: button remap, signed axes, reconnect/disconnect, dead zone, and in-game action mapping.
- Speedrun: load-included/loadless clock, transitions, splits, comparison basis, book/focus pause.
- Replay: top-down Map Replay versus a visible animated in-game Ghost, including a natural level arrival.
- Character switching: model refresh without unintended or held input.

Launch/window/quit, profile/save switching, and PC/ZIP export were reported as passes by the tester before this candidate; they are not independently retested here unless a regression appears.

## Proof status

- Source Debug app compiled with zero errors.
- Native helper compiled as x86; D3D9 exports verified.
- Focused test project compiled; the test runner was not executed after its earlier named-pipe access failure.
- No live Pitfall session, controller, UI visual pass, or save write is claimed by the package build.