# Gameplay script controls and free-camera research

**Status: full script corpus audited; runtime script invocation and free-camera control remain unimplemented.** This is a static research result for the installed PC edition. Script calls show capabilities used by the game, not public functions Gizmo can call directly.

## Scope and method

Inspected 2026-10-22 using the complete generated lookup at [asset-function-lookup-20261020](../artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json), then spot-checked the camera and player call sites against their compiled disassemblies.

The installed file is D:\Games\Pitfall - TLE\Game\data\scripts.arc, 1,452,829 bytes, SHA-256 CE331F516A50801187642072EB01D063FBD731EB8A5850014FB5E108200FFA61. It matches the script archive fingerprint in the lookup.

The lookup contains 3,584 entries; all 3,584 decoded completely, with zero partial decodes. The function table resolved every call index. The corpus has 407 distinct call labels and 12,011 script-entry-to-call-label references. The lookup stores unique call labels per script, so repeated calls to the same function inside one script count once in that figure. Two opcode occurrences remain explicitly unclassified; the decoder leaves them visible rather than inventing meanings.

The disassembly is compiled data, not the original source. The embedded function names and signatures were compared with Helco’s Pitfall reverse-engineering repository; Gizmo’s bounded decoder is separate. See [script format and provenance](formats/scripts.md) and [source attribution](SOURCE-ATTRIBUTION.md).

A corpus-wide keyword sweep of all script names and disassemblies found no explicit debug, console, or free-camera script. The seven entries containing cheat wording are a mix of Atari emulator cheat-code handling, console-specific PS2/Xbox/GameCube dialogue keys, and a “you win, cheater!” message. This narrows the script-derived leads; it does not rule out engine-level debug features or executable input handlers.

## Useful game capabilities found across the corpus

The counts below are how many script entries reference a function. They are not gameplay execution counts.

| Area | Script evidence | Potential Gizmo use | Confidence and limits |
| --- | --- | --- | --- |
| Inventory grants and removal | HarryAddInventoryItem: 13; HarryRemoveInventoryItem: 5; HarryQueueInventoryItem: 24; HarrySetQuickItem: 5 | Build named grant/remove/equip actions around the existing game-owned item route. A developer panel could show ownership and quick-slot state separately. | Calls are part of scripted rewards and cutscenes. The VM function IDs are not external addresses; Gizmo should use a guarded game-thread route with readback. |
| Handbook moves and action gates | HarryAddHeroic: 9; HarryRemoveHeroic: 5; HarryBlockAction: 7; HarryUnBlockAction: 10; HarryTogglePowerGloves: 9 | Expose separately named move unlocks and optional input gates. | The raw caller counts remain useful navigation. The generated per-call input labels have a missing-source provenance gap and known conflicts; see the [action-argument correction](#action-argument-provenance-correction--2026-11-13). No safe startup call route follows. |
| Health and survivability | SetHarryCurHealth: 14; HarrySetMaxLife: 2; SetHarrySafeFromMe: 30; SetHarrySafeFromWaterCrocs: 3; HarrySetHurtFromScriptOnly: 4 | Health refill, maximum-health, and named invulnerability controls are plausible Developer Tools actions. The decoded `a03` script calls `HarrySetMaxLife(int)` immediately before `SetHarryCurHealth(int)`, a candidate route for refreshing both the limit and current value. | The calls are VM functions, not external addresses. Their ABI, runtime function-table address, and correct script context are not yet validated. Do not call them by table index from Gizmo without a guarded game-thread VM bridge. See [health HUD trace](RUNTIME-HUD-TRACE.md#health-maximum-edit-and-detached-bars-2026-10-23). |
| Idols and HUD | IncHarryIdolCount: 1, in s58-treasure grab; SetHarryIdolCount exists in the function table but has zero script callers | Use the pickup as a trace point to find the currency update and HUD refresh path. Keep a displayed count tied to game readback. | The script corpus proves an increment call, not the HUD object or a safe setter. The idol-counter/HUD path remains unresolved; see [idol HUD research](RUNTIME-IDOL-HUD-REFRESH.md). |
| Speed and movement | SetGameSpeed(float): 3; state queries include IsHarryJumping and IsHarryStriking | The game’s own speed setter is a useful cross-check for Gizmo’s speed control. State queries may help a future telemetry view. | Queries report a state when called; they are not event counters. The speed setter is a VM call and has not been shown to be an external-call ABI. |
| Level changes and map | LoadLevel: 130 grouped script references; PreFetchLevel: 170; GetCurLevel: 13; StartLevel: 4; SetMapIconState: 136; SetMapConnectionState: 50 | Level-aware timer, map, and randomizer features can use the level/resource and map-state leads. | GetCurLevel is a script resource-return function. Gizmo’s process-memory CurrentLevel route is separate. Script calls do not establish a safe way for Gizmo to start or redirect a level. |
| Tutorial messages | QueueDialogHint: 263; DismissDialogHint: 124 | Build a native-style hint catalogue from the game’s existing message keys and action prompt tokens. | Calls and strings are strong source leads; QuickData record relationships and a safe runtime trigger remain unresolved. See [message source trail](ASSET-FUNCTION-LOOKUP.md#on-screen-hint-message-source-trail). |
| Camera control | SetCameraPos(vector): 4; CameraGetCurrentPosition(): 2; CameraGetEyePosition(): 1; CameraTransitionToFixed: 3 | Camera position telemetry and named camera presets are useful research targets. | The four SetCameraPos callers are level/camera scripts, not a general free-camera loop. CameraGetCurrentPosition is demonstrated by cameraTest2, which prints the value. CameraTransitionToLookAround and CameraQueueTransitionToLookAround are in the function table but have zero script callers. Their names alone do not prove behavior. |
| Actors, effectors, and effects | SetBeastPosition: 36; SetBeastTarget: 93; SetBeastBehavior: 8; SetBeastDead: 2; SetBeastDying: 2; ActivateEffector: 78; DeactivateEffector: 266; SpawnEmitter: 122 | Possible future controls for a bounded developer sandbox: actor inspection, effector toggles, and selected particle effects. | Most calls are specific to a level resource or named actor. SetBeastDead is used by only two scripts, so it is not a generic enemy-kill statistic. Avoid generic controls until the target instance and lifecycle are identified. |

### Static LoadLevel destination labels — 2026-11-13

The selected-caller CSV contains 130 grouped `LoadLevel(resource)` references. It labels 110 entries with one resource input, and 60 of those CRCs match the human-readable PC `CurrentLevel` crosswalk used by Gizmo. Because the annotated source snapshot is missing and some input labels conflict with readable scripts, the UI now marks these as candidate targets. The raw caller names, script-entry CRCs, and bytecode offsets remain reproducible; the target labels need script-text reconciliation.

This improves navigation and randomizer research only. A CSV label does not prove that a decoded script passes that resource value, that the branch is reachable, that an exit is traversable in normal play, or that a transition is runtime-verified. The 20 remaining grouped references have no input label. Provenance: the pinned PC script corpus/caller CSV in `docs/data/pc-gameplay-function-callers.manifest.json` and Gizmo's CRC-verified `PcLevelNames` mapping.

### What the corpus suggests for statistics

The script evidence is useful for narrowing probes, but does not provide the counters themselves. IsHarryJumping and IsHarryStriking are called by a butterfly behavior loop; they are momentary predicates. HitHarry appears in hazard/damage scripts and does not mean Harry died. SetBeastDead has only two direct script callers, so it cannot serve as a general kill counter. IncHarryIdolCount is the only direct idol counter call found. TNT, sling, punch, jump-completion, death-cause, and enemy-kill counters need instrumentation at verified gameplay events, followed by an exactly-once runtime trace. See [statistics feasibility](RUNTIME-GAMEPLAY-STATISTICS.md).

## Gizmo integration recommendation

Use the scripts as a searchable catalogue of named game behaviors and as trace targets. Do not add a generic “call script function ID” button or arbitrary VM command box. The function table supplies names and argument types for the game’s script VM; it does not provide a process-call ABI, VM instance, current script context, or correct thread dispatch.

Prioritize named, typed Gizmo operations in this order:

1. Keep existing guarded controls such as health, speed, move flags, inventory grants, CurrentLevel, and XYZ as application-owned named routes with clear status/readback.
2. Use the script index to add detail panels showing a candidate script, its resolved calls, strings, resources, and decode limits. This makes research useful without pretending the output is editable source.
3. Add new runtime actions only after identifying a current-build game-thread entry point, establishing required objects/resources and preconditions, then verifying a harmless action on a disposable save.
4. Derive map/hint content and event counters from exact game resources and bounded runtime traces. A script reference alone is not acceptance evidence.

## Free camera

### Findings

The complete script corpus contains several camera families: fixed/predefined camera transitions, follow and watch cameras, camera paths, collision/fade controls, and camera position/target functions. The named LookAround transition exists in the function catalogue but is never called by these 3,584 installed scripts. Gizmo’s current D3D9 helper changes the recognized camera’s projection/FOV and widescreen UI camera setup; it does not detach or move the gameplay camera.

A read-only review of DaveUltra’s archived CheatLab source found a PC free-camera prototype in PTLE_Mods/src/CheatLab/command_palette.cpp. Its implementation replaces the call at VA 0x449B9A, whose target in the saved module image is 0x6EE560, with a matrix builder that writes an identity orientation and a chosen position. It polls I/J/K/L for horizontal translation, O/U for altitude, and Y/H for FOV. It also calls the camera-manager FOV setter at VA 0x649F80 and writes near/far clip values at manager offsets +0x5D60 and +0x5D64. The source restores the original five call bytes when disabled.

The saved read-only module capture contains E8 C1 49 2A 00 at RVA 0x49B9A, matching the archived CheatLab call-site bytes; disassembly shows that call reaches the matrix routine at VA 0x6EE560. Its adjacent call at VA 0x449BC4 reaches the same helper. That routine derives camera orientation from camera-position, target, and up vectors. This is useful implementation evidence, but the capture is historical and is not a fresh read of the current running process. The installed EXE is packed on disk, so a disk-byte comparison alone cannot validate an in-memory hook.

The CheatLab implementation is a narrow fixed-address reference, not a ready-made Gizmo feature: it forces a fixed orientation rather than offering mouse-look, uses hardcoded movement steps, writes camera-manager fields directly, and hooks one branch of a camera routine. The source repository has no visible license; no code was copied. Treat its behavior as a lead and recheck upstream licensing before any source reuse.

### Original Gizmo route proposal

The proposal below has been partly implemented by the 2026-11-17 candidate documented at the end of this file. The implementation uses the saved build-matched module image to validate both call sites and the matrix routine, then keeps the game’s own matrix builder and avoids writing camera-manager offsets. Current live frequency, camera-state behavior, and cutscene/transition safety remain unmeasured.

Build a disabled-by-default, exact-build-gated native helper experiment. First add bounded diagnostics at the candidate in-process camera call to confirm the current module base, expected original bytes, target routine, frequency, and camera mode. The hook must refuse installation if any signature differs. After that evidence is current, implement a toggle that captures the live camera pose on entry, supports configurable movement and yaw/pitch, and returns to the game’s follow camera on disable. Keep the original camera routine and FOV/clip values intact outside the active mode; avoid continuously writing guessed camera-manager offsets.

### Acceptance still needed

On one disposable game copy, confirm all of these in one run: enable and disable returns cleanly to the follow camera; pan, vertical movement, and look controls work; the player’s movement bindings still behave as expected; menu/cutscene cameras are not captured; level transition resets the camera safely; and the active/unsupported build status is visible in Gizmo. Until those checks pass, this remains research and should not ship as an enabled default.

## Provenance and limits

- Installed source data: Activision/Aspyr, Pitfall: The Lost Expedition PC edition, scripts.arc under the installed game data folder. Read-only archive hash and full-entry counts are recorded above. The separate archived lookup is generated output, not a source of new game behavior.
- Decoder/function catalogue: Gizmo’s script reader plus the public Helco/Pitfall reverse-engineering repository, especially ScriptTables.json and ERScript.cs. See [script format provenance](formats/scripts.md) and [third-party notices](../THIRD-PARTY-NOTICES.md).
- Free-camera design reference: DaveUltra, PTLE CheatLab source, [DaveUltra/ptle](https://github.com/DaveUltra/ptle), specifically the archived CheatLab command_palette.cpp. Inspected locally on 2026-10-22. Source was read only; no code was copied or executed. The no-license and compatibility limits are documented in [developer/debug research](DEVELOPER-DEBUG-RESEARCH.md).
- Existing engine-camera evidence: [camera and UI trace](RUNTIME-UI-TRACE.md), [camera/FOV static trace](RUNTIME-R00B.md), and the saved historical module capture under artifacts/research/runtime-r00b-20261005. These are offline/static evidence; they do not prove a live camera hook is safe today.

### Additional PC camera-class header review — 2026-10-23

The archived DaveUltra PC source includes camera class headers, with size assertions in its shared check file: EIGameInstance is 0xB4 bytes, EICamera 0x130, EICameraPit 0x140, EICameraFollow 0x7D0, EICameraLook 0x1A0, and EICameraBossPusca 0x800. These are source-layout assertions for that archived mod snapshot, not a fresh validation against the installed executable.

Using those asserted parent sizes and the declared member order, EICameraFollow's six named floats fall at derived offsets +0x140 through +0x154: target yaw, target distance, target pitch, current distance, current pitch, and current yaw. Those fields suggest a possible guarded follow-camera orbit/zoom experiment. They do not describe a detached camera position, and no active object pointer, vtable match, units, or safe setter is established. The EICamera vector and matrix members are explicitly named unknown in the source, so they must not be treated as confirmed position/target fields.

This is a separate, narrower option from the CheatLab matrix-call detour: if a live PC trace proves an EICameraFollow instance and these values, the fields could support camera orbit/distance while retaining the player-follow behavior. For a detached free camera, the existing in-process matrix-call candidate remains the only concrete lead found so far. Either route needs a current-build object/signature check, bounded telemetry, safe restoration, and a disposable-game test before Gizmo exposes it.

### Free-camera implementation candidate — 2026-11-17

The saved module image was disassembled at both neighboring branches in the camera routine. Calls at VA `0x449B9A` and `0x449BC4` both reach `0x6EE560`; that helper reads three `Vector3f` stack arguments, writes a 4x4 matrix through `ECX`, and returns with `ret 0xC`. At the first branch, the vectors are camera-owned eye/target values and the shared up vector. The alternate branch uses a global eye vector and the same up vector. Both call sites and the matrix helper prologue were checked against the preserved European PC in-memory capture.

Gizmo now contains a disabled-by-default native experiment. It redirects only those two checked call instructions, forwards the original vectors to the game's matrix builder while inactive, and when enabled substitutes a camera eye/target derived from the captured pose. It uses QPC-based movement timing, limits each update delta, and does not write camera-manager FOV or clip fields. Ctrl+F10 toggles the mode; I/K, J/L, O/U move; Q/E turn; R/F tilt; Shift increases speed. Normal game inputs are intentionally not suppressed.

2026-11-20 source adjustment: the user reported inverted horizontal turning and requested movement about ten times slower. The Q/E yaw input sign is reversed so E maps to the named Look Left direction and Q to Look Right; default and Shift movement speeds are reduced from 25/100 to 2.5/10 world units per second. These are source-only changes, pending the next requested game run; no camera behavior is claimed accepted from this adjustment.

Evidence limits remain: the signatures come from a saved image rather than a fresh live process; the change in camera visibility/call frequency during menus, cutscenes, and level loads has not been measured; and gameplay acceptance has not been performed. The call hook is gated by the normalized PC executable fingerprint, both original call byte sequences, and the matrix routine prologue. Any mismatch leaves the game unchanged. This is an isolated opt-in candidate, not an accepted feature. Credit for the research lead: DaveUltra, PTLE CheatLab (`command_palette.cpp`); the Gizmo implementation is independent and does not copy that source.

**Source and verification:** read-only inspection on 2026-10-23 of DaveUltra's archived PTLE_Mods shared headers EIGameInstance.h, EICamera.h, EICameraPit.h, EICameraFollow.h, EICameraLook.h, and check.cpp. The check file contains the listed sizeof assertions; offsets above are derived from asserted parent sizes and member order. No source was compiled, copied, or executed. Credit: DaveUltra's PC mod repository; the header authorship/revision match to the installed game executable is not established.

### Read-only CLI call-site probe prepared — 2026-10-23

Pitfall was not running during this follow-up, so no live bytes or call behavior were claimed. A reusable PowerShell probe is at scripts/research/probe-free-camera-site.ps1. While exactly one Pitfall process is running, it reads the main module base, reports the on-disk executable SHA-256, samples base+RVA 0x49B9A eight times at 250 ms intervals, compares the bytes with the archived E8 C1 49 2A 00 signature, and resolves the relative call target. It requests PROCESS_VM_READ only; it does not write memory, install a hook, start the game, or change settings.

Run from a PowerShell terminal with: powershell -ExecutionPolicy Bypass -File D:\AI\Projects\Gizmo86\scripts\research\probe-free-camera-site.ps1

A matching hash and call signature would only justify the next bounded in-process execution/frequency diagnostic. It would not by itself establish that the camera path is active or safe to hook.


### Recorded-run ghost: existing-instance script API audit — 2026-11-13

A targeted scan of the complete schema-19 installed PC function table and decoded script lookup found these instance-control leads:

| VM entry | Table/index | Unique decoded script entries | What the corpus supports |
| --- | --- | ---: | --- |
| FindInstance(resource) -> pointer | 6/120 | 0 | Function metadata exists, but no script call sites were found. It does not prove a safe lookup or constructor route. |
| GetInstancePos(resource) -> vector | 2/16 | 11 | Existing scripts read positions for named instances. |
| SetInstanceAlpha(resource,float) / (float) | 2/27-28 | 3 | Existing scripted fade behavior for scene instances, including StClair cutscene fades. |
| SetInstanceVisible(resource,int) / (int) | 2/18-19 | 11 | Scripts toggle visibility of existing objects such as level mechanisms. |
| SetInstanceCollidable(resource,int) / (int) | 2/20-21 | 13 | Scripts toggle collision on existing instances. |
| SetInstanceUpdate(resource,int) / (int) | 2/22-23 | 42 | Scripts toggle updates on existing instances. |
| SetBeastPosition(resource,vector) / (vector) | 7/56-57 | 36 | Existing Beast actors can be moved from their script context; Evil Harry scene scripts use this with spline/state setup. |

The full 1,043-entry function table has no generic instance-position setter or actor-spawn function by these names. Its Spawn* entries are particle/emitter operations. The script corpus can therefore support configuration and movement of an already-known instance in a known context, but it does not provide a proven path to create a global Harry ghost for arbitrary levels. No function-table ID is a native executable address or externally callable ABI.

**Evidence and limits:** counts are distinct script entries in artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json (schema 19), generated from the installed PC scripts.arc whose recorded SHA-256 is CE331F516A50801187642072EB01D063FBD731EB8A5850014FB5E108200FFA61. This is static disassembly and function-table inspection; it does not establish runtime execution counts, actor ownership, safe creation, cleanup, or compatibility with another EXE. The six new rows are included in the Memory → Developer Tools function atlas as research-only entries; the Release solution compiled on 2026-11-13, but the app was not launched and the entries were not visually checked.

### Exact PC function call-site index — 2026-11-13

To make follow-up function research reproducible, `scripts/research/Export-PcScriptFunctionCallSites.ps1` now extracts every decoded `call` instruction's table/index, displayed signature, script resource name/CRC, instruction index, and byte offset from the schema-19 lookup. Its full export contains 31,651 call sites across 521 called function-table entries and 16,142 unique script-entry/function references (the latter is a distinct-pair count, not runtime frequency). The lookup has 3,584 script entries. The full CSV and manifest can be generated with:

```powershell
.\scripts\research\Export-PcScriptFunctionCallSites.ps1
```

The checked-in focused slice [`pc-ghost-related-function-callers.csv`](data/pc-ghost-related-function-callers.csv) contains 281 exact call sites across 11 instance/actor function-table entries, grouped into 116 unique script-entry/function references. Its [manifest](data/pc-ghost-related-function-callers.manifest.json) pins the lookup, scripts archive, and VM function-table hashes. The slice covers `GetInstancePos`, `SetInstanceAlpha`, `SetInstanceVisible`, `SetInstanceCollidable`, `SetInstanceUpdate`, `SetBeastPosition`, and `FindInstance`.

The exact list reinforces a useful distinction for the saved-run ghost: `SetBeastPosition` is used by named story scripts such as `c01-run_evil_harry_in`, `c09_hitstclair`, and `s01-teleport_evil_harry`, while the generic `FindInstance` function-table entry has zero decoded call sites. Existing-instance controls are demonstrated only within script-owned resource contexts; none supplies Gizmo with a safe arbitrary actor lookup, constructor, renderer, or cleanup route. These call sites are decoded static references only and do not prove execution, argument values, state-machine ownership, or a callable native ABI.

### Expanded gameplay caller browser — 2026-11-13

The Developer Tools browser now indexes selected PC script callers across five practical topics instead of presenting only the actor/instance slice relevant to the ghost research. The generated [`pc-gameplay-function-callers.csv`](data/pc-gameplay-function-callers.csv) contains 1,431 grouped script/function/input references covering 3,172 exact bytecode call sites across 31 VM functions; 853 exact call sites carry a statically resolved input. Categories are Player actions, Inventory and abilities, Level and map, Combat and survival, and Objects and camera. Each entry carries its function-table signature, resolved input when all possible script paths agree, script entry and stored CRC, exact call count, and bytecode instruction/offset list. The [`manifest`](data/pc-gameplay-function-callers.manifest.json) pins it to the PC lookup, `scripts.arc`, and VM-table hashes.

The UI can filter by topic and search function, script name, VM signature, resolved input, stored CRC, or bytecode offset. These remain static references: a caller does not prove that the function runs in a particular playthrough, and function-table IDs are not native addresses or a safe external-call API. The earlier 281-call actor/instance CSV is preserved as the focused ghost-research slice; the app now uses the broader gameplay index. Generate a fresh lookup with the current CLI before running [`Export-PcGameplayFunctionReferences.ps1`](../scripts/research/Export-PcGameplayFunctionReferences.ps1), so resolved input annotations are included.

The generated caller index reports `HarryTogglePowerGloves(1)` in `a02-scene_74_turnongloves`, and `HarryTogglePowerGloves(0)` in `a02-scene_74_startscript` and `a62-turn_off_powergloves`. Those labels are provisional because their annotated lookup source is missing; the script names would support 1=on and 0=off if reproduced, but that polarity remains an inference and the live player field and punch effect still need runtime acceptance. The call browser also reports candidate `HarryBlockAction`/`HarryUnBlockAction` inputs such as `items`, `strike`, `superrun`, `raft`, `view`, and `all`; per-call assignments remain provisional until the source lookup is recovered or regenerated.

**Provenance:** source lookup `artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json`, SHA-256 `15db1339abf67b226ee98b506c464ac1a1a614ec636ce57c6a494a18fccd16a9`; its recorded `scripts.arc` SHA-256 is `ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61`. The focused CSV was generated from the `disassembly` field's explicit `[table N, function M]` call annotations; no function was invoked and no game memory was changed.

The same 116 script/function groups and their 281 exact calls are now embedded in Memory → Developer Tools as a read-only searchable list. Each row retains the script name, stored CRC, VM table/function ID, call count, and instruction offsets. The panel labels these as static references and does not invoke them. A Windows Desktop/Core Release compile of a temporary source copy succeeded on 2026-11-13 with zero warnings and errors. The app was not launched; visual and filtering acceptance remain pending.

### Complete PC script-VM function catalogue — 2026-11-13

Memory → Developer Tools exposes all 1,043 entries across the 11 embedded PC script-function tables, searchable by name, signature, table, index, and usage text. The source is `src/Gizmo86.Core/Scripts/ScriptTables.json` (SHA-256 `77ba6042632dd7b697680b0bad91f9ccc3e86cf9805253c577264f403b5a38c9`), matching `scriptFunctionTableSha256` in the schema-19 lookup. Each signature uses the same decoder as script disassembly. The full catalogue shows exact static decoded caller counts and can filter entries with or without decoded callers or sort by static call sites/script entries: 521 functions appear in 16,142 distinct script/function references, containing 31,651 explicit call instructions across 3,584 decoded scripts. The reproducible generator is [`Export-PcScriptFunctionUsageSummary.ps1`](../scripts/research/Export-PcScriptFunctionUsageSummary.ps1), and Gizmo embeds its compact output at [`pc-script-function-usage-summary.json`](data/pc-script-function-usage-summary.json). The summary records the source lookup, schema version, script archive hash, and function-table hash; Gizmo validates the function-table fingerprint, index bounds, and aggregate counts before displaying values. A zero count means no decoded call site in this one snapshot, not proof that the function is unused at runtime. These are static references, not execution frequency, native addresses, or a safe Gizmo invocation route. The focused actor/instance caller list remains separate and retains per-call offsets. A temporary-copy Windows Desktop/Core Release build succeeded on 2026-11-13 with zero warnings/errors; the app was not launched, so visual and filter acceptance remain open.

### High-use instance flag function — 2026-11-13

The complete pinned schema-19 call-site census finds `SetInstanceFlags(resource, int, int, int)` at table/function `2/24` in 436 script entries, with 2,086 exact decoded call instructions. A bounded static stack walk resolves all 14 `b15_breakable_pillar_collision_on` calls as `(resource, 1, 1, 1)` and all 14 corresponding `off` calls as `(resource, 1, 0, 1)`. This identifies the changing third argument in the function signature as a collision-script lead, but does not prove its engine meaning or generalize it to other callers. No memory address, native ABI, runtime effect, or safe user-facing toggle is established. The searchable atlas and script Text view now include the resolved inputs with those limits stated. Provenance: schema-19 lookup SHA-256 `15db1339abf67b226ee98b506c464ac1a1a614ec636ce57c6a494a18fccd16a9`; `scripts.arc` SHA-256 `ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61`; exact counts are from [`pc-script-function-usage-summary.json`](data/pc-script-function-usage-summary.json).

### Static instance-visibility and update leads — 2026-11-13

The checked-in selected-caller CSV provides several possible object-control leads. The raw call-site locations and counts are reproducible, but its `StaticInputs` annotations come from a `fresh-lookup.json` snapshot that is missing from this checkout. Regenerating against the checked-in schema-19 lookup reproduces the call locations but produces no input annotations (see the provenance correction below). Therefore, the “annotated calls” column counts rows labeled with inputs in that CSV; those values and the patterns derived from them are provisional until reproduced from a matching source snapshot.

| VM function | Grouped script references | Exact calls | CSV rows annotated with inputs (provisional) | Candidate pattern to reconcile |
| --- | ---: | ---: | ---: | --- |
| `SetInstanceAlpha(resource, float)` | 9 | 9 | 9 | CSV annotations suggest alpha `0`/`1` calls in paired `a63-st_clair_defeat_cinema_start` / `end` scripts. Verify against the readable script text before assigning resource names or cutscene meaning. |
| `SetInstanceVisible(resource, int)` | 11 | 12 | 4 | CSV annotations suggest beam-associated `0` calls and a `c09-teleport_harry` `1` call. Confirm target CRCs and arguments from source first. |
| `SetInstanceUpdate(resource, int)` | 59 | 103 | 34 | CSV annotations suggest paired marker-gunpowder state changes and several update-disable calls. Treat this as a level-specific search lead only. |
| `SetInstanceCollidable(resource, int)` | 16 | 34 | 7 | CSV annotations mention spike and mystic-wall setup. Reconcile against script source before inferring collision behavior. |
| `UseableSetState(resource, resource, int)` | 21 | 42 | 3 | The few CSV annotations suggest a lead for interactive objects, but are insufficient and provisional. |

These call-site rows are exposed in Memory → Developer Tools as read-only references. The new **Resolve PC script resource CRCs** panel accepts one or more CRCs and searches exact `StoredCrc` values in the selected installation's PC `*.arc` files. A match returns an archive entry name only; it does not validate that the CRC was truly an argument at the annotated call site. The lookup is read-only and has not been built or visually accepted. Provenance: selected-caller manifest [`pc-gameplay-function-callers.manifest.json`](data/pc-gameplay-function-callers.manifest.json), recorded source lookup SHA-256 `d04f6b1c2471d5629d58a275fa8db150c2245bd0fea8350a453882e60d8342af`, `scripts.arc` SHA-256 `ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61`, and function-table SHA-256 `77ba6042632dd7b697680b0bad91f9ccc3e86cf9805253c577264f403b5a38c9`.

### VM stack operands and script-call arguments — 2026-11-13

The [pinned Helco `ERScript` reference](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERScript.cs) describes `Copy` as reading a slot in the active VM stack, counted from the top. Gizmo's script Text view now has a bounded static dataflow pass that follows possible branch paths without evaluating conditions, tracks supported stack operations and known call signatures, and prints call inputs only when every path agrees on type and value. It stops inference for unsupported opcodes, malformed stack shapes, unresolved branch destinations, oversized scripts, or conflicting paths. This does not execute scripts or prove a path ran.

A corpus-level bounds census remains as supporting context: 63,332 `Copy` and `Cond` operand rows, with 11,415 at or above the serialized initial-stack count (11,404 `Copy`, 11 `Cond`) in 3,498 entries. This demonstrates why those operands cannot be indexed directly into the serialized array; it does not prove runtime behavior. The reproducible script and pinned summary are [here](../scripts/research/Measure-PcScriptStackOperandBounds.ps1) and [here](data/pc-script-stack-operand-bounds.json). Source hashes match the schema-19 lookup and installed PC `scripts.arc` recorded above. No game run, process write, or VM call was performed.

An earlier generated caller view reported these calls in selected action-gate scripts. This historical table is retained for comparison only; individual action labels below are superseded by the provenance correction that follows.

| Script | Function | Previously reported action strings (superseded; see correction below) |
| --- | --- | --- |
| `a02` | `HarryBlockAction` | `look`, `sneak`, `crouch` |
| `a02-level_exit` | `HarryUnBlockAction` | `look`, `sneak`, `crouch`, `superrun` |
| `o01` | `HarryBlockAction` | `items`, `look` |
| `o01_exit` | `HarryUnBlockAction` | `items`, `view`, `all` |
| `o02` | `HarryBlockAction` | `items`, `strike`, `superrun`, `look` |
| `o02_exit`–`o05_exit` | `HarryUnBlockAction` | `all` |
| `o03`, `o04` | `HarryBlockAction` | `items`, `strike`, `look` |
| `o05` | `HarryBlockAction` | `items`, `strike` |
| `s58_start_raft` | `HarryBlockAction` | `items` |
| `s58`, `s58_exit`, `s58-exits51b`, `s58_raftdone` | `HarryUnBlockAction` | `items` |

Treat the names in this historical table as candidates, not confirmed per-call arguments. They do not establish exact bit masks, complete unlock rules, or a safe external call route. The correction below explains the missing source snapshot and observed conflicts.

### Action-argument provenance correction — 2026-11-13

The per-script table above is superseded for individual call-site assignments. The caller CSV manifest records its source as `fresh-lookup.json` with SHA-256 `d04f6b1c2471d5629d58a275fa8db150c2245bd0fea8350a453882e60d8342af`, but that exact source file is not present in the checkout. The currently available schema-19 lookup has SHA-256 `15db1339abf67b226ee98b506c464ac1a1a614ec636ce57c6a494a18fccd16a9` and the same recorded `scripts.arc` hash, but its stored disassembly does not carry the caller CSV's 853 `[static inputs]` annotations. The output can be browsed, but those particular labels are not reproducible from the checked-in source snapshot today.

The discrepancy is material: the caller CSV reports `o04` call-site inputs `"Prefetching Level: b05"`, `"items"`, and `"strike"`, while the table above claimed `items`, `strike`, and `look`; it reports `"raft"` for `s58_start_raft` while the table claimed `"items"`; and it has no resolved inputs for `o01` despite the table claiming `items` and `look`. The readable `o04` script also uses the message-like literal at the first call. Do not present these old per-script action assignments as confirmed. Treat them as candidates until a fresh source lookup with the stated hash is recovered or regenerated and the affected scripts are reconciled against the bounded analyzer. Even a reproducible string argument would still not prove its runtime semantics or provide a safe Gizmo VM call route.

I regenerated the caller index into a temporary output from the checked-in schema-19 lookup using `scripts/research/Export-PcGameplayFunctionReferences.ps1`. It produced 1,041 groups, all 3,172 call sites, and zero static-input annotations. Expanding both old and regenerated grouping rows yielded identical call-site keys (3,172 each, with no old-only or new-only entries). This proves the raw call locations are reproducible from the checked-in lookup, but not the old 853 argument annotations. The canonical CSV/manifest still contain the previous annotations because the host denied writing the generated output back to `docs/data`; treat their input column as provisional and do not use it as confirmed evidence.

The raw call-site census, function signatures, script names/CRCs, and bytecode offsets remain useful static navigation data. This correction changes only confidence in per-call resolved action inputs. No VM call or game-memory write was made.

### Other generated control-input annotations — 2026-11-13

The generated caller index reports these useful candidate inputs:

- The generated caller index reports `HarryQueueInventoryItem(string)` labels including `empty`, `none`, `items`, `pickaxe`, `raft`, and `sling`. If reproduced, these would name script queue states; they do not grant ownership or establish how to invoke the function safely.
- The generated caller index reports `HarryTogglePowerGloves(int)` inputs `0` and `1`. These values and their script-name polarity remain provisional, as does any safe runtime route.
- The generated caller index reports `SetMapIconState(string, int)` marker keys such as `a01.harry`, `a202.sling`, and `b15.gasmask` with candidate `0`/`1` values, and `SetMapConnectionState(string, int)` keys such as `A_a01-a100` and `S_s58-s58a` with candidate state `1`. These remain provisional map-data leads, not proven saved-state semantics or a Gizmo write path.
- The generated caller index reports resource-specific `0`/`1` inputs for `SetInstanceVisible`, `SetInstanceCollidable`, and `SetInstanceUpdate`. These annotations are provisional; even if reproduced they would not provide a generic actor lookup or prove safe toggling of arbitrary live objects.

These are typed static call-input annotations, not execution events. They share the caller-index provenance gap described above: the exact annotated `fresh-lookup.json` is missing from this checkout, so labels sourced only from that generated snapshot are provisional until the lookup is recovered or regenerated and reconciled. The original generation record reports 3,584 decoded installed PC scripts, but that temporary lookup cannot be reproduced from the current files. No VM function or game-memory write was performed for this review.

### Item-picker action in readable script text — 2026-11-13

Two `HarryUnBlockAction` callers can now be confirmed independently of the disputed caller-CSV annotations. In the pinned schema-19 text export, `s58_exit` (script-entry CRC `0x9562CAC5`) copies its sole initial-stack value, `ESDString "items"`, then calls `HarryUnBlockAction(string)` at bytecode offset `0x47`. `s58_raftdone` (CRC `0x59D33DA9`) copies `stack[1]`, which selects its top initial-stack value `ESDString "items"`, then calls the same function at offset `0x5F`. Both scripts therefore statically encode `HarryUnBlockAction("items")`. This confirms that the compiled script corpus contains a game-authored item-action unblock path.

This does not prove when or whether either script executes in a normal run, that either is the fifth-item tutorial gate, or that Gizmo can safely dispatch the VM call. The exact function name/signature comes from the PC function table; the script bytes are represented by the decoded text only. Provenance: [`pc-scripts-and-shaders.txt`](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt), generated from schema-19 lookup SHA-256 `15db1339abf67b226ee98b506c464ac1a1a614ec636ce57c6a494a18fccd16a9`; the matching `scripts.arc` SHA-256 is `ce331f516a50801187642072eb01d063fbd731eb8a5850014fb5e108200ffa61`. No live game or memory write was involved.

### Community CheatLab actor-spawn experiment — recorded-run ghost follow-up, 2026-11-13

At pinned commit `246f0483b837bed01ca1575c2808095f6dd4e1a3`, DaveUltra's [`_spawn_evilharry` implementation](https://github.com/DaveUltra/ptle/blob/246f0483b837bed01ca1575c2808095f6dd4e1a3/Mods/PTLE_Mods/src/CheatLab/command_palette.cpp) obtains the Evil Harry type factory, instantiates it, positions and rotates it beside Harry, sets `m_beastTypeName` to the string literal `"evil harry"`, loads the beast asset, configures its state machine, adds it to the world, runs level setup and initialization, then forces chase state 3. The source itself warns that cleanup at `0x412A32` crashes because it tries to free static memory. This is evidence for a hazardous prototype path, not a safe recorded-route ghost.

The same pinned source defines [`EIBeast::m_beastTypeName` as `char*`](https://github.com/DaveUltra/ptle/blob/246f0483b837bed01ca1575c2808095f6dd4e1a3/Mods/PTLE_Mods/src/shared/ptle/EIBeast.h), and the [animation-controller header](https://github.com/DaveUltra/ptle/blob/246f0483b837bed01ca1575c2808095f6dd4e1a3/Mods/PTLE_Mods/src/shared/ptle/EAnimController.h) explicitly says its exact size is not yet known. The available headers therefore do not justify assigning the cleanup operand at `this+0x30C` to that member. The source's actor is hostile and chase-driven, with undocumented teardown behavior; its setup cannot be reused as a nonblocking ghost without resolving object ownership, collision/update flags, frame-by-frame transform updates, and safe removal against the exact running module. The address mismatch below remains a hard build-identity caveat.

This comparison is credited to DaveUltra and the contributors to the [PTLE reverse-engineering repository](https://github.com/DaveUltra/ptle), pinned to the commit above. It is source review only: no mod DLL was built or run, and no live game memory was changed.

### Render-only recorded-run ghost candidate — static source review, 2026-11-13

The preserved R00B `module-analysis.pe` is a mapped loaded-image snapshot (SHA-256 `82AF3E93623154DCEEB620351EDAA1C6308EA341D2F6434C3814C05531E23F96`), unlike the installed disk PE's truncated raw `.text`. At VA `0x0061E193`, the snapshot has `E8 98 44 00 00`, a call to `0x00622630`; these bytes match the current Gizmo hook's call-site signature. Disassembly identifies `0x00622630` as the model's `__thiscall` draw routine with render context, matrix palette, bone count, and flags as stack arguments (`ret 0x10`). The routine consumes 64-byte palette matrices while iterating geometry, and calls a render-context method with `boneCount * 64` bytes from the palette. This makes replaying saved pose matrices through the same draw routine a concrete candidate, rather than only a guessed actor alternative. However, a separate comparison shows the same historical snapshot differs from the supported installed EXE at raw-backed RVA `0x12A32`; the live identity of the snapshot and transferability of all draw internals remain unresolved.

The user's target is to record a run and later follow that saved run as a ghost. The current native D3D9 proxy source provides a possible alternative to creating an engine actor: `BridgeEidyModelDrawHook` receives the player's model, render context, matrix-palette pointer, bone count, and flags, then forwards one call to `BRIDGE_EIDY_MODEL_DRAW`. `BridgeRetargetApplyPaletteTranslation` already validates a full palette and applies a world-space offset to all bone translations without partially modifying the palette on invalid input. In principle, a second draw with an isolated saved-pose palette could render a visual replay without actor registration, collision, AI, or destructor ownership. This is an engineering hypothesis from Gizmo's hook source, not a verified capability of Pitfall's renderer.

Source implementation added on 2026-11-19: Gizmo now has an opt-in live delayed-ghost control path. The native helper captures the player's rendered matrix palette into a bounded ring and submits a second draw of the same model using a matching older pose. It resets on level/model/rig changes and accepts a process-specific, heartbeated delay setting. This is a live follow mode, not saved-route playback. The code has not been built or run, so the second draw and visual result remain unverified.
Important limits: the disk executable's virtual `.text` extends beyond its raw-backed range, so `0x00622630` and the related model-draw call site are not statically recoverable from that file; see [the capture recipe](rig-research/RIG-PARSER-LAYOUT-AND-CAPTURE-RECIPE.md#why-on-disk-code-does-not-finish-runtime-proof). Existing hook installation checks a specific five-byte call-site signature and is part of the StClair retarget path; that does not prove it can be safely enabled as a general ghost hook. The current saved route samples external XYZ telemetry at about 100 ms and optional candidate Euler values; it does not capture the full per-frame skin palette or animation. Duplicate-draw material state, alpha blending, model/rig match, level-coordinate identity, frame alignment, and disable/removal behavior are all unverified. No render hook, game-memory write, build, or runtime experiment was performed for this candidate.

Recommended next proof: build the candidate and run one disposable gameplay session. Confirm the helper accepts its draw hook, the second character follows Harry after the chosen delay, the delay can change live, disabling removes the copy without changing Harry, and a level or character switch clears the old pose history. Measure FPS and inspect doubled geometry, shadows, positioning, and blending. Keep the actor-spawn route separate; do not reuse the hostile CheatLab actor without its lifecycle being proven.

### Cleanup-call clarification at 0x412A32 — historical R00B image, 2026-11-13

The archived `artifacts/research/runtime-r00b-20261005/module-analysis.pe` (SHA-256 `82AF3E93623154DCEEB620351EDAA1C6308EA341D2F6434C3814C05531E23F96`, PE image base `0x00400000`) disassembles address `0x00412A32` as a relative call to `0x006F0490`, not as a direct call to the C runtime `free` routine. Its caller is a cleanup-shaped function: it loads a pointer-sized value from `this+0x30C`, passes that value to the helper, and then calls `0x0060F170` on the object. The helper checks a global guard at `0x0093ED64` and sentinel `0x009410B0`; on the non-guarded, non-sentinel path it forwards the value through `0x006F04F0` to the allocator wrapper at `0x00617D50`, whose receiver is the global allocator object at `0x00917848`.

Compared with the supported installed EXE (SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`), the file bytes mapped to RVA `0x12A32` differ: the snapshot begins `E8 59 DA 2D 00`, while the installed file begins `04 AC F3 19 A5`. The installed bytes do not decode as the snapshot's call. This may reflect a post-load/unpacked snapshot or a different build, but the available capture manifest does not establish which. Therefore the cleanup finding is not transferable to the supported disk EXE. The snapshot does not identify the `+0x30C` member's type or prove that the call frees the actor itself or always frees static memory. A destructor or removal path remains unsafe to invoke because ownership of that member and the object's world links are unverified. Next evidence needed: capture and fingerprint the live module from the supported executable, then identify the owning class/member and allocator sentinel from matching headers or symbols. Do not use this call as a ghost cleanup route.
