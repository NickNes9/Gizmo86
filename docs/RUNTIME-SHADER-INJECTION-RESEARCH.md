# Runtime shader selection and injection feasibility

Research date: 2026-10-21. This is a read-only feasibility review; no game
shader is replaced and no new runtime injection control is exposed.

## What the current project can read

Gizmo decodes `shaders.arc` into material definitions, numeric fields, texture
IDs, and layer references. Those records are not recovered HLSL or a complete
description of the game’s runtime render states. The reader can support asset
inspection and material-to-texture lookup, but it does not yet tell us which
shader object the game binds for each draw.

The D3D9 proxy wraps `Direct3DCreate9` and adjusts presentation parameters in
`CreateDevice`. Its diagnostics inspect viewport, render target, scissor, and
render-state information without wrapping the complete device interface. The
accepted FPS overlay draws its own geometry and clears vertex/pixel shaders for
that overlay draw; it does not replace the game’s material shaders.

## Feasible first prototype

The lowest-risk proof would be an optional full-frame post-process immediately
before `Present`. It would use a separate D3D9 shader and resources, with the
vanilla path untouched when the setting is off. This demonstrates that Gizmo
can offer selectable visual effects; it does not provide per-material shader
replacement.

Before implementation, establish device reset/loss handling, save and restore
all modified render state, order the effect relative to the FPS overlay, and
confirm it does not change depth, input, or game state. Start with one reversible
effect and a clear off switch. A per-material replacement system needs the
game’s shader binding and material semantics, which are not currently known.

## Recommended sequence

1. Trace game vertex/pixel shader binds and material selection in a disposable
   run, with bounded logs and no shader writes.
2. Build an isolated full-frame post-process prototype behind an opt-in setting.
3. Validate normal rendering, resize/device-loss recovery, overlay order, and a
   one-click restore to vanilla.
4. Only after that, decide whether the effort should expand to a shader picker,
   a post-process preset list, or per-material overrides.

## Provenance

- `src/Gizmo86.Core/Shaders/ShaderDefinitionReader.cs` — archive record reader.
- `native/d3d9proxy/proxy.c` — D3D9 creation/proxy path.
- `native/d3d9proxy/fps_overlay.h` — overlay draw and shader clearing.
- `native/d3d9proxy/render_trace.h` — current bounded render diagnostics.
- Static review only; the game was not launched for this investigation.
