# Gizmo86 RC71 — focused one-run playtest

Run `Gizmo86.exe` from this package and keep one disposable Pitfall session open. The checks that passed in RC70 are intentionally omitted.

Mark each item PASS / ISSUE / NOT TESTED and add a short note. If a live-game action fails, save **Memory → Game Log → Save log** before closing Pitfall.

## Reported failures and new behavior

- [ ] **Kill All** — In a level with ordinary enemies, use Kill All. Confirm they visibly die. Leave and re-enter the level and confirm normal respawns. Do not use it during a boss fight.
  - Result / notes:

- [ ] **Local Map teleport** — Select a Shaman pin, then a placed Idol pin, and use **Teleport to pin** for each. Confirm Harry lands near the target, stays in the level, and can move normally. A duplicate target identity must be refused clearly.
  - Level / targets / result:

- [ ] **Torch and Sling map badges** — Check **Punchau Shrine** for the Torch badge and **Jungle Trail** for the Sling badge. Confirm their pin labels remain visible near map edges and the route-notes line does not cover the map.
  - Result / notes:

- [ ] **Local Map Z cut** — Lower the Z cut until at least one location pin or Harry is above it. Confirm those markers disappear and the hidden-pin count updates; raise it again and confirm they return.
  - Level / result:

- [ ] **Grant Items on level entry** — Apply a fresh fixed-seed Vanilla + Grant Items preview while using a disposable save with missing items. Enter **Punchau Shrine** (Torch requirement) or **Great Tree** (Gas Mask OR Pickaxes). Confirm Gizmo grants only a missing, safely mapped requirement; for OR rules, it should choose one supported branch. Unmapped community rules should be skipped and reported.
  - Seed / level / granted item or skill / result:

## Already accepted; no retest requested

The user reported the other RC70 checks as working. This run is limited to the items above.
