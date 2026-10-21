# Bink frame copy trace (static)
Date: 2026-10-06
Scope: read-only static inspection of `display-input-capture-01/module.bin`; no game launch, process access, binary modification, patches, or tests.

## Result

The captured image proves a Bink frame-to-buffer copy call, but it does not prove the later video quad/viewport/UV draw. The proven copy boundary is dynamic function slot VA `0x8692B0`, reached through x86 thunk `0x80DFF8`, and called from `0x6D0994`. The caller builds seven arguments and passes flags `0x80000003`, matching the public BinkCopyToBuffer ABI. This API copies decoded pixels into a memory buffer; it has no destination rectangle width/height or source crop rectangle parameters. The aspect-preserving crop-to-fill draw boundary therefore remains unresolved in this capture.

## Capture provenance

- File: `display-input-capture-01/module.bin`
- SHA-256: `CE6C9F3972664AD48DD69EFD22E5BC90EBA5DF5584431CB06019A8D303DC7A7B`
- PE32 preferred base: `0x400000`; file is 5,672,960 bytes. The inspected VAs below are based at `0x400000`.
- Existing video inventory in `D:\AI\Projects\Gizmo86\docs\formats\external-media.md`: six SMO Bink 1 files, four 640x480 and two 512x448.

## Static call evidence

At `0x80DFF8`, bytes are `FF 25 B0 92 86 00`: `jmp dword ptr [0x8692B0]`. Captured slot contents at `0x8692B0` are `D0 31 01 30` (pointer value `0x300131D0` in this capture). This is a dynamic function pointer; the capture does not include the Bink module's code.

The sole direct relative callsite found for that thunk is `0x6D0994`. Its argument setup decodes as:

- `0x6D0974`: `push 0x80000003` (flags)
- `0x6D0979`, `0x6D097B`: `push 0`, `push 0` (destY, destX)
- `0x6D097D..0x6D0983`: load `[ebp-4]+4`, push it (handle height field)
- `0x6D0984..0x6D0986`: push `[ebp-0x0C]`
- `0x6D0987..0x6D0989`: push `[ebp-8]`
- `0x6D098A..0x6D0993`: push `[ebp-4]` (handle)
- `0x6D0994`: `E8 5F D6 13 00`, call rel32 to `0x80DFF8`
- Return handling begins at `0x6D0999` (`test eax,eax`). There is no caller stack pop, consistent with the Bink `__stdcall` API.

Public header declarations corroborate the ABI as `BinkCopyToBuffer(handle, dest, destpitch, destheight, destx, desty, flags)`, x86 `__stdcall`: [TheSuperHackers bink-sdk-stub/bink.h](https://github.com/TheSuperHackers/bink-sdk-stub/blob/master/bink.h). The seven-argument call shape and zero offsets fit that declaration. The seven-argument call shape, texture lock record, and handle height establish those arguments as the Bink handle, locked pixel pointer, pitch, height, zero offsets, and flags; see the extended trace below.

The surrounding function calls `IDirect3DTexture9::LockRect` through vtable offset `+0x4C` at `0x6D096C`, then calls BinkCopyToBuffer and unlocks the same texture through `+0x50` at `0x6D09AC`. No crop or scaling rectangle is passed to BinkCopyToBuffer.

## What this does and does not establish

- Proven: one decoded video frame is copied via the Bink seven-argument buffer API from a per-call Bink handle at `[ebp-4]`; the call uses destination offsets `(0,0)` and flags `0x80000003`.
- Not proven: which selector branch was active in a particular run; the frame buffer's allocation identity/format; whether the flag combination changes scaling behavior; the later texture quad, UVs, viewport, or presentation rectangle; any crop-to-fill behavior.
- Do not treat `0x6D0994` as the final video draw call. The observed API has no draw rectangle or UV parameters. A further engine render path is needed to identify aspect adjustment.

## Next evidence needed

Trace the returned/captured surface or texture from this wrapper into the engine's draw submission, and identify the per-video object-to-SMO mapping in the same capture. A draw call with vertex positions and texture UVs, or a verified source/destination rectangle at that later stage, is needed before choosing an aspect-preserving crop-to-fill hook point.


## Extended trace: cinematic filename, owner, and texture object (2026-10-06)

The direct source for the six `.smo` videos is present in this module image. Absolute string references from the selector code at `0x6CB362`, `0x6CB39E`, `0x6CB3CF`, `0x6CB407`, `0x6CB42E`, and `0x6CB455` select these exact paths:

| String VA | File path |
|---|---|
| `0x8AF0F0` | `./Data/Smo/001b.smo` |
| `0x8AF108` | `./Data/Smo/001.smo` |
| `0x8AF120` | `./Data/Smo/001c.smo` |
| `0x8AF138` | `./Data/Smo/002.smo` |
| `0x8AF150` | `./Data/Smo/003.smo` |
| `0x8AF168` | `./Data/Smo/004.smo` |

The common open path formats the selected literal into a local filename buffer, pushes that buffer and flags `0`, and calls `0x6D0890` at `0x6CB48B`. The wrapper at `0x6D0890` forwards those two arguments through slot `0x869284` and returns the result. The caller stores that result to `[owner+0x64]` at `0x6CB499`. This is the filename-to-handle owner mapping for the cinematic `.smo` path. The switch proves the set of possible files; without the selector value from the relevant runtime instance it does not say which of the six is active in a particular frame.

A separate audio stream path is visible: the literal at `0x8AD5B8` is `./Data/Dee/%08x.dee`. Its caller at `0x6A7A9A` formats a Dee path, calls `0x6D0840` with flags `0`, then stores the returned handle to `[owner+0]` at `0x6A7AA0`. `0x6D0840` forwards to Bink slot `0x869284`, then calls slot `0x869288` with `(handle,0)`. The path and extra two-argument Bink call distinguish this Dee/audio route from the cinematic `.smo` route; the module's decorated export-name table at `0x8E2C16..0x8E2D07` includes `_BinkOpen@8`, `_BinkSetVideoOnOff@8`, and the other Bink API names. The exact runtime purpose of the Dee stream is also documented in `docs/formats/external-media.md` as the audio-focused 4x4 Bink family.

The same cinematic owner field enters the per-frame texture update path. The direct caller at `0x6CBE88` loads `[this+0x64]` and `[this+0x10]+0x28`, then passes them to `0x6D08F0`. In that helper, the resource pointer's D3D vtable calls match the standard `IDirect3DTexture9` methods by offset and argument shape:

- `0x6D096C`: `LockRect(level=0, &D3DLOCKED_RECT, rect=NULL, flags=0)` via vtable offset `+0x4C`.
- `0x6D0974..0x6D0994`: BinkCopyToBuffer with handle `[ebp-4]`, destination `pBits` from the lock record, pitch from the lock record, height from `handle+4`, destination X/Y both zero, flags `0x80000003`.
- `0x6D09AC`: `UnlockRect(level=0)` via vtable offset `+0x50`.

This establishes the destination as the `IDirect3DTexture9*` stored at `[owner+0x10]+0x28`, wrapped in the resource owner passed by the caller. The standard D3D9 call shapes are corroborated by Microsoft's [IDirect3DTexture9 interface](https://learn.microsoft.com/en-us/windows/win32/api/d3d9/nn-d3d9-idirect3dtexture9), [GetSurfaceLevel](https://learn.microsoft.com/en-us/windows/win32/api/d3d9/nf-d3d9-idirect3dtexture9-getsurfacelevel), and [LockRect](https://learn.microsoft.com/en-us/windows/win32/api/d3d9/nf-d3d9-idirect3dtexture9-lockrect) declarations.

A neighboring owner routine at `0x6CB640` queries this same texture with `GetSurfaceLevel(0,&surface)` (vtable `+0x48`), calls `IDirect3DSurface9::GetDesc` (`+0x30`), and releases the returned surface (`+0x08`). It then calculates several floating-point values while accessing owner fields around `+0x68`, `+0x6C`, `+0x70`, and `+0x74`, and separately locks/unlocks the texture. This is a useful presentation-geometry lead, but these instructions alone do not prove which field is a destination edge, scale, or UV, nor that a draw call consumes them.

## Remaining draw boundary

The traced Bink helper ends after unlocking the texture; it contains no D3D draw submission. The neighboring owner routine's D3D calls are texture surface query/description/release and texture lock/unlock; no `IDirect3DDevice9::SetTexture` or `DrawPrimitive` call is present in the examined owner/copy ranges (`0x6CB3xx..0x6CB84x`, `0x6D08F0..0x6D09E0`). Therefore the final quad/UV or source/destination crop boundary is still not proven. The texture and its owner are now identified, so the next static step is to find the generic renderer consumer of `[owner+0x10]+0x28` or the geometry fields above and follow it into device submission. Do not patch the upload call as a crop fix: its Bink ABI has no crop rectangle, and it writes at `(0,0)` into the texture.


### Dimensions and geometry lead

In the same owner routine, Bink's first two header dwords are read through tiny helpers at `0x6D08B0` and `0x6D08D0`. Calls at `0x6CB530` and `0x6CB55F` pass `[owner+0x64]` to those helpers and store their results as 16-bit values at `[owner+0x68]` (Bink width) and `[owner+0x6C]` (Bink height). The code then obtains the D3D texture surface description and uses it with those movie dimensions in floating-point calculations, writing more state around `[owner+0x70]` and `[owner+0x74]`. The values are a promising ratio/layout lead; this capture does not establish that they are UVs, destination edges, or consumed by a draw method.

The owner class has a vtable-like table beginning at `0x8AF198`; its first entry is `0x6CB260`, the large movie handler discussed above. Other entries include short field accessors and lifecycle routines. The examined handler does not make a direct device `SetTexture`/draw call. I found no static cross-reference from `[owner+0x70/+0x74]` to a D3D draw submission in the saved image. This is why the final quad boundary remains open even though the Bink handle and destination texture are now established.

## Movie render dispatch (additional static trace)

The movie-owner vtable has an entry at `0x8AF1AC` (byte offset `+0x14`) pointing to `0x6E4170`. That method is a plausible render-stage callback, and its dispatch chain is now established:

- At `0x6E4170`, the method first calls `this+0x10` vtable slot `+0x10` and returns early if that byte result is nonzero.
- It then loads the singleton pointer from `0x920DF0` (the image contains `0x920E00`) and calls singleton vtable slot `+0x38`, passing `0`. It saves the returned pointer as a render context.
- It calls that returned context's vtable slot `+0x104` with the movie-owner `this` pointer as its sole explicit argument.
- Finally it passes the context to singleton vtable slot `+0x3C`.

The singleton's captured vtable is `0x8A9710`; its `+0x38` and `+0x3C` entries point to `0x68AD20` and `0x68ADD0`. In `0x68AD20`, the singleton's member at `+0x8C` is queried through its vtable slots `+0x04` and `+0xAC`; the returned context is reference-count/bookkeeping-tracked and may be stored in singleton field `+0xB4`. `0x68ADD0` calls a method on the context at slot `+0x138` and updates related bookkeeping. This confirms a begin/get-context → movie-owner callback → release/end-context style engine path, but the method names are inferred from call roles, not symbols.

The `+0x104` call is virtual on a runtime-returned context. This PE image does not include that heap object's vptr, and the inspected code contains no direct D3D device draw call in the movie-owner methods. Other functions also use vtable slot `+0x104`, so the slot alone does not identify the concrete implementation. I therefore cannot identify its final draw target, vertex layout, UV values, or crop rectangle from this static image. The new boundary is the movie-owner callback at `0x6E4170` into context virtual `+0x104`; it is stronger than the upload-only boundary but still not proof of final presentation geometry.

### Practical limit

The static chain does not establish that every cinematic uses this callback, nor whether the observed animated letterbox/squish is produced by this Bink path or the separate real-time camera/display viewport. The parent task's viewport trace is needed to distinguish those mechanisms. No patch point is supported yet: the crop-to-fill change should wait for the concrete context implementation and its final screen-space vertices/UVs.

## Render-context vtable and movie command handler (2026-10-06)

The live UI render-context vtable previously identified as `0x8A9DC0` gives a concrete target for the movie callback's virtual slot `+0x104`: entry address `0x8A9EC4` contains `0x6CF060`. The callback creates a renderer command rather than drawing synchronously. At `0x6CF060`, it calls the context's virtual `+0x13C`, calls command allocator/helper `0x6CD300` with command type `1`, writes command opcode byte `0x38` at offset `+0`, writes the movie-owner pointer supplied to the callback at `+4`, and marks context field `+0x1D` as `1`.

The command dispatch table begins at `0x8FFF80`. Entry `table + 0x38*4 = 0x900060` points to `0x69E2E0`, so opcode `0x38` is handled by that function. The handler takes the movie owner from command `+4`, checks owner state, reads movie dimensions and presentation fields, constructs indexed vertex data, and submits it through a renderer virtual method. Its index array at `0x69E510..0x69E52F` is six 16-bit indices: `0,1,3,1,2,3`, which is two triangles covering a four-corner quad. At `0x69E700..0x69E735`, it supplies a `0x1C`-byte vertex stride, vertex-data address, format/type value `0x65`, index-data address, primitive/count arguments `2` and `4`, and calls a renderer object's vtable slot `+0x150` (the object is obtained from handler-local render state). This is the first concrete final geometry submission boundary found for the Bink owner path.

The handler also invokes renderer virtual slots `+0x170` and `+0x164` immediately before geometry submission (`0x69E6C0..0x69E700`), consistent with render-state/resource setup, but the runtime object's concrete vtable and these methods' identities are not in the static image. The vertex construction uses the stored movie width/height and the owner presentation values around `+0x70/+0x74`; the current manual byte-level trace has not fully mapped each 28-byte vertex member to screen x/y, depth, reciprocal-W, color, and UV. Therefore the quad and final renderer call are proven, while the exact UV components and a specific crop-to-fill edit are not yet proven. The upload texture remains the one attached through `[owner+0x10]+0x28`; the handler dispatch is the right next place to resolve its binding and UV generation.

This advances the boundary from “unknown generic consumer” to “movie command opcode `0x38` → two-triangle/four-vertex renderer submission at `0x69E700..0x69E735`.” It still does not prove whether the user-visible animated squish belongs to this prerecorded-video path; parent reports that separate 3D story-cutscene projection/viewport fix is visually accepted.

### Vertex UV endpoint mapping

Further matching the stack layout to the `0x1C` stride shows that each vertex is seven dwords in the order `(x, y, z, rhw, diffuse, u, v)`: the code sets z to float `0.001`, rhw to `1.0`, and diffuse to `0xFFFFFFFF`. The four vertices start at local addresses `[ebp-0x88]`, `[ebp-0x6C]`, `[ebp-0x50]`, and `[ebp-0x34]`. The final two dwords of the first vertex are explicitly zero/zero. The second vertex has U zero and takes V from owner field `+0x74`. The remaining two vertices take their maximum U and/or V from owner fields `+0x70` and `+0x74`; the generated quad therefore uses the owner-defined UV rectangle with endpoints 0..U and 0..V (the code's corner order is 00, 0V, UV, U0). These are source-texture UVs, not screen viewport coordinates.

The movie update routine obtains Bink width/height into owner fields `+0x68/+0x6C`, queries the D3D texture surface description, and computes/stores the endpoint values at `+0x70/+0x74`. The x87 instructions in `0x6CB6B4..0x6CB720` establish the exact formulas: `owner+0x70 = BinkWidth / SurfaceDesc.Width`; `owner+0x74 = BinkHeight / SurfaceDesc.Height`. These are active-content UV bounds that account for the allocated texture's dimensions; they are not themselves an aspect crop. The quad uses U/V from zero to those per-owner endpoints.

Thus the existing path renders a four-corner indexed quad with the entire decoded Bink frame sampled from the active region of its texture. The code does have a clear per-video UV generation point (`0x6CB6B4..0x6CB720`) and a final vertex-consumption point (`0x69E510..0x69E735`). To implement aspect-preserving crop-to-fill, a future change would need to apply aspect-derived subranges inside these active-content bounds (and verify the screen-space quad's viewport behavior); simply forcing U/V to 1 would break texture padding and is not supported by the evidence. No binary edit was made.

## Exact ABI, device calls, dimensions, and selector (2026-10-06)

### Opcode handler ABI and owner extraction

The render command opcode is decimal 56 (`0x38`). Handler `0x69E2E0` starts with bytes `55 8B EC 81 EC F8 00 00 00` (`push ebp; mov ebp,esp; sub esp,0xF8`). It preserves incoming `ECX` at `[ebp-0xE0]`, reads the command pointer from `[ebp+8]`, then reads the movie owner pointer from `[command+4]` and stores it in `[ebp-4]` (`0x69E2F0..0x69E2F7`). It exits at `0x69E76D` with bytes `C2 04 00` (`ret 4`), so the observed convention is a context/receiver in ECX plus one callee-cleaned stack argument (the command). The owner is not the command object; it is its pointer field at `+4`.

### Native D3D9 device and final draw ABI

Within the render context saved at `[ebp-0xE0]`, offset `+0x74` is the object used as the Direct3D device: the code loads the pointer twice from `[context+0x74]`, dereferences its vtable, and calls three known `IDirect3DDevice9` slots. At `0x69E6DC`, `FF 91 70 01 00 00` invokes slot `+0x170` with argument 0 (`SetVertexShader(NULL)`); at `0x69E6FC`, `FF 90 64 01 00 00` invokes slot `+0x164` with `0x144` (`SetFVF(D3DFVF_XYZRHW | D3DFVF_DIFFUSE | D3DFVF_TEX1)`).

The final call instruction starts at `0x69E72E`; its exact bytes are `FF 91 50 01 00 00`, a call through device vtable offset `+0x150` (`DrawIndexedPrimitiveUP`). Immediately before it, `0x69E72D` pushes the device pointer as COM `this`. The eight API arguments, in formal order, are:

1. PrimitiveType `4` (`D3DPT_TRIANGLELIST`)
2. MinVertexIndex `0`
3. NumVertices `4`
4. PrimitiveCount `2`
5. pIndexData pointer to six WORD indices `0,1,3,1,2,3`
6. IndexDataFormat `0x65` (`D3DFMT_INDEX16`)
7. pVertexStreamZeroData pointer `[ebp-0x88]`
8. VertexStreamZeroStride `0x1C` (28 bytes)

The pushes are emitted in reverse argument order at `0x69E700..0x69E72D`; with COM `this`, this is nine stack DWORDs total. The exact API signature and argument order match Microsoft's [IDirect3DDevice9::DrawIndexedPrimitiveUP](https://learn.microsoft.com/en-us/windows/win32/api/d3d9/nf-d3d9-idirect3ddevice9-drawindexedprimitiveup). The FVF and 28-byte stride independently corroborate the vertex member layout `(x,y,z,rhw,diffuse,u,v)`.

### Dimension field widths

At `0x6CB530` and `0x6CB55F`, the movie owner calls dimension helpers `0x6D08B0` and `0x6D08D0` with its Bink handle `[owner+0x64]`. The helpers return the low dword at handle offset `+0` and `+4`; the caller then applies `0F B7 D0` (`movzx edx,ax`) before storing a zero-extended dword at owner `+0x68` and `+0x6C`. The following loads at `0x6CB548` and `0x6CB578` are WORD loads (`66 8B 51 68` and `66 8B 51 6C`). So these owner fields hold the 16-bit Bink width/height values (zero-extended in their dword storage); they are not full-width 32-bit dimensions.

### Selector and filename mapping

The movie object's first handler at `0x6CB260` stores its selector argument `[ebp+0x0C]` into `[owner+0x40]` at `0x6CB320..0x6CB330`. It compares that selector to these constants before opening a file:

| `owner+0x40` selector | Selected `.smo` path |
|---:|---|
| `0x03B0C800` | one of `001b.smo`, `001.smo`, `001c.smo`; chosen in order using global bytes at `0x93BCE4` and `0x93BCE5` plus the local character value |
| `0x03297800` | `002.smo` |
| `0x00D5F800` | `003.smo` |
| `0x00000800` | `004.smo` |

The string table and open call are the ones recorded above; the returned Bink handle is stored to `[owner+0x64]` at `0x6CB499`. The selector provides a useful per-video scope for IDs `002/003/004`; the three `001*` files deliberately share selector `0x03B0C800`, so that field alone cannot distinguish them. For those variants, the open-time filename/branch state is the proven discriminator; retain it alongside owner identity if instrumentation needs per-file isolation.

## Live address correction (2026-10-06)

The live readback in video-signatures-live-01.json proves the final call is at 0x69E72E, with bytes FF 91 50 01 00 00. The earlier 0x69E72C address pointed into the preceding instruction; the signature guard rejected installation. The implementation now uses the verified address. Visual video acceptance is still pending.

## 2026-10-13 cold-launch-to-CREDITS movie-open capture

The disposable PID 7372 run confirms successful Bink opens for `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, followed later by `003.smo` and `004.smo`. `native/d3d9proxy/video_crop.h` calls the original BinkOpen and logs only a non-null handle. The captured `001b` path also reports a 640x480 frame in the video aspect hook. Full trace snapshot: `artifacts/research/startup-underline/underline-fit-probe/pid7372/gizmo86-d3d9-menu-underline-fit-probe-pid7372.log` (SHA-256 `2554A6B692CD09774A1BA77C92A8B4F1812A81F7E02B2D4FBEFF30CE26DD71D`).

The session was taken from cold launch through CREDITS, but the trace has no timestamps or explicit state markers. It proves the files opened during that run, not which files are startup-only, whether each played to completion, or whether a clip belongs to title attract, credits or story content. Because `.dee` streams use the same Bink library, a global Bink skip could also suppress audio. `docs/GAME-RUNTIME.md` §§4–5 now records the corrected evidence and the remaining classification work.

## User validation — 2026-10-21

The user checked the exported Bink editing masters and reports that they are fine. In Gizmo's in-app preview, only audio plays; the video image is not displayed. This separates the accepted export path from the still-open in-app video presentation issue.

## Gizmo frame preview implementation — 2026-10-21

The desktop preview now decodes Bink video frames through the same locally installed FFmpeg that powers audio decoding and export. It samples at 15 fps, scales the longest image edge to at most 480 pixels, and places the JPEG frames into the existing preview image control. The current audio transport clock drives frame selection, so play/pause and seeking control the picture and sound together when an audio track is present. The preview is bounded to 1,200 frames (80 seconds), 64 MiB of encoded frames, 128 MiB of source data, and a two-minute FFmpeg run. The game's 4x4 `.dee` audio streams stay on the audio-only path.

Probe evidence: FFprobe identifies `smo/001.smo` as 640x480 Bink video at 29.97 fps, 10.777 seconds, with 44.1 kHz stereo Bink audio. FFmpeg decoded its video stream using the preview filter into 162 JPEG frames totaling 823,802 bytes. The longest of the six cinematic `.smo` files is `003.smo` at 62 seconds, so the 80-second frame limit covers all six. This proves the local FFmpeg path and sampling parameters work on a real game cinematic; it does not prove the desktop image control's playback behavior.

Verification: `dotnet test src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj --no-build --no-restore --verbosity minimal` passed 1,143 tests, with 12 environment-dependent tests skipped. The focused Bink/catalog run passed 72 tests. At implementation time, live preview acceptance was still open; no game or desktop window was launched for that verification.

## User acceptance — 2026-10-21

After testing the published build, the user confirmed that the Bink videos play in Gizmo. This accepts in-app video playback. Exported editing masters were accepted separately. No additional claim is recorded here about frame-rate smoothness, every transport action, or `.dee` video, which remains on the audio-only path.
