# Map screen concept

**Status:** Planned product idea from 2026-10-21. A separate [connection graph prototype](level-connections.html) visualizes QuickData map links; it is not a top-down geometry map and does not prove travel direction.

## User goal

Show the current Pitfall level from above, with Harry's location and useful places to find or reach. Let players add community notes such as a short hint or a YouTube walkthrough link for a hard jump, secret, or item route.

## Screen contents

- Large top-down map of the active level, with a player marker and facing direction when a trustworthy live position source is available.
- Toggleable map layers for exits, collectibles, secrets, enemies or hazards, and item pickups.
- Item-gate markers that name the required gear or move and link to the item/ability location when known.
- A side panel for the selected marker: name, brief hint, requirement, evidence/source, and optional community video link with a timestamp.
- A contribution flow for a concise hint or video link, kept separate from extracted game facts so community information is identifiable.

## Evidence and safety rules

- Use level geometry and placed-instance records from the game files; do not invent marker coordinates from model names or a screenshot.
- Keep extracted locations and requirements distinct from user/community annotations.
- Label an item requirement as verified only after the corresponding level/script or gameplay evidence supports it.
- Live Harry position stays optional until a stable, read-only position source is identified.

## Dependencies before implementation

1. Assemble a level from its placed instances and map the world coordinates into a readable top-down view.
2. Identify a trustworthy player-position read path for the active level.
3. Link collectible, secret, item, and gate markers to their level/script evidence.
4. Decide where community annotations are stored and how local or shared links are handled.

## Acceptance outline

A selected level renders at least one correctly assembled section from game data; a live player marker tracks a verified position source; marker layers can be switched independently; item requirements link to evidence; and a community hint/video annotation is visibly labeled and does not overwrite extracted facts.