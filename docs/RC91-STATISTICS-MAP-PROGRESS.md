# RC91 statistics and map progress

## Gameplay statistics

Gizmo's 100 ms live telemetry pulse now feeds movement measurements regardless of which page is visible. The ledger separates the observed double-jump state from other jump starts, records sampled airborne duration, tracks the longest sampled falling-state drop, and accumulates approximate horizontal XY travel. Coordinate jumps larger than 15 game units between samples are discarded to avoid counting manual teleports and level switches as travel. Airtime and distance are estimates; transitions shorter than the polling interval can be missed.

Strike entries continue to use the PC player's live state names and indices, so the Statistics page can show the strike categories actually observed in a run. Hit reactions, health lost/restored, player-attributed kills, all-cause enemy defeats, and Kill-All defeats remain separate counters. The labels make their observation limits explicit.

Complete landed-hit and damage-dealt totals, misses, and separate sling/TNT counts are still unavailable: the current retail PC helper exposes player-owned projectile launches without a verified item-type identity, and does not publish a complete player-hit stream. The UI reports that limit instead of presenting guessed numbers. Generic player-projectile launches remain visible.

## Map progress

The Map page scans the installed PC `levels.arc` placement records and adds per-level counts for regular idols, gold-idol locations, explorer placements, and Shaman placements. Gold idols contribute five idol-value units, matching the documented PC pickup balance. Unsupported placement streams are shown as unavailable per level rather than treated as zero.

Four world-map areas use the installed PC map-set labels **A**, **B**, **C**, and **S** from `quickdat.arc` `bookmapconnections`, preserved in `docs/data/pc-randomizer-world-model.json`. The Map page reports visited levels over mapped level records for each set and rings levels Gizmo has observed the player enter. This is visited-level coverage, not full exploration or campaign completion.

Progress is stored in Gizmo's local profile folder at `profiles/<profile-id>/map-progress/<selected-save-id>.json`; when the profile has no selected saved copy it uses a separate profile-level tracker. The file stores entered level IDs and positive idol-balance gains observed while in each level. It does not modify Pitfall's `save.dat`. The balance delta is sampled and cannot prove that a specific idol was picked up; an increase can have another cause, and pickups before tracking began are not recovered. Explorer rescue and Shaman visit flags are not decoded. Reading those flags directly from the game save remains future work.

Source follow-up: when a +1 or +5 balance change is observed, the map now compares the matching placed idols against the short segment between Harry's previous and current position samples. A pin is marked collected only when that segment has exactly one matching nearby placement with a unique entity ID. This handles crossing a pickup between telemetry reads while leaving ambiguous reward changes unmarked. The existing balance-based inference is still not a native pickup flag, and this source-only change has not been built or checked in gameplay.

Map detail follow-up (2026-11-29): per-level progress now reports the number and percentage of current installed idol locations whose unique placement IDs are present in the inferred collected-pin set. Old or duplicate placement identities are excluded from that numerator. The UI keeps this separate from the sampled idol-balance value and from the manual 0/100% level-completion marker; it does not claim total campaign completion or a native save-file pickup flag. Source-only; no build or runtime check was run.

Source reliability follow-up (2026-11-29): map progress is scoped to both the active profile and selected save. Switching owners now detaches the prior store before opening the new one, so a failed file read cannot leave the previous save's in-memory data active. It also clears the short movement segment used for pickup matching, preventing a location sampled under the previous save from being used to infer a pickup under the new save. If an atomic write fails, the updated state remains dirty and is retried after a five-second cooldown from the application-wide session pulse, whether or not the Map page is open or Pitfall is loading. Dirty data is kept associated with its original profile/save while another one is selected; the pulse retries each retained owner independently. This avoids repeated disk writes on every telemetry pulse and avoids silently discarding an observed pickup or completion mark after a transient access error. No build or runtime check was run.

## Evidence and test limits

- Static level/object names and placements: installed PC `levels.arc` read-only through `PcLevelPlacementReader`.
- Area grouping: installed PC `quickdat.arc` map-pair records; names A/B/C/S are retained as source labels, not reinterpreted as story-region names.
- Jump state 27 is documented as the retail PC double-jump state in `docs/PC-INFINITE-JUMP-RESEARCH.md`; movement state and position readings come from the supported PC runtime telemetry.
- RC91 build success proves packaging/compilation only. The new gameplay counters and Map progress still need the included in-game playtest.
