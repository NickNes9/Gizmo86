# Verified launch cheats

**Status (2026-10-15): live character-resource switching is user-confirmed. A new launch attempt froze while entering gameplay, and the helper log ended after it moved the launch character request into a `.processing` file. Launch no longer requests a live actor refresh during this transition. It now waits for the two observed post-initialization lifecycle values to remain `0x2C` across four 250 ms samples, then applies and verifies the saved cheat flags on the title screen before gameplay creates the player. This follows the previously successful Nicole-at-launch timing and needs a new run to confirm.**

Open **Game Settings → Cheats** to choose one character, a speed preset or custom percentage from 10% to 700%, and any combination of the five other cheats. Presets are 33%, 50%, 100% (normal), and 150%; the slider and number field set custom values. Gizmo saves the selections automatically in the portable `Settings\launch-cheats.json` file; if that folder is unavailable, it uses `%LOCALAPPDATA%\Gizmo86\Settings`. `Pitfall Harry` is the default character choice and does not enable a character cheat.

When launched with at least one selection, Gizmo waits for the game process and startup window, checks that the running executable is the configured game file, and verifies its SHA-256 against one of the two byte-compared PC copies below. It then waits for both observed lifecycle fields to remain `0x2C` for four consecutive 250 ms reads. This is the verified post-initialization title-screen state: the startup reset has occurred and no player actor exists yet. Gizmo applies and verifies the selected flags there, allowing the game's ordinary player-creation path to select the saved character. Launch does not invoke the live actor-refresh routine during level loading.

`1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`

The disposable copy used for current testing has SHA-256 `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`. It is byte-for-byte identical to the supported executable across both PE sections; the only difference is one byte at file offset `0x13E` in the DOS stub, before the first section. Both exact hashes are allowlisted. This comparison was completed after the earlier read-only capture, so it supersedes that capture's temporary no-write restriction for this exact disposable executable.

For this exact build, Gizmo sets the eleven identified one-byte cheat flags at module-relative addresses `0x50DA18` through `0x50DA24`, omitting the two unrecognized bytes at `0x50DA1A` and `0x50DA1B`. It also writes and reads back the documented 32-bit global speed multiplier at module RVA `0x4F1E98` (the percentage divided by 100). The requested range is 0.1×–10×. Gizmo reads previous values first and attempts to restore changed values if a write or verification fails. If the executable fingerprint or module layout differs, it does not write memory.

Runtime acceptance: the user previously confirmed Nicole at gameplay in one launch run. The latest disposable run failed to show Nicole, so the updated saved-launch path still needs the next in-game confirmation. Other launch selections also need in-game confirmation.

## Options and addresses

| Gizmo setting | Module RVA | Selection behavior |
| --- | ---: | --- |
| Nicole | `0x50DA18` | One character choice at a time |
| Native Athlete (existing Native Outfit cheat) | `0x50DA19` | Loads the confirmed `NativeAthleteModel` / `NativePlayer` pair |
| Global Slow Motion | `0x50DA1C` | One speed choice at a time |
| Global Super Slow Motion | `0x50DA1D` | One speed choice at a time |
| Global Fast Motion | `0x50DA1E` | One speed choice at a time |
| Old School Harry | `0x50DA1F` | One character choice at a time |
| Pitfall 1 emulator | `0x50DA20` | Independent checkbox |
| Pitfall 2 emulator | `0x50DA21` | Independent checkbox |
| Stink Bombs | `0x50DA22` | Independent checkbox |
| Bottomless Canteen | `0x50DA23` | Independent checkbox |
| Hyperpunch | `0x50DA24` | Independent checkbox |

The addresses and meanings come from the user's successful cheat-entry run, matching full-memory snapshots, and the follow-up static inspection recorded in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md). Each known flag changed from `00` to `01` after its corresponding code was accepted. Character and speed setters were found to clear their competing flags.

Memory Watch remains read-only. Launch and live application write only the eleven documented cheat flags and this one speed multiplier; unknown bytes, game assets, scripts, and executable code are untouched.

## Live cheat application

When a cheat selection changes while Pitfall is running, Gizmo checks the exact executable path and one of the two SHA-256 fingerprints above, waits for the observed initialized-state values, applies the requested flags and speed, then reads them back. Speed slider edits are briefly coalesced so the latest value is written after adjustment settles. Selecting Normal writes 1.0×, fixing the previous speed deselection behavior. Exact 400% was confirmed by the user at about 4×; values above 400% and custom-speed persistence across a level reload still need gameplay verification. The unknown bytes `0x50DA1A` and `0x50DA1B` remain untouched. When the game is closed, selections are saved for the next Gizmo launch.

When the selected character differs from the active player, Gizmo also verifies that the exact display helper from the selected game folder is loaded with engine_display=1, then sends a one-shot request to the existing game-thread bridge. The bridge validates the player actor and resource vtables and invokes the same internal resource refresh routine used by normal player creation. It verifies the resulting resource key; Gizmo does not replace actor or resource pointers itself. If there is no active player, the character choice is left for the next player creation. If the helper is missing or outdated, all selected cheat flags are still verified and the character refresh limitation is shown.

The user confirmed that live switching among Pitfall Harry, Nicole, Native Outfit (now labeled Native Athlete), and Old School Harry worked. Paired screenshots from 2026-10-15 show the player appearing extremely narrow and side-on immediately after a live character change, then returning to normal proportions after a key press. The cause is not established. The helper changes the actor's primary appearance resource through the game's refresh routine before the keyboard poll; the related companion-resource/animation refresh path is still unresolved. A key-triggered pose update is a candidate explanation, not a proven fix. Do not add a guessed animation or resource write; compare the actor and pose state before/after input or identify the engine update call first. The prior report that Nicole appeared only after movement input is consistent with this, but does not isolate the cause. The Native Athlete label resolves to the same existing Native Outfit cheat flag and resource key, not an additional distinct cheat. Automatic live application also covers the other documented flags, but their gameplay effects after a live change still need in-game confirmation.

The four built-in cheat appearances remain the only choices with their own launch-time cheat flags. Nicole clothing-state choices use the built-in Nicole flag to let the game create Nicole through its normal player path, then Gizmo switches that player to the selected outfit resource. Harry Super and Harry Snow Gear have no matching built-in flag and remain experimental live resource choices. The Nicole clothing-state rigs and texture/bundle links are incomplete, so test them one at a time in a disposable copy. See [RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md).

The game creates Nicole through normal player construction when its Nicole cheat flag is set. The experimental Nicole outfit choices keep that flag set, so an area load creates a standard Nicole instead of Harry; Gizmo then detects the outfit-resource mismatch and restores the requested outfit automatically. While Gizmo is open, it checks the verified active player resource once per second and confirms the same mismatch across two reads before using the existing live bridge. It only reads memory until that stable mismatch is found; the existing executable fingerprint, lifecycle wait, helper checks, and resource validation gate the refresh. Restore attempts and observed/requested resource keys are recorded in the Gizmo action log. This area-transition behavior needs runtime confirmation.

Automatic live-apply status is visible on the Cheats page. Changes to the selected options are saved automatically and are also used for the next Gizmo launch.


## Live health and canteen amounts

The Cheats page now reads and edits health and canteen current/maximum values while the exact supported PC build is running. Each amount is limited to 0–10, with current no greater than maximum. Gizmo verifies the executable path and SHA-256, validates the player and amount ranges, writes only the four documented 32-bit fields, reads them back, and restores prior values if verification fails. Changes are coalesced briefly while the numeric controls are being edited.

After a successful write, Gizmo asks the in-process helper to inspect the verified `EUIHudLifeMeter` and its resource provider on the game's keyboard-poll thread. The helper checks the exact build, LifeMeter vtable, method slot, function prologue, return byte, and provider pointer before invoking the private update routine. Latest live check (2026-10-21): the helper log confirms health 9/10 was written and verified, but the user saw a detached health pip and the normal HUD showed 9/10 only near level exit. The trace shows the provider pointer at `0x912C98` was null before and after the old call, so the new helper skips that call and reports that a private HUD refresh was unavailable. The cause of the detached pip remains unproven. The user's save had no canteen item, so canteen use was not rechecked. The helper's earlier “display current/max” labels were incorrect because offsets `+0x4D0/+0x4D4` are LifeMeter object fields, with `+0x4D4` confirmed as child count; the source now labels them accurately. See [Session B](SESSION-B-ONE-LAUNCH.md) and [HUD trace](RUNTIME-HUD-TRACE.md).

Evidence: the exact supported executable SHA-256 is `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`, module base `0x00400000`. The 32-bit health fields are current `+0x638` and maximum `+0x634` from `PITFALL.exe+0x517034`; canteen fields are current `+0x78` and maximum `+0x7C` from `PITFALL.exe+0x4EEC58`. In the user's supported-build test, Gizmo wrote health `9/10` and canteen `4/10`. The user observed `4/10` after re-equipping the canteen and confirmed one use decremented it. Re-equipping also caused health to display `10/10`, so game-side health changes can occur during that refresh; Gizmo reads back after the HUD request and reflects the resulting values. Earlier captures on a different disposable binary remain historical read-only evidence and are not used to authorize writes.

## Saved character selection at launch — 2026-10-15

The latest disposable run froze while loading from the main menu into gameplay. The helper log shows startup and menu rendering, then stops after the bridge renamed Nicole's request to `.processing`; no result was written. This implicates the live actor-refresh call during the loading transition, although the exact instruction that stalled was not captured. The launch path now avoids that call and returns to the previously successful sequence: wait for lifecycle `0x2C/0x2C` to stabilize on the title screen, then apply the flags before gameplay creates the actor. The freeze run did not reach gameplay, so it gives no useful FPS comparison.

The supported installed executable hash is `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F`; the disposable copy hash is `0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`. A full comparison found a single changed byte at DOS-stub offset `0x13E`; both PE sections, code and data are identical. The two exact hashes are therefore accepted by the flag and resource-amount writers. See the appended comparison in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md).

The updated EXE and helper are built and staged, and the rebuilt helper is installed in the disposable game. Nicole-at-launch still needs the next gameplay run for runtime confirmation; the previously confirmed live switch remains separate evidence.
