# PTLE Community Tracker and Archipelago Research

**Inspected:** 2026-10-23, read-only review of the public `main` branches. No game files were changed, and no upstream code or artwork was copied.

## What the repositories are

### `blupeecounter/pitfall-tracker`

This is a [PopTracker package for the Pitfall: The Lost Expedition PC-port randomizer](https://github.com/blupeecounter/pitfall-tracker), rather than a Gizmo plugin or a verified live-game tracker. Its README calls the pack early-stage and describes eventual Archipelago and automatic level tracking as goals. The [manifest](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/manifest.json) identifies the package as a map tracker and enables an Archipelago variant; it also declares the `snes` platform, despite the README describing the PC-port randomizer. The separate [SNES autotracking script](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/scripts/autotracking/snes.lua) is a generic example using a sample address, not a PC memory map.

The map content is the most useful lead for Gizmo's planned map screen:

- [`maps.jsonc`](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/maps/maps.jsonc) pairs level names with static PNG map images.
- [`locations.jsonc`](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/locations/locations.jsonc) places checks on maps with pixel `x`/`y` coordinates, marker shapes, icons, access requirements, and visibility requirements.
- [`items.jsonc`](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/items/items.jsonc) defines toggles and a staged sling/super-sling item presentation.
- [`tracker.jsonc`](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/layouts/tracker.jsonc) arranges inventory/logic controls beside per-level map tabs. An items-only variant overrides the layout.

The package's [autotracking entry point](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/scripts/autotracking.lua) only loads Archipelago and SNES scripts. The included SNES script is explicitly a template, while the Archipelago mapping files are generic examples. The README says automatic tracking and automatic level tracking are future goals. Treat its map pins and route/access rules as community-authored leads, not verified data for the installed PC build.

### `blupeecounter/PTLE-Manual-Archipelago`

This is a [Python Archipelago Manual world](https://github.com/blupeecounter/PTLE-Manual-Archipelago) described as being used alongside the Pitfall PC-port randomizer. It defines data for the Archipelago generation framework; it is not a PC patch, memory reader, or Gizmo integration.

- [`data/regions.json`](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/regions.json) describes named regions, starting regions, region connections, and item requirements.
- [`data/items.json`](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/items.json) lists gear, moves, collectibles, and technique/glitch items for a generated item pool. It declares 66 regular idols and 15 explorer idols; these counts are the author's data, not independently verified totals for our build.
- [`data/locations.json`](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/locations.json) names collectible and rescue checks, groups them by region/category, and attaches requirement expressions.
- [`Regions.py`](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/Regions.py) constructs connected Archipelago regions; [`Rules.py`](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/Rules.py) interprets item/option requirements for reachability.
- Its [setup guide](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/docs/setup_en.md) is unfinished (“Needs content” in the installation and joining sections), so the repository alone does not establish a ready-to-use player workflow.

The Manual world can inform a future Gizmo randomizer's data model: separate regions, entrances, requirements, locations, and item pool; allow the same location to be gated by a boolean expression over inventory and techniques. Its region graph and logic are still author data and must be compared against the PC game's actual transitions and our existing archive/user-reported graph before being treated as correct.

## Useful next steps for Gizmo

1. Build the map screen from Gizmo's own extracted/local map assets where possible. Keep a per-level marker table with normalized coordinates, marker kind, required items/abilities, provenance, and confidence. The community tracker shows a workable hand-authored coordinate pattern; its images and coordinates should not be copied until redistribution rights are clear and positions are checked against our game build.
2. Keep route evidence sources separate: QuickData archive pairs, direct PC runtime observations, and community/randomizer reports should remain distinguishable. We can compare the Manual world graph with the existing `PC-LEVEL-CONNECTIONS.csv` graph to find candidate edges or conflicts, without silently promoting either source.
3. Reuse the concept of an expression-based requirements evaluator for later entrance/item randomizer planning. Before implementation, define the PC-verified item and ability identifiers and test each proposed requirement in-game.
4. Do not use this pack's SNES sample address or generic AP handlers as a PC auto-tracking route. The repositories do not provide a verified PC address table, current-level reader, or live item grant mechanism.
5. Consider manual marker/hint editing as a later community feature, with user-authored notes stored separately from base game data and each entry carrying a contributor/source and optional clip URL.

## Attribution, license, and limits

GitHub repository metadata reports no recognized license for either repository, and the inspected file trees contain no license file. Therefore this note links to and summarizes the sources; Gizmo does not bundle their code, map images, or location datasets. Seek permission or confirm redistribution terms before reusing those assets/data. The tracker pack manifest names `Cyb3R` as package author; the repository owner is `blupeecounter`. The Manual world metadata names `Blupee` as creator and is hosted by `blupeecounter`.

This review inspected repository text files via GitHub only. It did not install PopTracker/Archipelago, run either package, validate coordinates, validate progression logic, or compare the connections against a live PC session.

## Source record

- [Tracker repository](https://github.com/blupeecounter/pitfall-tracker); [tracker README](https://github.com/blupeecounter/pitfall-tracker/blob/main/README.md); [maps](https://github.com/blupeecounter/pitfall-tracker/tree/main/Pitfall%20Tracker%201.0/images/maps); [map definitions](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/maps/maps.jsonc); [locations and coordinates](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/locations/locations.jsonc); [autotracking entry](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/scripts/autotracking.lua).
- [Manual Archipelago repository](https://github.com/blupeecounter/PTLE-Manual-Archipelago); [regions](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/regions.json); [items](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/items.json); [locations](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/locations.json); [setup guide](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/docs/setup_en.md).