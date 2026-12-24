# PC projectile type trace — started 2026-11-24, updated 2026-11-29

## Result

The player throw observer joins each thrown projectile to the exact type ID passed through the
guarded `InstantiateProjectile` hook. DaveUltra's PC source identifies the object at
`EIProjectile +0x1F8` as `ProjectileTypeInfo*`, whose first field is `m_typeID`. Gizmo now captures
that first dword as a diagnostic cross-check instead of treating the target as a polymorphic
`EResource` and reading a guessed CRC at `+0x0C`. The exact factory argument remains authoritative:
known Harry/St. Clair TNT and Sling IDs produce separate event kinds, Crystal-substituted throws
are tagged separately, and unknown IDs remain unclassified. The pointer target has not yet been
checked in a live projectile.

## Source evidence

DaveUltra's PC source at commit
[`985732ffe7ebb14ddca76496922826e88075ed9a`](https://github.com/DaveUltra/ptle/tree/985732ffe7ebb14ddca76496922826e88075ed9a)
provides the structural evidence:

- [`EIProjectile.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/EIProjectile.h)
  declares `EIProjectile : EIDynamicModel`, then three floats and a lifetime, two booleans, an
  `EResource*`, and `ProjectileTypeInfo* m_projectileTypeInfo`.
- `ProjectileTypeInfo` is declared in that header with `uint32_t m_typeID` as its first field. This
  identifies the first dword at the target as a type-ID candidate, not an `EResource` CRC.
- [`ProjectileShootEvent.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/event/ProjectileShootEvent.h)
  directly reads `projectile->m_projectileTypeInfo->m_typeID` and casts it to `ProjectileType::Enum`.
  This independently confirms the intended runtime meaning of that field; Gizmo's own live value
  still needs a capture.
- [`check.cpp`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/ptle/check.cpp)
  asserts `sizeof(EIDynamicModel) == 0x1E0` and `sizeof(EIProjectile) == 0x280`. Applying the
  declared x86 field order places `m_projectileTypeInfo` at `EIProjectile + 0x1F8`. This is
  layout-derived; `check.cpp` does not explicitly assert that field offset.
- The same field-order calculation places `EIProjectile::m_source` at `+0x250`, matching the
  owner/source location used by the current guarded throw observer.
- [`Projectile.h`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/types/Projectile.h)
  lists the factory type IDs. [`GizmodWorld.cpp`](https://github.com/DaveUltra/ptle/blob/985732ffe7ebb14ddca76496922826e88075ed9a/Mods/PTLE_Mods/src/shared/gizmod/world/GizmodWorld.cpp)
  shows `spawnProjectile` passing the type ID
  to `InstantiateProjectile` at `0x00557840`, then calling `EIProjectile_Throw` at `0x00559640`.

Known IDs useful for the controlled trace:

| Known factory input | Type ID |
| --- | ---: |
| Harry TNT | `0xBBCAC492` |
| St. Clair TNT | `0x2304CA96` |
| Sling rock | `0x90D2CD5D` |
| Super sling rock | `0x3255C06F` |

The `+0x1F8` field address remains layout-derived rather than explicitly offset-asserted, and no
live capture has yet compared the pointed-to `m_typeID` against the factory argument. The native
observer therefore keeps it diagnostic and does not use it to classify statistics or change
projectile behavior. The run event reports whether the candidate matches or differs from the
factory argument, making that comparison visible in a future trace.

## Launch classification implementation

The guarded `InstantiateProjectile` pass-through in `crystal_native_item.h` records the returned
projectile address, factory argument, and whether the call used the active Crystal substitution
path. `EIProjectile_Throw` joins that observation by object address after verifying Harry is the live
owner. The process channel is version 4 and includes the factory ID, the type-info ID candidate, and
the Crystal flag. Its 32-byte record layout is unchanged, but both channel name and magic were
bumped so an older reader cannot silently interpret the re-used diagnostic word as a resource CRC.
The desktop maps the documented IDs above to `TntThrown` and `SlingShotFired`; Crystal throws use the separate
`MagicCrystalThrown` event. All other IDs remain `ProjectileLaunched` and are shown as unclassified.

The factory observer does not change ordinary projectile types; the existing Crystal substitution
remains limited to its guarded active-aim state.

## Next evidence needed

In a later authorized candidate, throw ordinary TNT, fire the Sling, and throw the Magic Crystal.
Check that the three named counters increment once each, that Crystal never increments TNT, and
that an unfamiliar player projectile appears only under unclassified launches. Repeat the Sling
check with an alternate playable character if its factory ID differs. No build, gameplay test, or
live memory capture was performed for this update.

