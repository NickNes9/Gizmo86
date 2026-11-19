# Release candidate r5 — 2026-11-17

## Candidate

- Folder: `artifacts/candidate-builds/pc-arc-jbsp-obj-preview-20261117-r5/`
- Windows x64 app: `Desktop/Gizmo86.exe`
- CLI: `CLI/Gizmo86.Cli.exe`
- Hash manifest: `build-manifest.json`
- Files/JBSP/font/OBJ checks: `JBSP-TEST.html`
- Runtime camera/entity/AABB checks: `FREE-CAMERA-TEST.html`

## Work completed

- Added an OBJ sidecar for measured JBSP partition polygons when exporting a PC
  level. The export keeps the raw level and exact `.jbsp` block. A valid empty
  partition does not produce made-up geometry or an OBJ.
- Fixed a preview regression: known Nicole model-to-NPC rig associations are
  retained when palette joints 68/69 require the existing, evidence-based
  player-rig fallback.
- Updated timer CSV coverage for the current `HH:MM:SS:milliseconds` format and
  frame columns. Updated control tests for the intended rule that duplicate key
  assignments are warnings, with Pause and Menu Back allowed to share a key.
- Updated the real-install asset census. `binaries.arc` contains
  `memory card icon_ps2.ICN` plus `xbox_memcard_icon.xbx` and
  `xbox_memcard_icon_small.xbx`; the PC browser recognizes the first as a PS2
  ICN model and the latter two as Xbox XPR0 textures.
- Rechecked a duplicate StClair candidate pair by comparing all 234 relative
  files and their SHA-256 hashes. The duplicate folder was removed after its
  references were redirected to the identical retained candidate, saving
  111,516,209 bytes. Other snapshots remain because they contain distinct
  experiments and acceptance states.

## Verification

- Full Core suite: 1,207 total; 1,195 passed, 12 skipped, 0 failed. Skips require
  an optional loose-texture extraction folder.
- Full Release solution build: 0 warnings, 0 errors.
- Runtime/game features inherited from r4 have not been accepted in gameplay.
  In particular, free-camera input, wireframe, effector trigger volumes, and
  candidate AABB placement/meaning need a live run. The Files preview and
  `.jbsp.obj` need visual acceptance in Gizmo.

## Source and merge state

`main` and `origin/main` shared base commit
`31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`. No other source branch was ready
to merge; dated candidate folders are compiled snapshots rather than source
branches. r5 was built from the accumulated uncommitted worktree. No commit or
push was made.

## Scope limits and documentation note

The OBJ is only the empirically reconstructed partition polygon subset. It is
not assembled terrain, placed objects, material mapping, or Havok collision.
Depth-complexity visualization remains research-only because D3D9 occlusion
queries count depth-passing samples rather than hidden overdraw, and a true
heatmap requires a safe replay across mixed fixed-function and shader draw
paths. Font byte-to-glyph mapping and kerning also remain unresolved.

During the research-index update, the root `docs/RESEARCH.md` was restored from
Git after an uncommitted index-only edit was overwritten. Recent summary links
were reconstructed from the surviving topic documents; those topic files and
source evidence remain intact, but the exact prior index-only wording may not
be recoverable.
