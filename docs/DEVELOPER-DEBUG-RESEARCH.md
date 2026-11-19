# Developer console, debug actions, and hidden modes

**Status: research only. No vanilla developer console or debug-menu activation has been verified.**
This note separates names that appear in the PC engine from features that can actually be opened or used.

## Conclusion

The installed PC build contains developer/debug leads, but none currently prove a supported user-facing console:

1. Recovered engine data contains names including `ENABLE_CHEAT`, `DEBUG_MENU`, `DEBUG_PHYSICS`, and `DEBUG_SCREEN_SHOT`. The engine appears to register names/identifiers, but the action-name consumer, input binding, and behavior are unresolved. In particular, the old numeric action IDs in [GAME-RUNTIME §12](GAME-RUNTIME.md) were withdrawn in §14: those names were found in a string pool, not a contiguous action table.
2. A recovered engine string block contains `d:\tweak.txt` and developer-style variables such as `_slingCameraPitch`, `_slingCameraRadius`, `_slingCameraTilt`, `_maxSneakSpeed`, and `_maxGroundSpeed`. The file is absent from the installed game tree and `D:\tweak.txt` on this machine. The parser, syntax, and activation path remain unknown.
3. The existing PC cheat-code system is real: the user tested the PC keyboard sequences documented in [the cheat catalog](U07-CHEAT-CATALOG.md) and confirmed them. That is evidence of title/game cheat-code handling, not a developer console. The PC-labelled GameFAQs page currently groups Xbox, PS2, and GameCube codes under its Codes section and supplies no distinct PC keyboard sequence.
4. A separate community PC mod, DaveUltra's **CheatLab**, implements a Win32 **Cheat Palette** window with debug and testing controls. This is mod functionality, not a vanilla feature. Its loader's `showConsole=true` option means a Windows log window for real-time diagnostics; it does not enable an in-game command prompt.

## Evidence from the installed PC build

**Build checked:** `D:\Games\Pitfall - TLE\Game\PITFALL The Lost Expedition.exe`, 1,850,880 bytes, SHA-256 `1eef7c5ce53072068f6bb6a624f1b6a4711d6dd6f703da52d5449a38c54dcb0f`.
**Accessed:** 2026-10-22. The executable was fingerprinted read-only; no game or launcher was started for this pass.

The engine-name investigation is documented in [RUNTIME-R00B § Shader and admin leads](RUNTIME-R00B.md), [RUNTIME-R00](RUNTIME-R00.md), [RUNTIME-U07](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md), and [GAME-RUNTIME §§12–14](GAME-RUNTIME.md):

- The three admin/debug names have initializer references through a shared routine. This supports a name/identifier registration system only; it does not show that any name has a live consumer or is user-triggerable.
- `DEBUG` also appears among recovered all-caps names. As with the other names, its presence alone does not establish a menu or command.
- The tweak-path string occurs beside several tunable-variable names. No tweak file was found at the exact absolute path or under the installed game folder. No supported file format or active parser has been established.
- A corpus-wide keyword sweep of all 3,584 script names and disassemblies found no explicit `debug`, `console`, or `free camera` script. Seven entries containing `cheat` refer to Atari emulator cheat-code handling, console-specific platform dialogue keys, or a “you win, cheater!” message. A function-table scan does find `DrawDebugSphere` and `SetHavokBreakableInvincible`, but those symbols do not establish a user-facing console or general debug UI.
- The engine’s packed on-disk image is not equivalent to its expanded runtime image. Existing function/reference addresses are historical analysis anchors, not portable patch points.

### Confidence table

| Lead | What the evidence establishes | What remains unknown |
| --- | --- | --- |
| `DEBUG_MENU`, `DEBUG_PHYSICS`, `DEBUG_SCREEN_SHOT`, `DEBUG` | Names exist in recovered engine data; some have registration references | Whether code consumes them, how to activate them, whether they are compiled-in but unused |
| `ENABLE_CHEAT` | Name is registered in the same name/identifier path | Meaning, input sequence, handler, and whether it enables any feature |
| `d:\tweak.txt` | A path and candidate variables exist in a recovered string block | Whether the shipped PC build reads it, syntax, allowed variables, and whether this is dead developer code |
| PC title/game cheat sequences | The user-confirmed PC sequences in U07 change game state | They do not reveal a command console or general debug menu |

## Community mod reference: CheatLab

**Credit:** DaveUltra, [David's Pitfall: The Lost Expedition repository](https://github.com/DaveUltra/ptle), which describes itself as PC reverse-engineering research, mods, and an SDK. The local project archive contains the source snapshot at `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/`.

Read-only source inspection on 2026-10-22 shows:

- Enabling the `CheatLab` plugin patches a game call and starts a thread. That thread creates and shows a Win32 window titled **Cheat Palette**; it is plugin-provided, not a vanilla game console.
- The palette provides toggles such as **Auto Skip Cutscene**, **Effector Debug Draw**, **Invulnerable**, **Infinite Jump**, **TNT Rain**, **All TNT**, **Free Camera**, and **Deactivate Effectors**.
- Its commands include giving/removing items, healing, dying, spawning entities/idols, listing models/entities, teleporting to explorers or shamans, displaying Harry's position, and adding idols. Separate menus cover level selection, item unlocks/item switching, six moves, outfits, and temporary position save slots.
- The source uses fixed addresses and patches, and includes code marked unstable. These are research leads tied to a particular mod build, not safe drop-in addresses for Gizmo or proof of compatibility with the currently fingerprinted executable.
- There is a notable source-level termination risk: closing the palette ends its message loop, after which the plugin thread calls `ExitProcess(0)`. Runtime behavior has not been tested, but this path could close the whole game; do not treat the palette as safe to try casually.
- `ModLoader/config.ini` documents `showConsole=true` as showing a Windows console for real-time logs. The Cheat Palette itself is a distinct window created by the CheatLab plugin.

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

1. On the exact fingerprinted PC build, statically trace the registration results for `ENABLE_CHEAT` and `DEBUG_MENU` to their consumers before proposing any trigger.
2. Trace file-open/read references around `d:\tweak.txt` and its candidate variable names. Only call it live if the shipped PC code reaches a reader; a string by itself may be dead or developer-only data.
3. If static tracing requires a live capture, use one disposable game run and read-only memory inspection. Record the exact executable hash and keep names, addresses, input binding, and observed effect as separate evidence fields.
4. Before considering CheatLab compatibility or reuse, identify the archived source revision and target executable build, then inspect its license. Do not install or execute it as part of this research finding.

## Sources and provenance

- **PC engine:** Pitfall: The Lost Expedition, installed Aspyr PC executable fingerprint above; engine recovery and source notes linked in this document. The live-memory-derived names are not revalidated by this static-only pass.
- **Community mod:** DaveUltra, [ptle repository](https://github.com/DaveUltra/ptle), specifically the archived `PTLE_Mods/src/CheatLab` and `PTLE_Mods/src/ModLoader/config.ini` files. Inspected 2026-10-22. Local source-file details are direct source observations; runtime compatibility is unknown.
- **Published codes:** GameFAQs, [Pitfall: The Lost Expedition cheats page](https://gamefaqs.gamespot.com/pc/920721-pitfall-the-lost-expedition/cheats), inspected 2026-10-22. It separates Xbox, PS2, and GameCube code lists under its PC-labelled page; it is a community index, not an official PC specification.
- **Project-owned PC tests:** [U07 cheat catalog](U07-CHEAT-CATALOG.md) and [U08 memory analysis](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), including the user's gameplay confirmation of the listed PC sequences.
