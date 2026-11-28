/* Extends Pitfall's native selector with process-local item descriptors.
 * Stock rows, quick slots, and save data remain untouched. */
#ifndef GIZMO86_CRYSTAL_NATIVE_REGISTRY_H
#define GIZMO86_CRYSTAL_NATIVE_REGISTRY_H

#include "crystal_native_item.h"

#define BRIDGE_CRYSTAL_NATIVE_ROW_BYTES 0x1cu
#define BRIDGE_CRYSTAL_NATIVE_LOOKUP_OBJECT 0x00506ed0u
#define BRIDGE_CRYSTAL_NATIVE_LOOKUP_ROW 0x00506f40u
#define BRIDGE_CRYSTAL_NATIVE_SELECTOR_CALL 0x005d42acu
#define BRIDGE_CRYSTAL_NATIVE_MAPPING_CONSTRUCTOR_CALL 0x005bfd3cu
#define BRIDGE_CRYSTAL_NATIVE_APPEND 0x006f5580u
#define BRIDGE_CRYSTAL_NATIVE_SELECTOR_POPULATE 0x00506880u

typedef struct {
    DWORD factory;
    DWORD object;
    const char *name;
    DWORD hash;
    DWORD unknown;
    DWORD owned;
    DWORD unlockHash;
} BridgeCrystalNativeRow;

static const char bridge_crystal_native_name[] = "Magic Crystal";
static BridgeCrystalNativeRow bridge_crystal_extra_row;
static BridgeCrystalNativeRow bridge_pogo_item_row;
#define BRIDGE_POGO_ITEM_KEY 0x6f197892u
#define BRIDGE_POGO_OWNERSHIP_KEY 0x092c9cc2u /* gizmo86_pogostilt_owned */
static DWORD bridge_pogo_item_vtable[0x94 / sizeof(DWORD)];
static volatile LONG bridge_pogo_item_owned;

static DWORD __fastcall BridgePogoItemCategory(void *item, void *unused) {
    (void)item;
    (void)unused;
    return 0;
}

static void *__fastcall BridgePogoDescribeItem(void *item, void *unused) {
    (void)item;
    (void)unused;
    return &bridge_pogo_item_row;
}

static void *__fastcall BridgePogoDestroyItem(void *item, void *unused, DWORD flags) {
    (void)unused;
    if (bridge_pogo_item_row.object == (DWORD)(uintptr_t)item) {
        bridge_pogo_item_row.object = 0;
        bridge_pogo_item_row.owned = 0;
        InterlockedExchange(&bridge_pogo_item_owned, 0);
    }
    typedef void *(__thiscall *DestroyFn)(void *, DWORD);
    return ((DestroyFn)(uintptr_t)0x5078a0)(item, flags);
}

static void *__cdecl BridgePogoCreateInventoryItem(void) {
    typedef void *(__cdecl *AllocateFn)(DWORD, DWORD);
    typedef void *(__thiscall *ConstructFn)(void *);
    const DWORD *base = (const DWORD *)(uintptr_t)0x882ab8;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!harry || !BridgeRange(base, sizeof(bridge_pogo_item_vtable), FALSE) ||
        base[0] != 0x5078a0 || base[0x34 / 4] != 0x8238bb || base[0x38 / 4] != 0x8238bb) return NULL;
    void *item = ((AllocateFn)(uintptr_t)0x617d70)(0xa0, 16);
    if (!item) return NULL;
    ZeroMemory(item, 0xa0);
    ((ConstructFn)(uintptr_t)0x506ff0)(item);
    memcpy(bridge_pogo_item_vtable, base, sizeof(bridge_pogo_item_vtable));
    bridge_pogo_item_vtable[0] = (DWORD)(uintptr_t)BridgePogoDestroyItem;
    bridge_pogo_item_vtable[0x34 / 4] = (DWORD)(uintptr_t)BridgePogoItemCategory;
    bridge_pogo_item_vtable[0x38 / 4] = (DWORD)(uintptr_t)BridgePogoDescribeItem;
    *(DWORD *)item = (DWORD)(uintptr_t)bridge_pogo_item_vtable;
    *(BYTE **)((BYTE *)item + 0x20) = harry;
    return item;
}

static void *BridgePogoLookupRow(void) {
    return InterlockedCompareExchange(&bridge_pogo_item_owned, 0, 0) ? &bridge_pogo_item_row : NULL;
}

static void *BridgePogoLookupItem(void) {
    return BridgePogoLookupRow() ? (void *)(uintptr_t)bridge_pogo_item_row.object : NULL;
}

typedef void *(__cdecl *BridgeCrystalHashLookupFn)(DWORD hash);
typedef void (__thiscall *BridgeCrystalSelectorPopulateFn)(void *inventory, void *list);
typedef void *(__thiscall *BridgeCrystalAppendFn)(void *list, void *row);

static BridgeCrystalHashLookupFn bridge_crystal_original_object_lookup;
static BridgeCrystalHashLookupFn bridge_crystal_original_row_lookup;
static BYTE *bridge_crystal_object_trampoline;
static BYTE *bridge_crystal_row_trampoline;
static volatile LONG bridge_crystal_native_registry_installed;
static volatile LONG bridge_crystal_native_registry_lock;
static volatile LONG bridge_crystal_selector_append_count;
static volatile LONG bridge_crystal_selector_thread_id;
static volatile LONG bridge_crystal_selector_pogo_row_seen;
static volatile LONG bridge_crystal_selector_crystal_row_seen;
static volatile LONG bridge_crystal_selector_duplicate_log_count;
static volatile LONG bridge_selector_page_index;
static volatile LONG bridge_selector_population_page;
static volatile LONG bridge_selector_population_count;
static volatile LONG bridge_selector_population_logs;
static volatile LONG bridge_selector_menu_render_tick;
static volatile LONG bridge_selector_page_change_logs;
static volatile LONG bridge_selector_live_refresh_logs;
static volatile LONG bridge_selector_live_mapping_owner;
static volatile LONG bridge_selector_live_mapping_page = -1;
static volatile LONG bridge_selector_prev_was_down;
static volatile LONG bridge_selector_next_was_down;
static volatile LONG bridge_selector_key_logs;
static BridgeCrystalNativeRow bridge_selector_empty_row;
static unsigned BridgeSelectorPageCount(void);
static unsigned BridgeSelectorPage(void);
static void BridgeSelectorNoteMenuRender(void);
#ifdef GIZMO_INVENTORY_WHEEL_TRACE
static volatile LONG bridge_selector_mapping_trace_thread_id;
static volatile LONG bridge_selector_mapping_trace_owner;
static volatile LONG bridge_selector_mapping_trace_owner_logs;
static volatile LONG bridge_selector_mapping_trace_lookup_logs;

static void BridgeSelectorTraceDumpWords(const char *label, const void *address) {
    if (!address || !BridgeRange(address, 0x100, FALSE)) {
        Log("chooser trace child: %s ptr=%p unreadable", label, address);
        return;
    }
    const DWORD *words = (const DWORD *)address;
    Log("chooser trace child: %s ptr=%p vtable=%08lX; 256-byte read-only sample",
        label, address, (unsigned long)words[0]);
    for (unsigned offset = 0; offset < 0x100; offset += 0x20) {
        if (!BridgeRange((const BYTE *)address + offset, 0x20, FALSE)) break;
        Log("chooser trace child %s +%03lX: %08lX %08lX %08lX %08lX %08lX %08lX %08lX %08lX",
            label, (unsigned long)offset,
            (unsigned long)words[offset / 4 + 0], (unsigned long)words[offset / 4 + 1],
            (unsigned long)words[offset / 4 + 2], (unsigned long)words[offset / 4 + 3],
            (unsigned long)words[offset / 4 + 4], (unsigned long)words[offset / 4 + 5],
            (unsigned long)words[offset / 4 + 6], (unsigned long)words[offset / 4 + 7]);
    }
}

static void BridgeSelectorTraceLookup(const char *kind, DWORD hash, void *row) {
    if ((DWORD)InterlockedCompareExchange(&bridge_selector_mapping_trace_thread_id, 0, 0) != GetCurrentThreadId())
        return;
    LONG sample = InterlockedIncrement(&bridge_selector_mapping_trace_lookup_logs);
    if (sample <= 96)
        Log("chooser trace lookup: sample=%ld kind=%s hash=%08lX row=%p page=%u/%u",
            (long)sample, kind, (unsigned long)hash, row,
            BridgeSelectorPage() + 1, BridgeSelectorPageCount());
}

static void BridgeSelectorTraceMappingBegin(void *owner) {
    InterlockedExchange(&bridge_selector_mapping_trace_thread_id, (LONG)GetCurrentThreadId());
    BridgeSelectorNoteMenuRender();
    LONG previous = InterlockedExchange(&bridge_selector_mapping_trace_owner, (LONG)(uintptr_t)owner);
    if ((void *)(uintptr_t)previous == owner ||
        InterlockedIncrement(&bridge_selector_mapping_trace_owner_logs) > 4 ||
        !BridgeRange(owner, 0x80, FALSE)) return;
    DWORD *words = (DWORD *)owner;
    Log("chooser trace owner: ptr=%p vtable=%08lX; next 128 bytes are read-only samples",
        owner, (unsigned long)*(DWORD *)owner);
    for (unsigned offset = 0; offset < 0x80; offset += 0x20) {
        if (!BridgeRange((BYTE *)owner + offset, 0x20, FALSE)) break;
        Log("chooser trace owner +%02lX: %08lX %08lX %08lX %08lX %08lX %08lX %08lX %08lX",
            (unsigned long)offset,
            (unsigned long)words[offset / 4 + 0], (unsigned long)words[offset / 4 + 1],
            (unsigned long)words[offset / 4 + 2], (unsigned long)words[offset / 4 + 3],
            (unsigned long)words[offset / 4 + 4], (unsigned long)words[offset / 4 + 5],
            (unsigned long)words[offset / 4 + 6], (unsigned long)words[offset / 4 + 7]);
    }
    const unsigned childOffsets[] = { 0x64, 0x68 };
    for (unsigned i = 0; i < sizeof(childOffsets) / sizeof(childOffsets[0]); ++i) {
        unsigned offset = childOffsets[i];
        if (!BridgeRange((BYTE *)owner + offset, sizeof(DWORD), FALSE)) continue;
        void *child = (void *)(uintptr_t)*(DWORD *)((BYTE *)owner + offset);
        char label[24];
        _snprintf_s(label, sizeof(label), _TRUNCATE, "owner+%02lX", (unsigned long)offset);
        BridgeSelectorTraceDumpWords(label, child);
    }
}

static void BridgeSelectorTraceMappingEnd(void) {
    InterlockedExchange(&bridge_selector_mapping_trace_thread_id, 0);
}
#else
static void BridgeSelectorTraceLookup(const char *kind, DWORD hash, void *row) {
    (void)kind;
    (void)hash;
    (void)row;
}
#endif

#define BRIDGE_SELECTOR_PAGE_SIZE 8u
#define BRIDGE_SELECTOR_CENTER_ROW 8u

static unsigned BridgeSelectorItemCount(void) {
    return 8u + BridgeExtraInventoryOwnedCount();
}

/* Stable order: eight retail choices, then owned process-local additions.
 * The center Hand/Stink Bomb choice is separate from this paged array. */
static BridgeCrystalNativeRow *BridgeSelectorItemAt(unsigned index) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (!base || (uintptr_t)base != 0x400000 || index >= BridgeSelectorItemCount()) return NULL;

    if (index < 8u) {
        BYTE *entry = base + 0x4eeb90 + index * BRIDGE_CRYSTAL_NATIVE_ROW_BYTES;
        if (!BridgeRange(entry, BRIDGE_CRYSTAL_NATIVE_ROW_BYTES, FALSE) ||
            BridgeInventoryIndex(*(DWORD *)(entry + 0x0c)) != (int)index) return NULL;
        return (BridgeCrystalNativeRow *)entry;
    }

    index -= 8u;
    if (BridgePogoLookupItem()) {
        if (index == 0u) return &bridge_pogo_item_row;
        --index;
    }
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (state && InterlockedCompareExchange(&state->owned, 0, 0) && index == 0u)
        return &bridge_crystal_extra_row;
    return NULL;
}

static unsigned BridgeSelectorPageCount(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 ||
        !InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0))
        return 1;
    /* Eight outer positions are available on each page. The center
     * Hand/Stink Bomb choice remains outside this paged item array. */
    unsigned regular = BridgeSelectorItemCount();
    unsigned pages = (regular + BRIDGE_SELECTOR_PAGE_SIZE - 1) / BRIDGE_SELECTOR_PAGE_SIZE;
    return pages ? pages : 1;
}

static unsigned BridgeSelectorPage(void) {
    LONG page = InterlockedCompareExchange(&bridge_selector_page_index, 0, 0);
    unsigned pages = BridgeSelectorPageCount();
    if (page < 0 || (unsigned)page >= pages) {
        page = 0;
        InterlockedExchange(&bridge_selector_page_index, page);
    }
    return (unsigned)page;
}

static BOOL BridgeSelectorMenuRecentlyRendered(void) {
    DWORD tick = (DWORD)InterlockedCompareExchange(&bridge_selector_menu_render_tick, 0, 0);
    return tick && (DWORD)(GetTickCount() - tick) <= 250u;
}

static void BridgeSelectorWritePageNotice(unsigned page, unsigned pages) {
    if (pages <= 1 || page >= pages) return;

    WCHAR directory[MAX_PATH], leaf[MAX_PATH], path[MAX_PATH], temporary[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-item-page-%lu.notice",
                           (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) return;
    count = _snwprintf(leaf, MAX_PATH, L"gizmo86-item-page-%lu.notice.tmp",
                       (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH)) return;

    char body[80];
    int length = _snprintf(body, sizeof(body), "GIZMO86_ITEM_PAGE2\n%u\n%u\n",
                           page + 1, pages);
    if (length <= 0 || (SIZE_T)length >= sizeof(body)) return;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)length, &written, NULL) &&
              written == (DWORD)length && FlushFileBuffers(file);
    CloseHandle(file);
    if (!ok || !MoveFileExW(temporary, path,
                            MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
        DeleteFileW(temporary);
}

static void BridgeSelectorNoteMenuRender(void) {
    DWORD now = GetTickCount();
    DWORD previous = (DWORD)InterlockedExchange(&bridge_selector_menu_render_tick, (LONG)now);
    if ((!previous || (DWORD)(now - previous) > 250u) && BridgeSelectorPageCount() > 1)
        BridgeSelectorWritePageNotice(BridgeSelectorPage(), BridgeSelectorPageCount());
}

static BOOL BridgeSelectorSetPage(int direction) {
    unsigned pages = BridgeSelectorPageCount();
    if (pages <= 1 || !direction) return FALSE;
    LONG current = InterlockedCompareExchange(&bridge_selector_page_index, 0, 0);
    LONG next = current + (direction > 0 ? 1 : -1);
    if (next < 0) next = (LONG)pages - 1;
    if ((unsigned)next >= pages) next = 0;
    if (next == current) return FALSE;
    InterlockedExchange(&bridge_selector_page_index, next);
    BridgeSelectorWritePageNotice((unsigned)next, pages);
    LONG sample = InterlockedIncrement(&bridge_selector_page_change_logs);
    if (sample <= 16) {
        Log("item chooser page requested: %ld/%u; visible rows refresh on the next chooser draw",
            (long)next + 1, pages);
    }
    return TRUE;
}

/* Poll Windows' virtual-key state while Pitfall is foregrounded. Menu rendering
 * can be cached, so tying input to a recent render callback lets paging silently
 * stop while the chooser remains open. Pitfall's DirectInput buffers may also
 * omit keys that it does not bind. */
static void BridgeSelectorPollPageKeys(void) {
    /* A cached selector may remain visible without calling its renderer every
     * frame. Keep input sampling tied to the foreground game, not the last draw;
     * opening the chooser resets its page and row remapping still happens only
     * inside the chooser render hook. */
    if (BridgeBackground(bridge_window) || BridgeSelectorPageCount() <= 1) {
        InterlockedExchange(&bridge_selector_prev_was_down, 0);
        InterlockedExchange(&bridge_selector_next_was_down, 0);
        return;
    }
    BOOL previousDown = (GetAsyncKeyState(VK_PRIOR) & 0x8000) != 0;
    BOOL nextDown = (GetAsyncKeyState(VK_NEXT) & 0x8000) != 0;
    BOOL previousEdge = previousDown && !InterlockedExchange(&bridge_selector_prev_was_down, previousDown ? 1 : 0);
    BOOL nextEdge = nextDown && !InterlockedExchange(&bridge_selector_next_was_down, nextDown ? 1 : 0);
    if (!previousDown) InterlockedExchange(&bridge_selector_prev_was_down, 0);
    if (!nextDown) InterlockedExchange(&bridge_selector_next_was_down, 0);
    if (previousEdge != nextEdge) {
        unsigned pages = BridgeSelectorPageCount();
        LONG sample = InterlockedIncrement(&bridge_selector_key_logs);
        if (sample <= 8)
            Log("item chooser key observed: %s page=%u/%u",
                previousEdge ? "PageUp" : "PageDown", BridgeSelectorPage() + 1, pages);
        BridgeSelectorSetPage(previousEdge ? -1 : 1);
    }
}

static BOOL BridgeSelectorHashVisibleOnPage(DWORD hash) {
    int stockIndex = BridgeInventoryIndex(hash);
    /* Pitfall uses the center position for Hand when no special center item is
     * present. Keep Stink Bomb available on page one only; pages 2+ deliberately
     * omit it so the game's native empty-inventory Hand icon is shown. */
    if (stockIndex == 8) return BridgeSelectorPage() == 0;
    if (stockIndex >= 0 && stockIndex < 8) return BridgeSelectorPage() == 0;
    unsigned count = BridgeSelectorItemCount();
    for (unsigned index = 8; index < count; ++index) {
        BridgeCrystalNativeRow *item = BridgeSelectorItemAt(index);
        if (item && item->hash == hash)
            return index / BRIDGE_SELECTOR_PAGE_SIZE == BridgeSelectorPage();
    }
    return TRUE;
}

static BOOL BridgeSelectorSetRowVisual(void *row, BridgeCrystalNativeRow *item, BOOL *changedOut) {
    if (!row || !BridgeRange(row, 0x114, TRUE)) return FALSE;
    DWORD **vtable = (DWORD **)row;
    if (!BridgeRange(vtable, sizeof(*vtable), FALSE) ||
        (DWORD)(uintptr_t)*vtable != 0x89e988u) return FALSE;

    BridgeCrystalNativeRow *target = item ? item : &bridge_selector_empty_row;
    const char *name = target->name ? target->name : "";
    if (!BridgeRange(name, 1, FALSE)) name = "";

    BOOL changed = FALSE;
    DWORD *descriptorSlot = (DWORD *)((BYTE *)row + 0x110);
    DWORD targetAddress = (DWORD)(uintptr_t)target;
    if (*descriptorSlot != targetAddress) {
        *descriptorSlot = targetAddress;
        typedef void (__thiscall *SetNameFn)(void *, const char *);
        SetNameFn setName = (SetNameFn)(uintptr_t)(*vtable)[0xe4 / sizeof(DWORD)];
        if (setName) setName(row, name);
        changed = TRUE;
    }

    /* Empty tail positions are genuine blanks. Recreate the common row mark
     * when a later page reuses one of those slots. */
    typedef void (__thiscall *SetRowMarkFn)(void *, DWORD);
    DWORD child = *(DWORD *)((BYTE *)row + 0xe4);
    if (item && !child) {
        ((SetRowMarkFn)(uintptr_t)0x63eb00)(row, 0x87764092u);
        changed = TRUE;
    } else if (!item && child) {
        ((SetRowMarkFn)(uintptr_t)0x63eb00)(row, 0);
        changed = TRUE;
    }
    if (changedOut) *changedOut = changed;
    return TRUE;
}

static BOOL BridgeSelectorIsKnownDescriptor(DWORD descriptor, BYTE *base) {
    if (!descriptor || !base) return FALSE;
    uintptr_t value = (uintptr_t)descriptor;
    uintptr_t first = (uintptr_t)(base + 0x4eeb90);
    uintptr_t end = first + 9u * BRIDGE_CRYSTAL_NATIVE_ROW_BYTES;
    if (value >= first && value < end &&
        (value - first) % BRIDGE_CRYSTAL_NATIVE_ROW_BYTES == 0) return TRUE;
    return value == (uintptr_t)&bridge_pogo_item_row ||
           value == (uintptr_t)&bridge_crystal_extra_row ||
           value == (uintptr_t)&bridge_selector_empty_row;
}

/* Refresh the nine reusable item rows after PageUp/PageDown or an ownership
 * change. The mapping dialog may keep the same owner and page while a native
 * inventory refresh replaces its row contents, so validate the row descriptors
 * on each draw. The setter below is idempotent and only calls the game's text/
 * icon update path when a row actually changes. The four fixed
 * quick-slot rows have a null descriptor and are left alone. Row +0x110 is
 * the exact descriptor consumed by EUIHudInventoryMapping's selection event;
 * the adjacent native text setter keeps the displayed choice in sync. */
static BOOL BridgeSelectorRefreshMappingRows(void *owner) {
    if (!owner || !BridgeRange((BYTE *)owner + 0x2cc, 8, FALSE)) return FALSE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) return FALSE;
    DWORD node = *(DWORD *)((BYTE *)owner + 0x2cc);
    void *rows[BRIDGE_SELECTOR_PAGE_SIZE + 1u] = { 0 };
    unsigned rowCount = 0;
    unsigned visited = 0;
    while (node && visited++ < 32u) {
        if (!BridgeRange((void *)(uintptr_t)node, 0x0c, FALSE)) return FALSE;
        DWORD rowAddress = *(DWORD *)(uintptr_t)node;
        DWORD next = *(DWORD *)(uintptr_t)(node + 8u);
        node = next;
        if (!rowAddress || !BridgeRange((void *)(uintptr_t)rowAddress, 0x114, TRUE)) continue;
        void *row = (void *)(uintptr_t)rowAddress;
        if (*(DWORD *)row != 0x89e988u) continue;
        DWORD descriptor = *(DWORD *)((BYTE *)row + 0x110);
        if (!BridgeSelectorIsKnownDescriptor(descriptor, base)) continue;
        if (rowCount >= sizeof(rows) / sizeof(rows[0])) return FALSE;
        rows[rowCount++] = row;
    }
    if (node || rowCount == 0) return FALSE;

    DWORD currentOwner = (DWORD)(uintptr_t)owner;
    DWORD priorOwner = (DWORD)InterlockedCompareExchange(&bridge_selector_live_mapping_owner, 0, 0);
    unsigned page = BridgeSelectorPage();
    LONG priorPage = InterlockedCompareExchange(&bridge_selector_live_mapping_page, -1, -1);
    BOOL ownerChanged = priorOwner != currentOwner;
    BOOL pageChanged = ownerChanged || priorPage != (LONG)page;
    if (ownerChanged && page == 0u) {
        InterlockedExchange(&bridge_selector_live_mapping_owner, (LONG)currentOwner);
        InterlockedExchange(&bridge_selector_live_mapping_page, 0);
        return TRUE; /* Native construction already supplied the stock page. */
    }

    DWORD focusedBefore = BridgeRange((BYTE *)owner + 0xb0, sizeof(DWORD), FALSE)
        ? *(DWORD *)((BYTE *)owner + 0xb0) : 0;
    DWORD firstActiveRow = 0;
    BOOL focusedRowBecameEmpty = FALSE;
    BOOL changed = FALSE;
    for (unsigned itemRow = 0; itemRow < rowCount; ++itemRow) {
        void *row = rows[itemRow];
        DWORD rowAddress = (DWORD)(uintptr_t)row;
        BridgeCrystalNativeRow *target = NULL;
        if (itemRow < BRIDGE_SELECTOR_PAGE_SIZE) {
            unsigned absoluteIndex = page * BRIDGE_SELECTOR_PAGE_SIZE + itemRow;
            target = BridgeSelectorItemAt(absoluteIndex);
        } else if (itemRow == BRIDGE_SELECTOR_CENTER_ROW) {
            if (page == 0u) {
                BYTE *stink = base + 0x4eeb90 + 8u * BRIDGE_CRYSTAL_NATIVE_ROW_BYTES;
                if (BridgeRange(stink, BRIDGE_CRYSTAL_NATIVE_ROW_BYTES, FALSE) &&
                    *(DWORD *)(stink + 0x0c) == 0x55a51dabu)
                    target = (BridgeCrystalNativeRow *)stink;
            } else {
                /* Keep the center slot's native visual and bind it to hash 0,
                 * which Pitfall treats as the empty Hand selection. */
                target = &bridge_selector_empty_row;
            }
        }
        if (itemRow < BRIDGE_SELECTOR_PAGE_SIZE && target && !firstActiveRow)
            firstActiveRow = rowAddress;
        if (pageChanged && itemRow < BRIDGE_SELECTOR_PAGE_SIZE && rowAddress == focusedBefore && !target)
            focusedRowBecameEmpty = TRUE;
        BOOL rowChanged = FALSE;
        if (!BridgeSelectorSetRowVisual(row, target, &rowChanged)) return FALSE;
        changed |= rowChanged;
    }

    if (focusedRowBecameEmpty && firstActiveRow &&
        BridgeRange((BYTE *)owner + 0xb0, sizeof(DWORD), TRUE))
        *(DWORD *)((BYTE *)owner + 0xb0) = firstActiveRow;
    InterlockedExchange(&bridge_selector_live_mapping_owner, (LONG)currentOwner);
    InterlockedExchange(&bridge_selector_live_mapping_page, (LONG)page);
    if (changed || pageChanged) {
        LONG sample = InterlockedIncrement(&bridge_selector_live_refresh_logs);
        if (sample <= 16)
            Log("item chooser live page refresh applied: page=%u/%u itemRows=%u owner=%p changed=%d",
                page + 1u, BridgeSelectorPageCount(), rowCount, owner, changed ? 1 : 0);
    }
    if (pageChanged) BridgeSelectorWritePageNotice(page, BridgeSelectorPageCount());
    return TRUE;
}

static BOOL BridgeCrystalWriteRelativeJump(BYTE *site, const void *destination,
                                           const BYTE *expected, SIZE_T length) {
    DWORD oldProtection, ignored;
    BYTE patch[6];
    if (!site || !destination || !expected || length != sizeof(patch) ||
        memcmp(site, expected, length) != 0) return FALSE;
    patch[0] = 0xe9;
    *(LONG *)(patch + 1) = (LONG)((const BYTE *)destination - (site + 5));
    patch[5] = 0x90;
    if (!VirtualProtect(site, length, PAGE_EXECUTE_READWRITE, &oldProtection)) return FALSE;
    memcpy(site, patch, length);
    FlushInstructionCache(GetCurrentProcess(), site, length);
    if (!VirtualProtect(site, length, oldProtection, &ignored))
        Log("Crystal native registry: could not restore lookup page protection at %p", site);
    return TRUE; /* The executable patch is already live; keep its trampoline wired. */
}

static BYTE *BridgeCrystalMakeTrampoline(BYTE *site, const BYTE *expected, SIZE_T length) {
    if (!site || !expected || length != 6 || memcmp(site, expected, length) != 0) return NULL;
    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 16, MEM_COMMIT | MEM_RESERVE,
                                             PAGE_EXECUTE_READWRITE);
    if (!trampoline) return NULL;
    memcpy(trampoline, site, length);
    trampoline[length] = 0xe9;
    *(LONG *)(trampoline + length + 1) = (LONG)((site + length) - (trampoline + length + 5));
    FlushInstructionCache(GetCurrentProcess(), trampoline, length + 5);
    return trampoline;
}

static BOOL BridgeCrystalInstallEntryHook(BYTE *site, const BYTE *expected, SIZE_T length,
                                          const void *replacement, BYTE **trampolineOut) {
    BYTE *trampoline = BridgeCrystalMakeTrampoline(site, expected, length);
    if (!trampoline) return FALSE;
    if (!BridgeCrystalWriteRelativeJump(site, replacement, expected, length)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        return FALSE;
    }
    *trampolineOut = trampoline;
    return TRUE;
}

static void *__cdecl BridgeCrystalLookupObject(DWORD hash) {
    if (hash == BRIDGE_POGO_ITEM_KEY) {
        void *item = BridgePogoLookupItem();
        BridgeSelectorTraceLookup("object", hash, item);
        return item;
    }
    if (hash == BRIDGE_CRYSTAL_ITEM_KEY) {
        BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
        if (!state || !InterlockedCompareExchange(&state->owned, 0, 0)) {
            BridgeSelectorTraceLookup("object", hash, NULL);
            return NULL;
        }
        if (InterlockedCompareExchange(&bridge_crystal_native_registry_lock, 1, 0) == 0) {
            bridge_crystal_extra_row.owned = 1;
            if (!bridge_crystal_extra_row.object &&
                BridgeCrystalNativePrepareFactory(&bridge_crystal_extra_row))
                bridge_crystal_extra_row.object = (DWORD)(uintptr_t)BridgeCrystalCreateNativeItem();
            void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
            InterlockedExchange(&bridge_crystal_native_registry_lock, 0);
            BridgeSelectorTraceLookup("object", hash, item);
            return item;
        }
        void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
        BridgeSelectorTraceLookup("object", hash, item);
        return item;
    }
    void *item = bridge_crystal_original_object_lookup
        ? bridge_crystal_original_object_lookup(hash) : NULL;
    BridgeSelectorTraceLookup("object", hash, item);
    return item;
}

static void *__cdecl BridgeCrystalLookupRow(DWORD hash) {
    if ((DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) == GetCurrentThreadId() &&
        !BridgeSelectorHashVisibleOnPage(hash)) {
        BridgeSelectorTraceLookup("filtered-row", hash, NULL);
        return NULL;
    }
    if (hash == BRIDGE_POGO_ITEM_KEY) {
        void *row = BridgePogoLookupRow();
        if (row && (DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) == GetCurrentThreadId())
            InterlockedExchange(&bridge_crystal_selector_pogo_row_seen, 1);
        BridgeSelectorTraceLookup("row", hash, row);
        return row;
    }
    if (hash == BRIDGE_CRYSTAL_ITEM_KEY) {
        BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
        void *row = state && InterlockedCompareExchange(&state->owned, 0, 0)
            ? &bridge_crystal_extra_row : NULL;
        if (row && (DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) == GetCurrentThreadId())
            InterlockedExchange(&bridge_crystal_selector_crystal_row_seen, 1);
        BridgeSelectorTraceLookup("row", hash, row);
        return row;
    }
    void *row = bridge_crystal_original_row_lookup
        ? bridge_crystal_original_row_lookup(hash) : NULL;
    BridgeSelectorTraceLookup("row", hash, row);
    return row;
}

/* Hook the selector-only caller. Generic enumeration is also used by save
 * paths, so the extra session row must never be added there. */
static void __fastcall BridgeCrystalPopulateSelector(void *inventory, void *unused, void *list) {
    (void)unused;
    InterlockedExchange(&bridge_selector_population_page, (LONG)BridgeSelectorPage());
    DWORD threadId = GetCurrentThreadId();
    InterlockedExchange(&bridge_crystal_selector_pogo_row_seen, 0);
    InterlockedExchange(&bridge_crystal_selector_crystal_row_seen, 0);
    InterlockedExchange(&bridge_crystal_selector_thread_id, (LONG)threadId);
    ((BridgeCrystalSelectorPopulateFn)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_POPULATE)(inventory, list);
    InterlockedExchange(&bridge_crystal_selector_thread_id, 0);
    InterlockedIncrement(&bridge_selector_population_count);
    LONG populationSample = InterlockedIncrement(&bridge_selector_population_logs);
    if (populationSample <= 8)
        Log("item chooser population: page=%ld/%u; native list rebuilt with page-filtered rows",
            (long)InterlockedCompareExchange(&bridge_selector_population_page, 0, 0) + 1,
            BridgeSelectorPageCount());
    if (list && BridgePogoLookupItem()) {
        bridge_pogo_item_row.owned = 1;
        if (InterlockedCompareExchange(&bridge_crystal_selector_pogo_row_seen, 0, 0)) {
            if (InterlockedIncrement(&bridge_crystal_selector_duplicate_log_count) <= 8)
                Log("Pogo item selector: native enumeration already supplied its row; skipped duplicate append");
        } else if (BridgeSelectorHashVisibleOnPage(BRIDGE_POGO_ITEM_KEY)) {
            ((BridgeCrystalAppendFn)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_APPEND)(list, &bridge_pogo_item_row);
        }
    }
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!list || !state || !InterlockedCompareExchange(&state->owned, 0, 0)) return;
    bridge_crystal_extra_row.owned = 1;
    if (!BridgeCrystalNativePrepareFactory(&bridge_crystal_extra_row)) return;
    if (InterlockedCompareExchange(&bridge_crystal_selector_crystal_row_seen, 0, 0)) return;
    if (!BridgeSelectorHashVisibleOnPage(BRIDGE_CRYSTAL_ITEM_KEY)) return;
    void *appended = ((BridgeCrystalAppendFn)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_APPEND)(
        list, &bridge_crystal_extra_row);
    LONG sample = InterlockedIncrement(&bridge_crystal_selector_append_count);
    if (sample <= 8)
        Log("Magic Crystal selector append: sample=%ld list=%p row=%p object=%p result=%p",
            sample, list, &bridge_crystal_extra_row,
            (void *)(uintptr_t)bridge_crystal_extra_row.object, appended);
}

/* A newly opened chooser always starts with the stock page, which guarantees
 * that Pitfall constructs the full eight reusable item slots before paging is
 * possible. The open dialog can then swap its rows in place. */
static void __fastcall BridgeCrystalPopulateMappingSelector(void *inventory, void *unused, void *list) {
    InterlockedExchange(&bridge_selector_page_index, 0);
    InterlockedExchange(&bridge_selector_live_mapping_owner, 0);
    InterlockedExchange(&bridge_selector_live_mapping_page, -1);
    BridgeCrystalPopulateSelector(inventory, unused, list);
}

static void BridgeCrystalBuildPopulationCall(BYTE *site, const void *target, BYTE bytes[5]) {
    bytes[0] = 0xe8;
    *(LONG *)(bytes + 1) = (LONG)((const BYTE *)target - (site + 5));
}

static BOOL BridgeCrystalPopulationCallMatches(BYTE *site, const void *replacement) {
    BYTE nativeCall[5], bridgeCall[5];
    BridgeCrystalBuildPopulationCall(site,
        (const void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_POPULATE, nativeCall);
    BridgeCrystalBuildPopulationCall(site, replacement, bridgeCall);
    return memcmp(site, nativeCall, sizeof(nativeCall)) == 0 ||
           memcmp(site, bridgeCall, sizeof(bridgeCall)) == 0;
}

static BOOL BridgeCrystalPatchPopulationCall(BYTE *site, const void *replacement, const char *name) {
    BYTE nativeCall[5], bridgeCall[5];
    DWORD oldProtection, ignored;
    BridgeCrystalBuildPopulationCall(site,
        (const void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_POPULATE, nativeCall);
    BridgeCrystalBuildPopulationCall(site, replacement, bridgeCall);
    if (memcmp(site, bridgeCall, sizeof(bridgeCall)) == 0) return TRUE;
    if (memcmp(site, nativeCall, sizeof(nativeCall)) != 0 ||
        !VirtualProtect(site, sizeof(nativeCall), PAGE_EXECUTE_READWRITE, &oldProtection)) return FALSE;
    memcpy(site, bridgeCall, sizeof(bridgeCall));
    FlushInstructionCache(GetCurrentProcess(), site, sizeof(bridgeCall));
    if (!VirtualProtect(site, sizeof(nativeCall), oldProtection, &ignored))
        Log("Crystal native registry: could not restore %s page protection at %p", name, site);
    Log("Crystal native registry: page-aware population hook installed for %s at %p", name, site);
    return TRUE;
}

static BOOL BridgeCrystalInstallPopulationCall(void) {
    BYTE *mappingSite = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_MAPPING_CONSTRUCTOR_CALL;
    BYTE *legacySite = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_CALL;
    if (!BridgeRange(mappingSite, 5, FALSE) || !BridgeRange(legacySite, 5, FALSE) ||
        !BridgeCrystalPopulationCallMatches(mappingSite, (const void *)BridgeCrystalPopulateMappingSelector) ||
        !BridgeCrystalPopulationCallMatches(legacySite, (const void *)BridgeCrystalPopulateSelector)) {
        Log("Crystal native registry: selector population signature mismatch; page-aware row construction skipped");
        return FALSE;
    }
    if (!BridgeCrystalPatchPopulationCall(mappingSite,
            (const void *)BridgeCrystalPopulateMappingSelector, "mapping-dialog constructor")) return FALSE;
    if (!BridgeCrystalPatchPopulationCall(legacySite,
            (const void *)BridgeCrystalPopulateSelector, "selector refresh")) {
        /* Undo the first site if the second patch cannot be installed. */
        BYTE nativeCall[5], bridgeCall[5];
        DWORD oldProtection, ignored;
        BridgeCrystalBuildPopulationCall(mappingSite,
            (const void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_POPULATE, nativeCall);
        BridgeCrystalBuildPopulationCall(mappingSite,
            (const void *)BridgeCrystalPopulateMappingSelector, bridgeCall);
        if (memcmp(mappingSite, bridgeCall, sizeof(bridgeCall)) == 0 &&
            VirtualProtect(mappingSite, sizeof(nativeCall), PAGE_EXECUTE_READWRITE, &oldProtection)) {
            memcpy(mappingSite, nativeCall, sizeof(nativeCall));
            FlushInstructionCache(GetCurrentProcess(), mappingSite, sizeof(nativeCall));
            VirtualProtect(mappingSite, sizeof(nativeCall), oldProtection, &ignored);
        }
        return FALSE;
    }
    Log("Crystal native registry: selector population hooks cover mapping-dialog construction and selector refresh");
    return TRUE;
}

/* Call after the verified game process and native engine are active. */
static BOOL BridgeInstallCrystalNativeRegistry(void) {
    static const BYTE expectedPrologue[6] = { 0x55, 0x8b, 0xec, 0x83, 0xec, 0x08 };
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0)) return TRUE;
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !BridgeRange((void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_LOOKUP_OBJECT, 6, FALSE) ||
        !BridgeRange((void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_LOOKUP_ROW, 6, FALSE) ||
        !BridgeRange((void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_SELECTOR_CALL, 5, FALSE) ||
        !BridgeRange((void *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_MAPPING_CONSTRUCTOR_CALL, 5, FALSE)) return FALSE;

    /* A bounded extension row is process-owned; it never occupies stock memory. */
    ZeroMemory(&bridge_crystal_extra_row, sizeof(bridge_crystal_extra_row));
    bridge_crystal_extra_row.factory = (DWORD)(uintptr_t)BridgeCrystalCreateNativeItem;
    bridge_crystal_extra_row.name = bridge_crystal_native_name;
    bridge_crystal_extra_row.hash = BRIDGE_CRYSTAL_ITEM_KEY;
    bridge_crystal_extra_row.unlockHash = BRIDGE_CRYSTAL_OWNERSHIP_KEY;
    bridge_pogo_item_row.factory = (DWORD)(uintptr_t)BridgePogoCreateInventoryItem;
    bridge_pogo_item_row.name = "pogostilt";
    bridge_pogo_item_row.hash = BRIDGE_POGO_ITEM_KEY;
    bridge_pogo_item_row.unlockHash = BRIDGE_POGO_OWNERSHIP_KEY;

    BYTE *objectSite = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_LOOKUP_OBJECT;
    BYTE *rowSite = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_LOOKUP_ROW;
    if (!BridgeCrystalInstallEntryHook(objectSite, expectedPrologue, sizeof(expectedPrologue),
            BridgeCrystalLookupObject, &bridge_crystal_object_trampoline)) return FALSE;
    bridge_crystal_original_object_lookup = (BridgeCrystalHashLookupFn)bridge_crystal_object_trampoline;
    if (!BridgeCrystalInstallEntryHook(rowSite, expectedPrologue, sizeof(expectedPrologue),
            BridgeCrystalLookupRow, &bridge_crystal_row_trampoline)) {
        DWORD oldProtection, ignored;
        if (VirtualProtect(objectSite, sizeof(expectedPrologue), PAGE_EXECUTE_READWRITE, &oldProtection)) {
            memcpy(objectSite, expectedPrologue, sizeof(expectedPrologue));
            FlushInstructionCache(GetCurrentProcess(), objectSite, sizeof(expectedPrologue));
            VirtualProtect(objectSite, sizeof(expectedPrologue), oldProtection, &ignored);
        }
        VirtualFree(bridge_crystal_object_trampoline, 0, MEM_RELEASE);
        bridge_crystal_object_trampoline = NULL;
        bridge_crystal_original_object_lookup = NULL;
        return FALSE;
    }
    bridge_crystal_original_row_lookup = (BridgeCrystalHashLookupFn)bridge_crystal_row_trampoline;

    if (!BridgeCrystalInstallPopulationCall())
        Log("Crystal native registry: one or more page-aware population hooks were skipped; item lookup hooks remain active");

    InterlockedExchange(&bridge_crystal_native_registry_installed, 1);
    Log("Crystal native registry: separate session descriptor ready (hash=%08lX); stock inventory rows and saves preserved",
        (unsigned long)BRIDGE_CRYSTAL_ITEM_KEY);
    return TRUE;
}

#endif /* GIZMO86_CRYSTAL_NATIVE_REGISTRY_H */
