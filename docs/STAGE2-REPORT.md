# Stage 2 before / after report

Verified 2026-09-30. Windows PC; installed sources and research collection remained read-only.

## Before

The catalog exporter covered 16,322 archive entries and four standalone images. It did not account for every physical file, including 2,137 other data files. Search was scoped to a selected archive in the desktop. Unknown external files lacked a unified identity/export path.

## After

- Complete install inventory: 2,164 physical files, including 2,157 under `Game/data`, and 16,322 contained ARC assets. Physical source size: 1,234,050,108 bytes. Total searchable/exportable identities: 18,486.
- Each item records its physical source, container depth, absolute byte range, full SHA256, leading signature, format evidence and coverage status. Identified does not mean decoded or previewable. 6,848 items currently remain raw-only/unresolved.
- Bounded recursive ARC inspection, validated on nested fixtures. No deeper ARC containers were recognized in this installed copy. Proprietary bundle sections are retained as complete bytes; general bundle/model section parsing remains later work. Recursion and entry-budget limits are stated, not silently treated as full decoding.
- Global path/name/format/coverage search, metadata/text/hex inspection and selected/all raw export in the new **All install files** desktop window. Existing decoded Game Data previews remain available.
- CLI `inventory` provides inventory JSON, global search, exact-ID inspection, full raw export and read-only export verification. Ctrl+C cancels inventory/export. CLI-first runner now records the complete inventory and can verify a full-install export.
- Exports retain physical paths/extensions under `files/`. Contained assets use stable ID-derived names under `payloads/`, with `inventory.json` mapping names and source offsets. Export is staged; existing content/source overlap and linked paths are refused. Cancellation, source changes and failures do not publish incomplete output.

## Research

All 2,061 GEB files are WAV PCM. All 68 DEE and six SMO files are Bink media. Findings, header caveats and independent tool probes are documented in [external-media.md](formats/external-media.md).

Compared all 18,396 files in the collection's `PC` folder by SHA256 and length: 16,324 reference files matched at least one installed identity; 2,072 did not. Matching content may be duplicated or empty, so it does not by itself prove a semantic association. There are 412 repeated hash/length groups in the install inventory. PCM comparison found 2,055 reference WAVs were shorter prefixes of the installed PCM; six reference WAVs were empty.

## Verification

- Build: zero warnings/errors. Core suite: 822 passed, zero failed/skipped, including eleven new inventory/preservation tests.
- Full raw export: 18,486 payloads; verification found zero differences.
- Altered exported `ReadMe.txt`: verifier returned failure and one mismatch, left the altered bytes untouched; the disposable output was then restored and clean verification repeated.
- Every source identity, length and SHA256 matches the inventory captured before testing. Evidence: `artifacts/research/stage2-source-preservation.json`.
- Packaged Windows x64 CLI exercised for global Bink search and ReadMe inspection. Desktop and CLI EXEs published; desktop source/XAML compiled. Desktop interaction/layout checks were deliberately not repeated; new window visual acceptance and native folder-picker completion are unverified.

CLI run evidence: `artifacts/verification/`; detailed collection/media/negative-check JSON: `artifacts/research/`. Research recipes: `scripts/research/`.

## Checkpoint

Stage 2's inventory and byte-preservation gate is complete for this installed PC copy. This does not claim all nested proprietary structures or media/models/animations are decoded. Stage 3 is the next approval checkpoint: usable image/audio/video exports and previews. Modding and executable graphics changes remain deferred.

## Implementation sources

Filesystem traversal/error semantics were checked against [.NET EnumerationOptions](https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions?view=net-10.0); export publication against [Directory.Move](https://learn.microsoft.com/en-us/dotnet/api/system.io.directory.move?view=net-10.0). The desktop folder picker follows [Avalonia StorageProvider](https://docs.avaloniaui.net/docs/services/storage/storage-provider). No additional runtime dependencies were introduced.

Final acceptance logs: `artifacts/verification/b5693483292c41b3a028ffd11e2b57e0/summary.json` (822 tests, clean build, zero preservation differences).
