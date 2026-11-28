# Developer console, debug actions, and hidden modes

**Status: research only. PC debug action descriptors are confirmed in a preserved module capture; no retail developer-menu activation or visible PC debug menu has been verified.**
This note separates names that appear in the PC engine from features that can actually be opened or used.

## Conclusion

The preserved PC module capture contains stronger developer/debug leads, but none currently prove a supported user-facing console:

1. The preserved PC module capture contains executable initialization of 60 CRC32-name/action-code descriptors. `DEBUG_MENU` is code `0x17`, `DEBUG_PHYSICS` `0x18`, and `SKIP_ALL_INTRO_SCREENS` `0x37`. These are semantic action codes, not keys. A static trace now confirms the descriptors are copied into an action registry; the later input-query path and physical binding remain unresolved. The old 76–135 numbering in [GAME-RUNTIME §12–14](GAME-RUNTIME.md) remains withdrawn.
2. A recovered engine string block contains `d:\tweak.txt` and developer-style variables such as `_slingCameraPitch`, `_slingCameraRadius`, `_slingCameraTilt`, `_maxSneakSpeed`, and `_maxGroundSpeed`. The file is absent from the installed game tree and `D:\tweak.txt` on this machine. The parser, syntax, and activation path remain unknown.
3. The existing PC cheat-code system is real: the user tested the PC keyboard sequences documented in [the cheat catalog](U07-CHEAT-CATALOG.md) and confirmed them. That is evidence of title/game cheat-code handling, not a developer console. The PC-labelled GameFAQs page currently groups Xbox, PS2, and GameCube codes under its Codes section and supplies no distinct PC keyboard sequence.
4. A separate community PC mod, DaveUltra's **CheatLab**, implements a Win32 **Cheat Palette** window with debug and testing controls. This is mod functionality, not a vanilla feature. Its loader's `showConsole=true` option means a Windows log window for real-time diagnostics; it does not enable an in-game command prompt.

## Evidence from the installed PC build

**Installed build fingerprint:** `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe`, 1,850,880 bytes, SHA-256 `1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f` (read-only capture, 2026-10-22).
**Additional static image examined:** `artifacts/research/runtime-r00b-20261005/module.bin`, SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`. It is a preserved module capture with no contemporaneous PID/build manifest; the captured code matches the surviving LAA-patched disposable executable's code section, but the capture is not a fresh measurement of the installed European executable. No game or launcher was started for this static pass.

The engine-name investigation is documented in [RUNTIME-R00B § Shader and admin leads](RUNTIME-R00B.md), [RUNTIME-R00](RUNTIME-R00.md), [RUNTIME-U07](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md), and [GAME-RUNTIME §§12–14](GAME-RUNTIME.md):

- Executable initializer code computes CRC32 hashes for action names and writes 60 name-hash/code descriptor pairs. A separate routine at VA `0x5DEB34` walks the table from `0x90E1B8`, reads each hash/code pair, and passes it to the registry helper at `0x6F3C00` with a registry object at `this+0x24`. This establishes registry insertion for the captured build. It does not establish the later input-query path, a physical binding, or a visible menu.
- The known Harry input-update region at VA `0x4B0950–0x4B1290` polls player actions such as `JUMP` (`0x0E`), `STRIKE` (`0x0D`), and the look/movement actions. It does not poll `DEBUG_MENU` (`0x17`) in that routine. This narrows the search to a separate global/UI input path or an unused descriptor; it does not prove the action is dead.
- DaveUltra's Ghidra database labels a menu base `EUIDDMenu` with `Tick`, `Render`, `Build`, `FindDef`, and `CreateNodes`; the database's embedded executable hash differs from the installed European executable. The R00B captured module also contains code at those same addresses. Direct call sites from the labeled `EUIDDAudioMenu` and `EUIDDMapMenu` constructors reach the base constructor, and its build methods consume a `uiType` and a `uiddDef` to create nodes. This is evidence for a shared menu framework used by ordinary game UI, not evidence that the letters `DD` mean debug or that the developer menu is constructed. No `DEBUG_MENU` call path to a constructed instance has been established.
- A read-only extraction script is staged at `artifacts/research/ghidra/daveultra-ptle-pc/scripts/ExportDaveUltraDebugMenuResearch.java`. The supplied GZF was successfully opened in an isolated project using the repository's bundled Ghidra 12.2/JDK 25, and the targeted menu/input/animation export was generated outside source history. Its cross-build addresses remain analysis anchors, not PC patch points.
- `DEBUG` also appears among recovered all-caps names. As with the other names, its presence alone does not establish a menu or command.
- The tweak-path string occurs beside several tunable-variable names. No tweak file was found at the exact absolute path or under the installed game folder. No supported file format or active parser has been established.
- A corpus-wide keyword sweep of all 3,584 script names and disassemblies found no explicit `debug`, `console`, or `free camera` script. Seven entries containing `cheat` refer to Atari emulator cheat-code handling, console-specific platform dialogue keys, or a “you win, cheater!” message. A function-table scan does find `DrawDebugSphere` and `SetHavokBreakableInvincible`, but those symbols do not establish a user-facing console or general debug UI.
- The engine’s packed on-disk image is not equivalent to its expanded runtime image. Existing function/reference addresses are historical analysis anchors, not portable patch points.

### `EUIDDMenu` framework cross-check — 2026-11-20

The preserved R00B mapped-image disassembly has code at the Ghidra-labeled addresses: base constructor `0x5A65A0`, tick `0x5A6800`, render `0x5A69F0`, build `0x5A6FA0`, definition lookup `0x5A7000`, and node creation `0x5A73C0`. Its direct call sites include the constructors labeled `EUIDDAudioMenu` (`0x59BF10`) and `EUIDDMapMenu` (`0x5A3D00`), each of which calls the base constructor. The base API takes a UI type/definition and creates menu nodes. That structure supports treating `EUIDDMenu` as a shared data-defined UI framework; the exact expansion of `DD` is not established, and these methods are not a verified developer menu.

This cross-check corrects the earlier temptation to read `EUIDDMenu` as “debug menu.” The source module has no contemporaneous process/build manifest and is not a fresh capture of the installed European executable. It establishes that the framework exists in the preserved module, while the `DEBUG_MENU` descriptor's consumer, any developer-menu definition, and a visible activation path remain unknown. Evidence was reproduced with `llvm-objdump` against `artifacts/research/runtime-r00b-20261005/module-analysis.pe`; this is static analysis only.

### PC keyboard hook helper — 2026-11-20

Static inspection of the installed `D:\Games\Pitfall - TLE\Game\Kbhook.dll` (2,560-byte PE32 DLL, dated 2004-09-02) clarifies the OS-level key path. The captured PC startup routine loads `Kbhook.dll`, resolves `MyKeyboardProc` and `SetCurrentHook`, and registers the callback with `SetWindowsHookExA` using hook type 13 (`WH_KEYBOARD_LL`). The DLL exports those two functions and imports `GetAsyncKeyState` and `CallNextHookEx`.

`MyKeyboardProc` suppresses the Windows keys, Alt keys, Ctrl+Escape, and key-up events for Tab and Escape. Other keyboard events are passed to `CallNextHookEx`. The DLL has no debug-menu activation logic or game-action mapping. This is an operating-system hotkey guard, not evidence for how `DEBUG_MENU` is consumed. Separately, a static scan found no direct call to the known input-query helpers with immediate action code `0x17`; state-driven or indirect paths are still possible. This narrows the search but does not prove the registered debug action is unused.

Evidence: `llvm-objdump -p` and bounded disassembly of the installed DLL and preserved R00B module image; no program was run. The R00B module image still lacks a contemporaneous installed-build manifest, so its main-executable addresses remain static leads.

### Xbox prototype debug-menu executable attribution — 2026-11-20

The Nov 16, 2003 prototype image is an XDVDFS disc. Its volume descriptor points to the root directory at image offset `0x84000`; decoding those directory records associates the three embedded XBEs with their exact image offsets and lengths:

| Disc file | Image offset | File size |
| --- | ---: | ---: |
| `default_debug.xbe` | `0x3BD19000` | `0x748000` |
| `default_test.xbe` | `0x3C461000` | `0x4FF000` |
| `default.xbe` | `0x3C960000` | `0x466000` |

All three executable section tables lead to a section containing `DEBUG_MENU`, `DEBUG_PHYSICS`, `Debug Menu Page`, `UFO Mode`, `Depth Complexity`, `Show Beast Names`, and `Harry's Pos`. The `default_test.xbe` section also contains the source-path string `e_debugmenu.cpp` adjacent to the menu-page labels. This establishes that the menu code/data are compiled into all three prototype executables, including the test executable named in the supplied screenshot. The screenshot's `L + R + R3` boot chord is still a reported activation instruction; string and section presence do not prove that chord works on each XBE.

The installed European PC executable contains none of those exact menu labels or action-name strings in the static ASCII/UTF-16 scan. The preserved R00B PC module contains `DEBUG_MENU` and `DEBUG_PHYSICS` only as recovered action names; it lacks the Xbox menu text. This strengthens the platform-separation evidence, but does not prove the PC action is unconsumed: R00B derives semantic action names through CRC32, and the preserved module is not a current capture of the installed executable. No XBE was launched, and no disc or executable was modified.

### Generic UI, controller, and animation-event candidates — 2026-11-20

Gizmo's Graphics page now has a source-only **Toggle Debug Menu (experimental)** button. The v4 live helper arms one press of action `0x17` for eight seconds after receiving the request. It checks the executable fingerprint and the full body of the PC pressed-action query at `0x662EA0` before installing the probe. Only the first matching query during that window receives a true result. All other calls go through the original function. A second click sends a new press for the close check. The status distinguishes a signature refusal, an expired request, and delivery to a game caller. Delivery says nothing about menu visibility. The game's handler, if present, owns both transitions.

The Xbox test executable has a confirmed static action-to-visibility chain. At `0x0EFEF9` it passes `0x17` to the input query at `0x2F9750`. A true result inverts the requested-open byte at `0x51FFE1` and clears three menu navigation fields. The routine then copies the requested byte to the menu object's visibility byte at `0x512060`. The close routine at `0x0EE760` clears both bytes and also sets `0x51FFFB`. This identifies the Xbox open/close behavior and the distinction between the request and actual visibility.

A targeted relative-call scan of the preserved R00B PC image found 51 calls to `0x662EA0`, 18 to `0x662F10`, 41 to `0x6624C0`, and two to `0x6626A0`. None had an immediate `push 0x17` within 16 bytes of the call. The scope excludes indirect calls, arguments passed through other instructions or forwarded dynamically, and callers outside the scanned code range. The exact Xbox menu labels were also absent as ASCII and UTF-16LE. The Xbox sequence is a comparison target, but the PC input handler and visibility state remain unidentified.

Xbox follow-up: the four repeated stores at `0x2FEDEF` through `0x2FEE1C` initialize four page-label objects in a loop-unrolled setup inside the constructor at `0x2FEDC0`. The sole direct call found is at `0x3C8C95`, with `ECX = 0x512060` and an adjacent cleanup registration. The startup callback table contains a pointer to that initializer at `0x4E6090`. This is startup construction rather than the open command. Executable references to the same global at `0x0EE76F` and `0x0EFF7B` write its first byte, with the latter branching on the new value. These are concrete Xbox visibility-path candidates. The preserved PC module lacks the exact page, UFO and source-file labels. That rules out a direct string cross-reference for locating the same code in this PC image, but leaves behavioral matching open.

Read-only cross-reference pass on the Xbox `default_test.xbe` embedded at disc offset `0x3C461000`: `Debug Menu Page` maps to XBE VA `0x4840F4`, referenced by code at `0x2FDE82`. The enclosing callback at `0x2FDE80` is the first entry of a function table at `0x484110`. Five instruction sites at `0x2FDEDC`, `0x2FEDEF`, `0x2FEDFE`, `0x2FEE0D`, and `0x2FEE1C` store that table address. This gives a concrete Xbox page construction path to trace backwards for the input gate. Separately, `Depth Complexity` resolves to a callback and separate table at `0x0EC850` and `0x4BF6D4`. The `DEBUG_MENU` name reference at `0x3B7DF8` is separate from both callback tables. These offsets are Xbox virtual addresses, and neither a connection to the activation action nor a matching retail PC routine has been established by this pass.

The DaveUltra Ghidra function inventory contains a separate generic menu tick (`EUIMenu_Tick`), grid-menu tick (`EUIGridMenu_Tick`), next/previous navigation methods, and several unlabeled `EUIMenu` methods in the same address range. It also contains the `HarryInputController` class and its query/update methods, plus `PTLE_InitializeDirectInput` and `PTLE_InitializeKeyboardHook`. These provide the next bounded static search surface for a global `DEBUG_MENU` consumer: inspect menu tick callers and action-query references, then follow any path that toggles or constructs a menu. The names and addresses come from DaveUltra's separate executable and must not be used as retail-PC patch locations.

The same inventory identifies the original animation path: `EIAnimLod_StepAnimation`, `EAnimController_AddAnimation`, `EAnimController_FUN_0061dbf0` (the normalized-time seek used by the current pogo helper), and the `EventManagerClass` methods around `0x61EBB0–0x61F5A0`. The helper's manual controller seek updates pose/frame-cache data but does not dispatch authored animation events. Those functions are now included in the bounded Ghidra export so the next analysis can determine whether the pogo `up` / `almost-down` / `down` scripts and sound cues can be fired through the native event walker. Their presence in the function index is only a search lead, not proof of the call chain.

The extraction script requests the exact Ghidra labels for the generic menu/input path and animation/event-manager path. The expanded export was generated in an isolated work folder; the original GZF and staged script were left untouched. The inventory contains no symbols named `HarryInputController_Tick`, `GetAction`, or `GetButton`; the script requests the exact `FUN_...` labels that do exist. This advances the cross-build analysis, but no exact-build debug activation binding or authored animation-event dispatch path is established.

### Installed PC UI QuickData label scan — 2026-11-20

The installed PC `quickdat.arc` was read-only exported through the existing built CLI to an isolated research folder. Its `ui` QuickData entry is 292,584 bytes with stored CRC `891542DA`. A bounded UTF-16LE scan found this contiguous text run around byte offset `0x30A7E`:

`Entry 21` through `Entry 27`, `LOST CAVERNS`, `INV DEBUG`, `MAP`, `NOTES`, `QUIT`, `RESTART LEVEL`, `SAVE`, `BESTIARY`, `HEROIC HANDBOOK`, `INVENTORY`, `JOURNAL`, `NATIVE GAMES`, `SHAMAN SHOP`.

This establishes that the installed PC UI data contains the literal label `INV DEBUG`. It is adjacent to ordinary menu labels and is not, by itself, evidence that a debug inventory page is enabled or reachable. The existing QuickData structure map only reports candidate pointer-like values; it does not decode menu definitions or assign meanings to those references. A nearby candidate reference points to the string-table area before the run, but no verified `UIDDMenuDef` record or runtime consumer has yet been linked to `INV DEBUG`. The static PC executable scan also found no `DEBUG_MENU`, `UFO Mode`, or `Depth Complexity` labels. Do not expose an activation chord or present this as a usable developer menu until a definition/consumer and supported-build activation route are established.

The Ghidra export's generic-menu call graph and the PC `ui` label scan now provide separate research leads. They are from different executable/data evidence and are not joined into a verified path. Next, identify the QuickData `UIDDMenuDef` schema/record references around the label, then trace whether a PC action or state can construct that definition. If no reachable definition exists, record `INV DEBUG` as a leftover UI string rather than a feature.

This does not change the conclusion: `DEBUG_MENU` is a registered action descriptor in the preserved PC module, while `INV DEBUG` is a literal in installed PC UI QuickData. The binding between those two facts, a definition/handler, physical input, and visible PC menu remain unverified. Do not expose a guessed hotkey or toggle in Gizmo until an exact-build dispatch path is established.

### Confidence table

| Lead | What the evidence establishes | What remains unknown |
| --- | --- | --- |
| `DEBUG_MENU` | Action descriptor code `0x17`; initialized at `0x90E278` / `0x90E27C` and inserted into the action registry by the loop at `0x5DEB34`; generic UI menu framework is present in the preserved module | Input-query path, physical binding, developer-menu definition/handler, retail runtime behavior |
| `DEBUG_PHYSICS` | Action descriptor code `0x18`; initialized at `0x90E280` / `0x90E284` and inserted into the same action registry | Input-query path, physical binding, visible effect, retail runtime behavior |
| `DEBUG_SCREEN_SHOT` | Action descriptor code `0x15`; initialized at `0x90E268` / `0x90E26C` | Binding and screenshot handler behavior |
| `DEBUG` / `ENABLE_CHEAT` | Action descriptor codes `0x1F` / `0x2C` are initialized | Their exact consumers and behavior |
| `d:\tweak.txt` | A path and candidate variables exist in a recovered string block | Whether the shipped PC build reads it, syntax, allowed variables, and whether this is dead developer code |
| PC title/game cheat sequences | The user-confirmed PC sequences in U07 change game state | They do not reveal a command console or general debug menu |

## Cross-platform debug references and PC infinite-jump integration

The [PTLE Tools Dolphin Memory Watches and Action Replay notes](https://github.com/Avasam/ptle-tools/tree/main/Dolphin%20Memory%20Watches%20(DMW)#action-replay-codes) are GameCube references. They document an Infinite Jumps code that forces the grounded condition, a UFO camera toggle/control scheme, a depth-complexity visualization, and an INV DEBUG pause menu. These codes use Dolphin/GameCube memory or code hooks and are not PC addresses. The README also warns that the UFO camera and depth-complexity codes share a hook and should not be enabled together. The UFO controls use Z+Start to toggle, the stick to rotate, L to toggle pan, D-pad to pan, face buttons to move, and Z/R to change speed. Treat these as design/research clues only.

For PC, CheatLab's Infinite Jump call-site analysis points to the EIPlayer_Tick call at 0x004B2DE1, with the target at 0x00547180 in the supported R00B image. Gizmo briefly reproduced that technique by forcing `m_onGround` after the player's tick. The user's RC45 run froze when enabled; the RC46 source removes the hook from startup and the control from the usable UI until a safer jump-input boundary is identified. This was an experimental reproduction of the PC technique, not a port of the GameCube code.

[world_infos.json](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json) is useful as a level-name/CRC crosswalk and candidate list. It does not provide the per-level XYZ placement records or enough entrance identity data to replace the PC asset/script analysis. Match entries against the PC build before using them as authoritative map names.
## Community mod reference: CheatLab

**Credit:** DaveUltra, [David's Pitfall: The Lost Expedition repository](https://github.com/DaveUltra/ptle), which describes itself as PC reverse-engineering research, mods, and an SDK. The local project archive contains the source snapshot at `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/`.

Read-only source inspection on 2026-10-22 shows:

- Enabling the `CheatLab` plugin patches a game call and starts a thread. That thread creates and shows a Win32 window titled **Cheat Palette**; it is plugin-provided, not a vanilla game console.
- The palette provides toggles such as **Auto Skip Cutscene**, **Effector Debug Draw**, **Invulnerable**, **Infinite Jump**, **TNT Rain**, **All TNT**, **Free Camera**, and **Deactivate Effectors**.

### Invincibility modes for Gizmo

| Mode | Intended gameplay |
| --- | --- |
| Off | Pitfall applies damage and hit reactions normally. |
| Ignore hits | Cover damage sources while suppressing their hit reactions, including flinch and knockback. |
| Take hits without losing health | Preserve flinch, knockback, and other normal hit reactions while keeping health unchanged. |

DaveUltra's archived [CheatLab source](https://github.com/DaveUltra/ptle) sets the native byte at `0x917059` after the player tick. In the unpacked retail PC R00B image, `EIPlayer_InflictDamage` at `0x4B9C90` dispatches event `45D903D4` before checking that byte. The same byte also changes behavior at `0x4B46CD`, `0x51639D`, `0x5E8363`, and `0x5E89D7`. This makes the flag a lead for Ignore hits. Its wider effects and the early event require testing.

For Take hits without losing health, a narrower lead is the health mutation inside `EIPlayer_InflictDamage`. It has separate paths for whole-point damage and fractional damage accumulated at actor offset `+0x63C`. A candidate needs to suppress both health writes while preserving caller behavior and the event. Trace an enemy hit with knockback, a repeated damage hazard, and a scripted lethal hazard in each mode. Check that healing works and switching Off restores normal damage. Until those paths are distinguished in gameplay, both modes remain research and are outside RC18.

**RC19 implementation.** The live Cheats selector starts Off for each Pitfall process. The fingerprinted helper verifies the Harry vtable entries at `0x87D3C8` and `0x87D4D4`, their exact function bytes, and the damage call within `EIHarry_OnHit`. It then replaces the two virtual entries for that process. The overrides act only on the current player object at `0x917034`. Off forwards both methods to stock code. Ignore hits bypasses the native hit and damage methods. Take hits without losing health forwards the hit method with the original arguments and still dispatches the native damage event, while bypassing the whole and fractional health writes in the damage method.

The archived executable matches both slots and all three signature ranges. The disassembly also shows one hit sound gated on a changed health value and a special recovery branch that can write health directly. In-game verification is still needed for reactions, repeated hazards, and scripted lethal routes. The native global invulnerability byte remains under Pitfall's control. Implementation and acceptance are tracked in [G86-113](https://nicknes.atlassian.net/browse/G86-113).
- Its commands include giving/removing items, healing, dying, spawning entities/idols, listing models/entities, teleporting to explorers or shamans, displaying Harry's position, and adding idols. Separate menus cover level selection, item unlocks/item switching, six moves, outfits, and temporary position save slots.
- The source uses fixed addresses and patches, and includes code marked unstable. These are research leads tied to a particular mod build, not safe drop-in addresses for Gizmo or proof of compatibility with the currently fingerprinted executable.
- There is a notable source-level termination risk: closing the palette ends its message loop, after which the plugin thread calls `ExitProcess(0)`. Runtime behavior has not been tested, but this path could close the whole game; do not treat the palette as safe to try casually.
- `ModLoader/config.ini` documents `showConsole=true` as showing a Windows console for real-time logs. The Cheat Palette itself is a distinct window created by the CheatLab plugin.

### Infinite jump and UFO/free-camera implementation details

The archived CheatLab implementation clarifies what its toggles do, but does not make their addresses portable:

- **Infinite Jump:** PC CheatLab hooks the call to EIPlayer_Tick, calls the original tick, then sets Harry's m_onGround field true while enabled. Gizmo now mirrors that PC technique in source behind exact supported-image/call/method guards and a default-off toggle. This remains experimental: forcing grounded state can affect falls, landing, ledges, pogo/raft movement, and other transitions. The GameCube Action Replay code is a separate implementation and is not a PC patch point.
- **Effector drawing:** CheatLab writes a boolean at `0x920F3C`. The address is not within the supported PC image's normal on-disk image range, so it is not a verified Gizmo target. Gizmo's existing checkbox uses its own guarded PC route; the user has confirmed the toggle behavior. Do not add per-frame reassertion: the requested behavior is to write only on checkbox changes.
- **Free/UFO camera:** CheatLab replaces a call at `0x449B9A` with a custom camera look-matrix routine. Its hardcoded keys move on two axes (I/J/K/L), adjust height (O/U), and change FOV (Y/H); it also writes camera near/far values. It is a mod's custom free-camera implementation, not proof that the retail PC developer menu or its UFO Controller page is active. Use the behavior as a feature reference only after each target address and camera lifetime are validated for Gizmo's supported process.
- DaveUltra's PC Ghidra export and the preserved R00B image show the `EICameraUfo` constructor at `0x00466D60`; its vtable is `0x00872CC8`, its allocated size is `0x180`, and its tick at `0x00466E00` samples two controller-axis values through `0x006624C0`. `CreateCamera` has a branch for identifier hash `0xD57681CB`, and `ECameraManager_CreateCameras` stores the resulting object at manager `+0x6410`. The user's RC45 run confirmed that Gizmo can select this camera, but it did not move without a gamepad. The retail camera polls controller axes; Gizmo has not mapped a keyboard fallback or the axes to named controls. The Graphics page now says so. Camera selection is confirmed; keyboard movement is not implemented.

### RC45 gameplay result and follow-up (2026-11-20)

RC46 user results: invincibility protected the player. One ordinary defeat increased EIBeast deaths to one while player-attributed kills stayed at zero. Kill All had no visible effect, and some monkeys continued attacking while taking no apparent damage. The order and interaction of combat commands remain unconfirmed. The invincibility handlers check the active player object before applying protection. Gizmo's Game Log now records cheat requests and results alongside the native helper log so a later run can distinguish a rejected request from a dispatched but ineffective death sequence.

Gizmo writes its timestamped event log to `%LOCALAPPDATA%/Gizmo86.Next/pitfall-events.log` and retains one previous file when it rotates. Memory → Game Log reads the current file alongside the native helper log. Kill All also logs the entity ID, class vtable, death flags, and health when the native call leaves the dying flag clear. The log describes observable behavior and command results.

- The user reported no visible effect from the experimental **Toggle Debug Menu** request. The retail PC handler remains unidentified; the Xbox action code was not a valid PC route. The RC46 source removes the input-query patch and the misleading toggle button, and reports the feature as unavailable until a PC handler is verified.
- Infinite Jumps froze Pitfall in the user's RC45 run. The source no longer installs or exposes that hook. Revisit only after tracing the grounded/jump-state boundary more precisely.
- Kill-all confirmation has been removed per the user's requested one-click behavior. The native action still calls Pitfall's ordinary `SetDying` route on eligible, recognized combat actors in the current level; the helper does not write save files. Named bosses (Evil Harry variants, Mega Monkey, Pusca, Supai) are excluded. Level re-entry respawn behavior still needs a disposable-run confirmation; do not claim it is accepted yet.
- The user killed a Native and saw no player-attributed statistic increase. The PC `EINative` vtable is now identified as `0x0088AFE8`, with a guarded slot-50 hit handler at `0x00525D90`; it is included in the verified combat-class list and Kill All filter. This identifies the class but does not prove Harry attribution for a particular hit. Player-kill credit still requires exact source/projectile evidence and a live check.

  A narrower disassembly pass confirms how far that input evidence goes: the constructor zeros state bytes at `+0x130..+0x132`, initializes an input-controller subobject at `+0x140`, and retains a global input-related pointer at `+0x170`. The tick exits when its `+0x12D` state byte is set, otherwise polls the controller helper twice with action/index `1` and selector values `0` and `1`. Those samples update two bounded angle accumulators before the camera matrix helper runs. This establishes a two-channel rotation input path, but the helper's selector does not identify a physical stick axis or an on/off chord by itself; the two controls must not yet be labeled left/right or pitch/yaw in Gizmo.

  The manager pointer is stored at global `0x0090F0AC`; the active-camera pointer is at manager `+0x5D70`. The generic setter at `0x00647730` deactivates the current camera, activates its argument, and then stores it at `+0x5D70`. A call-site scan found only the manager helper at `0x0046AF20` directly calling that setter; no path from `DEBUG_MENU`, a script action, or an input chord to the UFO object was found. The camera's safe selection/restoration sequence and lifecycle across level and cutscene changes therefore remain unresolved.

#### UFO manager gate cross-check — 2026-11-20

Gizmo now exposes an experimental Built-in UFO camera switch in Graphics. The live helper checks the PC executable fingerprint and the camera setter and gate-read instruction bytes. It selects the existing UFO object through the engine setter and enables the manager output gate observed below. On exit it clears the gate if the manager and UFO object still match. It restores the previous camera through the same setter if the world still matches, the UFO is still active, and the saved camera passes the pointer and type checks. This is a source experiment based on the independently observed selector and output paths. Live steering, world transitions, and the restored view remain unverified. The Debug Menu still lacks a known callable PC handler.

The Xbox test build is a reference for how the two controls should behave. For the PC port, distinguish selecting the camera from routing its output. In the preserved PC image, the helper at `0x46AF20` calls the native setter, then preserves or updates the manager's remembered gameplay camera at `+0x640C` based on the selected camera's ID. Separately, the `+0x62D8` branch in `0x46AFD0` copies the UFO camera's `+0xE0` vector into the camera referenced by manager `+0x5D7C`. Neither branch establishes that calling the generic setter by itself gives the UFO camera the rendered view. A reversible experiment must account for both paths and validate the previous camera's lifetime before attempting restoration.

A full disassembly-reference sweep of the preserved R00B mapped module found four explicit reads of `ECameraManager + 0x62D8`, at `0x46AFF8`, `0x46B05D`, `0x46C51A`, and `0x46C577`. The `0x46AFD0` manager routine's true branch reads the constructed camera pointer at `+0x6410` and copies camera-state data through the engine's vector helper. The other two references are branch conditions in manager helpers. No direct store to `+0x62D8` appears in the mapped `.text` reference sweep. This suggests the byte is an internal camera-mode gate that may be initialized or changed indirectly; it does not prove the UFO mode is reachable or identify a safe setter. The function at `0x46AF20` remains the only direct caller found for the generic active-camera setter at `0x647730`, and no link from the debug action or an input binding is established. Do not expose `+0x62D8` as a direct memory toggle.

  A nearby state is easy to confuse with UFO mode: `ECameraManager+0x62D9` is initialized by the manager constructor, turned on by `CameraStartWideScreen`, and turned off by `CameraEndWideScreen`. It is a script-driven widescreen/camera presentation state, not evidence of the UFO toggle. The adjacent `+0x62D8` byte is read by camera-update code but has no direct write in the inspected image. No Gizmo toggle is wired to either state. Keep the current Gizmo free camera independent until the actual selection and exit path is established.
- **Depth complexity:** No depth-complexity implementation appears among CheatLab's palette toggles in the reviewed source. The menu screenshot is from an Xbox test executable and is not evidence of a PC renderer path. A usable PC implementation remains unlocated.

The address and behavior notes above come from the archived local CheatLab source snapshot under `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/CheatLab/`. The snapshot's exact build correspondence to the supported PC executable is unknown.

The archived source was inspected, not copied into Gizmo, compiled, installed, or run. The public repo overview confirms that this is a PC mod/SDK and reverse-engineering project; the exact palette details above come from the archived local source snapshot, whose commit/build correspondence to the installed EXE is not established.

## Community lead: explorer off-screen tick/culling patch — 2026-10-25

**Credit/source:** User-provided Discord screenshots showing messages by AABB (Axis-aligned Bittenbinder) and Avasam. The capture includes no server name, message permalink, or date, so the original discussion cannot be independently located from these images alone. Recorded in [source attribution](SOURCE-ATTRIBUTION.md#2026-10-25--explorer-off-screen-tickculling-patch-lead).

**Reported claim:** The discussion identifies a virtual call at vtable byte offset `+0x19C` inside a function labelled `EIEBeast_Tick`, and says the relevant implementation is referenced by the `ElExplorer` class. The proposed patch writes a function pointer at `0x87659C` so the replacement returns `true`. The author interprets a false return, together with a state flag at `+0x67C`, as an early path that prevents an entity tick; forcing true reportedly lets explorers tick while out of frame.

**What this may help with:** It is a lead for understanding explorer update/culling behavior, potentially useful when investigating explorer timing or NPC behavior. It is not evidence of a fix for Gizmo's measured FPS regression; that investigation implicated the cached HUD replay interception, and forcing extra entities to tick could add work rather than improve performance.

**Limits and safety:** Nothing in these screenshots verifies that `0x87659C` is a file offset, RVA, or runtime address for the installed PC executable, that the shown function layout matches the supported build, or that the vtable write affects only the intended runtime classes. Editing a class vtable affects all instances using that table, not one named explorer. The replacement may not write fields itself, but its return value changes the caller's state-machine path. The screenshots explicitly leave the off-frame interpretation as a best guess and request breakpoint evidence to prove scope. Do not add this as a Gizmo toggle or apply the fixed address until build identity, dispatch scope, state effects, and reset behavior are verified on a disposable copy.

### Supported-executable address mapping (2026-11-13)

The supported PC file was read-only fingerprinted as `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe` (1,850,880 bytes, SHA-256 `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`). Its PE image base is `0x400000` and `SizeOfImage` is `0x569000`. The `.text` section has RVA `0x1000`, virtual size `0x55A000`, and raw size `0x1B6400`; `.rsrc` starts at RVA `0x55B000`.

If the screenshot's `0x87659C` is interpreted as an absolute VA in this exact image, it maps to RVA `0x47659C`: inside `.text`'s virtual range but beyond the bytes stored for that section. The disk image therefore does not establish the slot's runtime value, owner, or dispatch scope. The PR's `EIExplorer_ShouldTick` address `0x4846A0` is in the raw `.text` range, but the bytes at that location do not disassemble as meaningful x86 in the file; the raw `.text` entropy is 7.9432 bits/byte. Runtime unpacking is a plausible explanation, not proven by this inspection. These results explain why the on-disk EXE cannot safely validate the community patch; they do not confirm or refute what the running game contains.

The next useful evidence is a read-only capture of the supported process after its startup/unpacking phase: resolve module base and committed page protections, read the target vtable and its owner, and trace the conditional call during an explorer's on-screen and off-screen fall sequence. Until then, the explorer tick patch remains research-only.

### Reusable offline PE address mapper (2026-11-13)

The Gizmo CLI now has a source-level `pe inspect` command for reading PE32/PE32+ headers and mapping a preferred VA or RVA to its section and raw file offset. It explicitly distinguishes file-backed bytes, zero-filled virtual tails, and gaps inside `SizeOfImage`, so a file offset is not guessed when the image has no corresponding bytes. Example: `gizmo86 pe inspect "PITFALL The Lost Expedition.exe" --va 0x87659C`. VA mapping uses the preferred image base only; it does not account for runtime rebasing, process page protections, unpacked code, or live memory contents. The command now accepts --file-offset <hex-offset> to map raw bytes back to a section RVA and preferred VA, and reports when the offset is outside a section, overlaps another region, belongs to an overlay, or lies past the section's virtual extent. The command has not been built or run. Its section-field meanings follow Microsoft's [PE format documentation](https://learn.microsoft.com/en-us/windows/win32/debug/pe-format); see [source attribution](SOURCE-ATTRIBUTION.md#2026-11-13--pe-image-address-mapping).

**Next evidence:** Use a read-only capture of the fingerprinted running PC process to confirm the module base and page state, identify the vtable owner and concrete instances, and trace the call during an on-screen/off-screen comparison and a full explorer sequence. Inspect what the caller skips or performs for both return values; then measure frame time and check the StClair daylight explorer idol/animation timing. Treat any gameplay benefit and any performance effect as separate results.

### Follow-up PR #66: conditional explorer tick fix

**Credit/source:** Avasam, [DaveUltra/ptle PR #66 at commit `64030a6dd778a091d310afaf0f3bc82ae6d711f8`](https://github.com/DaveUltra/ptle/pull/66/changes/64030a6dd778a091d310afaf0f3bc82ae6d711f8), file `Mods/PTLE_Mods/src/ModLoader/dllmain.cpp`. GitHub reports the PR as open, unmerged, and marked “Untested.”

**What the patch does:** It replaces the unconditional `ReturnYes` vtable patch at `0x87659C` with a `thiscall` wrapper around `EIExplorer_ShouldTick` (declared at `0x4846A0`). The wrapper obtains the `EIBeast` state machine, bounds-checks the current state index, and returns `true` only when the state name equals `explorer.fall`; for other states it calls the original method. This retains the game's original result outside that named state.

**Author's explanation:** An explorer that moves out of view or far from the camera may stop ticking before it reaches `explorer.dead`, leaving the camera locked. The comment says to keep it ticking while collecting the idol.

**Unresolved detail:** The comment refers to “state 9” while the code checks the state name `explorer.fall`; the exact index/name relationship and whether that is the intended idol-collection phase need confirmation. Neither address is verified against Gizmo's supported PC executable, and the PR itself is explicitly untested. The patch supplies no combat or survival counter. It is a useful state-transition lead for explorer rescue/reward analysis, not evidence of a kill/death statistic or an FPS fix.
## Gizmo integration proposal: CheatLab-inspired Developer Tools

Treat DaveUltra's CheatLab as a feature/workflow reference for a future Gizmo workspace. Rebuild useful capabilities as native Gizmo UI and typed CLI operations; do not load or transplant the archived .asi plugin. CheatLab is a game-loaded Win32 plugin that creates its own palette window, while Gizmo is a Windows x64 .NET/Avalonia app with an explicit typed control protocol. The archived plugin's fixed addresses and patch assumptions are not verified against the installed EXE.

### Feature mapping

| CheatLab feature group | Gizmo direction | Gate |
| --- | --- | --- |
| Harry position, model/entity lists, log console | Put CurrentLevel, XYZ, read-only Memory Watch, and structured session logs in a Developer Tools view. Add model/entity discovery only after a read-only source is verified. | Read-only first; label each value by source and confidence. |
| Toggle cheats, give/remove items, heal, add idols | Reuse Gizmo's existing named cheat and inventory operations. Add only actions with a confirmed route, supported executable fingerprint, explicit preconditions, and UI/CLI readback. | Keep unsupported builds blocked; do not expose generic address/value writes. |
| Level selection, teleport, spawning, free camera, effector controls | Track each action separately. The free-camera static lead and guarded implementation path are documented in [script control and free-camera research](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md). Validate any control against the current in-memory build and a disposable save before offering it. | No guessed address or archived patch may be enabled. |
| Temporary position slots and movement tools | Consider later as named, reversible actions after XYZ coordinate meaning and safe restore behavior are established. | Preserve a clear reset/undo route and check the active level. |

### Staged implementation

1. Implemented 2026-10-22: Memory > Developer Tools now shows read-only process/PID status, the configured PC executable path and its on-disk SHA-256, Gizmo assembly version, telemetry freshness/sample time, resolved and raw level identifiers, Harry XYZ, active character, raw position W, observed idol count, Memory Watch state, and a bounded session event feed. It adapts the existing Game Settings and Memory Watch view models; it creates no extra process reader and offers no game-memory write action. Visual and live-runtime acceptance remains open.
2. Represent each action as a named typed operation with its supported EXE fingerprint, preconditions, route, reversible state, and readback. Reuse [GizmoControlProtocol](../src/Gizmo86.Core/Control/GizmoControlProtocol.cs), [PcLaunchCheatService](../src/Gizmo86.Desktop/PcLaunchCheatService.cs), and [PcLiveInventoryGrantService](../src/Gizmo86.Desktop/PcLiveInventoryGrantService.cs); do not add free-form command evaluation or arbitrary memory writes.
3. Give each accepted UI action an equivalent CLI command and report whether it was queued, applied, or verified by readback.
4. Investigate advanced world/debug actions independently. Require exact-build evidence and disposable runtime validation before adding each action to the allowlist.

The older [EXTERNAL-REFERENCES section 4](EXTERNAL-REFERENCES.md) inventory found no loader in the installed game folder and recorded the state of the then-inspected collection. The archived source snapshot is a research copy; its presence does not establish that a loader is installed or that the plugin matches the current game executable.

### Reuse and license boundary

License check (2026-10-22): the public repository root lists no LICENSE file, and the archived source snapshot/README contain no license statement. GitHub's licensing docs say that, without a license, default copyright applies and users have no permission to reproduce, distribute, or create derivative works beyond GitHub's view/fork functionality. No CheatLab code, text, or assets were copied. Build these workflows independently and credit DaveUltra as the feature reference; recheck upstream or obtain permission before any source reuse. Sources: [DaveUltra/ptle](https://github.com/DaveUltra/ptle), [GitHub licensing guidance](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository).

## Other code claims

- The GameFAQs page labelled **PC** lists code sections for Xbox, PS2, and GameCube, not a separate PC keyboard-code list. Use the user's tested PC code record in U07 for confirmed PC sequences; do not translate controller codes and present them as PC-confirmed.
- A community Reddit post claims a Konami-style sequence is recognized across versions, including PC. Existing U07 review found no build evidence or demonstrated effect. Keep it as a low-confidence input-buffer lead, not a developer mode.
- Search results about `developermodeon`, F1/F2/F3, level select, or a debug menu in **Pitfall: The Mayan Adventure** or other games are unrelated titles and must not be applied to The Lost Expedition.

## Best next research steps

1. On the exact fingerprinted PC build, trace the registered `DEBUG_MENU` action from the registry slot through input polling to a handler; independently find whether that handler constructs or displays `EUIDDMenu`. Do not add a trigger or claim an activation chord until this path and the binding are established.
2. Trace file-open/read references around `d:\tweak.txt` and its candidate variable names. Only call it live if the shipped PC code reaches a reader; a string by itself may be dead or developer-only data.
3. If static tracing requires a live capture, use one disposable game run and read-only memory inspection. Record the exact executable hash and keep names, addresses, input binding, and observed effect as separate evidence fields.
4. Before considering CheatLab compatibility or reuse, identify the archived source revision and target executable build, then inspect its license. Do not install or execute it as part of this research finding.

## Sources and provenance

- **PC engine:** Pitfall: The Lost Expedition, installed Aspyr PC executable fingerprint above; engine recovery and source notes linked in this document. The live-memory-derived names are not revalidated by this static-only pass.
- **Community mod:** DaveUltra, [ptle repository](https://github.com/DaveUltra/ptle), specifically the archived `PTLE_Mods/src/CheatLab` and `PTLE_Mods/src/ModLoader/config.ini` files. Inspected 2026-10-22. Local source-file details are direct source observations; runtime compatibility is unknown.
- **Published codes:** GameFAQs, [Pitfall: The Lost Expedition cheats page](https://gamefaqs.gamespot.com/pc/920721-pitfall-the-lost-expedition/cheats), inspected 2026-10-22. It separates Xbox, PS2, and GameCube code lists under its PC-labelled page; it is a community index, not an official PC specification.
- **Project-owned PC tests:** [U07 cheat catalog](U07-CHEAT-CATALOG.md) and [U08 memory analysis](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), including the user's gameplay confirmation of the listed PC sequences.
