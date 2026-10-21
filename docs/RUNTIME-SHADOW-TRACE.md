# Player shadow resource and runtime trace

Updated 2026-10-20. The user selected this investigation before the remaining runtime-feature queue is closed. This work is limited to static asset links and a read-only, bounded runtime identification probe. Replacing the player shadow has not been implemented.

## Static evidence

Begin future feature investigations by searching the shared asset/function lookup described in ASSET-FUNCTION-LOOKUP.md. The current index includes every parsed script, shader, model, and texture entry and is fingerprinted to the exact source archives.

The reusable lookup is [asset-function-lookup.json](../artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json). It records SHA-256 fingerprints for the four source archives and includes decoded script disassemblies, script calls, shader structures and texture links, and model material links. Regenerate it with:

```powershell
Gizmo86.Cli.exe lookup build "<game data directory>" --out "<output file>.json"
```

The scan of the installed PC archives found:

| Resource | Measured link | What it establishes |
| --- | --- | --- |
| Other shadow-named model materials | Ten entries use shadow_plane; s01 and s01a use shadowcaster; a63 uses canopy_shadowcaster | These are separate level/model resources. They do not use the player-shadow model's shadow material. |
| `harrymodelshadow` in `models.arc` | Stored CRC `0xEB3E02A0`; 57 geometry parts; every part uses material `0x858E45AB` | The named model is skinned geometry and has one material identity. The asset alone does not establish its runtime placement or scale. |
| `shadow` in `shaders.arc` | Stored CRC `0x858E45AB`; layer 0 texture ID `0x00000000` | This is the shader matched by the shadow model's material. Its layer does not resolve to a `textures.arc` entry. |
| `harryshadow` in `shaders.arc` | Stored CRC and layer texture ID `0xBFD2F0FF` | Its texture reference resolves to the separate `harryshadow` entry in `textures.arc`. This is not the shader used by `harrymodelshadow`. |
| `shadowspot` shader and texture | Both use ID `0x5B4E8482` | A separate shader-to-texture pair; no model material link to this pair was found in `models.arc`. |

All 1,797 PC model entries were parsed. `harrymodelshadow` is the only model using material/shader `shadow`; no model uses the `harryshadow` shader ID. All 3,584 compiled scripts were disassembled with Gizmo's bounded reader. None contains a shadow-related function call. The embedded function-name table has two `SetBeastShadowRadius` signatures, but neither is called by any script in the installed corpus. The global `Detailed Shadows` graphics setting is a separate renderer option and does not establish which resource supplies the player's shadow.

The script archive contains compiled event data, not editable source, and the shader archive contains structured definitions, not shader source code. Static names and links do not prove which object is drawn for the player in gameplay. The runtime trace is needed for that.

## Comparative geometry probe — 2026-10-21

The reusable PC asset lookup reports these decoded meshes:

| Model | Parts | Vertices | Triangles | Skinned parts |
| --- | ---: | ---: | ---: | ---: |
| harrymodelshadow | 57 | 1,606 | 500 | 57 |
| harrymodel | 83 | 5,350 | 3,048 | 83 |
| stClair | 68 | 4,274 | 2,492 | 68 |

A temporary Gizmo FBX export of harrymodelshadow confirmed the current exporter has no matching character rig and emits static geometry, even though the source model marks all 57 parts as skinned. That is an exporter limitation; it does not establish that the game cannot animate this resource. Its vertex and triangle counts are much lower than either player model, consistent with a dedicated reduced shadow mesh rather than a full character copy.

The shadow model uses shader material shadow with layer texture ID 0. The separately named harryshadow texture is linked by another shader that no models in the archive reference. This reinforces that the visible player shadow is not yet explained by the texture links alone. The runtime draw trace is still needed to identify the live submission path and how the game poses or projects the reduced mesh.
## Diagnostic candidate

The separate candidate at `artifacts/candidate-builds/player-shadow-trace-20261020` contains the current Gizmo app, updated CLI, and a 32-bit helper built with `GIZMO_SHADOW_TRACE`. The diagnostic installs the existing EIDY model-draw callsite probe only when the expected Pitfall executable fingerprint and callsite signature match. It forwards each draw unchanged, reads the candidate resource key at model offset `+0x0C`, and logs at most 128 unique combinations of resource key, flags, bone count and model vtable. Each row also records the player actor/model keys, rig key and bone count, render-context and matrix pointers, and frame counter when readable. This should show whether `harrymodelshadow` or another model resource enters the skeletal-model draw path; the `+0x0C` key-to-name association still needs runtime confirmation.

The helper is diagnostic-only. No game files were changed and no game was launched. If the shadow does not appear among the EIDY draw samples, the next trace should move to the engine's non-EIDY shadow submission path rather than widening the D3D draw trace by default.
