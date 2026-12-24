# Item chooser capacity research — 2026-11-27

## Finding

Pitfall's stock ownership table is a fixed nine-row structure: eight ordinary item rows plus the special Stink Bomb row. The helper validates those nine rows and counts ordinary ownership separately. The player's hand is not represented as another owned row in this path; it is a selector/UI state.

Gizmo already avoids extending that fixed table for session-only items. `crystal_native_registry.h` intercepts the verified selector population call, lets Pitfall build its native list, then appends process-owned Pogo and Magic Crystal descriptors through the game's list-append routine. The stock rows and save enumeration remain unchanged. This demonstrates that the selector's data list can accept additional entries; it does **not** prove that its visible eight-position radial layout can display an unlimited number without overlap or clipping.

Keep these layers separate:

- **Owned item descriptors:** 9 stock rows; do not write past the table or change its stride/count.
- **Selector entries:** native list populated by Pitfall, with custom rows appended by Gizmo.
- **Quick/equipped references and HUD wheel:** separate runtime state and rendering owners; not extra owned-item rows.

## Recommended direction

Build a paged selector that keeps the game's existing radial layout and shows up to eight regular choices on each page. Add a small page indicator and next/previous navigation, while leaving Pitfall's nine-row ownership and save structures untouched. Generalize the existing custom descriptor path rather than allocating new rows inside the retail table.

Each added choice still needs a stable identity, a compatible item object/factory, an icon, correct equip/use behavior, and safe removal/destruction. Persist the chooser definition in Gizmo's profile; do not assume custom ownership belongs in Pitfall's save file.

## First in-game paging implementation

The native selector population path filters the eight stock outer choices separately from session-only entries. Stink Bomb is available in the center on page one only. Pages 2+ omit that special center item so Pitfall can show its native Hand icon for an empty center choice. Owned Pogo and Magic Crystal entries are placed on page two; the existing nine-row save-backed table and four quick slots are unchanged. The D3D helper marks the actual `EUIHudInventoryMapping` chooser as active and adds the page badge.

The first navigation input is the dedicated **Page Up / Page Down** key pair, read from Windows keyboard state only while the chooser has rendered recently. It leaves the four directional item-selection keys untouched. Page changes update the process-local page state. The initial version depended on the chooser's next native population call and could only update the page indicator while the chooser remained open.

The page-two center Hand behavior is built into source by assigning the local empty/Hand descriptor and clearing the old center child mark, but still needs in-game confirmation. A page transition also now recreates an existing native row mark after changing that row's descriptor; this reuses the current generic mark key and does not yet establish that each item has a distinct icon. Page navigation remains keyboard-only. The `INVENTORY_PREV/NEXT` codes below are still candidates for matching the book's native page controls; their physical bindings and consumer are unknown. Don't claim gamepad paging or same-as-book controls until that route is verified.

### RC88 input and indicator correction

The RC87 report said Page Up/Down did nothing and no page marker was visible. RC88 added the chooser state block and Windows key polling, but tied both to the separate `EUIInventoryMenu` render. The actual `Map which item to ...?` screen renders through `EUIHudInventoryMapping`, so that freshness check expired while the chooser was open.

### RC89 chooser-render correction

RC89 marks the actual `EUIHudInventoryMapping` render as an active chooser, keeps Page Up/Down polling limited to the focused game while that render is recent, and places the page badge near the top center of the game view. Gameplay acceptance is still needed for the key response and native list rebuild. If the label changes but the item grid does not, the native selector population call is a separate remaining issue.

### RC89 run result before the in-place update

The RC89 log records Page Up/Down and page requests changing between `1/2` and `2/2`, so input and page-state handling work. It records no `item chooser population` call while the `Map which item to ...?` dialog is open. That historical build therefore showed only a changing badge. The later source revision below updates the existing rows directly; its visible result still needs an in-game check.

### In-place row update — source revision

The mapping renderer now checks the selected page before drawing and rewrites the descriptor pointer and display label on the chooser's nine existing rows. The eight outer rows use an index offset of `page * 8`; the center row remains a separate Stink Bomb/empty-Hand entry. Focus is moved if it would otherwise remain on a blank row. The page notice now only carries the current page and total count, and the overlay no longer instructs the player to reopen the chooser. This source change has not been built or checked in Pitfall; visual icon refresh and item selection still need runtime confirmation.

### Live row reconciliation follow-up — source revision

The mapping dialog can retain the same owner and page while Pitfall rebuilds its native rows after an inventory/ownership refresh. The previous early return used only `(owner, page)`, so it could leave reused row descriptors stale until the owner or page changed. The renderer now validates the nine row descriptors on each draw and updates only rows whose descriptor or item marker actually differs. This keeps the normal render path idempotent and avoids re-running the game's label/icon setter every frame. Focus is moved only on a genuine page/owner transition, not during routine row reconciliation. This is a source-level correction; live chooser visuals, item selection, Hand behavior, and Stink Bomb ownership still require gameplay acceptance.

Stink Bomb removal remains implemented through Pitfall's native `Remove` routine and verified ownership/hotbar readback. If the native routine reports failure despite clearing the ownership row, Gizmo accepts the verified readback and keeps a throttled reconciliation active. No save-table layout changes were made in this follow-up.

### Native paging input lead

The action descriptor inventory in [`GAME-RUNTIME.md`](GAME-RUNTIME.md#2026-11-20-addendum-debug-actions-within-the-descriptor-initializer) names `INVENTORY_PREV` (`0x19`) and `INVENTORY_NEXT` (`0x1A`). These remain the preferred eventual controls because they match the native action naming. The current evidence only establishes that the PC executable registers these semantic action names and codes. It does not establish a physical keyboard/gamepad binding, the input-query routine that consumes the codes, or a page/index field in the item chooser. The separate `k0_*` settings table does not yet map to these semantic codes.

The source-only Page Up/Down pass is a safe fallback, not proof that the native action route is mapped. The remaining work is to verify live list refresh, then replace or supplement the fallback with `INVENTORY_PREV/NEXT` and a gamepad route if Pitfall supports them.

## Jira scope

- G86-54 — Player loadout and live item-choice UI
- G86-45 — Item switching beyond four slots and Stink Bomb access

These tickets are still open. G86-45 combines beyond-four selection with Stink Bomb access; the user's RC85 report marked Stink Bomb removal as passing, so that slice can be treated as accepted while chooser expansion remains open.

This candidate is for user testing only. Runtime behavior and page navigation have not been verified by the build process.
