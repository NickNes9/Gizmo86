# PC Havok collision-shape preview — 2026-11-29

## What changed

The Files preview now looks for the binary `EHavokWorld` payload inside a PC level entry before falling back to the measured `EIGamePlatform` collision-purpose render models or the JBSP partition view. The new `PcHavokWorldPreviewReader` decodes inline triangle geometry and the `GeometricPrimitive` rigid-body references that place it. It applies the primitive rotation/translation, then the body rotation/translation, and the serialized world scale. It omits bodies or primitives whose collision flag is disabled. The viewer can display the result in its wireframe render mode.

The preview note calls this **static Havok world preview** and explicitly says it is not the live in-game physics state. If an unhandled collection, action, deflector, or external geometry type is encountered, Gizmo keeps any shapes already decoded and labels the preview partial. This does not draw collision geometry in Pitfall and does not establish which runtime instances are currently active.

## Format basis and attribution

The parser follows the on-disk structure documented by the independent [Helco/Pitfall Havok reader at commit `5f1b9412d760bb99e2ab48410e8f9b52932e1025`](https://github.com/Helco/Pitfall/tree/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Havok): magic `0x1765ABC2`, a length-prefixed embedded-file array, binary format marker `B`, hashed tokens, inline vertices/triangle indices, and rigid-body primitive transforms. Gizmo implements its own bounded reader; no third-party source files were copied into Gizmo.

The reader enforces the PC level payload budget, caps candidate worlds, embedded files, strings, geometry counts, parts, and preview vertices, checks finite coordinates and triangle indices, and treats unknown world features as partial coverage. The render-space multiplication order and global scale are a static-file interpretation; no live Havok matrix comparison has been performed.

## Remaining work

- The in-game helper still shows effector drawing and candidate instance bounds; this Files preview does not turn either into real collision geometry.
- `TKFile` geometry, non-rigid-body collections, most action types, deflectors, and analytic plane/sphere visualization are not rendered.
- Levels whose world ends before an unsupported record may have only partial coverage; the UI labels this.
- No build, automated test, or visual/runtime check was run for this source change, as requested. Do not claim the preview compiles or that its transforms appear correctly until a later authorized verification pass.
