# Magic Crystal inventory progress

## Native aim and wheel artwork

The current source uses the stock throwable item's aim and release states on a separate Crystal inventory object. The release scopes projectile substitution to that object and passes the game's aim position and direction to the existing impact teleport. Normal TNT uses the original factory and throw calls. Equip the Crystal with the item controls, then hold the usual TNT aim input and press the usual throw input.

The HUD draws the Crystal artwork at its assigned quick slot when Pitfall renders the item wheel. The overlay follows the configured HUD aspect adjustment and uses measured wheel spacing. Confirm all four slot positions in gameplay, together with aiming, impact, and ordinary TNT. The F8 shortcut was removed.

## RC79 report

The RC79 session log confirms that Gizmo created an item object and the game assigned it to a quick slot. It does not confirm that the stock selector population callback ran. RC79 also displayed Gizmo's custom corner icon, which was separate from the game inventory wheel. The accompanying Windows Error Reporting record shows an access violation in Pitfall (0xC0000005, exception offset 0x001073BA) immediately after the reported Equip attempt.

## Root cause found and fix

The PC item base layout in DaveUltra's EItemBase.h places the Harry owner pointer at offset 0x20. Gizmo's custom constructor zero-initialized the object and set its model, but left that owner pointer null. The equip path then read through that missing owner and crashed.

The updated constructor binds the live Harry pointer at item + 0x20. The ensure/equip path refreshes and validates that pointer before calling the native item switch. The custom corner icon is no longer drawn; the stock selector callback now logs when it actually appends the Crystal row.

## Evidence and remaining verification

- Local RC79 log: <local-path> - TLE\Game\gizmo86-d3d9.log, lines around Magic Crystal Add.
- Local Windows Error Reporting: C:\ProgramData\Microsoft\Windows\WER\ReportArchive\AppCrash_PITFALL The Lost_d437950705c69b16b3e4aaed4389aa1dc26c3a4_883e468d_a37a6474-17f8-409b-9137-c957e4336eac\Report.wer.
- Item owner layout reference: https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EItemBase.h
- The new build still needs gameplay confirmation that the Crystal appears in the native wheel, can be equipped without a crash, and throws the teleporting projectile.

## 2026-11-27 current source state

- The Inventory page now exposes Magic Crystal as one ownership checkbox. It does not offer separate Gizmo Equip or Throw actions; Pitfall's normal item selector, aim, and release controls are used.
- The custom item keeps the stock throwable item's aim/release state machine. During an armed Crystal throw, the native projectile factory requests the supported first-impact Coconut class, and a guarded render-entry hook substitutes the Crystal asset only for the tracked instance. At first impact, the helper skips the Coconut target-hit/effect handler, then asks the native player teleport routine to move Harry there. Ordinary TNT requests and their impact effects are unchanged outside that Crystal sequence.
- Held and thrown rendering now share `BRIDGE_CRYSTAL_RENDER_SCALE` (`0.01`) and the same `BRIDGE_CRYSTAL_INVENTORY_ASSET` model resource. The scale applies only to render matrices; Coconut collision/physics dimensions remain unchanged. This removes the known 10x scale mismatch, but gameplay size still needs visual acceptance because the source has no measured in-game target dimensions.
- The user reports conflict across runs: one RC85 report said impact teleport worked while the thrown object looked like Coconut and the wheel showed an extra Hand icon; a later test said the Crystal still threw the stock-looking object and did not teleport. The icon also flashed in an earlier report. Keep the whole feature unaccepted until a single current run confirms the intended model, one wheel icon, throw, and impact destination together. Existing tracing has owner, six-slot ownership, factory candidate, release observer, impact identity, and failed post-collision teleport logs, but the 2026-11-28 log contains no throw event to identify which guard failed.
- Source boundary review on 2026-11-29: the custom item's type getter returns `BRIDGE_CRYSTAL_PROJECTILE_TYPE` (`0x984B0C66`, the native Coconut projectile class). `live_crystal_model.h` swaps the render model only for the exact tracked instance. `live_crystal_projectile.h` suppresses the Coconut target-hit callback at first impact. There is no Crystal-specific launch-particle replacement in these paths, so native launch particles may still be emitted before impact. The actual source of the reported TNT-like particles is not yet identified; a code change to mute or recolor particles without tracing their emitter would risk altering ordinary Coconut/TNT effects.
- Read-only review of `<local-path> - TLE\Game\gizmo86-d3d9.log` (last write 2026-11-28) confirms that the model hook, projectile hook, factory hook, item control, and registry all report ready at startup, and the initial state is `not owned`. The file contains no Crystal aim, factory-substitution, render-binding, or impact event, so it does not establish whether a throw worked or which runtime guard failed.
- The feature remains a known partial implementation, not a source-complete Crystal projectile: the type getter still requests native Coconut class `0x984B0C66`. The exact launch particle emitter and the native API for a true standalone projectile class are not decoded. Swapping an asset during draw is only a visual substitution and does not change the item's native projectile type or launch effects.
- Source clarity follow-up (2026-11-29): corrected the renderer comment and impact log wording so they identify the current object as a tracked Coconut-backed Crystal throw, not an independent native projectile. The impact-hook comment now leaves post-callback projectile cleanup/lifetime explicitly unresolved; suppressing Coconut's hit handler does not establish who destroys the projectile. No gameplay behavior changed; no build or runtime check was run.
- Shared render-size fix (2026-11-30): the held and thrown Crystal now use the same `0.01` render-only scale constant and the same loaded `magic crystal` model asset. The thrown body's Coconut collision dimensions are unchanged. Impact validation now logs the specific player/world/transform gate that rejected teleport, and logs the immediate player position after the native teleport call instead of implying that invoking the routine alone proves the destination was reached. This is source-only; no build or gameplay verification was performed.
- Deferred impact binding (2026-11-30): when the shared throw observer sees the exact Crystal factory candidate before its owner/world fields are ready, it now keeps that candidate pending instead of discarding the throw. The first-impact callback retries the identity bind only for that exact pending object and the still-current Harry, then uses the existing validated native teleport call. If the identity still fails validation, the normal Coconut callback remains the fallback. This closes the source-level timing gap; it does not prove a successful in-game teleport.
- No build or gameplay run was performed for this follow-up.

## Installed helper provenance check — 2026-11-29

The current installed helper is **RC125**, not RC126: its SHA-256
(`0deeb5bd3bfad47f6c6dc8a59acf1df25d7b6938fc88c35bf5b6f43afb9b0057`)
matches the `gizmo86-d3d9-shim.dll` hash recorded in the RC125 manifest. RC126's
packaged helper has a different hash (`973b26b51abe7dfd05a0480ff38e8376c85c2e9dc772291b689efa59a55c16bd`).
The installed session log therefore belongs to the RC125 helper and says at
startup that an "independent native no-bounce projectile" is ready. It records
no Crystal aim, throw, render, or impact event, so that readiness line is not
evidence that the Crystal model or teleport worked in gameplay.

The checked-in source now differs from that packaged claim: `live_crystal_projectile.h`
explicitly requests the Coconut class and logs a Coconut-backed adapter. This
is an intentional conservative source state after conflicting gameplay reports,
not proof that RC125's independent path worked. Keep the package claim and the
source implementation distinct; do not port behavior from the old binary by
guessing. A future implementation needs its matching source or a fresh trace of
the active source path before it can be considered complete. No game file was
changed, and no candidate was built for this check.

## Read-only projectile and effect asset census — 2026-11-29

The installed PC archive name tables were searched for `crystal` and
`projectile`:

- `models.arc` contains `magic crystal` (the asset currently used by the Gizmo
  held-item model path) and `magic_of_jujucrystal`. These names establish
  available model resources, not that either is registered as a thrown native
  projectile.
- `textures.arc` and `shaders.arc` contain `projectile_lod_coconut`, sling
  projectile assets, and level/scenery crystal assets such as `s_aj_ice crystal`
  and `a_ls_saphire_crystal`. No plainly named Magic-Crystal projectile LOD or
  throw trail appears in this name census.
- `particle.arc` contains `tnttrail`, several `pusca_teleport_*` effects, and
  Micay magic-trail effects. The names do not establish which emitter the
  Coconut-backed factory selects, so none is substituted for the Crystal.
- `quickdat.arc` has one `projectiles` record (7,532 bytes). The current bounded
  structure report identifies only candidate internal addresses; its record
  semantics and mapping from projectile type IDs to models/effects remain
  unknown.

### Literal strings in the PC projectile QuickData record

A read-only scan of the installed `quickdat.arc` `projectiles` payload found
readable names including `playertntbombdata`, `coconutdata`,
`puscacoconutbombdata`, `playerstinkbombdata`, `stclairtntdata`, and the type
labels `ProjectileData`, `CommonProjectileData`, and
`ProjectileParticleEffectData`. No readable Magic Crystal projectile name
appears in this record. This confirms that the Crystal cannot be selected by
copying an obvious authored projectile name from the table; it does not rule
out an unnamed/CRC-only entry or a runtime-created projectile type. The
QuickData field layout and the relation between these names, model IDs, and
particle effects remain undecoded, so the Coconut adapter still cannot safely
be changed to a guessed entry.

**Provenance:** read-only scan of `<local-path> - TLE\Game\data\quickdat.arc`
on 2026-11-29. The ARC index identifies `projectiles` as CRC `A532BB44`,
offset `771424`, size `7532`. No game or archive was modified, no Ghidra
project was opened, and no build or gameplay test was run.

This narrows the remaining research: the held Crystal model exists, while the
thrown object's native class and its effect binding do not follow from asset
names alone. The next decisive evidence is a live factory/instance trace for one
ordinary TNT throw and one Crystal throw, correlated with the actual draw and
particle spawn calls. No Ghidra project was opened, no game data was changed,
and no build or gameplay test was run.

## Current local trace review — 2026-11-30

The configured PC game's helper log was read without modifying it. It was last written on 2026-11-30 at 09:18. Startup identifies the current adapter as Coconut-backed and reports the model, projectile, control, and registry hooks ready. The trace records a Crystal Add with `quickSlot=-1`; it does not contain a subsequent Crystal aim, factory, render, or impact event. Thus this log confirms the Add path but does not show that the Crystal was assigned into the chooser or thrown. The visible chooser-page trace later in the file is unrelated to Crystal throw behavior.

This gives a concrete next trace target: capture the same helper log immediately after opening the item selector, assigning/equipping Crystal, aiming, and throwing once. Until that trace includes a Crystal factory/release and impact, the independent projectile and particle work remains unresolved.

## Per-projectile Crystal model ownership — 2026-11-30

The throw path now attaches the loaded `magic crystal` ERModel directly to the
exact Coconut-backed `EIProjectile` instance at the base-model fields
(`m_modelCRC` at `+0x144`, `m_modelResource` at `+0x15C`). It retains a resource
reference for the projectile and releases the replaced stock model reference
only after validating that it is an ERModel. The factory path attaches early;
the release observer and exact pending-impact path retry if the mesh was not
available at creation. The draw-time swap remains as a guarded fallback for a
failed safe attachment. This replaces the normal temporary-only model swap
with instance-owned model state.

The public PC headers describe one `EIProjectile` C++ class and a separate
`ProjectileTypeInfo` record. The type record layout, including its launch
particle bindings, remains unknown in the local QuickData reader. Therefore
this is a Crystal-model projectile instance, not yet a new native projectile
type/profile: the Coconut flight/collision profile and any particles selected
by that profile remain. No custom vtable or guessed type record is installed.
No build or gameplay test was run, so the model assignment and resource
lifetime still require in-game confirmation.
