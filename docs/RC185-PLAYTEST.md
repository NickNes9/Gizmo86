# Gizmo86 1.20.0-rc.185 playtest

Open the packaged `PLAYTEST.html` for the interactive checklist and one-run JSON export. RC185 is a local test candidate, not a completed release. Use only a disposable Pitfall install, profile, and save. Keep practice timing separate from official records; do not submit leaderboard times.

## RC185 changes to check

- Ability unlocks: change Dash or another known ability, confirm the verified value appears immediately and remains correct after a fresh read, then test the move's actual gameplay effect.
- Character refresh: with Pitfall focused in a disposable level, change characters while stationary. RC185 taps the profile's `up` movement binding for 20 ms after a successful character write. Confirm the model refreshes, the key releases, and any displacement is negligible. When Gizmo owns focus, the tap should be skipped without switching focus.
- Infinite jump: use the matching app/helper pair; capture the observed v3 diagnostic stage and whether the game accepts an extra jump. Confirm normal behavior after disabling it.
- Map and terrain: check route filters, node-edge trimming, area grouping/progress, material colors, and water visibility at normal and compact sizes. The route atlas currently has no explicitly tagged teleport edges; unknown material names stay gray.
- Inventory and controller: verify standard item ownership and equip/readback, then remap a physical controller and test its dead zone/actions if a Windows-visible pad is available.
- Speedrun and replay: compare load-included/loadless timing and splits; test top-down Map Replay separately from an animated in-game Ghost.

## Known limitations

- Animated in-game Ghost playback remains unavailable. A Map Replay is a route marker, not a character.
- No real teleport route is currently tagged in the map atlas.
- Source model parsing found water-named materials, but visibility on the live Local Map is unverified.
- The 20 ms input tap and ability effects need disposable live-game verification; compilation alone is not proof.
- the tester's previous launch/quit, profile/save switch, and PC/ZIP export passes are reported, not independently retested in this candidate.


