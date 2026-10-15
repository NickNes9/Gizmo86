# U07 research — PC cheats, memory editing, and player-character replacement

2026-10-14. Read-only research and test preparation. The installed game and the disposable game were not
written by this research. No Cheat Engine table or unknown plugin was downloaded or run.

## Exact PC build and local data evidence

The disposable PC executable inspected was
`D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe`,
1,850,880 bytes, SHA-256
`0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7`.
This matches the installed-build fingerprint recorded in [R00](RUNTIME-R00.md).
Build identity is essential: console memory codes and addresses cannot be copied to
this PC process.

Read-only inspection of this copy's `Game\data\datasets.arc` found platform-specific cheat-label assets for `nicole`, `native`, `old harry`, `p2`, and `pitfall`, each with `cube`, `ps2`, and `xbox` variants; no PC label was found. It also found the `HarryPlayer`, `HarryPlayerSnow`, `NicholePlayer`, and `NativePlayer` bundles. Bundle inspection maps `NicholePlayer` to model `nichole_as_harry` and character `nichole_AS_HARRY`; `NativePlayer` maps to `NativeAthleteModel` / `nativeathletemodel`. The latter has an exact 40-bone name/order match with Harry, and a follow-up CRC/index check ties it to the existing Native Outfit cheat key. See [U09 rig compatibility](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md) for the full asset comparison. These bundle names do not establish a general player-model swap API.
An offline string scan of the executable itself did not find the cheat labels; the
relevant registration evidence comes from recovered engine memory analysis below.

## Public cheat-code and Cheat Engine evidence

The [GameFAQs page supplied by the user](https://gamefaqs.gamespot.com/pc/920721-pitfall-the-lost-expedition/cheats)
is labeled PC, but its listed code sections are explicitly Xbox, PS2, and GameCube.
It documents a console “Play as Nicole” code with controller-specific buttons; it
does not provide a PC keyboard code. The 2026-10-14 user screenshot now provides a measured PC keyboard layout and eleven direct PC code candidates; console translations are documented as fallback candidates in U07-CHEAT-CATALOG.md.

The Pitfall Wiki [Cheats page](https://pitfall.fandom.com/wiki/Cheats) likewise describes console codes entered at the title screen while holding L + R, then pressing a sequence. Its indexed text overlaps the GameFAQs console list and separately mentions Pitfall II's idol-based unlock. It adds context about code-entry format, but gives no PC keyboard sequence or evidence about the executable's internal cheat handler. Direct page access was blocked during this review.

A separate [user-uploaded PC cheat sheet on Scribd](https://www.scribd.com/document/468698122/Cheat-Codes-For-Pitfall-PC-version-docx)
claims these keyboard entries at the title screen. It has no ratings and is not
corroborated by the GameFAQs PC page, so these remain **unverified candidates**:

| Claimed result | Reported PC sequence | Confidence |
| --- | --- | --- |
| Nicole outfit | Hold `7`, then `Q Z S Z 6 Z Z` | Low; source is an unrated upload |
| Original Pitfall outfit | Hold `7`, then `6 6 Q 6 4 2 Z 6` | Low |
| Unlimited canteen | Hold `7`, then `Q 4 6 S 4 2 4 6` | Low |
| Hyper Punch | Hold `7`, then `Q D 6 Z 6 D Q` | Low |
| Pitfall II mini-game | Hold `7`, then `Q D Q D 8 8 8` | Low |

[VGTimes lists a Cheat Engine table](https://vgtimes.com/games/pitfall-the-lost-expedition-2004/files/cheats/)
for the PC game, credited to daninthemix and described as Infinite Health. The
listing is evidence that a community CE table was posted, not proof that its
addresses work on this exact executable or that it covers other settings. The
table itself was not downloaded or inspected. A [DxWnd forum post](https://sourceforge.net/p/dxwnd/discussion/general/thread/eba4028740/)
also mentions switching away from the PC game to use Cheat Engine.

The user supplied a separate Cheat Engine XML excerpt with no description for the
memory record. It contains a 4-byte hexadecimal display at
`PITFALL The Lost Expedition.exe+0x517034`, then a Byte pointer record rooted at
the same module offset with one offset, `0x638`. Two hotkey actions use key code
97: “Toggle Activation Allow Increase” and “Set Value” to decimal 16. If CE is
using Windows virtual-key codes, 97 is Numpad 1. This is a candidate field and
write recipe only; the excerpt gives no feature name, target build fingerprint,
pointer value, or evidence of an in-game effect. Do not activate the hotkey or
write the byte based on this excerpt alone.

Static mapping against the fingerprinted PC executable makes the address
especially useful: its PE preferred image base is `0x00400000`, so RVA
`0x517034` maps to preferred VA `0x00917034`. It lies in the `.text` section's
virtual range but beyond that section's file-backed raw data, meaning its live
contents cannot be read from the executable file; it must be resolved in the
running process. The address is near the recovered engine globals around
`0x0090E278` and `0x0090E318` in [R00B](RUNTIME-R00B.md). That proximity is
corroborating context, not proof that the table record is a cheat flag or shares
the same structure.

The author reports that `↑ ↑ ↓ ↓ ← → ← →` is accepted as a cheat code, appears to
do nothing, and leaves no persistent memory change. The post says the observation
was captured on GameCube and that the sequence also works on PS2, Xbox, Wii, and
PC; the PC behavior is a community claim, not independently reproduced here. A
commenter says the code was reverse-engineered as a valid sequence with no
programming attached, but provides no analysis or build evidence in the thread.
Treat this as an input-buffer/recognized-code lead and a likely no-op, not a
functional cheat. [Avasam's thread](https://www.reddit.com/r/videogamehistory/comments/1h8j3mq/pitfall_the_lost_expedition_has_an_undocumented/)
([cross-post with discussion](https://www.reddit.com/r/ps2/comments/1h8j64v/)).

## What our engine analysis already says

[R00B § Shader and admin leads](RUNTIME-R00B.md) found the `ENABLE_CHEAT`,
`DEBUG_MENU`, and `DEBUG_PHYSICS` names in recovered engine memory. Their
initialization references call a shared routine at `0x6f8e00` and store results
near globals `0x90e278` / `0x90e318`, followed by numeric-field writes. This is
evidence of a name/identifier registration system. It is **not** evidence that the
historic action IDs 120 or 134 are valid, that `ENABLE_CHEAT` is a boolean, or that
the name has a working input/dispatch consumer. Those old ordinal IDs were
withdrawn in [R00](RUNTIME-R00.md) and [GAME-RUNTIME §14](GAME-RUNTIME.md).

The user's Cheat Engine lead and supplied PC table now give a named candidate:
`Health Value` at pointer root `PITFALL The Lost Expedition.exe+0x517034`, offset
`0x638`, with `Health Max` at offset `0x634`. This table names the executable but
does not record its hash, so exact-build compatibility is unverified. The earlier
small XML labels the same `+0x638` field as a byte while the full table says four
bytes; keep width and write behavior unresolved. Observe it read-only on the
fingerprinted disposable process before considering any write. A raw address from
another build, console, or table is not a safe Gizmo feature.

## Nicole and arbitrary model replacement

Public descriptions call the Nicole result a costume/skin; one community wiki
reports that Nicole does not render in some in-engine cutscenes and Harry's
animations/voice remain. That report is not verified against this PC build, but it
suggests the cheat may select an alternate appearance while retaining Harry's
actor, animation set, and voice. [Nicole notes](https://pitfall.fandom.com/wiki/Nicole_McCallister).

The PC archives prove Nicole scene assets exist, while the known player bundle
names are Harry-specific. The first technical question is whether the title code
sets a player appearance/model field, swaps an actor template, or selects a
different character bundle. Only after tracing that can we assess another
character. A general replacement must account for skeleton/bone names, animation
clips, bind pose, scale, collision capsule, camera target, hit reactions, cutscene
actors, voice/audio, and missing textures. A mesh that previews correctly is not
enough to be a playable replacement.

## Next bounded investigation

1. Keep the 1,850,880-byte SHA-256 above as the target fingerprint. Recheck before
   each static/runtime session; do not reuse console offsets or a CE address list.
2. In a disposable PC run, observe the title/Press ESC page and map its keyboard
   inputs to actual engine actions. Read the candidate cheat buffer/registration
   state without writing. Test community sequences only after mapping what `7`
   means and when the code is accepted.
3. Trace the `ENABLE_CHEAT` registration result to its consumer. Classify each
   proven feature as an input code, persistent flag, one-shot action, or unknown.
4. For Nicole, compare the player appearance state before and after the verified
   code, then inspect one ordinary level and one in-engine cutscene. Record voice,
   animation, collision, and save/restart behavior.
5. If memory edits are needed, use one changed field at a time, snapshot its
   original bytes, prove the visible change, restore those bytes, and verify the
   original state. Do this only on the disposable game/process.
6. Explore arbitrary character selection only after Nicole's path and the actor
   template/rig mapping are established.

The eventual Gizmo interface should offer only build-matched features with a
verified readback/undo path. The Cheat Engine community table is a research lead,
not a dependency and not something to package or execute.

## 2026-10-14 update — direct PC codes and current bindings

The user supplied a configuration screenshot showing eleven PC keyboard cheat strings beneath the Keyboard tab. The key assignments match a read-only registry read from the live PC install on 2026-10-14. This is stronger PC-specific evidence than the unrated Scribd list, which remains documented as a conflicting alternate source. The screenshot transcription, current-key mapping, console fallback translations, and manual test sheet are in [U07-CHEAT-CATALOG.md](U07-CHEAT-CATALOG.md).

The user clarified the notation E>: hold E while entering the following sequence. The screenshot uses KP 8 as Toggle Item. Based on the displayed PC controls and the PC speedrunning input guide, the likely meaning of KP8+W/A/S/D is to hold Toggle Item while tapping item-direction keys. The exact chord timing remains a manual test question.

A read-only PowerShell helper now records the supplied Cheat Engine candidate at module+0x517034 and the pointer byte at +0x638 from the fingerprinted disposable process. It checks the exact executable path and SHA-256 and opens the process with query/read access only. It does not send keys, scan memory, or write memory. This observes only that one candidate; unchanged values do not rule out changes elsewhere.
## 2026-10-14 runtime cheat-entry follow-up

The user confirmed that the Nicole PC code was accepted when entered manually. They then entered all eleven codes in succession; they reported that some worked but did not identify each successful entry. They suspect Hyperpunch and Super SlowMo may not have registered. Do not label those as failures until individually confirmed.

The user clarified the exact key timing: hold E throughout each code; for a KP8+ group, hold Numpad 8 and tap the listed suffix keys in order; release KP8 before moving to the next token; release E at the end of the code.

An automated replay on the disposable build sent all eleven sequences after returning from an attract video to the “Press ESC to Begin” screen. The full-desktop captures shortly after each sequence show the title prompt without a visible confirmation. Since the automated replay also failed to visibly reproduce the known Nicole success, this run is inconclusive and does not establish that any code failed. A read-only baseline showed module+0x517034 = 0x00000000; the game exited before an after-state was read, so no memory effect was measured.

## Saved per-code memory observations (2026-10-13 UTC)

A saved record was later found at `artifacts/research/cheat-session-20261014/observations.csv` and `.jsonl`. It contains before/after snapshots for ten PC codes. The candidate root dword remained `0x00000000` for every entry; consequently the `+0x638` byte was unresolved. Two opaque 16-byte snapshots labeled `RegistryGlobalA` and `RegistryGlobalB` also remained identical for every code. Separate before/after Nicole rows in `artifacts/research/cheat-candidate-observations.csv` show the same zero root value. The user-confirmed Nicole effect therefore is not represented in these monitored values.

These records are not a process-wide memory diff: the per-code rows omit PID and executable fingerprint, and the two registry snapshot labels have no recorded addresses. Treat them as **no change observed in the sampled fields**, not as proof that a cheat has no memory effect. The screenshots do not establish which of the other ten codes were accepted. See the per-code status and next-capture recommendation in [U07-CHEAT-CATALOG.md](U07-CHEAT-CATALOG.md).

## Additional PC table and GameCube research leads (2026-10-14)

### PC Cheat Engine table

The user supplied `C:\Users\Nick\Downloads\PitFall - The Lost Expedition.CT` (2,017,061 bytes; SHA-256 `D57B368D4C73FA90BE558B288135B481B47498C150A8F0BBEF093765F98DEA3A`). It was parsed as XML only; it was not opened in Cheat Engine or executed. It contains a `Health Value` pointer chain at module + `0x517034`, offset `0x638`, and `Health Max` at offset `0x634`, both 4-byte entries. This identifies the prior candidate's likely field, while the saved zero root means our earlier captures never resolved either health value.

The table also labels these module-relative 4-byte fields as inventory entries: Canteen `+0x4EEC68`, Slingshot `+0x4EEBA4`, Torch `+0x4EEBC0`, Shield `+0x4EEC14`, Gas Mask `+0x4EEC4C`, Raft `+0x4EEC30`, Pickaxes `+0x4EEBDC`, and TNT `+0x4EEBF8`. It names Canteen amount/max under `+0x4EEC58` offsets `0x78`/`0x7C`, and item-ring slots under the `+0x517034` pointer root at offsets `[0x0,0x93C]`, `[0x4,0x93C]`, `[0x8,0x93C]`, and `[0xC,0x93C]`. `Item Swap Menu Selection` is rooted at `+0x510580` with offsets `0x13C,0x13C`. These are community-table labels and address candidates, not verified ownership semantics or a grant method; the table does not include the target executable hash.

The two user screenshots show a separate set of candidate item words. In the Inventory view, the displayed values are Canteen 0, Slingshot 1, Torch 0, Shield 0, Gas Mask 0, Raft 1, Pickaxes 0, TNT 0, Stink Bombs 0, and Idols 10 (the Idols entry is shown through a pointer). In the companion “Item values” view, eight pointer labels have addresses that are exactly `0x10` below the corresponding Inventory word: Canteen `0x8041A2FC` / `0x8041A30C`, Sling `0x8041A238` / `0x8041A248`, Torch `0x8041A254` / `0x8041A264`, Shield `0x8041A2A8` / `0x8041A2B8`, Gas Mask `0x8041A2E0` / `0x8041A2F0`, Raft `0x8041A2C4` / `0x8041A2D4`, Pickaxes `0x8041A270` / `0x8041A280`, and TNT `0x8041A28C` / `0x8041A29C`. The repeated `+0x10` spacing is a useful structural lead, but the screenshots do not identify the process/build or prove the relationship. Stink Bombs and Idols do not show the same paired pattern in the visible rows.

### Speed-cheat state candidates

A further user screenshot labels three 4-byte Word fields under “Global Speed”: Global Slow Motion at `0x8045D9A0`, Global Super Slow Motion at `0x8045D9A4`, and Global Fast Motion at `0x8045D9A8`. All three display `0`. Their names map directly to the SlowMo, Super SlowMo, and Fast Motion cheat labels, making these stronger candidates for the speed effects than the previously sampled generic snapshots. The earlier per-code capture did not include these addresses, so it does not show whether any code changed them. These are absolute runtime addresses without a recorded process ID, executable fingerprint, or stable pointer path; treat them as leads until a before/after read confirms the matching code changes the relevant field. The prior Inventory screenshot also places Stink Bombs at `0x8045D9B8`, nearby in address space, but proximity alone does not establish a shared structure.

### GameCube memory watch and class/object research

The user supplied a US GameCube Dolphin Memory Watch file from a pinned [Avasam/ptle-tools commit](https://github.com/Avasam/ptle-tools/blob/177a47c1a06eb75ffc70e2fc36c6d79c5aec16f7/Dolphin%20Memory%20Watches%20%28DMW%29/Pitfall%20-%20The%20Lost%20Expedition%20%28US%29.dmw). The exact pinned file was fetched and inspected after the earlier review. It confirms labeled GameCube emulator fields including Nicole `0x8045D990`, Native `0x8045D994`, Retro Harry `0x8045D9AC`; Global Slow Motion `0x8045D9A0`, Global Super Slow Motion `0x8045D9A4`, Global Fast Motion `0x8045D9A8`; Stink Bombs `0x8045D9B8`, Bottomless Canteen `0x8045D9BC`, Hyperpunch `0x8045D9C0`, Emulator Pitfall `0x8045D9B0`, Pitfall II `0x8045D9B4`; and a 10-byte cheat-code string at `0x8045DA3C`. These addresses belong to the US GameCube version under Dolphin and are not PC process addresses. They are useful cross-platform labels and remain separate from PC matches.

The accompanying community notes report a GameCube `RegisterTypeInfo`-equivalent, probably at `0x8025B9EC`, and a `TypeInfo` layout matching PC: factory/constructor/destructor pointers, then a type-name pointer and unknown fields. The notes say type names, exact sizes, and vtables can be associated at registration, and corresponding vtable slots appear to retain order across platforms. Example claims are `EIEffector` TypeInfo at `0x8045DAB8`, a debug-drawing boolean at `0x804CBAF4`, and an EIEffector constructor expression `0x803E0000 - 30280` (candidate vtable `0x803D89B8`). These are community leads, not independently verified addresses or ABI guarantees.

The same notes hypothesize that the asset loader accepts a 4-byte CRC-like code and that `EIBeast` fields at `+0x2F0` and `+0xCC` may be an asset code and model pointer. A trial NPC swap crashed, which is direct evidence that these field interpretations or replacement assumptions are unsafe. The note also gives Harry's PC vtable start as `0x0087D300`; confirm it against the target PC executable before using it. Related source: [DaveUltra/ptle](https://github.com/DaveUltra/ptle), already catalogued in [RESEARCH-LINKS.md](RESEARCH-LINKS.md).

**Next use:** for PC inventory research, capture the table's fields only when the player pointer resolves, and compare one known code at a time on the fingerprinted disposable build. For GameCube, use the DMW/type-registration material only in Dolphin and keep its addresses separate. Do not write candidate fields or reuse console offsets in the PC process.

## 2026-10-14 whole-process result and character resource trace

The user's manual run entered all eleven PC codes. A read-only Gizmo Memory Watch session captured a full launch baseline and a manual snapshot after each code; the user confirmed all eleven worked. The second and third snapshot labels were transposed: NATIVE is Old School Harry, while NATIVE ACUTALLY is Native Outfit. The confirmed flags and build fingerprint are in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md).

Static runtime-code analysis traces Nicole, Native and Old School flags to distinct 32-bit resource lookup keys. The engine passes the chosen key to a shared routine, resolves a resource object, stores its pointer in the actor, and copies a field from that resource into the actor. A second per-character resource lookup also exists, but its resource type is unknown. This gives a concrete lead for a future character selector; it is not proof that arbitrary character resources share compatible actor, rig, animation or companion state. The title-screen snapshots do not contain a loaded gameplay actor instance.


## Follow-up research: arbitrary character resources

A read-only review of the project evidence found support for four player appearances: Harry (C9252A08), Nicole (7BBEDDE3), Native Outfit (182A7689), and Old School Harry (BF8D2C68). Existing captures show the player actor resolving a character resource through manager 0091A9B8; the active resources use vtable 008A5B4C. A second character-associated lookup exists, but its role is not identified.

The game contains other character and NPC assets, but their presence in an archive does not show that the player managers can load them. Player skeleton, animation, companion-resource, and lifecycle compatibility remain unverified. A community report of an NPC field/model swap crashing is a reason to treat arbitrary swaps as unsafe until the fields are proven; it is not evidence that any particular mapping is correct.

Next research: inventory models.arc, characte.arc, and parsed datasets.arc bundles; correlate candidate resource names and hashes with skeleton/bind-pose data; then establish whether both player resource lookups resolve the candidate in the exact PC build. Only after that should one candidate be tested with a reversible procedure in the disposable copy.

## Candidate character archive sweep (2026-10-14)

A read-only listing of the disposable PC installation's `models.arc`, `characte.arc`, `datasets.arc`, `animatio.arc`, and `textures.arc` was compared against the candidate names supplied for possible player swaps. This sweep confirms archive presence only; it does not establish that an asset is compatible with the player actor. No new player resource keys or mappings were established.

| Candidate | Finding in the PC data | Player-swap status |
|---|---|---|
| Harry | `harrymodel`, `Harry`, `HarryPlayer`, and `HarryPlayerSnow` entries | Confirmed player; default key `C9252A08`. |
| Nicole | `nichole_as_harry`, `nichole_AS_HARRY`, and related scene data | Confirmed player appearance; key `7BBEDDE3`. |
| Native | Known Native Outfit cheat resource | Confirmed player appearance; key `182A7689`. The `NativePlayer` bundle is now tied to this resource through the matching key and index rows. |
| McCallister | Dead-body/head textures | Candidate assets only; no player model, skeleton, or bundle mapping found. |
| Micah | No exact matching PC archive or project resource entry found | No PC evidence. |
| Mole | `themole` model/character entries and `TheMoleAnimThrow` | NPC asset evidence only; no player-resource mapping. |
| NativeChief | `chief` character entry uses `Bip02` naming; matching full model/bundle not established. | Skeleton evidence only; no player-resource mapping. |
| NativePlayer | `NativePlayer` bundle maps `NativeAthleteModel` / `nativeathletemodel`; full model and character entries are present. | Confirmed Native Athlete appearance: its 40 named bones match Harry exactly and in order; the model key is `182A7689`, and its bundle key is `2BD64B1F`. The second lookup refresh semantics remain unknown. |
| Pusca | `pusca` model/LOD entries, character entries, and animations | NPC/cutscene asset evidence only; no player-resource mapping. |
| RenegadeNative | `renegadenative` model/LOD and character entries | Candidate assets only; no player-resource mapping. |
| Shaman | `ShamanModel`, character entry, LODs, and animations | NPC asset evidence only; no player-resource mapping. |
| SnowBowler | Challenge head, textures/book art, and sound entries | No full character model or skeleton identified. |
| Spinja | `spinjamodel`, LODs, character entry, and animations | NPC asset evidence only; no player-resource mapping. |
| StClaire | Scene models, explosion dataset/animation, and body/head textures | Scene/cutscene evidence only. The collection's external rig file is not proof of a PC runtime player resource. |
| Bittenbinder | Scene and animation entries | Scene/cutscene evidence only; no player model/skeleton mapping. |
| BushNative | No matching PC archive or project resource entry found | No PC evidence. |
| Explorers | No exact plural-name match. Separate `ExplorerModel` and numbered Explorer entries exist. | No mapping from those entries to a playable player resource. |
| Graham | No exact matching PC archive or project resource entry found | No PC evidence. |
| Henchman | `henchmanmodel`, LODs, character entry, and animations | NPC asset evidence only; no player-resource mapping. |
| Leech | `leechmodel`, LODs, character entry, and animations | NPC asset evidence only; no player-resource mapping. |

The four confirmed appearances remain Harry, Nicole, Native Athlete (the existing Native Outfit cheat), and Old School Harry (key `BF8D2C68`). For other candidates, the next useful evidence is both player-side lookups, followed by skeleton/animation compatibility. Do not add unverified names to the live selector or write candidate resource values into the game. Any eventual experiment should use the disposable installation and a reversible, single-candidate test.

Archive names and sizes came from Gizmo's ARC listing against the disposable PC installation. Semantic classifications above remain conservative: archive presence alone cannot distinguish every NPC, cutscene, and player bundle role.

### Nicole clothing-state variants

The user reports that Nicole (spelled `Nichole` in many PC asset names) has six models with different clothing states. The installed PC inventory supports six apparent clothing-state model entries in `models.arc`: `nichole`, `nichole_stage2`, `nichole_stage3`, `nicole_stage5`, `nichole_stage6`, and `nichole_snowgear`. Related texture entries include `nicholebody`, `nicholebody_stage3`, `nicholebody_stage5`, `nicholebody_stage6`, `nicholebody_snow`, `nicholehead`, and `nicholehead_snow`; `datasets.arc` also contains a `NicholePlayer` bundle.

These names support six clothing-state candidates, but the current dataset parser has not linked each model to its exact texture set or established that all six are accepted by the player resource path. Keep the cheat-selected `nichole_as_harry` (key `7BBEDDE3`) distinct from these six entries. `nicholewchutemodel` is an additional parachute-specific model and is not counted among the six clothing states. This extends Nicole's asset inventory; it does not add five new verified live player choices.


## Rig comparison update (2026-10-14)

The focused full-quality rig comparison and candidate-by-candidate findings are recorded in [RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md). Harry, `nichole_as_harry`, `nativeathletemodel`, and three Harry appearance variants share the same 40 named bones in the same order; other measured NPC rigs share only 33–35 of those 40 names. Native Athlete is confirmed as the existing Native Outfit resource through the matching runtime key and `NativePlayer` bundle; the second lookup refresh semantics remain unresolved. The six Nicole clothing-state meshes remain separate from the confirmed cheat appearance, and their full model/texture/character mapping is unresolved.