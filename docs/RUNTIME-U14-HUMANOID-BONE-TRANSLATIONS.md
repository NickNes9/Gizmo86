# U14 Harry-to-humanoid bone translation profiles

## Result

Built a data-only Harry-to-target translation profile for every available humanoid rig candidate in the current research roster and preview inventory. The generator parsed 268 rig entries from the disposable PC `characte.arc`, then emitted 32 candidate rig profiles with 2,432 per-bone rows. Seven other roster entries are recorded as missing or unsupported instead of receiving an invented mapping.

The profile direction is Harry source rig → candidate character rig. For each direct name match, the builder measures the source and target joint positions relative to their own parent bones and records `target local position - Harry local position` as a translation candidate. It also records root-relative positions for comparison. A candidate offset is left blank if the joint was mapped only to an ancestor or if the mapped parent links do not agree.

## Coverage and limits

The profile export includes Harry appearances, Nicole Player, Native Athlete, Nicole clothing variants, Nicole Chute, and the NPC humanoid candidates including StClaire, Micah, Leech, Mole, Native Chief, Pusca, both Explorer variants, Henchman, Shaman, Spinja, Native variants, Bittenbinder, and Graham/Pilot. Each model entry records whether its rig association is direct, a known alias, or an inferred alias. Nicole Stage 3/5/6 and Nicole Snow Gear reuse the base `Nichole` rig where the archive has no dedicated clothing-state rig.

The profile file also records unresolved entries: Nicole Stage 4 has no PC model entry; the exact user-listed names Native, Native Villager, and Bush Native do not resolve to dedicated rig entries, so they are not aliased to similarly named models; Supai uses a different `Point_*` naming scheme and has no safe Harry crosswalk; Quickclaw is quadrupedal; and McCallister's dead-body model has no rigged skin references. SnowBowler's rig is present and has a profile, but a matching full-quality model was not confirmed. The `genericnative` association is documented as Generic Native; whether it is the same asset as the user's Native Villager screenshot remains unconfirmed.

Harry's backpack bones 16–18 and sling bones 73–75 remain in the source profile and are flagged as attachment bones. Where a target rig lacks those joints, the map records its fallback but does not generate a translation for the fallback.

These offsets describe the measured reference pose only. They are not applied to ERModel meshes, the preview, the player actor, or game memory. The character record's remaining 144 bytes, animation transforms, skin influences, and inverse-bind/palette data are still not decoded. Coordinates are not calibrated to physical units. Therefore these profiles identify what to test and where proportions differ; they do not yet make the character choices ready for an in-game test.

## Files and command

- [Per-bone candidate translations](rig-research/harry-to-player-bone-translations.csv): one Harry bone per profile, with name match, hierarchy compatibility, accessory marker, source/target local and root-relative positions, and candidate deltas.
- [Profile coverage and exclusions](rig-research/harry-to-player-bone-translations.csv.summary.csv): one row per roster candidate with rig association, counts, and evidence notes.
- The core implementation is `BoneTranslationProfileBuilder`; the CLI command is `gizmo86 model translations-all <characte.arc> <out.csv>`.

## Verification and provenance

- Source: read-only `D:\Games\Pitfall - TLE - disposable\Game\data\characte.arc`; the game install was not changed.
- The exporter identified Harry as the 76-bone source rig and parsed 268 rig records.
- `dotnet build src/Gizmo86.Cli/Gizmo86.Cli.csproj --no-restore` succeeded with no warnings or errors.
- The .NET test suite passed: 1,064 passed, 12 skipped, 0 failed.
- No game assets or process memory were modified.

## Next gate

Decode and validate bind/rest transforms and skin influence/palette data. Then apply the profile as a pose-transfer operation in a disposable build, starting with the user-confirmed good controls (Micah and StClaire) and the exact-rig controls (Nicole Player and Native Athlete), before testing the known arm/hand failures.