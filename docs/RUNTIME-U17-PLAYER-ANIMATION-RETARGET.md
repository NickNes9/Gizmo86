# U17 player animation retargeting

## What Gizmo now does

The model preview has an **Animation set** selector independent of the selected model rig. A model can stay bound to its own character rig while a clip comes from Harry's or another available animation set. Clip channel counts are checked against the chosen source rig, and the existing pose sampler applies the mapped motion to the preview target rig. Playback controls and layered clips remain available.

For an experimental live character choice, Gizmo reads the selected install's `models.arc` and `characte.arc`, resolves the target model's original rig, selects Harry's player rig or `nichole_AS_HARRY` for Nicole/Micah paths, and builds a compact `GZRT` profile in the existing player rig's bone order. This matches the live actor, whose rig key and 76-bone layout remain the selected animation rig after the model's skin references are reindexed. Every player bone is preserved; direct, parent-compatible target matches receive the target/source segment-length ratio, while unmatched bones keep scale 1.0. Rotations remain unchanged.

Gizmo writes the profile beside the one-shot live-character request. The game helper validates the packet and target resource key, then attaches a callback only to the verified player's embedded EIDYModel table. It checks the active player actor, selected model key, target rig key, target bone count, and the known callback signature before writing a pose. The helper saves the shared pose buffer, maps/scales it for the target rig, builds the player's matrices, and restores the buffer. NPC callbacks continue through the original table.

Applying the same character again can update or clear a profile without forcing a model reload. Ordinary characters send an empty profile to remove a prior experimental profile. A profile is disabled when Gizmo cannot uniquely resolve the source or target rig or cannot build any safe bone links.

## Evidence and limits

The runtime layout comes from the saved disposable-game capture described in [U15](RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md): player pointer at `0x00917034`, player EIDYModel at actor `+0xB4`, target rig pointer at component `+0x18`, resource key at rig `+0x0C`, bone count at `+0x18`, pose buffer at `0x00917940`, and 48-byte pose records. The matrix builder is loaded-image address `0x0061B860`; its known callback table and entry signature are checked before the helper patches the player's component table. The supported executable fingerprint and existing engine bridge signature checks remain required.

The bone associations and segment ratios come from the parsed disposable `characte.arc` and the U14 profile generator. Only direct-name, parent-compatible pairs affect segment scales; the packet maps every player bone to the same player-bone index so unmatched bones retain their ordinary animation. The runtime serializer is covered by focused packet-format and mapping tests.

The earlier StClaire runtime test exposed a mismatch: the helper expected its 64-bone original rig, while the live player actor retained the 76-bone Harry pose layout. The profile therefore did not attach, consistent with the reported floppy hands. The packet now targets the live player layout and applies StClaire's measured segment ratios. This correction still needs in-game validation in the disposable copy. Check idle, walk/run, jump, a character reapply, and an area change; confirm the log records `animation retarget attached to player` for StClaire before judging the hand result.

The updated app and helper are published at `artifacts/publish/Gizmo86/win-x64`; the packaged 32-bit helper hash matches the native build. No game archive or installed helper was changed while implementing this stage. Apply the helper to the disposable game copy through Gizmo before testing; these choices remain experimental until the in-game checks above pass.

## 2026-10-18 runtime follow-up

The disposable game log confirms the retarget profile loaded for StClaire and attached to the 76-bone player pose, but the user still observed broken fingers. Runtime translation scaling now excludes hand and finger bones because the selected mesh already uses player-rig palette indices. The helper also retains an active experimental model key and re-applies it to a replacement player actor once that actor's current model resource is valid. In-game confirmation of the hand appearance and location transition remains pending.
Exploratory Harry idle/run rotation comparison renders are preserved under [animation rotation inspection research](research/animation-rotation-inspection/README.md); they remain diagnostic references, not an in-game acceptance result.
