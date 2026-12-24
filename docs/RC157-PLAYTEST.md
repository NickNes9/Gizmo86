# Gizmo86 1.0.2-rc.157 - Windows playtest

Use this checklist once a local RC157 Windows package exists. It describes tests to run, not tests already passed.

Desktop-only checks: do not launch Pitfall, press Apply now or Apply controls, or use the installed game, real saves, or native settings. Use a copied app folder, new Gizmo user data, and disposable input/output files. Skip all live checks unless you have a separate Windows user or Windows Sandbox with a disposable game copy and save. Copying the game alone does not isolate native settings.

From PowerShell in the **copied Desktop folder**, set fresh Gizmo user data for the launcher:

```powershell
$env:GIZMO86_USER_DATA_DIR = Join-Path $env:TEMP ('Gizmo86-RC157-playtest-' + [guid]::NewGuid())
.\Gizmo86.exe
```

Keep test files and exports separate from the package and your usual game data.

## Offline preparation

- [ ] `clean-launch` **Copied-folder launcher:** Copy the complete Desktop folder. Keep Data beside Gizmo86.exe, set a new GIZMO86_USER_DATA_DIR, and launch the copy. Confirm the window shows 1.0.2-rc.157 and closes normally. Verify the unmodified package copy against its supplied checksums.

## Desktop feature checks

- [ ] `speedrun-target` **Manual Speedrun Focus target:** Enter a valid manual total with the correct loadless clock basis, save it and verify it follows only the disposable profile. Try invalid input, a mismatched basis and Clear manual total. Import a disposable split comparison CSV. The unverified manual total must stay separate from CSV comparisons and must not generate split pace.

- [ ] `inventory-layout` **Gizmo inventory layout:** Confirm all catalog rows, including custom Pusca-related items, use the same layout and ownership/action treatment. Original items sit above Custom items with a full-width horizontal divider. Inspect at both narrow and wide sizes.

- [ ] `selected-export` **Selected-format export:** With disposable image inputs and a fresh output folder for each run, check Selected asset, Current archive and Entire PC catalog. Original files must start unchecked. Try PNG only, original only, and both. Confirm no format is added automatically and an empty selection cannot export. Toggle the optional manifest and check it lists only actual outputs and hashes. Cancel an overwrite against a disposable file and verify its hash stays unchanged; then confirm replacement only in that test folder.

- [ ] `controller-desktop` **Physical controller preview and draft remapping:** With Pitfall closed, select a physical pad Windows exposes through DirectInput. Verify real button, stick and D-pad input on the diagram and keyboard-accessible list. Test the preview dead zone, assigning a compatible input to the disposable profile draft, and reconnecting the same pad. Record pad, adapter and mode. Do not press Apply controls or Apply now. Detection alone does not prove input or gameplay.

- [ ] `ghost-file-inspect` **Inspect a multi-visit animated file:** Choose Ghost, then Animated recordings and Open animated file. Use a disposable .gzg with multiple visits, including a repeat and more than one character or rig. Select visits and scrub between distinct recorded poses; verify level, timing and pose details follow the selection. Try an invalid file and confirm a safe rejection. This checks offline inspection, not in-game rendering.

- [ ] `ghost-file-edit` **Export an edited animated practice copy:** Open a compatible .gzg retake. Replace the selected visit, then try append on a separate copy. Choose Export new copy to an unused path and reopen it. Check visit order, retiming and edited-practice status. Check that both source file hashes match their originals and an incompatible retake cannot change either source.

## Separate isolated Windows gates

- [ ] `live-core` **Live gameplay and Pitfall's original inventory:** Only in an isolated Windows context, test Launch Pitfall and running/closed status, graphics/window controls, local timing across loads and pauses, ordinary cheats and inventory actions. Confirm Pitfall's own inventory looks unchanged. Timings are practice only. No leaderboard use.

- [ ] `live-settings` **Native settings restoration and profile isolation:** Baseline native settings under the isolated Windows user. Verify profile switching does not apply native settings, Launch Pitfall applies only the selected profile's overrides, exit safely restores the baseline, and progress belongs to the launching profile. Test launch failure and recovery only in that isolated setup.

- [ ] `live-controller` **Physical controller in gameplay:** In the isolated setup, verify profile controls take effect on launch and exercise buttons, axes and D-pad in the actual game. Record the exact device and adapter. A desktop preview is not a gameplay pass.

- [ ] `live-ghost` **Live animated ghost capture and rendering:** Leave open unless the candidate actually supports this in the isolated setup. Record an animated run across level visits, then import it under another disposable profile. Verify matching poses for different characters, correct automatic matching on natural level entry, pause/scrub/offset, and no gameplay changes. A map route or offline .gzg preview does not pass this gate.

For offline ghost inspection, a synthetic `animated-ghost-acceptance.gzg` fixture is available in the source tree under `artifacts/verification/ghost-native-preflight-*/`. If available locally, use a disposable copy. The fixture does not prove live capture or rendering.

Use the interactive HTML checklist (`PLAYTEST.html` in the package, `RC157-PLAYTEST.html` in source) to record Pass, Issue or Skip and copy a local JSON report. Record the exact build and PC/controller setup. Keep desktop and live results separate. See `CORE-RELEASE-CHECKLIST.md` in the package, or `CORE-WINDOWS-RELEASE-CHECKLIST.md` in source, for implementation evidence and open gates.
