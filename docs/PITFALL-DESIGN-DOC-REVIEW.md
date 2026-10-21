# Creator design document review

Reviewed 2026-10-21. Source: `C:\Users\Nick\Downloads\Sort\PITFALL\08-documentation\design-docs\pitfall.doc` (741 KB legacy OLE `.doc`), titled **PITFALL: Return to the Jungle**. The file describes planned development features (its introduction says so); treat it as design intent, not proof of behavior in the shipped PC build. Page references below are the printed page numbers from the document.

## Findings for current Gizmo work

- **Animation and ledge behavior (pp. 14, 63):** the planned action set includes ledge grabs and pull-ups, swimming, vines, combat movement, and contextual head/upper-torso turns. The technical summary warns that code-controlled head and upper-torso motion can conflict with default animations. For retarget diagnosis, capture both animation channels and any procedural motion applied by the active state.
- **Carrying versus equipping items (pp. 17–23, 55):** the design treats gear as inventory, while the held quick-inventory UI lists carried items and performs put-away/draw-out behavior. This supports separate ownership, selected/equipped, and active-use states. An ownership flag alone should not be considered proof that a usable slot was granted.
- **Stink Bombs (p. 19):** the planned behavior is a right-hand throw that creates a gas cloud, affects monsters, and interacts with the Gas Mask. This is useful context for testing the item grant, quick-slot selection, and throw action as separate stages.
- **Hints and controller prompts (pp. 8, 55):** the document proposes contextual button icons and a voice-over hint during the sample route. This is a design precedent for Gizmo's prompt feature, not evidence of the shipped text keys or `QueueDialogHint` behavior.
- **Player head/face (p. 61):** Harry is planned to have multiple facial states, eye-look control, and lip sync. That makes a separate facial animation/control route plausible; it does not establish StClair's runtime face rig or channels.
- **Idols (p. 23):** this early design document calls idols checkpoints. Current PC observations and Shaman purchases treat idols as currency, so the checkpoint description is superseded for shipped-game work.
- **Shadows (p. 63):** the design proposes real-time shadows under multiple lights. It does not describe the flattened secondary-model replacement route; continue tracing the PC assets/scripts for that.

## Useful search terms

`Directcontrol`, `Code controlled motion`, `Head/upper torso`, `Face anims`, `Auto-lock`, `Stink bombs`, `Gas mask`, `Item manipulation`, and `checkpoint data tracking`.

## Next evidence to seek

Correlate the design notes with decoded PC scripts and safe live observations: identify whether item collection sets ownership, quick-slot selection, and notification separately; locate procedural head/torso motion in ledge and transition states; and trace facial tracks before extending StClair's face mapping. Do not infer shipped functionality from this document alone.