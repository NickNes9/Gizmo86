# Map screen concept

**Status:** Local map preview added 2026-11-19. The World tab visualizes the connection graph. The Local tab can preview static level meshes offline, crop by collision bounds, pan/zoom, and clip above a Z height. It does not yet assemble placed instances or decode collectible positions.

## User goal

Show the current Pitfall level from above, with Harry's location and useful places to find or reach. Let players add community notes such as a short hint or a YouTube walkthrough link for a hard jump, secret, or item route.

## Screen contents

- Large top-down map of a selected local level, with a live player marker and surveyed start position when those coordinates are available.
- Toggleable map layers for exits, collectibles, secrets, enemies or hazards, and item pickups.
- Item-gate markers that name the required gear or move and link to the item/ability location when known.
- A side panel for the selected marker: name, brief hint, requirement, evidence/source, and optional community video link with a timestamp.
- A contribution flow for a concise hint or video link, kept separate from extracted game facts so community information is identifiable.

## Evidence and safety rules

- Use level geometry and placed-instance records from the game files; do not invent marker coordinates from model names or a screenshot. Current offline preview uses the same-named static model and collision bounds only.
- Keep extracted locations and requirements distinct from user/community annotations.
- Label an item requirement as verified only after the corresponding level/script or gameplay evidence supports it.
- Live Harry XY position is read-only and refreshes at 100 ms over a top-down rendering of the same-named static level mesh in `models.arc`. Z is treated as height based on the game's Z-up model coordinate convention. A user-controlled Z cut clips geometry above that plane. The map marker's Z-yaw facing estimate is still uncorrelated with in-game facing.

## Dependencies before implementation

1. Assemble the actual rendered level surface from terrain and placed-instance records; the current static mesh can include ceilings or foliage and omits the level's scene instances. Collision AABB cropping is only a rough playable-area estimate.
2. Correlate the candidate yaw field with visible player facing and calibrate the head icon direction.
3. Link collectible, secret, item, and gate markers to their level/script evidence.
4. Decide where community annotations are stored and how local or shared links are handled.

## Acceptance outline

A selected level renders at least one correctly assembled section from game data; a live player marker tracks a verified position source; marker layers can be switched independently; item requirements link to evidence; and a community hint/video annotation is visibly labeled and does not overwrite extracted facts.
