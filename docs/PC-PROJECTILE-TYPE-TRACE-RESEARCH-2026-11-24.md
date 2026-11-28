# PC projectile type trace — 2026-11-24

## Result

The player throw observer can now capture a **candidate** projectile type-resource CRC alongside
the existing player-owned launch event. The candidate is diagnostic evidence only: it does not
classify a throw, change the Sling/TNT counters, or affect the game. A controlled gameplay trace is
still required before Gizmo can count TNT and Sling separately.

## Source evidence

The preserved DaveUltra PC headers provide a useful structural lead:

- `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/shared/ptle/EIProjectile.h`
  declares `EIProjectile : EIDynamicModel`, then three floats and a lifetime, two booleans, an
  `EResource*`, and `void* m_projectileTypeInfo`.
- `.../ptle/check.cpp` asserts `sizeof(EIDynamicModel) == 0x1E0` and
  `sizeof(EIProjectile) == 0x280`. Applying the declared x86 field order places
  `m_projectileTypeInfo` at `EIProjectile + 0x1F8`. This is layout-derived; the archived check file
  does not explicitly assert that field offset.
- The same field-order calculation places `EIProjectile::m_source` at `+0x250`, matching the
  owner/source location used by the current guarded throw observer.
- `.../ptle/EResource.h` declares `m_crc` after the polymorphic base pointer, name, and archive
  pointer, placing the CRC at `EResource + 0x0C`. `check.cpp` asserts the resource size is `0x14`,
  but does not assert the CRC offset separately.
- `.../gizmod/types/Projectile.h` and `.../Memory Research/PC/Projectile types.txt` list the
  factory type IDs. `.../gizmod/world/GizmodWorld.cpp` shows `spawnProjectile` passing the type ID
  to `InstantiateProjectile` at `0x00557840`, then calling `EIProjectile_Throw` at `0x00559640`.

Known IDs useful for the controlled trace:

| Candidate | Type ID |
| --- | ---: |
| Harry TNT | `0xBBCAC492` |
| St. Clair TNT | `0x2304CA96` |
| Sling rock | `0x90D2CD5D` |
| Super sling rock | `0x3255C06F` |

The factory IDs establish what Gizmod passes to the factory; they do **not** prove that
`m_projectileTypeInfo` points to an `EResource` carrying that same CRC. The field remains declared
as `void*`, and no preserved source reads it or maps it to a type ID.

## Diagnostic implementation

`native/d3d9proxy/enemy_death_observation.h` now reads the layout-derived pointer only after range
checks. It accepts a candidate CRC only if the pointed-to region is readable, its first word looks
like an in-image vtable, and the vtable's first virtual target is also in the PC image. It then
copies the `+0x0C` value into the process-bound launch ring. The shared channel is version 2 and the
desktop event log writes the value as `candidate type-info resource CRC`; it deliberately labels
every launch unclassified.

The probe never calls the pointed-to object's methods, writes to it, changes the projectile, or
uses the candidate to increment a named statistic. Any failed check produces an unavailable
candidate instead of dereferencing the pointer. This keeps the next trace observational.

## Next evidence needed

On a later authorized build, record a few known examples in one session: throw ordinary TNT, fire
the Sling, then repeat with the alternate playable character if its projectile differs. Compare the
logged candidate CRC with the four IDs above. Only if the relationship repeats consistently and
the field remains valid should a follow-up implement named counters; unknown IDs must remain
unclassified. No Ghidra was used for this research.

No build, gameplay test, or live memory capture was performed for this note.
