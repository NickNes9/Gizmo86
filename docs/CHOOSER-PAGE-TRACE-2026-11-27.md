# Item chooser page trace — 2026-11-27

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
