# PC live amount compatibility profiles

Gizmo resolves health/canteen controls through a capability-specific layout profile in
`PcLiveAmountProfiles`. Each profile specifies its player and canteen roots, expected
virtual tables, field offsets, lifecycle fields, and any required loaded-image anchors.
The executable hash selects a reviewed profile. Unknown hashes remain disabled.
Other controls and native helper hooks have their own verification requirements.

## DaveUltra PC reference

The archived original file recovered from the copied Ghidra program has SHA-256
`9488B76DB09521080D5C0B7B0DBE681BD070842B9BF671B4C8FD573243C6CBEA`.
Its preferred image base is `0x400000` and image size is `0x55B000`.
Ghidra's health setter and getters access `+0x638` and `+0x634`; the player
reference at `0x4E9D54` uses `0x917034`. The canteen factory is registered
at `0x85340F`, and its constructor installs vtable `0x86DCB0`. The canteen
implementation initializes and accesses `+0x78` and `+0x7C`.

Eight anchors in the profile matched the archived PE bytes. The amount service also
checks those bytes in the running image, the image base, object vtables, state and
value ranges before using the profile. This profile does not use the native helper
for amount edits. HUD refresh is unavailable because the native bridge has not
been validated for this executable. Retail profiles retain their matching-helper
requirement. A live game test is still required.

For a new 32-bit PE, `gizmo86 runtime find-health <image.exe>` reports candidate
health accessor and virtual-table locations from a bounded static inspection.
It can locate the same accessor pattern at different addresses. Results are
research hints and do not enable live access or establish the player root.

The Ghidra export scripts in `scripts/research/ghidra` list named functions,
export bounded disassembly/decompilation and inspect existing references from a
copied project. The local research output is under
`artifacts/research/pc-9488b76d-crosswalk` and contains no shipped dependency.

## Adding another build

Identify the exact executable and compare the relevant function behavior, pointer
roots, object layout, lifecycle and loaded code. Add a separate reviewed profile
and bounded runtime anchors for each supported capability. Verify readback and
recovery on a disposable game before describing it as live-tested. A matching
function name or a similar byte pattern alone is insufficient to authorize writes.
Inventory, teleports, character switching and native bridge features require their
own crosswalks and live checks.
