# PC projectile profiles and AI projectile selection — 2026-11-30

## Short answer

Pitfall appears to load projectile *profiles* from the PC `projectiles` QuickData resource and resolve them by a 32-bit type ID when `InstantiateProjectile(typeID)` is called. A profile can refer to models, particle types, sounds, and shaders. AI actors also carry projectile type IDs, so the same factory/profile system is used by player and AI projectile launches.

This makes data-driven projectile variants plausible. It does **not** yet prove that adding a new QuickData row alone is sufficient: the profile schema is not fully decoded, the native projectile class must be one the engine accepts, all referenced assets must resolve, and no custom record has been loaded in a live game. Behavior that does not already exist in a supported native projectile class—such as teleporting on impact—still needs a runtime code hook.

## Evidence from the PC runtime image

Read-only Capstone disassembly was performed against the existing expanded PC runtime image at `<local-path>`. This is a captured runtime image, not the packed on-disk executable; its addresses must be checked against the exact game build before implementation.

- `InstantiateProjectile` at `0x00557840` triggers projectile-table initialization, looks up the supplied type ID in a global registry, and returns the created projectile or null.
- The initializer at `0x00557180` requests QuickData resource CRC `0xA532BB44` (the installed archive names this resource `projectiles`), finds the `ProjectileData` chunk, walks its entries, and inserts their IDs into the registry. The lookup implementation at `0x006F3A50` is a key-based tree lookup; the registration call is at `0x006F3C00`.
- The profile-loading path at `0x005572D0` searches `ProjectileData` by the requested type. Its diagnostic strings explicitly report a missing row and an invalid model ID. Other loader diagnostics say it checks referenced `ParticleTypes`, `Models`, `Sounds`, and `Shaders` against loaded datasets.
- Runtime diagnostics list accepted projectile classes as `EIProjectile`, `EAnimatedProjectile`, `EIShot`, and `EIHeatSeekProjectile`. That is evidence that profiles select/configure supported native projectile behavior; it is not evidence that QuickData can define a new C++ behavior class.

The source project documents the same factory entry point: [`GizmodWorld.cpp`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/world/GizmodWorld.cpp) calls `InstantiateProjectile(type)` and then `EIProjectile_Throw(projectile, position, direction, source, accuracy)`. So launch position, direction, owner, and accuracy are inputs to the throw routine, while the type ID selects the projectile profile/class.

## What the headers say about type info

DaveUltra's [`EIProjectile.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EIProjectile.h) declares one `EIProjectile` class and a separate `ProjectileTypeInfo` record. The visible definition only names `m_typeID` as the first field and leaves the rest unspecified. It does **not** give us the complete profile schema. The existing Gizmo observation of `EIProjectile +0x1F8` as a `ProjectileTypeInfo*` remains layout-derived, and the pointed-to value has not been verified in a live throw.

[`Projectile.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/types/Projectile.h) lists known IDs:

| Type label in source | ID |
| --- | ---: |
| Coconut regular | `0x1B6BFEE7` |
| Coconut poisonous | `0xF34A5DB2` |
| Coconut no-bounce / Pusca coconut | `0x984B0C66` |
| Sling rock | `0x90D2CD5D` |
| Super sling rock | `0x3255C06F` |
| Harry TNT | `0xBBCAC492` |
| Henchman TNT | `0x7DEE9568` |
| St. Claire TNT | `0x2304CA96` |
| Porcupine spikes | `0x636F550B` |
| Howler mango | `0x62CF53CC` |
| Pusca minion shot | `0x3496F0BE` |
| Pusca heat seeker | `0x43172012` |
| Pusca explosive | `0x53E3A6F3` |

The enum labels are useful but should not be treated as a full map from every ID to a QuickData key. The archive contains readable profile names such as `playertntbombdata`, `puscacoconutbombdata`, `puscafireballbomb`, `howlermonkeymelondata`, `nativestinkbombdata`, and `stclairtntdata`, alongside `CommonProjectileData` and `ProjectileParticleEffectData`. There is no readable Magic Crystal projectile profile name in the scanned PC record.

Several enum IDs independently match CRC32 of the uppercase QuickData-style key: `coconut` → `0x1B6BFEE7`, `puscacoconut` → `0x984B0C66`, `fallingstar` → `0xB28E9E3C`, `playertnt` → `0xBBCAC492`, `playershot` → `0x90D2CD5D`, and `supershot` → `0x3255C06F`. This is strong evidence for the ID convention, but not proof that every profile ID is generated this way. A custom key should be collision-checked and its expected ID confirmed against the runtime registry before it is used.

## AI projectile owners found in the headers

These are fields on existing actor classes, not proof of every actor's live value or attack timing:

- [`EIPusca.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EIPusca.h) has separate fields for fireball, a second projectile type, and heat-seeker type, plus a projectile pointer and generator pointer. This is the clearest lead for investigating multiple AI projectile attacks.
- [`EIMole.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EIMole.h) has a projectile QuickData path string, a projectile type ID, the active projectile pointer, and a `threwTNT` state flag.
- [`EINative.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EINative.h) has a projectile type ID and active projectile pointer.
- [`EIStClair.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EIStClair.h) carries the QuickData path/name and type ID, plus separate left/right projectile instances and hand models.

This suggests a useful AI experiment: observe an actor's configured type ID and the ID passed to the factory at the exact launch, then correlate the spawned instance to its owner. We should not blindly overwrite an actor's type field: its attack state may depend on the expected projectile class, hand attachment, or other profile fields.

## Pusca attack candidates as player unlockables — 2026-11-30 follow-up

DaveUltra's [`Projectile.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/types/Projectile.h) provides three especially relevant existing IDs. The Pusca actor header has three matching *slots* for fireball, a second projectile type, and a heat-seeker. The names are compelling leads, but only the heat-seeker class has an independent class-level association in the source notes; the exact live values stored in a Pusca instance still need a trace.

| Candidate attack | Existing ID | Evidence and confidence |
| --- | ---: | --- |
| Pusca explosive / fireball | `0x53E3A6F3` (`PUSCA_EXPLOSIVE`) | The `puscafireballbomb` key hashes to this ID under the observed uppercase CRC convention, and `EIPusca` has `m_projectileTypeFireball`. Strong candidate mapping, not yet confirmed from a live Pusca launch. |
| Pusca heat-seeker | `0x43172012` (`PUSCA_HEAT_SEEK`) | `EIPusca` has `m_projectileHeatSeeker`; the PC virtual-table notes identify `0x00880C28` as Pusca phase-two projectiles with class `EIHeatSeekProjectile`. Strongest candidate. The factory/profile association and player-launch behavior remain untested. |
| Pusca minion shot | `0x3496F0BE` (`PUSCA_MINION_SHOT`) | The enum confirms an existing ID and `EIPusca` has a second projectile-type field. The mapping of that field to this ID and whether it is a direct Pusca attack or minion-only attack are unresolved. Treat as a trace candidate, not a player item yet. |

The same enum gives us a broader first-pass attack pool: poisonous Coconut (`0xF34A5DB2`), Eye of Doom shot (`0xDB9AE30C`), Porcupine spikes (`0x636F550B`), Howler mango (`0x62CF53CC`), and Henchman/St. Claire TNT (`0x7DEE9568` / `0x2304CA96`). These are pre-existing type IDs, not confirmed player-compatible unlocks. Given the PC script evidence below, the safest prototype order is poisonous Coconut and Pusca rapid shot first, then generator-driven fireball, then class-specific Heat Seeker; Howler/Porcupine and Eye of Doom can follow after checking targeting and impact classes.

The extracted PC `BPusca` QuickData names the authored Pusca states `shoot bullets`, `shoot fireball`, `shoot heat seekers`, `spew mounds of gas`, `summon minions`, and `machine gun intro/outro`. The extracted `projectiles` QuickData contains matching profile-name strings including `puscafireballbomb`, `puscarapidshot`, `puscafireball`, and `heatseek`. These confirm the attack/profile families exist in this PC data set, but the strings alone do not decode the profile inheritance or exact field-to-ID mapping.

The archived script index adds a useful behavioral distinction. `sc_75-5_pusca_shoots_fireball_on` calls `ProjGenSetActive`, indicating the boss fireball attack is driven through a projectile generator. `pl_pusca_shoot_heat_seeker` calls `SpawnLimpetEmitterAnim` and references Pusca charge-up/arm particle effects; it is an authored boss attack sequence, not merely a selectable projectile type. `pf_pusca_rapid_shot_explode` is an impact script that spawns the rapid-shot explosion, chunks, flash, and generic sparks. This makes the rapid shot the most promising direct player-projectile experiment; the heat seeker and generator-controlled fireball may need more of their boss launch setup reproduced to behave correctly as player attacks. “Spew gas” and “summon minions” are separate ability/entity behaviors, not additional projectile types, and would need their own activation path.

The public [`PC virtual-table notes`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Memory%20Research/PC/Virtual%20tables.txt) distinguish the Pusca phase-two `EIHeatSeekProjectile` class from the regular `EIProjectile` class used by TNT and coconuts. That matters: Gizmo's Crystal aimed-throw observer currently accepts its one verified regular projectile vtable, and explicitly rejects unsupported projectile classes. We cannot assume its model replacement, impact tracking, or teleport hooks safely handle a heat-seeking subclass.

### What is already feasible

**A developer spawn probe is the low-risk first step.** The community [`GizmodWorld::spawnProjectile`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/world/GizmodWorld.cpp) calls the native factory with a requested type ID and then calls the shared throw routine with position, direction, owner, and accuracy. This supports a test tool for existing registered projectiles without editing the ARC or inventing a new projectile class. It proves that a spawn route exists in the reference code; it does not prove every AI projectile is safe or behaves sensibly when Harry owns it.

**A true chooser unlockable is also plausible, but needs the Crystal/Pogo extension generalized.** In Gizmo's current native bridge, `BridgeExtraInventoryOwnedCount` adds exactly the Pogo and Crystal; `BridgeSelectorItemAt` returns those two explicit rows; and the Crystal item type getter, ownership, descriptor, pending throw state, rendering, and impact tracking are singleton/special-case paths. The item vtable starts from a verified generic native item table and overrides the throw-state and projectile-type callbacks. This gives a proven architecture to generalize, not an already-supported arbitrary-item API.

## Source implementation started — 2026-11-30

The native bridge now adds three opt-in, process-local chooser items using the existing session-owned inventory mechanism:

| Gizmo item | Session item key | Native projectile profile requested |
| --- | ---: | ---: |
| Pusca Rapid Shot | `0x2C8969EB` (`GIZMO86_PUSCA_RAPID_SHOT_ITEM`) | `0x3496F0BE` (`PUSCARAPIDSHOT`; community enum also labels this value `PUSCA_MINION_SHOT`) |
| Pusca Fireball | `0xB124AAE8` (`GIZMO86_PUSCA_FIREBALL_ITEM`) | `0x53E3A6F3` (`PUSCAFIREBALLBOMB`) |
| Pusca Heat Seeker | `0xB01973EA` (`GIZMO86_PUSCA_HEAT_SEEKER_ITEM`) | `0x43172012` (`HEATSEEK`) |

The item keys are separate from projectile profile IDs; a fingerprinted runtime guard refuses installation if a session key collides with a stock inventory item. The native item vtables preserve Pitfall's own aim/release state and return the selected profile ID. Ownership lives in a PID-scoped memory mapping, custom rows are appended only to the in-game chooser, and the session never writes those rows into saved inventory data. The chooser and wheel have separate artwork so they do not borrow TNT's or the Crystal's icon. The Gizmo Cheats page has one ownership toggle per attack.

### Integration follow-up — 2026-11-30

- Fireball now assigns the indexed `Harry_Fireball` model through the same native held-model setter used by the working Crystal item. This is the only attack model currently backed by a direct name/asset match.
- Rapid Shot and Heat Seeker suppress the generic constructor's TNT held mesh rather than mislabeling TNT as those attacks. Their correct hand models remain unresolved.
- The chooser's opaque page-two mask now extends farther beyond the captured icon quads to cover the edges of the retail icons the user saw bleeding through. The next in-game view is still required to confirm that the mask is large enough and centered.
- Enemy-hit diagnostics now read the launched projectile's configured damage, hit flags, and type-info ID at impact, but only when the source address is present in the guarded recent factory records. The read is diagnostic only; it does not alter projectile behavior.

Candidate RC146 includes these changes. The package compiled and the 32-bit helper's Direct3D exports were verified, but no game session has exercised it yet. The diagnostics are intended to distinguish a projectile that never reaches an enemy from one whose native profile reaches `OnHit` with zero/invalid damage or flags. If a valid profile arrives and health still does not change, the next implementation should compare its native damage path against an ordinary Harry projectile and reproduce the needed initialization, rather than forcing damage values without evidence.

This is a source implementation. Fireball now uses the indexed `Harry_Fireball` model for its held visual; Rapid Shot and Heat Seeker still lack a verified matching held model and suppress the generic TNT mesh. The Pusca profiles, item animation, Rapid Shot behavior, Fireball launch behavior, and Heat Seeker target acquisition still need a live-game pass before they can be described as working. In particular, the heat-seeker's Pusca-specific target/generator setup may be needed for player use; read-only damage and hit-flag fields are now logged when a tracked projectile reaches an observed enemy `OnHit` handler.

The right shape is a descriptor list where every added attack defines a stable row/key, process-session ownership, icon, held model, native projectile type, and any class-specific launch/render/impact behavior. The generic item callback would return the descriptor's projectile ID; the normal Pitfall hold-to-aim and release-to-throw state machine can remain shared. Throw tracking must bind the launched projectile to the exact owning item and Harry instance, instead of relying on Crystal's one global pending throw. Page enumeration and visibility must consume that same descriptor list so items stay selectable as the list grows.

### Important limits before calling these “unlockables”

- An existing projectile ID only proves an existing projectile profile can be requested. It does not provide a chooser row, a held item mesh, an icon, ownership semantics, or player-compatible targeting.
- Rapid-shot and minion-shot IDs need a disposable runtime probe for their returned projectile class, model/effect IDs, collision response, and damage behavior when launched with Harry as source. Fireball also needs its boss projectile-generator activation path traced.
- Heat-seeker likely needs a target/owner initialization path. If its AI behavior expects a Pusca target or generator context, it may spawn from Harry but fail to home, acquire the wrong target, or hit Harry. The source prototype exposes it only as an explicitly labeled experimental session toggle; do not treat it as a release-ready unlockable until target acquisition and self-hit behavior are known.
- Use native attack/projectile assets for the first version. Replacing projectile meshes or particles is a separate resource-binding job; the full `ProjectileData` schema is still undecoded.
- Start with session-owned Gizmo unlocks, matching the current Pogo/Crystal extension. Persistent save-file unlocks should wait until save-profile mapping is proven.

### Recommended implementation order

1. Add a read-only runtime trace that records each Pusca projectile-type field and the factory type ID, returned object vtable, owner, model, and emitted particle IDs at launch. Use the Pusca encounter on a disposable save.
2. Exercise the rapid-shot ID through a safe one-shot spawn probe with Harry as source. Trace fireball generation separately, then test the heat-seeker separately because its authored launch sequence and class are distinct. Probe the minion-shot ID only after identifying its Pusca field and intended owner.
3. Generalize the Crystal/Pogo session-item catalog to N descriptors and per-item throw context. Keep native inventory pages, ownership and UI rows driven from one list.
4. Add only confirmed, player-safe Pusca attacks as chooser unlocks. Give each one a truthful icon/name and native appearance first; investigate custom held/projectile models and effects afterward.
5. Verify aim/release, target acquisition, friendly fire/self damage, collision, reload/respawn behavior, page navigation, and removal/re-grant in a disposable gameplay session.

**Conclusion:** Pusca's rapid shot is the best first candidate for a player unlock; the fireball and heat-seeker are viable follow-up investigations, but their boss-specific generator/sequence and class behavior need to be reproduced or deliberately adapted. A session-only unlockable implementation is technically plausible without inventing new game projectile classes, but it requires a generic inventory extension and class-aware projectile support. The minion shot should remain research-only until its field and intended owner are traced. No custom profile was authored, no live game was modified, and no gameplay claim was made in this follow-up.

## What this means for custom projectiles

### Likely possible through profile data

Once the record layout is decoded, a custom *variant* should be achievable by cloning a known `ProjectileData` entry, assigning a new unique type ID, retaining a supported native projectile class, and replacing only understood resource references such as model and particle effects. Existing audio/shader references can also be changed if the field bindings are confirmed. A runtime factory call with that ID would then create the profile-selected projectile.

### Requires code or an existing native behavior

QuickData can describe a projectile, but it cannot add a new engine class by itself. New logic such as Crystal impact teleport, novel homing, or custom collision rules needs either an already-supported class with that behavior or a guarded hook on the native launch/update/impact path. A custom model alone is only visual substitution and does not replace flight, collision, hit effects, or particles.

### Current Magic Crystal status

Gizmo currently uses type `0x984B0C66`, the Coconut-backed native class, and attaches the Crystal model to that instance. The Crystal's native Coconut behavior and profile-selected particles remain. The installed PC `projectiles` QuickData has no readable Crystal profile name, and the profile-to-model/effect bindings are still unknown. This explains why the current adapter cannot yet guarantee a Crystal-specific projectile effect; it does not by itself identify the exact source of the TNT-like particles reported in game.

## Recommended next steps

1. **Decode the record schema from paired examples.** Compare the raw PC `ProjectileData` rows for Harry TNT, regular Coconut, Pusca coconut, and one AI-specific profile. Identify field boundaries and parent/common-data links before writing anything.
2. **Capture one live factory trace per profile.** Record factory ID, returned projectile address/class vtable, `ProjectileTypeInfo` pointer and ID, owner, resolved model ID, and particle spawn IDs for Harry TNT, Sling, Coconut, and one AI launch. This verifies the source headers against the current executable and links the QuickData keys to live behavior.
3. **Prove data registration before adding a feature.** In a disposable copy or in-memory test, clone one known profile with a new ID, keep its native class and all dependencies, and confirm the factory creates it without a missing-row or missing-dataset warning. Then change one confirmed field at a time.
4. **Build Crystal as a separate profile.** Use a supported projectile class, the Crystal mesh, and a distinct confirmed particle profile. Add the impact-teleport hook only after impact and cleanup behavior are known. Keep ordinary TNT untouched.
5. **Investigate AI overrides separately.** Start with one ordinary actor and one Pusca projectile. Confirm whether changing the actor's type ID changes the factory request while preserving attack behavior; restore the original immediately after the trace.

## Scope and confidence

The factory/registry and referenced asset families are supported by the existing runtime image and public community source. The AI owner fields are supported by public headers. The full `ProjectileData` field schema, parent inheritance semantics, universal ID-generation rule for new profiles, exact actor attack values, runtime mapping of each readable QuickData name, and the ability to register a newly authored row without rebuilding the archive remain unresolved. This pass was read-only: no Ghidra was used, no game/archive was modified, and no build or gameplay test was run.

## 2026-11-30 impact-correlation follow-up

The supplied session event log recorded Rapid Shot (`0x3496F0BE`) and Fireball (`0x53E3A6F3`) using the same generic projectile vtable (`0x00493210`); Heat Seeker (`0x43172012`) used the distinct `EIHeatSeekProjectile` vtable (`0x00480C28`). Pitfall exited roughly 38 seconds after the Heat Seeker launch, but the log contains no exception or fault data, so that timing does not establish causation. No enemy-hit trace for those Pusca launches was present in the supplied event log.

The native projectile launch channel records the guarded launch damage/hit-flags snapshot, owner/source, and the first correlated enemy `OnHit` target, tick, flags, return value, and health before/after. Impact correlation now falls back to the recent player-owned launch ring when the shorter-lived factory observation is unavailable, while still requiring an exact projectile-address match. It also writes bounded launch baselines for ordinary Harry TNT, Sling, Super Sling, and Coconut so their profile damage/flags can be compared directly with the three Pusca profiles. Gizmo reports the Pusca launch snapshot and first-hit correlation in the timestamped Pitfall event log. The channel remains versioned as v5 because its shared-record layout is unchanged. The desktop app and i386 native helper compile successfully. These changes remain read-only instrumentation: they do not change projectile damage, class, targeting, or flight. In-game behavior remains unresolved until a run produces a matched Pusca impact trace.

## Heat Seeker motion capture boundary — 2026-11-30

The existing native per-entity tick hook wraps `EIBeast_Tick` at `0x00414F80` for Kill All processing; it is not a general entity or projectile tick. Do not use it to sample Pusca projectiles. The Crystal model render hook at `0x0055ADB0` currently accepts the regular `EIProjectile` vtable `0x00893210` and uses its verified render-transform offset only for that class. PC virtual-table notes identify Heat Seeker as the separate `EIHeatSeekProjectile` vtable `0x00880C28`, but the available public header set has no `EIHeatSeekProjectile` layout. Therefore, do not reuse the regular projectile transform offset for Heat Seeker without build-specific confirmation.

The shared throw hook receives the launch position and direction, but the current launch record reports owner, profile/type, configured damage, and hit flags; it does not record a frame-by-frame path. RC150's controlled run can determine whether Heat Seeker produces a matched hit and whether the render entry sees its class. A trajectory sampler needs either an exact-version projectile update hook or a verified transform layout; neither is established by the existing sources. This is a diagnostics boundary, not evidence that Heat Seeker itself is impossible to support.
