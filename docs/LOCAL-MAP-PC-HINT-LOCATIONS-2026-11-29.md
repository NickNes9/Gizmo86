# PC-authored local-map item and skill markers

Audited 2026-11-29 from the extracted PC level records under `01-target-platform-data/pc-extracted/levels`. The placement reader decodes each `EIEffector` record's identity, XYZ, script CRC, and authored name. This is static PC-data evidence; it is not a gameplay check.

## Source labels found

The records include direct item/skill hint and map-marker names, including:

| Level record | Authored effector labels | Map token |
| --- | --- | --- |
| `a03` | `Effector, Rise Strike Hint` | Rising Strike |
| `a05` | `Effector, Hint Down Smash 01`; `Effector RisingStrikeHint` | Smash Strike; Rising Strike |
| `a17` | `Effector_Hint_Shield_01`; `Effector, TNT Hint` | Shield; TNT |
| `a100` | `Effector Map TNT` | TNT |
| `a202b` | `Effector Rising Strike Hint`; `Effector Rising Strike Hint 2` | Rising Strike |
| `b04` | `Effector sling hint` | Sling |
| `b15` | `Effector_Hint_Gasmask_01`; `Effector_Hint_Gasmask_02`; `Effector_gasmaskHint`; `Effector_Gasmask_on_map` | Gas Mask |
| `b62` | `Effector_Map_Dive_01`; `Effector_Gasmask_Map` | Dive; Gas Mask |
| `c06` | `Effector Pickaxe Hint`; `Effector RaftHint` | Pickaxe; Raft |
| `c53` | `EffectorPLANEkillicepickhint` | Pickaxe |
| `m05` | `Effector, Hint Rising Strike 02`; `Effector, Rising Strike Hint 05`; `Effector_Sling_hint` | Rising Strike; Sling |
| `s19` | `Effector_Hint_TNT` | TNT |
| `s57` | `Effector_Hint_Pickaxe` | Pickaxe |

Other recognized hint subjects include Dash/Super Run, Double Jump, Roll, Dive, Swim, and Sneak. If the game data has no corresponding embedded badge art, Gizmo labels the marker rather than substituting a misleading icon. `HintSpiderWeb` is associated with Torch because the PC placement stream separately identifies torch-breakable webs with `WebTorchSensor` records.

## Gizmo behavior

- A recognized hint/map marker becomes a `RequirementHint` pin at the effector's own decoded position. It is not emitted as an exit candidate even when its script CRC appears in the static level-load index.
- Existing embedded map icons are used for supported items and skills, including Rising Strike, Smash Strike, Sling, TNT, Gas Mask, Shield, Pickaxe, Raft, Torch, and Dash/Super Run.
- Clicking a marker reports `PC marker: <token>` and its tooltip identifies the PC-authored effector. It explicitly says the label is not proof of a hard progression gate.
- Pins without available icon art use a text chip. They remain coordinate-backed PC markers and do not claim a community-logic join.
- The Requirement badges option hides these authored hint/map markers and clears a selected marker from the details strip. Their hit area follows the larger icon size, so the coordinate-backed hint is selectable without clicking its exact center. Existing direct Torch-web and Sling-target icons retain their established behavior.

## Limits

The source labels establish authored hint/map-marker locations, not whether a hint is displayed in every route/state, what exact text it shows, or whether a named skill/item is mandatory to finish the level. Do not use these markers as randomizer grants or level-entry locks until the requirement is independently confirmed. No build or UI test was run for this source change.
