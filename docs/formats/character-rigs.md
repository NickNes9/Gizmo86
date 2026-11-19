# PC character rig records

**Status:** Gizmo's Text tab shows the known hierarchy and reference-pose fields
from `characte.arc`. This is a structured view of binary rig records, not source
code or proof that a character is playable. Hex and raw export preserve the full
payload.

## Measured record structure

Source: installed PC `D:\Games\Pitfall - TLE\Game\data\characte.arc`, read-only.
The bounded reader decoded all **268** entries without a partial decode. Each
record contains a NUL-terminated character name, a signed bone count, then one
record per bone:

```text
char[]       character name        ASCII, NUL-terminated
int32        bone count
repeat bone count times:
  int32      parent index
  int32      child count
  int32[]    child indices
  float32[3] rest position
  float32[4] rest quaternion        X, Y, Z, W; normalized for display
  uint8      transform flags
  float32[16] reference matrix      row-major, 64 bytes
  float32[16] inverse matrix        row-major, 64 bytes
  char[]     bone name              ASCII, NUL-terminated
```

Each transform record is 157 bytes: 12 bytes of position, 16 bytes of quaternion, one flags byte, then two 64-byte matrices. The reader labels these `ReferenceMatrix` and `InverseReferenceMatrix`; parent/child indices are bounds-checked. The text view prints the stored links, position, normalized quaternion and flags.

Trailing bytes after the final bone are reported. The rig reader does not infer
skin weights, animation assignment or cross-character bone equivalence; those
are separate model/animation readers.

## Reference-matrix comparison — 2026-10-25

A static comparison across the installed PC catalog measured all 4,372 bones in 268 rigs: every `ReferenceMatrix` matches the rotation-only matrix reconstructed from the stored rest quaternion at decoded float precision, and each `InverseReferenceMatrix * ReferenceMatrix` product is identity with zero measured residual. This means the stored matrices provide no independent bone-axis correction beyond the quaternion. It does not determine whether each rest position is local or global; that question must be settled from hierarchy and importer behavior.

See the [FBX rig-export audit](../FBX-RIG-ANIMATION-EXPORT.md#rig-reference-matrix-audit--2026-10-25) for exporter implications and remaining visual import limits.
