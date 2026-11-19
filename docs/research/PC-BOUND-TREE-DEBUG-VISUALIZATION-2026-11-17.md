# PC Runtime Bounds Tree: Visualization Research — 2026-11-17

## Finding

DaveUltra's supplied Ghidra database describes a runtime spatial hierarchy built from game-instance axis-aligned bounds (AABBs). This is a plausible source for a debug overlay of broadphase boxes. It is not evidence that these boxes are the game's exact collision shapes, and it does not decode the separate Havok collision world.

## Evidence from the analyzed PC build

Static pseudocode in `artifacts/research/ghidra/daveultra-ptle-pc/analysis/bound-tree-wiring-functions.md` and `level-loader-functions.md` shows this sequence:

1. `LoadLevelFromStream` loads an ERLevel resource, reads the length-prefixed JBSP payload, marks leaves in each bound tree, then loads and sets up a Havok world, followed by entity records. The two data paths are separate.
2. `ERLevel_Restart` clears and rebuilds each runtime bound tree from its per-tree instance list.
3. `FUN_00704870` walks a set of instances, unions six float values at instance-data offsets +0x10 through +0x24, chooses the longest AABB axis, and partitions the instances recursively.
4. `FUN_00626c30` creates internal `EBoundTreeNode` objects, copies each partition's AABB into the node, links parent/left/right nodes, and connects leaf nodes to their `EInstance` objects.
5. `FUN_006b66e0` and `FUN_006b6880` traverse these trees for a query and call virtual instance methods on matching leaves. The exact query purpose and relation to collision response are not fully established.

The serialized bound-tree node reader reads an AABB and parent/left/right references. The tree builder splits the space around instance bounds; those internal boxes therefore enclose groups of instances, while leaves refer to instances. Neither kind should be presented as a precise mesh collider without further proof.

## What this could enable

Gizmo has a read-only per-instance AABB snapshot in Developer Tools. The r3 candidate added that snapshot for checking whether values are populated, finite, and plausible beside player telemetry.

The r4 candidate adds an opt-in red line overlay for up to 192 registered instances. A background reader refreshes at 500 ms, limits the entity walk to 4,096 entries, checks the active player/world/level and entity-list header before and after traversal, and clears its display snapshot when consistency checks fail. A D3D9 `SetTransform` hook caches only plausible view/perspective matrices; the EndScene draw uses those transforms and a captured/restored D3D state block. The new path reads game memory only. It does not change entity, bound-tree, or Havok state.

This is a rendering experiment, not accepted gameplay functionality. The instance coordinate space and exact collision semantics remain uncertain, so boxes may be empty or visually offset. A faithful collision-shape view still needs the separate Havok shape objects and their transforms. The existing built-in effector-volume view and the JBSP asset preview remain different features.

## Compatibility and safety boundary

- The Ghidra database's embedded executable SHA-256 is 9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea, which differs from the installed PC executable. Do not transfer its addresses as fixed live hooks.
- A targeted crosswalk matched 24 selected functions and 1,903 decoded instructions byte-for-byte at the same virtual addresses against the preserved matching PC image. This supports the recovered layout and code flow for that subset, not every address, function, or structure in the database.
- The crosswalk identifies the ERLevel bound-tree array at +0x38 and count at +0x3C, tree root pointer at record +0x04, node AABB at EBoundTreeNode+0x08, links at +0x20/+0x24/+0x28, and candidate EInstance AABB at +0x3C.
- Gizmo's r3 snapshot and r4 overlay are read-only and guarded for the configured PC executable. The overlay caps traversal and drawing and clears the render set when level/list consistency checks fail.
- Do not write AABBs, tree links, flags, Havok data, or instance state. Keep the overlay opt-in and distinguish candidate instance bounds from exact collision shapes.

## r4 source/build verification — 2026-11-17

- Candidate: `artifacts/candidate-builds/pc-instance-aabb-overlay-20261117-r4`.
- The D3D9 helper compiled as i386; the launcher exports `Direct3DCreate9` and `Direct3DCreate9Ex` undecorated.
- Desktop Release build completed with zero warnings and errors. The `InstanceBoundsDebug` config test passed 1/1. The manifest verifies 431 payload files (432 package files including the manifest).
- No game process was launched for this build and no live overlay behavior is claimed. Use the paired `FREE-CAMERA-TEST.html` to verify visibility, alignment, disable behavior, and performance.
- The only source branch remains `main`, tracking `origin/main`; this cumulative working tree contains many unrelated changes. No commit or push was made.

## Next investigation steps

1. Use the r4 checklist in gameplay to verify whether red boxes appear and align with instances across a level transition; inspect the helper log for snapshot counts or a guarded refusal.
2. Compare Harry and a few static objects with the XYZ readout. If positions diverge, stop presenting these as world-space boxes until the transform is resolved.
3. Trace Havok shape objects and transforms as a distinct research task if exact collision geometry is needed.

## Provenance

Source: DaveUltra, user-supplied `PTLE Ghidra PC.gzf`, analyzed read-only with Ghidra 12.2. Supporting exports: `bound-tree-target-functions.md`, `bound-tree-wiring-functions.md`, and `level-loader-functions.md` in `artifacts/research/ghidra/daveultra-ptle-pc/analysis`. The Ghidra project contains a non-matching executable, but the selected function subset was cross-checked byte-for-byte against the preserved matching PC image. All other database addresses and unverified interpretations remain research leads.


## Moving and static bounds follow-up - 2026-11-18

The user saw moving-object bounds in r2 but requested frame updates and static scenery. r3 leaves entity discovery and nearest static-box selection on the 500 ms worker. The draw pass rereads each of up to 192 discovered entities every rendered world frame, checking the vtable, entity ID, and world before drawing. It clears stale level output and keeps up to 192 static submodel boxes in a separate amber pass. The worker walks at most 8,192 tree nodes. The preserved PC image confirms the 0x3C stride at 0x626AF8 and the EBoundTreeNode and EIStaticSubModel vtables in their constructors. The tree pass covers identifiable static submodels, not the exact Havok terrain/wall collision surfaces.

Packaged candidate: artifacts/candidate-builds/instance-bounds-static-20261118-r3/Desktop/Gizmo86.exe. Windows x64 app and i386 helper built successfully. No gameplay verification of static visibility or frame cadence yet. Only this overlay changed.

## r4 depth and static root correction

The user's r3 game log at the stock installation recorded 192 entity bounds, zero static bounds and successful red-line submissions. r3 read only tree record +4, the pointer rebuilt by level restart. The loader pseudocode in DaveUltra's level export also walks the pointer at +0; r4 walks both, using the same verified static-submodel vtable and nearby box budget. Static leaf box offset +0x3C was cross-checked in the preserved PC image at 0x6DE6EE, the static-submodel frustum query. Visibility is still to be confirmed in game.

r4 restores depth testing using LessEqual, keeps depth writes disabled, and applies a small bias. The two outline colors should now be occluded by nearer surfaces. This remains a broadphase box view. The r4 desktop and i386 helper were built as a separate candidate. Wireframe, trigger volumes, and free camera are outside this retest.
