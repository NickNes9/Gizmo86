# Gizmo86 1.0.2-rc.148 playtest

Use a disposable save. The interactive checklist is `RC148-PLAYTEST.html` and exports a copyable JSON report.

## Changes included

- The chooser now remaps the live menu-node row descriptors to the items displayed on later pages, then restores the original descriptors on page one or when the chooser closes. Its log includes bounded row-remap and focus entries so a failed selection can be diagnosed.
- The extra Crystal, Pogo, and Pusca HUD icons require a ready live player and a player world that matches the committed world.
- Pusca Fireball's held-only render transform is reduced to 25%; the launched projectile is not scaled by that display change.

## Not verified / not claimed fixed

- In-game page-two selection and alignment need confirmation.
- Fireball held size is a visual starting point and may need adjustment.
- Rapid Shot and Heat Seeker still have no verified hand meshes; they suppress the misleading TNT mesh.
- Pusca attacks' damage and Heat Seeker target acquisition are not implemented by guessing at undocumented projectile setup.
- The attached trace ends with a 5.453-second gap before Present and does not contain an exception or crash dump. It does not identify the crash cause.

## One-session checks

Open the chooser, confirm each added item selects the visible row, return to page one, test HUD visibility across one area change, and inspect the held models. Then test each attack separately against an ordinary enemy. If the game exits, capture the last helper-log lines, level, action, and any Windows dump path. Do not combine attack, invincibility, and level-switch actions during the crash check.


