# Magic Crystal work schedule

1. Inventory and save layout. Identify where a distinct item can live, how the selector enumerates it, and how ownership can survive a level change without taking a stock item slot.
2. Equip and throw. Bind the regular item action to the equipped Crystal. Give the Crystal its own projectile identity and consume its first valid collision for teleport. Audit normal TNT and other projectiles for isolation.
3. Art and controls. Load the native Magic Crystal mesh and add original icon artwork. Connect the in-game inventory entry and Gizmo ownership controls to the same state.
4. Integration. Compile both sides, package one Windows candidate, and provide a gameplay checklist covering ownership, selection, throw, level changes, and ordinary TNT.

Stages 1 and 2 can proceed in parallel with icon authoring. Wire the UI and the native helper once the inventory and projectile contracts agree.

## RC76 implementation

- The native selector gets a tenth descriptor through its own list builder. Both native hash lookups recognize the new item. The nine retail descriptors retain their addresses, and the stock save enumeration remains nine rows.
- The Crystal uses a base inventory object with its own identity. Its original icon is drawn beside the selector and can be clicked to equip. F7 opens the shortcut, and F8 throws while the Crystal is equipped.
- The helper spawns a distinct no-bounce native projectile, renders the PC Magic Crystal mesh for that projectile, and teleports on the first valid hit without calling its target damage notification. Normal TNT uses its stock behavior.
- Crystal ownership is tracked for the current process. RC76 builds successfully. The packaged checklist covers the in-game behavior still to be confirmed.
