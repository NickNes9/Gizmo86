# U06 research — starting inventory

2026-10-07. Status: research-only; nothing in the app claims inventory
functionality.

## What is known

- Quick-item cycling exists only as action names
  (`TOGGLE_QUICK_ITEM0..3`) with no registry mapping, no proven slot layout,
  no proven grant path, and no proven state readback.
- Equipment names the user asks about (sling, canteen, TNT, etc.) appear in
  the game's own data but have no established ownership flag, quantity
  field, progression dependency, or runtime location.
- No existing code path in the repository reads, writes, or validates a
  native inventory record.

## What U06 requires before any loadout UI ships

1. An evidence-backed item catalog: every claimed item must carry a native
   identifier, ownership flag, quantity and progression dependencies,
   reproduced from a disposable save experiment.
2. A proven grant path: observed state write → in-game observation →
   rollback of the same state, all on the disposable copy.
3. The application point defined: the starting loadout must map onto
   new-game initialization, not destructive existing-save edits. Existing
   saves remain a separate scope.
4. Quick-item slots proven as quick-item slots, not assumed from cycling
   action names.

Until those four exist, starting inventory shows no UI promise.
