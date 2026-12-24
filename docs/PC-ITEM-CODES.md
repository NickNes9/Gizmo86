# PC item identifiers and game-script grants

Prepared 2026-10-20 from the local PC archive/function index, the PC AutoSplitter source, and named runtime captures. The Canteen, Sling, and Torch bytes independently changed from 0 to 1 when the user collected each item naturally, confirming those three PC ownership flags. The other five offsets are in the same source list and are likely consistent, but their pickups have not been captured. The user tested direct item Set/Clear writes and reports that none made the items usable. Gizmo retains these bytes as read-only diagnostics; its new Add/Remove controls invoke Pitfall's own inventory routines instead.

## Keep identifier types separate

- Cheat sequences set cheat flags; they do not prove inventory ownership.
- Script VM functions run inside Pitfall's event interpreter. Their table IDs are not safe external function addresses.
- Archive CRCs identify stored assets/resources; they are not ownership booleans or PC memory addresses.
- Archive CRCs, community PC module offsets, and Dolphin/Wii absolute addresses are distinct identifiers and must not be interchanged.

## Decoded inventory functions

The local decoded table lists these table 6 functions:

| Index | Function | Signature meaning |
|---:|---|---|
| 87 | HarryIsInInventory(resource) | Query inventory membership |
| 88 | HarryAddInventoryItem(resource) | Add an item resource |
| 89 | HarryRemoveInventoryItem(resource) | Remove an item resource |
| 69 | HarryQueueInventoryItem(string) | Queue an inventory notification |
| 284 | HarrySetQuickItem(int, resource) | Assign a quick-item slot |

Function table hash: 77ba6042632dd7b697680b0bad91f9ccc3e86cf9805253c577264f403b5a38c9. Names/signatures are from the decoded community function table. Calls appearing in game scripts do not prove an external Gizmo grant interface.

### Game-owned item grant hook

The preserved PC mod source intercepts the script grant call at `0x4E9E51` and the natural pickup route at `0x598036`, both through `_CollectItem_custom`. That wrapper receives the game object and item hash, invokes the mod event, then calls the original game `CollectItem(self, itemHash)` when the event is not cancelled. This is direct evidence that grants flow through a game-owned routine on the game thread. The 2026-10-21 source audit below resolves the hotbar `self`, eight original hashes, and the native removal route from the saved unpacked image. The guarded game-thread request now exposes those eight rows plus the 2026-10-24 Stink Bomb candidate as a ninth Add/Remove option; gameplay usability remains pending. Direct ownership-byte controls stay removed.

## All decoded inventory-add call sites

The index contains 13 scripts with 21 HarryAddInventoryItem calls: twelve single-call scripts and nine calls in gym. Test every reachable call through normal gameplay; keep each call site separate in the session record.

| Script / event | Script CRC | Calls | Static note |
|---|---:|---:|---|
| a63-nicole_rescued | 0B34C1F1 | 1 | Also sets a quick item and queues a notification |
| m05_getpogo | 0C32FA74 | 1 | Leech reward script references PogoStilt key 6F197892. The PC inventory lookup has no descriptor for it. See [PogoStilt research](PC-POGOSTILT-RESEARCH.md). |
| a53-cinematic_sling_off | 0F3A432F | 1 | Item argument unresolved |
| s57-save leech | 1CD3886E | 1 | Item argument unresolved |
| b05_cinematic01_end_script | 4960331C | 1 | Also checks inventory, sets a quick item, and queues a notification |
| a53-end nicole death movie | 7211CD81 | 1 | Item argument unresolved |
| c53_cinematic_nicole_gives_ice_picks_end | 7D2E6890 | 1 | Name suggests Ice Picks; runtime item unconfirmed |
| s57-raft_get | A8971E3B | 1 | Name suggests Raft; runtime item unconfirmed |
| m05_cinematic_bittenbinder_gives_sling_end01 | B1552542 | 1 | Also sets a quick item; item argument unresolved |
| a03b-get_canteen | B8AB6C89 | 1 | Resource E51C8F72 matches the Canteen archive entry; also sets a quick item |
| b05-meet the chief | DC9D44DD | 1 | Also sets a quick item; item argument unresolved |
| gym | E9809967 | 9 | Nine consecutive grants; useful broad coverage if normally reachable |
| s58-cinematic_save_mole_end | EADDDA76 | 1 | Item argument unresolved |

Script names are leads, not proof. The canteen is the only direct script-argument-to-archive match established so far. Other arguments need runtime confirmation or complete stack evaluation.

## Named PC archive resources

These stored CRCs identify named model/archive entries, not confirmed inventory state values:

| Entry | Stored CRC |
|---|---:|
| Canteen | E51C8F72 |
| GasMask | CFC909C3 |
| Shield | EE6B156E |
| torch | 04ADF9C7 |
| raft | FB3D82AC |
| TNT | 9608A818 |
| IcePick | DB3C7D1C |
| StinkBomb | 2086ED70 |

The archive CRC above is not the runtime inventory key. The preserved PC Randomizer item list separately labels candidate Stink Bomb inventory hash `0x55A51DAB`; the matching ninth table row's owned field is RVA `0x4EEC84`. Gizmo has a guarded Add/Remove candidate for this row. The native lookup routine checks the Stink Bomb gate at RVA `0x50DA22`; the candidate helper synchronizes it with row ownership instead of requiring a separate toggle. Runtime ownership, wheel selection, and use still need confirmation. Source: [DaveUltra/ptle Randomizer item list](https://github.com/DaveUltra/ptle/blob/main/Mods/PTLE_Mods/src/Randomizer/rando/item_rando.cpp).

Sling has separate entries (weapons_sling, icon_Sling, slingphysics); none is selected as the inventory resource without a runtime match. StinkBomb is not yet linked to a decoded script `HarryAddInventoryItem` argument; the ninth-row candidate above comes from the preserved PC Randomizer item list and the unpacked inventory table, not from that script catalog.

## Cheats and candidate PC fields

| Cheat | In-game sequence | Current evidence |
|---|---|---|
| Stink Bombs | E, KP8+A, Space, Z, Ctrl, Space, KP8+W, Space | User saw no effect after Gizmo toggle or manual entry, although the cheat flag reached 1 |
| Bottomless Canteen | E, KP8+A, Ctrl, Z, KP8+S, Ctrl, Space, Ctrl, Z | User reported it works |

The helper's separate cheat bytes are Stink Bombs RVA 0x0050DA22, Bottomless Canteen RVA 0x0050DA23, and Hyperpunch RVA 0x0050DA24. They are cheat/lookup flags, not item grants. Manual Hyperpunch worked while its direct Gizmo toggle did not. **Historical status (before 2026-10-24):** a separate Stink Bomb ownership field had not been identified. The later candidate maps row 8 at RVA `0x4EEC84`; the helper treats `0x50DA22` as an internal lookup gate synchronized with that row. This mapping and live usability remain pending acceptance.

The PC AutoSplitter reads the following module offsets as item booleans. The first three are independently confirmed by named natural-pickup captures; the remaining five share the same source and are likely consistent, pending pickup captures. **Historical implementation note:** Gizmo's earlier direct set/clear controls for these observed bytes were removed because they did not reproduce game-owned acquisition/equipment behavior. The current Add/Remove path uses the game-owned inventory methods and verifies ownership and quick-slot readback. These PC offsets are not the Dolphin addresses shown in the 2026-10-20 memory-engine screenshot.

| PC item | Module offset | Evidence |
|---|---:|---|
| Canteen | +0x4EEC68 | Natural pickup changed 0→1 |
| Sling / Slingshot | +0x4EEBA4 | Natural pickup changed 0→1 |
| Torch | +0x4EEBC0 | Natural pickup changed 0→1 |
| Shield | +0x4EEC14 | Same PC source list; likely correct, pickup not captured |
| Raft | +0x4EEC30 | Same PC source list; likely correct, pickup not captured |
| Gas Mask | +0x4EEC4C | Same PC source list; likely correct, pickup not captured |
| Pickaxes | +0x4EEBDC | Same PC source list; likely correct, pickup not captured |
| TNT | +0x4EEBF8 | Same PC source list; likely correct, pickup not captured |

## PC idol count

The PC AutoSplitter resolves the idol byte through module RVA `0x5170A0`, then pointer offsets `0x5C → 0x00 → 0x18`, and final byte offset `0x39C`. The source warns that this count changes during cinematics and loading, is reset/re-added on loads, and that the pointer can move on death; its notes also call out Shaman purchase/death behavior. The close named captures read 1 after `grab idol` and 6 after `grab gold idol`, matching +1 and +5. Later counts are not isolated from intervening gameplay. The user reports that Smash Strike cost 10 idols and was unlocked by that purchase; Rising Strike was unlocked earlier, before Sling. These purchase outcomes are user-observed, without paired before/after memory captures.

Gizmo now has explicit Read and Set controls for this byte (0–255). It rereads the pointer chain across two samples before a write, checks the pointer again before writing, and verifies readback; if the pointer moves, it stops instead of writing through a stale address. The editor has not yet been tested live. Use it only in stable gameplay, away from loads, deaths, cinematics, and purchase confirmations.

The current/max health-canteen pointer is a separate address family.

The user reports that setting the count to 18 changed the stored value, but the in-game counter stayed stale until a Shaman purchase. After collecting only two idols naturally, the user bought Breakdance for 10 idols and the displayed balance became 8. This is a live user observation, not a paired memory capture; immediate HUD refresh remains unresolved. The decoded setter/increment functions and separate HUD objects are recorded in [idol HUD refresh research](RUNTIME-IDOL-HUD-REFRESH.md).

## Shaman Shop purchase catalog

This catalog follows the user's supplied [Pitfall Wiki game and gear page](https://pitfall.fandom.com/wiki/Pitfall:_The_Lost_Expedition#Gear). It separates learned moves from upgrades and map information; only the six learned moves below have source-mapped player flags in the preserved PC mod layout.

| Purchase | Idol cost | Effect / source |
|---|---:|---|
| Extra Health | 2, 4, 8, 16, 32 | Adds one health point per purchase; cost rises each time |
| Canteen Max | 1–5 | Adds one canteen cube per purchase |
| Smash Strike | 10 | Learned heroic move |
| Super Sling | 10 | Stronger sling hits on some targets |
| Breakdance | 10 | Learned heroic move |
| Jungle Notes | 9 | Reveals Heart of the Jungle map information |
| Native Notes | 7 | Reveals Native Territory map information |
| Cavern Notes | 7 | Reveals Lost Caverns map information |
| Mountain Notes | 8 | Reveals Mountains map information |

The world-map progress groups use the game's four note areas: A / Heart of the Jungle, B / Native Territory, C / Lost Caverns, and S / Mountains. The Pitfall overview describes Native Notes as Native Territory; the dedicated Native Notes page has a contradictory Heart of the Jungle sentence, so the overview and the checked-in catalog mapping are followed.
| Mystery Item | 0 | Unlocks the Pitfall Atari game in Punchua Shrine |
| Rising Strike | Story reward | Handbook page from Bittenbinder |
| Heroic Dash | Story reward | Handbook page from Quickclaw at Flooded Courtyard |
| Heroic Dive | Story reward | Handbook page from Hubert Leech at Turtle Monument |

## PC player move unlocks

The decoded `ScriptTables.json` lists `IsHarryRisingStrike()` and the `HarryBlockAction` / `HarryUnBlockAction` calls. The preserved PC mod source `EIHarry.h` (local research archive, not included) declares six learned-move integer fields in this order: Rising Strike, Super Sling, Breakdance, Heroic Dash, Heroic Dive, Smash Strike. The existing source assertions and player layout anchor these fields at the offsets below. The source uses 32-bit integers set to `0` / `1`.

| Learned move | Player-object offset | Evidence / acquisition |
|---|---:|---|
| Rising Strike | `+0x1904` | `EIHarry::m_risingStrike`; Bittenbinder handbook page |
| Super Sling | `+0x190C` | `EIHarry::m_superSling`; Shaman purchase, 10 idols |
| Breakdance | `+0x1914` | `EIHarry::m_breakdance`; Shaman purchase, 10 idols |
| Heroic Dash | `+0x191C` | `EIHarry::m_heroicDash`; Quickclaw handbook page |
| Heroic Dive | `+0x1924` | `EIHarry::m_heroicDive`; Hubert Leech handbook page |
| Smash Strike | `+0x192C` | `EIHarry::m_smashStrike`; Shaman purchase, 10 idols |

The player root is `PITFALL.exe + 0x517034` → player pointer. Gizmo validates the supported executable fingerprint and initialized gameplay state, resolves the player pointer twice, checks the player vtable and item-hotbar pointer at `+0x93C`, accepts only `0` / `1`, verifies each write, and restores the old field if readback fails while the player pointer remains stable. The user confirms the Rising Strike and Smash Strike toggles work in-game. Super Sling, Breakdance, Heroic Dash, and Heroic Dive are now wired to source-mapped fields and await a gameplay test.

Ordinary Dash/Run availability is a separate movement action gate. A user-provided action-bitfield excerpt assigns Dash to bit 4, but its platform and correspondence to PC runtime memory are unverified. It is not a seventh learned-move field in this EIHarry list. Heroic Dash is the handbook unlockable. The header also declares the m_powerGloves field at derived offset +0x19B4, a separate script-controlled state outside the six handbook abilities; its gameplay effect is not yet verified for Gizmo.

The six handbook-move toggles change learned-move flags; they do not perform Shaman purchases or change the idol count. The user identifies Power Gloves as Super Harry mode, which lets him punch pillars and send them flying in the final boss fight. The preserved EIHarry.h declares `m_powerGloves` at derived player offset `+0x19B4`, and `HarryTogglePowerGloves(int)` appears in story scripts.

The saved `LAUNCH`, `CAN CROUCH - GAME START`, and later item/skill captures show the raw DWORD `0xCDCDCD00` at `player + 0x19B4`. The preserved `EIHarry.h` declares `m_powerGloves` as a 32-bit `int`, so the earlier byte-only control could leave the upper three bytes at the allocator fill pattern and fail to represent a valid integer flag. The updated Gizmo build reads/writes the full DWORD, accepts only the observed `0xCDCDCD00` sentinel as the off state, verifies the complete write, and can restore the exact prior value if readback fails. This is source and build verified; the live toggle and pillar-punch effect still need a gameplay test.

The generated caller index reports `HarryTogglePowerGloves(1)` in `a02-scene_74_turnongloves`, and `HarryTogglePowerGloves(0)` in `a02-scene_74_startscript` and `a62-turn_off_powergloves`. Those per-call labels are provisional because their annotated lookup source is missing from the checkout. If reproduced, the script names would support `1 = on`, `0 = off`; this remains a static inference and does not replace the live transition/pillar-punch check.

The user thinks Fast Runner is Dash. The decoded a03-fast_runner_init_override script assigns an animation through SetMoveAnim, consistent with an animation alias rather than a separate learned flag. Heroic Dash remains listed as a handbook move. Ordinary Dash/Run is a separate availability question; bit 4 is only a platform-unverified lead, not a confirmed PC address or mask.

See the [test plan](TEST-SESSION-PLAN.md#c4-idol-collection-and-shaman-purchases).

## Next-run method

1. Read the six move flags in stable gameplay; the Rising Strike and Smash Strike toggles are already user-confirmed.
2. Test Super Sling, Breakdance, Heroic Dash, Heroic Dive, and Super Harry one at a time. Confirm the action works and the idol count does not change.
3. Check the idol count editor in stable gameplay, compare the raw read and displayed counter immediately after setting, then compare both after one Shaman purchase. A separate HUD refresh path may be needed.
4. Do not use direct item-flag writes as grants. Follow the `CollectItem` hook and identify a safe game-thread queue plus each item resource hash, quick-slot assignment, and notification behavior.
5. Keep `HarrySetQuickItem`, `HarryQueueInventoryItem`, and `HarryIsInInventory` effects separate from the ownership-byte readout.

## Provenance

The local index was generated 2026-10-20 from <local-path> - TLE/Game/data and reports zero script decode issues. scripts.arc SHA-256: ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61. models.arc SHA-256: f6c29545001decb78b051de6b576524071c465718139d8b995a4b01198a1d963. The PC ownership offsets are cross-referenced against [Avasam's Pitfall TLE AutoSplitter source](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl); this supports reading them as booleans, not runtime proof that direct writes fully grant usable items.

Related records: [PC cheat catalog](U07-CHEAT-CATALOG.md), [PC candidate memory table](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md), [U08 memory analysis](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), and [live cheat writer](../src/Gizmo86.Desktop/PcLaunchCheatService.cs).
## GitHub cross-check

The remote main branch was checked against the local findings. It contains the same PC cheat sequences, the same candidate memory offsets with an explicit executable-fingerprint caveat, and the same distinction between cheat flags and inventory state. GitHub code search returned no indexed matches, so the relevant docs and source were checked directly.

- [PC cheat catalog on GitHub](https://github.com/NickNes9/Gizmo86/blob/main/docs/U07-CHEAT-CATALOG.md)
- [PC candidate memory table on GitHub](https://github.com/NickNes9/Gizmo86/blob/main/docs/RUNTIME-U07-CHEATS-CHARACTER-SWAP.md)
- [U08 cheat memory analysis on GitHub](https://github.com/NickNes9/Gizmo86/blob/main/docs/RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md)
- [PC live cheat writer on GitHub](https://github.com/NickNes9/Gizmo86/blob/main/src/Gizmo86.Desktop/PcLaunchCheatService.cs)

The remote main branch does not contain the local runtime session plan, so the new all-grant checklist is recorded in this working copy.

## Runtime ownership statistics — 2026-11-24

The Statistics observer reads the nine ownership fields as diagnostics, but only emits named
`ItemAcquired` / `ItemRemoved` events for the eight original source-mapped rows. Stink Bomb's
ninth row remains excluded from those named statistics: its `+0x4EEC84` ownership field is a
source-derived candidate and has not been confirmed by a natural PC pickup capture. If that row
does not read as a boolean, Gizmo leaves only Stink Bomb unknown and still accepts the eight
source-mapped values. A change to that byte must not be presented as a confirmed Stink Bomb pickup
or removal until evidence exists. Inventory event timing is sampled rather than hooked, so a brief
change between reads can be missed; ownership changes are reported without guessing their cause.

## Eight-item hash and native method mapping — 2026-10-21 source audit

The archived PC Randomizer provides the complete hash catalog in `InventoryItem.inl`, corroborated by the item array in `item_rando.cpp`. These hashes are native/script item identifiers, distinct from a model resource CRC even where a name happens to coincide.

| Item | Item hash | ItemStruct index |
|---|---:|---:|
| Canteen | `E51C8F72` | 7 |
| Sling | `915AA574` | 0 |
| Torch | `04ADF9C7` | 1 |
| Shield | `EE6B156E` | 4 |
| Gas Mask | `CFC909C3` | 6 |
| Raft | `FB3D82AC` | 5 |
| Pickaxes | `C024157C` | 2 |
| TNT | `9608A818` | 3 |

The saved unpacked module proves script wrapper Add VA `0x4E9E00` → native `0x506170` and Remove VA `0x4E9E60` → native `0x5061B0`, using `[global Harry pointer + 0x93C]` as the hotbar `this` pointer. Add also registers save state and assigns the first empty quick slot; Remove clears matching quick slots and the held item before disabling save state. See [U06 candidate and exact provenance](RUNTIME-U06-INVENTORY.md#source-only-native-inventory-candidate--2026-10-21). The isolated queued source implementation has not been run in the game and is not yet a confirmed live grant/removal feature.

### Power Gloves native byte correction (RC192 follow-up)

The archived R00B image's setter at `0x4C0230` writes a byte to player +`0x19B4`, and consumers at `0x4B4349` and `0x4B8E2C` read a byte. This overrides the earlier inference from the header declaration: the app now reads and writes only the native byte, preserving adjacent data. The flag alone does not prove the Supai visual overlay is loaded. Overlay resource binding and the story transition still require live verification.

### Super Harry overlay binding follow-up

The archived retail constructor at 0x4ACFBF checks whether C51DB329 is registered before initializing the Power Gloves render object at player +0x19B4. Its native setter at 0x4EBC00 owns the model reference at object +0x50. The native draw path at 0x4B4349 checks the enable byte and calls the existing object renderer.

The helper now attempts the same native binding when the enable byte is already set, the object has no model, the registered resource is available, and the stock Harry model and 76-bone rig match. It leaves existing bindings and the ability flag alone. Binding and appearance in Supai remain unverified in a live game. Other rigs and unregistered resources remain unsupported.

Infinite oxygen remains unavailable pending the breath-only validation described in RUNTIME-OXYGEN-AND-BREATH-CONTROL.md.
