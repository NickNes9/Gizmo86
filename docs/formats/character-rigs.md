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
  byte[127]  matrix block           contents unresolved
  char[]     bone name              ASCII, NUL-terminated
```

The transform record is 156 bytes: 3 position floats, 4 quaternion floats, one
flags byte and 127 unresolved bytes. Parent/child indices are bounds-checked;
the text view prints the stored links, position, normalized quaternion and flag.
It explicitly identifies the matrix block as unresolved rather than displaying
its bytes as if their meaning were known.

Trailing bytes after the final bone are reported. The rig reader does not infer
skin weights, animation assignment or cross-character bone equivalence; those
are separate model/animation readers.
