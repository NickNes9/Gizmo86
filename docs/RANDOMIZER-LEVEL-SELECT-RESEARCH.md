# Randomizer mode and choosing a level

Research date: 2026-10-21. This note separates shipped project references from verified PC-game behavior.

## Findings

### Existing community randomizer materials

- The [blupeecounter/PTLE-Manual-Archipelago project](https://github.com/blupeecounter/PTLE-Manual-Archipelago) is an Archipelago **manual**: it models game rules and checks its data, while the player follows a PDF. It does not randomize the PC game's files or load a selected level. See [the external-reference audit](EXTERNAL-REFERENCES.md#2-blupeecounterptle-manual-archipelago--an-archipelago-manual) and [research links](RESEARCH-LINKS.md).
- The local collection contains two different 108,544-byte `Randomizer.asi` builds. Their PE imports include file, text parsing, and shuffle routines; both export `gizmodInstance` and `pluginInstance`. No source or licence is recorded, the installed PC copy has no known ASI loader in the audited paths, and neither plugin was executed. This is a lead for studying an existing randomizer, not evidence of a supported level selector or a safe integration route. Full measurements are in [EXTERNAL-REFERENCES.md, section 4](EXTERNAL-REFERENCES.md#4-_programsgizmod--the-finding-that-changes-the-v2-picture).
- The game's own `Start.exe` configuration utility was string-inspected. Its recorded controls cover graphics, player input, a selected gamepad, and a live `Gamepad Axis` readout; no level chooser or Randomizer control was found. A string scan cannot rule out an undocumented command-line or runtime mechanism.

### Game script metadata

The embedded `ScriptTables.json` contains script-VM function names and signatures for `GetCurLevel()` (resource return), `LoadLevel(resource)`, and `StartLevel(resource)`. The decoder shows compiled script calls and their metadata; it is not the game script interpreter, a native function address table, or an externally callable API. Existing scripts and current-level telemetry can help identify resource names, but these names alone do not make a safe level-load call from Gizmo.

The generated asset/function lookup has 129 decoded script records calling
`LoadLevel`, 13 calling `GetCurLevel`, and 4 calling `StartLevel`. These counts
give a practical static starting set for tracing resource names and level
transitions. They are corpus caller counts, not runtime call counts, and do not
resolve argument values, game-thread requirements, loading state, or safe native
entry points. The executable load route remains unverified.

The public [Helco/Pitfall reference repository](https://github.com/Helco/Pitfall) supplies the embedded function-name table. Gizmo's [script-format notes](formats/scripts.md) document the attribution and the limits of the disassembly.

### Archived PC mod source gives a concrete transition-hook design — 2026-10-22

Read-only inspection of the archived [DaveUltra/ptle](https://github.com/DaveUltra/ptle) source tree found an earlier PC Randomizer/ModLoader implementation that uses a game-thread load hook:

- `Mods/PTLE_Mods/src/ModLoader/dllmain.cpp` wraps the native `LoadLevel` call, constructs `LoadLevelEvent(requestedLevelCRC, previousLevelCRC)`, dispatches it to registered listeners, copies the possibly changed destination and previous-area CRCs back, then calls the original loader. The source wires the wrapper at fixed VA `0x5ECC70`; it identifies the original method at `0x5EBA90`.
- `Mods/PTLE_Mods/src/Randomizer/main.cpp` registers a `LoadLevelEvent` listener and changes the transition's target and previous-area CRC before the original load proceeds. It also listens for `LevelLoadedEvent` for post-load state corrections. Its header describes this as the entrance-randomizer path.
- The same plugin writes its configured `startingArea` at fixed VA `0x5EB9E6`, with a comment calling this the new-game starting-area patch. This is a static, build-specific patch site, not evidence of a general callable `StartLevel` API.
- The generated game-script lookup has `PitfallStartLevel` with resource `0xB8D5CE86` (Mouth of Inti); `PitfallStartLevel_25`, `_50`, and `_75` use `0x99885996` (Ruins of El Dorado / Supai) and print a matching “Skipping to 25/50/75%” message. These are authored progression/skip wrappers, not a user-selectable arbitrary-level interface.
- In the same source tree, `Randomizer/rando/item_rando.cpp` registers `CollectItemEvent` and `CollectIdolEvent` listeners. It cancels a normal pickup when a shuffled mapping applies, then calls the game-owned item unlock or idol-count routine for the replacement; it also changes the spawned pickup model to match. This is a concrete item-shuffle design lead, but the event hook and fixed native calls belong to that mod's loader and have not been validated in current Gizmo.

This changes the feasibility assessment: a transition-time level choice is **source-backed as an architecture previously used by a PC mod**, rather than merely hypothetical. It does not establish a safe integration point in the current Gizmo build. The archived addresses are not yet matched to the active executable fingerprint; the old Randomizer source is not known to produce either collected opaque `Randomizer.asi`; and no code from that source was executed. A current Gizmo implementation still needs exact-build call-site/signature checks, a safe game-thread dispatch, correct previous-area/entrance handling, and runtime validation across new game, ordinary exits, retries, and loading screens.

The installed PC executable was inspected read-only on 2026-10-22. It is PE32 with image base `0x400000`; `.text` has virtual size `0x55A000` but only `0x1B6400` raw bytes in the packed disk image. The archived `LoadLevel` call site VA `0x5ECC70` maps to RVA `0x1ECC70`, beyond those on-disk bytes. Thus a disk hex check cannot establish whether this hook still matches; use a fingerprinted loaded/unpacked image or a bounded in-memory trace before any patch.

The source header credits the original Randomizer mod to Avasam and creepy koala (`@wossnameGitHub`); the archived repository is [DaveUltra/ptle](https://github.com/DaveUltra/ptle). This evidence is credited as research and no third-party source was copied.

The complete installed archive entry inventory and Gizmo CRC/display-name table are recorded in [PC level list](PC-LEVEL-LIST.md).

## Conclusion

There is no verified built-in level selection feature in the reviewed configuration utility, and no safe level-load route has been demonstrated in the current Gizmo build. The archived PC mod source proves a prior game-thread transition-hook design, so a Gizmo route now has a concrete implementation reference. Keep the current Randomizer control disabled until its hook is matched to the active executable and runtime behavior is proven.

### Reusable route-candidate data — 2026-10-25

`scripts/research/Export-RandomizerRouteCandidates.ps1` combines the two local PC connection CSVs into `docs/data/pc-randomizer-route-candidates.json`. Each record keeps the original source, endpoint aliases and resolution evidence, direction state, and a verification label. Archive map pairs remain explicitly distinct from user-reported links and direction refinements. Every current record now also carries `traversalEligible: false`; the schema rejects a true value until a future schema version defines a reviewed, PC-runtime-verified route. This prevents a randomizer from treating a map pair or user-reported path as an executable transition by default. The JSON Schema at `docs/schemas/pc-randomizer-route-candidates.schema.json` is suitable for future map/randomizer tooling; it does not authorize or perform a game transition. Regenerate it after updating either source CSV.
A synchronization audit on 2026-10-25 compared the generated candidate JSON, both source CSVs, and the level graph. The candidate file contains 74 assertions: 55 local archive-map pairs, 17 user-reported links, and 2 user-reported direction refinements. All 19 user CSV records are represented. The graph shows 72 edge pairs because the two direction refinements annotate existing archive edges rather than adding edges. The source SHA-256 values are `29df481e23e394f898007a3769ec64714e076831852297205b5b5aa29ecd93b1` (archive map CSV) and `26f3afb2fce022873b7da7d1f4c6ebf144138814da0ea8fbbbb58cb49fd447d7` (user-reported CSV); both match the hashes recorded in the generated JSON. This proves source-to-artifact synchronization only, not in-game route validity.

The 2026-10-21 static caller-count pass narrows the next inspection set to 129
`LoadLevel`, 13 `GetCurLevel`, and 4 `StartLevel` script records. The 2026-10-22
archived-source pass identifies a prior mutable load-event hook and a fixed
new-game starting-area patch. Together they support continued implementation
research but still do not supply a verified current-build Gizmo invocation.
Item shuffling stays downstream of the verified game-owned item grant path.

## Next validation steps

1. Obtain or capture a fingerprinted loaded/unpacked image from the supported PC executable, then compare the archived source's `LoadLevel` call site, starting-area operand, item-switch Boolean, and surrounding instruction bytes. The packed disk EXE cannot validate these addresses.
2. If the transition hook still matches, trace a normal transition on a disposable save and verify both requested and previous-area CRCs, loading lifecycle, rollback, and vanilla pass-through before implementing level selection.
3. Trace the archived item-switch Boolean across a natural unlock and after a level load; do not expose the candidate control until polarity, initialization, persistence, and item-wheel behavior are confirmed.
4. For item randomization, compare the old collection-event mapping against Gizmo's existing game-owned grant path and verify that original pickups, save state, quick slots, presentation, and story gates remain consistent.
5. Continue inspecting both opaque `Randomizer.asi` files' strings, data sections, and call patterns without loading or executing them. Their relationship to the source tree is unknown.
6. Only after those gates pass should the Randomizer UI expose level selection, seed/rules, or item shuffling. Keep vanilla launch as the default and make experimental behavior opt-in.

## Sources and evidence

- `D:\Games\Pitfall - TLE\Start.exe`: local configuration-utility string inspection, 2026-10-21; not a complete behavioral audit.
- `src/Gizmo86.Core/Scripts/ScriptTables.json`: embedded VM function-name/signature metadata.
- `artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json`: generated decoded script corpus and caller index; rebuild against the active game data if archive hashes differ.
- [Helco/Pitfall](https://github.com/Helco/Pitfall): source of the embedded function table; see [script format provenance](formats/scripts.md).
- [blupeecounter/PTLE-Manual-Archipelago](https://github.com/blupeecounter/PTLE-Manual-Archipelago): manual pack, not a PC executable randomizer.
- `artifacts/` collection inventory and PE inspection records: two distinct local `Randomizer.asi` builds; see [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md).

## 2026-10-23 — Avasam world, transition, entrance, and memory-watch references

Read-only review of the user-supplied [Avasam/ptle-tools repository](https://github.com/Avasam/ptle-tools), its [world_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json), [transition_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json), [Dolphin Memory Watches folder](https://github.com/Avasam/ptle-tools/tree/main/Dolphin%20Memory%20Watches%20%28DMW%29), [entrance-randomizer PR #51](https://github.com/Avasam/ptle-tools/pull/51), and user-supplied [randomizer logic spreadsheet](https://docs.google.com/spreadsheets/d/1NKVnWaJ3GNRyg4xnFV_zQFu2xYZjqSfS3P9DpTJUlq4/edit?gid=0#gid=0) found:

- world_infos.json contains 90 archive asset names; all 90 match the local PC archive inventory, case-insensitively. All 62 entries in Gizmo's current PC CRC/name table also match a CRC in the community file. This is a useful crosswalk for level labels and asset identity, not proof that every listed level is loadable or playable. Some human-readable labels differ, so retain the PC table as the current app label source unless a specific alias is reviewed.
- transition_infos.json describes 62 areas and 132 directed exits, with default entrances and access requirements. Treat it as a candidate graph: the accompanying community spreadsheet is visibly incomplete, with most check-logic rows marked unvalidated and an unfinished area-logic placeholder. Route conditions and PC runtime behavior remain unverified.
- PR #51 is open and unmerged. Its proposed Dolphin script scans memory for a stable previous-area value and corrects several transition identifiers. The author describes it as a provisional workaround; the addresses and code are for Dolphin/GameCube and do not identify a PC hook.
- The DMW set is explicitly for NTSC GameCube. Parsing the US watch file exposed 113 named watch entries covering concepts such as current area/loading, player position and state, inventory/item ownership and selection, ability flags, FPS, and effectors/debug state. These names suggest useful telemetry categories to investigate in PC sources; the memory addresses and Gecko/Action Replay codes must not be copied into PC Gizmo.
- The spreadsheet's check/area logic is a community research lead, not an authoritative route specification. Its validation columns show 8 checked versus 33 unchecked rows in one check column and 3 checked versus 75 unchecked in another; area logic contains 28 rows plus an explicit “need to complete area logic” placeholder.

**Use in Gizmo:** the world/transition data can seed a separately attributed candidate level graph and help prioritize PC level-name crosschecks. Before using a route for randomization, verify its source and destination against the PC game's transition resources or a controlled PC runtime trace. The DMW categories can guide a PC telemetry lookup, but each signal and address needs independent PC evidence. No third-party code or data was copied into the app.

The DMW-to-PC comparison is recorded separately in [DMW-to-PC telemetry crosswalk](DMW-TO-PC-TELEMETRY-CROSSWALK.md). It distinguishes existing PC telemetry from open loading, action-gate, item-wheel, and debug-state questions; console addresses are not reused.

## 2026-10-25 — Archived community route crosswalk for the PC level graph

An offline pass over the preserved `DaveUltra/ptle` transition file at `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/Randomizer/config/Randomizer/transition_infos.json` produced [machine-readable community candidates](data/pc-community-transition-candidates.json) and the [route-candidate schema](schemas/pc-community-transition-candidates.schema.json). The source file's `Randomizer/main.cpp` credits the original mod to Avasam and creepy koala (`@wossnameGitHub`). The export script is [Export-CommunityTransitionCandidates.ps1](../scripts/research/Export-CommunityTransitionCandidates.ps1).

This archived snapshot has 62 areas and 131 directed exits. Every area and exit CRC resolves to one of the 62 PC entries in `PC-LEVEL-LIST.md` and matches the `PcLevelNames.cs` CRC/name table. Six source labels differ from Gizmo's current PC display label, including `Ruins of El Dorado (Jaguar)` versus `Ruins of El Dorado (Supai)` and `Plane Crash (CUTSCENE)` versus `Plane Cutscene`; the graph shows the PC label and keeps the source label in its record details. The earlier review of the separately supplied Avasam `ptle-tools` snapshot reported 132 exits. These archived versions differ by one record, so the map preserves the local file's 131 without inventing a missing route.

The graph now has a separate dotted-amber filter for these directed community candidates. It retains source requirements verbatim and fingerprints the transition file, PC level crosswalk, and runtime name table. Every route has `traversalEligible: false`: neither the direction nor the access condition is verified in the installed PC game, and these candidates must not drive randomizer logic until runtime-checked.



### Unified declarative PC world model — 2026-10-25

`docs/data/pc-randomizer-world-model.json` is generated by
[`Export-PcRandomizerWorldModel.ps1`](../scripts/research/Export-PcRandomizerWorldModel.ps1) and described by
[`pc-randomizer-world-model.schema.json`](schemas/pc-randomizer-world-model.schema.json). Schema version 2 consolidates the 90-entry installed PC level inventory, the 62-entry exact `levels.arc` StoredCrc to `PcLevelNames.CurrentLevel` crosswalk, and 205 separately attributed route assertions: 55 installed QuickData map pairs, 19 user-reported assertions, and 131 archived community transition candidates. Each route retains its original source row/record and verification state. The archived community access requirement is kept as source data, not interpreted as a PC rule.

The catalog preserves the 28 archive entries that have no current-level name as archive-only records. The three QuickData warp labels and unresolved `s58a` point remain map-marker/unresolved endpoints, not fabricated levels. Community default-entrance candidates and alternate source labels are retained on their matching PC levels. All 90 entries remain `loadabilityStatus: unverified`, and all 205 current route assertions have `traversalEligible: false`. Schema v2 can represent a verified directed PC route, but only when `docs/data/pc-randomizer-runtime-verifications.json` contains a matching proof record with the executable SHA-256, capture SHA-256/reference, observation time, exact source/destination CurrentLevel CRCs, and observed transition trigger. The generator rejects unknown/duplicate route IDs, unresolved endpoints, CRC mismatches, and undirected assertions. The separate ledger is empty today, so no route is enabled. This gives future randomizer work a concrete evidence gate without implying any current path can be loaded or traversed.

Regeneration checks the embedded source hashes, enforces the exact 90/62 catalog counts, verifies the runtime CRC/name table, and cross-checks community area, default-entrance, and transition CRC/name pairs against the local PC crosswalk. Input provenance includes `PC-LEVEL-LIST.md`, `PcLevelNames.cs`, both connection CSVs, both candidate datasets, the archived transition source, and the runtime verification ledger. The ledger format is described by [`pc-randomizer-runtime-verifications.schema.json`](schemas/pc-randomizer-runtime-verifications.schema.json). Credit for the archived DaveUltra/ptle source remains Avasam and creepy koala (`@wossnameGitHub`); no third-party implementation was copied.

To add a future observation, use an existing `recordId` from the route-candidate JSON and append an entry to the runtime verification ledger only after a natural in-game transition has been captured. Record the exact source and destination `CurrentLevel` CRCs, the launched PC executable SHA-256, the capture file SHA-256 and reference, the UTC observation time, and the action that triggered the transition. Regenerating the world model cross-checks those values against the directed route before it marks that single assertion eligible. This ledger describes evidence; it does not call or perform the transition, and it does not enable a Gizmo control.

### Reproducible seed foundation — 2026-11-06

`Gizmo86.Core.Gameplay.RandomizerSeededOrder` defines a versioned seed contract independent of `System.Random`. The CLI command `randomizer preview <pc-randomizer-world-model.json> [seed] [--mode vanilla|modded] [--items grant|no-items]` emits a deterministic ordering of the 62 PC-named level candidates; omit the seed to generate a replayable `G86-...` value, or pass a fixed seed to reproduce the same result. The preview records the source-model SHA-256, algorithm version, and canonical ruleset-profile fingerprint. The initial profile choices represent Vanilla/Modded and Grant/No Items, defaulting to Vanilla plus Grant. Stable level IDs are ordinal-sorted before a SHA-256 counter stream drives Fisher–Yates, with rejection sampling for unbiased indexes. Separate stream names reserve independent sequences for future level, logic, and item domains.

This is a planning preview only. The selected profile scopes its deterministic candidate-order stream, but does not filter the candidate pool or apply route/item rules to the game. All 205 route assertions remain `traversalEligible: false`, runtime verification count is zero, and all 90 archive entries remain loadability-unverified. The output does not load or redirect a level, apply gameplay rules, shuffle items, alter a save, or patch the game. The implementation and command are described in [reproducible randomizer seeds](RANDOMIZER-SEEDS.md). Next step for playable randomization is to collect exact PC transition proofs and define rule constraints; item logic follows only after its collection and game-owned grant path are runtime verified. The placement-versus-existing-pickup distinction is documented in [user-placed world pickups](RANDOMIZER-PICKUP-PLACEMENT.md). No third-party randomizer implementation was copied.

### PC level-load and entrance candidate correlation — 2026-11-19

Read-only analysis of the installed PC `Game/data` and the generated 2026-10-25 script caller index adds a more precise distinction between an area, a route, and a possible arrival marker:

- The PC loader call observed in `docs/PC-LOAD-REQUEST-TRACE-2026-11-16.md` takes a destination value and a byte transition option. It does **not** take two level CRCs; the previous-area CRC described by the archived mod source is not an argument established for this PC call site. The observer preserves both arguments and forwards them unchanged.
- The community `defaultEntranceCrc` is a **previous-area** link. For example, Crash Site's candidate default entrance points to Plane Cutscene, and Jungle Canyon's points to Crash Site. It does not identify a specific door or spawn marker inside the destination.
- The first caller-index pass found 130 `LoadLevel` rows. A fresh typed-stack pass on 2026-11-19 found 133 call sites: 110 resource arguments resolve statically, of which 60 match the current-level catalog and 50 do not; 23 inputs remain unresolved. The installed `levels.arc` contains 90 entries. Matching a CRC to the level catalog still does not prove that the destination can be loaded safely.
- A corrected typed-stack pass resolves the separate `GetMarkerPos` resource inputs. For example, `a03_exit_a03b_to_a60a` requests Jungle Canyon (`0xDEDA69BC`) and calls `GetMarkerPos` with `0x1F53D4D8`; `a03_exit_a03c_to_a60d` requests Punchau Shrine (`0x38C7AE7D`) and calls it with `0x865A8562`. These replace the earlier provisional marker values in this note. The marker CRCs are **entrance candidates**, not runtime-verified arrival positions.
- `a03_exit_a03a_to_a50a` is an important unresolved case: its caller index labels the `LoadLevel` input `0x6854E44E`, which has no matching entry in the installed PC ARC index, despite the script name suggesting `a50a`. This is not sufficient evidence that an `a50a` level exists or is loadable.

For later routing, use a stable authored-route key such as `(source script entry, LoadLevel instruction offset)` and retain the exact requested resource CRC. Store any `GetMarkerPos` resource separately as an unverified arrival-marker candidate. Do not use `defaultEntranceCrc` as that marker ID, and do not mark any route eligible until a live capture correlates the requested resource, marker lookup, post-load `CurrentLevel`, and arrival position.

The most promising game-owned load path in DaveUltra's Ghidra database is `Script_LoadLevel` (`0053e0e0`), which pops a script resource and calls the game's loader helper; `Script_GetMarkerPos` is catalogued at `0053e350`. That database is not the installed executable and those addresses are research labels only. The current helper observer only records/forwards existing transitions. Neither it nor the randomized-order preview provides a manual level-load control.

**Next step:** compare those VM functions and the native loader against a fingerprinted loaded image of the supported PC executable, then capture one natural transition with requested CRC, transition byte, marker resource, resulting `CurrentLevel`, and arrival XYZ. Only after that should a game-thread dispatch prototype be considered. Directly calling the loader from Gizmo's UI thread is not a safe manual-load design.

### Post-V1 manual-load prototype kickoff — 2026-11-19

V1.0.1 is now published. The current Randomizer workspace remains an offline
seed/order preview; it has no runtime load action. The native PC bridge has a
build-fingerprinted observation hook at the natural `LoadLevel` call site. It
records the requested destination and transition byte, then forwards both
unchanged. This is a useful game-thread rendezvous point for a *next-transition
override* prototype, but it cannot by itself start an immediate load while the
player is standing in a level.

The current evidence supports three different values, which must remain
separate in any manual-load design:

1. **Area resource** — the destination argument seen by the native loader.
2. **Transition option** — the loader's byte argument; its exact gameplay
   meaning is still unknown.
3. **Arrival marker candidate** — a separate resource used by a route script's
   `GetMarkerPos` call. It is not the community `defaultEntranceCrc`, which is
   a previous-area link.

The first executable prototype should be split into two stages. Stage A can
queue a one-shot destination override and consume it only inside the existing
fingerprint-validated game-thread loader hook. It should be opt-in, pass
through untouched when no request is queued, and reject any resource that is
not in a separately reviewed loadable-resource allowlist. This would test the
core randomizer behavior at the next ordinary transition; it is not the same as
an immediate level jump. Stage B, the requested immediate manual load, needs a
verified game-thread dispatch point for a game-owned script/load request plus
an independently validated arrival marker. No UI-thread call to `LoadLevel`
should be made.

Before either stage is exposed in Gizmo, collect one natural PC transition for
the exact supported executable and correlate: executable fingerprint, source
`CurrentLevel`, loader destination, transition byte, any marker lookup,
post-load `CurrentLevel`, and arrival XYZ. First prove vanilla pass-through,
then one known destination with its known route marker, recovery after a failed
request, and that the request is consumed once. Keep the current 90-level
catalog as a display catalog: only 33 distinct archive resources presently
match static script targets, while 50 caller values are unmatched and 20 have
no static target. None of those counts makes a level loadable by itself.

**Prototype result so far:** the load interception point and one-shot
next-transition strategy are identified in source, but no manual-load code or
control has been added. Immediate level loading remains blocked on finding and
proving a game-thread dispatch route and a correct marker contract. The next
useful evidence is one controlled natural transition from the published game
build with the request trace enabled; that evidence can decide whether Stage A
is ready to implement without conflating it with Stage B.

### Typed PC entrance-candidate index — 2026-11-19

The current installed PC archives were re-indexed with Gizmo's bounded typed
stack walker, producing the local lookup at
`artifacts/research/game-asset-lookup-20261119/asset-function-lookup.json`.
It decoded all 3,584 script entries without a script decode error. The pinned
`scripts.arc` SHA-256 is
`CE331F516A50801187642072EB01D063FBD731EB8A5850014FB5E108200FFA61`; the
lookup SHA-256 is
`A05373DB574A5DF87D26678CB954DE01A65C9B2105DE739E4C466C26468521FB`.

[`pc-load-script-candidates.json`](data/pc-load-script-candidates.json) records
each of the 133 `LoadLevel` call sites by a stable script-CRC plus instruction-
offset key. The typed stack walk resolves 110 destination resource inputs;
60 calls match Gizmo's PC current-level catalog, while 50 statically resolved
resource IDs have no catalog name. The remaining 23 calls have no single static
input proven across the decoded paths. It also finds 90 `GetMarkerPos` call
sites and resolves 86 marker resources. Seventy-eight entries contain exactly
one statically resolved `LoadLevel` input and one statically resolved
`GetMarkerPos` input in the same script, so they are useful paired candidates
for review. Four scripts contain multiple load/marker calls and need their
individual control flow reviewed before pairing.

The candidate generator is
[`Export-PcLoadScriptCandidates.ps1`](../scripts/research/Export-PcLoadScriptCandidates.ps1).
The table keeps destination and marker CRCs in separate fields, stores the
instruction offsets, and includes a source-level name only as a script-name
prefix clue. It leaves every route `runtimeVerified: false` and
`traversalEligible: false`. Static stack resolution means the same typed value
was known on every decoded reachable path; the decoder does not run the game or
evaluate conditions. The marker values must not be mislabeled as previous-area
CRCs or as proven spawn locations.

This is the first useful entrance-ID inventory for a manual-load prototype. It
does not make an immediate load safe: a prototype must still dispatch through
the game thread, load a catalog-backed destination, use the paired marker when
one exists, and correlate the actual post-load `CurrentLevel` and Harry XYZ in
a runtime capture. Resource IDs without a catalog name and scripts with
ambiguous call pairs stay out of the first allowlist.

The decoded route-script sequence also constrains what can be claimed about the
marker: these scripts call `GetMarkerPos` and pass its returned vector to
`SetHarryWalkToTarget`. That confirms the marker supplies a walk target in the
route flow; it does not, by itself, prove that the marker selects Harry's spawn
point. The first runtime trace should therefore record the requested area and
marker separately, then compare the post-load player position before naming a
marker an entrance/spawn selector.
