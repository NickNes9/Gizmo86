# Local Map requirement badge coverage

Audited 2026-11-29 against `docs/data/pc-level-requirements-research.json`, the installed/extracted PC `levels.arc` level records, and the current `LiveLocalMapCanvas` renderer. This is static source coverage, not a gameplay verification.

## What Gizmo can currently place

- The research index contains 90 PC level records and 136 community objective records.
- 38 objectives have parsed requirement options and a reliable entity-to-PC-pin join: 24 exact ID matches and 14 singleton kind/area matches.
- 28 levels have no community objective record. The index also records 45 PC objects whose requirement association remains unknown.
- The renderer has game-art assets for Torch, Sling, Canteen, Shield, TNT, Gas Mask, Pickaxe, Raft, Smash Strike, Rising Strike, and Super Run/Dash. Requirement names now normalize spaces, hyphens, underscores, and compact strike spellings before icon lookup.
- A requirement badge is drawn only on a reliably joined pin or on the explicitly recognized PC Torch-web/Sling-target placement. It does not infer a location from a level-wide requirement or from an approximate name.
- PC level records also contain named `EIEffector` hint/map placements. Gizmo now adds their parsed XYZ as **PC item/skill marker** pins when the authored name explicitly identifies an item or skill. These are separate from exit candidates and from community-objective joins. A marker says where the game authored a hint/map marker; it does **not** claim the item/skill is a hard progression gate. See [PC-authored item and skill markers](LOCAL-MAP-PC-HINT-LOCATIONS-2026-11-29.md).

## Why some skill badges are absent

The community-objective research file still does not provide a reliable entity-to-requirement join for Rising Strike. However, the installed PC level records contain exact, positioned effectors named for Rising Strike and other item/skill hints or map markers. Those now appear as *PC markers*; they do not change the catalog's community logic or prove an entrance/object is blocked without that item or skill. Roll/Rolling, Dive, Swim, Double Jump, Sneak, Glitches, and Mystery Item do not all have matching embedded game-art icons; where a recognized marker has no icon, the map uses a compact text marker rather than borrowing unrelated art. Community requirements remain unverified against PC gameplay.

The separate public [RandomizerMod `locations.json`](https://github.com/homothetyhk/RandomizerMod/blob/master/RandomizerMod/Resources/Logic/locations.json) also contains no literal `Rising Strike`, `Smash Strike`, or `roll` labels. That is a narrow text search result, not proof that the mod has no equivalent logic under other names. It does not justify adding positions or changing Gizmo's requirement data.

## Next source needed to complete this feature

1. A source that names the missing movement/combat abilities or maps them to specific objectives.
2. A PC entity-ID or other reliable identity match for each objective.
3. Matching game artwork for requirements without an embedded icon, or explicit approval for a custom Gizmo symbol.
4. Gameplay confirmation before these community requirements are used for randomizer item grants or level-entry blocking.

The recent alias normalization is source-only. No build or UI test was run.

## 2026-11-29 script-name alias correction

The PC `SetMapIconState` caller catalog uses `down_strike` for the Smash Strike hint (`a05-hint_down_strike`, `a202_hint_down_strike`) and the shorter `hint_smash` form in `c07-hint_smash_on` and `s51-hint_smash`. Local-map marker parsing now accepts those names and routes them to the already embedded Smash Strike artwork. The caller names are corroborating terminology; they do not by themselves add a pin or prove the hint's live state. Super Run/SuperRun is also accepted as a token alias for its existing icon. This is static source work only; live map visibility remains unverified.
