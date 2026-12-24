/* Pitfall's active "Map which item to ..." dialog (retail PC R00B). */
#ifndef GIZMO86_ITEM_CHOOSER_ROWS_H
#define GIZMO86_ITEM_CHOOSER_ROWS_H

enum {
    BRIDGE_CHOOSER_CENTER = 8,
    BRIDGE_CHOOSER_SLOTS = 9
};

typedef struct {
    const BYTE *node;
    BYTE *widget;
    BridgeCrystalNativeRow *stock;
    BridgeCrystalNativeRow *item;
} BridgeChooserSlot;

typedef struct {
    float x, y, width, height;
    DWORD icon;
    BOOL drawIcon;
} BridgeChooserIcon;

static BridgeChooserIcon bridge_chooser_icons[BRIDGE_CHOOSER_SLOTS];
static unsigned bridge_chooser_icon_count;
static DWORD bridge_chooser_icon_tick;
static unsigned bridge_chooser_drawn_page;
static LONG bridge_chooser_page_log;
static BOOL bridge_chooser_rejection_logged;
static BYTE *bridge_chooser_cached_owner;
static BridgeChooserSlot bridge_chooser_cached_slots[BRIDGE_CHOOSER_SLOTS];
static BOOL bridge_chooser_cached_slots_valid;
static LONG bridge_chooser_row_remap_logs;
static LONG bridge_chooser_focus_logs;
static LONG bridge_chooser_last_focus_page = -1;
static LONG bridge_chooser_last_focus_slot = -1;
static DWORD bridge_chooser_last_focus_hash;
typedef void (__thiscall *BridgeChooserUpdateFn)(void *);
static BridgeChooserUpdateFn bridge_chooser_original_update;

static BOOL BridgeChooserIsOpen(const BYTE *owner) {
    return BridgeRange(owner, 0x144, FALSE) &&
        *(const DWORD *)owner == 0x89ff50 && *(const DWORD *)(owner + 0xb4) == 2;
}

static void BridgeChooserRestoreCachedRows(void) {
    if (!bridge_chooser_cached_slots_valid) return;
    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        const BridgeChooserSlot *slot = &bridge_chooser_cached_slots[i];
        if (BridgeRange(slot->node, 0x20, TRUE) &&
            BridgeRange(slot->widget, 0x130, FALSE) &&
            *(BYTE *const *)(slot->node + 0x18) == slot->widget &&
            BridgeRange((BYTE *)slot->node + 0x1c, sizeof(slot->stock), TRUE))
            *(BridgeCrystalNativeRow **)((BYTE *)slot->node + 0x1c) = slot->stock;
    }
}

static void BridgeChooserClearCachedRows(void) {
    BridgeChooserRestoreCachedRows();
    ZeroMemory(bridge_chooser_cached_slots, sizeof(bridge_chooser_cached_slots));
    bridge_chooser_cached_owner = NULL;
    bridge_chooser_cached_slots_valid = FALSE;
}

static int BridgeChooserCachedSlotIndex(const BYTE *node, const BYTE *widget) {
    if (!bridge_chooser_cached_slots_valid) return -1;
    for (int i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        if (bridge_chooser_cached_slots[i].node == node &&
            bridge_chooser_cached_slots[i].widget == widget) return i;
    }
    return -1;
}

static void BridgeChooserCacheSlots(BYTE *owner,
    const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS]) {
    memcpy(bridge_chooser_cached_slots, slots, sizeof(bridge_chooser_cached_slots));
    bridge_chooser_cached_owner = owner;
    bridge_chooser_cached_slots_valid = TRUE;
}

/* Return the eight outer cells in the same visual order used by the overlay.
 * The center Hand/Stink Bomb cell is not part of the paged item catalog. */
static BOOL BridgeChooserReadingOrder(const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS],
    unsigned order[BRIDGE_SELECTOR_PAGE_SIZE]) {
    unsigned count = 0;
    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        if (i == BRIDGE_CHOOSER_CENTER) continue;
        if (!slots[i].widget) return FALSE;
        const float *position = (const float *)(slots[i].widget + 0x128);
        unsigned at = count;
        while (at) {
            unsigned previous = order[at - 1];
            const float *prior = (const float *)(slots[previous].widget + 0x128);
            float y = position[1] - *(const float *)(slots[i].widget + 0x88);
            float priorY = prior[1] - *(const float *)(slots[previous].widget + 0x88);
            if (y > priorY || (fabsf(y - priorY) < .001f && position[0] >= prior[0])) break;
            order[at] = previous;
            --at;
        }
        order[at] = i;
        ++count;
    }
    return count == BRIDGE_SELECTOR_PAGE_SIZE;
}

static int BridgeChooserLocalCellForSlot(const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS],
    int slotIndex) {
    if (slotIndex == BRIDGE_CHOOSER_CENTER) return BRIDGE_SELECTOR_PAGE_SIZE;
    unsigned order[BRIDGE_SELECTOR_PAGE_SIZE];
    if (slotIndex < 0 || slotIndex >= BRIDGE_CHOOSER_SLOTS ||
        !BridgeChooserReadingOrder(slots, order)) return -1;
    for (unsigned local = 0; local < BRIDGE_SELECTOR_PAGE_SIZE; ++local)
        if ((int)order[local] == slotIndex) return (int)local;
    return -1;
}

/* Native Find (0x6F3A50) starts at map+8. Each node stores two children,
 * the sprite key at +0x18 and its descriptor at +0x1C. */
static BOOL BridgeChooserReadSlots(BYTE *owner, unsigned page, BridgeChooserSlot slots[9]) {
    if (bridge_chooser_cached_slots_valid && bridge_chooser_cached_owner != owner)
        BridgeChooserClearCachedRows();
    const BYTE *pending[BRIDGE_CHOOSER_SLOTS];
    unsigned count = 1;
    unsigned found = 0;
    pending[0] = *(const BYTE **)(owner + 0x138);
    while (count) {
        const BYTE *node = pending[--count];
        if (!BridgeRange(node, 0x20, FALSE)) return FALSE;
        BYTE *widget = *(BYTE **)(node + 0x18);
        BridgeCrystalNativeRow *row = *(BridgeCrystalNativeRow **)(node + 0x1c);
        if (!BridgeRange(widget, 0x130, TRUE) || *(DWORD *)widget != 0x89e3f0) return FALSE;

        int index = BridgeChooserCachedSlotIndex(node, widget);
        BridgeCrystalNativeRow *stock = NULL;
        if (index >= 0) {
            stock = bridge_chooser_cached_slots[index].stock;
        } else if (row) {
            uintptr_t address = (uintptr_t)row;
            if (address < 0x8eeb90 || address >= 0x8eeb90 + 9u * BRIDGE_CRYSTAL_NATIVE_ROW_BYTES ||
                (address - 0x8eeb90) % BRIDGE_CRYSTAL_NATIVE_ROW_BYTES ||
                !BridgeRange(row, sizeof(*row), FALSE)) return FALSE;
            index = BridgeInventoryIndex(row->hash);
            stock = row;
        } else index = BRIDGE_CHOOSER_CENTER;
        if (index < 0 || index >= BRIDGE_CHOOSER_SLOTS || slots[index].widget) return FALSE;
        slots[index].node = node;
        slots[index].widget = widget;
        slots[index].stock = stock;
        slots[index].item = stock;
        ++found;

        for (unsigned child = 0; child < 2; ++child) {
            const BYTE *next = ((const BYTE *const *)node)[child];
            if (!next) continue;
            if (count >= BRIDGE_CHOOSER_SLOTS - found) return FALSE;
            pending[count++] = next;
        }
    }
    if (found != BRIDGE_CHOOSER_SLOTS) return FALSE;
    /* Keep a validated map from the live widgets to their retail slot rows.
     * Page changes can then replace the descriptor on the existing menu node
     * without losing the original pointer needed to restore page one. */
    BridgeChooserCacheSlots(owner, slots);
    /* Page item identity is page number plus local visual position, never the
     * retail item's semantic index or an assumed global selection number. */
    if (page) {
        unsigned order[BRIDGE_SELECTOR_PAGE_SIZE];
        if (!BridgeChooserReadingOrder(slots, order)) return FALSE;
        for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i)
            slots[i].item = NULL;
        for (unsigned i = 0; i < BRIDGE_SELECTOR_PAGE_SIZE; ++i) {
            BridgeCrystalNativeRow *item = BridgeSelectorItemAt(page * BRIDGE_SELECTOR_PAGE_SIZE + i);
            if (item) slots[order[i]].item = item;
        }
    }
    BridgeCrystalNativeRow *visibleRows[BRIDGE_SELECTOR_PAGE_SIZE] = { 0 };
    if (page)
        for (unsigned i = 0; i < BRIDGE_SELECTOR_PAGE_SIZE; ++i)
            visibleRows[i] = slots[i].item;
    BridgeSelectorPublishPagedRows(page, page ? visibleRows : NULL);
    return TRUE;
}

static BOOL BridgeChooserWriteNativeRows(const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS]) {
    unsigned changed = 0;
    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        const BridgeChooserSlot *slot = &slots[i];
        if (!BridgeRange(slot->node, 0x20, TRUE) ||
            !BridgeRange(slot->widget, 0x130, FALSE) ||
            *(BYTE *const *)(slot->node + 0x18) != slot->widget ||
            !BridgeRange((BYTE *)slot->node + 0x1c, sizeof(slot->item), TRUE)) return FALSE;
    }
    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        BridgeCrystalNativeRow **row = (BridgeCrystalNativeRow **)((BYTE *)slots[i].node + 0x1c);
        if (*row != slots[i].item) {
            *row = slots[i].item;
            ++changed;
        }
    }
    if (changed && InterlockedIncrement(&bridge_chooser_row_remap_logs) <= 16)
        Log("item chooser native rows mapped: page=%u changed=%u", BridgeSelectorPage() + 1, changed);
    return TRUE;
}

static int BridgeChooserFocusedSlot(const BYTE *owner,
    const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS]) {
    void *anchor = *(void *const *)(owner + 0x124);
    if (!anchor) return -1;
    for (int i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        if (*(void *const *)(slots[i].widget + 0xdc) == anchor) return i;
    }
    return -1;
}

static void BridgeChooserSetFocusedSelection(BYTE *owner,
    const BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS]) {
    if (!BridgeRange(owner + 0x13c, 5, TRUE)) return;
    int focus = BridgeChooserFocusedSlot(owner, slots);
    if (focus < 0) return;
    unsigned page = BridgeSelectorPage();
    int localCell = BridgeChooserLocalCellForSlot(slots, focus);
    BridgeCrystalNativeRow *selected = NULL;
    if (page == 0) {
        selected = slots[focus].stock;
    } else if (localCell >= 0 && localCell < (int)BRIDGE_SELECTOR_PAGE_SIZE) {
        selected = BridgeSelectorItemAt(page * BRIDGE_SELECTOR_PAGE_SIZE + (unsigned)localCell);
    }
    *(BridgeCrystalNativeRow **)(owner + 0x13c) = selected;
    owner[0x140] = (focus == BRIDGE_CHOOSER_CENTER || selected) ? 0 : 1;
    DWORD hash = selected ? selected->hash : 0;
    if (page != (unsigned)InterlockedCompareExchange(&bridge_chooser_last_focus_page, -1, -1) ||
        focus != (int)InterlockedCompareExchange(&bridge_chooser_last_focus_slot, -1, -1) ||
        hash != bridge_chooser_last_focus_hash) {
        InterlockedExchange(&bridge_chooser_last_focus_page, (LONG)page);
        InterlockedExchange(&bridge_chooser_last_focus_slot, focus);
        bridge_chooser_last_focus_hash = hash;
        if (InterlockedIncrement(&bridge_chooser_focus_logs) <= 32)
            Log("item chooser focus: page=%u cell=%d row=%p hash=%08lX", page + 1,
                localCell >= 0 ? localCell + 1 : -1, selected, (unsigned long)hash);
    }
}

static BOOL BridgeChooserCaptureIcon(const BYTE *widget, DWORD icon, BOOL drawIcon) {
    /* EUIShaderIcon stores its normalized left/bottom origin and dimensions. */
    const float *origin = (const float *)(widget + 0x128);
    float width = *(const float *)(widget + 0x80);
    float height = *(const float *)(widget + 0x88);
    if (bridge_chooser_icon_count >= ARRAYSIZE(bridge_chooser_icons) ||
        !isfinite(origin[0]) || !isfinite(origin[1]) ||
        !(width > 0 && width < .2f && height > 0 && height < .2f) ||
        !(origin[0] > 0 && origin[0] < 1 && origin[1] > 0 && origin[1] < 1))
        return FALSE;
    BridgeChooserIcon *art = &bridge_chooser_icons[bridge_chooser_icon_count++];
    *art = (BridgeChooserIcon){ origin[0], origin[1] - height, width, height, icon, drawIcon };
    return TRUE;
}

static void BridgeSelectorRenderMapping(void *instance, void *context, void *mode,
                                        BridgeHudPositionRenderFn render) {
    BYTE *owner = instance;
    BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS] = { 0 };
    unsigned previousPage = bridge_chooser_drawn_page;
    bridge_chooser_icon_count = 0;
    bridge_chooser_drawn_page = 0;
    bridge_chooser_icon_tick = 0;
    if (!BridgeChooserIsOpen(owner)) {
        BridgeChooserClearCachedRows();
        BridgeSelectorInvalidatePagedRows();
        InterlockedExchange(&bridge_selector_page_index, 0);
        InterlockedExchange(&bridge_selector_notice_page, -1);
        InterlockedExchange(&bridge_selector_menu_render_tick, 0);
        render(instance, context, mode);
        return;
    }
    BridgeSelectorNoteMenuRender();
    unsigned page = BridgeSelectorPage();
    if (!page) {
        BridgeSelectorInvalidatePagedRows();
        render(instance, context, mode);
        return;
    }
    if (!BridgeChooserReadSlots(owner, page, slots)) {
        BridgeSelectorInvalidatePagedRows();
        if (!bridge_chooser_rejection_logged) {
            bridge_chooser_rejection_logged = TRUE;
            Log("item chooser: visible grid did not match the verified nine stock slots");
        }
        render(instance, context, mode);
        return;
    }

    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        BOOL hand = i == BRIDGE_CHOOSER_CENTER;
        DWORD icon = slots[i].item ? slots[i].item->hash : 0;
        if (!BridgeChooserCaptureIcon(slots[i].widget, icon, slots[i].item != NULL || hand)) {
            bridge_chooser_icon_count = 0;
            if (!bridge_chooser_rejection_logged) {
                const float *origin = (const float *)(slots[i].widget + 0x128);
                bridge_chooser_rejection_logged = TRUE;
                Log("item chooser: unsupported artwork origin %.4f %.4f for slot %u", origin[0], origin[1], i);
            }
            render(instance, context, mode);
            return;
        }
    }

    render(instance, context, mode);
    bridge_chooser_icon_tick = GetTickCount();
    bridge_chooser_drawn_page = page;
    if (previousPage != page && ++bridge_chooser_page_log <= 16)
        Log("item chooser: visible grid page %u applied with %u replacement icons",
            page + 1, bridge_chooser_icon_count);
}

static void __fastcall BridgeChooserUpdate(void *instance, void *unused) {
    (void)unused;
    BYTE *owner = instance;
    if (!BridgeChooserIsOpen(owner)) {
        BridgeChooserClearCachedRows();
        BridgeSelectorInvalidatePagedRows();
        InterlockedExchange(&bridge_selector_page_index, 0);
        InterlockedExchange(&bridge_selector_notice_page, -1);
        InterlockedExchange(&bridge_selector_menu_render_tick, 0);
        bridge_chooser_original_update(instance);
        return;
    }
    unsigned page = BridgeSelectorPage();
    BridgeChooserSlot slots[BRIDGE_CHOOSER_SLOTS] = { 0 };
    if (!BridgeChooserReadSlots(owner, page, slots)) {
        BridgeSelectorInvalidatePagedRows();
        BridgeChooserClearCachedRows();
        bridge_chooser_original_update(instance);
        return;
    }
    if (!BridgeChooserWriteNativeRows(slots)) {
        BridgeSelectorInvalidatePagedRows();
        BridgeChooserClearCachedRows();
        bridge_chooser_original_update(instance);
        return;
    }
    if (!page) BridgeSelectorInvalidatePagedRows();
    BridgeChooserSetFocusedSelection(owner, slots);
    bridge_chooser_original_update(instance);
    if (!BridgeChooserIsOpen(owner) || BridgeSelectorPage() == 0) {
        BridgeSelectorInvalidatePagedRows();
    } else {
        /* The page's row pointers must remain installed after native focus
         * handling; confirm consumes the selected row on this owner. */
        BridgeChooserWriteNativeRows(slots);
        BridgeChooserSetFocusedSelection(owner, slots);
    }
}

static void BridgeSelectorInstallMappingUpdate(void) {
    if (bridge_chooser_original_update) return;
    void **slot = (void **)(uintptr_t)0x89ff7c;
    const BYTE expected[] = {0x55,0x8b,0xec,0x83,0xec,0x10,0x89,0x4d,0xf4};
    const BYTE *function = (const BYTE *)(uintptr_t)0x5c9fa0;
    if (!BridgeRange(slot, sizeof(*slot), FALSE) || *slot != (const void *)function ||
        !BridgeRange(function, sizeof(expected), FALSE) ||
        memcmp(function, expected, sizeof(expected))) return;
    DWORD protection, ignored;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) return;
    bridge_chooser_original_update = (BridgeChooserUpdateFn)*slot;
    InterlockedExchangePointer((PVOID volatile *)slot, (PVOID)BridgeChooserUpdate);
    VirtualProtect(slot, sizeof(*slot), protection, &ignored);
    Log("item chooser: installed live mapping update for the visible grid");
}

#endif

