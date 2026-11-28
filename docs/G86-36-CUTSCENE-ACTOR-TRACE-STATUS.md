# Separate realtime cutscene actor: source status

## Current behavior

The live character retarget is deliberately attached to the verified player actor. `BridgeAnimationRetargetProfileMatches` validates the configured source and target rigs, and `BridgeAnimationRetargetCurrentStClairePalette` additionally requires the draw to use the active player's EIDY component and source palette. The draw hooks forward other components through the game's original callbacks. This keeps the player's animation palette from being reused on NPCs or cinematic actors that may share a model resource.

The model resource key identifies a shared resource, not a unique actor instance. A cutscene fix therefore cannot safely be implemented by routing every draw of a matching character model through the current player palette. The cutscene may use a separate actor with its own animation state and palette, or it may temporarily repurpose the player actor; those cases need different fixes.

## What the bounded trace records

The optional `-CutsceneTrace` package build enables two read-only probes in `native/d3d9proxy/animation_retarget.h`:

- `retarget scene EIDY trace` records up to 128 distinct component/rig pairs, including the component address, its `+0x04` palette candidate, rig key and bone count, player-component identity, piece identity, frame, and active target keys. The `+0x04` value is verified as the player EIDY palette field; for other components it is only a candidate until it matches the model-draw matrices pointer.
- `shadow trace model draw` records model resource key/pointer, rig information, frame, incoming matrices pointer and bone count. This is needed to correlate a scene component's palette candidate to the actual draw.

Both probes forward to the original callbacks. They do not change the actor, model, palette, animation, or visibility state.

## Source-only conclusion

The likely architectural gap is that the existing substitution is player-scoped while at least one realtime cutscene appears to render a separate Harry actor. The source cannot establish that this is the cause of the user's observed wrong character, nor identify which component should receive a selected-character profile. No broad routing change is safe without one captured scene because it could make NPCs inherit the player's pose or skin palette.

## Evidence still required

When a runtime capture is possible, provide:

1. The exact scene/level and the moment the wrong character appears.
2. The `gizmo86-d3d9.log` from a run with a non-default playable character selected.
3. A short note whether the ordinary player is also visible during that scene.

The log should contain both `retarget scene EIDY trace` and `shadow trace model draw` entries around the scene. Compare component addresses, palette candidates, incoming matrices pointers, rig keys/counts, and model resource keys. Then choose a narrowly scoped route: the player component if the game swaps its rig during cinematics, or the specific cinematic actor/component if it is separate. If the model draw is present with the intended character but appears wrong, investigate its scene binding/visibility path instead of changing bone retargeting.

## Completion boundary

The source review and diagnostics are prepared. The separate cutscene actor retarget is not complete until a real scene trace identifies the owner of the draw and the resulting change is confirmed in-game. No runtime evidence was supplied in this pass, so no cutscene actor routing was changed and no acceptance is claimed.
