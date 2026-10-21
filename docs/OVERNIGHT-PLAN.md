# Gizmo86 overnight plan

Updated 2026-10-21. Tracks the user-requested roster, controls, messages, FPS, and live item work. Status separates code already present from behavior that still needs a gameplay check.

## Done or accepted

- 🟢 Health and canteen values refresh live; Session A passed.
- 🟢 StClair retarget baseline is accepted with a tiny residual height/jump difference. Keep pelvis anchoring, current roll, crouch, and ledge behavior as the baseline.
- 🟢 Eleven built-in keyboard cheat codes, Hyperpunch, Bottomless Canteen, Pitfall 1/2, speed presets/custom values through 700%, and character persistence have reported passes.
- 🟢 Keyboard and gamepad editors use the transactional Apply/restore path. Sparse JSON patches and labeled-value readback are now available through the CLI; runtime response and persistence still need acceptance.
- 🟡 The optional FPS overlay and checkbox are implemented. A later isolated run showed top-left 15 / 54 / 15 FPS without crashing; pause and area-transition stability remain pending, so it stays off by default.

## Implemented in this pass

- 🟡 Gamepad binding editing now mirrors the keyboard editor and uses the existing captured registry transaction. Button values 0–19 and Unbound are selectable; existing zero is labelled as ambiguous between A and unassigned. `control status` returns labeled values, and sparse JSON patches edit labeled slots. The connected device has been detected, but in-game mapping/response is not verified.
- 🟡 Custom gameplay messages are available through the CLI control pipe: `control message <text> [seconds]` queues a bounded message over the selected Pitfall window; `clear-message` removes it. The user saw the overlay, but its panel does not match the native tutorial prompt. Focus and input pass-through remain unconfirmed; preserve this draw style for another notice use.
- 🟡 The eight source-mapped item grants/removals now have CLI routes: `control inventory read`, `add <item-id>`, and `remove <item-id>`. Desktop and CLI builds pass; game usability and save/transition behavior remain unverified.
- 🟡 Created this plan and a linked Kanban board at [docs/ui/kanban.html](ui/kanban.html).
- 🟢 StClair's native-rig runtime profile now includes ten source-name aliases for its weighted face joints. The focused packet test passed; a neutral-pose and facial-expression check in game is still pending.

## Remaining work, ordered by readiness

1. 🔵 **Validate editable controls:** Apply one harmless gamepad change on the disposable install, restart Pitfall, verify the intended action, then restore the prior assignment. Repeat for a keyboard binding if the earlier acceptance is still open. The device has been detected, but no tool can physically press the user's controller without an available input-injection route.
2. 🟡 **FPS overlay runtime:** verify the later crash-free counter run through pause and one area transition. It already appeared top-left and reported 15 / 54 / 15 across camera views. Keep it off by default until the remaining stability checks pass. This is separate from the view-dependent FPS drop below.
3. 🔵 **Built-in Pitfall hints:** the static path `a100_hint_swim_fast` calls `QueueDialogHint(string)`, and `quickdat/ui` contains the swim-fast template. The QuickData key-to-text link and safe game-event triggers remain unresolved; custom user-written messages are implemented separately through the CLI overlay.
4. 🔵 **Usable inventory grant/removal:** the eight-item Add/Remove controls use Pitfall's own routines through a guarded game-thread request, also exposed through CLI read/add/remove. Live readback confirmed all eight items owned; Sling/Torch/Shield joined the four quick slots, while Gas Mask/Raft/Pickaxes/TNT reported owned without a slot. Test wheel selection/use, removal while equipped, and persistence in the disposable game. Stink Bombs remain excluded; the “receive stink stuff” script has an unresolved Gas Mask-related inventory check and no item-add call.
5. 🔴 **Playable roster:** continue one-model-at-a-time runtime acceptance for hand/foot/shoulder errors, Graham, Shaman, and Native variants. Verify StClair's ten face aliases with a neutral pose and one expression in game. Keep unmatched hair joints out until their animation channels are understood.
6. 🔴 **Remaining cheats / item controls:** retest Super Harry/Power Gloves, Heroic moves, Stink Bombs after an actual equipped inventory path, idol HUD refresh, and any untested exposed controls.
7. 🔵 **UI pass:** the app uses a near-black base with faint game stone-block and carved-relief textures loaded only from the selected/detected install's `textures.arc`; the asset viewport is larger and Cheats now previews the exact selected model in its reference pose. Missing mappings show an unavailable message. No game textures were copied into the repo. Source build is complete; inspect at default/minimum sizes for visual acceptance. See [UI theme pass](ui/UI-THEME.md).

## Paused at the user's request

- ⏸️ **View-dependent FPS diagnosis:** paused 2026-10-21. Resume from [Session B measurements](SESSION-B-ONE-LAUNCH.md), where the same Pitfall process reported 15 / 54 / 15 FPS across lagging / smooth / lagging camera views.

## Verification boundary

No game was launched during this offline update. The runtime results above come from the recorded Session B run and user observations. Custom-message overlay focus/input pass-through is unverified; native prompt styling remains unmet. StClair's face aliases are source-implemented and packet-tested, but live expression behavior is unverified. Binding changes are source-complete, not runtime-accepted; item gameplay/wheel behavior still needs tests, and the FPS crash-free run still needs pause/transition acceptance. The separate view-dependent FPS investigation is paused by the user. Built-in swim-hint QuickData binding remains research. Keep the local custom Kanban current. Apply test changes only to the disposable install and save/restore its exact registry settings before binding checks.

References: [finish-first runtime queue](FINISH-FIRST-RUNTIME-FUNCTIONS.md), [session plan](TEST-SESSION-PLAN.md), [controls research](RUNTIME-U04-BINDINGS.md), [StClair retarget](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md), [item codes](PC-ITEM-CODES.md), [script lookup](ASSET-FUNCTION-LOOKUP.md).
