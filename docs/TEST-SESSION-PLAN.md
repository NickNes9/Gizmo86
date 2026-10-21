# Runtime test session plan

Updated 2026-10-21. Put each result beside its check. The live item test used the already-running disposable game through the CLI; no desktop input was sent.

State key: 🟢 accepted in the stated scope; 🔵 implemented, needs in-app acceptance; 🟡 partial or further testing needed; 🔴 currently failing; ⚪ not tested.

## Latest follow-up results — 2026-10-21

| Check | State | User result and remaining acceptance |
|---|---|---|
| Bink editing-master export | 🟢 | User checked the exported files and reports they are fine. This accepts extraction/export only. |
| Bink video preview inside Gizmo | 🟢 | User confirms the Bink videos play in Gizmo. The in-app preview is accepted separately from the already-accepted exports. |
| FBX rig, skin and mesh | 🔴 | User reports rigs work and most looks okay, but some meshes are broken into parts and bones display differently from the mesh/rig logic. Resolve the remaining mesh and bone-display issues. |
| Sound, rig and animation previews | 🟢 | User confirms sounds play and rigs/animations preview in Model view. The standalone asset locations are not clear yet. |
| Script/data decoding | 🟡 | Scripts are readable, but currently look like low-level VM/memory operations rather than source-like if/then logic. Shader, particle and other unknown fields remain outside this result. |
| Keyboard/gamepad bindings | 🔵 | Sparse JSON patches update labeled slots through Gizmo's existing capture/apply/rollback path, and `control status` reports labeled values for backup. Needs one harmless keyboard and one connected-controller response check plus restore/persistence acceptance. |
| StClair face transfer | 🟡 | Seems to work; user requests further testing. |
| Item Add/Remove | 🟢 | User confirms Add/Remove works. |
| Switching beyond four items / Stink Bomb access | 🟡 | Source audit confirms the game has four quick slots; an owned item with `OWNED_NO_SLOT` is not assigned to the wheel. The current save has not reached the published item-switch unlock, so the report is consistent with a progression gate but is not yet a runtime confirmation. Stink Bombs are separate; their ownership/grant path is still unknown. |
| Native-style gameplay hints | 🔴 | Must match the game's native prompt look and position. |
| Session B runtime pass | ⚪ | Continue remaining checks during runtime and record each result beside its check. |

## Preflight — latest prepared candidate

- 🟢 The local Gizmo release candidate is staged at `D:/AI/Projects/Gizmo86/artifacts/publish/Gizmo86/win-x64/Gizmo86.exe`; its packaged helper hash matches the new inventory-capable native build.
- 🟢 CLI commands targeted PID 46580 at `D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe`; all eight inventory ownership flags read back as owned after the grants.
- 🟢 Prepared display settings: 1280×720, Windowed, Fit scaling, intro skip on, widescreen HUD on, FPS counter off.
- 🟢 StClair is selected at 100% motion; Bottomless Canteen, Hyperpunch, Stink Bombs, Pitfall 1 and Pitfall 2 are off.
- ⚪ Recheck process state before the next run. Use CLI only, avoid starting another Gizmo instance, and verify helper ownership before changing it.
- ⚪ Prepare read-only before/after item memory capture. Ownership bytes are for diagnosis; the new Add/Remove path calls Pitfall routines instead of writing those bytes.

## Session B — consolidated single-launch run (inventory checks resumed; FPS parked)

The earlier live pass verified the top-left FPS counter and captured the camera-dependent 15 / 54 / 15 FPS result. The user asked to defer that investigation. On 2026-10-21 the already-running disposable game was used for CLI inventory grants; wheel use, removal, and persistence remain open. Continue other runtime checks in [Session B one-launch run sheet](SESSION-B-ONE-LAUNCH.md), targeting the disposable install and keeping one Pitfall process.

## Session A — completed results (2026-10-20)

| Check | State | Result / user observation |
|---|---|---|
| A1 controls and baseline | 🟢 | Existing controls and baseline passed. Keyboard-binding editor was not changed or accepted. |
| A2.1 Harry / Nicole / Micah / StClair reference choices | 🟢 | All tested reference choices passed. |
| A2.2 Leech and Mole proportions | 🔴 | Hands wrong and feet penetrated the ground. |
| A2.2 Bittenbinder / Native Chief / Pusca / Explorers | 🔴 | Shoulders wrong. |
| A2.2 Graham / Pilot | 🔴 | Model totally broken, though feet contacted the ground. |
| A2.3 Native Villager / Shaman / Spinja / masked Native variants | 🔴 | Group reported broken; exact Native names and individual outcomes were not identified. Shaman looked somewhat better after an area change, but was not fixed. |
| A2.4 character persistence through menu/load | 🟢 | Selected character persisted after returning to the menu and loading again; model name was not recorded. |
| A3 health/canteen current and maximum refresh | 🟢 | 9/10 health and 4/10 canteen live-refresh check passed. |
| A4 Bottomless Canteen | 🟢 | Works. |
| A4 Stink Bombs | 🔴 | No effect via Gizmo toggle or manual game code, even though the cheat flag reached 1. Whether owning/equipping the item is required remains untested. |
| A4 Hyperpunch | 🟢 | Latest test: the Gizmo toggle works. |
| A4 Pitfall 1 and Pitfall 2 | 🟢 | Both work. |
| A4 Slow / Super Slow / Fast Motion | 🟢 | All changed movement as expected after a level reload. |
| A4 Normal speed | 🟢 | Multiplier initially remained 1.5; restoring 1.0 returned movement to normal. |
| A4 custom speed 400%–700% | 🟢 | 400% felt about four times faster; user reports 700% is the practical top before inversion. |
| A4 speed above 700% | 🔴 | Harry runs inverted; values above 700% are unsafe. |
| A4 item flag controls | 🔴 | Gizmo reads/sets candidate flags, but items remain unavailable in-game; this is not a working inventory grant. |
| A4 other exposed actions | ⚪ | No result reported; each remains unaccepted until tested. |
| FPS overlay | 🟡 | A later isolated candidate run displayed top-left and tracked 15 / 54 / 15 FPS across lagging/smooth/lagging views without crashing. Pause and an area transition remain unverified; keep disabled by default until those checks pass. |

## Runtime checks — player shadow and item grant capture

Test the shadow path and all decoded inventory grants without repeating the roster sweep. Stay in the same gameplay process/save as far as progression allows. Keep a result on every row.

### C1. Player shadow

| Check | State | Result |
|---|---|---|
| Active player's shadow uses the selected character with Pitfall's shadow texture / flattening treatment | ⚪ | Pending; record appearance and helper trace. The earlier Harry→Nicole run did not capture the intended shadow path and is not a result. |

### C2. Game-owned item Add/Remove controls

Current result: 🟢 The user confirms the Add/Remove controls work. The live CLI route read back all eight ownership flags; Canteen was user-added, Sling/Torch/Shield filled quick-slot masks 2/4/8, and Gas Mask/Raft/Pickaxes/TNT were owned without a slot after the four slots filled. The user now reports that the remaining items cannot be accessed or swapped after four. The basic Add/Remove path is accepted; wheel selection and the progression gate remain separate checks.

Item-switching research (2026-10-21): the user reports that after four items the remaining items cannot be accessed or swapped. It is not yet confirmed whether this test save has completed either published unlock route. The older Speedrun.com guide describes the gate as Pickaxes at Mountain Overlook or Gas Mask at Renegade Headquarters; the PC guide describes holding Toggle Item with an item direction. Two decoded PC scripts, s58_exit and s58_raftdone, call HarryUnBlockAction("items"), confirming a script-level item-action gate but not its unlock criteria or mask. Treat the reported failure as unresolved until tested after a confirmed route. See U06 research (RUNTIME-U06-INVENTORY.md) and the asset-function lookup (ASSET-FUNCTION-LOOKUP.md).


| Check | State | Result |
|---|---|---|
| Canteen select/use/removal | 🟡 | Basic Add/Remove is accepted. Added by user; final read confirms owned. Quick-slot mask was not captured. Select/use, then remove while selected and verify it leaves the wheel. |
| Sling select/use/removal | 🟡 | Basic Add/Remove is accepted. Add returned `APPLIED`, mask 2. Select/use, then remove while selected and verify it leaves the wheel. |
| Torch select/use/removal | 🟡 | Basic Add/Remove is accepted. Add returned `APPLIED`, mask 4. Select/use, then remove while selected and verify it leaves the wheel. |
| Shield select/use/removal | 🟡 | Basic Add/Remove is accepted. Add returned `APPLIED`, mask 8. Equip/use if available in this area; remove and inspect wheel. |
| Gas Mask assignment/use/removal | 🟡 | Basic Add/Remove is accepted. Owned readback passed; add returned `OWNED_NO_SLOT`, mask 0. Assign through the game UI if possible, test use, then remove. |
| Raft assignment/use/removal | 🟡 | Basic Add/Remove is accepted. Owned readback passed; add returned `OWNED_NO_SLOT`, mask 0. Inspect assignment/removal; use only where water interaction is valid. |
| Pickaxes assignment/use/removal | 🟡 | Basic Add/Remove is accepted. Owned readback passed; add returned `OWNED_NO_SLOT`, mask 0. Inspect assignment/removal and a relevant interaction if available. |
| TNT assignment/use/removal | 🟡 | Basic Add/Remove is accepted. Owned readback passed; add returned `OWNED_NO_SLOT`, mask 0. Inspect assignment/removal; use only where safe and relevant. |
| Four-slot capacity behavior | 🟢 | Canteen/Sling/Torch/Shield occupied the four slots; the other four grants reported owned with no slot. User confirms Add/Remove works, but cannot access or swap the remaining items after four. |
| Inventory HUD position after item action | ⚪ | During an item grant and after opening the switch menu, capture gizmo86-d3d9.log with hud_position=modern. Identify whether the panel is the quick-slot HudInventory group or a separate overlay before changing positioning. |
| Item-switching progression gate | 🟡 | User cannot access/swap beyond four items. Confirm whether either the Pickaxes route at Mountain Overlook or Gas Mask route at Renegade Headquarters has unlocked switching, then retest on PC. |
| PC item-switch chord after unlock | ⚪ | After a confirmed natural unlock, hold KP8 (Toggle Item) with W/A/S/D. Check menu visibility, assignment, and whether owned-no-slot grants can be selected. |

| Persistence | ⚪ | Pending; after the item sweep, reload the level and change area once; compare inventory and wheel state. |
| Stink Bombs / PogoStilt | ⚪ | Stink Bomb ownership/equipping remains unmapped; test after the Gas Mask/fifth-item route if available. PogoStilt's PC resource/hash is still unknown. |

### C3. Early movement ability availability (first battle)

The user reports crouch and dash/run are unavailable during the first battle. Capture a baseline before trying these inputs, record each input result, then capture again when an ability first becomes available or its behavior changes. Keep the same save/process and avoid changing area or equipment between paired snapshots. A user-provided global action-bitfield excerpt lists roll bit 0, look behind bit 1, sneak/crouch bit 2, item draw bit 3, dash bit 4, attack bit 5, and jump bit 6, but its platform is unverified and PC correspondence is not established. Treat these as hypotheses only: capture candidate values read-only alongside input results and do not write unknown bits. Identify run/sprint separately rather than assuming it shares Dash's bit.

| Ability | Current observation | Snapshot names / result |
|---|---|---|
| Crouch / sneak | 🔴 User reports unavailable in first battle; PC gate field not identified | `CAN CROUCH - GAME START` snapshot at 21:49:24 only; no paired availability capture or confirmed input result |
| Dash | 🔴 User reports unavailable in first battle; PC gate field not identified | Capture `Before-Dash` / `After-Dash-Available` and record input result |
| Run / sprint | ⚪ Check separately; gate unknown | Capture before/after if it becomes available or changes; identify its gate independently |
| Other gated actions (roll, look behind, attack, jump) | ⚪ Check if blocked in the same section | Record input response and any matching bit change |
### C4. Idol collection and Shaman purchases

Capture a named read-only Memory Watch snapshot immediately before and after each natural idol pickup or Shaman purchase. Keep the same save/process and avoid other pickups or level changes between each pair. Record the idol balance, item-unlock state, purchase cost, inventory/quick-slot changes, notification, and exact event time. For purchases, record which Shaman item became unlocked and whether it was actually usable.

The PC AutoSplitter identifies a pointer chain for the idol count and warns it can vary during cinematics/loads and move after death. It treats a regular idol as +1 and an explorer/golden idol as +5. The close captures below match those increments; later counts include intervening gameplay and do not isolate a purchase. Source: [Pitfall TLE AutoSplitter](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl).

| Event | State | Snapshot names / result |
|---|---|---|
| Regular idol collection | 🟢 | `grab idol` at 21:50:15; count = 1. A later targeted live watch captured 0→1 at 23:53:10.756 after pickup; the HUD was not checked because the game was in a menu. |
| Golden idol collection | 🟢 | `grab gold idol` at 21:50:39; count = 6, +5 from the preceding regular-idol capture |
| Live idol count editor and HUD refresh | 🔴 | Setting 18 changed stored memory but left the HUD stale until spending; buying 10-idol Breakdance later showed 8 after two natural idols. A second offline review found no safe refresh route: `SetHarryIdolCount(int)` and `IncHarryIdolCount()` are VM entries without a verified native address/ABI, LifeMeter refresh is health-only, and HudInventory slot 13 is rendering. Capture a natural pickup and Shaman purchase on the game thread before adding a refresh call; see [idol HUD research](RUNTIME-IDOL-HUD-REFRESH.md). |
| Natural Canteen pickup | 🟢 | `canteen` at 21:54:56; PC ownership flag changed 0→1 |
| Natural Sling pickup | 🟢 | `sling` at 22:05:11; PC ownership flag changed 0→1 |
| Natural Torch pickup | 🟢 | `torch` at 22:11:03; PC ownership flag changed 0→1 |
| Smash Strike purchase and toggle | 🟢 | User reports a 10-idol purchase unlocked the move; its Gizmo toggle now works perfectly |
| Rising Strike purchase and toggle | 🟢 | User reports it unlocked before Sling; its Gizmo toggle now works perfectly |
| Super Sling toggle | ⚪ | Source-mapped at player +0x190C; test the stronger sling action and confirm no idol change |
| Breakdance toggle | ⚪ | Source-mapped at player +0x1914; the 10-idol Shaman purchase and resulting balance of 8 were observed; test the Gizmo toggle |
| Heroic Dash toggle | ⚪ | Source-mapped at player +0x191C; test the handbook move separately from ordinary Dash/Run |
| Heroic Dive toggle | ⚪ | Source-mapped at player +0x1924; test the handbook move |
| Super Harry / Power Gloves toggle | ⚪ | `EIHarry.h` declares a 32-bit `int` at player +0x19B4. The new build reads/writes the full DWORD and recognizes the observed `0xCDCDCD00` off-state pattern; test one live off→on→off transition and confirm pillar-punching. |
| Ordinary Dash / Run gate | 🔴 | User identifies Fast Runner with Dash; separate action-gate check in C3; do not treat the Heroic Dash learned flag as the ordinary movement gate |

#### Mystery Item purchase crash (2026-10-20)

🔴 Windows recorded Pitfall crashing at 22:15:32 with access violation `0xc0000005`. The retained dump shows the game reading address 0 at `0x006D03DF` (`mov edx, [edx]`), with EDX = 0. The handler argument was 37 and nearby code indexes 24-byte records, but the meaning of 37 is unknown. The user's report places the crash immediately after confirming the Shaman Mystery Item with Space, so the purchase is a strong trigger candidate; the dump does not prove which game record was being handled.

The last named snapshot was `torch` at 22:11:03; no snapshot was taken before or after the Mystery Item purchase. Gizmo's last live apply at 22:12:57 had StClair retarget, Hyperpunch, and Stink Bombs selected, which is a confound. Near the crash, each raw watcher scan omitted over 1.3 million changed-cell details, so the logs cannot establish whether the idol cost was deducted. On a repeat, capture immediately before the purchase, after the confirmation prompt, and after the reward/result screen; record the selected character and active cheats.
### C5. Script-grant call sites (if reachable in this save)

The PC script index contains 13 scripts and 21 `HarryAddInventoryItem` call sites. Preserved PC mod source intercepts `0x4E9E51` for that script grant and forwards the item hash through the game's own `CollectItem` routine. The new source candidate maps eight hashes and provides a guarded game-thread Add/Remove path. Capture before/after natural grants to compare script behavior with Gizmo grants, including quick-slot assignment and notifications. Do not use ownership-byte writes as grants.

| Snapshot pair / script event | Add calls | State | Runtime item and result |
|---|---:|---|---|
| a63-nicole_rescued | 1 | ⚪ | Pending |
| m05_getpogo | 1 | ⚪ | Pending |
| a53-cinematic_sling_off | 1 | 🟢 | `sling` snapshot at 22:05:11; PC Sling flag 0→1; no immediate pre-pickup snapshot |
| s57-save leech | 1 | ⚪ | Pending |
| b05_cinematic01_end_script | 1 | ⚪ | Pending |
| a53-end nicole death movie | 1 | ⚪ | Pending |
| c53_cinematic_nicole_gives_ice_picks_end | 1 | ⚪ | Pending |
| s57-raft_get | 1 | ⚪ | Pending |
| m05_cinematic_bittenbinder_gives_sling_end01 | 1 | ⚪ | Pending |
| a03b-get_canteen | 1 | 🟢 | `canteen` snapshot at 21:54:56; PC Canteen flag 0→1; no immediate pre-pickup snapshot |
| b05-meet the chief | 1 | ⚪ | Pending |
| gym | 9 | ⚪ | Pending; record one outcome per call if reachable |
| Natural Torch pickup | ? | 🟢 | `torch` snapshot at 22:11:03; PC Torch flag 0→1; matching script event still unknown |
| Rising Strike / move unlock | ? | ⚪ | User reports Rising Strike was unlocked before Sling; candidate PC field is player +0x1904; no paired memory capture or live toggle test yet |
| s58-cinematic_save_mole_end | 1 | ⚪ | Pending |

### C6. Companion grant behavior and Stink Bomb dependency

| Check | State | Result |
|---|---|---|
| HarrySetQuickItem at naturally triggered grants | ⚪ | Pending; record slot, assigned item, item-wheel and active-selection effects |
| HarryQueueInventoryItem | ⚪ | Pending; record notification separately from ownership |
| HarryIsInInventory compared with visible ownership | ⚪ | Pending; count as verified only if the runtime check can be isolated |
| Stink Bombs after an item grant path exists | ⚪ | Pending; test cheat state → quick-slot/equipped → use, including whether Gas Mask/fifth-item progression matters |

### C7. View-dependent FPS drop

The overlay is enabled in the current isolated candidate. The user compared identical lagging / turned-away / lagging camera views in one process, and CLI CPU/GPU samples were collected. A pass-through helper comparison is still required to isolate the D3D9 shim.

| View | State | Result |
|---|---|---|
| Original lagging angle | 🔴 | Prior sample: GPU 3D 16–22%, one Pitfall thread at 5.0/5.0 seconds. Session B overlay run measured 15 FPS in the lagging view, 54 when turned away, then 15 again. During a 10-second lag-view sample the busiest thread was 48896 and GPU 3D averaged 24.7%. |
| Camera turned away | 🔴 | Session B reached 54 FPS; GPU 3D averaged 34.4%. Pitfall thread 48896 remained the busiest. Gizmo desktop CPU was 0.2 seconds over the 10.1-second sample. Whole-device GPU/CPU saturation is not evident; the same-session 15/54/15 result is view-dependent. A pass-through comparison is still needed to isolate the in-process shim. |

## Separate launch — FPS overlay

| Check | State | Result / user observation |
|---|---|---|
| FPS counter in one isolated launch | 🟢 | Candidate launched once from the disposable install; the counter appeared top-left and tracked 15 / 54 / 15 FPS across camera views. No crash in this run. Pause/transition checks remain pending. |

## Hardware-dependent

| Check | State | Result / user observation |
|---|---|---|
| Gamepad mapping and physical response | ⚪ | Pending until a controller is connected. |
