# Item chooser page trace — 2026-11-27

## RC144 selection and visual correction

Page-two item descriptors now remain mapped in the active chooser tree so later focus and confirm callbacks resolve the added item instead of the original row. The update hook also writes the focused page-two descriptor into the chooser's selected-item field before and after native focus handling. The mapping is restored when returning to page one or closing the chooser. Replacement icons are assigned to grid cells in screen reading order; opaque tile backing hides the original first-page artwork, and the D3D overlay retains its latest frame data to prevent draw-to-draw flicker.

RC144 compiled successfully. In-game centering, flicker, and successful assignment still require visual/gameplay confirmation.

## Active chooser correction (RC142)

The active retail PC R00B "Map which item to ..." dialog uses vtable 0x89FF50, update 0x5C9FA0, and render 0x5CA1E0. This follows from the constructor at 0x5C8220 and the vtable cells in the unpacked module identified in RUNTIME-R00B.md. The legacy row list described below belongs to a separate menu.

The active dialog's constructor inserts eight stock item widgets and either Hand or Stink Bomb into a tree at owner +0x130. The selected widget's definition matches owner +0x124. The native focus routine 0x5CB060 resolves the corresponding item into +0x13C, which is what the confirmation callback submits to the quick-slot setter 0x505D40. A null descriptor clears that quick slot. Page 1 uses the native rows. Later pages reuse the actual grid coordinates, draw owned extras, block blank entries, and use Hand at the center. When the original center is Stink Bomb, the Hand artwork is read from icon_inv_emptyhands in the selected install's PC textures.arc.

In-game acceptance: own the PogoStilt and Magic Crystal, open the item chooser, switch to page 2 with ], check the new icons, and assign one. Press [ to return to the original rows without closing the chooser. Use Hand on page 2 to clear a quick slot. Repeat with Stink Bomb owned to exercise its center-artwork replacement.

## Historical analysis and experiments

## Native construction path and live page update

Static analysis of the PC executable identifies the chooser mapping constructor as `EUIHudInventoryMapping` at `0x5BF720`. At `0x5BFD3C`, it calls the native selector population routine `0x506880` with the inventory object and a local list header. The constructor then walks that list, constructs one row widget per descriptor, stores the descriptor pointer in each row, and attaches the rows to the dialog's UI containers. The visible grid is therefore built from a list during dialog construction.

The mapping-dialog constructor (`0x5BFD3C`) and legacy selector refresh path (`0x5D42AC`) call the native population routine. Gizmo hooks both sites and leaves the nine-entry save-backed table untouched. A new mapping dialog is deliberately constructed on page one, with its nine item rows already allocated.

Page Up/Down now changes the process-local page index. Before the open mapping dialog renders each frame, Gizmo walks its nine existing item rows and changes each row's item descriptor and label using `page * 8 + rowIndex`. The eight outer rows form the paged array; the center row is handled separately, showing Stink Bomb on page one and an empty descriptor on later pages. If the old focused row becomes blank, focus moves to the first available item on the new page. The player should not have to close and reopen the chooser.

The native shim writes `GIZMO86_ITEM_PAGE2` notices with the selected page and page count. Gizmo's desktop overlay displays that through the existing Pitfall-style message. The old “close and reopen” hint and constructed-page field are removed. This source change has not been built or tested in-game; whether the game refreshes every item icon from the updated descriptor remains a runtime acceptance item.

## Earlier runtime evidence

RC89 confirmed that Page Up/Down key events and the process-local page counter change, but no `BridgeCrystalPopulateSelector` callback is reached while the visible `Map which item to ...?` dialog is open. This motivated the in-place row update above. The new update is source-only and needs a game run to confirm visible icons and successful selection on each page.

The earlier diagnostic helper was built with `GIZMO_INVENTORY_WHEEL_TRACE`. It forwarded the original mapping-menu render and recorded, with bounded samples:

- the mapping UI object's first 128 bytes (read-only, once per owner);
- row/object lookup hashes requested on the mapping render thread;
- the existing native selector-population callbacks, if they occur;
- the current page at each lookup.

That initial run observed 480 mapping renders of one owner, Page Up/Down requests changing the counter, no row lookups on that render thread, and no selector-population callback. It had no extra items owned, so its page count stayed at `1/1` and it could not exercise page two. The trace also found readable child pointers at offsets `+0x64` and `+0x68`, and captured bounded samples of both. These are historical diagnostics from before the constructor population hook was added; they are not evidence that the current source has been tested with both pages.

The earlier trace was used to locate the constructor/population path above. No owner fields or game data are written by the trace. The page notice is rendered by Gizmo's existing gameplay-message overlay, not by Pitfall's handwritten font.

## Latest user-visible result and remaining diagnosis

The latest user report says the page indicator is visible, but changing pages still leaves the same item choices on screen. This supersedes the earlier assumption that descriptor/label mutation was sufficient for the visible grid. Source review shows that reconciliation updates the row's selection descriptor and label, and only creates or removes the generic row child when it is absent or present. It does not prove that an existing child icon is rebuilt for a different item. The current game log contains the registry hooks installed at startup but no chooser-open, page-change, or row-refresh records, so it cannot identify whether the failure is row discovery, item identity, child-icon refresh, or game-side redraw order.

The native helper emits a bounded row-level record only when the page or owner changes: target item hash, old/new descriptor addresses, old/new child addresses, and whether the setter changed the row. This diagnostic does not write additional game memory. A source-only follow-up now removes the existing native mark child and recreates the same generic mark after an item descriptor changes, using the already-used native `SetRowMark` call. It does **not** pass the item hash to that method. For pages 2+, the center target is now null so the shared setter selects the local empty/Hand descriptor and removes the previous Stink Bomb child. This is a grounded retry using the existing row-construction path, not proof that the mark is item-specific or that Pitfall refreshes the row as expected. No build or game check was made.

## Page notice style fallback — source correction

Chooser page notices now request the shared Pitfall-style hint renderer explicitly. If the selected installation's Pitfall font or parchment resource cannot be read, the page notice is withheld instead of silently falling back to Gizmo's generic top banner. The shared hint renderer centers the game-font text on the parchment near the lower part of the viewport. This prevents a fallback notice from masquerading as the requested in-game style. The row-icon refresh remains unresolved, and the appearance of this change has not been checked in-game.

The native helper also previously rewrote the same page notice every 250 ms while the chooser was open. Since Gizmo treats each atomic notice file as a new message, that could continually restart its animation and lifetime. The helper now emits once on first render of an open paged chooser and then only on a page change; reopening the chooser resets that one-shot state. This removes the repeated-notice source in code, but still needs a runtime check after the next authorized build.

The RC139 user log shows the mapping draw and page changes through 1/2 and 2/2, with no corresponding row-update records. The R00B flat module confirms that the mapping constructor allocates row type 0x89E988, inserts those row pointers into the list at owner +0x2CC through 0x6F5580, and uses node +8 as the next pointer. RC141 reports bounded reasons when the live row walker rejects that list or its rows. It reuses the registry's startup fingerprint gate instead of rehashing the executable in the renderer. The visible grid refresh remains open pending that evidence.

