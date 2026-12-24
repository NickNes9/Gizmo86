/* Session-only Pusca projectile items.
 * These use existing PC ProjectileData profiles; no ARC, stock item row, or
 * save slot is changed. The item state machine delegates aiming/release to
 * Pitfall and only overrides the type returned by the native item vtable. */
#ifndef GIZMO86_PUSCA_NATIVE_INVENTORY_H
#define GIZMO86_PUSCA_NATIVE_INVENTORY_H

#define BRIDGE_PUSCA_INVENTORY_MAGIC 0x47385041L /* G8PA */
#define BRIDGE_PUSCA_INVENTORY_VERSION 1L
#define BRIDGE_PUSCA_ITEM_BYTES 0xC0u
#define BRIDGE_PUSCA_ITEM_VTABLE_BYTES 0x98u
#define BRIDGE_PUSCA_ATTACK_COUNT 3u
#define BRIDGE_PUSCA_FIREBALL_HELD_SCALE 0.25f
#define BRIDGE_PUSCA_QUICK_SLOT_UNKNOWN (-2L)
#define BRIDGE_PUSCA_QUICK_SLOT_UNASSIGNED (-1L)

enum {
    BRIDGE_PUSCA_COMMAND_NONE = 0,
    BRIDGE_PUSCA_COMMAND_GRANT = 1,
    BRIDGE_PUSCA_COMMAND_REMOVE = 2,
    BRIDGE_PUSCA_COMMAND_RESERVED = 0x7ffffffeL,
    BRIDGE_PUSCA_COMMAND_PROCESSING = 0x7fffffffL
};

/* One mapping serves the three experimental additions. Each command slot is
 * independent so toggling one attack cannot overwrite another pending edit.
 * Offsets are consumed by PuscaAttacksControl.cs. */
typedef struct {
    volatile LONG magic;
    volatile LONG version;
    volatile LONG command[BRIDGE_PUSCA_ATTACK_COUNT];
    volatile LONG requestSequence[BRIDGE_PUSCA_ATTACK_COUNT];
    volatile LONG completedSequence[BRIDGE_PUSCA_ATTACK_COUNT];
    volatile LONG result[BRIDGE_PUSCA_ATTACK_COUNT];
    volatile LONG owned[BRIDGE_PUSCA_ATTACK_COUNT];
    volatile LONG quickSlot[BRIDGE_PUSCA_ATTACK_COUNT];
} BridgePuscaInventoryState;

static BridgePuscaInventoryState *bridge_pusca_inventory_state;
static HANDLE bridge_pusca_inventory_mapping;
static DWORD bridge_pusca_item_vtables[BRIDGE_PUSCA_ATTACK_COUNT]
    [BRIDGE_PUSCA_ITEM_VTABLE_BYTES / sizeof(DWORD)];
static DWORD bridge_pusca_original_draw[BRIDGE_PUSCA_ATTACK_COUNT];
static volatile LONG bridge_pusca_vtable_ready[BRIDGE_PUSCA_ATTACK_COUNT];
static volatile LONG bridge_pusca_selector_row_seen[BRIDGE_PUSCA_ATTACK_COUNT];
static volatile LONG bridge_pusca_inventory_installed;
static volatile LONG bridge_pusca_fireball_scale_logged;

typedef struct {
    BridgeCrystalNativeRow row;
    DWORD projectileType;
    DWORD heldModelAsset;
    const char *name;
} BridgePuscaAttack;

/* Keep these slot indices/profile IDs aligned with PuscaAttackCatalog in Core.
 * The C# side uses the same slot order for the shared-memory owner controls. */
static BridgePuscaAttack bridge_pusca_attacks[BRIDGE_PUSCA_ATTACK_COUNT] = {
    { { 0, 0, "Pusca Rapid Shot", 0x2C8969EBu, 0, 0, 0xCD3EE73Au },
      0x3496F0BEu, 0, "Pusca Rapid Shot" }, /* item CRC GIZMO86_PUSCA_RAPID_SHOT_ITEM; profile PUSCARAPIDSHOT */
    { { 0, 0, "Pusca Fireball", 0xB124AAE8u, 0, 0, 0x54AA1B43u },
      0x53E3A6F3u, 0x57EFA48Bu, "Pusca Fireball" }, /* Harry_Fireball model; profile PUSCAFIREBALLBOMB */
    { { 0, 0, "Pusca Heat Seeker", 0xB01973EAu, 0, 0, 0xBAA547B6u },
      0x43172012u, 0, "Pusca Heat Seeker" } /* item CRC GIZMO86_PUSCA_HEAT_SEEKER_ITEM; profile HEATSEEK */
};

static unsigned BridgePuscaIndexForHash(DWORD hash) {
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
        if (bridge_pusca_attacks[i].row.hash == hash) return i;
    return BRIDGE_PUSCA_ATTACK_COUNT;
}

static unsigned BridgePuscaIndexForVtable(const void *table) {
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
        if (table == bridge_pusca_item_vtables[i] &&
            InterlockedCompareExchange(&bridge_pusca_vtable_ready[i], 0, 0)) return i;
    return BRIDGE_PUSCA_ATTACK_COUNT;
}

static unsigned BridgePuscaIndexForItem(const void *item) {
    if (!item || !BridgeRange(item, sizeof(DWORD), FALSE)) return BRIDGE_PUSCA_ATTACK_COUNT;
    return BridgePuscaIndexForVtable((const void *)(uintptr_t)*(const DWORD *)item);
}

static unsigned BridgePuscaOwnedCount(void) {
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (!state || InterlockedCompareExchange(&state->magic, 0, 0) != BRIDGE_PUSCA_INVENTORY_MAGIC ||
        InterlockedCompareExchange(&state->version, 0, 0) != BRIDGE_PUSCA_INVENTORY_VERSION) return 0;
    unsigned count = 0;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
        if (InterlockedCompareExchange(&state->owned[i], 0, 0)) ++count;
    return count;
}

static BridgeCrystalNativeRow *BridgePuscaOwnedRowAt(unsigned index) {
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (!state) return NULL;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        if (!InterlockedCompareExchange(&state->owned[i], 0, 0)) continue;
        if (!index--) return &bridge_pusca_attacks[i].row;
    }
    return NULL;
}

static BridgeCrystalNativeRow *BridgePuscaRowForHash(DWORD hash) {
    unsigned index = BridgePuscaIndexForHash(hash);
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT ||
        !InterlockedCompareExchange(&bridge_pusca_inventory_installed, 0, 0) ||
        BridgeInventoryIndex(hash) >= 0) return NULL;
    return &bridge_pusca_attacks[index].row;
}

static BridgeCrystalNativeRow *BridgePuscaLookupRow(DWORD hash) {
    unsigned index = BridgePuscaIndexForHash(hash);
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT || !state ||
        !InterlockedCompareExchange(&state->owned[index], 0, 0)) return NULL;
    return &bridge_pusca_attacks[index].row;
}

static void *BridgePuscaLookupObject(DWORD hash) {
    BridgeCrystalNativeRow *row = BridgePuscaLookupRow(hash);
    if (!row || !row->object) return NULL;
    void *item = (void *)(uintptr_t)row->object;
    if (!BridgeRange(item, BRIDGE_PUSCA_ITEM_BYTES, FALSE) ||
        BridgePuscaIndexForItem(item) >= BRIDGE_PUSCA_ATTACK_COUNT) return NULL;
    return item;
}

static void BridgePuscaMarkSelectorRowSeen(DWORD hash) {
    unsigned index = BridgePuscaIndexForHash(hash);
    if (index < BRIDGE_PUSCA_ATTACK_COUNT)
        InterlockedExchange(&bridge_pusca_selector_row_seen[index], 1);
}

static void BridgePuscaResetSelectorRows(void) {
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
        InterlockedExchange(&bridge_pusca_selector_row_seen[i], 0);
}

static void *__fastcall BridgePuscaNativeDescribe(void *item, void *unused) {
    (void)unused;
    unsigned index = BridgePuscaIndexForItem(item);
    return index < BRIDGE_PUSCA_ATTACK_COUNT ? &bridge_pusca_attacks[index].row : NULL;
}

static DWORD __fastcall BridgePuscaNativeProjectileType(void *item, void *unused) {
    (void)unused;
    unsigned index = BridgePuscaIndexForItem(item);
    return index < BRIDGE_PUSCA_ATTACK_COUNT ? bridge_pusca_attacks[index].projectileType : 0;
}

static void *__fastcall BridgePuscaNativeDestroy(void *item, void *unused, DWORD flags) {
    (void)unused;
    unsigned index = BridgePuscaIndexForItem(item);
    if (index < BRIDGE_PUSCA_ATTACK_COUNT) {
        BridgePuscaAttack *attack = &bridge_pusca_attacks[index];
        if (attack->row.object == (DWORD)(uintptr_t)item) attack->row.object = 0;
        /* The item object may be destroyed as Pitfall swaps/rebuilds Harry's
         * inventory. Keep the session ownership bit; BridgePuscaSyncItems will
         * make a fresh native object for the new player inventory. Explicit
         * removal clears ownership only after the game's remove routine returns. */
        if (bridge_pusca_inventory_state)
            attack->row.owned = InterlockedCompareExchange(
                &bridge_pusca_inventory_state->owned[index], 0, 0) ? 1u : 0u;
        const DWORD *baseTable = (const DWORD *)(uintptr_t)0x89a160;
        if (BridgeRange(baseTable, BRIDGE_PUSCA_ITEM_VTABLE_BYTES, FALSE) &&
            baseTable[0] == 0x595b30UL && BridgeRange(item, sizeof(DWORD), TRUE))
            *(DWORD *)item = (DWORD)(uintptr_t)baseTable;
    }
    typedef void *(__thiscall *DestroyFn)(void *, DWORD);
    return ((DestroyFn)(uintptr_t)0x595b30)(item, flags);
}

static void __fastcall BridgePuscaNativeSetThrowState(void *item, void *unused, DWORD next) {
    (void)unused;
    typedef void (__thiscall *SetStateFn)(void *, DWORD);
    SetStateFn setState = (SetStateFn)(uintptr_t)0x595970;
    if (next != 5) { setState(item, next); return; }
    unsigned index = BridgePuscaIndexForItem(item);
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT || !state ||
        !InterlockedCompareExchange(&state->owned[index], 0, 0) || !harry ||
        !BridgeRange(harry, 0x940, FALSE) || *(BYTE **)((BYTE *)item + 0x20) != harry) {
        setState(item, 0);
        return;
    }
    void **hotbar = *(void ***)(harry + 0x93c);
    if (!BridgeRange(hotbar, 6 * sizeof(*hotbar), FALSE) || hotbar[4] != item) {
        setState(item, 0);
        return;
    }
    /* Keep Pitfall's own aim, release animation, and projectile factory path. */
    setState(item, next);
}

/* Rapid Shot and Heat Seeker have no verified held mesh in the indexed PC
 * model archive, so never show the generic TNT model for them. Fireball uses
 * Harry_Fireball, but the source model is oversized in the hand; scale only a
 * stack copy of the held item's render matrix, following the proven Crystal
 * draw path. This leaves the live transform and launched projectile alone. */
static void __fastcall BridgePuscaNativeDraw(void *item, void *unused,
    void *context, DWORD flags) {
    (void)unused;
    unsigned index = BridgePuscaIndexForItem(item);
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT || !bridge_pusca_original_draw[index]) return;
    if (!bridge_pusca_attacks[index].heldModelAsset) return;
    typedef void (__thiscall *DrawFn)(void *, void *, DWORD);
    DrawFn draw = (DrawFn)(uintptr_t)bridge_pusca_original_draw[index];
    if (index != 1 || !item || !BridgeRange(item, BRIDGE_PUSCA_ITEM_BYTES, FALSE) ||
        *(const DWORD *)item != (DWORD)(uintptr_t)bridge_pusca_item_vtables[index]) {
        draw(item, context, flags);
        return;
    }

    __attribute__((aligned(16))) BYTE shadow[BRIDGE_PUSCA_ITEM_BYTES];
    memcpy(shadow, item, sizeof(shadow));
    float *matrix = (float *)(shadow + 0x30);
    static const unsigned basisIndices[9] = { 0, 1, 2, 4, 5, 6, 8, 9, 10 };
    for (unsigned component = 0; component < 16; ++component) {
        if (!isfinite(matrix[component])) {
            draw(item, context, flags);
            return;
        }
    }
    for (unsigned component = 0; component < 9; ++component)
        matrix[basisIndices[component]] *= BRIDGE_PUSCA_FIREBALL_HELD_SCALE;
    if (InterlockedCompareExchange(&bridge_pusca_fireball_scale_logged, 1, 0) == 0)
        Log("Pusca Fireball: held-only render scale %.2f applied to a validated item transform",
            BRIDGE_PUSCA_FIREBALL_HELD_SCALE);
    draw(shadow, context, flags);
}

static BOOL BridgePuscaPrepareVtable(unsigned index) {
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT) return FALSE;
    if (InterlockedCompareExchange(&bridge_pusca_vtable_ready[index], 0, 0)) return TRUE;
    const DWORD *baseTable = (const DWORD *)(uintptr_t)0x89a160;
    if (!BridgeRange(baseTable, BRIDGE_PUSCA_ITEM_VTABLE_BYTES, FALSE) ||
        baseTable[0] != 0x595b30UL || baseTable[0x1c / 4] != 0x595970UL ||
        baseTable[0x38 / 4] != 0x506e70UL || baseTable[0x94 / 4] != 0x594f00UL) return FALSE;
    DWORD *table = bridge_pusca_item_vtables[index];
    memcpy(table, baseTable, BRIDGE_PUSCA_ITEM_VTABLE_BYTES);
    DWORD originalDraw = baseTable[0x10 / sizeof(DWORD)];
    if (originalDraw < 0x00400000UL || originalDraw >= 0x00A00000UL ||
        !BridgeRange((const void *)(uintptr_t)originalDraw, 1, FALSE)) return FALSE;
    bridge_pusca_original_draw[index] = originalDraw;
    table[0x10 / sizeof(DWORD)] = (DWORD)(uintptr_t)BridgePuscaNativeDraw;
    table[0] = (DWORD)(uintptr_t)BridgePuscaNativeDestroy;
    table[0x1c / 4] = (DWORD)(uintptr_t)BridgePuscaNativeSetThrowState;
    table[0x38 / 4] = (DWORD)(uintptr_t)BridgePuscaNativeDescribe;
    table[0x94 / 4] = (DWORD)(uintptr_t)BridgePuscaNativeProjectileType;
    InterlockedExchange(&bridge_pusca_vtable_ready[index], 1);
    return TRUE;
}

static void *__cdecl BridgePuscaCreateNativeItem(unsigned index) {
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT || !BridgePuscaPrepareVtable(index)) return NULL;
    typedef void *(__cdecl *AllocateFn)(DWORD, DWORD);
    typedef void *(__thiscall *ConstructFn)(void *);
    typedef void (__thiscall *SetModelFn)(void *, DWORD);
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!harry) return NULL;
    void *item = ((AllocateFn)(uintptr_t)0x617d70)(BRIDGE_PUSCA_ITEM_BYTES, 16);
    if (!item) return NULL;
    ZeroMemory(item, BRIDGE_PUSCA_ITEM_BYTES);
    ((ConstructFn)(uintptr_t)0x594f10)(item);
    /* Match the constructor invariant used by the Crystal item: the generic
     * item constructor must have initialized its owned subobject before this
     * object can enter the live inventory. */
    if (!BridgeRange(item, BRIDGE_PUSCA_ITEM_BYTES, TRUE)) return NULL;
    if (!*(void **)((BYTE *)item + 0xa0)) {
        typedef void *(__thiscall *DestroyFn)(void *, DWORD);
        ((DestroyFn)(uintptr_t)0x595b30)(item, 1);
        return NULL;
    }
    *(DWORD *)item = (DWORD)(uintptr_t)bridge_pusca_item_vtables[index];
    if (bridge_pusca_attacks[index].heldModelAsset)
        ((SetModelFn)(uintptr_t)0x507270)(item, bridge_pusca_attacks[index].heldModelAsset);
    *(BYTE **)((BYTE *)item + 0x20) = harry;
    return item;
}

static void *__cdecl BridgePuscaCreateRapidShot(void) { return BridgePuscaCreateNativeItem(0); }
static void *__cdecl BridgePuscaCreateFireball(void) { return BridgePuscaCreateNativeItem(1); }
static void *__cdecl BridgePuscaCreateHeatSeeker(void) { return BridgePuscaCreateNativeItem(2); }

static void BridgePuscaInitializeRows(void) {
    bridge_pusca_attacks[0].row.factory = (DWORD)(uintptr_t)BridgePuscaCreateRapidShot;
    bridge_pusca_attacks[1].row.factory = (DWORD)(uintptr_t)BridgePuscaCreateFireball;
    bridge_pusca_attacks[2].row.factory = (DWORD)(uintptr_t)BridgePuscaCreateHeatSeeker;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        bridge_pusca_attacks[i].row.name = bridge_pusca_attacks[i].name;
        bridge_pusca_attacks[i].row.owned = 0;
    }
}

static BOOL BridgePuscaEnsureObject(unsigned index, void **itemOut) {
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT || !itemOut) return FALSE;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!harry) return FALSE;
    BridgePuscaAttack *attack = &bridge_pusca_attacks[index];
    if (!attack->row.object) attack->row.object = (DWORD)(uintptr_t)BridgePuscaCreateNativeItem(index);
    void *item = (void *)(uintptr_t)attack->row.object;
    if (!BridgeRange(item, BRIDGE_PUSCA_ITEM_BYTES, TRUE) ||
        BridgePuscaIndexForItem(item) != index) return FALSE;
    *(BYTE **)((BYTE *)item + 0x20) = harry;
    *itemOut = item;
    return TRUE;
}

static BOOL BridgePuscaNativeGrant(unsigned index) {
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT) return FALSE;
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    void **hotbar = NULL;
    void *item = NULL;
    if (!state || !BridgeCrystalNativeContext(&hotbar) || !BridgePuscaEnsureObject(index, &item)) {
        Log("Pusca item add refused: inventory or live player is not ready (index=%u)", index);
        return FALSE;
    }
    BridgePuscaAttack *attack = &bridge_pusca_attacks[index];
    InterlockedExchange(&state->owned[index], 1);
    attack->row.owned = 1;
    typedef BOOL (__thiscall *InventoryGrantFn)(void *, DWORD);
    BOOL granted = ((InventoryGrantFn)(uintptr_t)0x00506170)(hotbar, attack->row.hash);
    if (!granted || !attack->row.owned) {
        InterlockedExchange(&state->owned[index], 0);
        attack->row.owned = 0;
        Log("Pusca item add failed: native inventory rejected %s (%08lX)",
            attack->name, (unsigned long)attack->row.hash);
        return FALSE;
    }
    Log("Pusca item added to session inventory: %s projectile profile=%08lX",
        attack->name, (unsigned long)attack->projectileType);
    return TRUE;
}

static BOOL BridgePuscaNativeRemove(unsigned index) {
    if (index >= BRIDGE_PUSCA_ATTACK_COUNT) return FALSE;
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    void **hotbar = NULL;
    if (!state || !InterlockedCompareExchange(&state->owned[index], 0, 0) ||
        !BridgeCrystalNativeContext(&hotbar)) return FALSE;
    BridgePuscaAttack *attack = &bridge_pusca_attacks[index];
    /* The game's remove path may destroy the object and clear row.object, so
     * retain its address first and verify every hotbar slot after removal. */
    void *item = (void *)(uintptr_t)attack->row.object;
    typedef BOOL (__thiscall *InventoryRemoveFn)(void *, DWORD);
    BOOL removed = ((InventoryRemoveFn)(uintptr_t)0x005061b0)(hotbar, attack->row.hash);
    BOOL referenced = FALSE;
    if (item)
        for (unsigned slot = 0; slot < 6; ++slot)
            if (hotbar[slot] == item) referenced = TRUE;
    if (!removed || referenced) {
        Log("Pusca item remove failed: %s result=%d remainingReference=%d",
            attack->name, removed ? 1 : 0, referenced ? 1 : 0);
        return FALSE;
    }
    attack->row.owned = 0;
    InterlockedExchange(&state->owned[index], 0);
    InterlockedExchange(&state->quickSlot[index], BRIDGE_PUSCA_QUICK_SLOT_UNASSIGNED);
    Log("Pusca item removed from current session: %s", attack->name);
    return TRUE;
}

static BOOL BridgePuscaCreateChannel(void) {
    if (bridge_pusca_inventory_state && bridge_pusca_inventory_mapping &&
        InterlockedCompareExchange(&bridge_pusca_inventory_state->magic, 0, 0) == BRIDGE_PUSCA_INVENTORY_MAGIC)
        return TRUE;
    WCHAR name[100];
    _snwprintf(name, ARRAYSIZE(name), L"Local\\Gizmo86-PuscaInventory-v1-%lu",
        (unsigned long)GetCurrentProcessId());
    HANDLE mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgePuscaInventoryState), name);
    if (!mapping) return FALSE;
    BOOL existed = GetLastError() == ERROR_ALREADY_EXISTS;
    BridgePuscaInventoryState *state = (BridgePuscaInventoryState *)MapViewOfFile(
        mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(mapping); return FALSE; }
    if (existed) {
        if (InterlockedCompareExchange(&state->magic, 0, 0) != BRIDGE_PUSCA_INVENTORY_MAGIC ||
            InterlockedCompareExchange(&state->version, 0, 0) != BRIDGE_PUSCA_INVENTORY_VERSION) {
            UnmapViewOfFile(state);
            CloseHandle(mapping);
            return FALSE;
        }
    } else {
        ZeroMemory(state, sizeof(*state));
        for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
            InterlockedExchange(&state->quickSlot[i], BRIDGE_PUSCA_QUICK_SLOT_UNASSIGNED);
        InterlockedExchange(&state->version, BRIDGE_PUSCA_INVENTORY_VERSION);
        InterlockedExchange(&state->magic, BRIDGE_PUSCA_INVENTORY_MAGIC);
    }
    bridge_pusca_inventory_mapping = mapping;
    bridge_pusca_inventory_state = state;
    return TRUE;
}

static BOOL BridgeInstallPuscaInventory(void) {
    if (InterlockedCompareExchange(&bridge_pusca_inventory_installed, 0, 0)) return TRUE;
    if (!BridgeFingerprint() || !InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0)) {
        Log("Pusca attack inventory unavailable: supported game or custom inventory registry is not ready");
        return FALSE;
    }
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        DWORD key = bridge_pusca_attacks[i].row.hash;
        if (BridgeInventoryIndex(key) >= 0 || key == BRIDGE_CRYSTAL_ITEM_KEY ||
            key == BRIDGE_POGO_ITEM_KEY) {
            Log("Pusca attack inventory refused: session item key conflicts with an existing item index (%08lX)",
                (unsigned long)key);
            return FALSE;
        }
    }
    if (!BridgePuscaCreateChannel()) {
        Log("Pusca attack inventory unavailable: session control channel could not be created");
        return FALSE;
    }
    InterlockedExchange(&bridge_pusca_inventory_installed, 1);
    Log("Pusca attack inventory ready: three session-only chooser items; game save rows remain untouched");
    return TRUE;
}

static void BridgePuscaAppendSelectorRows(void *list) {
    if (!list || !bridge_pusca_inventory_state) return;
    typedef void *(__thiscall *AppendFn)(void *, void *);
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        BridgePuscaAttack *attack = &bridge_pusca_attacks[i];
        if (!InterlockedCompareExchange(&bridge_pusca_inventory_state->owned[i], 0, 0)) continue;
        attack->row.owned = 1;
        if (InterlockedCompareExchange(&bridge_pusca_selector_row_seen[i], 0, 0)) continue;
        if (!BridgeSelectorHashVisibleOnPage(attack->row.hash)) continue;
        ((AppendFn)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_APPEND)(list, &attack->row);
    }
}

static BOOL BridgePuscaHasUnslotted(void **hotbar) {
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (!state || !hotbar) return FALSE;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        if (!InterlockedCompareExchange(&state->owned[i], 0, 0)) continue;
        void *item = (void *)(uintptr_t)bridge_pusca_attacks[i].row.object;
        BOOL slotted = FALSE;
        if (item)
            for (unsigned slot = 0; slot < 4; ++slot)
                if (hotbar[slot] == item) { slotted = TRUE; break; }
        if (!slotted) return TRUE;
    }
    return FALSE;
}

static void BridgePuscaSyncItems(void) {
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (!state || !BridgeLivePlayerReady((BYTE *)GetModuleHandleW(NULL))) return;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!harry || !BridgeRange(harry, 0x940, FALSE)) return;
    void **hotbar = *(void ***)(harry + 0x93c);
    if (!BridgeRange(hotbar, 6 * sizeof(*hotbar), FALSE)) return;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        if (!InterlockedCompareExchange(&state->owned[i], 0, 0)) continue;
        void *priorItem = (void *)(uintptr_t)bridge_pusca_attacks[i].row.object;
        BYTE *priorOwner = priorItem && BridgeRange(priorItem, BRIDGE_PUSCA_ITEM_BYTES, FALSE)
            ? *(BYTE **)((BYTE *)priorItem + 0x20) : NULL;
        void *item = NULL;
        if (!BridgePuscaEnsureObject(i, &item)) {
            InterlockedExchange(&state->quickSlot[i], BRIDGE_PUSCA_QUICK_SLOT_UNKNOWN);
            continue;
        }
        if (priorOwner != harry) {
            BOOL present = FALSE;
            for (unsigned slot = 0; slot < 6; ++slot)
                if (hotbar[slot] == item) { present = TRUE; break; }
            if (!present) {
                typedef BOOL (__thiscall *InventoryGrantFn)(void *, DWORD);
                if (((InventoryGrantFn)(uintptr_t)0x00506170)(hotbar, bridge_pusca_attacks[i].row.hash))
                    BridgeMaybeUnlockItemSwitch((BYTE *)GetModuleHandleW(NULL));
                else
                    Log("Pusca item owner changed but Pitfall rejected inventory rebind: %s", bridge_pusca_attacks[i].name);
            }
        }
        LONG slot = BRIDGE_PUSCA_QUICK_SLOT_UNASSIGNED;
        for (LONG at = 0; at < 4; ++at)
            if (hotbar[at] == item) { slot = at; break; }
        InterlockedExchange(&state->quickSlot[i], slot);
    }
}

static void BridgeProcessPuscaInventoryRequest(void) {
    BridgePuscaInventoryState *state = bridge_pusca_inventory_state;
    if (!state || InterlockedCompareExchange(&state->magic, 0, 0) != BRIDGE_PUSCA_INVENTORY_MAGIC ||
        InterlockedCompareExchange(&state->version, 0, 0) != BRIDGE_PUSCA_INVENTORY_VERSION) return;
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i) {
        LONG command = InterlockedCompareExchange(&state->command[i], 0, 0);
        if (command <= BRIDGE_PUSCA_COMMAND_NONE || command >= BRIDGE_PUSCA_COMMAND_RESERVED ||
            InterlockedCompareExchange(&state->command[i], BRIDGE_PUSCA_COMMAND_PROCESSING, command) != command)
            continue;
        LONG sequence = InterlockedCompareExchange(&state->requestSequence[i], 0, 0);
        BOOL ok = command == BRIDGE_PUSCA_COMMAND_GRANT ? BridgePuscaNativeGrant(i) :
            command == BRIDGE_PUSCA_COMMAND_REMOVE ? BridgePuscaNativeRemove(i) : FALSE;
        LONG result = ok ? 1 : command == BRIDGE_PUSCA_COMMAND_GRANT || command == BRIDGE_PUSCA_COMMAND_REMOVE ? 6 : 5;
        if (ok) BridgeMaybeUnlockItemSwitch((BYTE *)GetModuleHandleW(NULL));
        InterlockedExchange(&state->result[i], result);
        InterlockedExchange(&state->completedSequence[i], sequence);
        InterlockedExchange(&state->command[i], BRIDGE_PUSCA_COMMAND_NONE);
    }
    BridgePuscaSyncItems();
}

#endif /* GIZMO86_PUSCA_NATIVE_INVENTORY_H */
