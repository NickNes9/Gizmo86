# Rig parser correction and final live-evidence boundary — 2026-10-20

## Proven format correction

The fixed per-bone transform is **157 bytes**, packed without padding:

| Offset | Bytes | Value |
| ---: | ---: | --- |
| 0 | 12 | Model-space rest position |
| 12 | 16 | Reference quaternion X,Y,Z,W |
| 28 | 1 | Transform flags |
| 29 | 64 | Reference rotation matrix, 16 floats |
| 93 | 64 | Inverse reference matrix, 16 floats |
| 157 | variable | Actual NUL-terminated bone name |

The old 156-byte reader consumed one byte too few. The last byte of inverse matrix M44=1.0 (`00 00 80 3F`) was interpreted as the ASCII '?' at the front of the bone name. The apparent 127-byte unknown block was therefore the first 127 bytes of two 64-byte matrices.

Validation covered **all 268 rigs and 4,372 bones** in the original PC `characte.arc`: zero layout errors; zero genuine leading '?' names. Corrected names equal the old reader's names with the artificial '?' removed. Parent/child links, indices, rest positions, normalized rest quaternions, transform flags, rig names, bone counts, and trailing-byte counts are unchanged.

The first matrix agrees with the quaternion's rotation matrix, maximum element difference `4.172325e-7`. Matrix × inverse agrees with identity, maximum element error `1.1920929e-7`. Both have zero translation in these tested records. These are redundant reference-orientation data, **not an independent renderer-facing transform**. The discovery does not justify inventing facing metadata or enabling new live routes.

## Staged changes

- `src/Gizmo86.Core/Models/CharacterRigReader.cs`: reads 157 bytes; reads and retains both matrices as `ReferenceMatrix` and `InverseReferenceMatrix`; returns the actual bone name.
- `scripts/research/rig-layout-tests/Program.cs` and `.csproj`: compile the actual candidate reader alongside the published baseline reader under a separate assembly alias. Compare every archived rig and test a synthetic packed record with asymmetric matrix values, so exact offsets and stored values are verified independently of identity matrices.
- `scripts/research/roster-probe/Program.cs`: includes full-archive layout investigation and raw evidence generation.
- `baseline/src/Gizmo86.Core/Models/CharacterRigReader.cs`: byte-exact original backup.

The native retargeter's existing name normalization accepts both old prefixed and corrected names. No native solver or slider code was changed by this parser pass. No desktop package was built or installed; broader application integration still needs its normal build/test gates, including legacy synthetic rig fixtures that may encode the old layout.

Test command from the candidate root:

```powershell
dotnet run --project scripts/research/rig-layout-tests/rig-layout-tests.csproj -c Release
```

Observed result: `PASS: 153290 parser assertions; 268 rigs; 4372 bones; packed matrix fixture`.

Raw aggregate evidence: `build/rig-probe/bin/Release/net10.0/roster/rig-layout-validation.json`.

## Why on-disk code does not finish runtime proof

The original executable's PE layout was read directly:

- Image base `0x00400000`, SizeOfImage `0x00569000`.
- `.text` starts at `0x00401000`, virtual size `0x0055A000`, but raw size only `0x001B6400`.
- The raw-backed text therefore ends before `0x005B7400`.
- Runtime call sites `0x0060FC40`, `0x006180B0`, `0x0061B860`, `0x00621120`, and `0x00622630` are not raw-backed by that on-disk text. Direct disassembly at the getter address produced no instructions.

The initialized runtime image is required to inspect these call sites. The earlier documented module capture is absent from this checkout. Metadata matrices cannot substitute for that code. Model suffixes remain unresolved as described in the gate audit.

## Minimal diagnostic capture recipe (not executed)

This recipe is for a later explicitly authorized diagnostic session. It does not require enabling a new generic retarget route first.

1. Use the disposable game and preserve existing model/archive/helper hashes. Capture the initialized main-module memory at base `0x00400000` for its PE SizeOfImage (`0x00569000` for this executable), with a page-readability map and on-disk executable SHA-256. This supplies code for offline disassembly of the getter, release, matrix builder and both render callbacks above.
2. Capture the existing StClair path as the control: actor pointer from `0x00917034`, actor model key at `actor+0x130`, component at `actor+0xB4`, source rig pointer at `component+0x18`, rig key at `rig+0x0C`, count at `rig+0x18`, and frame token at `0x0091779C`. Record the matrix-builder argument without assuming it is a pointer; copy any referenced bytes only after validating their accessible range.
3. At one neutral/idle frame and one run frame, preserve the 76×48-byte source pose at `0x00917940`, target pose produced by the candidate, target palette, model/world transform and full draw-call arguments. Capture the same palette identity at model draw (`0x00622630`) and piece callback (`0x0060FC40`), with actor/frame tags. This verifies facing and palette lifetime through the frame.
4. For the first additional <=76-bone candidate, prefer Generic Native: model key `05C04BDC`, rig key `1AFAEA02`, 52 bones, original-model hash `4734953CD83BE3B4EC430F4CB20686A4A96A53364A45B3ABB3F96982007AE721`. First capture its normal native NPC renderer, including model/world transform and native palette; do not send reindexed player-skin bytes to a native palette. Compare anatomical forward direction and root transform against the known control. Identity facing is not assumed.
5. Inspect initialized getter/release code offline to establish the reference-count field and ownership contract. Then a diagnostic acquire/reuse/switch trace can record requested key, returned pointer/vtable/key/count, cache hit, acquire/release count and frame identity. Require no release while any frame's palette references that resource. A bounded process-lifetime per-key cache is acceptable only after this ownership contract is established.
6. Keep target counts <=76 during this first extension. Do not probe the 102-bone parachute route by writing farther into the shared pose buffer. A larger route requires a separately proven allocation or builder input redirection.

Acceptance for a new enabled profile requires all four together: native skin identity, verified model/rig keys and source path, verified facing, and stable palette/resource ownership. Until those facts are captured, the loader remains StClair-only. **No new live routes were enabled in this pass.**

All artifacts remain under the candidate workspace. No Pitfall launch and no D: writes occurred.
