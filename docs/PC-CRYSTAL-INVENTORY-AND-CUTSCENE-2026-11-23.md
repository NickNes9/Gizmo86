# Magic Crystal inventory and cutscene actor notes

## Magic Crystal

The extracted retail PC models contain an entry named exactly `magic crystal`. The textures contain `icon_inv_pogostilt`, which is a useful example of real inventory icon artwork. The Pogo research notes distinguish HUD registration and a script item key from the nine descriptors the retail executable actually searches. Treat these as separate integration points for the Crystal.

Use a dedicated inventory identity, icon, equip/use dispatch, and projectile ownership tag. Preserve stock TNT ownership, throw, impact, and consumption. Reuse the existing guarded teleport-to-impact behavior only after the Crystal projectile is identified. An asset name or icon by itself does not establish an available slot in the retail inventory or save data. The next implementation dependency is the descriptor lifetime and serialization path, including all loops limited to the retail item count.

## Real-time cutscenes

RC72 gameplay showed the selected St. Clair model and the real-time scene rendered Harry. The current model substitution requires the active player component and its matrix palette. A separate cinematic component can bypass that gate. The existing shadow model trace and scene component trace can be packaged together by passing `-CutsceneTrace` to `scripts/publish-v1.ps1` for a new candidate. Compare the player component and model with the draw records at the start and end of the failing scene before changing the actor routing. A global Harry resource swap would also affect unrelated actors that share the resource.

References: PC-POGOSTILT-RESEARCH.md, RUNTIME-U18-STCLAIR-CUTSCENE-VISIBILITY.md, native/d3d9proxy/animation_retarget.h, native/d3d9proxy/live_ender_pearl.h.