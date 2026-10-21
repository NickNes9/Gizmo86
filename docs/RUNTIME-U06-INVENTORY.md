# U06 research — inventory and script grants

Updated 2026-10-21: natural Canteen/Sling/Torch pickups confirmed the observed PC ownership bytes, while direct writes failed gameplay usability. The Cheats page and CLI now queue the game-owned add/remove routines on the verified game thread. A live disposable-game check read back all eight ownership flags; four items filled the quick slots and the remaining four reported owned without a slot. The user confirms Add/Remove works, but reports that remaining items cannot be accessed or swapped after four. This is separate from ownership and Add/Remove success; the progression gate and Stink Bomb relationship remain unverified.

## What is known

- Quick-item cycling exists as action names (TOGGLE_QUICK_ITEM0..3). The PC candidate table also lists four ring-slot offsets, but their meaning and target executable fingerprint are not verified.
- The PC AutoSplitter offsets for Canteen, Sling, and Torch matched natural pickup transitions in the 2026-10-20 named captures. The five other offsets come from the same list and are likely consistent, but remain uncaptured.
- Gizmo's Cheats page reads eight candidate PC ownership flags. Failed Set/Clear controls were removed; these readouts do not claim usable items.
- The removed controls wrote only ownership bytes, without save registration, quick-slot assignment, or equipped-item cleanup. The candidate below invokes the game-owned methods instead.
- Static decoding found table 6 functions HarryIsInInventory (87), HarryAddInventoryItem (88), HarryRemoveInventoryItem (89), HarryQueueInventoryItem (69), and HarrySetQuickItem (284).
- Thirteen decoded scripts contain 21 HarryAddInventoryItem calls. The a03b-get_canteen script passes resource E51C8F72, matching the stored Canteen model CRC. This is static evidence, not live runtime proof.
- The decoded gym script has nine inventory-add calls. Reachability and actual item results need testing.
- These functions run inside the game's event interpreter; the static findings do not make them safe to call directly from Gizmo.
- Stink Bombs cheat state and an owned StinkBomb are separate questions. Published walkthroughs describe an item-switching progression gate after either the Pickaxes or Gas Mask route; this supports a gate hypothesis but is not yet confirmed in the PC runtime (see below).

## Next runtime capture

Test every reachable grant through its normal game event. Record the actual item, inventory and quick-slot changes, usability, and area-transition persistence. Capture candidate memory values read-only before/after each grant. Keep inaccessible script sites pending. The complete [PC item notes](PC-ITEM-CODES.md) and [inline runtime plan](TEST-SESSION-PLAN.md) contain the coverage list.

### Stink Bomb progression lead — 2026-10-21

The scripts lookup for “stink” finds b15-triggercameraevent. Its disassembly contains the “receive stink stuff” string beside a Print(string) call and also contains a HarryIsInInventory(resource) call. The initial data includes ESDResource 0xCFC909C3, which matches the Gas Mask resource in the PC item notes, but the disassembler does not trace the copied argument at this call back to that initial object. The script has no HarryAddInventoryItem call. This is a possible Gas Mask-related progression/dialogue lead, not proof of the check argument or a Stink Bomb grant. Keep Stink Bombs outside the current eight-item grant allowlist until a separate item resource and game-owned add route are established.
## Live test required

1. Use the disposable copy to verify every item in the wheel/HUD, selection, use, removal while equipped, reload, and area transitions.
2. Test Stink Bombs separately: its PC ownership field has not been identified, and the existing cheat flag is not proof of item ownership.
3. The native request reads back ownership and quick-slot state; normal notifications and actual item use remain separate gameplay checks.

The user-provided `0x80...` item addresses accompany a Dolphin memory-engine screenshot reporting that Wii-only memory is absent. Those addresses are console-specific research and are not used by the PC controls. The separate action-bitfield excerpt is an unverified lead whose platform has not been established. The controls use only the PC offsets catalogued in [PC item notes](PC-ITEM-CODES.md).

## Source-only native inventory candidate — 2026-10-21

A deeper read found the previously missing ABI and removal route. This is implemented and staged in a local Gizmo release candidate without launching Gizmo/Pitfall or installing the helper into the game. Gameplay usability and persistence remain unaccepted.

- Archived Randomizer `src/Randomizer/rando/item_rando.cpp`, `Unlockable::grant`, calls `UnlockItem(harry->m_itemHotbar, m_itemHash)`. `src/shared/gizmod/item/InventoryItem.inl` gives all eight hashes, and `InventoryItem.cpp` distinguishes the four quick slots from current/held slots. Thus `self` is the hotbar object read from `Harry + 0x93C`, rather than Harry itself.
- The saved **unpacked** module `artifacts/research/runtime-r00b-20261005/module.bin` (base `0x400000`, SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`) independently shows `HarryAddInventoryItem` wrapper at VA `0x4E9E00` loading global `0x917034`, then `[Harry + 0x93C]` into ECX and calling VA `0x506170` with one hash argument. `HarryRemoveInventoryItem` wrapper at VA `0x4E9E60` uses the same chain and calls VA `0x5061B0`. Both native routines return an integer and use x86 `thiscall` (`ret 4`). The capture inventory explicitly says its original executable fingerprint was not recorded, so the candidate also compares the complete saved add/remove/lookup/unlock/disable routine bytes against the live image before a call; file fingerprint alone is insufficient.
- Add resolves the hash through `0x506ED0`, calls the item's unlock routine `0x5076F0`, writes the save-backed unlock state via `0x65FD10`, and fills the first empty quick slot through `0x505D40` if the item is not already in a slot. A full four-slot hotbar leaves the item owned but unassigned.
- Remove clears the selected item via `0x506690` when necessary, clears matching quick slots 0–3, then calls `0x507670` to disable the save-backed item state. This explains why changing only the observed boolean did not reproduce acquisition/equipment behavior.

### Candidate implementation and framing

`native/d3d9proxy/live_inventory.h` drains one inventory request from the existing verified `BridgeKeyboardPoll` game-thread hook. `PcLiveInventoryGrantService` verifies the selected process/executable and exact loaded helper before writing a request. `GizmoInventoryProtocol` owns the eight-item allowlist and fixed 91-byte ASCII request:

```text
GIZMO86ITEM1
<32 hex GUID>
<16 hex process creation FILETIME>
<16 hex expiry FILETIME>
<A or R>
<8 hex item hash>
```

Filenames are `gizmo86-live-inventory-<PID>-<GUID>.request`; temporary-to-request rename publishes atomically, and helper rename to `.processing` claims it once. The helper checks process creation identity, expiry (six seconds from the client; never more than ten seconds accepted), exact framing/allowlist, initialized lifecycle, player/vtable/hotbar, item table hash/object, save-manager dependency, and full native routine signatures. It calls the game's add/remove method and reads ownership plus quick-slot membership back. It never writes ownership bytes directly. Responses distinguish `APPLIED`, `OWNED_NO_SLOT`, `REJECTED`, `EXPIRED`, and `VERIFY_FAILED`; a timeout is never reported as success. A removed request cannot execute later; an already claimed request can execute only before its deadline.

The source request client is integrated with the eight item controls in the Cheats page and the `control inventory read|add|remove` CLI route. Do not expose this as accepted usable-item behavior yet. Next disposable-game acceptance: grant Canteen/Sling/Torch with empty and occupied slots, equip/use each; remove an equipped item; reload and transition; repeat with Shield/Gas Mask/Raft/Pickaxes/TNT. Confirm save behavior and item-wheel availability separately from ownership and helper readback. Stink Bomb is excluded because its ninth table row is cheat-gated and is not part of the eight-item source allowlist.

### Live CLI grant readback — 2026-10-21

The user reported that Canteen was added. A subsequent CLI read against the already-running disposable-game process confirmed all eight ownership flags were true. Sling, Torch, and Shield returned `APPLIED` with quick-slot masks 2, 4, and 8. Gas Mask, Raft, Pickaxes, and TNT each returned `OWNED_NO_SLOT` with mask 0, after those four slots were occupied. This confirms the native game-owned grant and readback path in live gameplay. It does not yet prove wheel visibility, item use, removal while equipped, or save/area-transition persistence. See the per-item entries in [runtime test session plan](TEST-SESSION-PLAN.md#c2-game-owned-item-addremove-controls).

### Source verification

- Isolated native helper compilation passed on 2026-10-21 (i386 and expected D3D9 exports); output is under `artifacts/research/inventory-grant-source-candidate-20261021`, with no deployment to a game install.
- Three focused `GizmoInventoryProtocolTests` passed: exact framing/eight-item allowlist, distinct removal operation, and response identity/hash/framing rejection. The Core and Desktop assemblies built successfully as test dependencies.
- `python scripts/research/inventory-native-source-audit.py` passed: saved-module hash, five complete native signatures, x86 thiscall returns, add/remove wrapper targets and hotbar loads, eight table hashes, and Core/native allowlist parity.
- No Pitfall/Gizmo process was launched, no installed game files were changed, and no live usability claim follows from these source checks.

### Item switching progression and PC control chord — 2026-10-21

The user's current save has not reached the point where the game teaches or unlocks item switching. The following sources provide a testable progression lead and control instructions:

- The Speedrun.com "100% for Dummies" guide is explicitly marked outdated, but says item switching becomes available after either obtaining Pickaxes at Mountain Overlook or the Gas Mask at Renegade Headquarters. It also warns that taking a fifth item alone may not unlock switching. Treat this as a progression lead, not a verified PC runtime result.
- The GameFAQs items section describes console behavior: before the Gas Mask, items are assigned automatically to four D-pad directions; after the Gas Mask, hold a D-pad direction to open the item menu and select an item. This is not PC-specific evidence.
- The Speedrun.com PC setup guide says the PC control mapping combines right-stick and D-pad actions; to choose an item, hold the Toggle Item action while pressing the relevant item direction. The local control map lists Toggle Item as KP8 and directions as W/A/S/D.
- The supplied Google search URL is retained as a discovery link only; the search-results page itself is not evidence.

Interpretation: the missing menu in the current early save is consistent with a progression lock, so it is not yet evidence that the KP8+direction chord or Gizmo's grant path is broken. The live grant path has verified ownership and quick-slot masks, but does not currently establish the normal progression unlock. The decoded action-block functions and the candidate "items" action still need a runtime call-site/argument confirmation before Gizmo can safely reproduce that unlock.

Sources:
- [Speedrun.com 100% guide (outdated, reference only)](https://www.speedrun.com/ptle/guides/gdr7o)
- [GameFAQs item controls section (console guide)](https://gamefaqs.gamespot.com/ps2/589540-pitfall-the-lost-expedition/faqs/62102?print=2#section467)
- [Speedrun.com PC setup guide](https://www.speedrun.com/ja-JP/ptle/guides/godzr)
- [Google search query (discovery only)](https://www.google.com/search?q=pitfall%20the%20lost%20expedition%20how%20to%20swap%20items&sclient=gws-wiz-serp)

Accessed 2026-10-21.



### User runtime follow-up — item access after four slots (2026-10-21)

The user confirms that Gizmo can add and remove items. After four items occupy the quick slots, the remaining items cannot be accessed or swapped. The user suspects this is related to Stink Bombs. This is consistent with, but does not prove, the published item-switching progression lead. Confirm whether a normal unlock route has been reached before treating this as a grant-path defect; keep Stink Bomb ownership/equipping as a separate unresolved question.

Simple call-site resolution from the generated PC script index: s58_exit and s58_raftdone each have a single initial ESDString value, items, copy stack[1] immediately before the call, and invoke HarryUnBlockAction(string) (table 6/function 333). This verifies that these two scripts unblock the items action. It does not identify a bit mask, prove the unlock criteria for a save, or provide a safe external call route.

### Inventory HUD position discrepancy — source audit (2026-10-21)

The user reported that the item panel moved back to its old 4:3 position during item actions. A source-only review found that native/d3d9proxy/ui_hud_position.h applies cached-list enqueue/replay transforms to the classified HudInventory group. The prior HUD trace documents the historical cached-replay regression and its correction in docs/RUNTIME-HUD-TRACE.md.

The currently published shim and disposable-game d3d9.dll are byte-identical (SHA-256 5F221FFFD599BA212D7F3F07772D03630AC45715A5C0A82D016947C933D4AA17), and the helper contains the cached-replay installation marker. A stale helper is therefore unlikely to explain the new report, but the hash does not prove which draw path produced the panel the user saw. It remains unknown whether the moving panel is the covered quick-slot HudInventory group or a separate expanded item-switch overlay.

Before changing HUD positioning, capture gizmo86-d3d9.log during an item grant and while opening the item menu with hud_position=modern. Identify the recorded HUD group and whether the cached replay hook runs. Keep the item-switch progression question separate: this save has not reached a confirmed natural unlock route. This audit was read-only; no game was launched and no files/settings were changed during the investigation.

### Manual item-switch action at game start — source audit (2026-10-21)

Decoded PC scripts s58_exit and s58_raftdone each make a simple call to HarryUnBlockAction(items). This confirms that the game has script paths that enable the item action. It does not establish that either script is safe to run at startup, that unblocking alone satisfies every wheel/progression condition, or that Gizmo has a safe VM-call route.

Do not replay either full script or call the VM entry directly. The interpreter ABI and result/effect path are not exposed to the current helper, and these scripts can perform additional game behavior. The safe next step is to capture a natural unlock on a disposable save, identify the exact action and associated state changes, then look for a narrowly scoped game-thread route. Until then, manual startup unlock remains research-only.