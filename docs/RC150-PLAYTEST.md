# Gizmo86 1.0.2-rc.150 — Mods and Pusca trace

Use a disposable save for the attack checks. The build adds read-only projectile comparisons; it does not force damage or target behavior.

## Mods page

- Open **Files → Mods**, choose a separate test folder, close and reopen Gizmo, and confirm the folder selection persists.
- If the source folder is available, choose `examples/community-mods` and refresh. The Pusca example should show its name, version, author, priority, and declared runtime profiles.
- The example is data-only. Enabling it stores the preference; it does not apply content in Pitfall.
- Optional duplicate-ID check: copy the `pusca-weapons` example folder beside itself in the selected folder. Both entries should be marked invalid with a duplicate-ID message.
- Optional conflict/order check: make a second copy with a different manifest `id` and a higher `priority`, leaving the contribution targets unchanged. Enable both; the conflict report should name the higher-priority package as the prospective winner. Equal priorities use saved row order.

## Pusca attacks

- Fire one ordinary Harry TNT and one Sling shot to capture baseline projectile profile damage and hit flags.
- Fire Rapid Shot once at an ordinary enemy. Record whether it reaches the enemy, the enemy reacts, and health changes.
- Repeat separately with Fireball.
- With an ordinary enemy nearby, aim away from it and release one Heat Seeker. Record whether it turns toward the enemy, toward Harry, travels straight, or misses; also note any health change.
- Test one attack at a time. Avoid using Kill All during these checks so its effects cannot be confused with projectile damage.
- If Pitfall exits unexpectedly, note the level and last action and attach the newest crash dump if Windows created one.

## Evidence to return

Use the interactive `PLAYTEST.html` to copy the report, then attach `gizmo86-d3d9.log` from beside the display helper. The new log lines are `Player projectile baseline trace`, `Pusca launch trace`, and `Pusca hit trace`.

## What this build does not prove

The build only compiles and packages these changes. It does not establish that Pusca attacks damage enemies, that Heat Seeker homes correctly, or that `.croc` content is applied in-game.
