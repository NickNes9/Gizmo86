# RC149 Pusca attack follow-up — 2026-11-30

## User-confirmed behavior carried forward

- Fireball's held model size is acceptable.
- Extra item icons stay hidden during loading.
- Inventory remains present across a level change.
- The latest run did not crash.
- Equipped Pusca attacks should show the native Hand glyph only. Their attack-specific art belongs in the chooser.

These confirmed points are not repeated as open checks, except for the Hand-only wheel change made in this candidate.

## Source changes in RC149

`BridgePuscaDrawWheelIcons` no longer paints Pusca attack artwork over the equipped in-game wheel. This avoids a transparent custom icon sitting over the native Hand glyph. Chooser drawing remains untouched.

The guarded projectile observer now emits bounded traces for the three known Pusca profiles at the throw hook, including the factory type and the projectile type read from `ProjectileTypeInfo`, source/owner identity, returned object's vtable, and current damage/hit flags. The enemy `OnHit` observer emits a matching Pusca-specific line with the target's health before and after the call, impact flags, source type, and player-projectile tracking result. Logs include both player-owned and non-player Pusca throws so an owner mismatch is visible.

The trace is observational. It does not change projectile damage, targeting, or hit flags. Current public class evidence does not expose the Heat Seeker target member/initializer; writing guessed offsets would be unsafe. The next implementation depends on the emitted values and a matching hit trace.

## What remains unverified

- Whether each Pusca item reaches a normal enemy and changes its health.
- Whether the Heat Seeker targets enemies or returns toward Harry.
- Whether the projectile observer sees each launch, and whether the helper can match the launch to the subsequent hit.

Use the included interactive RC149 checklist. Test one item at a time and attach `gizmo86-d3d9.log`, located next to the game's display helper.

No game archive, save, or project data is modified by these changes.
