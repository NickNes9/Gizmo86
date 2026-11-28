# PC item award and Shaman purchase event research — 2026-11-24

## Result

Gizmo now reports sampled idol-balance increases and decreases with the cause left unknown.
It does not claim those observations are idol pickups or Shaman purchases. Source review found
stronger hooks that may support attribution later, but the available evidence is not sufficient
to label either a `CollectItem` call or a Shaman message as a completed purchase.

## Natural inventory awards

Gizmo's existing guarded live-item-randomizer hook patches two calls to `CollectItem` only after
the exact supported executable fingerprint, inventory signatures, call bytes, and resolved target
match:

| Call site | Function | Bytes |
|---|---|---|
| `0x004E9E51` | Script `HarryAddInventoryItem` award | `E8 1A C3 01 00` |
| `0x00598036` | `EITreasureIdol` pickup award | `E8 35 E1 F6 FF` |
| target `0x00506170` | Game-owned `CollectItem` | resolved from both sites |

The wrapper preserves the `__fastcall` detour / `__thiscall` original ABI and invokes Pitfall's
original routine. It is installed when a live item-policy request is processed. With the policy
inactive, it simply forwards the original item hash. It currently publishes no item-acquisition
event to Statistics.

If this hook is reused for statistics, an invocation must initially be described as an award call,
not a successful new pickup. The same item can be awarded by both paths, may already be owned, or
may not change an ownership field. Any future `ItemAcquired` event should be emitted only after
verified post-call ownership changes for a mapped row, and the two sources need deduplication.
This would still cover only these two call sites; it would not establish all item grants.

## Shaman purchase messages

The preserved PC mod source maps `EPauseMain::Message` at `0x0052C590` to these Shaman message
IDs:

| Message | Purchase request |
|---:|---|
| `0x89` | Health |
| `0x8A` | Canteen |
| `0x8B` | Smash Strike |
| `0x8C` | Super Sling |
| `0x8D` | Breakdance |
| `0x8E`–`0x91` | Map notes |
| `0x9C` | Mystery Item |

Upstream replaces a vtable cell at `0x0088E484`. Its sample event fires before the original
message handler. The upstream `hasEnoughIdols()` check establishes eligibility, not successful
completion. Gizmo now has a passive diagnostic observer that lets Pitfall run the original handler
once, then compares the relevant health, canteen, or move field and idol count.

### Follow-up guard audit

The archived function signature is `void __thiscall EPauseMain_Message(self, messageID, param1, param2)`.
Its candidate retail cell is absolute `0x0088E484` (RVA `0x0048E484` at the supported image base),
and its expected original function is `0x0052C590` (RVA `0x0012C590`). Gizmo's new hook uses the
full supported-executable SHA-256 fingerprint, readable/writable range checks, and an exact match
against that original vtable pointer before patching. A `__fastcall` bridge preserves the x86
`thiscall` register/stack layout and forwards every argument unchanged. It observes messages
`0x89`–`0x8D` only; `param1` stays opaque and Mystery Item `0x9C` stays excluded due to the prior
crash report. There is no separate function-byte signature in this hook, so the whole-image hash
and expected cell target are its guards.

The hook records pre/post snapshots in the native helper log and labels immediate expected reward
change and idol debit separately. Each snapshot includes a monotonic `GetTickCount` value for
ordering events within the current Pitfall process. Health and canteen values are accepted only
within the desktop reader's verified 1–10 range, and the idol amount is read as a byte to match the
verified desktop reader.
A `void` return, request message, or single balance change alone
does not prove a completed purchase. If the game applies rewards later than the original message
handler, these immediate snapshots will show the request but not its eventual result. The hook
does not yet create a typed Statistics event or claim a purchase.

## Current safe observation

The `Gizmo.Next` Statistics ledger now uses `IdolBalanceChangeTracker` only when runtime telemetry
reports `IsLoading == false`. It stores sampled balance changes with a direction and absolute
quantity, resets baselines across load, level, process, and Gizmo-cheat boundaries, and shows the
two directions in Statistics/CSV. A decrease could be a purchase, another cost, or a game-side
change; the event deliberately records no cause. Sampling can merge several balance changes or
miss a brief change that returns to its old value between reads.

No purchase was confirmed by this hook yet. The hook and address/type corrections are source-only;
no build, game launch, or live capture was performed for the observer or current Statistics
integration. No Ghidra was used.
