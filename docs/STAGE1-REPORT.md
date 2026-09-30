# Stage 1 before / after report

Updated 2026-09-30. Windows foundation checkpoint; V1 decoding work remains staged in ROADMAP.md.

## Before

The desktop did not expose the existing catalog exporter. Destination handling could overwrite output; failures and cancellation could leave partial output. Inspection and unsupported-format feedback were limited. Windows publication and compiler/analyzer cleanup required attention. Preservation verification re-exported before comparison, which could conceal modified output.

## After

- Catalog export requires a new or empty destination and rejects source overlap. Output is staged and published only on success, with cancellation/failure cleanup.
- Desktop adds archive search, selected/archive/catalog export, PNG/DDS options, progress/cancellation, full-payload hashes and bounded hex/text inspection.
- Unsupported preview and catalog gaps remain visible. Core operations remain independent of the desktop.
- Preservation verification reads existing output without regenerating it.
- Windows x64 desktop and CLI self-contained executables are published under artifacts/publish.
- CLI-first verification saves per-step logs, durations, exit codes and JSON results; see TESTING.md.
- Collection research and future work are documented separately in COLLECTION-RESEARCH.md and ROADMAP.md.

## Evidence and limits

Earlier checks in this work session passed 811 tests with no failures or skips; the solution built with zero warnings/errors. Full catalog preservation matched 16,326 files with zero mismatches, missing or extra files and four standalone codec round trips. A deliberately altered exported font was detected and left untouched by verification, then restored. Game sources were not modified.

The final packaged desktop opened with the installed PC data loaded: 20 ARC candidates, 16,322 entries, four standalone images and zero unreadable files. Inspection tab labels fit after a layout fix. Native export folder-picker completion has not been verified end to end; backend/viewmodel export and cancellation checks provide the current evidence. Final interactive search/texture-preview acceptance remains pending; CLI verification does not replace it.

Current catalog export excludes other installed file families. Complete inventory, nested containers, audio/video, textured models, rigs, animations and scripts are future V1 stages. Modding and game executable graphics changes are deferred. No clean-machine or ARM64 release claim is made.

Fresh CLI evidence is recorded in artifacts/verification/<run>/summary.json and its sibling logs. Keep the remaining interactive gate explicit before marking Stage 1 complete.
