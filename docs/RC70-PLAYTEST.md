# Gizmo86 RC70 — one-run playtest

Run Gizmo86.exe from this package, select the PC Pitfall folder, and use a disposable save. Keep this single game session open while working through the checks. Do not repeat already confirmed FPS, keyboard basics, telemetry, timers, message display, or ordinary level switching.

For each item, mark PASS / ISSUE / NOT TESTED and add a short note. If something fails, save Memory → Game Log → Save log before closing the game.

## New and still-unverified changes

- [ ] **Maximum-health HUD refresh** — Change only maximum health by +1, leaving current health unchanged. Confirm the new pip animates into the correct row, at the right size, and the backing strip extends. Then lower maximum health by 1 and confirm the pip animates away and the strip contracts without changing areas.
  - Result / notes:

- [ ] **Final-item wheel visibility** — Remove the last equipped item. Confirm the wheel hides. Add/equip an item again and confirm the wheel returns.
  - Result / notes:

- [ ] **Combat kill attribution** — Record the player-kill count, defeat one ordinary enemy with a melee attack, and confirm the player-attributed count increases exactly once. If convenient, repeat with one player-fired projectile.
  - Result / notes:

- [ ] **Kill All enemies and respawn** — In a level with ordinary enemies, use Kill All. Confirm the enemies visibly die. Leave and re-enter that level and confirm they respawn normally.
  - Result / notes:

- [ ] **Local Map NPC teleport** — Select one live Explorer and one live Shaman pin; use Check live target and then Teleport to NPC. Confirm Harry lands safely, controls still work, and he remains in the same level.
  - Result / notes:

- [ ] **Seeded item shuffle: Grant Items** — Choose a fixed seed, generate the preview, apply Vanilla + Grant Items, then collect two different supported item pickups. Confirm their inventory grants match the displayed seeded mapping.
  - Seed / pickups / result:

- [ ] **Seeded item shuffle: No Items and reset** — Apply Vanilla + No Items and collect one recognized inventory pickup; confirm it is not granted. Confirm a non-inventory reward still behaves normally if one is available. Disable the policy and confirm normal pickup behavior resumes. The policy should not erase items already owned.
  - Result / notes:

- [ ] **Map requirement catalog** — Open a level with known placements and confirm available idol, Explorer, and Shaman badges appear. Check one exit requirement note and make sure it is clearly marked as community research / unverified. Unknown data should stay labeled unknown; no item should be auto-granted.
  - Level / result / notes:

## Already accepted; no retest requested

Stable 60 FPS baseline, basic keyboard controls, telemetry, timers, custom message display, and ordinary level switching.