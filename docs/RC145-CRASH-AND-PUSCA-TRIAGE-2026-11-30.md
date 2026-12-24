# RC145 crash and Pusca attack triage — 2026-11-30

## What the submitted run proves

### Unexpected exits

The session log records unexpected exits for Pitfall PIDs `7764` and `80416`. Windows crash dumps for both contain access violations (`0xC0000005`) in the Pitfall executable:

| PID | Fault address | Fault RVA | Observation around exit |
| ---: | ---: | ---: | --- |
| 7764 | `0x0063383D` | `0x0023383D` | Pusca projectile items were used earlier in the session; no invincibility request appears for this PID. |
| 80416 | `0x0063377A` | `0x0023377A` | The two invincibility modes were toggled, then a level was loaded shortly before the process exited. |

Both dumps show the same nearby game-code return chain, but the faulting reads differ. The first exit occurred without an invincibility request; the second followed invincibility toggles and a level load. This does not identify invincibility, simultaneous Gizmo actions, a level transition, or Pusca items as the cause. The available dump symbols are insufficient to name the game routine, and the runtime event log does not have a final operation record from the faulting thread. A third process, PID `49572`, later exited cleanly.

### Pusca projectiles and damage

The run reports factory IDs and the `ProjectileTypeInfo` candidate matching for all three items:

| Item | Factory/type-info ID |
| --- | ---: |
| Rapid Shot | `0x3496F0BE` |
| Fireball | `0x53E3A6F3` |
| Heat Seeker | `0x43172012` |

Those are valid launch requests, not proof that an attack acquired a target or hit one. The helper trace includes one `EIHeatSeekProjectile`-class hit (`sourceVtableRva=0x00480C28`) where the observed enemy health changed from `1.000` to `0.000`. The trace did not match that source pointer to a tracked player-fired projectile, so this is evidence that a Heat Seeker-class projectile can deal damage, but not proof that Harry's test item caused that particular hit. No equivalent hit was recorded for Fireball or Rapid Shot.

The source implementation currently gives these rows the ordinary inventory projectile state machine and overrides the projectile type ID. It does not provide a verified Pusca held-item model, Heat Seeker target initialization, or the boss fireball-generator setup. Assigning guessed object offsets or pretending a generic throw reproduces those boss systems would risk another unstable native hook.

### Chooser display

The helper's page-two overlay already replaces the visible art, but the report says stock page-one art remains visible underneath and the replacement grid is slightly offset. The source did draw separate cell backings, which left gaps where the stock artwork could show through. The source correction now paints one opaque backing across the eight outer cells and paints each cell even if a replacement texture is missing. This is intended to conceal all stale stock artwork while preserving blank cells.

## Source changes made after RC145

- The page-two chooser overlay paints a wider opaque mask around the complete eight-cell grid, including its gaps, before replacement icons are drawn. This specifically addresses the user screenshot where the original page-one artwork was visible around the new icons. Visual alignment still needs an in-game confirmation.
- The managed event view recognizes the three Pusca type IDs and labels them by name. RC145's submitted run predates that mapping and therefore reports them as unclassified.
- Pusca Fireball's held item now requests the indexed `Harry_Fireball` model (`0x57EFA48B`) through the same native model setter used by the Crystal. Rapid Shot and Heat Seeker suppress the generic TNT hand mesh because the indexed assets do not establish matching hand models for them. That avoids showing a wrong item; it does not yet provide their final held visuals.
- The guarded enemy-hit trace reads `EIProjectile::m_hitDamage` (`+0x1E4`), `m_hitFlags` (`+0x204`), and type-info ID (`+0x1F8`) when the source is still present in the recent factory-observation table. The layout follows DaveUltra's `EIProjectile.h` field order and `EIDynamicModel` size assertion. These are read-only diagnostics; no attack damage is forced.

These follow-up changes are included in [RC146](RC146-PLAYTEST.html). The package compiled and the helper's required Direct3D exports were confirmed. No in-game test has been run.

## Remaining proof needed

1. A build with the new hit diagnostic is needed to correlate the exact launched Heat Seeker pointer with `OnHit`, confirm owner tracking, and distinguish player-launched from AI-launched projectiles. It will also show configured hit damage/flags when a projectile reaches the observed enemy handler.
2. Heat Seeker seeking needs the Pusca's target-selection/initialization path identified before changing the projectile object. The public PC source identifies the `EIHeatSeekProjectile` vtable but does not expose its target layout or initializer.
3. Fireball and Rapid Shot need a controlled enemy-hit trace; their factory request alone does not establish damage. Compare the resulting configured damage/flags against a normal player projectile before editing any hit values.
4. The wider chooser backing and centering still need an in-game screenshot and page-two selection check.
5. The two crash dumps establish repeatable access violations in Pitfall, but not a cause. A future run should record the last level-load request, inventory request, invincibility change, and projectile hit event before the crash, then compare the resulting dump.
