# Model material and texture links — FlareGun

2026-10-07. Measured while an FBX export of `Models/FlareGun` came out wearing the
`pilot_legs` texture. Everything here is a reading of the installed game at
`D:\Games\Pitfall - TLE\Game\data`, read-only.

## What was measured

`ModelSurfaceReader.Load` resolves a model's material id to a shader by matching it against
`shaders.arc`'s stored CRC, then reads the shader's first texture layer and matches that id
against `textures.arc`.

For FlareGun:

| Step | Value |
| --- | --- |
| model entry | `FlareGun`, one part, 375 vertices, 156 triangles |
| material id | `0x234bea89` |
| shader entries with that CRC | exactly one: **`pilot_legs`** |
| that shader's first texture layer | `0x234bea89` → texture entry **`pilot_legs`**, 128x128 |

The exported texture is a character atlas: skin, red cloth and small metal details. It is
what the game's own link produces, and the app's model preview resolves through the same
`ModelSurfaceReader.Load`, so preview and export agree.

## Why it is not a collision

- `0x234bea89` is **unique** in `shaders.arc` (2,404 entries) and unique in `textures.arc`
  (1,703 entries), so neither lookup had a choice to make.
- No shader with a name like `flare*`, `*gun*` or `flaregun` has a CRC within 4 of the material
  id, so this is not an off-by-one in a table.
- **Exactly five models** use this material id: `FlareGun`, `FlareGunLeft`, `FlareGunRight`,
  `Pilot` and `0-alan`. The flare guns therefore share the Pilot's material, which is
  consistent with the shader and texture being named `pilot_legs`.

## What that leaves open

The game's material id is not a checksum of anything: the same value identifies the shader
record, appears inside that record at offset 53, and identifies the texture entry. It is a
**material identifier**, and FlareGun's is the pilot's. Two readings remain, and this evidence
does not choose between them:

1. The flare-gun models genuinely reuse the Pilot's material in-game, and the correct diffuse
   texture for them is `pilot_legs` — meaning the game's own art is what it is, and the export
   is faithful.
2. The material id needs a second step (a QuickData/dataset indirection, a shader parameter, or
   an atlas-region field) to reach the flare gun's real texture, and we stop one hop short.

Distinguishing them needs either an in-game look at the flare gun or a trace of how the engine
turns a material id into a texture at draw time. Neither has been done, so the exporter does
not claim the link is correct — it claims it is *the game's own link*, and says so.

## What the app does about it

- The FBX sidecar texture is named after the texture the link resolved (`pilot_legs`), so the
  importer shows which texture was attached rather than hiding it behind `tex_00000000`.
- Unresolved material ids are reported as notes during export.
- **No name-based guessing.** Attaching a texture called `flaregun*` because the model is called
  FlareGun would be a guess, and there is no such texture in `textures.arc` anyway: the only
  flare-named textures are `lenseflare_hexagon`, `lenseflare_circle` and `particle_dot_flare`.
