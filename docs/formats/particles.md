# PC particle definitions

**Status:** Gizmo has a bounded structured Text view for `particle.arc`. It lists
the measured record envelope and raw numeric words; it does not recover particle
source, assign field names, simulate the effect, or claim the asset is replaceable.
Hex and raw export preserve the installed bytes.

## Measured layout

Source: installed PC `D:\Games\Pitfall - TLE\Game\data\particle.arc`, read-only.
All **650** entries have a printable embedded name that matches the ARC entry
name case-insensitively. After the name and NUL, each record fits:

```text
char[]       embedded name       printable ASCII, NUL-terminated
uint32[N]    unclassified words  little-endian; N varies by record
uint8        final byte           0x00 in every surveyed entry
```

The first word is `14` (`0x0000000E`) in all 650 entries. The measured word-count
distribution is:

| Words | Entries |
| ---: | ---: |
| 79 | 39 |
| 80 | 557 |
| 81 | 3 |
| 82 | 26 |
| 83 | 12 |
| 85 | 2 |
| 86 | 3 |
| 88 | 2 |
| 91 | 5 |
| 95 | 1 |

The final byte is zero for all 650. Its role is not established, so it is shown
as a stored byte rather than labelled padding or a terminator. The common first
word may be a version or type marker, but that also remains unconfirmed. Each
word is printed as hexadecimal plus a finite `float32` interpretation where
possible; the float rendering is an alternate interpretation of the same bits,
not a field-meaning claim.

## Sound and resource-link check

No word in any particle record equals a `StoredCrc` identity in the installed
`sounds.arc`, `samples.arc`, or `particle.arc` tables. This rules out those
direct 32-bit IDs in the measured word region; it does not rule out an indirect
index or a reference encoded in another way. Therefore the zero final byte and
the remaining words cannot currently be called a footstep-sound link.

Sound relationships are decoded separately: all **3,301** sample-reference
slots in **1,813** sound cues resolve to `samples.arc`, and all **68**
`audiostr.arc` stream identities resolve to Dee resources through `StoredCrc`.
Scripts have no trailing bytes in the installed PC corpus. The disassembler
recognizes typed sound and particle resource classes, but the present evidence
does not establish a mapping from particle words to footstep cues.

## Validation and limits

A read-only corpus pass rendered all 650 entries without a partial decode. The
Text view checks the name, record bounds, word alignment, and safety limits
before displaying values. A malformed or unsupported shape reports why the
structured view stopped, while Hex and raw export remain available. A future
semantic decoder needs an engine loader, a verified runtime trace, or an
independent format definition before any numeric word can be named.
