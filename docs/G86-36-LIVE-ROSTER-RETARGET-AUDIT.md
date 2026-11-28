# Live character roster retarget audit

Source review: 2026-11-28. This records what the current app/helper path does and separates it from visual gameplay acceptance.

## Character selection routes

`PcLaunchCheatService` distinguishes three groups:

- **Native palette / ordinary model choices:** Pitfall Harry, Nicole, Native Athlete, Old School Harry, and Harry Snow Gear. These send a disabled GZRT profile and use the game's existing player palette path.
- **Experimental native-render-rig retargets (24):** Nicole Stages 1, 2, 3, 5, 6, Nicole Snow Gear, Leech, Mole, Native Chief, Pusca, Renegade Native, Shaman, Spinja, Henchman, Explorer 1–3, Bush Ninja, Renegade Bush Ninja, StClair, Generic Native, Bittenbinder, Graham/Pilot, and Micah. Twenty-three use the managed v7 profile table; StClair retains its separate legacy profile and native-rig setup. Gizmo reads the selected install's model and rig archives, verifies the model entry name and captured SHA-256, resolves the target rig, and creates a GZRT profile. Nicole variants and Micah use `nichole_AS_HARRY` as the source animation rig; the other entries use Harry.
- **Unavailable/ineligible:** Harry Super is blocked for the known resource/visibility issue; Kevin's dead model has no skin rig; Snow Bowler is awaiting a PC model import; Nicole Stage 4 is absent from the PC archive.

The exact resource, model, and rig-entry mappings are maintained in `src/Gizmo86.Desktop/PcLaunchCheatService.cs` (`CharacterResourceNames`, `ManagedNativeRenderRigModelEntries`, and `ManagedNativeRigEntryNames`). The user-facing `(retarget test)` names are still accurate: these choices are implemented experimentally, not all accepted as playable.

## Runtime-only behavior and archive safety

The selected model and rig archive files are opened with `FileAccess.Read` and shared read access. Gizmo verifies the original model payload hash and reads rig/model data to construct the profile. It then writes a short-lived `.profile` and `.request` sidecar beside the selected game's executable; the native helper consumes the profile and Gizmo removes these files in a `finally` block. This path does not write `models.arc`, `characte.arc`, or a model entry.

The Files model preview also reads ARC entries without writing. `AssetsWorkspace` passes model bytes through `RetargetedSkinRigResolver`, which only reads and verifies the optional `_Gizmo86-Humanoid-Retargeting/manifest.json` and `originals/` payload. If it recognizes an earlier offline-reindexed payload, it previews the verified original model. If no valid backup is found, it previews the bytes from the selected archive unchanged.

`ModelRigRetargeter.Retarget` is not called by launch or the Files viewer. The only production call is the explicit CLI `model retarget ... <out-model>` command. The CLI writes the requested output file; `--bind-pose` is opt-in. No app action found in the reviewed path bakes or overwrites archived models.

## Bind pose, proportions, and safe limits

The live v6 route keeps each selected model's native mesh, skin indices, and native render rig. It transfers the live 76-channel source pose through the target hierarchy and uses target-rest joint positions as pivots. Per-bone animated translations use a mapped segment-length ratio; root placement is kept external to the character rig. The source has no verified general bind-pose conversion for every roster member, and the opt-in CLI bind-pose bake is a separate geometry operation that must not be silently applied to game assets.

2026-11-28 adjustment from the user's roster run: the managed retargets apply a clockwise 90-degree render-facing correction after rig-derived lateral alignment. Ground placement remains character-specific: Gizmo measures each target model's weighted foot/toe sole against the source model and sends that offset in its profile. A later blanket half-rig-height lift was removed after the user reported that all non-Nicole characters floated. The game actor position and collision remain untouched. StClair's separate facing/contact route is unchanged.

2026-11-28 follow-up for two live reports: a character could disappear during vine traversal when its render piece was submitted before a palette for that frame existed; the draw path now attempts one lazy player-palette build for that actor/frame, using the most recent EIDY build argument. Character swaps could briefly draw a target-rig mesh with Harry's old palette while the profile/table handoff caught up; the tracker now falls through to reinstall as soon as the player model key matches, including a newly allocated actor, and the player draw path suppresses that mismatched palette instead of applying it. These source changes are not gameplay-verified and no release candidate was built.

## Current roster status

| Scope | Source status | Remaining evidence |
|---|---|---|
| Runtime routing | Implemented for 24 experimental models with a native target rig and original-payload fingerprint | Confirm each option sends and applies its intended profile in the current game build |
| Gameplay model and rig | Player-only native-rig palette path; preserves the game archive | Idle, run, jump, crouch/roll, ledge actions, item poses, and area changes for each character |
| Face masks/accessories | Native rig and source mesh hierarchy are preserved; known mask-joint names and rigid weights are catalogued in `PLAYABLE-CHARACTER-RETARGETING.md` | In-game head follow and cutscene attachment per mask model |
| Bind pose/proportions | Opt-in offline bake exists; not part of live switching | Inspect each problematic character in disposable gameplay before proposing a transform change |
| Realtime cutscenes | Player-scoped route only; bounded read-only actor/model trace is available | One scene log to identify whether the draw belongs to the player or a separate cinematic actor |

The earlier report that only Nicole-as-Harry and StClair could be selected is not explained by the current source list: `SelectableCharacterNames` includes every non-blocked entry, including the 24 experimental retarget options. Runtime acceptance has not been demonstrated by this static review. If the UI still hides them, inspect the current character-picker population/validation result in the tested build rather than weakening model hash checks.

## Cutscene boundary

Keep the separate realtime-cutscene change gated on `gizmo86-d3d9.log` from a reproducible scene with a non-default character selected. The RC94 trace correlates EIDY component palette candidates with model-draw matrices. Do not route all draws by resource key: that key identifies a shared model resource, not a unique actor. See [G86-36-CUTSCENE-ACTOR-TRACE-STATUS.md](G86-36-CUTSCENE-ACTOR-TRACE-STATUS.md) for the capture requirements.
