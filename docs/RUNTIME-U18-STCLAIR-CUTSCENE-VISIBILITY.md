# StClair cutscene visibility investigation

Updated 2026-10-25 from a user report and offline source/archive review.

## User report

When StClair is selected as the playable character, he is invisible in cutscenes where he appears. The exact scene/sequence and whether the missing figure is the player actor or a separate scene actor were not identified in the report.

## Source findings

The current StClair implementation is explicitly a player-only animation retarget:

- The native helper resolves the current player through the fixed player-actor cell and requires the EIDY component at the player actor's +0xB4.
- The profile matcher accepts StClair only when that player component still owns Harry's 76-bone source rig and the requested target is StClair's 64-bone rig.
- The current StClair palette route rejects components that are not that exact player component, and also requires the player actor's current resource key to be StClair.
- The model draw hook substitutes the palette only for the exact model pointer held by the player actor. Other model instances and NPC/cutscene EIDY components use the game's original draw and matrix callbacks.
- Runtime notes say NPC callbacks remain on the original table. This is intentional so the player's movement pose cannot leak onto unrelated scene actors.

The asset index contains StClair-named scene clips including scene_19_st.clair, scene48_stclair, and scene_71_stcaire. Each has 64 bone channels, matching the native StClair rig's 64 bones. The scene-71 spelling alias is based on the 64-channel match and same-scene Harry/Pusca peers. This is structural association evidence; it does not prove what model instance is being rendered in the affected cutscene.

## Static script clue — 2026-10-25

The compiled `stclair_setup` record contains initial-stack resource keys `0x035980CA` and `0x90267F49`, plus a `SetIdleAnim(animation)` call. Exact ARC `StoredCrc` matches resolve the first key to three entries: `animatio.arc: stclair`, `characte.arc: StClair`, and `models.arc: stClair`. The second key matches `models.arc: TNT1`. Keep this as an ambiguous resource-key clue: the compiled view does not yet connect a stack value to the call argument, and the second key's model-name match cautions against assuming the archive name establishes VM type. It does not identify the missing cutscene actor or prove a visibility fix.

Source snapshot: [schema-19 resource-key lookup](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json), SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`; full [script text export](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts.txt). The [script format notes](formats/scripts.md#exact-archive-resource-key-cross-reference) describe matching limits.

## Assessment

The current player-only route does not cover a separate cutscene actor or a cutscene component that uses a different source rig. That is a likely architectural gap. The source alone does not prove it is the cause of invisibility: the scene may use the native StClair rig correctly, or the cutscene may use a different actor/model path.

Do not route every StClair model by resource key to the player's cached palette. A scene can contain more than one character, and that would risk applying the player's pose to the wrong actor. The next safe change depends on identifying the actor/component and draw path used by one failing scene.

## Next capture needed

For one reproducible cutscene, capture:

1. Scene/level name and the point in the sequence where StClair disappears.
2. Whether Harry/player is visible at that moment.
3. Active player model resource key and actor address before and during the cutscene.
4. Draw-model resource key/pointer and piece-component rig key/bone count for the StClair appearance.
5. Whether the scene actor uses the native StClair 64-bone rig or the player's Harry 76-bone rig.

Then choose a scoped fix:
- If the player actor changes model/rig during the scene, add a cutscene-aware player profile that accepts only the verified scene rig and restores the original state after the scene.
- If this is a separate StClair NPC, fix that scene actor's resource/model binding without sharing the player's animation palette.
- If the model draw is present but its mesh is hidden by a scene flag/material path, trace that visibility state instead of changing bone mapping.

## RC94 roster trace update - 2026-11-28

The bounded cutscene trace now runs whenever a live native-render-rig retarget profile is active, including the GZRT v6 roster profiles, rather than only when StClair is selected. It records up to 128 distinct EIDY component/rig pairs, the component+0x7C value as an explicitly untyped candidate, player-component identity, piece identity, frame, and current target model/rig keys. The paired model shadow trace records model resource keys and palette draw metadata. This remains read-only instrumentation: it does not replace a cutscene model or route a separate actor's animation palette.

The RC94 interactive checklist asks for a gameplay result and a separate realtime-cutscene result for every selectable character. A cutscene trace from one reproducible scene is still required before implementing a separate-actor route. Use the disposable PC game copy; preserve `gizmo86-d3d9.log` and include the scene name when reporting. A pass in gameplay is not evidence of cutscene support.

## Provenance

- User report: this task, 2026-10-25.
- Player-only runtime route: native/d3d9proxy/animation_retarget.h, especially BridgeAnimationRetargetProfileMatches, BridgeAnimationRetargetCurrentStClairePalette, BridgeEidyModelDrawHook, and BridgeEidyPieceDrawHook.
- Runtime design and accepted gameplay baseline: RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md and RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md.
- Scene clip channel counts and rig associations: data/animation-index.csv, generated from the schema-19 asset/function lookup snapshot documented in ASSET-FUNCTION-LOOKUP.md.
## Expanded scene-draw trace candidate — 2026-10-25

Review found the earlier trace was too selective: it only recorded components that already looked like StClair by rig key or an untyped adjacent field. The isolated candidate remains at `artifacts/candidate-builds/stclair-cutscene-visibility-scene-components-20261025`, but its helper now records up to 128 distinct EIDY components regardless of their rig/resource key. Each entry includes component address, rig key/bone count, the raw `component+0x7C` candidate, player-component identity, piece vtable, and frame. The candidate also enables the bounded all-model `ShadowTrace`, which records model resource key, model pointer, vtable, flags, and bone count. This makes a differently keyed or differently rigged scene actor visible in the trace.

The `component+0x7C` value is still untyped for scene actors and is evidence only; neither trace changes routing. Both hooks forward to the original callbacks. A last-component cache avoids re-taking the trace lock for every mesh piece. The helper is i386, 442,368 bytes, SHA-256 `A914E7BE7C794CE42A47C0054EBADEB5F1B147B79DF371D30D5C45DBA1B97DE1`, with undecorated `Direct3DCreate9` and `Direct3DCreate9Ex` exports. The prior 441,856-byte all-component build is preserved at `artifacts/research/stclair-cutscene-visibility-scene-components-20261025/all-component-helper-before-cache-optimization.dll` (SHA-256 `6EDF9F9D3F390FB6524D59C726A179701DFCC0669AA504F22818C3A5217FDF9E`); the earlier 450,560-byte StClair-key-filtered build is preserved at `artifacts/research/stclair-cutscene-visibility-scene-components-20261025/original-helper-before-all-actor-trace.dll` (SHA-256 `C4AC903EB53BED702F346E3D46B27F249E4F8FF48271756D14381BE54FCEC6DC`). No gameplay was run and no visibility fix is claimed.

To collect the missing evidence, run the candidate's `Gizmo86.exe`, select StClair, apply settings, load the usual save, and reproduce one failing cutscene. Preserve the disposable game's `gizmo86-d3d9.log` and note the scene name. Compare the EIDY component entries with all-model draw entries around that scene. This should show whether the StClair model is submitted at all, which rig it uses, and whether it is the player component. Then scope the change to the observed actor/model route; do not widen the player palette route to all scene actors without that evidence.

## Source-palette ownership correction - 2026-11-16

The earlier statement that model pointer equality confines retargeting to the player was too strong. ERModel identity is resource identity; two instances can share that model. The model-draw hook used equality with actor+1B4, then asked for the player's palette without checking the source of the matrices on this draw. A separate scene actor sharing the model could therefore receive the player palette.

Independent disassembly of historical module.bin (SHA-256 5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909) at 0x61E150..0x61E19E shows the caller pushes its EIDY component+4 as matrices and reads rig+18 as the bone count. The source now requires incoming matrices to equal the player's own EIDY component+4 and incoming count to equal the profile source bone count before substituting the player palette. Piece draws already using a target palette pass through intact; other actors retain their original palettes. Existing player/profile/frame validation still applies. Installation additionally checks the exact 67-byte caller prefix and six-byte epilogue, beyond the five-byte call signature.

A focused independent review confirmed caller bytes, ownership comparison, piece path and log arguments. This fixes a concrete instance-isolation defect in source; it does not prove it caused the reported invisibility or that cutscene visuals are accepted. No game launch performed.

The draw hook also now forwards immediately when no StClair profile is active (except shadow-diagnostic builds). Previously an installed hook continued querying player/rig state on every model draw after selection changed, even though it could not substitute a StClair palette. This removes unnecessary queries; no FPS improvement is claimed without runtime measurement.
Compilation checkpoint: normal i386 helper with the ownership correction and pending load observer compiled successfully, 450560 bytes with expected exports. Opt-in player-state hook excluded from this normal build. No app/game launch or visual acceptance.
