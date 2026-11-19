# Game asset and function lookup

Use the generated lookup before investigating a Gizmo or Pitfall feature. Search it for the feature name, likely script call, model, shader, texture, or resource ID first. If its recorded archive hashes differ from the game data being investigated, rebuild the lookup against that data directory before relying on it.


JSON contract: [schema-19 lookup schema](schemas/game-asset-function-lookup.schema.json). It documents the exact serialized record shapes and distinguishes nullable/unresolved associations from missing fields.

Current Release snapshot (2026-10-25): [schema-19 index](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json), 33,941,265 bytes, SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`. Its nine archive fingerprints match the preceding snapshot; the additional size is searchable script resource-key cross-reference text. This is the canonical current archive snapshot; dated schema sections preserve prior snapshots as historical evidence.

## Full-corpus control audit

The 2026-10-22 pass analyzed all 3,584 complete script entries in the matching lookup and grouped the gameplay-control leads, camera APIs, and limits on invoking VM functions from Gizmo. See [script control and free-camera research](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md).

## Script opcode label refinement — 2026-10-25

The two corpus occurrences of opcode `0xC` are now shown as `NopC`, matching the enum label in Helco's public `Pitfall/Storables/ERScript.cs`. This is a source-backed display label only: the reference enum does not prove the instruction's behavior in the shipped game's VM, so Gizmo retains the raw word and labels its runtime effect unverified. The checked-in schema-12 lookup snapshot predates this display change and still contains the older numeric wording; rebuild the lookup to refresh its rendered disassembly. See [the opcode table and occurrence context](formats/scripts.md#instruction-display).

## Build and search

The audited reference snapshot is 21,382,833 bytes at artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json (SHA-256 0AC13C6A11079021438328E67834FF15A7F55B07B6C826CE0C1B7977DE2BD502). It indexes the 2026-10-20 PC archive snapshot. Rebuild into a new timestamped folder so the audited artifact remains available for comparison.

The unified schema-3 snapshot generated 2026-10-25 is `artifacts/research/game-asset-lookup-20261025-unified/asset-function-lookup.json` (22,812,600 bytes; SHA-256 `64E6D78173AAF59859787838AC8A972B18974D9406560AACF30B20852F75294B`). It indexes all eight available PC archives: 3,584 scripts, 2,404 shaders, 1,797 models, 1,703 textures, 1,518 animations, 2,152 sample/stream resources, and 1,813 sound cues. The animation and sound-cue readers reported zero per-entry decode issues; all 1,813 cues resolved at least one sample, linking 2,084 distinct sample IDs. This is static archive evidence, not proof that each animation event or audio cue plays correctly in-game.

The schema-4 follow-up adds each animation's character-rig association, including whether its longest name-prefix match is unique, ambiguous, or unmatched. It fingerprints `characte.arc` when present. This exposes the same name-based resolver used by the model preview and does not claim that a clip has been visually validated on the associated rig.

Schema 5 adds the model-to-rig association from `CharacterRigAssociationResolver` to every model record. The result distinguishes direct model-name matches, known aliases, inferred aliases, ambiguous duplicate rig names, and unmatched names. These are the app's current association rules, not proof that each model's weights actually use that rig; palette and bind data remain separate evidence.

The generated schema-5 snapshot is `artifacts/research/game-asset-lookup-20261025-model-rig-associations/asset-function-lookup.json` (23,419,884 bytes; SHA-256 `621FCEC2B594C4314181F0EA0C8AB35B87C78DAE8DE51F4C74CBAD81496D0F75`). Across all 1,797 model entries, 248 resolve to one rig, 1 is ambiguous, and 1,548 are unmatched. Looking only at the 186 entries that actually contain skinning, 104 are direct matches, 5 use documented aliases, 3 use inferred aliases, 1 is ambiguous, and 73 remain unmatched. Several unmatched entries are LOD or partial assets; they are left unresolved until their skin palettes are checked rather than inheriting a nearby character rig by name alone.
Schema 6 adds per-part skinPalettes to model records: part index, palette slots (including empty -1 slots), distinct referenced bone indices, vertex count, weight byte count, and weight-stream style. Every one of the 186 skinned models in this snapshot has palette records for its 7,379 skinned parts. The records distinguish 4,067 four-byte-per-vertex streams and 3,312 implicit-first-palette-bone parts. Model searches now include "skin bone index N". These are mesh-stored index facts; they do not prove a name-based rig association is the intended skeleton.

The generated schema-6 snapshot is artifacts/research/game-asset-lookup-20261025-skin-palette/asset-function-lookup.json (26,050,189 bytes; SHA-256 0091237A1E8B4DA817292F1A98395715D0AA403979FBE026AAC10A0B5B27B28B). It indexes 1,797 models with zero model decode issues.
Schema 7 adds the complete characte.arc rig catalog: 268 rigs with unique names, bone indices/names, parent and child links, rest positions and quaternions, transform flags, and row-major reference and inverse-reference matrices for each bone. The generated snapshot indexes all nine available PC archives and is artifacts/research/game-asset-lookup-20261025-rig-catalog-lod/asset-function-lookup.json (31,289,943 bytes; SHA-256 2330E5B882F7F96306118393CDF9DADF521133BF835404FC85CB5BAD8589A79D). The snapshot has zero model decode issues.

The _lod/_lodN resolver rule adds 42 skinned-model associations compared with schema 6: unmatched skinned models drop from 73 to 31. The current 186 skinned entries include 104 direct model-name matches, 5 known aliases, 45 inferred aliases, 1 ambiguous match, and 31 unmatched entries. All 154 skinned models with a resolved rig have palette indices within that rig's bone count. For 28 inferred LOD entries with a same-named skinned base, 27 palette-index sets are subsets of the base's set; eel_lod adds index 10, which is valid for the 11-bone eel rig. Other inferred links are supported by the explicit LOD suffix and unique base-rig name, but do not have a comparable same-named skinned base in this archive. These are static archive correlations, not visual deformation or in-game acceptance.

The generated schema-4 snapshot is `artifacts/research/game-asset-lookup-20261025-rig-associations/asset-function-lookup.json` (23,089,813 bytes; SHA-256 `3CBDEA66B514060FA0F7CA9AE368354CBE09C45775136D16CECBF86EF6DBC0C3`). It fingerprints all nine available archives. Of 1,518 clips, 1,054 resolve to one rig by longest prefix, 8 have ambiguous ties, and 456 have no rig-name match. Among unique matches, 1,049 channel counts equal the matched rig's bone count and 5 differ. All 19 clips resolved to StClair have 64 channels for his 64-bone rig. Matching channel counts only confirm structural compatibility; they do not prove the clip's intended character or correct motion.

Run from the Gizmo86 repository root:

~~~powershell
$data = 'D:\Games\Pitfall - TLE\Game\data'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$lookupDirectory = ".\artifacts\research\game-asset-lookup-$stamp"
$lookup = Join-Path $lookupDirectory 'asset-function-lookup.json'
dotnet run --project .\src\Gizmo86.Cli -- lookup build $data --out $lookup
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup shadow
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup SetBeastShadowRadius scripts
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup harryshadow shaders
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup Nicole models
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup RisingStrike scripts
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup SmashStrike scripts
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup "skin bone index 17" models
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup Spine rigs
~~~

The build requires scripts.arc, models.arc, shaders.arc, and textures.arc. If present, it also fingerprints and indexes animatio.arc, characte.arc, sounds.arc, samples.arc, and audiostr.arc. It creates the output directory if needed and replaces an output file at the exact path, so keep the timestamped path unique. Search checks script names, disassemblies, resolved calls, strings, and the full embedded engine-function table; shader definitions and texture-layer references; model names and material-to-shader-to-texture links; texture names/IDs; animation names, structural clip summaries, and resolved rig associations; audio resource identities; and sound-cue links to resolved sample identities. Results include concise excerpts and resource IDs. The optional category accepts scripts, shaders, models, textures, animations, audio, sound-cues, or rigs. Schema 3 and newer unified snapshots remain searchable; rebuild to include the latest association fields.

## What the index contains

The JSON records the source directory and SHA-256, size, and name of scripts.arc, models.arc, shaders.arc, textures.arc, and optional archives that exist. It also fingerprints the embedded ScriptTables.json function catalog. It includes:

- Every script entry, its decoded disassembly, named calls, string table, and whether the disassembler marked it partial.
- Every known engine function signature, indexed by table and function number, including entries unused by the installed scripts.
- Every shader entry, its structured definition, and each layer's texture ID and resolved texture name where available.
- Every model entry, parsed geometry counts, skinned-part count, model-to-rig association status, and each material's shader and texture links. Search a model name or rig name in the `models` category to inspect the resolved association and its rule.
- Every texture entry's name, stored ID, and size.
- Every animation entry's name, duration candidate, channel count, event count, trailing-byte count, and longest-prefix character-rig association. Ambiguous prefix matches include the candidate rig names; malformed entries retain a per-entry decode note. Search a rig name such as `StClair` in the `animations` category to list that rig's clips.
- Every sample and stream entry's archive identity, name, stored CRC, and size.
- Every sound-cue entry and the sample IDs/names it references when the existing PC cue reader can resolve them. Unsupported layouts and missing sample links remain explicit per-cue notes.

Game scripts are compiled data. Gizmo's disassembler makes their instructions and resolved calls searchable, but this is not original editable source code. Shader entries are structured definitions, not HLSL source. Unresolved IDs remain visible in the index rather than being guessed.

The media additions are an inventory layer, not new decoders: animation summaries do not claim their event payloads are understood, and audio entries remain identities linked to the existing preview/export pipeline. Cue parsing uses Gizmo's measured PC layout and preserves unresolved cues as errors rather than inventing sample links.

### CLI acceptance — 2026-10-25

The Release CLI searched one known entry in every category in the generated snapshot: script function (`HarryAddInventoryItem`), shader, model, texture, animation, audio sample, and sound cue. Each returned matching records from the index. This accepts the CLI lookup/index feature; it does not certify external audio playback, animation motion, or in-game runtime behavior.

### Schema 8: channel-count tie-break for animation rigs — 2026-10-25

The animation resolver now uses bone-channel count only when a clip name has multiple equally strong rig-prefix matches. It resolves the tie only when exactly one candidate rig has the same bone count as the clip; unique name-prefix matches stay authoritative, and a count alone never assigns an otherwise unmatched clip. The generated lookup retains the full prefix candidate list and labels these results `unique-channel-count`.

This rule recovered eight `Frog*` clips from an ambiguity between `FrogModel` (17 bones) and `Frog` (4 bones). All eight clips have four bone channels, so they now associate to `Frog`; channel count supports structural compatibility, not bone-order equivalence or correct motion. The 456 clips with no name-prefix candidate remain unassigned.

The schema-8 snapshot is `artifacts/research/game-asset-lookup-20261025-rig-channel-count/asset-function-lookup.json` (31,290,015 bytes; SHA-256 `5EDF7EAD813E08AFC631FE256AE11F367B10B50C5A69EF2AF8767EDF3AE35A8E`). It indexes the same nine archives as schema 7: 1,518 animations yield 1,062 unique associations, including 8 channel-count disambiguations, 0 remaining ambiguous ties, and 456 unmatched entries. Gizmo's model preview and FBX animation-set selector now use the same contextual resolver.

### Schema 9: animation and skinned-model association refinements — 2026-10-25

Schema 9 combines the animation-channel-count tie-break with additional conservative model aliases and support for LOD names ending in _lod_2. It fingerprints the same nine local PC game archives; the relevant source data is models.arc for meshes and skin palettes, characte.arc for rig hierarchies, and animatio.arc for animation channel counts. Archive hashes and sizes are recorded in the generated JSON.

The snapshot is artifacts/research/game-asset-lookup-20261025-association-refinements/asset-function-lookup.json (31,291,262 bytes; SHA-256 FE6A8D20D925AF0CAF29F7D82881969ECA3FEA79C2D79A81104C9364FA652366). It contains 3,584 scripts, 2,404 shaders, 1,797 models, 1,703 textures, 1,518 animations, 2,152 audio resources, and 1,813 sound cues, with zero script or model decode issues. Animation associations are 1,062 unique (including 8 channel-count disambiguations), zero ambiguous, and 456 unmatched. Across all models, 317 associations are unique, 1 is ambiguous, and 1,479 are unmatched.

For the 186 skinned models, 172 have one resolved rig, 1 remains ambiguous, and 13 remain unmatched. Palette indices are in range for all 172 resolved links. Compared with schema 8, the model lookup adds 23 unique associations overall, including 18 additional skinned-model links. The resolver adds inferred aliases only where the model name, base-resource relationship, or skin palette supports the candidate; these are not visually confirmed bindings.

Examples of the newly documented inferred families include porcumodel → porcupine (81 rig bones; highest palette index 79), crocmodel → crocadile (44 bones; maximum index 41), renegadenative_lod_2 → renegadenative (52 bones; maximum index 51), levermodel_metal and levermodel_wood → Lever (6 bones; maximum index 5), and eyeballco2_mod → eyeball (8 bones; maximum index 6). Other inferred links cover fragile crate debris, vine segments, penguin-nest debris, book-page overlays, Harry's shadow, and a guard model without its pelt. These correlations narrow the candidate set; Blender deformation and runtime use are still unverified.

The remaining unmatched skinned models are pogomodeln, hidingbush, centModelAllSeg, jm_gysier, junglea_groundcover_01, junglea_figleaf_01, mini_pusca, __junglea__palmbush01, breakabletorchspiderweb_skeleton, __junglea__plant01, a03b_breakable_tree_idle, weapons_sling, and monkeyanimvineswingyoyo. Keep these unresolved until a stronger structural or palette-based association is available.
### Schema 10: skin-palette tie-break for model rigs — 2026-10-25

Schema 10 extends the shared model-to-rig resolver. When a normalized model name matches multiple rigs, it now resolves the tie only if the model’s skin palette fits exactly one candidate rig. It records the candidate list and the resolution method in the lookup. Models with no skin indices, no compatible candidate, or multiple compatible candidates remain ambiguous.

This resolved frogmodel to FrogModel: its skin palette references bone index 16, which is valid for the 17-bone FrogModel rig and invalid for the four-bone Frog rig. The rule now feeds the Gizmo model preview, FBX skin binding, and asset lookup generation. It does not infer a bone mapping from animation channel count or apply an unverified visual correction.

The final schema-10 snapshot is artifacts/research/game-asset-lookup-20261025-palette-disambiguation-v2/asset-function-lookup.json (31,407,467 bytes; SHA-256 A818262EB8C2749AAFBD26D132E6F4E1E09C6D08C02B80A495BCE77ECF6304BF). It indexes the same nine PC archives and has zero script/model decode issues. Across all models, 318 associations are unique, none are ambiguous, and 1,479 remain unmatched. Among the 186 skinned models, 173 resolve to a rig and 13 remain unmatched; every resolved palette is in range. Animation association remains at 1,062 unique, including the eight exact-channel-count disambiguations, with 456 clips still unmatched.

This is archive-level structural evidence. It does not prove that the exported bind matrices deform the mesh correctly or that every selected animation is the intended clip. The next acceptance step is to import a representative skinned FBX, including frogmodel and a player character, into Blender and inspect the bind pose, bone axes, weights, and one animation. No Blender import or game run was performed for this update.

### Schema 11: three additional skin-supported model families — 2026-10-25

The source is the read-only PC archive snapshot: models.arc for mesh palettes, characte.arc for rigs, and animatio.arc for available clip names. The generated JSON records the archive hashes and sizes.

Schema 11 adds three inferred model aliases to the shared preview, exporter, and lookup resolver:

- mini_pusca → Pusca. The 74-bone Pusca and puscaminion rig records have identical bone transforms and hierarchy, and mini_pusca reaches palette index 72. Pusca has 25 associated animation clips; puscaminion has none in the indexed PC animation archive. Pusca is selected to give the model the matching available animation set. This is an archive-based choice, not a visual confirmation.
- breakabletorchspiderweb_skeleton → breakabletorchspiderweb_burning. Both model variants have 14 skinned parts and identical per-part referenced bone-index sets. The matching rig has 17 bones and the palette reaches index 16. One geometry part differs in vertex count, so the models are variants, not byte-identical meshes.
- weapons_sling → sling. The model palette reaches index 4 and the sling rig has five bones named SlingHandDummy and SlingHandBone_1 through _4. The model and rig family names align.

All three links are marked InferredAlias. No name-only result overrides a palette that is incompatible with the candidate rig.

The schema-11 snapshot is artifacts/research/game-asset-lookup-20261025-skinned-family-links/asset-function-lookup.json (31,407,653 bytes; SHA-256 0C7BDDCE13394A0B111674B8236C77201ADA3B922BB556303BDAC023A0CBD055). Across all models, 321 links are unique, none are ambiguous, and 1,476 remain unmatched. Of the 186 skinned models, 176 resolve to one rig and 10 remain unmatched; all 176 palettes are in range. The remaining unmatched models are pogomodeln, hidingbush, centModelAllSeg, jm_gysier, junglea_groundcover_01, junglea_figleaf_01, __junglea__palmbush01, __junglea__plant01, a03b_breakable_tree_idle, and monkeyanimvineswingyoyo. The last one reaches palette index 79 while the superficially related monkeyvine rig has only 77 bones, so it stays unresolved.

The existing eight-animation channel-count tie-breaks are unchanged. This snapshot still has 1,062 unique animation links and 456 unmatched clips. The FBX representative is a structural export only; Blender deformation and in-game preview are still unverified.

### Schema 12: five additional skinned-model associations — 2026-10-25

The source remains the read-only PC archive set: `models.arc` palettes and part geometry, `characte.arc` rigs and rest poses, and `animatio.arc` clip associations. Five conservative aliases now feed Gizmo model preview, skin export, and the generated lookup:

- `pogomodeln` → `PogoStickN`: the model name carries the N variant, and its palette reaches bone 20. `PogoStickN` has 21 bones; the otherwise similar `PogoStick` rig has only 19.
- `hidingbush` → `ninjabush`: its four parts reference bush leaf base indices 1, 3, 5, 7, 9, 11, and 13, which match named branches in the 15-bone `ninjabush` hierarchy.
- `jm_gysier` → `geyser`: the archive names are a close spelling match, the rig has five bones, and the model palette reaches index 4.
- `junglea_groundcover_01` → `__junglea__type2_groundcover`: the resource family names match and the four-bone subset in use (indices 0, 2, 4, 6) is in range for the eight-bone groundcover rig.
- `a03b_breakable_tree_idle` → `a03b_breakable_tree_falling`: both model variants have 760 vertices, 447 triangles, 13 parts, and the same multiset of per-part bone-index palettes; the named falling rig has eight bones and the palettes reach index 7.

The schema-12 snapshot is `artifacts/research/game-asset-lookup-20261025-skinned-family-links-v2/asset-function-lookup.json` (31,408,128 bytes; SHA-256 `7AC6D0301AA9331F2495F07CB866D3B5CA02ECD2504224D343BB6BF43A7AD4B8`). It indexes the same nine archives, with zero script/model decode issues. Across all models, 328 associations are unique, none are ambiguous, and 1,469 remain unmatched. Of 186 skinned models, 181 resolve and five remain unmatched; a fresh palette-range scan found no resolved palette out of range. The five unresolved models are `centModelAllSeg`, `junglea_figleaf_01`, `__junglea__palmbush01`, `__junglea__plant01`, and `monkeyanimvineswingyoyo`. The centipede model reaches index 134, beyond all plausible single-rig centipede candidates; three foliage variants fit multiple 8-bone rigs with different rest poses, so palette range cannot choose one; the yoyo vine reaches index 79 while `monkeyvine` has 77 bones. These remain unresolved rather than guessed.

Animation associations remain 1,062 unique and 456 unmatched. The five model aliases do not change the animation-name/channel resolver. Archive structure and palette compatibility still do not prove visible deformation; Blender inspection remains the visual acceptance step.

The five unresolved weighted-model cases and their specific palette-range/ambiguity evidence
are summarized in [Remaining skinned model to rig associations](RIG-ASSOCIATION-OPEN-CASES.md).

### Schema 13: contained rig-name animation matches — 2026-10-25

The shared animation resolver now handles clips whose name contains a rig name rather than
starting with it. For clips without a direct rig-prefix match, it accepts a contained rig name
only when the clip's bone-channel count exactly matches that rig and only one candidate remains.
Four short archive-name forms are also recognized (`croc` → `crocadile`, `porcu` → `porcupine`,
`gennative` and `genericnative` → `native_gen`), subject to that same exact-count and uniqueness
rule. Direct name-prefix matches remain authoritative, and ambiguous or count-mismatched clips
stay unmatched.

This recovered 208 additional unique associations from the same local PC archive set: 144 clips
with a contained rig-name match and 64 with one of the explicit short-name forms. Examples include
Harry's 76-channel cutscenes, StClair's 64-channel scenes, 44-channel Croc clips, and 81-channel
Porcu clips. The resolver is shared by model preview, animation export, and the searchable asset
lookup; it does not prove channel order or visible motion.

The schema-13 snapshot is
`artifacts/research/game-asset-lookup-20261025-animation-contained-matches/asset-function-lookup.json`
(31,631,793 bytes; SHA-256 `694CE7A1C9DC15F83ADA99443B9E2D55BC43D21FB23DF236F4204D96B74344CF`). It indexes
the same nine archives, with zero script or model decode issues. Animation associations are now
1,270 unique of 1,518, including 8 prefix-tie channel-count resolutions and 208 contained-name
channel-count matches; 0 are ambiguous and 248 remain unmatched. The 328 model links and five
unresolved skinned-model cases are unchanged from schema 12. Visual preview and Blender acceptance
remain open.

### Schema 14: Nicole cutscene rig spelling alias — 2026-10-25

Schema 14 adds one explicit animation-stem alias: `nicole` clips may associate with the archived
`Nichole` rig only when the clip has exactly 68 channels, matching that rig's 68 bones. This covers
nine previously unmatched cutscene clips. The similarly named `nichole_stage2` rig has the same
full bone/rest-transform records, while the separate `nichole_AS_HARRY` rig has 76 bones and cannot
pass the channel-count guard. The alias targets the exact `Nichole` record; it does not choose a
character by approximate spelling alone.

The schema-14 snapshot is
`artifacts/research/game-asset-lookup-20261025-nicole-alias/asset-function-lookup.json`
(31,632,630 bytes; SHA-256 `91DEEB2C673F021322F9A5C259FF72B13999402FD6FBA4EDCB1F02579A973CE9`). It retains the
same nine source archives. Animation associations rise to 1,279 unique of 1,518; 217 are resolved
by contained-name/explicit-alias channel counts, no associations are ambiguous, and 239 remain
unmatched. Nine 68-channel Nicole cutscenes map to the 68-bone Nichole rig; the similarly named
four-channel `scene_73_nicole_rightarmparticle` remains unmatched. This is archive structure
evidence only; visual playback review on the Nichole rig remains open.

### Schema 15: butterfly cutscene rig suffix alias — 2026-10-25

Schema 15 adds the explicit `butterfly` → `butterflyb` animation-stem alias, again gated by an
exact channel count. Eight previously unmatched clips have three channels, matching the three-bone
`butterflyb` rig (`Butterfly`, `WingL`, `WingR`). The two Butterfly A rigs each have four bones, so
the count guard rules them out. Direct Butterfly A prefix matches remain authoritative, and the
four-channel Nicole right-arm-particle clip remains unmatched.

The schema-15 snapshot is
`artifacts/research/game-asset-lookup-20261025-butterfly-alias/asset-function-lookup.json`
(31,633,414 bytes; SHA-256 `C0A5366865B5A774C425ABBFF18FAC1BAFF05860B1611965C3CEACEE416EBB97`). It contains both
the Nicole and butterfly aliases: 1,287 of 1,518 clips now have unique structural
associations, 225 use contained-name/explicit-alias channel-count matching, none are ambiguous, and
231 remain unmatched. These are archive-backed rig associations only; visible animation still needs
preview acceptance.

### Schema 16: JungleA type2 foliage rig links — 2026-10-25

Schema 16 adds inferred rig aliases for the weighted models `junglea_figleaf_01`,
`__junglea__palmbush01`, and `__junglea__plant01`, plus their `_lod` variants through the existing
LOD fallback. All three weighted models reference palette indices 0, 2, 4, and 6, which fit the
eight-bone JungleA rigs. An offline weighted-centroid comparison puts the branched `__junglea__type2`
rig much closer to their weighted mesh vertices than the chain-shaped `__junglea__type1` rig.
The near-duplicate `__junglea__type2_groundcover` is also geometrically close, but the family names
and its separate `junglea_type2_hit_soft` / `junglea_type2_hit_hard` clips support the generic type2
rig for these resources. The comparison does not prove visible deformation; Blender/Gizmo review
is still open. Exact scores and the control model are in
[`junglea-foliage-rig-fit-analysis.csv`](data/junglea-foliage-rig-fit-analysis.csv).

The schema-16 snapshot is
`artifacts/research/game-asset-lookup-20261025-junglea-type2-model-links/asset-function-lookup.json`
(31,633,810 bytes; SHA-256 `31B9DB98DEA628C422D325CD7F455AEE5B3152ADB9B109AF880F6DA538D56B61`). It indexes
the same nine PC archives, with 334 unique model-to-rig links overall and 184 of 186 weighted
models associated; every associated skin palette is in range. Only `centModelAllSeg` and
`monkeyanimvineswingyoyo` remain unmatched. Animation association counts remain 1,287/1,518, with
zero ambiguous links. Three rigged [JungleA FBX review exports](FBX-RIG-ANIMATION-EXPORT.md#schema-16-junglea-foliage-review-exports--2026-10-25) were generated for visual inspection.

### Palette-range guard in preview and FBX export — 2026-10-25

The model resolver now refuses automatic name/alias association when any referenced skin joint is outside the candidate rig. When multiple same-name candidates exist, zero palette-compatible candidates are reported as out of range and multiple compatible candidates remain ambiguous. The model preview explains why it withheld the automatic rig. FBX export also omits the invalid skeleton/skin clusters with a diagnostic instead of silently writing weights against an undersized rig; the existing Nicole fallback is retained only when every missing palette index has one unique name-based mapping. At the schema-12 snapshot point, 181 resolved models were archive-structural matches pending visual import and deformation acceptance. Schema 16 later associates 184 of 186 weighted models; the three new foliage links are inferred and still need visual review.
## Feature investigation routine

1. Search this lookup for the feature and candidate engine calls or resource names.
2. Inspect the matching decoded entries and the relevant Gizmo parser or runtime hook to establish what the archive evidence means.
3. If the feature has no readable static reference, document that result and use a bounded live trace to identify the missing runtime link.
4. Keep the index fingerprinted to the exact game archives used and regenerate it after those archives change.

This routine prevents repeated full-archive browsing while keeping static evidence separate from live-game behavior.

## Item-grant runtime lead

The decoded table lists `HarryAddInventoryItem(resource)` and the preserved PC mod source intercepts its game-owned call at `0x4E9E51`, routing the object and resource hash through `CollectItem`. This is a game-thread grant path, not a callable address for Gizmo. See [PC item and move codes](PC-ITEM-CODES.md#game-owned-item-grant-hook) for the next investigation.

## Other player-state clues

HarryTogglePowerGloves(int) is present in the embedded function table and appears in story scripts; the preserved EIHarry.h declares m_powerGloves at derived player offset +0x19B4. The user identifies this as Super Harry, which can punch pillars in the final boss fight; Gizmo now exposes a separate experimental toggle, pending live verification of its effect and script side effects. The user thinks Fast Runner is Dash; the a03-fast_runner_init_override script assigns a move animation through SetMoveAnim but does not expose an independent unlock flag.

For the idol counter, table 6 / functions 340 and 371 decode as SetHarryIdolCount(int) and IncHarryIdolCount(). Only the increment function appears in the decoded s58-treasure grab script. The counter’s visible HUD owner and update call are still unresolved; see [idol HUD refresh research](RUNTIME-IDOL-HUD-REFRESH.md).

## Purchased player-move lead

The embedded function table includes `IsHarryRisingStrike()`, `HarryBlockAction(string)`, and `HarryUnBlockAction(string)`. A scan found candidate strings including `look`, `items`, `strike`, `sling`, `superrun`, `empty`, `pickaxe`, `tnt`, `view`, `crouch`, `sneak`, `all`, and `raft`. Per-call resolved labels in the generated caller index have a provenance gap and known mismatches; treat them as provisional until reproduced from the source lookup. See the [action-argument provenance correction](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md#action-argument-provenance-correction--2026-11-13). Unmapped strings remain unassigned. This action API is separate from the user-provided global movement-bitfield excerpt (roll, look-behind, sneak, item draw, dash, attack, jump); that excerpt's platform and PC runtime correspondence are unverified. The table also contains `HarryTogglePowerGloves(int)`. For the source-backed player fields and live-test status, see [PC item and move codes](PC-ITEM-CODES.md#pc-player-move-unlocks).

## On-screen hint message source trail

A focused read of the PC script and QuickData entries identified the swim hint copy and its script lifecycle:

- `a100_hint_swim_fast` contains `QueueDialogHint(string)` at instruction 0036 (offset `0xF6`, table 6/function 352). The same script record carries `ESDResource 0x211B74FC` and the key `a100 swimming fast hint` in its initial data.
- `a100_hint_swim_stop` contains `DismissDialogHint(string)` (table 6/function 353) and the same resource/key. `a100_hint_swim_kill` also contains a dismiss call. The disassembler does not yet trace every copied stack operand back to its source value, so this documents the matching call/key evidence rather than a full VM execution trace.
- The PC `quickdat.arc` entry `ui` contains the ASCII key at byte offset `0xEB93` and the UTF-16LE message template at `0x1F412`: `<justify align=center>Press<prompt cmd=SWIM>rapidly to swim fast!`. This is the game’s own message, with a SWIM prompt token instead of a hard-coded key name.

The key and wording are now identified from the game files. The QuickData structure is not decoded, so the key-to-value binding has not been verified by parsing its record references. A safe Gizmo-triggered route to queue or display the hint during gameplay is also still unknown; the script VM function ID is not an external callable address.

## Player action block/unblock call-site inventory

The script lookup found these callers of the two table 6 functions:

- `HarryBlockAction(string)` (function 332): `o01`, `o02`, `o03`, `o04`, `o05`, `a02`, and `s58_start_raft`.
- `HarryUnBlockAction(string)` (function 333): `o01_exit`, `o02_exit`, `o03_exit`, `o04_exit`, `o05_exit`, `a02-level_exit`, `s58`, `s58_exit`, `s58-exits51b`, and `s58_raftdone`.

The generated caller index reports a subset of action strings at individual call sites, but its per-call annotations are provisional because the exact lookup snapshot is missing and known mismatches remain. See the [per-script action map and correction](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md#vm-stack-operands-and-script-call-arguments--2026-11-13). Other literals found in the same caller scripts—including `sling`, `pickaxe`, `raft`, `tnt`, `none`, and `empty`—are not all mapped to a particular action call. Even reproducible static inputs would not identify exact bit masks or safe VM invocation addresses. Keep these script action groups separate from the user-provided global movement bitfield until source or runtime tracing connects them.

### Early item-switch access investigation — 2026-10-22

A focused reread of the `o01`/`o01_exit`, `o02`–`o05`, and `a02-level_exit`
compiled entries located the relevant call sites. The generated caller index's
specific action labels remain provisional because its annotated lookup is
missing and known conflicts are recorded above. In `o01` (stored CRC
`0x0A1F2526`), the serialized initial stack contains 23 entries, yet
instruction 0047 at byte offset `0x118` is `copy stack[24]` immediately before
`HarryBlockAction(string)` at `0x11C`; this illustrates why the operand is a
one-based active-stack position rather than a direct initial-array index. This
opcode observation does not independently resolve the value copied at that
call site. No safe Gizmo-side early-unlock action follows from these findings.
Do not invoke `HarryUnBlockAction` using an inferred VM address or a guessed ABI.

The generated caller index reports `HarryUnBlockAction("items")` for `s58_exit` and `s58_raftdone`; because its annotated source lookup is missing from the checkout, retain those values as provisional until they are re-generated. The upstream
[`ERScript` opcode definitions](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERScript.cs)
define `Copy` as copying a value from a stack slot counted from top to bottom.
That general opcode definition does not validate these particular per-script
labels from the missing annotated lookup, nor establish a safe way for Gizmo to
invoke the VM call at startup.


### Schema-16 monkey-vine animation alias — 2026-10-25

The animation resolver now maps `monkeyanimvineswingdeploy`, `monkeyanimvineswingsideways`, and `monkeyanimvineswingyoyo` to the 77-bone `monkeyvine` rig. Each archive clip has exactly 77 bone channels, and `monkeyvine` is the sole rig candidate. The rule is a name-prefix alias guarded by exact channel count; preview and FBX export share this resolver.

A fresh Release lookup was generated from the installed PC archives at
`../artifacts/research/game-asset-lookup-20261025-monkeyvine-animation-alias-release/asset-function-lookup.json`
(31,634,107 bytes; SHA-256 `45B33F9B3DE078EE6F15743C7090EB70940CE35FEB5F737C03D4329A46C39163`). It reports 1,290 uniquely associated animations, 0 ambiguous, and 228 unmatched, with zero script/model decode issues. The animation channel summaries come from `animatio.arc`; rig names and bone counts come from `characte.arc`; the association rule is in `AnimationRigAssociationResolver`.

This does **not** resolve the `monkeyanimvineswingyoyo` mesh skin. Its 62 weighted parts reference palette indices through 79, while `monkeyvine` has 77 bones, leaving indices 78–79 invalid. The mesh remains deliberately unmatched pending discovery of the full skin rig or a proven palette remap. These archive links are structural evidence only; no visual preview or gameplay acceptance was performed.

### Current Release corpus refresh — 2026-10-25

The preceding Release snapshot is preserved at `../artifacts/research/game-asset-lookup-20261025-branch-target-crossrefs/asset-function-lookup.json` (32,418,170 bytes; SHA-256 `D03B0E8DB22BFE51DA7D4D2EFB45C57A2A8FCA930A0EFBEB334C12C6A00C56B9`). The [current Release snapshot](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json) adds exact resource-key cross-reference text. It contains 3,584 scripts, 1,043 script-function records, 2,404 shaders, 1,797 models, 1,703 textures, 268 rig records, 1,518 animation clips, 2,152 audio resources (2,084 samples and 68 streams), and 1,813 sound cues. All 3,584 scripts are fully decoded in this snapshot; script and model decode issue counts are zero. The snapshot also indexes 4,612 typed initial-stack strings. All 1,813 sound cues resolve sample references, linking 2,084 distinct sample IDs.

Animation association totals in the current snapshot are 1,313 unique, zero ambiguous, and 205 unmatched. Unique evidence consists of 1,054 prefix matches, 251 contained-name/channel-count matches, and 8 channel-count-disambiguated matches. These are index associations, not proof of acceptable motion; the unmatched clips still need evidence for their rig.

The current disassemblies map all 4,562 encoded-word branch targets to either an instruction row or the end of the stream. The decoder records the word index internally so `Global` extension words do not shift the visible target cross-reference.

The opcode `NopC` label occurs in exactly two decoded instruction rows: `b15-windonrocks2` and `b15-windonrocks-1`. Both retain the raw word `000000DC`; the enum label is attributed to Helco's reference source, while runtime behavior remains unknown. This count excludes the explanatory footer repeated in every script's disassembly. The snapshot is a static archive catalog and does not establish standalone animation playback, audio output quality, or in-game execution.

### Standalone audio and animation indexes — 2026-10-25

The indexed resources are also available as sortable CSVs, independent of selecting a model in Gizmo: [animation clips](data/animation-index.csv), [sound-cue definitions](data/sound-cue-index.csv), and [audio sample/stream resources](data/audio-resource-index.csv). Every row contains the lookup snapshot path and SHA-256 so the associations can be traced to the exact archive catalog. The cue index lists its sample names and archives; the audio-resource index links exact cue names by `(archive, sample name)`. The current generated catalog has 1,518 animations, 1,813 sound cues, and 2,152 audio resources, with zero distinct cue sample assets lacking an exact audio-resource match. The animation index preserves rig association status and candidate names; unmatched entries remain unresolved rather than guessed. Regenerate all three files with [`Export-AudioAnimationIndexes.ps1`](../scripts/research/Export-AudioAnimationIndexes.ps1); the [manifest](data/audio-animation-index-manifest.json) records the source snapshot and row counts. These are discovery indexes, not playback or visual acceptance evidence.

### Model-backed animation cross-references — 2026-10-25

The shared resolver now also associates 19 clips using exact-name/model evidence plus exact bone-channel counts: six 19-channel `PogoAnim…` clips → the 19-bone `PogoStick` rig; seven 15-channel HidingBush clips → `ninjabush`; five C07 segment clips → their same-named, channel-compatible segment rigs; and `a03b_breakable_tree_idle` (8 channels) → the eight-bone `a03b_breakable_tree_falling` rig. The HidingBush target is supported by its model's named leaf-branch palettes; the idle tree model's parts share the falling variant's palette layout. The C07 clips match their same-named model/rig records. The separate 22-channel Pogo N clips remain unmatched because `PogoStickN` has 21 bones.

The refreshed Release lookup is `../artifacts/research/game-asset-lookup-20261025-animation-model-crossrefs/asset-function-lookup.json` (31,636,144 bytes; SHA-256 `87C6260821DB3F03004936C14FF39BB43C3E7CB8DE6D8F78E9F1E2F299907952`). It records 1,309 unique clip-to-rig associations, zero ambiguous, and 209 unmatched. The 19 new links use the resolver's `unique-contained-name-channel-count` method and are shared by animation preview, lookup, and FBX export. This is structural evidence; visible preview and Blender deformation remain to be accepted.

### Structured script literal index — schema 17 — 2026-10-25

The Release lookup now exposes `initialStackStrings` as structured data instead of requiring readers to scrape the disassembly. It indexes 4,612 `ESDString` values across 1,735 scripts (1,748 distinct values) and retains each initial-stack index. For example, `a100_hint_swim_fast` contains the key `a100 swimming fast hint` at stack index 3. This is compiled-script data and does not reconstruct the original source or execution semantics. The existing `strings` field remains reserved for a separate script string table; that table is absent in this PC corpus, which is why it previously appeared empty.

The schema-17 snapshot is `../artifacts/research/game-asset-lookup-20261025-script-literals/asset-function-lookup.json` (32,217,503 bytes; SHA-256 `C066F3C201CCF940B06B6B5DBA9EE38CC78437409FEBD03143260AB4C491A470`). It preserves the prior association totals: 1,309 unique animation-to-rig links, 0 ambiguous, 209 unmatched; 184 of 186 weighted models are associated, with only `centModelAllSeg` and `monkeyanimvineswingyoyo` still unresolved.

The 209 remaining unassociated clips are broken out in the [`unmatched animation review CSV`](data/unmatched-animation-rig-review.csv). It lists same-channel rigs for prioritization only; no clip is associated solely from a channel-count match. The report is generated from the schema-17 snapshot by [`Export-UnmatchedAnimationRigReview.ps1`](../scripts/research/Export-UnmatchedAnimationRigReview.ps1). A separate 2026-10-25 exact model-name plus resolved-rig channel-count sweep found no additional safe candidates among the 209 unmatched clips.
### Schema-18 model-tail census — 2026-10-25

The shared model reader now records its byte offset after the supported geometry command stream. Schema 18 adds trailingByteCount to each model record: the byte count left after that known geometry parse, not a claim that the remaining model payload has been decoded. The Release build parsed the supported geometry prefix for all 1,797 model entries with zero parser errors; all 1,797 also contain opaque trailing bytes, 95,957,000 bytes total. The largest remainder is 2,217,439 bytes. The source models.arc fingerprint is f6c29545001decb78b051de6b576524071c465718139d8b995a4b01198a1d963.

For the remaining unmatched weighted asset, centModelAllSeg has 27,915 trailing bytes. monkeyanimvineswingyoyo has 84 trailing bytes, as do the three skinned monkey-vine model variants. Across those four 84-byte tails, the last 20 bytes are identical and the first 64 vary; no field meaning is assigned from that pattern. This opaque tail does not resolve the centipede hierarchy.

The schema-18 [weighted-model rig crosswalk](data/skinned-model-rig-crosswalk.csv) expands the archived snapshot into one auditable row for each of the 186 skinned models. It records historical counts: 105 direct-name, 5 known-alias, 74 inferred-alias, and 2 unresolved. The current schema-19 crosswalk adds per-model skin-palette offsets, so compatibility is evaluated after the documented mapping.

### Schema-19 skin-palette offsets — 2026-10-25

The current [schema-19 Release snapshot](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json)
indexes all nine PC archives with zero script/model decode issues. It records 1,313 unique
animation-to-rig links, 0 ambiguous, 205 unmatched; among 186 weighted models, 105 resolve by exact
name, 5 by known alias, 75 by inferred alias, and 1 remains unresolved.

Schema 19 adds `skinPaletteOffset` to each model rig association. The yoyo-vine mesh uses a
model-specific -4 offset to the 77-bone `monkeyvine` rig; the preview and FBX export paths apply this
offset to a copied skin palette after validating every mapped index. The source mesh bytes and
weights are unchanged. The latest weighted-model crosswalk records raw and mapped index ranges and
shows 185 of 186 skinned models linked to in-range rigs; `centModelAllSeg` remains unresolved because
the composite centipede bone hierarchy is unknown. Rig association and palette fit remain structural
evidence; visual deformation is not yet accepted.

### Exact scene actor aliases — 2026-10-25

Two previously unmatched scene clips now have narrow, exact-key associations in the shared resolver.
`scene_18_qclaw_final` has 54 channels; the `quickclaw` model is linked to its 54-bone `quickclaw`
rig. `qclaw` is the actor token in that exact clip name; the competing same-channel
`MonkeyBabyModel` candidate does not match the actor token. `scene_59_1_mole` has 60 channels and
uses the actor token `mole`; the PC model `themole` is linked to the 60-bone `themole` rig, while the
other same-channel candidate is `scarabmodel`. Both rules require the full normalized clip key and
exact channel count, so they do not broaden matching to other scene clips. The refreshed lookup
reduces unmatched clips from 207 to 205, with zero ambiguous associations; all nine PC archive
fingerprints are unchanged. These are archive/model-structure associations only. Visual playback on
the selected models remains unverified. See the [current lookup](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json),
[unmatched review](data/unmatched-animation-rig-review.csv), and
[shared resolver](../src/Gizmo86.Core/Models/AnimationRigAssociationResolver.cs).

The [schema-18 contract](schemas/game-asset-function-lookup-v18.schema.json) is preserved. The
current [schema-19 contract](schemas/game-asset-function-lookup-v19.schema.json) is also referenced
as the [latest lookup schema](schemas/game-asset-function-lookup.schema.json).

### Scene-71 StClair clip spelling alias — 2026-10-25

The `scene_71_stcaire` animation is now associated with `StClair` by a narrowly gated alias.
The clip has 64 bone channels, matching StClair's 64-bone archive rig; the unmatched-clip review
lists StClair as its only same-channel rig candidate. The sibling scene-71 clips separately resolve
to Harry (76 channels) and Pusca (74 channels), which corroborates that the suffix names a scene
character rather than a generic asset. Channel count is used only to confirm the spelling alias;
it does not independently associate unknown clips. The refreshed 207-row candidate CSV also lists
resolved peers from the same numbered scene as context without inferring any other assignments.

### Toppling-totem idle clip alias — 2026-10-25

The 12-channel `b03_anim_toppling_totem_idle` clip now resolves to the only 12-bone rig in its
model family, `b03_anim_toppling_totem_fall`. The sibling fall animation resolves by exact prefix,
and the matching fall model has 23 skinned parts, a 12-bone model-name rig association, and in-range
palette references to bones 2–11. This supports a guarded same-object animation link; the idle clip
still needs preview acceptance for visible motion.

### Installed PC script opcode census — 2026-10-25

The [schema-19 lookup](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json)
contains 122,616 logical instruction rows across 3,584 decoded scripts. A generated census records
the count for every low-nibble opcode and fingerprints the source snapshot in each CSV row. The
installed corpus has no logical instruction rows for `0x9`–`0xB` or `0xD`–`0xF`; `0x4` appears only
as the consumed continuation word for `Global`, 1,462 times. This establishes absence in this PC
snapshot only, not invalidity in another build. Regenerate the [CSV](data/pc-script-opcode-census.csv)
and [manifest](data/pc-script-opcode-census-manifest.json) with
[`Export-ScriptOpcodeCensus.ps1`](../scripts/research/Export-ScriptOpcodeCensus.ps1).

### Readable script and shader text export — 2026-10-25

`gizmo86 lookup export-text <asset-function-lookup.json> <out.txt> [scripts|shaders|all]`
exports the lookup's decoded script disassemblies and/or structured shader descriptions as one
UTF-8 text file. Each section is labeled with its archive entry name and stored CRC; the file header
records the lookup path, schema, generation time, and SHA-256. The command refuses to replace the
input lookup or an existing output file. It exports only the text already decoded into the lookup;
it does not rewrite archives or reconstruct original script source. The current [full text export](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt)
contains all 3,584 scripts and 2,404 structured shaders (18,174,365 bytes; SHA-256 `1CB4A39AEC8E46D77028EDDCCABE7B4B191145BE0FCE7A81F5C66E409322A6FD`). `lookup search` remains
the faster way to locate terms without exporting the full text.

### Exact script resource-key cross-references — 2026-10-25

The script disassembler now compares each decoded `ESDResource` key with exact `StoredCrc`
values in readable ARC entry tables. It reports all matches, preserving collisions and raw keys;
unreadable archives and unmatched keys are labeled. The CLI lookup and text export therefore make
matched archive entry names searchable, and the Gizmo script Text view shows the same cross-reference.
The lookup JSON shape is unchanged; only the decoded `disassembly` strings gain this additional
read-only note. This is a key-name lookup, not a typed reference graph: it does not prove which
resource is used at a particular call site or what a VM function does. See the [script-format
notes](formats/scripts.md#exact-archive-resource-key-cross-reference) and the new
[script resource-key catalog snapshot](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json) (schema 19, 33,941,265 bytes, SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`). It retains 3,584 fully decoded scripts and all nine installed archive fingerprints unchanged from the prior snapshot. A new [script-only UTF-8 export](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts.txt) (14,411,695 bytes, SHA-256 `4229B3D1D5D05CC0139FC90091A417DD0E2AE27C02C64FA1022DAC0F42A0670C`) carries the same matches for full-text search. The current [combined scripts and shaders export](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt) is 18,174,365 bytes (SHA-256 `1CB4A39AEC8E46D77028EDDCCABE7B4B191145BE0FCE7A81F5C66E409322A6FD`). The `stclair_setup` example is documented with its collision set in the [script format notes](formats/scripts.md#exact-archive-resource-key-cross-reference).
