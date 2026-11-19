# PC JBSP Spatial-Partition Preview — 2026-11-17

## Result

Gizmo's Files preview can switch from a level's matching static `models.arc`
mesh to polygons reconstructed from a measured subset of the level's `JBSP`
block. The view is labeled **JBSP spatial partitions**. It is a region/partition
debug view, not the rendered terrain, an assembled level, or Havok collision
geometry.

## Corpus evidence

The structural map and extracted `.jbsp` slices were already checked against
the installed PC `levels.arc` source inventory. This follow-up examined the
same 90 level payloads and found:

| Observation | Result |
| --- | ---: |
| Level entries with the measured JBSP layout | 90 / 90 |
| Entries with non-empty, previewable polygon geometry | 30 / 90 |
| Structurally valid entries with no polygons or vertices | 60 / 90 |
| Partition descriptor ranges that cover each polygon exactly once | 90 / 90 |
| Polygon owner IDs matching their descriptor owner | 90 / 90 |
| Polygon vertex ranges covering the vertex table exactly once | 90 / 90 |
| Polygon counts | 730 |
| Vertex counts | 2,888 |
| Polygon size range | 3–6 vertices |
| Vertices within 0.1 units of the referenced plane | 2,882 / 2,888 |

Signed plane references select a plane from the measured plane table and encode
an orientation choice. The polygon records select contiguous XYZ spans from
the vertex table; the partition descriptors group those polygons. The
remaining six vertex/plane residuals are concentrated in two polygons in
`a03b`, where the largest measured residual is 3.132 units. Those records are
retained in the preview but flagged here as anomalous; the cause is unknown.

## Implementation safeguards

Before creating a preview surface, the reader checks the enclosing JBSP block,
array counts, partition ranges, unique owners, polygon ownership, vertex spans,
plane indices, finite plane/vertex values, and complete non-overlapping
coverage. It caps generated partitions, polygons, and vertices. The view opens
in wireframe so overlapping partition planes are easy to distinguish; filled
modes use a repeatable color per partition. A bad or unsupported record fails
the switch without replacing the currently displayed preview.

The Files Text and JSON views now include at most the first 16 raw records from
the first 12-byte group as three little-endian 32-bit words, with their offsets
in the original level payload. The sample is explicitly labeled as unknown
raw data; it is not decoded into nodes, portals, planes, or collision fields.
The reader verifies that the supplied map belongs to the payload and enforces a
maximum of 64 records for callers that need a different bounded sample. This
makes the remaining group reviewable without assigning unsupported semantics.

The refreshed Release CLI exported the installed PC `a03b` entry to a new
folder at `artifacts/research/pc-jbsp-array0-view-20261117-r1/`. Its JSON and
text outputs both contain the 16-of-37 sample; the first record is at payload
offset `0x3F4AA` with raw words `00000000 00000001 FFFFFFFF`. All four generated
artifacts (JSON, text, exact JBSP block, and OBJ) matched their manifest paths,
sizes, and SHA-256 hashes. This verifies that the sample is wired through the
real PC export path, not that its semantics are known.

## What this is useful for

- Inspect the spatial segmentation and relative layout represented by PC level
  records.
- Compare partition polygons with the separate static level mesh preview.
- Guide future research into level assembly and which data feeds terrain,
  placement, or visibility systems.
- Compare the remaining first-array raw words across levels while testing
  candidate structures against separately decoded geometry.

## Geometry export — 2026-11-17

When the Export As option extracts a measured JBSP block, Gizmo now also writes
`<level>.jbsp.obj` for entries whose partition polygons are previewable. The OBJ
keeps the native game axes and writes the empirically reconstructed triangles,
per-partition groups, and decoded plane normals. Entries with no polygon geometry
still export the exact `.jbsp` block and report why no OBJ was produced. No
materials, UVs, placed objects, or assembled terrain are invented.

It does **not** currently provide level object placement, material/texture
assignment, portal/connection geometry, Havok collision shapes, or a gameplay
collision overlay. Do not import this view as an exact game map or collider
source.

## Provenance and verification boundary

The original structural lead is DaveUltra's user-supplied Ghidra PC database:
`docs/research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md`. Its embedded
executable does not match the installed PC executable, so its fixed addresses
remain unusable for runtime hooks. The polygon field mapping is an independent
corpus observation against the installed European PC level files, not a claim
that the Ghidra pseudocode proved those fields. This is a parser and model
preview; live visual acceptance in Gizmo remains separate.
## First JBSP record-group shape — 2026-11-17

A reproducible pass over the preserved raw PC `levels.arc` export examined 90 level payloads and 1,499 records in the first 12-byte JBSP group. The report is at `artifacts/research/pc-jbsp-array0-shape-20261117-r1.json`; the read-only analyzer is `scripts/research/Measure-PcJbspFirstArrayShape.ps1`.

| Corpus observation | Result |
| --- | ---: |
| Levels with one bounded measured JBSP block | 90 / 90 |
| First-group record count equals plane-record count | 90 / 90 |
| `word0 >> 1` falls inside that level's plane-count range | 1,499 / 1,499 |
| `word1` falls inside its first-group index range | 1,499 / 1,499 |
| `word2` is an in-range index | 291 / 1,499 |
| `word2` equals `0xFFFFFFFF` | 1,208 / 1,499 |
| `word2` has any other value | 0 / 1,499 |
| `word0` has its low bit set | 381 / 1,499 |
| `word1` is a permutation of all first-group indices | 60 / 90 levels |

These measurements strongly suggest compact index-like fields. `word0 >> 1` is a candidate plane selector with a low-bit flag, but the corpus alone does not prove that interpretation. `word1` and the optional `word2` values look index-like; they are not labeled as child links because the report contains no verified use-site semantics, and a plain-tree interpretation is not established. The application therefore continues to show these fields as raw words with offsets.

The analyzer reads each payload, finds exactly one bounded block matching the measured length equation, checks the group ranges, hashes each source file for provenance, and creates a new JSON output without overwriting. It does not modify game data or Gizmo behavior. The next useful evidence is a matching-build reader/use site for these record fields or a traversal behavior that can be checked against the corpus.
