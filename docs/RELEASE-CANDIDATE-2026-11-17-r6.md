# Release candidate r6 - 2026-11-17

## Package

- Candidate folder: `artifacts/candidate-builds/pc-arc-jbsp-raw-sample-font-pairs-20261117-r6/`
- Run `Desktop/Gizmo86.exe`; matching CLI: `CLI/Gizmo86.Cli.exe`.
- The candidate includes the two matching acceptance pages, `JBSP-TEST.html` and `FREE-CAMERA-TEST.html`, plus a SHA-256 manifest for every package file.
- The standard publish and r5 candidate were not overwritten.

## Included source work

- Added capped, read-only sampling of up to 16 records from the PC JBSP first array. Text and JSON exports show record index, payload offset, and three raw 32-bit words. The fields are explicitly left semantically unknown.
- Added tentative low/high 16-bit printable-ASCII candidate labels for font key pairs. Raw keys are unchanged; candidate halves do not establish glyph mapping, atlas extraction, or kerning.
- Carries forward measured JBSP partition preview/OBJ export, PC ARC coverage, preview framing and rig association work, free-camera and guarded runtime debug experiments, and the provisional instance AABB overlay.

## Verification

- Focused JBSP reader tests: 8 passed. Font pair tests: 5 passed.
- Full Core suite: 1,202 passed, 12 optional tests skipped, 0 failed.
- Full Release solution build: 0 warnings, 0 errors.
- Candidate Desktop and CLI published self-contained for Windows x64. Release launcher checked as x64; the game display shim checked as 32-bit i386 and its Direct3D exports were found.
- Manifest lists 428 files; all listed sizes and SHA-256 hashes verified with 0 mismatches.

## Still requires acceptance or research

- No live Gizmo UI or Pitfall gameplay check was performed for this candidate.
- Runtime debug views and free camera remain experiments; AABB data is not verified as exact collision geometry.
- Full level assembly/geometry, first-array semantics, font glyph mapping and kerning are not complete.
- Accumulated source changes remain uncommitted on `main`; there were no additional source branches available to merge. Nothing was committed or pushed.