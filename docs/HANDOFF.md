# Gizmo 86 — state of research and build

A handoff for a model with more budget than the session that wrote this. Everything here was
measured against the installed game at `D:\Games\Pitfall - TLE`, read-only. Provenance for each
claim is in `docs/GAME-RUNTIME.md`; this file is the map, not the evidence.

Current state: **1037 tests passing**, working tree clean, everything pushed to `origin/main`.

## The one question that matters most

**Where are the triangles stored?** Everything else about models is understood well enough to render
and export them. Faces are the single blocker on a textured 3D view, and they are not found.

### Hypotheses tested and eliminated

| Hypothesis | Test | Result |
| --- | --- | --- |
| Index block per chunk, found by adjacency | Search for `INDEX_MAGIC` between a chunk's payload and the next chunk's header | **1 of 1,601 chunks** in `a50`; **0 of 79** in `quickclaw` |
| The one block found is that chunk's buffer | Decode its commands, check indices against vertex count | 1,606 indices in range vs **1,246 out of range** |
| `INDEX_MAGIC` means faces | Search the whole game for the tag | Appears in `scripts.arc` entry `a14` at offset 24 — a **script has no faces** |
| Non-indexed geometry (3 verts per triangle) | Vertex count divisible by 3; triangle normals vs chunk centroid | Only **541 of 1,601** divisible by 3; normals outward **47.8%** / inward **52.2%** — a coin flip |
| Topology sits after the UVs | Dump the inter-chunk gap | It is **skin weights**: `u32 count` + `u16` bone indices + floats. Proof it is not indices: a 13-vertex chunk carries `u16` values up to **37**, and two different 17-vertex chunks carry a **byte-identical** `u16` run |
| Topology sits before the vertex count | Dump the 48 bytes before each payload | No face data. It is weights tail, a `u16`, a byte `0x06`, a **per-chunk counter**, then the bone-matrix run |

**Do not re-run any of these.** They are cheap to redo and they all come back negative.

### What the fourth location did find — a lead worth chasing

Immediately before each chunk's bone-matrix run sits a **u32 that increments by one per chunk**:
`0x93, 0x94, 0x95, 0x96, 0x97` for `a50`'s chunks 1–5. Beside it is a 4-byte value ending in
`0x26` (`D0 98 79 FC 26`, then `B8 D8 A3 26` repeated across several chunks).

That counter is **not** a 0-based chunk index — chunk 1 already carries 147. So it is some object,
mesh or material identifier, and a per-chunk identifier is exactly what a texture link would need.
This is the strongest lead in the file and it is unexamined.

### Where to look next, in order
1. **That per-chunk identifier.** Does it repeat across chunks that visibly share a texture? Does it
   map onto anything in `datasets.arc` or `textures.arc`? This is the only lead that could resolve
   both open blockers at once.
2. **A per-model index pool** rather than per-chunk — the only topology hypothesis still standing.
3. Other tags in `models.arc` that have never been enumerated. `INDEX_MAGIC` was found by accident;
   the file has not been swept for magic values systematically.

## The second blocker: model to texture

`datasets.arc` bundles are named containers — `Textures` in 125, `Scripts` in 72, `Samples` in 62,
`QuickDatas` in 1. A texture item inside a bundle is `u32 size`, `u32 zero`, `TXFL`, then the name
and payload, with the next item **12 + size** bytes on. That stride was confirmed by prediction,
not fitted, and `BundleTextureLister` implements it.

What is missing is the field linking a model to its textures. Candidates ruled out:
- It is **not** the entry's stored CRC: matches in **2 of 260** bundles, and it *repeats* across
  unrelated pairs (`b01`/`0beasties` both `0x0189BF44`), which no per-entry checksum can do.
- It is not CRC-32 of the section name, entry name, their concatenation, the item span, or the entry.
- It is not a length — one value exceeds the whole entry it sits in.

`quickclaw_body` / `_head` naming is real and is exactly why it must not be used as the link.

## Formats that are solved

- **`models.arc`** — 1,797 entries. Chunk = bone-matrix run, `u32` vertex count, 16-byte records
  (`x,y,z,float32` **then** four padding bytes), 8-byte UV pairs, then skin weights. 1,601 chunks
  and 431 fully-textured in `a50`; 110,801 vertices total.
- **Vertex record order was wrong three times before it was right.** The padding is at the *end*.
  A leading zero dword reads as a marker, not slack.
- **`datasets.arc`** — 266 bundles; section header is name, item count, one unidentified `u32`,
  then items.
- **Textures** — all 1,703 in `textures.arc`; `TXFL` wrapper.
- **Audio** — all 2,061 `.geb` are RIFF/WAVE PCM.
- **Video** — 68 `.dee`, 6 `.smo` are Bink 1 (`BIKi`). Header only; no decoder.
- **`scripts.arc`** — 3,584 entries, leading `u32` type tag.

## Scripts are not readable, and cannot be yet

`a14` (largest, 8,548 bytes) contains **no printable run of 5+ characters in its first 4 KB** except
its own name. The body is a packed opcode stream. No hex or text view will ever make a script
readable — the opcode stream has to be decoded. `GameScriptReader` reads the tag and stops.

The lead: from offset 96 the bytes fall into fixed-width records whose values end `06`, `07` or `00`,
which looks like records with a kind byte. Width not established. `count` is 86 for `a01`, 112 for
`b01`, so there are enough samples to confirm by prediction.

The cheap defect worth fixing regardless: a selected script currently looks identical to an
unsupported file. It should say its body is not decoded.

## Shipped and working

- Settings read/write, backup, verify, restore; all seven measured graphics bits; distance slider.
  Engine has **no** registry write API — `Start.exe` is the writable Configuration Utility.
- Bundle textures listed in the entry metadata pane.
- Model preview: point cloud, **drag-rotatable** (`ModelSpinPreview`), routed for `AssetKind.Model`.
  Detail line says *"drawn as points… Faces are not decoded, so this is not the model's surface"* —
  and it stays visible **during** drag, because a spinning point cloud is easy to misread.
- Last browsed folder remembered, verified by screenshot round-trip.
- Publish: one always-current folder, incremental (a no-change rebuild rewrites 0 of 222 files).

## Engineering still required for a textured 3D view

Core emits **PNG bytes** today, which cannot be dragged. A real view needs an interactive surface
with a depth buffer, **near-plane clipping** (mandatory — rotation shows garbage without it),
backface culling, and triangle rasterisation. `a50` is 110,801 vertices; triangle count unknown,
likely 100k+. Per-vertex normals and two-sided material handling are nice-to-haves.

**Do not build this before the triangles are found.** It would be a faster way to draw a point cloud.

## Trimming: measured, not worth it

| | files | size |
| --- | --- | --- |
| Untrimmed | 222 | **104 MB** |
| `TrimMode=partial` | 81 | **145 MB** |

Trimming cuts file count by two thirds and makes the payload ~40% **larger**, and does not improve
update granularity. Blocked behind source-generated `JsonSerializerContext` for five call sites
(`ExportManifestJson`, `InstallRawExporter`, `ModManifestJson`, `ModBuildRecipe`, `InstallInventory`)
— and the 111 `IL2026` warnings are those sites reported twice, **not** 104 Avalonia binding problems.

## Lessons from this session, so they are not repeated

1. **One exact byte match is a hypothesis, not a finding.** `a01`'s unidentified field equals its
   stored CRC *exactly* — and it is coincidence (2 of 260). Verify across a population.
2. **Never invent geometry.** The external Blender importers emit consecutive-vertex triangles when a
   chunk has no index block. Measurement shows that fallback would invent almost every face in
   `a50`. Rejected here, and that rejection is why this file has faces to find rather than guesses.
3. **Read the debug dump before believing its numbers.** "50 items" and "56 items" were byte
   *offsets* read as counts.
4. **`String.Replace` on source files fails silently** on whitespace. It broke a router edit and a
   startup edit in one session; both were caught only by running the app. Use the Edit tool.
5. **Synthetic fixtures prove self-consistency, not correctness.** Build them from the real header —
   four hand-filled attempts each disagreed with the reader legitimately.
6. **When the honest answer is "blocked", say blocked.** Several findings here are negative results,
   and they are the most valuable output of the round.