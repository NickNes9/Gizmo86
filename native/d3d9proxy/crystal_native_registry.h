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

/* Additional session-only projectile rows live beside the two existing custom
 * inventory rows. Their implementation is in pusca_native_inventory.h. */
static unsigned BridgePuscaOwnedCount(void);
static BridgeCrystalNativeRow *BridgePuscaOwnedRowAt(unsigned index);
static BridgeCrystalNativeRow *BridgePuscaRowForHash(DWORD hash);
static void *BridgePuscaLookupObject(DWORD hash);
static BridgeCrystalNativeRow *BridgePuscaLookupRow(DWORD hash);
static void BridgePuscaMarkSelectorRowSeen(DWORD hash);
static void BridgePuscaResetSelectorRows(void);
static void BridgePuscaAppendSelectorRows(void *list);
static void BridgePuscaInitializeRows(void);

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
static volatile LONG bridge_selector_notice_page = -1;
static volatile LONG bridge_selector_prev_was_down;
static volatile LONG bridge_selector_next_was_down;
static volatile LONG bridge_selector_key_logs;
/* Page artwork is painted over Pitfall's fixed nine-item selector, so native
 * focus still asks for the retail slot hash. Publish the replacement row for
 * each stock slot while a later page is active; the lookup hooks route that
 * slot identity to the row the player actually sees. */
static PVOID volatile bridge_selector_paged_rows[8];
static volatile LONG bridge_selector_paged_rows_page = -1;
static volatile LONG bridge_selector_paged_lookup_logs;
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
    if (state && InterlockedCompareExchange(&state->owned, 0, 0)) {
        if (index == 0u) return &bridge_crystal_extra_row;
        --index;
    }
    return BridgePuscaOwnedRowAt(index);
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

static void BridgeSelectorInvalidatePagedRows(void) {
    InterlockedExchange(&bridge_selector_paged_rows_page, -1);
}

static void BridgeSelectorPublishPagedRows(unsigned page,
    BridgeCrystalNativeRow *const rows[BRIDGE_SELECTOR_PAGE_SIZE]) {
    BridgeSelectorInvalidatePagedRows();
    for (unsigned index = 0; index < BRIDGE_SELECTOR_PAGE_SIZE; ++index)
        InterlockedExchangePointer(&bridge_selector_paged_rows[index],
            rows ? (PVOID)rows[index] : NULL);
    if (page > 0)
        InterlockedExchange(&bridge_selector_paged_rows_page, (LONG)page);
}

/* TRUE means this is an active later-page slot lookup. A null row is a
 * deliberate blank cell (or the center Hand), so the native first-page item
 * must not be allowed to fall through. */
static BOOL BridgeSelectorResolvePagedRow(DWORD hash, BridgeCrystalNativeRow **rowOut) {
    if (rowOut) *rowOut = NULL;
    int index = BridgeInventoryIndex(hash);
    unsigned page = BridgeSelectorPage();
    if (index < 0 || index > 8 || page == 0 || !BridgeSelectorMenuRecentlyRendered() ||
        InterlockedCompareExchange(&bridge_selector_paged_rows_page, 0, 0) != (LONG)page)
        return FALSE;
    if (index < 8 && rowOut)
        *rowOut = (BridgeCrystalNativeRow *)InterlockedCompareExchangePointer(
            &bridge_selector_paged_rows[index], NULL, NULL);
    return TRUE;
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
    InterlockedExchange(&bridge_selector_menu_render_tick, (LONG)now);
    unsigned pages = BridgeSelectorPageCount();
    unsigned page = BridgeSelectorPage();
    if (pages <= 1) return;
    LONG previousNotice = InterlockedCompareExchange(&bridge_selector_notice_page, -1, -1);
    if (previousNotice != (LONG)page &&
        InterlockedCompareExchange(&bridge_selector_notice_page, (LONG)page, previousNotice) == previousNotice)
        BridgeSelectorWritePageNotice(page, pages);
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
    BridgeSelectorInvalidatePagedRows();
    InterlockedExchange(&bridge_selector_notice_page, next);
    BridgeSelectorWritePageNotice((unsigned)next, pages);
    LONG sample = InterlockedIncrement(&bridge_selector_page_change_logs);
    if (sample <= 16) {
        Log("item chooser page requested: %ld/%u; visible rows refresh on the next chooser draw",
            (long)next + 1, pages);
    }
    return TRUE;
}

/* Pitfall's DirectInput buffers can omit unbound bracket keys. */
static void BridgeSelectorPollPageKeys(void) {
    if (BridgeBackground(bridge_window) || BridgeSelectorPageCount() <= 1 ||
        !BridgeSelectorMenuRecentlyRendered()) {
        InterlockedExchange(&bridge_selector_prev_was_down, 0);
        InterlockedExchange(&bridge_selector_next_was_down, 0);
        return;
    }
    BOOL previousDown = (GetAsyncKeyState(VK_OEM_4) & 0x8000) != 0;
    BOOL nextDown = (GetAsyncKeyState(VK_OEM_6) & 0x8000) != 0;
    BOOL previousEdge = previousDown && !InterlockedExchange(&bridge_selector_prev_was_down, previousDown ? 1 : 0);
    BOOL nextEdge = nextDown && !InterlockedExchange(&bridge_selector_next_was_down, nextDown ? 1 : 0);
    if (!previousDown) InterlockedExchange(&bridge_selector_prev_was_down, 0);
    if (!nextDown) InterlockedExchange(&bridge_selector_next_was_down, 0);
    if (previousEdge != nextEdge) {
        unsigned pages = BridgeSelectorPageCount();
        LONG sample = InterlockedIncrement(&bridge_selector_key_logs);
        if (sample <= 8)
            Log("item chooser key observed: %s page=%u/%u",
                previousEdge ? "previous" : "next", BridgeSelectorPage() + 1, pages);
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
    if ((DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) != GetCurrentThreadId()) {
        BridgeCrystalNativeRow *pageRow = NULL;
        if (BridgeSelectorResolvePagedRow(hash, &pageRow)) {
            void *item = pageRow ? BridgeCrystalLookupObject(pageRow->hash) : NULL;
            LONG sample = InterlockedIncrement(&bridge_selector_paged_lookup_logs);
            if (sample <= 32)
                Log("item chooser selection object routed: page=%u slot=%d stock=%08lX row=%08lX object=%p",
                    BridgeSelectorPage() + 1, BridgeInventoryIndex(hash), (unsigned long)hash,
                    (unsigned long)(pageRow ? pageRow->hash : 0), item);
            return item;
        }
    }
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
    if (BridgePuscaRowForHash(hash)) {
        void *item = BridgePuscaLookupObject(hash);
        BridgeSelectorTraceLookup("pusca-object", hash, item);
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
    if ((DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) != GetCurrentThreadId()) {
        BridgeCrystalNativeRow *pageRow = NULL;
        if (BridgeSelectorResolvePagedRow(hash, &pageRow)) {
            LONG sample = InterlockedIncrement(&bridge_selector_paged_lookup_logs);
            if (sample <= 32)
                Log("item chooser selection row routed: page=%u slot=%d stock=%08lX row=%08lX",
                    BridgeSelectorPage() + 1, BridgeInventoryIndex(hash), (unsigned long)hash,
                    (unsigned long)(pageRow ? pageRow->hash : 0));
            return pageRow;
        }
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
    if (BridgePuscaRowForHash(hash)) {
        BridgeCrystalNativeRow *row = BridgePuscaLookupRow(hash);
        if (row && (DWORD)InterlockedCompareExchange(&bridge_crystal_selector_thread_id, 0, 0) == GetCurrentThreadId())
            BridgePuscaMarkSelectorRowSeen(hash);
        BridgeSelectorTraceLookup("pusca-row", hash, row);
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
    BridgePuscaResetSelectorRows();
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
    if (list && state && InterlockedCompareExchange(&state->owned, 0, 0)) {
        bridge_crystal_extra_row.owned = 1;
        if (BridgeCrystalNativePrepareFactory(&bridge_crystal_extra_row) &&
            !InterlockedCompareExchange(&bridge_crystal_selector_crystal_row_seen, 0, 0) &&
            BridgeSelectorHashVisibleOnPage(BRIDGE_CRYSTAL_ITEM_KEY)) {
            void *appended = ((BridgeCrystalAppendFn)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_APPEND)(
                list, &bridge_crystal_extra_row);
            LONG sample = InterlockedIncrement(&bridge_crystal_selector_append_count);
            if (sample <= 8)
                Log("Magic Crystal selector append: sample=%ld list=%p row=%p object=%p result=%p",
                    (long)sample, list, &bridge_crystal_extra_row,
                    (void *)(uintptr_t)bridge_crystal_extra_row.object, appended);
        }
    }
    BridgePuscaAppendSelectorRows(list);
}

/* The legacy population path still starts on the stock page. */
static void __fastcall BridgeCrystalPopulateMappingSelector(void *inventory, void *unused, void *list) {
    InterlockedExchange(&bridge_selector_page_index, 0);
    InterlockedExchange(&bridge_selector_notice_page, -1);
    InterlockedExchange(&bridge_selector_menu_render_tick, 0);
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
    BridgePuscaInitializeRows();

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
