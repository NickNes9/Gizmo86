# Map workspace

The Game → Map page has World and Local tabs. World draws the same PC archive
pairs, player reports, and community route records used in
[the HTML map](ui/level-connections.html). It reads the normalized
[world model](data/pc-randomizer-world-model.json), which includes the 90-level
PC catalog and per-record source trail. Community routes are optional. Their
item and skill notes preserve their source grouping. Community transition data
is credited to Avasam and creepy koala through the archived DaveUltra/ptle
source.

The World marker follows PC CurrentLevel CRC telemetry. Both maps draw an
upright Harry icon and a separate heading arrow using the horizontal projection
of the live actor transform's local +Y basis. The transform is read from
process memory at actor offset `+0x160`, supported by the archived DaveUltra
layout and its teleport call sites. The choice of local +Y as the model's
forward axis still needs an in-game check. The marker reads
`icon_harry_position_n` (CRC `0x1AB90E2D`, 5,166 bytes) from the user's
installed PC `textures.arc`, identified in the November 19 asset lookup.
The decoded 64 × 64 image has a baked arrow at the top and an upside-down head
below it. The app crops out the head and rotates it 180 degrees. When the
texture is unavailable, the map uses a fallback marker.

The Local tab can preview any selected level from the installed PC `models.arc`
while Pitfall is closed. With the game closed it opens a surveyed, non-crash
level by default; the level picker can load another level locally without
changing the game. It renders the same-named static level mesh asynchronously
from above. When the mesh has useful collision-material bounds, the initial
view crops to that XY bounds; `Fit playable area` resets the view, dragging pans,
and the mouse wheel zooms. The Z slider clips mesh triangles above the chosen
height. Harry's live XY marker appears only when the selected map matches the
current gameplay level, and a surveyed start marker is shown where XYZ data is
available.

This is still a mesh preview, not a complete rendered level. The collision AABB
is a practical crop estimate, not a polygon-accurate walkable boundary, and
some levels may fall back to the full model bounds. Placed scene instances are
not assembled, so vegetation, ceilings, roofs, and props may be missing or may
remain in the view. Route connections are listed from the existing world data;
offline idol and Shaman coordinates are not decoded yet and are explicitly
reported as unknown. JBSP polygons are spatial partitions, not floor geometry,
so they are not drawn as terrain.

Level details follow Harry when opening the map. Selecting another level or
point keeps that selection while Harry's marker continues tracking gameplay.
Find Harry returns to the active level and resumes following it. The Entrance
picker starts disabled and prompts for a level.

The Entrance picker displays the statically paired script candidates listed in
[the PC load inventory](data/pc-load-script-candidates.json). The script marker
supplies a walk target and has not been established as a spawn selector. The PC
bridge observes load requests. Switch Level requires a verified game-thread
dispatch for an immediate request and a tested arrival contract. The steps and
evidence are in [level select research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md).
The [Switch Level investigation](PC-SWITCH-LEVEL.md) identifies the game’s
request queue and the separate entrance selector, with concrete routes to capture.

The Local Map now loads PC idol, gold-idol reward reference, explorer, Shaman, and exit-candidate positions from the installed `levels.arc` placement records. Objective requirement badges are attached only when the research catalog has a reliable static join: exact PC entity ID for idols, or a singleton kind-and-area match for an explorer/Shaman. Hovering a pin shows the full condition and its evidence status. An unmatched or unavailable requirement remains unknown.

Exit access requirements appear in a separate community-notes panel. The source records identify route logic but are not tied to a verified PC trigger position, so those notes are deliberately not drawn on a particular exit pin. The map’s legend and tooltips distinguish gold-idol reward references from confirmed pickup instances.

The research catalog covers all 90 PC archive entries and 62 named areas with community objective records. It has 58 exact idol joins, 15 singleton explorer joins, and 18 singleton Shaman joins. Forty-five placed objects remain unmatched to a requirement record, and 28 levels have no community objective record. These are static research joins, not verified PC gameplay requirements. Item-versus-skill labels also need classification before randomizer logic can consume them. The catalog preserves the raw labels, OR alternatives, source links, and unknown states in [the per-level requirement research data](data/pc-level-requirements-research.json). Gizmo does not automatically grant any item from this catalog.


## Local Map teleport targets

The user chose Local Map for teleporting to an explorer, Shaman, or idol. Select a pin, then use a separate teleport action so ordinary map clicks and dragging never move Harry. Bind a request to the current process and level visit. The map can keep showing authored references while teleport availability comes from a matching live entity. A gold idol reward reference has no pickup of its own and should not be offered as a destination.

DaveUltra's archived Randomizer uses the player's native Teleport method at 0x4B55F0 with the player's transform and a replacement translation. Independent disassembly of Gizmo's preserved unpacked PC image at artifacts/research/runtime-r00b-20261005/module.bin confirms that the function immediately resets player velocity at +0x330 and accepts a matrix, flag and float. Its full game-thread call contract and loaded retail signature still need validation before Gizmo calls it.

Gizmo's existing level entity reader provides IDs, vtables and provisional AABBs. Its player XYZ telemetry is a separate player-only layout. Extend the level reader with validated live target class and position, correlate it with the selected pin, and recheck target and world identity in the game thread before issuing a teleport. Land Harry on valid nearby terrain rather than inside the entity. Initial gameplay checks should cover an explorer, a Shaman, an uncollected idol, a collected idol, and a stale selection after a level change.


Offline teleport ABI follow-up: the same preserved module maps player vtable slot 97 (+0x184) to 0x4B55F0. The body uses x86 thiscall and returns with ret 0xC. Its 1.0 scalar path copies the requested 64-byte transform to the player; translation is row 3 in the archived callers. DaveUltra's NPC examples use the explorer or Shaman character transform (+0x160) with a vertical offset and pass false for the flag. The idol is a different model class with a separate world-transform layout (+0xC0 in the archive). These are offline validation leads. Match the loaded executable and game-thread entry, correlate actual target positions, and verify collision-safe landing before wiring the map action.

