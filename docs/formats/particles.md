# PC particle definitions

The Windows PC archive at `Game/data/particle.arc` contains 650 named records.
The layout below accounts for every byte in all 650 payloads from the installed
PC copy. Files → Particle Editor uses it to show shader names and links between
effects, with raw IDs available for unresolved references. Raw export preserves
the original bytes.

## Layout 14

Offsets start immediately after the NUL at the end of the printable ASCII name.
Multibyte values are little-endian.

| Offset | Layout | Evidence |
| --- | --- | --- |
| 0 | 32-bit value 14 | Present in every record. Its engine meaning is unknown. |
| 4 | 32-bit flags | Native code tests individual bits. Bit `0x20` enables shader cycling on the traced update path. |
| 8 | One-byte particle kind | Selects a native class factory. The parameter run starts at byte 9. |
| 9–288 | 70 four-byte parameters | All destinations in the native loader are mapped below. |
| 289 | One four-byte word | Meaning unknown. |
| 293 | 32-bit shader count | 0, 1, 2, 4, 7, or 16. |
| 297 | Shader IDs, four bytes each | All 609 slots resolve by stored CRC in `shaders.arc`. |
| After shader IDs | Four 32-bit reference slots | 2,526 zero slots, 38 particle CRC matches, and 36 unresolved nonzero slots. |
| Following the slots | 32-bit link count | The count gives the exact remaining payload length at 12 bytes per record. |
| Following the count | Repeated 12-byte links | Float32 timing candidate, 32-bit particle ID, 32-bit mode code. |

Of the 69 repeated links, 57 resolve by stored CRC in `particle.arc`.
The observed mode codes are 0 and 1. The float is 0–1.8, and several groups
contain ordered values, but its timing unit and behavior still need engine
confirmation. Some references point to the current definition. A future preview
needs to account for cycles before following these links.

The old view grouped the whole payload into four-byte words from offset 0 and
left one final byte. The parameters and reference tables sit one byte off that
alignment. The apparent trailing byte belongs to the final four-byte field.
The earlier search for sound and particle IDs at four-byte intervals therefore
missed these references. The corrected reference fields have no matches in
`sounds.arc` in the surveyed copy.

## Examples

- `torchflame` lists the 16 shaders `flame01` through `flame16` in order.
- `animevent_spinja_snowpuff` uses shader
  `0_jm_waterfall_particle_additive` and links to
  `animevent_spinja_snowpuff_swirls`.
- `charcoal_flame_gt` has no shaders of its own. Its four entries link other
  charcoal flame effects at 0, 0.1, 0.2, and 0.3 in the timing candidate field.
- `tnttrail` uses `dust-puff`. The named TNT explosion records also use
  `explosion_shroomcap`, `Explosion_Shroom_gt_sdf`, and `Supai_FireBall_01`.
  A runtime trace is needed to identify which of these the Magic Crystal throw
  actually reaches.

## Native parameter map

The preserved unpacked PC R00B module at
`artifacts/research/runtime-r00b-20261005/module.bin` has SHA-256
`5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`.
The `ERParticleType` registration at `0x866980` declares layout 14. The
reader at `0x6A9C70` loads the fields below in serial order. Offsets in the
second column are relative to the decoded resource object. The table includes
the following word at `0x121` for completeness.

| File offset after name | Object offset | Words | Role |
| --- | --- | ---: | --- |
| `0x009` | `0x020` | 3 | Unresolved |
| `0x015` | `0x02c` | 1 | Unresolved |
| `0x019` | `0x030` | 1 | Launch speed |
| `0x01d` | `0x038` | 1 | Inherited source velocity factor |
| `0x021` | `0x03c` | 1 | Unresolved |
| `0x025` | `0x040` | 1 | Unresolved |
| `0x029` | `0x044` | 3 | Position spread XYZ |
| `0x035` | `0x054` | 1 | Base particle lifetime |
| `0x039` | `0x058` | 3 | Acceleration XYZ |
| `0x045` | `0x064` | 3 | Unresolved |
| `0x051` | `0x070` | 3 | Unresolved |
| `0x05d` | `0x07c` | 3 | Unresolved |
| `0x069` | `0x094` | 4 | Tint and opacity offsets |
| `0x079` | `0x0a4` | 4 | Tint and opacity multipliers |
| `0x089` | `0x0b4` | 4 | Tint and opacity variation |
| `0x099` | `0x0c4` | 1 | Fade in fraction |
| `0x09d` | `0x0c8` | 1 | Fade out start fraction |
| `0x0a1` | `0x150` | 1 | Shader cycle duration |
| `0x0a5` | `0x0cc` | 1 | Unresolved |
| `0x0a9` | `0x034` | 1 | Launch speed variation |
| `0x0ad` | `0x0d0` | 3 | Unresolved |
| `0x0b9` | `0x0dc` | 3 | Unresolved |
| `0x0c5` | `0x088` | 3 | Unresolved |
| `0x0d1` | `0x108` | 1 | Unresolved |
| `0x0d5` | `0x10c` | 3 | Unresolved |
| `0x0e1` | `0x118` | 1 | Unresolved |
| `0x0e5` | `0x11c` | 1 | Unresolved |
| `0x0e9` | `0x120` | 1 | Unresolved |
| `0x0ed` | `0x134` | 1 | Unresolved |
| `0x0f1` | `0x138` | 1 | Unresolved |
| `0x0f5` | `0x140` | 1 | Unresolved |
| `0x0f9` | `0x13c` | 1 | Unresolved |
| `0x0fd` | `0x0f8` | 4 | Unresolved |
| `0x10d` | `0x124` | 1 | Unresolved |
| `0x111` | `0x128` | 1 | Unresolved |
| `0x115` | `0x12c` | 1 | Unresolved |
| `0x119` | `0x148` | 1 | Unresolved |
| `0x11d` | `0x164` | 1 | Unresolved |
| `0x121` | `0x050` | 1 | Unresolved |

- `0x6C5270` builds launch velocity from direction multiplied by base speed
  plus a random fraction of speed variation. It then adds scaled source
  velocity when a source is available.
- `0x6C5370` adds signed random position offsets, independently per axis.
  Position spread controls the size of that spawn region. It is separate
  from angular spread.
- `0x6C3C3F` and `0x6C3D3A` load the acceleration vector for position and
  velocity integration. The PC effects sampled here use Z vertically.
  `pf_tntspark` has Z acceleration of −20, so a value closer to zero
  reduces its downward acceleration.
- `0x6C4CE0` uses the base lifetime to initialize the particle countdown.
  `0x6C4D50` initializes the tint and opacity values from an incoming RGB
  vector, offsets, and random variation. It multiplies opacity by a separate
  input. `0x6C43F0` applies the fade fractions against total lifetime.
  The exact rendered channel order still needs confirmation before wiring a
  color picker.
- `0x6C3EBB` gates shader cycling on flag `0x20` and multiple shader entries.
  The cycle calculation uses elapsed lifetime divided by the duration field.
- `0x6AAF13` passes the kind byte to the factory dispatcher at `0x6A8A40`.
  The resolved classes include sprites, rotating sprites, quads, 3D lines,
  snow, and rain. Choices 7 and 8 share the rain constructor, with separate
  factory entries.

For the editor, position spread, launch speed, acceleration, lifetime, and
fade can each have their own control. The kind selector changes how a particle
is drawn. The shader controls its surface appearance. The spawn amount and
angular spread still need to be traced through emitter code.

## Magic Crystal and remaining research

A blue Crystal impact can build on a separate TNT effect variant. The particle
definition controls how the effect looks and moves. The projectile's impact
binding determines which definition the game plays. Trace that binding and
resolve linked child effects before exposing an assignment control, so replacing
the Crystal effect leaves normal TNT behavior intact.

The PC script function table exposes `IsParticleTypeLoaded`, `SpawnParticle`,
`KillParticle`, `SpawnEmitter`, and `SpawnEmitterFromEvent`. The existing
function catalog reports 122 static references to `SpawnEmitter`. These
are starting points for tracing the native loader and comparing effect instances.
Remaining decoding targets include the unresolved fields above, emission
amount, link dispatch modes, and the origin of unresolved IDs.
