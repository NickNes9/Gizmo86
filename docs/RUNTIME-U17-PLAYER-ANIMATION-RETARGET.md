# U17 player animation retargeting

## What Gizmo now does

The model preview has an **Animation set** selector independent of the selected model rig. A model can stay bound to its own character rig while a clip comes from Harry's or another available animation set. Clip channel counts are checked against the chosen source rig, and the existing pose sampler applies the mapped motion to the preview target rig. Playback controls and layered clips remain available.

For an experimental live character choice, Gizmo now reads the selected install's `models.arc` and `characte.arc`, resolves the target model's rig, selects Harry's player rig or `nichole_AS_HARRY` for Nicole/Micah paths, and builds a compact `GZRT` profile. The profile includes unique direct-name bone matches with compatible parent chains. Translation ratios use the target/source segment lengths; rotations remain unchanged. Unmatched target joints retain neutral pose transforms and the target rig supplies their rest positions.

Gizmo writes the profile beside the one-shot live-character request. The game helper validates the packet and target resource key, then attaches a callback only to the verified player's embedded EIDYModel table. It checks the active player actor, selected model key, target rig key, target bone count, and the known callback signature before writing a pose. The helper saves the shared pose buffer, maps/scales it for the target rig, builds the player's matrices, and restores the buffer. NPC callbacks continue through the original table.

Applying the same character again can update or clear a profile without forcing a model reload. Ordinary characters send an empty profile to remove a prior experimental profile. A profile is disabled when Gizmo cannot uniquely resolve the source or target rig or cannot build any safe bone links.

## Evidence and limits

The runtime layout comes from the saved disposable-game capture described in [U15](RUNTIME-U15-SKIN-BINDING-ANIMATION-PREVIEW.md): player pointer at `0x00917034`, player EIDYModel at actor `+0xB4`, target rig pointer at component `+0x18`, resource key at rig `+0x0C`, bone count at `+0x18`, pose buffer at `0x00917940`, and 48-byte pose records. The matrix builder is loaded-image address `0x0061B860`; its known callback table and entry signature are checked before the helper patches the player's component table. The supported executable fingerprint and existing engine bridge signature checks remain required.

The bone associations and segment ratios come from the parsed disposable `characte.arc` and the U14 profile generator. Only direct-name, parent-compatible pairs enter the runtime packet; fallback ancestor links are deliberately excluded to avoid two source joints writing the same target joint. The runtime serializer is covered by focused packet-format and mapping tests.

This is a first runtime implementation and has **not been validated in a running game**. In particular, the assumption that the shared pose buffer contains the Harry/Nicole player animation pose immediately before this specific player's matrix callback must be checked in the disposable copy. The helper logs when it attaches and when the runtime rig does not match. A successful build or profile acceptance does not prove the character animates correctly. Start with StClaire, then Micah, then a Nicole clothing variant; check idle, walk/run, jump, transitions, and an area change. If the helper does not log `animation retarget attached to player`, the profile was not applied.

The updated app and helper are published at `artifacts/publish/Gizmo86/win-x64`; the packaged 32-bit helper hash matches the native build. No game archive or installed helper was changed while implementing this stage. Apply the helper to the disposable game copy through Gizmo before testing; these choices remain experimental until the in-game checks above pass.
