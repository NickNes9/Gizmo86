# Offline humanoid roster retarget audit

Updated 2026-10-23. This is a read-only review of the archived roster profiles and the current native-rig retarget notes. It does not change the installed game or the accepted StClair runtime path.

## Finding

The archived roster profile was a mesh-index rewriter. Its generator declared Harry’s player-compatible 76-joint order as the target and rewrote 16-bit command-1 joint references in each model mesh. The matching README explicitly says that vertex positions, skin weights, materials, transforms, and command tags were preserved byte-for-byte. That operation did not convert a candidate’s bind pose or weight layout into Harry’s.

The saved maps show direct same-name correspondence for the core clavicle, upper-arm, forearm, hand, and named finger joints on Leech, Mole, Bittenbinder, Graham/Pilot, and all three Explorer variants. Finger nub/end-marker joints commonly fall back to their nearest mapped parent. Native Chief uses Bip02 names normalized to Bip01; Pusca has a custom Pusca_MASTER root fallback and a HandCenterL parent fallback. These name mappings do not prove that the joints have compatible rest orientations, bind matrices, palette semantics, or skin influences.

This makes additional name aliases or blanket motion scaling unsupported as a fix for the reported shoulder and hand faults. The old mesh-index profile and the currently accepted StClair separate-render-rig route are different systems. The StClair path should remain unchanged while other rigs are assessed.

## Model evidence

| Resource | Source rig | Archived mapping observation | User result |
|---|---:|---|---|
| leechmodel | 63 bones | Core arm/hand names match; end markers use parent fallback | Hands misplaced; feet penetrate ground |
| themole | 60 bones | Core arm/hand names match; end markers use parent fallback | Hands misplaced; feet penetrate ground |
| chief | 73 bones | Bip02 prefix normalization; core arm/hand names match | Shoulder alignment wrong |
| pusca | 74 bones | Custom root fallback; HandCenterL maps to the hand parent | Shoulder alignment wrong |
| ExplorerModel | 53 bones | Core arm/hand names match | Shoulder alignment wrong |
| explorermodel_type2 | 53 bones | Core arm/hand names match | Shoulder alignment wrong |
| explorermodel_type3 | 53 bones | Core arm/hand names match | Shoulder alignment wrong |
| bernardmodel | 61 bones | Core arm/hand names match | Shoulder alignment wrong |
| Pilot (Graham) | 63 bones | Core arm/hand names match | Reported totally broken despite grounded feet |

The CSV rows come from the archived mesh reindex preparation under workspace-archive/PersonalProjects-20261016/pitfall-mesh-investigation. The table is structural evidence only; it is not evidence that the old retargeted meshes are installed or that any listed character passes in-game.

## Next safe technical step

Parse each candidate’s native rig and skin palette from the preserved PC archive, then compare Harry and target local/global bind transforms, parent chains, and per-vertex influences around the shoulders, wrists, and feet. Use those measurements to build per-rig render-palette profiles and offline deformation previews. Only add a runtime route after an offline profile is coherent; validate each character separately in gameplay while preserving the accepted StClair route.

## Generated Harry-to-rig crosswalk — 2026-10-25

The existing `model translations-all` CLI command was run offline against the installed `characte.arc`. It parsed 268 character records and emitted 2,432 candidate bone rows across 32 profiles, plus coverage and Nicole-player CSVs. The StClair candidate has Harry's 76-bone rig as its source and StClair's 64-bone rig as its target. Only 35 mappings are direct name matches (34 parent-compatible); 41 source bones fall back to the nearest mapped parent.

This exposes a concrete reason not to apply the generic candidate profile to the accepted StClair runtime route: Harry `Spine2` and `Spine3` both fall back to StClair `Spine1`, and Harry `Neck1` falls back to StClair `Neck`. The profile is labeled candidate and was not installed or applied. The accepted hand-authored runtime mapping remains separate. The report includes local and root-relative positions to support further rig-specific analysis.

Files: `artifacts/research/rig-crosswalk-20261025/harry-to-character-rigs.csv`, its `.summary.csv`, and the `.nicole-player.csv` plus summary.

## Provenance

- Archived generator: artifacts/workspace-archive/PersonalProjects-20261016/pitfall-mesh-investigation/profile-staging/Prepare-Profile.ps1
- Archived profile README: artifacts/workspace-archive/PersonalProjects-20261016/pitfall-mesh-investigation/profile-staging/README.md
- Per-resource maps: artifacts/workspace-archive/PersonalProjects-20261016/pitfall-mesh-investigation/retargeted/*.map.csv
- User-observed roster status: RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md
- Current native render-rig behavior and limits: RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md
