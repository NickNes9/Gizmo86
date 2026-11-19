# FBX ASCII compatibility — Blender and ufbx

2026-10-07. Evidence for `Models/FbxWriter.cs`, the ASCII FBX 7.4 writer.

## Symptom

Blender refused a real export:

```
FBX Import: Cannot import file '...FlareGun.fbx': 'Threaded ASCII parse error'
```

Assimp imported the same file without complaint, so an Assimp-only check passed while the
importer people actually use failed.

## Two mistakes in the first diagnosis

Both are worth recording, because each one made a wrong answer look right.

1. **The first cause was wrong.** Line wrapping was assumed to be the problem because a vertex
   array ran to ~12 KB. Wrapping is correct and stays, but it was never the failure.
2. **The verification was not the code path Blender uses.** ufbx only parses ASCII on worker
   threads when the *embedding application* supplies a thread pool
   (`ufbxi_thread_pool_init` returns early unless `run_fn`/`wait_fn` are provided). A probe
   that passes no pool takes the single-threaded path and is **more lenient**: it trusts the
   array's own element size. Blender supplies a pool. A probe that does not supply one is not
   evidence, however carefully it is written.

## The actual cause: `UV` declared as a pair count

ufbx's threaded scanner counts **values**, not elements:

```c
if (t->offset != t->arr_size) return false;   // values parsed vs. declared *N
```

and it only uses that path for arrays of **64 values or more**. So for `UV`, `*N` must be the
**scalar** count — two numbers per pair, exactly as `Vertices` is three per vertex. Declaring
the pair count parses 2N values into an N-element array and fails. Below 64 values the
threaded path is never taken, so a four-vertex test mesh accepts either number: a small
fixture cannot catch this, only a real mesh can.

Measured by bisection on the real FlareGun export (removing or shrinking one array at a time):

| Variant | ufbx (threaded) |
| --- | --- |
| as exported | FAIL `Threaded ASCII parse error` |
| `UV` array removed or shrunk below 64 values | OK |
| `UV: *375` (pairs) | FAIL |
| `UV: *750` (scalars) | OK — 375 verts, 468 indices, 156 faces, 1 UV set |

Every other array was already correct: `Vertices` and `Normals` as scalar counts,
`PolygonVertexIndex` with the bitwise-complemented last index of each polygon, `UVIndex`
covering the polygon vertices.

## The fixes

1. `UV: *N` now declares scalars.
2. Arrays wrap at twelve values per line (longest line 171 characters); newlines are ordinary
   whitespace inside an ASCII array.
3. LF line endings, as the SDK writes them.

## How this is verified

`scripts/research/ufbx-fbx-probe.c` builds against upstream ufbx **and supplies a thread pool**,
so it exercises the same path as Blender's importer:

```
clang -O1 -o probe.exe ufbx-fbx-probe.c ufbx.c     # ufbx.c/ufbx.h from github.com/ufbx/ufbx
probe.exe Models/FlareGun.fbx
OK meshes=1 materials=1 textures=1
  mesh 0: verts=375 indices=468 faces=156 uv_sets=1
```

Current results: `FlareGun` loads as above; `quickclaw` loads with 79 meshes, 79 materials and
79 textures, UV set present on every mesh. Both also import through Assimp with UVs and
normals.

`FbxWriterTests` pins the line-length bound, brace balance, scalar array counts, the
complemented polygon encoding, and uses a 10x8 grid fixture (81 vertices, 162 UV scalars)
precisely because it crosses the 64-value threading threshold.

## Still open

- Blender itself was not run from this session; the evidence is ufbx's importer plus Assimp.
- **UV orientation, resolved 2026-10-07:** the user imported the model and reported the texture
  upside down. The game's UVs put V=0 at the top of a texture while FBX has the origin at the
  bottom, so the writer now mirrors V (`FbxExportOptions.FlipTextureV`, default on, `--fbx-v keep`
  or the dialog checkbox turns it off).
- **Axes, resolved 2026-10-07:** the user asked for game -Y to become Blender +Z, which is the
  opposite rotation to the first implementation. The mapping is now (x, z, -y), still a proper
  rotation, so no index or winding flip is needed. Exposed as `--fbx-axis stored|zup`.
- **FBX axis metadata correction, 2026-10-25:** fresh ufbx imports showed that the archived PC
  character data progresses vertically along +Z, while the legacy `(x, z, -y)` export mode
  serializes that progression along +Y. `GlobalSettings` now declares the serialized frame
  accurately (`AsStored`: +Z-up/-Y-front; transformed: +Y-up/+Z-front). The legacy mode name
  remains unchanged. Blender rejects the ASCII output, so its visual result still needs acceptance.
- Binary FBX and embedded textures remain unimplemented and unadvertised.
