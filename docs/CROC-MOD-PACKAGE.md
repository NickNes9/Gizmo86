# Gizmo86 community mod packages (`.croc`)

## Building a v2 mod

A .croc is a ZIP. Start from [Altar Adventure](../examples/croc-v2/AltarAdventure/manifest.json). Edit the source folder outside the active Mods directory. From the repository root run

```powershell
dotnet run --project src/Gizmo86.Cli -- arc pack examples/croc-v2/AltarAdventure AltarAdventure.croc
```

The packer includes only the root manifest.json, README.md and declared files. It refuses to overwrite an existing output. Put the resulting file in the folder selected in Files > Mods. Enable it before launch. Folders are inspectable but only packed files launch. Avoid duplicate IDs.

| Type | Target example | Payload |
| --- | --- | --- |
| model-obj | models.arc/harrymodel | models/harrymodel/edited.obj |
| texture-png | textures.arc/gen_native_torso | textures/gen_native_torso/edited.png |
| arc-delta | models.arc/harrymodel | models/harrymodel/wide.bin |
| arc-delta | textures.arc/entry | textures/entry/color.bin |
| placements | levels.arc/a04 | levels/a04/placements.json |
| treasure-scale | levels.arc/a04 | levels/a04/treasure-scale-scale-id.json |
| level-portal | levels/70EBFCA3 | levels/a04/native-jungle.json |
| native-script | scripts.arc/entry | scripts/entry.json |

Use 1–64 distinct contribution IDs and unique file paths. Each placement file is an array of up to 64 objects with an eight-digit hexadecimal id and numeric x, y, z. Optional rotation (x, y, z, w unit quaternion) and scale (positive x, y, z) objects express absolute native transforms. Scale is available only for recognized version-5 effectors. The placement editor resolves the object against the current archive and checks the resulting layout and supported fields. See [PC placement transforms](research/PC-LEVEL-PLACEMENT-TRANSFORMS.md). Each portal file defines one sphere. Its source, destination and entrance selector are decimal integers. The manifest target uses the uppercase hexadecimal source ID. The launcher validates the route and permits up to 16 active portals total.

For binary edits, create a delta with the [ARC tools](PC-ARC-MOD-LAYERS.md) and copy changes.bin from its ZIP into the matching folder under a descriptive filename. The loader verifies the base hash and permitted edit regions against the game files at launch. Model positions, supported DXT1 blocks, recognized level transforms and typed native script operands are supported. Arbitrary bytecode, new archive entries and dependency resolution are outside this version.

Native script contributions require originalSha256 for the pristine entry. Their JSON array contains up to 64 unique objects with kind, index and value. Use branch-target with an existing conditional instruction index and a destination instruction index encoded as a string, branch-mode with a supported conditional instruction index and the value `if` or `if-not`, or int/float with the serialized object index of a root initial-stack scalar and its value in invariant notation. A scalar can serve multiple stack slots. Within one contribution, condition and destination edits to the same instruction compose; across competing contributions the encoded instruction word is indivisible. The loader validates the compiled structure and fixed-size operands; gameplay behavior of edited scripts requires live testing.

The top enabled package wins overlapping bytes. Within one package earlier declarations win. Portals are independent triggers. Exact embedded copies in datasets.arc are staged too. Exit normally for restoration. The archive transaction does not undo gameplay save changes.

### Treasure scale

A v2 `treasure-scale` contribution targets `levels.arc/<entry>`. Its
`originalSha256` is the SHA-256 of the pristine level payload. The JSON file
contains an array of objects with an eight-digit hexadecimal `id`, numeric
uniform `scale` in the range 0.0001-100000, and `originalModelSha256` for the
pristine referenced model payload. For example, the shape is

```json
[
  {
    "id": "12345678",
    "scale": 2,
    "originalModelSha256": "<64 hexadecimal characters>"
  }
]
```

Use actual hashes from the selected PC archives. The editor checks placement
and model identity, unit native scale and supported local bounds. The candidate
creates a separately keyed model with a native uniform-scale scalar and redirects
the selected placement. Other placements retain the original model. The schema
permits up to 64 unique IDs per file, but the current launch path accepts only
one distinct placement across enabled packages. Competing declarations for that
same placement use the first enabled contribution. Conflicting edits to pinned
source bytes fail validation.

Launch stages the candidate archives and exact dataset copies through the archive
restoration transaction. This native-scale candidate requires a disposable
in-game playtest. Verify visible scale, collision, pickup behavior and clean
exit/restoration before treating it as accepted. Package validation alone does
not establish live behavior.

## Authoring inside Gizmo

1. Export OBJ or PNG assets from Files > Assets and edit them in an external editor. Use the original entry names for automatic matching.
2. Open Editor > Mod Editor. Choose Load directory or drag a folder into the file list. The editor imports compatible files and shows the exact overwrite target and validation result for each file.
3. Add files or drag more files into the list. For a differently named file, select its excluded row, enter the exact archive entry in Target entry and choose Map target.
4. Set the mod name, author, version and description on the left. Save .croc creates the archive, generates the manifest and README, and verifies the selected PC original entries. Excluded files require explicit confirmation to save the valid subset.
5. Open .croc reopens a supported package as a project. Select a contribution to export its editable file or replace it. Save the same package to update it while retaining the mod ID and enable/order preferences.
6. Enable the saved package under Game > Mods. The default directory is Mods beside Pitfall.exe; Use default resets a custom directory selection.

Use an OBJ with the original topology, vertex order and axes, or a same-size PNG for a supported single-level DXT1 texture. The project snapshot preserves the imported files; the external directory remains unchanged. To make further edits, export or replace the selected file, or reload the edited directory.

## Direct OBJ and PNG editing

Export the original entry using the CLI from the repository root.

```powershell
dotnet run --project src/Gizmo86.Cli -- arc checkout "path/to/models.arc" harrymodel obj harry.obj
dotnet run --project src/Gizmo86.Cli -- arc checkout "path/to/textures.arc" gen_native_torso png torso.png
```

Each checkout prints the original entry SHA-256. Copy that value into the contribution's originalSha256 field. The following is a model contribution from the manifest.

```json
{
  "type": "model-obj",
  "id": "harry-edit",
  "target": "models.arc/harrymodel",
  "file": "models/harrymodel/harry.obj",
  "originalSha256": "<64 hexadecimal characters from checkout>"
}
```

For a texture, use type texture-png, target textures.arc/gen_native_torso, file textures/gen_native_torso/torso.png and the texture's own originalSha256. Keep the edited files under the paths in the manifest and pack the folder as usual. Gizmo converts the editable files at launch. Overlapping position components and DXT1 blocks follow the existing mod priority.

OBJ supports vertex position changes with original vertex and face ordering and topology. The game's rig, UVs, normals and materials are preserved. Export using the original axes and vertex order when editing in a modeling tool. PNG supports matching dimensions for single-level PC DXT1 textures. The original compression blocks are reused where pixels are unchanged. Other compression formats, mipmaps, topology changes and UV editing require additional writeback support.

## Legacy v1 packages

## Why `.croc`

`.croc` is a Pitfall-flavored nod to the crocodile hazards. It is distinct from the existing `.TNT` extension, which Gizmo already uses for its own asset replacement package format. It is also less generic than `.pit`. The archive still needs its internal format marker: a filename suffix alone never makes a file a Gizmo mod.

## Container and manifest

- A `.croc` file is a ZIP archive with one root `manifest.json` and optional data files.
- The V1 manifest contract is available as [JSON Schema](CROC-MOD-PACKAGE.schema.json); Gizmo also applies package-specific path, entry-count, duplicate-ID, and referenced-file checks while reading.
- An unpacked mod folder can use the same manifest and relative file paths.
- `format` must equal `gizmo86.pitfall-mod`; `schemaVersion` is `1` for legacy packages; `game` is `pitfall-pc`.
- Package files are read as data. Gizmo does not execute scripts or binaries from a package.
- The manifest is capped at 256 KiB and the archive at 4,096 entries. Absolute paths, traversal segments, duplicate archive entries, symbolic links, duplicate contribution IDs, and missing referenced files are rejected.
- Asset, inventory-item, and projectile-profile contributions can declare a target and/or a runtime profile ID. Unknown contribution types can be displayed for forward compatibility, but they do not gain runtime support by being listed.
- Conflicting enabled declarations are presented in the Mods page by contribution target and runtime profile. Higher manifest priority sorts first; the saved row order breaks ties, then name and path provide stable tie-breaks. The first entry is the prospective winner; runtime support depends on the contribution type.

Minimal manifest:

```json
{
  "format": "gizmo86.pitfall-mod",
  "schemaVersion": 1,
  "id": "author.example-mod",
  "name": "Example Pitfall Mod",
  "version": "1.0.0",
  "author": "Author",
  "description": "A data-only mod package.",
  "game": "pitfall-pc",
  "priority": 100,
  "homepage": null,
  "contributions": [
    {
      "type": "asset-override",
      "id": "example.texture",
      "target": "textures/example",
      "file": "assets/example.png",
      "runtimeProfile": null
    }
  ]
}
```

## What the first manager stage does

- Chooses and remembers a mod folder. The initial folder is `<Pitfall Game folder>\data\mods` when an install is configured, otherwise `%LOCALAPPDATA%\Gizmo86.Next\Mods`.
- Offers explicit create/open/refresh actions; opening the page does not create or write to the game folder.
- Lists `.croc` packages and unpacked manifest folders with name, priority, version, author, size, validity, and declared contributions. The selected package shows its priority and contributions; an optional homepage is offered as an HTTPS-only link.
- Saves enabled state and user order to `%LOCALAPPDATA%\Gizmo86.Next\mods.json`, keyed by manifest ID so a package keeps its settings when moved or updated. Invalid packages fall back to a path key until they have a valid manifest.
- Shows duplicate declared targets and runtime profiles among enabled mods, with the prospective winner using the same priority/order rules as the list.

The repository includes a small inspectable archive at [`examples/community-mods/pusca-weapons.croc`](../examples/community-mods/pusca-weapons.croc). It declares example metadata only; it has no payload files and does not enable the Pusca attacks in-game.
