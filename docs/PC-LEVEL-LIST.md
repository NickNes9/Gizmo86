# PC level list

See the [PC entrance and exit atlas](PC-ENTRANCE-EXIT-ATLAS.md) for the per-level route inventory and start-marker evidence.

**Source:** `D:\Games\Pitfall - TLE\Game\data\levels.arc` — 12,783,280 bytes, SHA-256 `78739192C1D284BE8788135481A1EDBA345BF23DC65E00C70CAD4398423A71EA`.
**Inventory checked:** 2026-10-22 using the existing read-only ARC listing command. Entry names and order match the preserved `PC\levels\files.list` manifest exactly (90/90).

## What is in the archive

The PC install stores level resources in `levels.arc`; it does not have a separate loose level folder. The names below are archive entry IDs, often short codes, rather than readable level titles. The `Dee`, `Geb`, and `smo` folders beside the archives are media streams, not level directories.

Of the 90 entries, 28 names look like developer/test maps (`0-…` or `0jacobm`), two look like save/test helpers (`save_a3`, `save_warp_b_master`), and `gym` looks like a training/special area. These are filename-based leads only: loadability, intended purpose, and whether the developer-named maps are hidden playable levels have not been verified in-game. The remaining 59 entries use short level-resource codes.

## Complete `levels.arc` entry list

| # | Internal entry | Offset | Size (bytes) | Classification |
|---:|---|---:|---:|---|
| 1 | `a01` | 4 | 159,704 | Short-code level resource |
| 2 | `b01` | 159,708 | 144,369 | Short-code level resource |
| 3 | `c01` | 304,077 | 119,059 | Short-code level resource |
| 4 | `0-jason` | 423,136 | 126,943 | Likely developer/test entry (filename clue) |
| 5 | `b05` | 550,079 | 257,967 | Short-code level resource |
| 6 | `a05` | 808,046 | 147,380 | Short-code level resource |
| 7 | `s19` | 955,426 | 126,106 | Short-code level resource |
| 8 | `m01` | 1,081,532 | 128,766 | Short-code level resource |
| 9 | `o01` | 1,210,298 | 14,794 | Short-code level resource |
| 10 | `a50` | 1,225,092 | 299,929 | Short-code level resource |
| 11 | `b09` | 1,525,021 | 201,298 | Short-code level resource |
| 12 | `0-sneath` | 1,726,319 | 6,147 | Likely developer/test entry (filename clue) |
| 13 | `o05` | 1,732,466 | 55,826 | Short-code level resource |
| 14 | `c09` | 1,788,292 | 288,137 | Short-code level resource |
| 15 | `m05` | 2,076,429 | 206,365 | Short-code level resource |
| 16 | `s50` | 2,282,794 | 101,817 | Short-code level resource |
| 17 | `s01a` | 2,384,611 | 281,973 | Short-code level resource |
| 18 | `s58` | 2,666,584 | 124,661 | Short-code level resource |
| 19 | `b15` | 2,791,245 | 328,739 | Short-code level resource |
| 20 | `s01` | 3,119,984 | 174,813 | Short-code level resource |
| 21 | `b60` | 3,294,797 | 217,221 | Short-code level resource |
| 22 | `0-andy` | 3,512,018 | 25,050 | Likely developer/test entry (filename clue) |
| 23 | `0-brad` | 3,537,068 | 218,181 | Likely developer/test entry (filename clue) |
| 24 | `a202` | 3,755,249 | 510,577 | Short-code level resource |
| 25 | `a70` | 4,265,826 | 112,524 | Short-code level resource |
| 26 | `b70` | 4,378,350 | 63,987 | Short-code level resource |
| 27 | `0-karl` | 4,442,337 | 4,524 | Likely developer/test entry (filename clue) |
| 28 | `0-stan` | 4,446,861 | 1,295 | Likely developer/test entry (filename clue) |
| 29 | `s60` | 4,448,156 | 138,626 | Short-code level resource |
| 30 | `0-justin` | 4,586,782 | 431,169 | Likely developer/test entry (filename clue) |
| 31 | `0-evan` | 5,017,951 | 14,141 | Likely developer/test entry (filename clue) |
| 32 | `a03b` | 5,032,092 | 293,239 | Short-code level resource |
| 33 | `c01a` | 5,325,331 | 168,929 | Short-code level resource |
| 34 | `0-bunn` | 5,494,260 | 2,272 | Likely developer/test entry (filename clue) |
| 35 | `a02b` | 5,496,532 | 27,665 | Short-code level resource |
| 36 | `s58b` | 5,524,197 | 84,764 | Short-code level resource |
| 37 | `0-richard` | 5,608,961 | 7,223 | Likely developer/test entry (filename clue) |
| 38 | `save_a3` | 5,616,184 | 77,950 | Save/test helper candidate |
| 39 | `s51` | 5,694,134 | 181,816 | Short-code level resource |
| 40 | `a14` | 5,875,950 | 236,558 | Short-code level resource |
| 41 | `0-tom` | 6,112,508 | 855 | Likely developer/test entry (filename clue) |
| 42 | `0-jamey` | 6,113,363 | 8,678 | Likely developer/test entry (filename clue) |
| 43 | `s04` | 6,122,041 | 182,833 | Short-code level resource |
| 44 | `a04` | 6,304,874 | 221,926 | Short-code level resource |
| 45 | `0-joe` | 6,526,800 | 35,721 | Likely developer/test entry (filename clue) |
| 46 | `b04` | 6,562,521 | 311,085 | Short-code level resource |
| 47 | `0-sound` | 6,873,606 | 3,668 | Likely developer/test entry (filename clue) |
| 48 | `s14` | 6,877,274 | 156,313 | Short-code level resource |
| 49 | `o04` | 7,033,587 | 209,474 | Short-code level resource |
| 50 | `a55` | 7,243,061 | 239,276 | Short-code level resource |
| 51 | `s06` | 7,482,337 | 132,827 | Short-code level resource |
| 52 | `s57` | 7,615,164 | 181,234 | Short-code level resource |
| 53 | `0-ryan` | 7,796,398 | 64,379 | Likely developer/test entry (filename clue) |
| 54 | `c53` | 7,860,777 | 129,040 | Short-code level resource |
| 55 | `o02` | 7,989,817 | 41,047 | Short-code level resource |
| 56 | `a53` | 8,030,864 | 147,739 | Short-code level resource |
| 57 | `a02` | 8,178,603 | 211,448 | Short-code level resource |
| 58 | `c02` | 8,390,051 | 200,925 | Short-code level resource |
| 59 | `c06` | 8,590,976 | 318,821 | Short-code level resource |
| 60 | `0-lonnie` | 8,909,797 | 9,110 | Likely developer/test entry (filename clue) |
| 61 | `0-lacy` | 8,918,907 | 3,619 | Likely developer/test entry (filename clue) |
| 62 | `a202b` | 8,922,526 | 269,350 | Short-code level resource |
| 63 | `m01a` | 9,191,876 | 44,781 | Short-code level resource |
| 64 | `0jacobm` | 9,236,657 | 28,396 | Likely developer/test entry (filename clue) |
| 65 | `a63` | 9,265,053 | 119,319 | Short-code level resource |
| 66 | `0-geoff` | 9,384,372 | 25,622 | Likely developer/test entry (filename clue) |
| 67 | `b63` | 9,409,994 | 374,745 | Short-code level resource |
| 68 | `0-kreitler` | 9,784,739 | 10,224 | Likely developer/test entry (filename clue) |
| 69 | `0-derek` | 9,794,963 | 147,296 | Likely developer/test entry (filename clue) |
| 70 | `0-michael` | 9,942,259 | 19,484 | Likely developer/test entry (filename clue) |
| 71 | `0-beasties` | 9,961,743 | 4,823 | Likely developer/test entry (filename clue) |
| 72 | `b62` | 9,966,566 | 264,768 | Short-code level resource |
| 73 | `a62` | 10,231,334 | 273,251 | Short-code level resource |
| 74 | `0-alan` | 10,504,585 | 25,658 | Likely developer/test entry (filename clue) |
| 75 | `b52a` | 10,530,243 | 24,091 | Short-code level resource |
| 76 | `a100` | 10,554,334 | 281,522 | Short-code level resource |
| 77 | `0-quentin` | 10,835,856 | 2,924 | Likely developer/test entry (filename clue) |
| 78 | `0-stanbeasts` | 10,838,780 | 6,485 | Likely developer/test entry (filename clue) |
| 79 | `o03` | 10,845,265 | 203,589 | Short-code level resource |
| 80 | `b52` | 11,048,854 | 276,534 | Short-code level resource |
| 81 | `s13` | 11,325,388 | 57,408 | Short-code level resource |
| 82 | `save_warp_b_master` | 11,382,796 | 48,474 | Save/test helper candidate |
| 83 | `gym` | 11,431,270 | 12,302 | Training/special candidate; purpose unverified |
| 84 | `c07` | 11,443,572 | 413,550 | Short-code level resource |
| 85 | `b03` | 11,857,122 | 294,136 | Short-code level resource |
| 86 | `a03` | 12,151,258 | 224,193 | Short-code level resource |
| 87 | `a17` | 12,375,451 | 199,112 | Short-code level resource |
| 88 | `b01a` | 12,574,563 | 165,387 | Short-code level resource |
| 89 | `0-paul` | 12,739,950 | 28,768 | Likely developer/test entry (filename clue) |
| 90 | `0-mike` | 12,768,718 | 12,250 | Likely developer/test entry (filename clue) |

## Developer/test-name candidates

`0-jason`, `0-sneath`, `0-andy`, `0-brad`, `0-karl`, `0-stan`, `0-justin`, `0-evan`, `0-bunn`, `0-richard`, `0-tom`, `0-jamey`, `0-joe`, `0-sound`, `0-ryan`, `0-lonnie`, `0-lacy`, `0jacobm`, `0-geoff`, `0-kreitler`, `0-derek`, `0-michael`, `0-beasties`, `0-alan`, `0-quentin`, `0-stanbeasts`, `0-paul`, `0-mike`

Treat these as likely internal or developer/test resources based on their names. Do not present them as confirmed playable secret levels until a safe level-load test proves that.

## Special entries needing identification

| Entry | Initial classification |
|---|---|
| `save_a3` | Save/test helper candidate; exact role unknown. |
| `save_warp_b_master` | Save/warp test helper candidate; exact role unknown. |
| `gym` | Training or special-area candidate; exact role unknown. |

## Runtime display names

A read-only cross-check on 2026-10-22 found **62 exact archive-ID/name matches**: each listed levels.arc entry has a stored CRC equal to its CurrentLevel CRC in Gizmo's PcLevelNames.cs table. The remaining 28 archive entries have no matching CRC in that table and remain unnamed here.

The graph uses these human-readable names. It also resolves SaveA3 to save_a3 by punctuation-insensitive alias matching, then uses that entry's exact CRC/name match. Warp markers have human labels but no verified destination level; the s58a point remains unresolved.

| levels.arc entry | CurrentLevel CRC | Human-readable level name |
|---|---|---|
| c07 | 0xEA667977 | Abandoned Cavern |
| m01a | 0xABD7CCD8 | Altar of Ages |
| a04 | 0x70EBFCA3 | Altar of Huitaca |
| a62 | 0xCFD2FE10 | Ancient El Dorado (Pusca) |
| s58b | 0x5511C46C | Apu Illapu Shrine |
| a14 | 0x69F0CDE2 | Battered Bridge |
| 0-justin | 0x47508760 | Beta Volcano |
| m05 | 0x0EF63551 | Bittenbinder's Camp |
| b62 | 0xCD944049 | Butterfly Glade |
| s57 | 0x8B372E42 | Cavern Lake |
| a01 | 0x0081082C | Chameleon Temple |
| s06 | 0x8147EA91 | Copacanti Lake |
| a03 | 0xEE8F6900 | Crash Site |
| c09 | 0x0DDE5470 | Crystal Cavern |
| s60 | 0x3E7EE822 | Ekkeko Ice Cavern |
| c02 | 0x9A0C8DF8 | Eyes of Doom |
| a17 | 0xF0F99C58 | Fire-bombed Towers |
| b70 | 0x3A811024 | Flooded Cave |
| b03 | 0xECC9D759 | Flooded Courtyard |
| a53 | 0x93F89D45 | Gates of El Dorado |
| a202 | 0x3292B6C9 | Great Tree |
| a100 | 0xDEDA69BC | Jungle Canyon |
| a55 | 0x7A9B3870 | Jungle Trail |
| o03 | 0xE411440A | KaBOOM! |
| save_a3 | 0x619E1126 | Ladder of Miles |
| a05 | 0x07ECCC35 | Mama-Oullo Tower |
| b01 | 0x02C7B675 | Monkey Temple (Spirit) |
| b01a | 0xF3B4DC8E | Monkey Temple (Harry) |
| c53 | 0x907C492B | Mountain Overlook |
| s58 | 0x1B8833D3 | Mountain Sled Run |
| a63 | 0xB8D5CE86 | Mouth of Inti |
| m01 | 0x099BF148 | Mysterious Temple |
| a50 | 0x0AF1CCFF | Native Jungle |
| b05 | 0x05AA726C | Native Village |
| s50 | 0x1553BBE1 | Penguin Den |
| s01 | 0x1F237F32 | Penguin Temple (Spirit) |
| s01a | 0x1B11EC74 | Penguin Temple (Harry) |
| o04 | 0x7A75D1A9 | Pickaxe Race |
| a03b | 0x4A3E4058 | Plane Cockpit |
| a02b | 0x53257119 | Plane Cutscene |
| a70 | 0x38C7AE7D | Punchau Shrine |
| o02 | 0x9316749C | Raft Bowling |
| b09 | 0x0C1C3E47 | Renegade Fort |
| b15 | 0x1CB1432D | Renegade Headquarters |
| a02 | 0x99885996 | Ruins of El Dorado (Supai) |
| c01 | 0x0305DC42 | Scorpion Temple (Spirit) |
| c01a | 0x4B08BBEB | Scorpion Temple (Harry) |
| s14 | 0x7652BAFC | Spinja Lair |
| a202b | 0xA85A2793 | Statues of Ayar |
| b63 | 0xBA9370DF | St. Claire's Excavation Camp (Day) |
| b04 | 0x72AD42FA | St. Claire's Excavation Camp (Night) |
| save_warp_b_master | 0xE97CB47C | Teleport |
| o05 | 0x0D72E13F | Tuco Shoot |
| b60 | 0x239A2165 | Turtle Monument |
| b52 | 0xE6B9138A | Twin Outposts |
| b52a | 0xDE524DA6 | Twin Outposts (Underwater Cave) |
| c06 | 0x9D6149E1 | Underground Dam |
| s19 | 0x08E3C641 | Valley of the Spirits |
| s04 | 0x6F498BBD | Viracocha Monoliths |
| s13 | 0xE8362F5F | Viracocha Monoliths (Cutscene) |
| o01 | 0x0A1F2526 | Whack-A-Tuco |
| s51 | 0x62548B77 | White Valley |

See the [level-connection graph](ui/level-connections.html) and its [graph-ready CSV](PC-LEVEL-CONNECTIONS.csv).

## Source notes and limits

- Installed level archive: read-only listing of the PC game install; `levels.arc` was not modified or extracted for this inventory. The small QuickData map records were extracted read-only to a temporary directory for string inspection.
- Manifest cross-check: `C:\Users\Nick\Downloads\Sort\PITFALL\99-duplicates-preserved\PC-mirror-of-01\levels\files.list`, 598 bytes and 90 names; names and order equal the installed archive listing.
- Runtime display-name source: `src/Gizmo86.Desktop/ViewModels/PcLevelNames.cs`, the table Gizmo uses for current-level telemetry and speedrun splits.
- Existing reference work records 75 distinct UTF-16 strings (display names and internal labels) in `quickdat.arc` entry `Levels`; the installed entry is 31,324 bytes and was hash-compared against the preserved PC mirror. These strings are not a direct mapping to the 90 short archive IDs. See [external reference comparison](EXTERNAL-REFERENCES.md#1-blupeecounterpitfall-tracker--an-archipelago-item-tracker-pack) and [current-level telemetry](RUNTIME-CURRENTLEVEL-AND-POSITION.md).
- No level was loaded or launched as part of this inventory.

## World-map connection records

Installed source: `quickdat.arc` entry `bookmapconnections` (1,188 bytes; extracted payload SHA-256 `2E9BB922216D64149BBFE279FE44EB68F1A0F1B197015807AA20F9DB8E828313`). The enclosing `quickdat.arc` SHA-256 is `4236F838D27FF3007D76F9D021EB8326E5E8E72660A29AD3A13494F738567EB5`. A byte-string scan found 55 named connection records.

The labels encode paired map points with an `A`, `B`, `C`, or `S` map-set prefix. This table preserves those labels and `-1`/`-2` variants. Exact archive-ID checks ignore letter case but preserve punctuation and underscores; for example, `SaveA3` does not exactly match `save_a3`. The name records provide pairs, not confirmed travel direction, unlock conditions, or proof that crossing each map line performs a level transition. Render them as connected edges without arrows until gameplay traces establish direction.

| Map set | Point A | Point B | Variant | Raw connection label | A exact archive ID (case-insensitive)? | B exact archive ID (case-insensitive)? |
|---|---|---|---:|---|---|---|
| A | `A05` | `SaveA3` | — | `A_A05-SaveA3` | true | false |
| A | `S50` | `SaveA3` | — | `A_S50-SaveA3` | true | false |
| A | `a01` | `a100` | — | `A_a01-a100` | true | true |
| A | `a02` | `a53` | — | `A_a02-a53` | true | true |
| A | `a03` | `a100` | — | `A_a03-a100` | true | true |
| A | `a03` | `a50` | — | `A_a03-a50` | true | true |
| A | `a03` | `a70` | — | `A_a03-a70` | true | true |
| A | `a04` | `a14` | — | `A_a04-a14` | true | true |
| A | `a04` | `a202` | — | `A_a04-a202` | true | true |
| A | `a04` | `a50` | — | `A_a04-a50` | true | true |
| A | `a04` | `a63` | — | `A_a04-a63` | true | true |
| A | `a05` | `a14` | — | `A_a05-a14` | true | true |
| A | `a05` | `a17` | — | `A_a05-a17` | true | true |
| A | `a05` | `a55` | — | `A_a05-a55` | true | true |
| A | `a100` | `c06` | — | `A_a100-c06` | true | true |
| A | `a17` | `a53` | — | `A_a17-a53` | true | true |
| A | `a202` | `a202b` | — | `A_a202-a202b` | true | true |
| A | `a202b` | `m05` | — | `A_a202b-m05` | true | true |
| A | `a55` | `b03` | 1 | `A_a55-b03-1` | true | true |
| A | `a55` | `b03` | 2 | `A_a55-b03-2` | true | true |
| A | `a70` | `a100` | — | `A_a70-a100` | true | true |
| A | `b70` | `m05` | — | `A_b70-m05` | true | true |
| A | `m01` | `m05` | — | `A_m01-m05` | true | true |
| B | `a55` | `b03` | 1 | `B_a55-b03-1` | true | true |
| B | `a55` | `b03` | 2 | `B_a55-b03-2` | true | true |
| B | `b01` | `b03` | — | `B_b01-b03` | true | true |
| B | `b03` | `b04` | — | `B_b03-b04` | true | true |
| B | `b03` | `b52` | — | `B_b03-b52` | true | true |
| B | `b05` | `b60` | — | `B_b05-b60` | true | true |
| B | `b09` | `b15` | — | `B_b09-b15` | true | true |
| B | `b09` | `b62` | — | `B_b09-b62` | true | true |
| B | `b09` | `b70` | — | `B_b09-b70` | true | true |
| B | `b52` | `b60` | — | `B_b52-b60` | true | true |
| B | `b60` | `b62` | — | `B_b60-b62` | true | true |
| B | `b60` | `warpB` | — | `B_b60-warpB` | true | false |
| B | `b70` | `m05` | — | `B_b70-m05` | true | true |
| C | `a100` | `c06` | — | `C_a100-c06` | true | true |
| C | `c01` | `c02` | — | `C_c01-c02` | true | true |
| C | `c02` | `c09` | — | `C_c02-c09` | true | true |
| C | `c02` | `c53` | — | `C_c02-c53` | true | true |
| C | `c06` | `c07` | — | `C_c06-c07` | true | true |
| C | `c06` | `warpC` | — | `C_c06-warpC` | true | false |
| C | `c07` | `c09` | — | `C_c07-c09` | true | true |
| S | `s01` | `s04` | — | `S_s01-s04` | true | true |
| S | `s04` | `s14` | — | `S_s04-s14` | true | true |
| S | `s04` | `s19` | — | `S_s04-s19` | true | true |
| S | `s06` | `s19` | — | `S_s06-s19` | true | true |
| S | `s06` | `s58` | — | `S_s06-s58` | true | true |
| S | `s14` | `s51` | — | `S_s14-s51` | true | true |
| S | `s19` | `s60` | — | `S_s19-s60` | true | true |
| S | `s50` | `s51` | — | `S_s50-s51` | true | true |
| S | `s50` | `saveA3` | — | `S_s50-saveA3` | true | false |
| S | `s51` | `s57` | — | `S_s51-s57` | true | true |
| S | `s51` | `warpS` | — | `S_s51-warpS` | true | false |
| S | `s58` | `s58a` | — | `S_s58-s58a` | true | false |

### Endpoints not matching a level archive entry

These raw endpoint tokens do not exactly match one of the 90 `levels.arc` IDs: s58a, savea3, warpb, warpc, warps. `SaveA3` may relate to `save_a3`; `warpB`, `warpC`, and `warpS` look like map points/warp aliases, and `mapdata` contains corresponding `warp_b.harry`, `warp_c.harry`, and `warp_s.harry` labels. `s58a` is referenced in a connection but is absent from this archive. Keep these as unresolved map-point identifiers.

The graph-ready rows, including raw labels and archive-ID match flags, are in [PC-LEVEL-CONNECTIONS.csv](PC-LEVEL-CONNECTIONS.csv).
