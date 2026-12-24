# Gizmo86 RC160 Windows verification

- RC160 takes the RC159 inline Ghost, grouped Controls, and inventory changes, plus current source changes for Local Map, Focus layout, and safe Exit Pitfall.
- **G86-124 Local Map:** use disposable data. Confirm Harry's path and Recorded ghost route can be toggled independently, import a valid animated .gzg offline, visit repeated levels independently, and check X-right/Y-up alignment while panning and zooming. Geometry-only Z-cut should not move the line. Pins and player marker stay above. Then verify live trail and same-level reload only on a disposable game.
- **G86-122 Exit:** after saving on a disposable run, use the inline confirmation. Verify one close request, true process state, no R6025, and no forced exit; if it hangs, note the time, focus, and last screen. Do not retry or kill to mark a pass.
- **Focus:** test compact layout at the same normal-size window. Ensure level, split and Delta fit; enable Record level visits and check ordered elapsed times. No comparison if a reference does not match.
- **Ghost:** Open the sample within Game > Ghost; the editor must stay in the main window, with only standard file pickers. Live animated capture and playback remain off.
- **Controls and Inventory:** check single page scrolling, grouped keyboard actions, cleaner Gamepad controls and optional tuning; Stink Bomb is Original and Magic Crystal icon is removed in Gizmo only.
- Keep real saves, normal Windows settings and original installations untouched. Do not start a second game. Tests are local only.
