# PC shader definitions

**Status:** structured Text view implemented for `shaders.arc`. This is a readable
field listing, not shader source recovery or an emulation of the game's rendering.
The original payload is still available in Hex and raw export.

## Provenance and validation

- Source data: installed PC `D:\Games\Pitfall - TLE\Game\data\shaders.arc`, read-only.
- The initial field layout follows the community 010 Editor template
  [`pit-shader.bt`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/pit-shader.bt).
- The layout was checked against all **2,404** installed PC entries. Every embedded
  NUL-terminated name matches its archive entry name ignoring case; every record
  fits the declared layer count; 2,367 entries contain one layer and 37 contain two.
- The recognized shader fields consume the same prefix of every entry, followed by
  a **28-byte post-layer block**. Its structural split is confirmed across all
  entries: one little-endian `uint32` and six finite little-endian `float32` values.
- The `uint32` is a likely surface/material selector: its values cluster with
  terrain names such as grass, dirt, stone, wood, sand, water, snow, ice, mud, and
  hot ground. This is a name-based inference; no runtime dispatch or numeric-to-sound
  mapping has been verified.
- The first two floats behave like U/V texture scroll parameters: scrolling clouds,
  water, fire, and quicksand have corresponding nonzero values, and slower variants
  often have smaller values. The next two are rarely nonzero and remain unidentified.
  The last two are exactly `1.0` in every PC shader; a scale interpretation is
  plausible but unproven.
- Endian and numeric decoding use little-endian values, as in the PC asset. Float
  fields are displayed with invariant decimal formatting. There are no writes to
  game archives.

## Layout measured in the PC archive

```text
char[]     embeddedName       NUL-terminated UTF-8
uint8      layerCount
uint32     headerUInt1
uint8      headerByte1
uint32     headerUInt2
uint32     headerUInt3
uint32     headerUInt4
float32[3] headerVector1
float32[3] headerVector2
repeat layerCount times:
  uint32   textureId          resolves through textures.arc StoredCrc
  uint32   layerUInt1
  uint32   layerUInt2
  uint8[7] layerFlags
  float32  layerFloat1
uint32     candidateSurfaceMaterialSelector (meaning inferred, unconfirmed)
float32    parameter1          likely U scroll component (inferred)
float32    parameter2          likely V scroll component (inferred)
float32    parameter3          unresolved
float32    parameter4          unresolved
float32    parameter5          exactly 1.0 in all 2,404 entries
float32    parameter6          exactly 1.0 in all 2,404 entries
```

The fixed header after `layerCount` is 41 bytes. Each layer is 23 bytes. The
post-layer block is displayed numerically in Text, with candidate meanings marked
as inferences. Its original bytes also remain shown; Hex and raw export preserve
the complete payload.

## Post-layer selector evidence

The selector counts and name clusters across the 2,404 PC entries are:

| Value | Entries | Names commonly associated with the value |
| ---: | ---: | --- |
| `0` | 7 | foliage, thatch, a few generic surfaces |
| `1` | 1,805 | broad/default-looking group, including non-surface assets |
| `2` | 15 | grass |
| `3` | 55 | dirt, paths, and ground |
| `4` | 279 | stone, bricks, and masonry; also two conveyor-belt entries |
| `5` | 67 | wood, logs, and planks |
| `6` | 68 | airplane/engine parts; material meaning unclear |
| `7` | 2 | sand |
| `8` | 1 | quicksand |
| `9` | 3 | water/waterfall |
| `10` | 39 | snow |
| `11` | 44 | ice and frost |
| `12` | 12 | mud and quicksand |
| `13` | 4 | burnt ground and hot coals |
| `0xFFFFFFFF` | 3 | UI/highlight-like entries |

The `sounds.arc` cue names include surface families such as `hf_grass`,
`hf_dirt`, `hf_cleanstone`, `hf_softwood`, `hf_snow`, `hf_mud`, and
`hf_lavasteps`. These make a surface-dependent use for the selector plausible, but
they do not prove that the shader selector indexes those cues or establish the
numeric mapping. Treat it as a candidate surface/material ID until a loader or
runtime trace confirms the connection.

The float evidence is similarly bounded: nonzero values appear on names such as
`a_dr_a02b_sky_clouds_far1` through `far4`, `a_aj_waterfall_water(slow)`,
`a_jj_quicksand_scrollfast`, and `water_ring_warp_additive`, where the values vary
in the direction suggested by the names. This supports the U/V-scroll hypothesis
for the first pair, not a precise unit, coordinate convention, or rendering effect.

The numeric field labels are structural labels from the binary template. Their
engine meanings have not been established. Texture IDs are meaningful references
because the model/material reader already resolves this field against texture
archive IDs; this does not mean Gizmo reproduces blending, lighting, animation,
or other shader behavior.
