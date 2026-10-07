# U04 research — keyboard/gamepad control bindings

2026-10-07. Status: research-only; no app/UI changes. U04 (editable action rows)
remains gated on the slot-to-action mapping and the value encoding below.

## What is established

- Registry keeps twenty keyboard slots `k0_0..k0_19` and twenty gamepad slots
  `gp0_0..gp0_19` under `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings`.
- The game's own Configuration Utility (`Start.exe`) is the only writer: its
  Player Controls page reads/writes exactly these slots and says
  "Click one of the edit fields and press any key on your keyboard to assign it
  to this action."
- Revert-to-Defaults evidence (`artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt`)
  now gives us a full, proven set of **default binding values**.

## Value encoding — working hypothesis (unproven)

The default values strongly suggest DirectInput keyboard scancodes
(`DIK_*`, 0x01..0x57 range plus extended/0xC8-style values):

- `k0_0`=17 = `DIK_W`, `k0_2`=30 = `DIK_A`, `k0_1`=31 = `DIK_S`, `k0_3`=32 = `DIK_D`
  — the classic WASD movement cluster.
- `k0_4..k0_7` = 200/203/205/208 = extended arrow-key `DIK_*`
  (Up/Left/Right/Down) — a second movement path.
- Values like `k0_16`=1 (`DIK_ESCAPE`) and `k0_8`=80/`k0_9`=72 fit the same
  family. Gamepad values (`gp0_0`=2, …, small ints) keep a small ordinal in
  the same shape as the launcher's button names, not scancodes.

This is inference from values that otherwise have no other source; the
game never documents its encoding and the engine imports no write API to
read. Treat as a hypothesis until confirmed against expected behavior.

## Slot-to-action mapping — open question traceable via the launcher

The twenty slots are unlabeled beyond registry name. The mapping can be
resolved by driving the real `Start.exe` exactly like the Revert probe:
enumerate its Player Controls edit controls (the labels `Run:`, `Jump:`,
`Strike:`, `Crouch:`, `Sneak:`, `Look:`, `Pause:`, `Up:`, `Down:`, `Left:`,
`Right:`, `Item Up:`, `Item Down:`, `Item Left:`, `Item Right:`,
`Toggle Item:`, `KB10:`, `KB12:`, `GP12:`), then for each one:

1. `BM_SETFOCUS` + simulated key press into one edit field, or send the
   launcher's documented "press any key" capture for that field;
2. click `Save Settings and Quit`;
3. diff `HKCU\...\Settings` to see which `k0_N`/`gp0_N` changed;
4. restore the captured registry snapshot.

That is one method, one process per slot family, and it produces the label ↔
slot table that makes a future editable action row truthful instead of
speculative.

## Until proven

- U04's editable action rows remain **not enabled**; the raw bindings text in
  the settings page stays the current honest view.
- Do not guess slot meanings or invent key names from the DIK inference.
- `GameSettingsVocabulary` keeps `GameControlBinding(Label: null)` for every
  slot; any label added before the launcher trace is a guess.
