# Gizmo86 1.0.2-rc.149 playtest

Use a disposable save. The interactive checklist is PLAYTEST.html and copies a JSON report back to chat.

## Included

- Equipped Pusca attacks leave the native Hand glyph visible and suppress the custom attack-art overlay on the in-game wheel. Chooser artwork is unchanged.
- The helper records bounded Pusca launch and enemy-hit traces. These report factory/type IDs, source and owner matching, projectile class, configured damage/hit flags, and target health before/after impact.
- No damage, homing, or target fields are guessed or written. This candidate is diagnostic for those remaining behaviors.

## What still needs gameplay evidence

- Whether Rapid Shot and Fireball reach an enemy and reduce its health.
- Whether Heat Seeker acquires enemies instead of returning toward Harry.
- Whether each launch is correctly attributed to Harry and what damage profile the engine initialized.

Collect gizmo86-d3d9.log beside the game's display helper after testing. The helper emits lines beginning “Pusca launch trace” and “Pusca hit trace”. Test one attack at a time against an ordinary enemy so the source/impact lines are easy to match.
