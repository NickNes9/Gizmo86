# FBX ASCII compatibility — Blender and ufbx

2026-10-07. Evidence for `Models/FbxWriter.cs`, the ASCII FBX 7.4 writer.

## Symptom

Blender refused a real export with:

```
FBX Import: Cannot import file '...FlareGun.fbx': 'Threaded ASCII parse error'
```

Assimp imported the same file without complaint, which is why an Assimp-only check passed
and the real importer did not.

## Why

Two different parsers, two different limits:

- **Assimp** streams ASCII tokens and does not care how long a line is.
- **Blender 4.5+** imports FBX through **ufbx**. Its threaded ASCII array scanner copies each
  parsed value through a `char buffer[128]` while crossing span boundaries, returns failure on
  a `"` inside a value, and requires the number of values it parses to match the array's
  self-reported `*N` exactly (`if (t->offset != t->arr_size) return false;`). The thread path is
  only used for arrays of 64 values or more, which every real mesh hits.

The original writer put each array on one physical line: `Vertices: *1125` ran to about 12 KB.
That is what the scanner chokes on, not the geometry.

## Fixes

1. **Wrap arrays** at twelve values per line (longest line is now 171 characters). Newlines are
   ordinary whitespace inside an ASCII array, so the value stream is unchanged.
2. **LF line endings**, as the SDK writes them, rather than the platform's CRLF.
3. **Exact counts** for every array: `Vertices` is a scalar count, `UV` is a pair count with
   `UVIndex` covering the polygon vertices, `PolygonVertexIndex` carries the bitwise-complemented
   last index of each polygon.

## How this is verified

`scripts/research/ufbx-fbx-probe.c` builds against upstream ufbx and loads a file with the same
call Blender's importer makes:

```
clang -O1 -o probe.exe probe.c ufbx.c        # ufbx.c/ufbx.h from github.com/ufbx/ufbx
probe.exe Models/FlareGun.fbx
```

Result for the current writer:

```
OK meshes=1 materials=1 textures=1
  mesh 0: verts=375 indices=468 faces=156 uv_sets=1
```

The same file also imports through Assimp with UVs and normals present.
`FbxWriterTests` additionally pins the line-length bound, brace balance, array counts against
their values, and the complemented polygon encoding, so the regression cannot come back
unnoticed.

## Still open

- Blender itself was not run on the user's machine from this session; the evidence above is
  ufbx (its importer) plus Assimp.
- UV orientation and axis conventions pass through from `ModelSurfaceReader`, the same reader
  the in-app preview uses. Whether Blender's importer flips V on load is a visual check for the
  user, not something this writer decides.
- Binary FBX and embedded textures remain unimplemented and unadvertised.
