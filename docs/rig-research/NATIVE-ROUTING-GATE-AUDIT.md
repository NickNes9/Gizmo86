# Focused native routing gate audit — 2026-10-20

Update: the rig matrix block has since been decoded and its one-byte reader error corrected. See [parser layout and capture recipe](RIG-PARSER-LAYOUT-AND-CAPTURE-RECIPE.md). The matrices reproduce the stored reference quaternion and do not resolve model render-facing metadata.

**No additional native live route is enabled.** The <=76-bone candidates fit the established player pose span, and exact resource keys are now known, but facing and complete render/palette behavior remain unproven. This audit added original-resource skin evidence; it did not launch the game or change D:.

## Original skin evidence

Read the 33 original `models.arc` entries for which model/rig profiles were built. Ran `ModelRigRetargeter.Retarget(bytes, rig, rig)` in memory to validate every skin reference in the parser's known command stream and require unchanged bytes. Thirty-two entries succeeded with zero changed references and byte-exact output. The table includes full original-resource SHA-256 values in `native-skin-checks.json`; these can serve as native-skin identity gates after each association is accepted.

This is **not full-resource validation**: the parser reports unparsed trailing data for all models. A common 84-byte suffix may be metadata, but its meaning was not established here. Larger suffixes are likewise not presumed irrelevant. `NicholeWchuteModel` is rejected by the identity mapper because `?Bone_PackStrapLowR_01` is ambiguous; this model also has 102 bones and stays outside the safe runtime subset.

| Model | Parsed skin references | Unparsed trailing bytes | Identity result |
| --- | ---: | ---: | --- |
| harrymodel | 229 | 20321 | Byte-exact, zero changed indices |
| harrymodel_snowgear | 229 | 21495 | Byte-exact, zero changed indices |
| nichole_as_harry | 262 | 84 | Byte-exact, zero changed indices |
| nativeathletemodel | 226 | 84 | Byte-exact, zero changed indices |
| harrymodel_original | 15 | 3195 | Byte-exact, zero changed indices |
| harrymodel_super | 115 | 8217 | Byte-exact, zero changed indices |
| nichole | 236 | 84 | Byte-exact, zero changed indices |
| nichole_stage2 | 242 | 84 | Byte-exact, zero changed indices |
| nichole_stage3 | 275 | 84 | Byte-exact, zero changed indices |
| nicole_stage5 | 274 | 84 | Byte-exact, zero changed indices |
| nichole_stage6 | 250 | 84 | Byte-exact, zero changed indices |
| nichole_snowgear | 248 | 84 | Byte-exact, zero changed indices |
| stClair | 153 | 84 | Byte-exact, zero changed indices |
| micay | 158 | 84 | Byte-exact, zero changed indices |
| leechmodel | 171 | 30985 | Byte-exact, zero changed indices |
| themole | 137 | 84 | Byte-exact, zero changed indices |
| chief | 372 | 13359 | Byte-exact, zero changed indices |
| pusca | 178 | 84 | Byte-exact, zero changed indices |
| renegadenative | 90 | 84 | Byte-exact, zero changed indices |
| genericnative | 93 | 84 | Byte-exact, zero changed indices |
| ExplorerModel | 141 | 84 | Byte-exact, zero changed indices |
| explorermodel_type2 | 137 | 84 | Byte-exact, zero changed indices |
| explorermodel_type3 | 149 | 84 | Byte-exact, zero changed indices |
| henchmanmodel | 141 | 84 | Byte-exact, zero changed indices |
| ShamanModel | 142 | 19617 | Byte-exact, zero changed indices |
| spinjamodel | 103 | 84 | Byte-exact, zero changed indices |
| bushninja | 115 | 84 | Byte-exact, zero changed indices |
| renegadebushninja | 274 | 84 | Byte-exact, zero changed indices |
| bernardmodel | 159 | 17499 | Byte-exact, zero changed indices |
| Pilot | 252 | 84 | Byte-exact, zero changed indices |
| snbowlermodel | 111 | 84 | Byte-exact, zero changed indices |
| NicholeWchuteModel | — | — | Bone '?Bone_PackStrapLowR_01' is ambiguous in target rig 'NicholeWchuteModel'; provide an explicit mapping. |
| BernardWSlingModel | 160 | 16986 | Byte-exact, zero changed indices |

StClair's original SHA-256 is `1A16CEF435D7DE9A9768895B4F3650C75D6651A92A1F22261FA517418946A841`, exactly the native-palette guard already present in `PcLaunchCheatService.NativeRigModelEntries`. The others are not yet added to that guard. Their existing live selection path commonly requires different hashes for reindexed player-rig skins; those bytes must not be sent to a native-rig renderer.

## Gate-by-gate findings and the missing proof

### Resource identity and lookup

**Proven:** model and rig archive keys are independently known for each profile (see compatibility matrix). `animation_retarget.h:651` uses the ERCharacter manager getter `(manager, key, 0, 0)` and validates returned rig vtable, key and count. The call is parameterizable; no guessed key is necessary.

**Still required:** a protocol carrying separate source-rig and target-rig keys, model key, native-skin hash and verified model-facing transform. The current packet carries only model identity. A bounded per-key resource cache must validate the returned resource before use. Runtime evidence for one new native resource should record getter return, vtable, stored resource key and count, and demonstrate its resource remains valid for the render callback. Until then, a parameterized call is a candidate implementation, not verified acquisition for that character.

### Facing/model transforms

**Proven:** the staged solver's basis algebra is tested; StClair retains its previously verified -90-degree render-facing metadata. Identical source/target skeleton orientation is identity as a mathematical transfer.

**Still required:** for each new native model, either a fully decoded model/rig render-transform contract or a saved neutral-pose capture pairing model/world transform, native matrix palette and known anatomical forward direction. Joint naming and toe geometry alone cannot prove an extra renderer-facing transform. `CharacterRigReader.cs:40` explicitly skips 127 bytes of unresolved matrix data per bone; original model identity parsing also leaves suffix data. Do not assign zero facing correction to all models on that basis.

### Pose-buffer ownership

**Proven:** the hook uses fixed address `0x00917940`, stride 48, and saves/restores `max(sourceCount,targetCount)` records (`animation_retarget.h:1120`, `:1226`). For the currently validated 76-bone source, any target <=76 stays within the same 3,648-byte span. The existing StClair 64-bone route satisfies this constraint. The native loader still requires 76/64 and rejects every other native profile.

**Still required for >76:** static allocation/bounds evidence for the fixed game workspace, or a verified mechanism directing the matrix builder to an owned larger workspace. Page-accessibility checks and the helper's own 128-element arrays are not proof. The 102-bone variant writes 1,248 extra bytes if naively generalized, so it stays rejected. No new >76 allocation claim is made.

### Palette construction and callbacks

**Proven:** the existing path builds a temporary 0x5C-byte component copy, substitutes the native rig at +0x18, clears cached output pointers, calls the original matrix builder, and restores the shared pose immediately (`animation_retarget.h:1266`). The draw hooks route the resulting palette for the matching actor/frame. Its constants and checks currently describe StClair.

**Still required:** a capture or static proof that a new rig's matrix builder writes the expected target-count palette, that the model/piece callbacks consume the native joint indices in that palette, and that its cache remains valid through both callbacks. The original-resource reference bounds in this audit help establish the expected index domain but do not verify callback lifetime or render transforms.

### Resource lifetime across profile switches

**Proven:** `EnsureStClaireRig` intentionally retains one successful rig reference for process lifetime; release is called only for a rejected readable resource (`animation_retarget.h:636–680`). Its single-key design never establishes a general release/switch protocol.

**Still required:** either a bounded process-lifetime cache (one validated reference per allowed rig) or a verified release point after no palette/render callback can reference the old rig. A generic implementation must not merely reset the pointer on every key change and leak repeated acquisitions, or release a rig while a cached palette is still in use. To verify the bounded-cache option, saved acquire/reuse/switch traces with two rigs suffice to check expected calls and cache identity, coupled with code-level reference-count contract evidence.

## Exact boundary

The generic orientation and contact algorithms, semantic metadata validation, 33 model-specific offline packets and direct key inventory are staged. Original native-resource hashes and parsed skin-reference bounds are now also available for 32 models. There is **no newly verified live-routable subset** beyond the existing StClair path. Existing player-rig characters may continue using their current path; this audit does not redefine those routes.

No new generic runtime protocol was activated or partially wired into game hooks. Keeping the source/player/native-skin/facing/capacity checks together is necessary; changing only the resource-key constants would produce an apparently generic route without evidence that it renders correctly.

Raw audit: `build/rig-probe/bin/Release/net10.0/roster/native-skin-checks.json`. Reproducible audit is included in `scripts/research/roster-probe/Program.cs`. The slider and native DLL are unchanged by this pass.
