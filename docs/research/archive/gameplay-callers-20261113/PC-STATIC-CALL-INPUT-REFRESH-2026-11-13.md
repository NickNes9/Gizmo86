# PC script call-input refresh

Date: 2026-11-13  
Scope: read-only PC script data; no gameplay or memory changes.

## Result

Rebuilt the schema-19 asset/function lookup from the installed PC game data and the current bounded `GameScriptDisassembler.AnalyzeCallArguments` pass. The scan decoded all 3,584 entries in `scripts.arc` with zero script decode issues. The regenerated caller index contains 1,431 grouped references covering 3,172 call instructions across 31 selected functions. The analyzer resolves typed inputs at 853 of those calls.

The regenerated grouped CSV was compared field by field with the existing 1,431-row caller index, including category, table/function ID, signature, static inputs, script name, stored CRC, call count, and instruction offsets. Every row matched; there were zero old-only or new-only rows. This reproduces the existing static-input annotations and closes the prior missing-lookup provenance gap.

## Useful source leads

| Function | Static inputs resolved | What the scripts encode |
|---|---:|---|
| `HarryBlockAction(string)` | 7 / 18 calls | `items`, `strike`, `superrun`, `raft`, and one level-prefetch message |
| `HarryUnBlockAction(string)` | 10 / 15 calls | `items`, `view`, and `all` |
| `HarryQueueInventoryItem(string)` | 16 / 24 calls | `empty`, `none`, `items`, `pickaxe`, `raft`, `sling` |
| `HarryTogglePowerGloves(int)` | 5 / 9 calls | Both integer values, `0` and `1`, in named story scripts |
| `LoadLevel(resource)` | 110 / 133 calls | Resource CRC arguments for an offline transition graph |
| `SetMapIconState(string, int)` | 74 / 264 calls | Level-qualified marker keys and `0`/`1` values |
| `SetMapConnectionState(string, int)` | 36 / 125 calls | Connection keys and state values |
| `SetInstanceVisible(resource, int)` | 4 / 12 calls | Resource-specific visibility calls |
| `SetInstanceCollidable(resource, int)` | 7 / 34 calls | Resource-specific collision calls |
| `SetInstanceUpdate(resource, int)` | 34 / 103 calls | Resource-specific update calls |

The exact call rows and unresolved calls remain available in the searchable Developer Tools caller index. These counts are script references, not runtime frequency. Dynamic or branch-disagreeing inputs remain blank rather than guessed.

## Inventory resource arguments matched to PC item hashes

Comparing the resolved `HarryAddInventoryItem(resource)` arguments with the preserved PC Randomizer item-hash catalog yields exact static matches:

| Script entry | Resource argument | Matching item hash | Call count |
|---|---:|---|---:|
| `a03b-get_canteen` | `E51C8F72` | Canteen | 1 |
| `a53-cinematic_sling_off` | `915AA574` | Sling | 1 |
| `a63-nicole_rescued` | `04ADF9C7` | Torch | 1 |
| `c53_cinematic_nicole_gives_ice_picks_end` | `C024157C` | Pickaxes | 1 |
| `gym` | `915AA574` | Sling | 9 |
| `s58-cinematic_save_mole_end` | `9608A818` | TNT | 1 |

This is a cross-reference between static bytecode resource arguments and the item identifiers in DaveUltra's PC Randomizer [`InventoryItem.inl`](https://github.com/DaveUltra/ptle/blob/main/Mods/PTLE_Mods/src/Randomizer/rando/InventoryItem.inl), corroborated by [`item_rando.cpp`](https://github.com/DaveUltra/ptle/blob/main/Mods/PTLE_Mods/src/Randomizer/rando/item_rando.cpp). It does not establish that any call site ran or prove the full in-game effect. The arguments `BF39E6F4` (`m05_getpogo`), `4903D628` (`s57-raft_get`), and `07BC40E8` (`b05-meet the chief`) do not match the known item-hash catalog; their item meanings remain unresolved. The Developer Tools caller browser labels exact matches to this source-mapped catalog and leaves non-matches unlabeled.

The same comparison identifies `915AA574` as the static argument in `a53-cinematic_empty_sling_on` and in ten grouped calls from `harry_remove_all`. `A2884422` in `a02` does not match the known item list. These labels describe only decoded call arguments; no behavior is inferred from a script's name.

## Provenance

- Installed `scripts.arc` SHA-256: `ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61`.
- Regenerated schema-19 lookup SHA-256: `8d498ef0980d659f2a876056a4da62de45b323d325675041731e46e332fa1841`.
- Bounded analyzer source SHA-256: `d1b9f97b81c0cde59e2655a674e9a32ff182a95bcce11bc49cdadae8797a437c`.
- Function-table SHA-256: `77ba6042632dd7b697680b0bad91f9ccc3e86cf9805253c577264f403b5a38c9`.
- Refreshed grouped CSV and manifest: [`docs/data/pc-gameplay-function-callers.csv`](data/pc-gameplay-function-callers.csv) and [`docs/data/pc-gameplay-function-callers.manifest.json`](data/pc-gameplay-function-callers.manifest.json).
- Rebuilt lookup: [`artifacts/research/static-input-refresh-20261113/asset-function-lookup.json`](../artifacts/research/static-input-refresh-20261113/asset-function-lookup.json).

The function names and signatures come from the embedded PC function table, whose upstream provenance is documented in [script format notes](formats/scripts.md). The new scan used the installed PC archive read-only. It did not execute a VM function, modify memory, prove which script branches run in a live level, establish all argument semantics, or create a safe external call route. Runtime gates and behavior still need separate confirmation.
