# Restoring the PogoStilt on PC

The current source registers a PogoStilt inventory row under the game's original
`POGOSTILT` key. The texture archive contains `icon_inv_pogostilt` under a separate
asset key; the custom descriptor has no explicit icon-key field, so the native
descriptor-to-icon mapping is not proven. Gizmo now draws the archived Pogo icon as
a fallback over the assigned wheel slot while the inventory wheel is rendering.
Gizmo's Pogo ownership control requests a native grant or removal. Select the stilt
from the wheel while grounded to start riding. Switch away to dismount. After a
forced release, switch away and reselect the stilt to remount. Ownership is tracked
for the running session. Gameplay confirmation of the icon and ride remains pending.

The PC data contains the Leech reward scene and the assets for riding a PogoStilt. The retail PC inventory lookup has no entry for the script's `POGOSTILT` key. A playable restoration needs an inventory descriptor and a confirmed way to enter, update, and leave the riding state.

## Retail PC evidence

The local PC ARC index and decoded script bytes in `artifacts/research/game-asset-lookup-20261119/asset-function-lookup.json` identify these resources.

| Archive | Evidence |
| --- | --- |
| `models.arc` | `pogostick` (`658969A8`) and `pogomodeln` (`0C44D679`) |
| `characte.arc` | `pogostick` (19 bones) and `pogostickn` (`9B0E21A9`, 21 bones) |
| `textures.arc`, `shaders.arc` | `icon_inv_pogostilt` (`6F844D20`) and `kh_pogostick` (`9D308DF8`) |
| `animatio.arc` | 31 named riding or stick clips, including `HarryAnimPogoIdleLow` (`98A5FAC7`), `HarryAnimPogoIdleHigh` (`6EB02D72`), `HarryAnimPogoForwardLow` (`544C3714`), and `HarryAnimPogoForwardHigh` (`71A647D1`) |

### Riding clip inventory

The [PC animation catalog](data/animation-index.csv) lists 15 Harry Pogo clips with 76 channels, six stick clips with 19 channels, and ten stick clips with 22 channels. The original helper used four clips, the Harry and stick pairs for `IdleLow` and `IdleHigh`. RC43 adds the four other compatible pairs as optional states, bringing the maximum to 12 clips across both rigs.

| Clips | What the data supports |
| --- | --- |
| `ForwardLow`, `ForwardHigh` | Both have a Harry clip and a stick clip for the mounted rigs. These are the strongest paired candidates for a movement animation. |
| `Falling`, `Release` | Both have matching rig channel counts for Harry and the mounted stick. Falling is used after an uncontrolled drop; the user clarified that Release is the loss-of-control transition, not a manual dismount. |
| `NUp`, `NDown`, `NDownUp`, `NUpForward`, `NDownForward`, and four `N_H_…_P_…` states | Harry and stick names pair up, but the stick versions have 22 channels and lack a matching rig in the current catalog. `NCompressed` is an additional 22-channel stick clip with no same-name Harry partner. |
| `StiltAnimWalk` | A separate 27-channel clip with no rig match in the catalog. |

The raw PC animation exports in `.task-temp/animation-all` were read using the envelope documented in `AnimationClipReader`. The low Harry idle and forward variants have identical event records by type, resource and tick, ending at tick 112. The high variants also agree, ending at tick 192. All four have 12 type-zero events cycling through `693BDAE5`, `73F3B9AF`, and `9F973414` four times. These resource IDs exactly match the normalized CRCs of the three named PC scripts `pogoharryup`, `pogoharryalmostdown`, and `pogoharrydown`. Each script contains one `SendEvent(resource, resource)` call to Harry (`780BF795`) with its own event key (`B64D3450`, `68A4BA72`, `41977EE0`, respectively). Thus the authored clip data marks four repeated **up → almost-down → down** phases, not merely generic animation markers. The stick clips carry no matching event table, so their native frame count and visible contact phase still need checking before pairing them in gameplay.

The current helper checks each asset key and native frame count before adding a clip to the controller. The R00B snapshot shows that `0x61CAD0` looks up slots by index and `0x61DBF0` converts normalized progress to the actual clip frame count. Forward bounces use the same authored frame index on both controllers and select from ground state 8 (`walkrun`), preserving that choice through the bounce. On an uncontrolled transition into native state 11 (`falling`), the paired Release clips play first, then Falling continues. A deliberate Gizmo Dismount cleans up immediately and does not play Release. This state mapping follows the user's clarification that Release is when Harry loses control of the PogoStilt; it still needs gameplay confirmation. Both optional controllers must load successfully for either clip to run.
| `samples.arc`, `sounds.arc` | Nine PogoStick samples and five named sound events |

The asset indexes resolve those audio references more precisely. All nine `PogoStick_1` through `PogoStick_9` samples are assigned to five `sounds.arc` cue resources: `HarryAnimPogoIdleLow_1` (three `PogoStick_1` entries), `HarryAnimPogoIdleLow_2` (`PogoStick_6` and `_7`), `HarryAnimPogoIdleLow_3` (`PogoStick_2` through `_5`), `HarryAnimPogoIdleHigh_1` (three `_8` entries), and `HarryAnimPogoForwardHigh_1` (three `_9` entries). These audio cue IDs are distinct from the three `pogoharry*` script IDs stored in the rider animation events; the static indexes do not yet establish which Pogo phase plays which sample. No indexed Pogo cue resource currently names `HarryAnimPogoForwardLow`, `HarryAnimPogoRelease`, or `HarryAnimPogoFalling`; absence from this index is not proof that no other sound path exists.

The current native bridge seeks the rider and stick controllers through `0x61DBF0` on render frames and passes `1` in the final byte argument. The R00B function body shows that this byte gates a write of the global render-frame token (`0x91779C`) into controller offset `+0x34`; the function itself contains no audio- or script-event dispatch call. So this argument is a controller frame-cache update, not evidence that authored clip events are being emitted. The helper currently drives its own bounce clocks and does not dispatch the three authored `pogoharry*` events. Restoring those original script-driven phase events is a separate open task: locate the controller's event walker/dispatch route, then decide whether to use it or safely reproduce its three `SendEvent` notifications. Do not add duplicate manual playback: first trace the normal animation-event/audio path and its cue timing, then make one low bounce and one high/forward bounce and check that each authored contact sound fires once at the right phase. This preserves the game's cue selection and variant behavior if a separate native animation-event path can be reused safely.

`m05_getpogo` (`0C32FA74`) contains dialogue for Leech giving Harry the PogoStilt and calls `HarryAddInventoryItem`. Its `6F197892` operand matches the PC engine's normalized CRC for `POGOSTILT`. The nearby `BF39E6F4` operand identifies a Leech cinematic. The M05 dataset contains the script and both keys. Normal gameplay reachability is still open. Three actor scripts, `pogoharryup`, `pogoharryalmostdown`, and `pogoharrydown`, send event keys `B64D3450`, `68A4BA72`, and `41977EE0` to Harry's actor resource `780BF795`. Those events are leads for locating the retail state handlers. The Pogo N rig has 21 bones and some N clips have 22 channels, so the N binding needs its own validation.

The DaveUltra Ghidra function inventory gives the animation-event search a narrower target: `EIAnimLod_StepAnimation`, `EAnimController_AddAnimation`, the controller's normalized-time seek at `0x61DBF0`, and `EventManagerClass` methods around `0x61EBB0–0x61F5A0`. A bounded cross-build decompilation of those labels has since run in an isolated Ghidra 12.2/JDK 25 project. It still has not confirmed an event-dispatch path or sound callback. The GZF's executable fingerprint differs from the installed European PC build, so these results are navigation leads only.

Disassembly of the unpacked retail PC R00B image in `artifacts/research/runtime-r00b-20261005/module.bin` shows the grant wrapper at `0x4E9E00` calling the inventory unlock routine at `0x506170`. The item hash lookup at `0x506ED0` walks nine descriptors of stride `0x1C`, starting at `0x8EEB90`. None of the nine keys is `6F197892`. The literal `pogostilt` still has a reference in the inventory HUD constructor near `0x5C6F39`, where the HUD registers icon `6F844D20`. The same image retains the camera names `EICameraFollowPogo` and `DefaultPogoCamera`. Those are concrete entry points for the remaining research.

An exact little-endian search of that module found the Pogo HUD icon key and two Canteen key occurrences. It found none of the three actor event keys or four sample Harry clip keys listed above. Look for table-driven handlers, string hashing, and asset-bound actions in the next trace.

### Reward and inventory cross-check

The corrected Gizmo script disassembler resolves `HarryAddInventoryItem(6F197892)` at byte `0xD2` of `m05_getpogo`, `HarryRemoveInventoryItem(6F197892)` at `0xBD` of `harry_remove_all`, and `HarryIsInInventory(6F197892)` at `0x82` of `a04-quickclaw movie`. The old disassembler put a second return value on the stack. At `0x4E9E0A` and `0x4E9E19` the retail PC wrapper instead pops the argument and gets the existing output variable from the top of the remaining stack. A rebuild of the index against the installed data confirms all three operands. Canteen's known `E51C8F72` grant remains correct.

`harry_remove_all` enumerates ten distinct item keys. The other nine are all in the retail PC descriptor table. The grant script is present in `datasets.arc:m05` and `datasets.arc:global`, and its ID is indexed in `quickdat.arc:eventqdata`. The map is Bittenbinder's Camp. Asset presence does not establish that Leech can still call this script during regular gameplay.

### Riding animation events

Each of the four Harry riding loops contains twelve event records in `animatio.arc`. Every third event invokes the same script. The offset within each 80-byte record is `+0x44`, which stores an integer timing index. Gizmo now reads that field as an integer. It previously interpreted small values as near-zero floating-point times.

| Harry clips | `pogoharryup` | `pogoharryalmostdown` | `pogoharrydown` | Cycle length in stored indices |
| --- | --- | --- | --- | ---: |
| Idle Low and Forward Low | 12, 40, 68, 96 | 25, 53, 81, 109 | 28, 56, 84, 112 | 28 |
| Idle High and Forward High | 23, 71, 119, 167 | 45, 93, 141, 189 | 48, 96, 144, 192 | 48 |

These records provide the original phase order and cadence for both bounce heights. Conversion to seconds and the gameplay response to each event are still unverified. The release and falling sequences have their own Harry and Pogo clips. The 22-channel PogoStickN clips sampled here have a populated final channel, so dropping a trailing empty row cannot resolve the rig mismatch.

The PC animation catalog also contains distinct low/high **forward** clips for both Harry and the 19-bone PogoStick rig. The native ride hook currently loads only the low/high **idle** pair for each controller and seeks both controllers with one shared clip index and progress value. The catalog associates the forward Harry clips with Harry's 76-channel rig and the forward stick clips with PogoStick's 19-channel rig, so these are real paired movement-clip candidates. Their catalog `durationCandidateSeconds` values differ by asset (Harry low 3.7164702, Harry high 26.75269, stick low 7.634312, stick high 9.387789); these are decoder duration candidates, not verified common playback frame counts. The native hook's existing 113/193 frame guards and shared phase are established for the loaded idle pair only. Harry XYZ telemetry reads the player position field at `+0x320`, but its existing roughly 100 ms polling cadence is not a per-update movement signal and no movement threshold or forward-axis test has been calibrated for the ride. Do not switch to forward clips until their engine frame counts, corresponding phase alignment, and a reliable game-thread movement signal are established; swapping only one controller would break the current contact synchronization. Recommended next step: on a disposable gameplay run, capture per-update player displacement and steering input alongside the active paired clip phase to calibrate a synchronized, hysteretic switch.

### Retail camera and state paths

In the local R00B module, `ECameraManager_CreateCameras` at `0x46BD30` calls the camera factory with type `8C443C85` and name `DefaultPogoCamera`, stores the resulting camera at manager offset `+0x6438`, and passes the current player to its initialization call. The factory branch at `0x46B834` installs vtable `0x871840`. Routines `0x470060` and `0x470EC0` use the default and Pogo camera pointers in opposite order with a 0.5-second transition argument. A scan of the flat module found neither direct relative call/jump references nor absolute pointer references to these two routines. The PC table of 146 Harry state names likewise has no Pogo- or Stilt-named entry. The camera code survives, but the inspected build has no confirmed path that mounts Harry and selects it.

## Other editions

- The local Xbox November 2003 print-preview image contains three XBE headers at disc offsets `0x3BD19000`, `0x3C461000`, and `0x3C960000`. All three section scans found the Pogo name, camera name, icon key, and the positive-control Canteen key. Exact little-endian searches found the Pogo item key only in data after the executable sections. This method can miss operands that the compiler encodes indirectly.
- The extracted GameCube data includes the same Leech reward and Pogo animation assets. Readable GameCube, Wii, and PS2 executable strings retain the Pogo camera names and `pogostilt`. Byte searches on those editions also missed the known Canteen key, so they cannot establish what riding code survives.
- [Hidden Palace's June 23 prototype record](https://hiddenpalace.org/Pitfall:_The_Lost_Expedition_(Jun_23,_2003_prototype)) distinguishes the 2003 build date from the “July 2005” disc label. The local MODE1/2048 image contains a byte-for-byte match for the extracted demo's `SCED_999.99` at image offset `0x7FC1000`. Both ELF copies are 5,845,464 bytes and have SHA-256 `6f03cc8d2f154e0e9c5bcdf32914cb5befb53e938b3c547e3955f4e09add1a19`. Treat the two copies as a single executable for comparison. Credit Hidden Palace and Nex for the disc identification and preservation work.
- The separate extracted `Pitfall Demo` uses `SCUS_972.49` for the launcher. Its menu references the nested `PITFALL/SCED_999.99` ELF, which has a `Pitfall Harry 1.0.6.23-1` string, the Pogo camera name at file offset `5305904`, and `pogostilt` at `5545600`. Its data contains both Pogo rigs, models, clips, and the inventory icon. The demo `LEVELS.ARC` has four gameplay payloads with matching retail PC IDs and CRCs: Mama-Oullo Tower (`a05`), Native Jungle (`a50`), Spinja Lair (`s14`), and Eyes of Doom (`c02`), plus the book background. The broader QuickData catalog has 95 map metadata labels. Only the five archive entries establish local payload presence, and no demo was booted for this scan.
- A MIPS immediate scan of that ELF's executable sections found a Canteen-key candidate at file offset `0x24E00` and a Pogo-icon-key candidate at `0x151BD8`, using a `lui` followed within six instructions by `ori` or `addiu`. The same scan found no Pogo item key, model key, three actor events, or sample idle clip key. Table lookups, computed hashes, and wider instruction sequences remain possible.
- The demo's `SCRIPTS.ARC:a02-exit` contains the PogoStilt key at payload offset `0x236`, next to Canteen and the other item keys. The script has ten repeated calls to its table 7 function 110 and contains a diagnostic about removing Harry's items. The PC table differs, so the call target and runtime behavior remain unverified. The demo also contains all three Pogo actor scripts and at least one riding clip with their event references. Its script archive has no `m05_getpogo` entry and its level archive has no Bittenbinder's Camp payload.

## Inventory and riding path audit

### What a tenth item needs

The retail R00B rows at `0x8EEB90` have a 28-byte stride. The factory is at `+0x00`, its live item object at `+0x04`, the name at `+0x08`, the item key at `+0x0C`, and the key that the unlock routine writes to the save at `+0x18`. The nine rows contain sling, torch, pickaxe, TNT, shield, raft, gas mask, canteen, and grenade. The bytes immediately after row nine belong to other data.

| Verified retail PC path | What the code does |
| --- | --- |
| `0x505B60` and `0x505BE0` | Loop over nine factories to create and destroy the live item objects. |
| `0x506ED0` and `0x506F40` | Look up an item object or descriptor by key. Both bound the search at nine rows and contain separate grenade handling. |
| `0x506FB0` and `0x5062F0` | Insert nine descriptors into the game's list and restore item state through nine live objects. |
| `0x506170` → `0x5076F0` | Resolve the key, unlock the object, register ownership in the save system, and try to assign it to an available quick slot. |
| `0x506690` | Unequip the previous object through its virtual slot `+0x1C`, set the held-item pointers, then save the held descriptor's key. |

The PS2 demo ELF also supplies a direct comparison. Initialization at file offset `0xBD630` builds eight 44-byte descriptors for sling, torch, pickaxe, TNT, shield, raft, canteen, and grenade. The routine returns after the grenade record at `0xBDC60`. The Raft descriptor at `0xBDA2C` is followed by Canteen at `0xBDAEC`. Pogo's only confirmed native name reference in this demo is the HUD icon registration around `0x151BCC`. The earlier demo also creates `DefaultPogoCamera` around `0x4C14C`, using the same type key as PC. This independently separates the icon and camera from the missing playable inventory registration.

### What the Raft proves about mounting and dismounting

- Raft factory `0x506C80` allocates an item and invokes `0x566CD0`. The constructor sets vtable `0x8949B0`, loads the model, initializes an embedded animation controller, and binds its character resource. Unlocking a descriptor and constructing a rideable item are separate responsibilities.
- Harry's `weaponintro` state (24, update `0x4CD260`) asks the item for a destination state via its vtable slot `+0x8C` and passes the returned ID to `EIHarry_PerformStateSwitch`. For the Raft that virtual returns 108, `raftintroland`. A separate player update path at `0x4B2769` can ask an item for a state through slot `+0x64`. The Raft can return 110 there.
- The Raft rows are 107 `raftintrofalling`, 108 `raftintroland`, 109 `raftwater`, and 110 `raftland`. The water state checks player conditions, can switch to land, and can clear inventory field `+0x14` via `0x506720` before switching to `weaponexit` (25). The land handler switches back to water when its water condition is set. The inventory also clears held items on removal and during world loading. These are separate cleanup paths a new ride must handle.
- The 146 retail Harry states occupy fixed 48-byte rows. Lookup by name stops at 146, and the indexed accessor at `0x4AF670` simply calculates an address. No Pogo state appears in the table. Assigning a new ID without supplying a consistent state entry can read unrelated data. The surviving Pogo camera transitions are a separate subsystem.

### Restoration sequence

1. On a disposable PC copy, build an isolated Pogo item using the known item key and stock assets. Give it a real object lifetime and ownership record. Keep the experiment outside the fixed nine-row table until all create, lookup, save/load, removal, and UI paths can participate consistently.
2. Prove one entry and one exit with the base 19-bone Pogo model and corresponding clips. Mount on a stable gameplay surface, bind Harry and the Pogo model, and select the Pogo camera. Dismount restores the normal player state, stock camera, and item visibility. Trigger the same cleanup on damage, forced exit, or level unload as appropriate.
3. Add separate low and high bounce behavior using the recovered animation events as phase markers. The callbacks, jump impulse and ground-contact logic, steering, collision behavior, and asset synchronization still need implementation or equivalent original code. A plain model grant or the camera toggle alone does not supply those behaviors.
4. Verify mounting, landing on a slope, repeated bounce, switching items, damage, and a level transition before enabling inventory persistence. Keep the 21-bone/22-channel N variant separate until its extra track is understood.

This audit is based on the unpacked PC R00B module, the local PS2 demo ELF, the PC archive bytes, and the function names from DaveUltra's Ghidra database. No game process was started and no executable or archive was modified.

## RC20 ride prototype

**Game → Cheats → PogoStilt (prototype)** requests a mount in a supported PC session. The helper waits for Harry to be on the ground with the active item put away. It opens the original `658969A8` model and 19-bone rig using the game's resource managers. The game draws the model through its skinned item rendering path at Harry's physical transform.

The grounded byte at `+0x118` and jump request at `+0xBB4` are read by the stock state machine near `0x4B27BE`. RC20 requests a normal jump when grounded and leaves steering, collision, and landing with Pitfall. It hooks the existing player-state update call at `0x4B2D3D` and the held-item render call at `0x4B437B` after checking their bytes. Dismount releases the separately owned model and rig. A change of world, player, or supported gameplay state cancels the ride.

This first pass uses the normal player animation and camera, with a session-only mount control. The original rider animations, distinct bounce heights, quick-slot integration, and save-backed ownership remain open. A build only validates compilation. Actual model alignment, repeat bounces, steering, and dismount need gameplay verification.

### Timed bounce candidate

The previous RC21 disposable run confirmed repeated stock lifts from approximately Z 32.90 to 34.94 and a return to status Off after dismount. RC22 added the paired rider clip. The user's RC22 run confirmed mounting and dismounting and identified the low rider alignment, fixed-height hops, and a ledge grab during a ride.

The timed candidate buffers the bound Jump press up to 120 ms before contact and through 180 ms of compression. The wider window gives roughly two extra frames on each side at 60 FPS; an untimed hop still happens and loses one height tier. A successful press increases the next bounce by one of four tiers. An untimed bounce drops one tier. The stock state machine still manages movement and landing. A scoped hook at the jump initializer call `0x4D13FB` scales its native height parameter linearly from 1.0× at tier 0 to 4.0× at tier 4 (`1.0 + 0.75 × tier`) while it derives the actor's motion; the original parameter is restored as the call returns. This is a 4× input-parameter target, not a measured ratio of peak jump height. The existing observation of Z 32.90→34.94 does not include a same-session normal-jump comparison, and actual peak height and stability at the new maximum remain unverified until gameplay. Five stock call sites to the ledge probe at `0x4B7D10` are skipped for the mounted Harry only. The mapped input at actor `+0xBB4` is captured from action 14's press bit, avoiding repeated credit from holding Jump and native double-jump input while mounted.

### Original intended control from the developer interview

Richard Ham's answer to Mallory's PogoStilt question says the stick was originally intended to cross lava barriers. The control concept was analog up/down tilt: Harry would hunker as the stick tilted down and thrust as it tilted up. Precise timing was optional for basic movement; better timing yielded larger, longer bounces. Poor timing triggered a deliberately awkward, low-control animation. Ham says: “you didn’t need to do it with perfect timing to move, if you did, you’d get bigger and longer bounces.” The mechanic was later removed because that low-timing behavior felt inconsistent with the rest of the equipment; sprinting fast enough across lava replaced it.

Source: `<local-path>`, answer screenshot embedded as `word/media/image5.png` with continuation `word/media/image8.png`, directly after Mallory's PogoStilt question. This copy does not retain a reliable Word page number. The screenshot is the designer's recollection of the intended mechanic, not proof that the retail PC executable implements it. Gizmo's current build uses a timed Jump input rather than analog stick tilt; the current timing adjustment broadens the window while preserving ordinary hops when the press is missed.
### Original game design document: Stilts

The document you meant is <local-path> Its contents list the Stilts section on page 22. The description is of two retractable, spring-loaded steel rods, held at Harry's feet to cross hazards such as piranha water and lava. Its control text says to push up and release on the left or right stick to move that leg, then notes: “Timing between both sticks gets Harry to walk smoothly.” It does not specify jump buttons, bounce compression, or height tiers.

This is more direct game-design evidence for a leg-by-leg walking mechanic than the later interview recollection of tilt-controlled boosts. The two sources disagree on the central movement loop: one specifies alternating stilt steps; the interview recalls optional timing for bigger bounces. Gizmo's current timed-jump behavior follows the user's requested playable interpretation and the interview lead; it is not established by this design document. Keep the source distinction visible when choosing the next control model. The document presents a design proposal, not proof of the final retail PC behavior.
The stick and rider share a contact-relative animation phase. Tiers 0–1 use the original 113-frame low clips and tiers 2–4 use the 193-frame high clips when both assets load. Offline sampling of the four idle clips against their stock rigs places Harry's toe midpoint roughly two units below the PogoStilt pad midpoint across sampled phases, motivating the initial 2.05-unit relative rider lift. Final visual alignment and height still require gameplay verification.

### Rider alignment, camera, and controls

- The RC24 player screenshot shows Harry's feet below the pad height. In the retail R00B module, the stock character renderer prepares the pose at `0x60FAA3` before drawing the model at `0x60FC02`. The pose function at `0x61A970` reuses the controller's pose if the frame token matches. Applying a new transform only at the draw call therefore misses the stock fallback pose. The helper now applies the rider lift at pose preparation and refreshes a pose already cached earlier in the frame. Harry's gameplay position and collision still use the retail jump path.
- The game camera manager's input at `+0x5D70` is the current camera and `+0x5E1C` is the requested camera during a transition. This follows from disassembly of `0x647730` and `0x6478A0`. The helper selects the retail Pogo follow camera via `0x470060` when the normal follow camera is active. It returns to normal via `0x470EC0` when dismounting if the ride still owns the camera. Both retail wrappers return with one 32-bit stack argument.
- `EIHarry_UpdateInput` builds attack, crouch and other action latches before the movement state update. The attack edge at `+0xBDC` feeds the state switch at `0x4B27B0`. The ride suppresses attack, crouch, look and item action latches before the stock state update. Steering and timed Jump remain active. The five bridged ledge probes still refuse a grab while mounted.
- **Current source status (2026-11-24):** PogoStilt has a separate session ownership row, native item descriptor, and selector-append path. Add/remove use the game inventory API; selecting the native row mounts it, and the HUD icon resolves through the original POGOSTILT resource key. The Pogo descriptor's `owned` flag is now set before the native Add call and before selector append, matching the Magic Crystal descriptor lifecycle; it is cleared on failed grant, destruction, and confirmed removal. The current source opens the native selector if an owned PogoStilt or Magic Crystal lacks one of the four quick slots, and verifies all six inventory pointers before confirming Pogo removal. Wheel icon visibility and full-slot behavior remain unverified in a build.

### Smooth follow and synchronized bounce

- The RC25 game log reports that Harry's riding clips loaded. The retail R00B renderer also queues a second draw path when flags include bit `0x4`. That callback at `0x60FCF0` draws through `0x60FD34` using Harry's original controller, bypassing RC25's direct-draw substitution. Both draw paths now bind the riding controller. Harry and the stilt use one sampled low or high pair and one shared animation index per render frame. Mounting requires both authored pairs.
- In the R00B image, `EICameraFollowPogo` vtable slot `+0x184` calls `0x45B060`. It copies the actor tracking point to the camera at `+0x18C`. The next two virtual calls consume that point immediately. The mounted camera target hook then applies two cascaded filters using `dt / (65 ms + dt)` before the game calculates follow position and collision; it resets after a gap over 250 ms or a target discontinuity over 12 units. A specific captured bounce-camera shake report or trace is not in the repository. Since the current source already smooths its target, tuning or bypassing the stock follow/collision solver without a reproducible trace would be speculative. Recommended next step: record the raw actor target, filtered target, final eye/aim, frame time, and collision changes during a repeatable bounce before adjusting either filter.
- The RC26 player screenshot shows Harry framed near the top of the viewport. The camera target now includes the same vertical offset used to render Harry while mounted. The existing easing applies to the raised target.
- The player also reported that Harry's boots and hands were offset from the stilt itself. Sampling the installed low and high clip pairs against their respective rigs found that the contact offsets varied across each bounce. The native helper now measures the posed toe and footrest centers and the posed hand and grip centers in world space through `0x61E410`. It shifts Harry toward both pairs, weighting the footrests more heavily. The camera follows the resulting vertical offset with its existing easing.
- The camera now follows the physical root plus the posed midpoint of Harry's pelvis and neck. It eases this height through two stages and uses the result for the final vertical aim at `0x45B30C`. The game still chooses the eye position and handles collisions.
- The current repository notes do not contain a specific captured report or measurement of bounce-camera shake. The helper already applies a two-stage camera-height filter; without a reproducible trace distinguishing target jitter from camera collision/follow behavior, changing its constants or bypassing the stock solver would be speculative.
- In the R00B module, `0x4BC100` recognizes collision material `HOTCOAL` (`BD7A7B03`) and writes Harry's exposure timer at `+0x16A4`. The mounted update clears that timer before `0x4B2645` can dispatch `HotCoalBurn` and its damage. The same material key occurs in the installed Eyes of Doom (`c02`), Flooded Courtyard (`b03`), and Beta Volcano (`0-justin`) datasets. This guards that native heat path. The separate scripted damage and death paths have no mount exemption.

Function and type naming references include DaveUltra's shared PC Ghidra database and [DaveUltra's PTLE source](https://github.com/DaveUltra/ptle). The binary addresses above were read from the local PC image. The disc and ARC findings come from the local copies under the Pitfall collection.

## Future demo content package

G86-114 tracks one optional package for levels, alternate level versions, and related assets missing from retail PC. Inventory each disc's actual payloads and record build provenance. Compare candidate levels with retail by content and dependencies, including scripts, collision, textures, models, audio, and animations. Keep metadata-only entries as leads. Validate the converted content on a disposable PC install before packaging.

### RC192 follow-up: bounce phase continuity

The runtime previously restarted the paired clips at frame zero after each bounce. The decoded low/high paired clips contain four event cycles over 112/192 frames. The source now advances the shared rider/stilt phase through the four cycles on confirmed takeoff. This is a source-level continuity correction; alignment, timing and movement still need a live Pogo ride check.
