# Gizmo86 1.0.2-rc.82 — one-run playtest

Use a disposable save for gameplay checks. The build contains recent source changes that have not yet had an in-game acceptance run. Checks marked optional can be skipped if the route or time is limited.

For each item, mark **Pass**, **Issue**, or **Skip** and add a short note with what you saw. Please focus on these changed or still-unconfirmed behaviors; previously confirmed basics are not repeated here.

## Inventory and HUD

- [ ] **Max-health HUD refresh:** While current health stays unchanged, add one max-health pip. Check that the new 3D pip appears in the normal row at the right size and that the backing bar extends. Remove one max-health pip and check that the pip disappears and the backing bar contracts without waiting for a level change.
  - Result / notes:
- [ ] **Pogo and Magic Crystal wheel entries:** Add each item, assign it using Pitfall's item selector if needed, and inspect its wheel icon and slot. Remove it afterward; note any crash, freeze, wrong icon, or stale slot.
  - Result / notes:
- [ ] **Empty inventory wheel:** Remove the final owned/equipped item. Check whether the wheel hides, then add an item again and check that it returns.
  - Result / notes:

## Combat and observations

- [ ] **Ordinary player kill credit:** Defeat one ordinary enemy yourself. Check Statistics for both the enemy-defeated event and player-attributed kill; note enemy type and attack used.
  - Result / notes:
- [ ] **Kill All:** With ordinary enemies nearby, use Kill All. Check that they die and stop attacking, while NPCs/bosses/progression actors are unaffected. Leave and re-enter the area to see whether ordinary enemies respawn.
  - Result / notes:
- [ ] **Shaman reward observation:** Buy one health upgrade from a Shaman. Check whether the session event/statistics view records the reward and idol debit. Also note whether max-health HUD pips refresh in place.
  - Result / notes:
- [ ] **Optional — seeded requirement assist:** If using the requirement-grant mode, enter a mapped area while missing one listed item or ability. Note what is granted, whether the message explains it, and whether a quick level transition causes a stale grant.
  - Result / notes:

## Movement safety

- [ ] **Infinite Jump:** It should start off. Turn it on, try one additional jump while falling, then turn it off. Note any freeze, unwanted repeated jumps, or interference with Pogo. Use a disposable save and stop if the game stalls.
  - Result / notes:
- [ ] **Pogo mount and use:** Assign Pogo to the wheel, mount and move/jump with it, then dismount/remove it. Check the wheel art, character pose, camera framing, and whether other actions unexpectedly cancel the mount.
  - Result / notes:

## Exit

- [ ] **Session log:** Exit Pitfall normally. If anything failed, copy the relevant timestamped session-event lines into the notes below.
  - Result / notes:

### Overall notes

Build: Gizmo86 1.0.2-rc.82  
Save / level / character:  
Anything else:
