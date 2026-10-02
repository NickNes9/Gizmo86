# Gizmo 86 roadmap

Updated 2026-09-30: Windows first; V1 reads, previews and exports the entire PC game. Modding is V2 or later.

## Working rules

- Work on one stage, verify it, provide a before/after report, then stop. Start the next stage only after the user approves it.
- Windows x64 is the current tested release target. macOS/Linux and Windows ARM64 verification are deferred. Keep the portable core independent of the desktop UI.
- The installed game stays read-only. Asset replacement requires a disposable copy, validation, a visible in-game result, and rollback.
- `.TNT` is an app-managed package; the game does not currently load it directly.
- Unknown assets remain discoverable and raw-exportable within supported containers. Preview/export support is not proof of replacement support.
- Do not distribute original game assets or patched game executables.

## V1 Stage 1 — Reliable Windows foundation

Scope: fix audit findings 3/4/5, expose existing export features, clean and verify affected code, produce a runnable EXE. Package loader hardening is deferred by the user.

- [x] Safe export to a new/empty destination; reject existing content and source-directory overlap.
- [x] Stage output in a sibling temporary folder; publish only after success; clean up on cancellation/failure.
- [x] Desktop search by name/format within the selected archive, shared by details and thumbnails.
- [x] Desktop selected/archive/catalog export, optional PNG/DDS, progress and cancellation.
- [x] Metadata, complete-payload SHA-256, bounded hex, and read-only UTF-8 text inspection.
- [x] Explicit unsupported-preview and incomplete-catalog coverage messages.
- [x] Windows publishing with an explicit runtime target; single-file, self-contained desktop and CLI.
- [x] Focused regression tests and cleanup of affected compiler/analyzer warnings.
- [x] Reconcile documentation and preserve earlier format requirements as historical reference.
- [x] Before/after report recorded in [STAGE1-REPORT.md](STAGE1-REPORT.md); CLI-first checks documented in [TESTING.md](TESTING.md).
- [ ] Final interactive search/texture-preview acceptance. **Partly closed 2026-10-02**: texture-preview acceptance and the *game* folder picker are verified, and the search box was fixed to filter the whole install (67 matches across 8 archives for `quickclaw`, with nothing open). Still open: the **export destination** picker is a different dialog that has never been confirmed end to end. See [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md).

Gate: clean build; full suite passes; packaged Windows EXE opens and reads the installed data; search/inspection/texture preview visibly work; export and preservation checks pass without modifying the game. Stop here after the gate.

Coverage: 16 ARC containers, 16,322 entries, four standalone image files. The 2,137 additional data files identified by earlier inventory are outside catalog export. Text is shown only where bytes decode as UTF-8 without binary controls. Hex display is capped at 4 KiB; hashes cover the full payload.

## V1 Stage 2 — Complete inventory and raw access — completed 2026-09-30

- [x] Read-only collection inventory and targeted Q/tool inspection documented in [COLLECTION-RESEARCH.md](COLLECTION-RESEARCH.md).
- [x] Reconcile installed PC files with collection references; establish signatures, identity and duplicate provenance.
- [x] Catalog every file in the PC install, including external `.geb`/`.dee`/`.smo` and nested containers.
- [x] Add complete raw export, global search and honest per-family coverage/unknown status.
- [x] Make the desktop browser filesystem-first: one ordinary folder/file tree, with ARC contents opened in place and loose files inspected in the same pane.

Gate passed: 2,164 physical files and 16,322 ARC entries accounted for; 18,486 raw payloads verified. Nested ARC fixtures pass; opaque proprietary bundles remain intact and unresolved. See [STAGE2-REPORT.md](STAGE2-REPORT.md). The unified browser's raw/text/hex inspection and the **All install files** window were visually accepted on 2026-10-02 — the inventory window settles at `18,486/18,486 items • 2,164 physical files`, matching this stage's figures: [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md). Decoded media previews remain in Stage 3. Stopped here.

## V1 Stage 3 — Images, audio and video — awaiting approval

Extend decoded image support; identify and decode actual PC sound/stream/movie families. Reuse converted PNG/WAV/movie references and evaluate bundled vgmstream on disposable sample copies. Add playback and standard exports for proven formats, bounded loading and cancellation. Preserve raw fallback for unknown formats. Inspect licenses before distributing external tools.

Gate: every claimed decoder has representative pixel/audio/video parity checks and a working Windows preview/export path. Stop and report.

## V1 Stage 4 — Models, levels and linked materials — awaiting approval

Prove mesh boundaries, positions, normals, UVs, topology, transforms and material records. Validate Q importer hypotheses against real fixtures; do not invent fallback faces or silently reuse a previous texture. Resolve material/texture identities through parsed archive tables. Preview correctly textured models/level geometry and export Blender-compatible glTF with images and source metadata. Inspect the collection's Blender/FBX files as reference candidates.

Gate: representative assets match reference geometry/material appearance and retain relationships on export. Stop and report.

## V1 Stage 5 — Skeletons, animation, scripts and structured data — awaiting approval

Decode native skeletons, weights, bind poses and animation tracks; preview clips on the correct rig and export timing/events where understood. Parse dataset sections, character/sound definitions, levels, shaders and particle data as evidence permits. Distinguish actual text from binary bytecode; label disassembly and unknown instructions. No asset modification is required for V1.

Gate: each claimed family has structural fixtures and visual/acoustic/reference validation; unknown variants remain clearly labelled and raw-exportable. Stop and report.

## V1 Stage 6 — Complete coverage and Windows release — awaiting approval

Publish a coverage matrix for every installed file and nested asset: identified, decoded, previewable, usable export, raw-only or unresolved. Validate bulk exports, relationship preservation, responsive browsing, cancellation and error recovery. A complete inventory/raw export is not equivalent to all formats decoded. Do not describe V1 as complete until promised preview/export capabilities are demonstrated; record any explicit user-approved exclusions.

Gate: the Windows EXE meets the agreed read/preview/export scope, with documented evidence and limits. Stop and report.

## V2 or later — Modding — deferred

`.TNT` loader hardening, validated import/encoding, no-change ARC/index round trips, disposable-game texture replacement and rollback first. General mod installation, dependencies/conflicts and independent replacement types follow. New levels and playable-character changes require registration, script, collision, rig and animation research. Each feature needs a repeatable in-game result and restoration; the installed baseline stays untouched until those gates pass.

## Later separate milestone — Modern Windows game settings — deferred

Resolution/aspect ratio/window mode first; antialiasing, filtering, effects and frame rates after measured compatibility tests. Version-specific EXE patches require fingerprints, expected bytes, backups and restoration. Wrappers/configuration remain separate from asset packages. Do not distribute patched game executables.

## Deferred platforms and historical research

macOS/Linux publishing resumes only after Windows workflows are proven and approved. Editor portability does not guarantee the game runs elsewhere. Earlier requirements: [ROADMAP-REFERENCE.md](ROADMAP-REFERENCE.md). Format evidence: [RESEARCH.md](RESEARCH.md).
