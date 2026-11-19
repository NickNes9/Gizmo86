# U08 live memory capture: PC cheat flags and character resource selection

Recorded 2026-10-14. This report links the user's successful cheat-entry session to a read-only whole-process capture and static inspection of the same running PC executable.

## Capture provenance

Gizmo Memory Watch session: %LOCALAPPDATA%\Gizmo86\MemoryWatch\20261014-083324-14884-303c3e2dfe6d4d22b99635a82c4bf0b3.

- Process: PID 14884, D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe (installed PC copy).
- Executable SHA-256: 1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F.
- Loaded module base: 0x00400000. Code addresses below are runtime virtual addresses (VA); RVA is VA minus this base.
- One automatic launch baseline plus eleven user-labelled full readable-region snapshots, one after each cheat. The baseline covered 359,591,936 readable bytes; manual snapshots covered about 418-420 MB each. The twelve compressed captures occupy 1,582,025,617 bytes in the local session folder.
- The capture requested query/read process rights only. No game memory or files were written by this analysis.
- User reported all eleven codes were accepted. The snapshots independently show each corresponding persistent flag becoming 01.

The second and third manual labels were transposed. Read them by timestamp and changed flags:

| Saved snapshot label | Actual code just entered |
| --- | --- |
| NATIVE (08:36:32 UTC) | Old School Harry |
| NATIVE ACUTALLY (08:37:22 UTC) | Native Outfit |

The first snapshot labelled NICOLE is Nicole. The remaining labels match the entered codes.

## Confirmed PC cheat state bytes

All addresses are for the executable fingerprint above. Values begin at 00 in the launch snapshot and become 01 when the corresponding cheat is entered.

| Cheat | State VA | Module RVA | Dispatch case VA (not callable) |
| --- | ---: | ---: | ---: |
| Nicole | 0090DA18 | 0050DA18 | 0042DC05 |
| Native Outfit | 0090DA19 | 0050DA19 | 0042DC2D |
| Global Slow Motion | 0090DA1C | 0050DA1C | 0042DC80 |
| Global Super Slow Motion | 0090DA1D | 0050DA1D | 0042DC9E |
| Global Fast Motion | 0090DA1E | 0050DA1E | 0042DCBC |
| Old School Harry | 0090DA1F | 0050DA1F | 0042DC39 |
| Pitfall 1 emulator | 0090DA20 | 0050DA20 | 0042DCE2 |
| Pitfall 2 emulator | 0090DA21 | 0050DA21 | 0042DCEB |
| Stink Bombs | 0090DA22 | 0050DA22 | 0042DCF4 |
| Bottomless Canteen | 0090DA23 | 0050DA23 | 0042DCFD |
| Hyperpunch | 0090DA24 | 0050DA24 | 0042DD06 |

Character setters clear the other two character flags, so Nicole, Native and Old School are exclusive. The three speed setters also clear the competing speed flags. Equipment and emulator flags accumulate. Speed-mode consumers around VA 005096FD-00509751 set the float at VA 008F1E98 to 0.5, approximately 0.3333, or 1.5 for Slow, Super Slow and Fast respectively.

The cheat-entry buffer at VA 0090DA0C and its length at VA 0090DA28 are transient input state, not persistent cheat flags.

Two additional recognized flags were not activated in the original capture: 0090DA1A (setter 0042DC53, dispatch hash AB5C8090) and 0090DA1B (setter 0042DC5F, hash E46A1EA3). Cross-platform cheat references now identify the corresponding adjacent modes as No Gravity Objects and Low Gravity Objects: the GameCube list places these at `0x445D998` and `0x445D99C`, immediately between Native and Slow Motion, matching the PC byte ordering at `0x90DA1A` and `0x90DA1B`. This is a strong mapping lead, not a same-build gameplay confirmation. The PC consumer for the second flag writes `0.5` at offset `+0x50` on an object returned by a lookup, consistent with low object gravity. Gizmo's new selector defaults to Normal, offers Low and No Gravity Objects, writes only these two bytes on a live gravity change, and verifies readback under the exact PC executable hash gate; the PC in-game effect remains to be confirmed.

## How the character cheat selects a resource

Static inspection of the captured engine code shows the character flags choose 32-bit resource lookup keys, not pointers. Three consumer blocks at VA 004785AF, 0047A90D and 0048070E each test the flags. They write the selected key to actor fields +0x2F4 and +0x12C, then call VA 0060F770 with the actor as this and the key as its argument.

| Character selection | Flag VA | Resource lookup key |
| --- | ---: | ---: |
| Nicole | 0090DA18 | 7BBEDDE3 |
| Native Outfit | 0090DA19 | 182A7689 |
| Old School Harry | 0090DA1F | BF8D2C68 |

At VA 0060F770 (RVA 0020F770), the routine stores the key at actor +0x130, calls 0060F4C0, then resolves the key through 00621120 using manager 0091A9B8. It stores the returned resource pointer at actor +0x1B4; when non-null, it copies the dword at resource +0x64 into actor +0x104, then calls 0060F540. This is strong evidence that the cheat selects and loads a character-associated actor resource. The exact resource class and whether every key denotes a model specifically are not proven.

A fourth consumer at VA 004ADB38 writes the selected key to actor +0x130 and +0x12C. With no character cheat active, it obtains default keys through 005E2ED0 and reads configuration fields +0x18 and +0x14; this is the route to identify Harry's normal resource keys without guessing.

There is a second character-associated selection at VA 005EB778. It chooses another key per character, compares it against the current resource, and resolves it through the same lookup method with a different manager at 00921078. The returned pointer is stored at global VA 00910620 (the field at 009105C8+0x58).

| Character selection | Second lookup key |
| --- | ---: |
| Nicole | 971B33A8 |
| Native Outfit | 2BD64B1F |
| Old School Harry | 7DE4897A |

The second manager/resource category is not identified. Calling it an animation, rig or model resource would go beyond the evidence.

## What this says about selectable model replacement

We now have a concrete selection mechanism: a cheat flag chooses a resource key; a manager resolves the key to a resource object; the actor stores that resource and a field derived from it. A Gizmo character selector could eventually choose among validated resource keys instead of requiring cheat entry.

This does not establish that arbitrary model keys can safely replace Harry. Actor classes, skeletons, animations, companion resources and lifecycle timing may need to match. Do not write these keys into a live game or claim arbitrary replacement until a controlled disposable-copy test verifies the complete actor and companion-resource path.

## Remaining test: launch flag timing

The planned Harry-versus-Nicole actor comparison is now captured; the follow-up below resolves the actor and active model resources. The remaining gap is whether the launch-selected byte is cleared by `EPitfall::Init` before gameplay. The Nicole session has an automatic launch baseline and a later gameplay capture after manual code, but no title-screen capture between initialization and manual entry.

In a fresh run with Nicole selected, do not enter its code manually at first. Record a lightweight read-only timeline from launch through the title screen and gameplay: `0090DA18`, singleton state fields `0091062C` and `00910630`, and player pointer `00917034`. Validate the singleton vtable `00888168` at `009105C8`. At gameplay, follow actor `+0x130`, `+0x1B4`, and the resource name. A transition away from zero at `00910630` is a candidate post-`Init` readiness signal, but confirm it in a live timeline before using it as a production gate.

## Evidence limits

- These captures use one installed executable fingerprint. Addresses must be rechecked against any other build.
- The original 08:33 session proves cheat flags and static code-to-resource keys but contains title-screen captures only. Later gameplay captures and actor fields are documented in the follow-up section below.
- Snapshot analysis was read-only. No model swap, arbitrary resource substitution, or game asset modification was attempted; the launch service's direct flag write is documented below.

## Follow-up capture: Gizmo launch selection versus manual Nicole entry

Recorded 2026-10-14 from two additional full-process sessions under `artifacts/publish/Gizmo86/win-x64/logs/` (installed PC executable, same SHA-256 and module base listed above).

| Session | Capture | Time (UTC) | Nicole flag `0090DA18` | Readable bytes |
| --- | --- | --- | ---: | ---: |
| `20261014-094347-47456-4fb022d77f664a19b39cfefb363f7ce8` (PID 47456) | Harry gameplay snapshot | 09:44:25 | `00` | 483,381,248 |
| `20261014-094458-33688-c6e9d5a6695c4001adb0e6f7b0b7943b` (PID 33688) | automatic launch baseline | 09:44:59 | `01` | 60,350,464 |
| same Nicole session | user-labelled `nicole` gameplay snapshot | 09:46:30 | `01` | 554,192,896 |

The Nicole flag was already `01` in the automatic baseline, before the user entered the manual code. This confirms Gizmo's launch selection wrote the persistent flag. The user reported that this launch-selected run still showed Harry. After manual Nicole entry, the user reported the game accepted the code and then captured gameplay. Because the flag was already `01`, its value cannot distinguish the manual entry from the earlier direct write. The post-entry snapshot also retains a seven-byte cheat-buffer length at `0090DA28`; this is consistent with input having been registered, but the buffer encoding is not decoded here.

The Nicole actor lookup key `7BBEDDE3` occurs in both gameplay snapshots, including the Harry run, among executable lookup code and shared cache data. Those global matches alone do not identify the active actor. The player actor is resolved below through the community Cheat Engine root. Global `00910620` points to different run-specific heap addresses (`0998C4DC` in Harry, `09A514DC` in Nicole), but both resolve to the same `HarryPlayer` resource key `52BD08B7`; this is not the active player mesh, which is reached through actor `+0x1B4`.

### Interpretation and next discriminating capture

- Gizmo's launch flag write is confirmed in the early baseline, while the user reports the selected run still displayed Harry. `EPitfall::Init` has a concrete later reset of the flag array, so premature timing is the leading explanation, but the reset was not sampled live in this run.
- The gameplay snapshot labelled `nicole` contains the active `nichole_as_harry` player resource. The user-entered code ran the normal cheat dispatcher after the early baseline; because no actor snapshot exists before that manual entry, the captures cannot prove whether the launch flag survived initialization or the manual entry was the decisive change.
- The Nicole dispatcher case writes character flags; the common success path sets notification state. No separate model-refresh operation was found in that case block. Do not call an interior dispatcher block as a function or substitute arbitrary resource keys.
- Follow the lightweight startup timeline above before changing launch timing. Once it confirms the reset/readiness order, verify that applying the selected flag after initialization yields the actor resource shown in the existing Nicole capture.

Provenance: session metadata, `events.jsonl`, and compressed snapshots in the two session folders named above; exact-byte reads at `0090DA00..0090DA43` and `00910618..00910637`; user-reported visible behavior. Snapshot analysis was read-only. The captures are separate processes, and their heap addresses are not stable identifiers.

Static decoding corrects the table's final column: these addresses are case-block entries inside the cheat-hash dispatcher, not standalone functions. For example, `0042DC05` starts with `C6 05 18 DA 90 00 01` (write Nicole flag = 1), clears Native and Old School, then jumps to shared dispatcher code. Do not use a case-block address as a remote-thread start or call it as a function; the dispatcher entry and calling convention remain unidentified. Gizmo's direct write bypasses hash dispatch and its success notification. The game also resets all 13 bytes at `0090DA18..0090DA24` during `EPitfall::Init`, so the early app write may be overwritten before the title screen.

## Gameplay actor and startup-reset trace

The user-provided PC Cheat Engine table roots at executable `+0x517034`, VA `00917034`. In the Harry gameplay snapshot this global contains pointer `04729320`; in the Nicole-labelled gameplay snapshot it contains `047F4320`. Both objects have vtable `0087D300`. The vtable-aligned actor and following field values were read directly from the compressed snapshots:

| Actor field | Harry snapshot | Nicole-labelled snapshot |
| --- | ---: | ---: |
| Actor pointer (root `00917034`) | `04729320` | `047F4320` |
| vtable | `0087D300` | `0087D300` |
| `+0x104` | `3F800000` | `3F800000` |
| `+0x12C` | `780BF795` | `7BBEDDE3` |
| `+0x130` | `C9252A08` | `7BBEDDE3` |
| `+0x1B4` resource pointer | `0997B3F4` | `099EEC9C` |
| `+0x2F4` | `BEF5CB20` | `BEF5CB06` |
| `+0x634` / `+0x638` health values | `5` / `5` | `5` / `5` |

The resource at Harry actor `+0x1B4` has its name pointer at resource `+4`, resolving to ASCII `harrymodel`; its key at `+0x0C` is `C9252A08`, matching actor `+0x130`. Nicole's resource name is ASCII `nichole_as_harry` (the game's spelling); its `+0x0C` key is `7BBEDDE3`, matching both actor `+0x12C` and `+0x130`. Both resource objects use vtable `008A5B4C`, manager `0091A9B8`, and value `3F800000` at `+0x64`, matching actor `+0x104`. This identifies the active player resource in each saved gameplay capture. The `+0x2F4` values differ but are not established as model selectors.

Static code inspection found a concrete reset path: `0042D730` zeroes the 13 consecutive cheat bytes `0090DA18..0090DA24`. The only direct call found in the captured executable is at `005107DB`, inside `EPitfall::Init` at `005107B0`. The function identity is corroborated by its error string at `00887BD0`; initialization sets `[008FB988]=1`, calls the reset, then continues bootstrap and resource loading. Thus Gizmo's write after `WaitForInputIdle` can precede this reset. The 60,350,464-byte Nicole launch baseline is consistent with an early capture. The exact relation between the app's write and the reset has not been observed live.

At the end of `EPitfall::Init`, instructions `00510F97` and `00510FA4` set `this+0x64=0` and `this+0x68=1` immediately before return `00510FB8`. The singleton is `009105C8` with vtable `00888168`, making `0091062C` and `00910630` candidate current/requested state fields. Both automatic baselines contain `0/0`; both gameplay captures contain `0x2C/0x2C`. Global `008FB988` is set before the reset, so it is not a completion marker. A transition away from zero at `00910630` is only a candidate readiness signal until a live timeline confirms it. Separately, the cheat-dispatch success path sets byte `0090DA2D=1` and timer `0090DA30=0`; notification routine `0042DDB0` reads them and resolves `successful_cheat` at `0086DDCC`. This connects the visible message to dispatcher state; no model-loading operation was found in the Nicole case block.

Interpretation: the gameplay capture labeled `nicole` contains the actual `nichole_as_harry` player resource, while the Harry snapshot contains `harrymodel`. The order reported by the user—launch-selected run looked like Harry, followed by manual cheat acceptance and a Nicole-labelled gameplay snapshot—is consistent with startup clearing Gizmo's early flag and the manual code setting it later. Because there is no snapshot after `EPitfall::Init` but before manual code, this causal explanation remains a strong hypothesis rather than a direct observation.

Provenance: the two session folders listed above, exact reads from `00917034`, actor addresses and their resource objects; the user's Cheat Engine table (`exe+517034`, health offsets `+0x638`); and static code bytes from the same executable fingerprint. Snapshot reads were read-only. Vtable uniqueness was checked at aligned heap addresses in each captured process; actor and resource pointers are process-specific and must not be reused in another run.

### Follow-up capture: launcher flag reset proven

A later same-process session captured the game launch baseline, the title menu before manual cheat entry, the title menu after entry, and gameplay. Session `20261014-100630-56464-29d8f249afe64e2d999dc18a3cd05143` (PID 56464) used the same executable SHA-256 and module base (`00400000`). Snapshot reads were read-only.

| Capture | UTC | Nicole flag `0090DA18` | Cheat buffer / length | Success / timer | Lifecycle fields `0091062C/30` | Player root `00917034` |
| --- | --- | ---: | --- | --- | --- | ---: |
| Automatic launch baseline | 10:06:30.881 | `01` | Empty / `0` | `0 / 0` | `0 / 0` | `00000000` |
| `menu` (before code) | 10:06:50.156 | `00` | Empty / `0` | `0 / 0` | `2C / 2C` | `00000000` |
| `code entered` | 10:07:09.481 | `01` | ASCII `luducuu` / `7` | `0 / 0` | `2C / 2C` | `00000000` |
| `ingameasnicole` | 10:07:31.803 | `01` | Empty / `0` | `0 / 0` | `2C / 2C` | `046E3330` |

This confirms the sequence `1 → 0 → 1`: Gizmo's launch flag was present in the initial baseline, had been cleared by the pre-code title-menu capture, and was set again by the accepted manual code. The success-notification fields were already zero at the later snapshot, consistent with the transient message having expired. All other known cheat flags remained zero. The snapshot sequence supports initialization as the reason the early launch write failed; the snapshots do not themselves record the exact instruction that performed the clear. Static decoding still identifies `0042D730`, called within `EPitfall::Init`, as the concrete reset path.

The actor is absent in both title-menu snapshots. In gameplay, root `00917034` points to actor `046E3330` (vtable `0087D300`); actor `+0x130=7BBEDDE3` and `+0x1B4=095BFC3C`. The resource at `095BFC3C` has key `+0x0C=7BBEDDE3` and name `nichole_as_harry`. This confirms the model is instantiated for gameplay after the title-screen flag is set; it is not a live actor swap on the menu.

The paired lifecycle fields `0091062C/00910630` were `0/0` at launch and `2C/2C` in each later capture, including the pre-code menu where the reset flag is zero. Gizmo's launch-cheat service now waits for both fields to hold `2C` across four consecutive 250 ms reads before writing selected flags, then verifies each flag. This is an observed post-initialization readiness condition for the fingerprinted PC build, not a claimed semantic name for either field. On 2026-10-14, the user confirmed that launching through Gizmo with Nicole selected reached gameplay as Nicole. This validates the timing change for Nicole on the tested executable; it does not confirm the other cheat choices or arbitrary model replacement.

### Launch refresh freeze and safe timing restoration (2026-10-15)

The next disposable run froze while transitioning from the main menu into gameplay. The helper log shows initialization and menu rendering, then ends after the live-character bridge moved Nicole's request to a `.processing` file; no result file or successful refresh log was produced. The request body held key `7BBEDDE3`. This points to calling the live actor/resource refresh during level loading, but the exact blocking instruction was not captured. The app launch path now removes that live refresh request and restores the previously successful flag timing: wait for the two lifecycle values to hold `0x2C` across four 250 ms samples, then write and verify the selected flags while the title screen has no player actor. Ordinary game player creation should consume the selected character flag. The exact-build live refresh remains available for deliberate changes after gameplay begins.

Provenance: `artifacts/publish/Gizmo86/win-x64/logs/20261014-100630-56464-29d8f249afe64e2d999dc18a3cd05143/events.jsonl` and its four gzip memory snapshots, exact reads of the addresses shown above, the session's executable fingerprint, and static decoding of the same executable. Process-specific heap addresses must not be reused in another run.

### Guarded live character switch — implementation state, 2026-10-14

A follow-up session captured the same actor pointer (`051D5320`) with Nicole's resource key (`7BBEDDE3`) at local 14:31:08 and Harry's key (`C9252A08`) at local 14:31:41; the actor's `+0x1B4` resource pointer changed while the actor pointer stayed the same. This supports refreshing the resource attached to an existing actor. The snapshots are 33 seconds apart and do not show whether Apply or a location transition caused the change, so they do not establish an immediate switch by themselves. Provenance: `artifacts/publish/Gizmo86/win-x64/logs/20261014-123106-32320-a30cc7ce275545d9a228761a2de8bd16`.

The Cheats page has Apply selected cheats to running Pitfall for a process detected at the selected installation path, including after Gizmo restarts. It is limited to the exact executable SHA-256 above and waits for the observed initialized values before making changes. It reads, applies, and verifies all eleven named cheat bytes; if any write or readback fails, it attempts to restore the prior values. The unknown bytes 0050DA1A and 0050DA1B are untouched.

Before requesting a refresh, Gizmo reads the player root at module RVA `00517034`, validates the actor vtable (`0087D300`), follows actor `+0x1B4`, validates the resource vtable (`008A5B4C`), and reads resource `+0x0C`. It writes and verifies only the three character flag bytes. When the packaged helper is loaded from the selected game folder and its `engine_display=1` bridge is active, Gizmo publishes a one-shot request file. The in-process bridge consumes it on the game's existing keyboard-poll/update path, validates actor and resource memory again, sets the same two actor selection fields used by normal player creation (`+0x2F4` and `+0x12C`), then calls the same internal resource refresh method at VA `0060F770`. That method releases the old resource, resolves the selected key, stores the new resource, copies its render value, and rebuilds model data. The bridge then verifies the resource vtable and key before acknowledging success. No actor or resource pointer is replaced by Gizmo.

The helper accepts the four confirmed cheat characters, the built-in Harry Snow Gear resource, and the hash-gated retarget candidates. Gizmo validates each retargeted archive entry and payload hash before sending a request; the bridge has a matching explicit key allowlist. The built-in Harry Snow Gear entry needs no retarget profile and is shown as a normal character choice. If no actor exists, it leaves the verified character flags selected for the next player creation. If the helper is missing, old, or its engine bridge is disabled, Gizmo reports that immediate refresh is unavailable. The remaining cheat flags use the same guarded apply action and have readback verification; their live gameplay effects still need user/runtime confirmation.

Provenance: flag meanings and resource keys from this document's same-build snapshots/static trace; actor/resource vtables and offsets from the 2026-10-14 gameplay capture above; refresh function and its three normal player-creation callers from static decoding of the matching executable; implementation in `native/d3d9proxy/live_character.h`, `engine_bridge.h`, `src/Gizmo86.Desktop/PcLaunchCheatService.cs`, and `GameSettingsViewModel.cs`. No game process was launched or memory modified while implementing this path.

### Preserve the built-in Nicole choice for outfit swaps — 2026-10-15

The game keeps its supported Nicole appearance through a one-byte selector (`0x50DA18`). Its normal player-creation branches test that flag and resolve the standard `nichole_as_harry` resource (`0x7BBEDDE3`); this path is used when the player is created again. The live helper previously set the Nicole selector only when the requested resource key was exactly `0x7BBEDDE3`. Selecting an experimental Nicole outfit therefore cleared the selector, so the next area load followed the default Harry creation path. That is why the outfit reverted to Harry.

Nicole outfit selections now keep the built-in Nicole selector enabled. The game's normal load path recreates Nicole, then Gizmo's read-only resource monitor sees that the active outfit differs from the saved choice and requests the existing guarded resource refresh. This uses the game's own persistence mechanism for the base character and reapplies only the outfit variant. It has not yet been runtime-verified across an area transition; a brief standard-Nicole appearance may occur while the new area is loading.



### Micah uses the Nicole player-selection path — 2026-10-15

After testing the retargeted choice, the user reported that Micah looked good and requested that it use Nicole's player path. Gizmo now treats Micah resource key `0954D8DF` as a Nicole selection for both launch-time flags and the live helper. The visible resource remains `micay`; this keeps the game's Nicole player-creation selector active so the chosen appearance can be reapplied after player recreation. Confirm persistence through an area transition in-game.

### Stale helper rejected retarget requests — 2026-10-15

The disposable install's `d3d9.dll` and settings matched Gizmo's ownership record. The installed helper came from the earlier 20:26 build, while `live_character.h` had gained the expanded retarget-key allowlist afterward. Its runtime log showed character requests ending as `REJECTED`, leaving the active resource as Harry or standard Nicole. On 2026-10-15 the desktop app and 32-bit helper were rebuilt, and the helper was installed to `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The published helper, installed helper, and updated ownership record now have the same SHA-256; the existing display settings and a byte-for-byte pre-update helper backup were preserved. Live visual confirmation of Nicole outfit and NPC retargets remains pending.
### Follow-up user runtime confirmation

On 2026-10-14, the user confirmed that all four supported character choices can be changed live. They noted a slight visual glitch during some changes that resolves after a moment. This establishes that the helper refresh path works in the tested run; it does not identify the source of the transient visual artifact. The live UI action has since been generalized to all eleven confirmed cheat bytes. Gameplay behavior for the non-character cheats after applying them during an active run remains to be checked.


## Inventory memory leads and next checks

The project research in RUNTIME-U07-CHEATS-CHARACTER-SWAP.md records the parsed PC Cheat Engine table and the user's screenshots. The table labels these module-relative 4-byte values as inventory entries: Canteen +0x4EEC68, Slingshot +0x4EEBA4, Torch +0x4EEBC0, Shield +0x4EEC14, Gas Mask +0x4EEC4C, Raft +0x4EEC30, Pickaxes +0x4EEBDC, and TNT +0x4EEBF8. It also lists Canteen amount/max at offsets +0x78/+0x7C from +0x4EEC58, four item-ring slots under the player root at +0x517034 with offsets [0x0,0x93C], [0x4,0x93C], [0x8,0x93C], [0xC,0x93C], and Item Swap Menu Selection under +0x510580 with offsets 0x13C,0x13C. These table labels do not yet prove ownership semantics or a safe grant operation.

The screenshots separately show candidate item-object pointers and adjacent inventory words for Canteen, Sling/Slingshot, Torch, Shield, Gas Mask, Raft, Pickaxes, and TNT; the paired addresses are 0x10 apart. The Stink Bombs row displays a heap-looking address 0x0405D9B8 with value 0, while the companion pointer list includes 0x8041A318. Idols is shown through a pointer ending at 0x8041BE4C with value 10. The screenshots do not record the process ID, executable fingerprint, or stable pointer chain for these absolute values. The 0x8045D9xx speed/cheat words in another supplied screenshot match the separately documented GameCube Dolphin memory-watch region, so they must not be treated as PC addresses.

Treat the module-relative table entries as the best PC candidates, and the absolute screenshot addresses as unresolved leads. Before adding item checkboxes, capture the exact fingerprinted PC build and compare states before and after acquiring one item at a time. Establish value width, whether the field is ownership or a pointer, whether it belongs to the current player, and whether it persists across an area transition or save/reload. Verify each candidate by readback in the disposable game. Do not confuse ordinary item ownership with the separate Bottomless Canteen and Stink Bomb cheat flags, and do not write to object-pointer fields. Once ownership fields are confirmed, Gizmo can add a separate item selection model that applies them at launch or on live apply.

### Native Athlete resource mapping follow-up (2026-10-14)

The existing Native Outfit cheat flag selects the full-quality `nativeathletemodel` resource. Independent CRC-32 calculations over uppercase ASCII names match the observed player resource key: `NATIVEATHLETEMODEL` → `182A7689`; `NATIVEPLAYER` → `2BD64B1F`. The disposable PC `index.ind` rows corroborate the names and archive ranges: Characters `182A7689` at offset 56,955 (13,858 bytes), Models `182A7689` at offset 45,539,140 (120,678 bytes), and Datasets `2BD64B1F` at offset 153,636,864 (529,241 bytes). The `NativePlayer` dataset references `NativeAthleteModel` and character `nativeathletemodel`. This makes the “Native Athlete” Gizmo label a clearer name for the already-confirmed Native Outfit cheat, not a fifth distinct character choice.

The in-process live bridge refreshes the primary actor appearance resource for key `182A7689`; it does not explicitly refresh the companion lookup associated with `NativePlayer`. The user previously confirmed the Native Outfit live character choice worked, but the companion lookup's manager/type and refresh behavior have not been independently established. Keep the selector mapped to the existing verified flag/key and do not add speculative memory writes.

Provenance: disposable PC copy `D:\Games\Pitfall - TLE - disposable\Game\data\index.ind` and its `characte.arc`, `models.arc`, and `datasets.arc` entries; CRC-32 of uppercase resource names; existing same-build runtime capture and live bridge source. The files and game memory were read only.


## Planned health and canteen amount controls (2026-10-14)

The requested future controls belong on Game Settings > Cheats. The supplied PC Cheat Engine table provides these candidate current/max fields:

| Control | Candidate pointer path | Evidence |
| --- | --- | --- |
| Health current / max | PITFALL The Lost Expedition.exe + 0x517034, offsets 0x638 / 0x634 | The full table labels both as 4-byte values; the earlier small XML labels current health as a byte. Width and semantics conflict. |
| Canteen current / max | PITFALL The Lost Expedition.exe + 0x4EEC58, offsets 0x78 / 0x7C | Table labels only; field width, pointer-chain behavior, and amount semantics have not been independently confirmed. |

The table has no target executable hash, so neither path is yet tied to the fingerprint Gizmo supports. These are research leads, not verified controls. No Cheats UI fields or memory writes have been added. Before implementation, read both pairs from the exact supported PC build during gameplay, verify pointer resolution and value widths, and observe damage/healing and canteen use/refill read-only. Then gate any future write behind the matching build fingerprint and verified readback.

### Live read-only amount capture (2026-10-14, PID 42684)

The table paths resolved in the running disposable PC process (module base `0x00400000`). Read-only `ReadProcessMemory` reads returned:

| Candidate | Module slot | Resolved pointer | Values observed |
| --- | --- | --- | --- |
| Health | `+0x517034` | `0x051E1EC0` | `+0x634 = 5`, `+0x638 = 5` as 32-bit words |
| Canteen | `+0x4EEC58` | `0x0A35E860` | `+0x78 = 3`, `+0x7C = 5` as 32-bit words |

The canteen values match the visible three-of-five gauge. Health was also five at both candidate fields, so this capture cannot tell which field is current versus maximum. The earlier small XML still conflicts on health field width. Process pointers above are session-specific; only the module-relative paths are candidates for reuse.

This disposable executable has SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`, while the then-current cheat writer was fingerprint-gated to `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`. The reads verified that the candidate chains resolved and the canteen values fit the display; they did not authorize writes to this executable. No process memory was changed in that capture. The later supported-build write test and implementation are recorded below.

### Disposable executable equivalence check (2026-10-15)

The supported installed executable (`1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`) and the current disposable executable (`0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`) are both 1,850,880 bytes with matching PE layout and matching `.text` and `.rsrc` sections. A full byte comparison found exactly one difference: file offset `0x13E`, the PE COFF characteristics field. It toggles the Large Address Aware flag: set in the supported executable and cleared in the disposable copy. Therefore, both exact fingerprints are supported by Gizmo's cheat and resource-amount services; no wildcard or relaxed fingerprint check was added. A later runtime-modernization note records the separate address-space implications of this flag.

### Supported-build write and HUD refresh implementation (2026-10-14)

The later test used the supported executable SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F` at module base `0x00400000`, superseding the earlier disposable-only read gate above. The user requested and confirmed health `9/10` and canteen `4/10`; after re-equipping, the visible canteen gauge showed `4/10`, then decreased by one when used. This establishes health current/max as 32-bit words at `+0x638/+0x634` and canteen current/max as 32-bit words at `+0x78/+0x7C` through the two listed module-root pointers. The user also observed health return to `10/10` during the equipment refresh, so the game can adjust health during normal gameplay/UI refresh.

Gizmo now gates writes on the supported executable hash, exact process path, initialized engine state, player vtable, and plausible current/max ranges. It writes and reads back the four values, restoring the previous pair if verification fails. The in-game helper captures the rendered LifeMeter owner and, for an authorized one-shot request, checks vtable slot 67 (`0x5D03D0`), its code bytes, and the game's initialized state before calling the update method on the keyboard-poll thread. This call path is source-backed; direct visible-bar refresh with the new build remains to be confirmed in a live game session.

## 2026-10-20 Session A4 — Stink Bombs and Hyperpunch live trace

During the initial direct-toggle probe, the published Gizmo CLI applied Stink Bombs and Hyperpunch separately after the user loaded the usual gameplay save. Neither had an in-game effect. Both selections were restored off after their tests. No code or game files were changed during this capture.

The read-only Memory Watch session is artifacts/verification/session-a4-cheat-diagnostic/20261020-164832-83640-ce6fb72aa3be4e169ba1b6274c287067/ (PID 83640; executable SHA-256 0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7). Its baseline covered 382,316,544 readable bytes across 574 regions. Forty scans were recorded; each scan stored no more than 5,000 individual change details, so the process-wide trace is truncated and noisy.

The trace directly records the live flag changes:

| Cheat | Flag byte | Recorded containing word | Enable (UTC) | Restore (UTC) |
| --- | ---: | --- | --- | --- |
| Stink Bombs | 0090DA22 | 0090DA20: 00000000 → 00000100 → 00000000 | 16:49:15 | 16:49:44 |
| Hyperpunch | 0090DA24 | 0090DA24: 00000000 → 01000000 → 00000000 | 16:49:49 | 16:50:24 |

This proves Gizmo changed the documented bytes and they remained enabled until the explicit restore. It does not prove the game's intended effect path ran, and the broad trace's detail cap means it cannot prove that no other relevant runtime state changed.

The live writer in PcLaunchCheatService writes these flag bytes directly. Earlier static analysis found that the game’s cheat-hash dispatcher contains case blocks that write the same flags and jump to shared code; those interior blocks are not standalone callable functions. The direct writer therefore bypasses normal code dispatch, but whether the shared path performs any additional side effect for these two cheats remains unknown.

Initial hypothesis: the direct writer may bypass the game normal cheat effect path. The manual-entry results below partially support this for Hyperpunch but do not prove the exact mechanism. Do not invoke interior case blocks remotely or write unverified inventory addresses.

Provenance: user-reported in-game results; the read-only Memory Watch session and its events.jsonl; published CLI apply results; current source in src/Gizmo86.Desktop/PcLaunchCheatService.cs. Memory Watch requested query/read access only; no write access was requested.
### Manual cheat entry and speed-mode follow-up — 2026-10-20

In the same verified game process, normal in-game entry reached a seven-byte buffer and set the corresponding flag. Stink Bombs flag 0090DA22 became 1 at 17:01:41Z, but the user still observed no effect. Hyperpunch flag 0090DA24 became 1 at 17:03:24Z, and the user confirmed Hyperpunch worked. The raw byte-window trace is in artifacts/verification/session-a4-cheat-diagnostic/manual-entry-20261020-170110/events.jsonl; its session manifest confirms the watcher requested only PROCESS_QUERY_INFORMATION and PROCESS_VM_READ for 64 bytes at 0090DA00.

The user tested each Gizmo speed choice through the CLI in the same gameplay session. Slow Motion, Super Slow Motion, and Fast Motion each took effect after a level reload. After selecting None and reloading, the user still observed Fast Motion. A one-value read found 1.5 at 008F1E98, the documented global speed multiplier. Resetting that field to 1.0 returned movement to normal, which the user confirmed.

A temporary 4.0 value at 008F1E98 produced about 4× movement according to the user. It was restored to 1.0, and the user again confirmed normal speed. This verifies 4.0 on this executable only; it does not establish a safe general range or transition policy.

The follow-up used PID 83640 and executable SHA-256 0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7 at module base 00400000. The in-game entry watcher was read-only; the two short multiplier restores were explicit single-field writes with exact preconditions and readback. No game files were changed.

### Speed percentage control candidate — 2026-10-20

The Cheats page and control CLI now accept integer speed percentages from 10% through 700%, with 33%, 50%, 100% (normal), and 150% presets. The verified process-memory writer converts percentage to a float multiplier at module RVA `0x004F1E98`, so 100% writes 1.0 and 400% writes 4.0. Normal selection therefore has an explicit reset path. The slider and numeric entry update the game after a short debounce; saved settings include both the selected mode and percentage.

The basis is the prior user-confirmed 4.0× live observation at `0x008F1E98` on the verified disposable executable (module base `0x00400000`, SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`) and the existing exact-hash write gate. The 400% effect is confirmed; The user reports values above 700% invert Harryâ€™s running; the exact first failing value above 700% is not isolated. The new UI/CLI candidate still needs runtime acceptance.

Next: use the candidate to check Normal after a faster setting, one custom value, and the custom value after a level reload. Then continue with the unresolved Stink Bombs and direct Hyperpunch paths. Do not call interior dispatcher case blocks remotely or write unverified inventory fields.
