# Humanoid compatibility pass — 2026-10-20

Update: the rig matrix block has since been decoded and its one-byte reader error corrected. See [parser layout and capture recipe](RIG-PARSER-LAYOUT-AND-CAPTURE-RECIPE.md). The matrices reproduce the stored reference quaternion and do not resolve model render-facing metadata.

**Result: 33 actual-model-key packets generated and passed the native offline solver out of 36 requested model records. No additional model is enabled for generic live routing.** This pass proves bounded profile construction, finite neutral orientation solving, and rest-contact placement; it does not prove correct rendered animation for those models.

All model keys below were read from `models.arc` entry `StoredCrc`; all rig keys were independently read from `characte.arc` entry `StoredCrc`, in the original PC data directory, read-only. None were guessed or computed from names. Rig associations follow the existing repository roster/alias records; confirming two archive entries exist does not independently prove the association's skin compatibility. Nicole stages 3/5/6 retain the existing inferred association to Nichole.

Source selection follows the existing player-path key list: Nicole appearances and Micah use `nichole_AS_HARRY`; other candidates use Harry. This is an offline profile choice, not an observation of a newly launched actor. The additional parachute variant uses Harry as a test input only; its live source path is unverified.

`PASS` means the actual-key packet passed the native solver harness (48 assertions, 51 for StClair). Every packet has one placement root and two distinct paired toe landmarks. Unknown-facing profiles are exercised under the solver's identity-alignment hypothesis; these are diagnostic files, not deployment-ready profiles. The current runtime loader rejects them.

| Model / label | Model key | Target rig / key | Source rig | Bones / mappings | Offline result |
| --- | --- | --- | --- | ---: | --- |
| Harry baseline (`harrymodel`) | C9252A08 | Harry / 780BF795 | Harry | 76 / 76 | PASS |
| Harry Snow Gear (`harrymodel_snowgear`) | 94DB2F98 | Harry / 780BF795 | Harry | 76 / 76 | PASS |
| Nicole Player (`nichole_as_harry`) | 7BBEDDE3 | nichole_AS_HARRY / 7BBEDDE3 | nichole_AS_HARRY | 76 / 76 | PASS |
| Native Athlete (`nativeathletemodel`) | 182A7689 | nativeathletemodel / 182A7689 | Harry | 76 / 76 | PASS |
| Harry Original (`harrymodel_original`) | BF8D2C68 | HARRYMODEL_ORIGINAL / BF8D2C68 | Harry | 76 / 76 | PASS |
| Harry Super (`harrymodel_super`) | C51DB329 | Harrysuper / C87182DF | Harry | 76 / 76 | PASS; existing invisible-resource issue remains |
| Nicole Stage 1 (`nichole`) | C140A75E | Nichole / C140A75E | nichole_AS_HARRY | 68 / 40 | PASS |
| Nicole Stage 2 (`nichole_stage2`) | FD2D7939 | nichole_stage2 / FD2D7939 | nichole_AS_HARRY | 68 / 40 | PASS |
| Nicole Stage 3 (`nichole_stage3`) | 8A2A49AF | Nichole / C140A75E | nichole_AS_HARRY | 68 / 40 | PASS |
| Nicole Stage 5 (`nicole_stage5`) | 83C118D3 | Nichole / C140A75E | nichole_AS_HARRY | 68 / 40 | PASS |
| Nicole Stage 6 (`nichole_stage6`) | FA40BD20 | Nichole / C140A75E | nichole_AS_HARRY | 68 / 40 | PASS |
| Nicole Snow Gear (`nichole_snowgear`) | 68706640 | Nichole / C140A75E | nichole_AS_HARRY | 68 / 40 | PASS |
| StClaire (`stClair`) | 035980CA | StClair / 035980CA | Harry | 64 / 35 | PASS |
| Micah (`micay`) | 0954D8DF | micay / 0954D8DF | nichole_AS_HARRY | 65 / 35 | PASS |
| Leech (`leechmodel`) | E27FA508 | LeechModel / E27FA508 | Harry | 63 / 55 | PASS |
| Mole (`themole`) | 712CB2E9 | themole / 712CB2E9 | Harry | 60 / 35 | PASS |
| Native Chief (`chief`) | EA2B4CFC | chief / EA2B4CFC | Harry | 73 / 35 | PASS |
| Pusca (`pusca`) | B6973A6F | Pusca / B6973A6F | Harry | 74 / 35 | PASS |
| Renegade Native (`renegadenative`) | 46E863CA | renegadenative / 46E863CA | Harry | 52 / 36 | PASS |
| Generic Native (`genericnative`) | 05C04BDC | native_gen / 1AFAEA02 | Harry | 52 / 36 | PASS |
| Explorer 1 (`ExplorerModel`) | CE27FEF9 | Explorer / 21CC30A2 | Harry | 53 / 35 | PASS |
| Explorer 2 (`explorermodel_type2`) | 7DA47CF2 | explorer2 / 222CB0F9 | Harry | 53 / 35 | PASS |
| Explorer 3 (`explorermodel_type3`) | 0AA34C64 | explorer3 / 552B806F | Harry | 53 / 35 | PASS |
| Henchman (`henchmanmodel`) | 57966E68 | henchmanmodel / 57966E68 | Harry | 52 / 35 | PASS |
| Shaman (`ShamanModel`) | 4D0ADF40 | Shaman / 70B7FB6A | Harry | 53 / 35 | PASS |
| Spinja (`spinjamodel`) | BF755D88 | SpinjaModel / BF755D88 | Harry | 52 / 36 | PASS |
| Bush Ninja (`bushninja`) | 8A0B3E7A | bushninja / 8A0B3E7A | Harry | 70 / 36 | PASS |
| Renegade Bush Ninja (`renegadebushninja`) | F849ACBA | renegadebushninja / F849ACBA | Harry | 70 / 36 | PASS |
| Bittenbinder (`bernardmodel`) | 8874E1AE | bernard / A011CEFC | Harry | 61 / 35 | PASS |
| Graham / Pilot (`Pilot`) | 7A4A9DE2 | Pilot / 7A4A9DE2 | Harry | 63 / 35 | PASS |
| SnowBowler (`snbowlermodel`) | 5A64CA9B | snbowler / 15BD89B0 | Harry | 48 / 36 | PASS; full-quality skin not validated |
| McCallister dead (`mcallister_dead`) | BA009D9A | — / — | — | 0 / 0 | No associated character rig |
| McCallister live (`mcallister`) | — | — / — | — | 0 / 0 | No exact model archive entry |
| Bush Native (`BushNative`) | — | — / — | — | 0 / 0 | No exact model archive entry |
| Nichole parachute (`NicholeWchuteModel`) | 503D2B7E | NicholeWchuteModel / 503D2B7E | Harry | 102 / 40 | PASS; exceeds known 76-record span |
| Bernard with sling (`BernardWSlingModel`) | 72866456 | bernardwsling / F29929C7 | Harry | 61 / 35 | PASS |

## Semantic metadata implemented

- Native Chief's `Bip02 ...` is normalized to canonical `Bip01 ...` by recognizing a complete numeric biped-instance prefix. Arbitrary accessory names are not rewritten. This produces 35 mappings for the 73-bone Chief rig.
- Placement requires one unique source and target biped root and exact left/right Toe0 landmarks. Each must be uniquely mapped; toes must descend from their own root. A mapped ancestor above the target placement root is rejected. Missing or ambiguous roots/contacts reject packet construction rather than guess.
- Two malformed-profile tests pass: missing left Toe0 and duplicate root aliases. Native missing/degenerate contact tests retain the zero-offset fallback.
- All 29 unique rig candidates with anatomical names generated packets and passed native tests. Non-character archive matches (native-gate props, snowball, and ninja-bush prop) were rejected. Quickclaw was excluded throughout.
- Existing model aliases required by the roster include Harry Snow Gear→Harry, Nicole clothing→Nichole, Generic Native→native_gen, Explorer variants→Explorer/explorer2/explorer3, Bittenbinder→bernard, Graham→Pilot, Micah→micay, and SnowBowler→snbowler. These are explicit profile associations, not fuzzy matches.
- McCallister dead exists as model BA009D9A but has no associated rig; existing code classifies it as static. No exact live McCallister model or BushNative model was found. Bush Ninja and Renegade Bush Ninja are separately covered. Nicole stage 4 was not supplied a profile because no associated roster entry exists in these data.

## Facing boundary

Only StClair's native render compensation is verified: -90 degrees about Z. Source/target-identical Harry or Nicole-player rigs require identity retarget orientation mathematically, but this pass does not enable a new render route for them. For every other native rig, the actual model-render facing compensation is **unverified**. Bilateral joint positions can define skeletal axes but cannot establish an additional transform applied by the renderer/mesh resource. A zero quaternion angle in a diagnostic packet is not evidence that its model needs no facing correction.

## Why live routing remains closed

1. The current GZRT v2 header carries a model key only, not a separate render-rig key or verified facing metadata. The table proves that these keys differ for multiple targets. A general live protocol needs explicit model key, source rig key, target rig key, facing alignment, and native-skin identity rather than reusing the model key as a rig key.
2. The existing helper's resource manager call and palette hooks have been exercised only for StClair. Its loader requires model 035980CA, source count 76, target count 64. Actor/profile matching also requires the Harry rig. The staged candidate deliberately retains these guards. `PcLaunchCheatService` still allows native render mode only for StClair; other entries follow their existing player-rig path.
3. The existing roster's hash guards mostly describe models whose skin indices were reindexed onto the player skeleton. Rendering those bytes with their original native rig would be incorrect. StClair alone has an explicit original-native-skin guard in `NativeRigModelEntries`. Original native palettes and hashes must be verified per enabled model before switching routes.
4. The hook writes a temporary pose into fixed game address `0x00917940`, saving/restoring `max(sourceCount,targetCount)*48` bytes. A 76-bone source establishes a 3,648-byte active pose extent, ending before `0x00918780`. Targets with at most 76 bones fit that existing source extent, but this alone does not validate their resource/palette behavior. The 102-bone parachute rig would require 4,896 bytes, extending through `0x00918C5F`—1,248 bytes beyond the established extent. The helper's 128-bone stack arrays and `BridgeRange` memory-page checks do not prove ownership of those additional game bytes. No allocation-size symbol or static ownership proof was available; the old documented captured module path is absent from this repository checkout. The current loader rejects this profile.
5. The native manager lookup can be parameterized using the verified rig keys, but doing so alone would not solve native skin compatibility, facing, source-rig matching, pose workspace capacity, or resource lifetime across switches. Therefore no additional model meets all gates for safe live enabling in this offline pass.

This is a precise implementation boundary, not a claim that generic routing is impossible. The general orientation/contact solver and validated profile construction are staged; full multi-character runtime integration remains unfinished.

## Artifacts and evidence

- `build/rig-probe/bin/Release/net10.0/roster/model-profiles.json`: all 36 records with keys, source choice, counts, result, packet path.
- `build/rig-probe/bin/Release/net10.0/roster/models/`: 33 actual-key binary packets.
- `build/model-native-results.txt`: all 33 native harness results.
- `build/roster-native-results.txt`: 29 unique-rig native harness results.
- `build/rig-probe/bin/Release/net10.0/rig-keys.json` and `model-keys.json`: direct archive-key inventories.
- `scripts/research/roster-probe/`: reproducible probe source; uses the existing published Core assembly for archive readers, and compiles the candidate packet builder itself.
- The native DLL remains the first-pass candidate, SHA-256 `f4ded18782367a7c1fccdfac37cd74e0a2565ab7a0078aa4da293a48582a6282`. Second-pass changes affect packet metadata safety and tests, not the DLL.
- Slider function is still unchanged; first-pass 511 slider assertions remain applicable. No slider code was edited in this pass.

No game launched; no source, package or game files on D: were modified.
