# PC level entrances and exits

Audited all 90 entries in the installed PC `levels.arc`, including developer maps, cutscenes and isolated areas.
The script sweep records 133 LoadLevel calls, 4 StartLevel calls and 148 calls that move Harry to a start instance.
There are 134 directed pairs across the evidence sources and 28 levels with no linked neighbor in those sources.
60 LoadLevel operands match the level catalog. The other 73 remain in the atlas for review.
The picker has a default load entry for each level. 62 use a community previous-area selector and the other 28 use a zero selector as the engine startup candidate.

**Live** means a PC doorway was observed. **Script** means the PC disassembly supplies a catalog-matched load operand. **Lead** means the direction comes from community or player records. Map lines with unknown direction are shown separately. The start-call column counts calls in scripts associated with that level. A start call can be a spawn or repositioning within a level.

The [machine-readable atlas](data/pc-entrance-exit-atlas.json) retains individual script call offsets, known marker operands, raw resource-reference offsets, selector-pattern candidates, community default entrance records, and source evidence.
A raw CRC match does not identify the serialized field, and the VM stack walker can confuse an exit walk target with the destination. Dynamic operands, unparsed trigger volumes, and special arrivals without matching evidence remain unknown. The datasets.arc table was cross-checked for matching resource entries. Its payloads were excluded from trigger analysis.

Sources include the installed PC `levels.arc` and `scripts.arc`, PC book-map data, user-reported connections, the RC9 doorway trace and RC12 manual switch report, and the preserved [DaveUltra PC randomizer source](https://github.com/DaveUltra/ptle), which credits Avasam and creepy koala for the original randomizer. Script table provenance is in [the script format notes](formats/scripts.md).

| PC level | Default selector | Entrance from | Exit to | Other map links | Start calls |
| --- | --- | --- | --- | --- | ---: |
| 0-alan `0-alan` | `0x00000000` | — | — | — | 0 |
| 0-andy `0-andy` | `0x00000000` | — | — | — | 1 |
| 0-beasties `0-beasties` | `0x00000000` | — | — | — | 0 |
| 0-brad `0-brad` | `0x00000000` | — | — | — | 0 |
| 0-bunn `0-bunn` | `0x00000000` | — | — | — | 0 |
| 0-derek `0-derek` | `0x00000000` | — | — | — | 0 |
| 0-evan `0-evan` | `0x00000000` | — | — | — | 1 |
| 0-geoff `0-geoff` | `0x00000000` | — | — | — | 0 |
| 0-jamey `0-jamey` | `0x00000000` | — | — | — | 0 |
| 0-jason `0-jason` | `0x00000000` | — | — | — | 0 |
| 0-joe `0-joe` | `0x00000000` | — | — | — | 0 |
| 0-karl `0-karl` | `0x00000000` | — | — | — | 0 |
| 0-kreitler `0-kreitler` | `0x00000000` | — | — | — | 1 |
| 0-lacy `0-lacy` | `0x00000000` | — | — | — | 0 |
| 0-lonnie `0-lonnie` | `0x00000000` | — | — | — | 0 |
| 0-michael `0-michael` | `0x00000000` | — | — | — | 0 |
| 0-mike `0-mike` | `0x00000000` | — | — | — | 0 |
| 0-paul `0-paul` | `0x00000000` | — | — | — | 0 |
| 0-quentin `0-quentin` | `0x00000000` | — | — | — | 1 |
| 0-richard `0-richard` | `0x00000000` | — | — | — | 0 |
| 0-ryan `0-ryan` | `0x00000000` | — | — | — | 0 |
| 0-sneath `0-sneath` | `0x00000000` | — | — | — | 0 |
| 0-sound `0-sound` | `0x00000000` | — | — | — | 0 |
| 0-stan `0-stan` | `0x00000000` | — | — | — | 0 |
| 0-stanbeasts `0-stanbeasts` | `0x00000000` | — | — | — | 1 |
| 0-tom `0-tom` | `0x00000000` | — | — | — | 0 |
| 0jacobm `0jacobm` | `0x00000000` | — | — | — | 0 |
| Abandoned Cavern `c07` | Underground Dam `0x9D6149E1` | Crystal Cavern (lead), Underground Dam (lead) | Crystal Cavern (lead), Underground Dam (lead) | Crystal Cavern, Underground Dam | 2 |
| Altar of Ages `m01a` | Mysterious Temple `0x099BF148` | Mysterious Temple (script) | Mysterious Temple (script) | — | 2 |
| Altar of Huitaca `a04` | Native Jungle `0x0AF1CCFF` | Battered Bridge (lead), Great Tree (lead), Mouth of Inti (script), Native Jungle (live) | Battered Bridge (lead), Great Tree (live), Mouth of Inti (lead), Native Jungle (live) | Battered Bridge, Great Tree, Mouth of Inti, Native Jungle | 5 |
| Ancient El Dorado (Pusca) `a62` | Ruins of El Dorado (Supai) `0x99885996` | Ruins of El Dorado (Supai) (script) | Gates of El Dorado (script) | — | 0 |
| Apu Illapu Shrine `s58b` | Mountain Sled Run `0x1B8833D3` | Mountain Sled Run (lead) | White Valley (script) | — | 1 |
| Battered Bridge `a14` | Altar of Huitaca `0x70EBFCA3` | Altar of Huitaca (lead), Mama-Oullo Tower (lead) | Altar of Huitaca (lead), Mama-Oullo Tower (lead) | Altar of Huitaca, Mama-Oullo Tower | 2 |
| Beta Volcano `0-justin` | Plane Cutscene `0x53257119` | — | Jungle Canyon (lead), Plane Cockpit (lead) | — | 1 |
| Bittenbinder's Camp `m05` | Statues of Ayar `0xA85A2793` | Flooded Cave (script), Mysterious Temple (script), Statues of Ayar (lead) | Flooded Cave (lead), Mysterious Temple (script), Statues of Ayar (lead) | Flooded Cave, Mysterious Temple, Statues of Ayar | 3 |
| Butterfly Glade `b62` | Turtle Monument `0x239A2165` | Renegade Fort (lead), Turtle Monument (script) | Renegade Fort (lead), Turtle Monument (lead) | Renegade Fort, Turtle Monument | 2 |
| Cavern Lake `s57` | White Valley `0x62548B77` | White Valley (script) | Jungle Canyon (script), White Valley (script) | White Valley | 1 |
| Chameleon Temple `a01` | Jungle Canyon `0xDEDA69BC` | Jungle Canyon (lead) | Jungle Canyon (script) | Jungle Canyon | 1 |
| Copacanti Lake `s06` | Valley of the Spirits `0x08E3C641` | Mountain Sled Run (lead), Valley of the Spirits (lead) | Mountain Sled Run (lead), Valley of the Spirits (lead) | Mountain Sled Run, Valley of the Spirits | 2 |
| Crash Site `a03` | Plane Cutscene `0x53257119` | Jungle Canyon (lead), Plane Cockpit (script), Plane Cutscene (script) | Jungle Canyon (script), Plane Cockpit (script), Punchau Shrine (script) | Jungle Canyon, Native Jungle, Punchau Shrine | 2 |
| Crystal Cavern `c09` | Eyes of Doom `0x9A0C8DF8` | Abandoned Cavern (lead), Eyes of Doom (lead) | Abandoned Cavern (lead), Eyes of Doom (lead) | Abandoned Cavern, Eyes of Doom | 3 |
| Ekkeko Ice Cavern `s60` | Valley of the Spirits `0x08E3C641` | Valley of the Spirits (lead) | Valley of the Spirits (lead) | Valley of the Spirits | 1 |
| Eyes of Doom `c02` | Crystal Cavern `0x0DDE5470` | Crystal Cavern (lead), Mountain Overlook (lead), Scorpion Temple (Harry) (lead) | Crystal Cavern (lead), Mountain Overlook (lead), Scorpion Temple (Harry) (lead), Scorpion Temple (Spirit) (lead) | Crystal Cavern, Mountain Overlook, Scorpion Temple (Spirit) | 3 |
| Fire-bombed Towers `a17` | Mama-Oullo Tower `0x07ECCC35` | Gates of El Dorado (script), Mama-Oullo Tower (lead) | Gates of El Dorado (lead), Mama-Oullo Tower (lead) | Gates of El Dorado, Mama-Oullo Tower | 2 |
| Flooded Cave `b70` | Bittenbinder's Camp `0x0EF63551` | Bittenbinder's Camp (lead), Renegade Fort (script) | Bittenbinder's Camp (script), Renegade Fort (script) | Bittenbinder's Camp, Renegade Fort | 2 |
| Flooded Courtyard `b03` | Jungle Trail `0x7A9B3870` | Jungle Trail (script), Monkey Temple (Harry) (lead), St. Claire's Excavation Camp (Day) (lead), Twin Outposts (lead) | Jungle Trail (lead), Monkey Temple (Harry) (lead), St. Claire's Excavation Camp (Day) (lead), Twin Outposts (lead) | Jungle Trail, Monkey Temple (Harry), Monkey Temple (Spirit), St. Claire's Excavation Camp (Day), St. Claire's Excavation Camp (Night), Twin Outposts | 6 |
| Gates of El Dorado `a53` | Fire-bombed Towers `0xF0F99C58` | Ancient El Dorado (Pusca) (script), Fire-bombed Towers (lead) | Fire-bombed Towers (script), Ruins of El Dorado (Supai) (lead) | Fire-bombed Towers, Ruins of El Dorado (Supai) | 3 |
| Great Tree `a202` | Altar of Huitaca `0x70EBFCA3` | Altar of Huitaca (live), Statues of Ayar (lead) | Altar of Huitaca (lead), Statues of Ayar (script) | Altar of Huitaca, Statues of Ayar | 6 |
| gym `gym` | `0x00000000` | — | — | — | 0 |
| Jungle Canyon `a100` | Crash Site `0xEE8F6900` | Beta Volcano (lead), Cavern Lake (script), Chameleon Temple (script), Crash Site (script), Punchau Shrine (lead), Underground Dam (lead) | Chameleon Temple (lead), Crash Site (lead), Punchau Shrine (lead), Underground Dam (lead) | Chameleon Temple, Crash Site, Punchau Shrine, Underground Dam | 5 |
| Jungle Trail `a55` | Mama-Oullo Tower `0x07ECCC35` | Flooded Courtyard (lead), Mama-Oullo Tower (lead) | Flooded Courtyard (script), Mama-Oullo Tower (lead) | Flooded Courtyard, Mama-Oullo Tower | 3 |
| KaBOOM! `o03` | Native Village `0x05AA726C` | Native Village (lead) | Native Village (lead) | Native Village | 0 |
| Ladder of Miles `save_a3` | Mama-Oullo Tower `0x07ECCC35` | Mama-Oullo Tower (lead), Penguin Den (lead) | Mama-Oullo Tower (lead), Penguin Den (script) | Mama-Oullo Tower, Penguin Den | 2 |
| Mama-Oullo Tower `a05` | Battered Bridge `0x69F0CDE2` | Battered Bridge (lead), Fire-bombed Towers (lead), Jungle Trail (lead), Ladder of Miles (lead) | Battered Bridge (lead), Fire-bombed Towers (lead), Jungle Trail (lead), Ladder of Miles (lead) | Battered Bridge, Fire-bombed Towers, Jungle Trail, Ladder of Miles | 5 |
| Monkey Temple (Harry) `b01a` | Flooded Courtyard `0xECC9D759` | Flooded Courtyard (lead), Monkey Temple (Spirit) (lead) | Flooded Courtyard (lead), Monkey Temple (Spirit) (lead) | Flooded Courtyard | 2 |
| Monkey Temple (Spirit) `b01` | Monkey Temple (Harry) `0xF3B4DC8E` | Monkey Temple (Harry) (lead) | Monkey Temple (Harry) (lead) | Flooded Courtyard | 1 |
| Mountain Overlook `c53` | Eyes of Doom `0x9A0C8DF8` | Eyes of Doom (lead) | Eyes of Doom (lead) | Eyes of Doom | 1 |
| Mountain Sled Run `s58` | Copacanti Lake `0x8147EA91` | Copacanti Lake (lead), White Valley (script) | Apu Illapu Shrine (lead), Copacanti Lake (lead) | Copacanti Lake, Unnamed map point | 3 |
| Mouth of Inti `a63` | Altar of Huitaca `0x70EBFCA3` | Altar of Huitaca (lead) | Altar of Huitaca (script) | Altar of Huitaca | 3 |
| Mysterious Temple `m01` | Bittenbinder's Camp `0x0EF63551` | Altar of Ages (script), Bittenbinder's Camp (script) | Altar of Ages (script), Bittenbinder's Camp (script) | Bittenbinder's Camp | 2 |
| Native Jungle `a50` | Plane Cockpit `0x4A3E4058` | Altar of Huitaca (live), Plane Cockpit (lead) | Altar of Huitaca (live), Plane Cockpit (lead) | Altar of Huitaca, Crash Site | 2 |
| Native Village `b05` | Twin Outposts `0xE6B9138A` | KaBOOM! (lead), Pickaxe Race (lead), Raft Bowling (lead), Tuco Shoot (lead), Turtle Monument (lead), Whack-A-Tuco (lead) | KaBOOM! (lead), Pickaxe Race (lead), Raft Bowling (lead), Tuco Shoot (lead), Turtle Monument (lead), Whack-A-Tuco (lead) | KaBOOM!, Pickaxe Race, Raft Bowling, Tuco Shoot, Turtle Monument, Whack-A-Tuco | 2 |
| Penguin Den `s50` | Ladder of Miles `0x619E1126` | Ladder of Miles (script), White Valley (lead) | Ladder of Miles (lead), White Valley (lead) | Ladder of Miles, White Valley | 2 |
| Penguin Temple (Harry) `s01a` | Viracocha Monoliths `0x6F498BBD` | Penguin Temple (Spirit) (script), Viracocha Monoliths (script) | Penguin Temple (Spirit) (lead), Viracocha Monoliths (script) | — | 2 |
| Penguin Temple (Spirit) `s01` | Penguin Temple (Harry) `0x1B11EC74` | Penguin Temple (Harry) (lead), Viracocha Monoliths (lead) | Penguin Temple (Harry) (script) | Viracocha Monoliths | 1 |
| Pickaxe Race `o04` | Native Village `0x05AA726C` | Native Village (lead) | Native Village (lead) | Native Village | 1 |
| Plane Cockpit `a03b` | Punchau Shrine `0x38C7AE7D` | Beta Volcano (lead), Crash Site (script), Native Jungle (lead), Punchau Shrine (lead) | Crash Site (script), Native Jungle (lead), Punchau Shrine (lead) | — | 3 |
| Plane Cutscene `a02b` | Ruins of El Dorado (Supai) `0x99885996` | Ruins of El Dorado (Supai) (lead) | Crash Site (script) | — | 0 |
| Punchau Shrine `a70` | Jungle Canyon `0xDEDA69BC` | Crash Site (script), Jungle Canyon (lead), Plane Cockpit (lead) | Jungle Canyon (lead), Plane Cockpit (lead) | Crash Site, Jungle Canyon | 2 |
| Raft Bowling `o02` | Native Village `0x05AA726C` | Native Village (lead) | Native Village (lead) | Native Village | 2 |
| Renegade Fort `b09` | Butterfly Glade `0xCD944049` | Butterfly Glade (lead), Flooded Cave (script), Renegade Headquarters (lead) | Butterfly Glade (lead), Flooded Cave (script), Renegade Headquarters (lead) | Butterfly Glade, Flooded Cave, Renegade Headquarters | 3 |
| Renegade Headquarters `b15` | Renegade Fort `0x0C1C3E47` | Renegade Fort (lead) | Renegade Fort (lead) | Renegade Fort | 1 |
| Ruins of El Dorado (Supai) `a02` | Gates of El Dorado `0x93F89D45` | Gates of El Dorado (lead) | Ancient El Dorado (Pusca) (script), Plane Cutscene (lead) | Gates of El Dorado | 1 |
| Scorpion Temple (Harry) `c01a` | Eyes of Doom `0x9A0C8DF8` | Eyes of Doom (lead), Scorpion Temple (Spirit) (lead) | Eyes of Doom (lead), Scorpion Temple (Spirit) (lead) | — | 1 |
| Scorpion Temple (Spirit) `c01` | Scorpion Temple (Harry) `0x4B08BBEB` | Eyes of Doom (lead), Scorpion Temple (Harry) (lead) | Scorpion Temple (Harry) (lead) | Eyes of Doom | 1 |
| Spinja Lair `s14` | White Valley `0x62548B77` | Viracocha Monoliths (script), White Valley (lead) | Viracocha Monoliths (Cutscene) (lead), Viracocha Monoliths (script), White Valley (lead) | Viracocha Monoliths, White Valley | 2 |
| St. Claire's Excavation Camp (Day) `b63` | Flooded Courtyard `0xECC9D759` | Flooded Courtyard (lead), St. Claire's Excavation Camp (Night) (script) | Flooded Courtyard (lead), St. Claire's Excavation Camp (Night) (lead) | Flooded Courtyard | 2 |
| St. Claire's Excavation Camp (Night) `b04` | St. Claire's Excavation Camp (Day) `0xBA9370DF` | St. Claire's Excavation Camp (Day) (lead) | St. Claire's Excavation Camp (Day) (script) | Flooded Courtyard | 3 |
| Statues of Ayar `a202b` | Bittenbinder's Camp `0x0EF63551` | Bittenbinder's Camp (lead), Great Tree (script) | Bittenbinder's Camp (lead), Great Tree (lead) | Bittenbinder's Camp, Great Tree | 2 |
| Teleport `save_warp_b_master` | Turtle Monument `0x239A2165` | Turtle Monument (lead), Underground Dam (lead), White Valley (lead) | Turtle Monument (lead), Underground Dam (lead), White Valley (lead) | — | 3 |
| Tuco Shoot `o05` | Native Village `0x05AA726C` | Native Village (lead) | Native Village (lead) | Native Village | 0 |
| Turtle Monument `b60` | Twin Outposts `0xE6B9138A` | Butterfly Glade (lead), Native Village (lead), Teleport (lead), Twin Outposts (lead) | Butterfly Glade (script), Native Village (lead), Teleport (lead), Twin Outposts (lead) | Butterfly Glade, Native Village, Twin Outposts, Twin Outposts (Underwater Cave), Warp B marker | 5 |
| Twin Outposts `b52` | Flooded Courtyard `0xECC9D759` | Flooded Courtyard (lead), Turtle Monument (lead), Twin Outposts (Underwater Cave) (script) | Flooded Courtyard (lead), Turtle Monument (lead), Twin Outposts (Underwater Cave) (lead) | Flooded Courtyard, Turtle Monument, Twin Outposts (Underwater Cave) | 4 |
| Twin Outposts (Underwater Cave) `b52a` | Twin Outposts `0xE6B9138A` | Twin Outposts (lead) | Twin Outposts (script) | Turtle Monument, Twin Outposts | 2 |
| Underground Dam `c06` | Jungle Canyon `0xDEDA69BC` | Abandoned Cavern (lead), Jungle Canyon (lead), Teleport (lead) | Abandoned Cavern (lead), Jungle Canyon (lead), Teleport (lead) | Abandoned Cavern, Jungle Canyon, Warp C marker | 3 |
| Valley of the Spirits `s19` | Viracocha Monoliths `0x6F498BBD` | Copacanti Lake (lead), Ekkeko Ice Cavern (lead), Viracocha Monoliths (script) | Copacanti Lake (lead), Ekkeko Ice Cavern (lead), Viracocha Monoliths (lead) | Copacanti Lake, Ekkeko Ice Cavern, Viracocha Monoliths | 3 |
| Viracocha Monoliths `s04` | Spinja Lair `0x7652BAFC` | Penguin Temple (Harry) (script), Spinja Lair (script), Valley of the Spirits (lead), Viracocha Monoliths (Cutscene) (script) | Penguin Temple (Harry) (script), Penguin Temple (Spirit) (lead), Spinja Lair (script), Valley of the Spirits (script) | Penguin Temple (Spirit), Spinja Lair, Valley of the Spirits | 3 |
| Viracocha Monoliths (Cutscene) `s13` | Spinja Lair `0x7652BAFC` | Spinja Lair (lead) | Viracocha Monoliths (script) | — | 0 |
| Whack-A-Tuco `o01` | Native Village `0x05AA726C` | Native Village (lead) | Native Village (lead) | Native Village | 1 |
| White Valley `s51` | Penguin Den `0x1553BBE1` | Apu Illapu Shrine (script), Cavern Lake (script), Penguin Den (lead), Spinja Lair (lead), Teleport (lead) | Cavern Lake (script), Mountain Sled Run (script), Penguin Den (lead), Spinja Lair (lead), Teleport (lead) | Cavern Lake, Penguin Den, Spinja Lair, Warp S marker | 6 |

## Special entrance candidates

| From | Destination | Entrance | Arrival selector |
| --- | --- | --- | --- |
| Jungle Trail | Flooded Courtyard | Ice wall | `0x83A6748F` |
| Flooded Courtyard | Jungle Trail | Cave | `0x402D3708` |
| Jungle Trail | Flooded Courtyard | Cave variant | `0x1AAF2535` |

These three candidates still need live confirmation. See [the script evidence](PC-SWITCH-LEVEL.md#arrival-candidates-with-pc-script-evidence).

## Levels without a linked neighbor

`0-alan`, `0-andy`, `0-beasties`, `0-brad`, `0-bunn`, `0-derek`, `0-evan`, `0-geoff`, `0-jamey`, `0-jason`, `0-joe`, `0-karl`, `0-kreitler`, `0-lacy`, `0-lonnie`, `0-michael`, `0-mike`, `0-paul`, `0-quentin`, `0-richard`, `0-ryan`, `0-sneath`, `0-sound`, `0-stan`, `0-stanbeasts`, `0-tom`, `0jacobm`, `gym`.

- `0-andy` has a start call in `0-andy` at `0x00000045` with marker `0x86CEED62`, also found in the level payload.
- `0-evan` has a start call in `0-evan` at `0x000000F1` with unresolved marker operand.
- `0-kreitler` has a start call in `0-kreitler` at `0x00000089` with marker `0x86CEED62`, also found in the level payload.
- `0-quentin` has a start call in `0-quentin` at `0x00000056` with marker `0x2F9FE6B4`.
- `0-stanbeasts` has a start call in `0-stanbeasts` at `0x0000005F` with marker `0x86CEED62`, also found in the level payload.