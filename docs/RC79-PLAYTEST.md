# Gizmo86 1.0.2-rc.79 Magic Crystal check

1. [ ] Launch Pitfall from this candidate and load the usual gameplay save. In Game > Inventory, wait for the Crystal status to stop saying “Waiting for Pitfall helper”.
2. [ ] Click Add. Confirm the game stays responsive, the status changes to Added, and the Crystal icon appears.
3. [ ] Open Pitfall’s item selector/wheel. Confirm Magic Crystal is listed. If all four quick slots are occupied, assign it through the selector.
4. [ ] Click Equip (or choose it in the game wheel). Confirm it becomes held and Throw becomes available.
5. [ ] Throw the Crystal once. Confirm it teleports Harry to the impact point and ordinary TNT still behaves normally.
6. [ ] Click Remove. Confirm the Crystal leaves the selector/quick slots and the icon closes.

If Pitfall stalls or exits, include the ending section of `Game\gizmo86-d3d9.log`. Crystal Add, Remove, Equip, and observed equipment transitions now write explicit helper-log entries.
