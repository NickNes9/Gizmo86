/* Game-owned EIInventory Add/Remove/selection routes for the separate Crystal.
 * These run only on the engine update thread after exact-build validation. */
#ifndef GIZMO86_CRYSTAL_NATIVE_CONTROL_H
#define GIZMO86_CRYSTAL_NATIVE_CONTROL_H

static const BYTE bridge_crystal_request_equip_code[] = {
    0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x8b,0x4d,0x08,0x3b,0x48,0x10,
    0x74,0x10,0x8b,0x55,0xfc,0x8b,0x45,0x08,0x89,0x42,0x14,0xb8,0x01,0x00,0x00,0x00,
    0xeb,0x02,0x33,0xc0,0x8b,0xe5,0x5d,0xc2,0x04,0x00
};

static BOOL BridgeCrystalNativeContext(void ***hotbarOut) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (!hotbarOut || (uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0) ||
        !BridgeLivePlayerReady(base) || !BridgeInventoryCodeMatches(base)) return FALSE;
    BYTE *player = *(BYTE **)(base + 0x517034);
    if (!BridgeRange(player, 0x940, FALSE)) return FALSE;
    void **hotbar = *(void ***)(player + 0x93c);
    if (!BridgeRange(hotbar, 6 * sizeof(*hotbar), TRUE)) return FALSE;
    BYTE *request = (BYTE *)(uintptr_t)0x005069b0;
    if (!BridgeRange(request, sizeof(bridge_crystal_request_equip_code), FALSE) ||
        memcmp(request, bridge_crystal_request_equip_code, sizeof(bridge_crystal_request_equip_code))) return FALSE;
    *hotbarOut = hotbar;
    return TRUE;
}

static BOOL BridgeCrystalNativeEnsureObject(void **itemOut) {
    if (!itemOut || !BridgeCrystalNativePrepareFactory(&bridge_crystal_extra_row)) return FALSE;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!harry) {
        Log("Magic Crystal item refused: live Harry owner is unavailable");
        return FALSE;
    }
    if (!bridge_crystal_extra_row.object) {
        void *item = BridgeCrystalCreateNativeItem();
        if (!BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, TRUE) ||
            *(const DWORD *)item != (DWORD)(uintptr_t)bridge_crystal_native_vtable) return FALSE;
        bridge_crystal_extra_row.object = (DWORD)(uintptr_t)item;
    }
    void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
    if (!BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, TRUE) ||
        *(const DWORD *)item != (DWORD)(uintptr_t)bridge_crystal_native_vtable) return FALSE;
    /* Refresh ownership after actor recreation / character changes. */
    *(BYTE **)((BYTE *)item + 0x20) = harry;
    if (*(BYTE **)((BYTE *)item + 0x20) != harry ||
        !BridgeRange(harry, 0x298, FALSE)) {
        Log("Magic Crystal item refused: owner pointer failed validation");
        return FALSE;
    }
    *itemOut = item;
    return TRUE;
}

static BOOL BridgeCrystalNativeQuickSlotContains(void **hotbar, void *item) {
    if (!hotbar || !item) return FALSE;
    for (unsigned slot = 0; slot < 4; ++slot)
        if (hotbar[slot] == item) return TRUE;
    return FALSE;
}

static volatile LONG bridge_crystal_last_wheel_slot = -1;

static int BridgeCrystalRememberedWheelSlot(void) {
    LONG slot = InterlockedCompareExchange(&bridge_crystal_last_wheel_slot, 0, 0);
    /* Pitfall temporarily clears the four wheel pointers while changing the
     * selected item and keeps the active item in slot 4/5. Retain its last
     * confirmed tile for as long as it remains owned; removal clears this cache. */
    return slot >= 0 && slot < 4 ? (int)slot : -1;
}

static int BridgeCrystalNativeQuickSlotIndex(void **hotbar, void *item) {
    if (!hotbar || !item) return -1;
    for (int slot = 0; slot < 4; ++slot) {
        if (hotbar[slot] == item) return slot;
    }
    return -1;
}

static int BridgeCrystalNativeReferencedSlot(void **hotbar, void *item) {
    if (!hotbar || !item) return -1;
    for (unsigned slot = 0; slot < 6; ++slot)
        if (hotbar[slot] == item) return (int)slot;
    return -1;
}

static int BridgeCrystalQuickSlot(BYTE *base) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
    if (!state || !item || !InterlockedCompareExchange(&state->owned, 0, 0)) return -1;
    /* Pitfall transiently clears the player/hotbar pointers while it changes
     * item-wheel selection. Keep drawing in the last confirmed tile during
     * that short gap; removal resets both ownership and this cached slot. */
    if (!BridgeLivePlayerReady(base)) return BridgeCrystalRememberedWheelSlot();
    BYTE *player = *(BYTE **)(base + 0x517034);
    if (!BridgeRange(player, 0x940, FALSE)) return BridgeCrystalRememberedWheelSlot();
    void **hotbar = *(void ***)(player + 0x93c);
    if (!BridgeRange(hotbar, 6 * sizeof(*hotbar), FALSE)) return BridgeCrystalRememberedWheelSlot();
    int remembered = BridgeCrystalRememberedWheelSlot();
    int slot = BridgeCrystalNativeQuickSlotIndex(hotbar, item);
    if (slot >= 0) {
        InterlockedExchange(&bridge_crystal_last_wheel_slot, slot);
        return slot;
    }
    /* Pitfall briefly clears/moves item pointers while changing the selected
     * wheel slot. The Crystal overlay is drawn from EndScene, so treating that
     * one-frame gap as an unassigned item makes its icon flash. Ownership is
     * already checked above; retain the last real wheel slot during the gap. */
    return remembered;
}

static BOOL BridgeCrystalHasQuickSlot(BYTE *base) {
    return BridgeCrystalQuickSlot(base) >= 0;
}

static BOOL BridgeCrystalNativeGrant(void) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    void **hotbar = NULL;
    void *item = NULL;
    if (!state || !BridgeCrystalNativeContext(&hotbar)) {
        Log("Magic Crystal Add refused: native inventory is not ready");
        return FALSE;
    }
    /* The lookup hook exposes the descriptor only while this separate session
     * flag is set. The stock nine-row table is not touched. */
    InterlockedExchange(&state->owned, 1);
    bridge_crystal_extra_row.owned = 1;
    if (!BridgeCrystalNativeEnsureObject(&item)) {
        InterlockedExchange(&state->owned, 0);
        bridge_crystal_extra_row.owned = 0;
        Log("Magic Crystal Add refused: native item object failed validation");
        return FALSE;
    }
    typedef BOOL (__thiscall *InventoryGrantFn)(void *, DWORD);
    BOOL granted = ((InventoryGrantFn)(uintptr_t)0x00506170)(hotbar, BRIDGE_CRYSTAL_ITEM_KEY);
    int quickSlot = BridgeCrystalNativeQuickSlotIndex(hotbar, item);
    if (!granted || !bridge_crystal_extra_row.owned) {
        InterlockedExchange(&state->owned, 0);
        bridge_crystal_extra_row.owned = 0;
        Log("Magic Crystal Add failed: native result=%d", granted ? 1 : 0);
        return FALSE;
    }
    InterlockedExchange(&state->quickSlot, quickSlot >= 0
        ? quickSlot : BRIDGE_CRYSTAL_QUICK_SLOT_UNASSIGNED);
    Log("Magic Crystal Add: game inventory accepted Crystal; quickSlot=%d%s; selector population will be logged when opened",
        quickSlot, quickSlot < 0 ? " (use Pitfall's item selector to assign a wheel slot)" : "");
    return TRUE;
}

static BOOL BridgeCrystalNativeRemove(void) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    void **hotbar = NULL;
    void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
    if (!state || !InterlockedCompareExchange(&state->owned, 0, 0) || !item ||
        !BridgeCrystalNativeContext(&hotbar)) {
        Log("Magic Crystal Remove refused: native item or inventory is not ready");
        return FALSE;
    }
    typedef BOOL (__thiscall *InventoryRemoveFn)(void *, DWORD);
    BOOL removed = ((InventoryRemoveFn)(uintptr_t)0x005061b0)(hotbar, BRIDGE_CRYSTAL_ITEM_KEY);
    int referencedSlot = BridgeCrystalNativeReferencedSlot(hotbar, item);
    if (!removed || referencedSlot >= 0) {
        Log("Magic Crystal Remove failed: native result=%d remainingSlot=%d; ownership retained",
            removed ? 1 : 0, referencedSlot);
        return FALSE;
    }
    InterlockedExchange(&state->owned, 0);
    bridge_crystal_extra_row.owned = 0;
    InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNASSIGNED);
    InterlockedExchange(&bridge_crystal_last_wheel_slot, -1);
    Log("Magic Crystal Remove: game inventory removed Crystal from all six slots");
    return TRUE;
}

static BOOL BridgeCrystalNativeEquip(BOOL equip) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    void **hotbar = NULL;
    void *item = NULL;
    if (!state || !InterlockedCompareExchange(&state->owned, 0, 0) ||
        !BridgeCrystalNativeContext(&hotbar) || !BridgeCrystalNativeEnsureObject(&item)) {
        Log("Magic Crystal Equip refused: native item or inventory is not ready");
        return FALSE;
    }
    BYTE *currentHarry = BridgeCrystalCurrentHarry();
    BYTE *itemHarry = *(BYTE **)((BYTE *)item + 0x20);
    if (!currentHarry || itemHarry != currentHarry ||
        !BridgeRange(currentHarry, 0x298, FALSE)) {
        Log("Magic Crystal Equip refused: owner is missing or stale");
        return FALSE;
    }
    BOOL current = hotbar[4] == item;
    BOOL pending = hotbar[5] == item;
    if (equip && !current && !pending && !BridgeCrystalNativeQuickSlotContains(hotbar, item)) {
        Log("Magic Crystal Equip refused: Crystal has no quick slot; open the item selector first");
        return FALSE;
    }
    if (!equip && !current && !pending) {
        InterlockedExchange(&state->equipped, 0);
        return TRUE;
    }
    typedef BOOL (__thiscall *RequestEquipFn)(void *, void *);
    RequestEquipFn requestEquip = (RequestEquipFn)(uintptr_t)0x005069b0;
    if (equip) {
        BOOL requested = requestEquip(hotbar, item);
        if (!requested && hotbar[4] != item && hotbar[5] != item) return FALSE;
        Log("Magic Crystal Equip: native item switch requested; owner=%p", currentHarry);
        return TRUE;
    }
    if (current) {
        BOOL requested = requestEquip(hotbar, NULL);
        if (!requested && hotbar[5] != NULL) return FALSE;
        Log("Magic Crystal Unequip: native switch away requested");
        return TRUE;
    }
    if (!hotbar[4] && pending) {
        typedef void (__thiscall *SetCurrentItemFn)(void *, void *);
        ((SetCurrentItemFn)(uintptr_t)0x00506690)(hotbar, NULL);
        InterlockedExchange(&state->equipped, 0);
        return hotbar[4] == NULL && hotbar[5] == NULL;
    }
    return TRUE;
}

static void BridgeCrystalSyncNativeItem(DWORD *row) {
    static LONG lastLoggedEquipped = -1;
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!row || !state) return;
    BOOL owned = InterlockedCompareExchange(&state->owned, 0, 0) != 0;
    row[5] = owned ? 1u : 0u;
    if (!owned) {
        InterlockedExchange(&state->equipped, 0);
        InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNASSIGNED);
        if (InterlockedExchange(&lastLoggedEquipped, 0) != 0)
            Log("Magic Crystal state: not owned");
        return;
    }
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeLivePlayerReady(base)) {
        InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNKNOWN);
        return;
    }
    BYTE *player = *(BYTE **)(base + 0x517034);
    if (!BridgeRange(player, 0x940, FALSE)) {
        InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNKNOWN);
        return;
    }
    void **hotbar = *(void ***)(player + 0x93c);
    if (!BridgeRange(hotbar, 6 * sizeof(*hotbar), FALSE)) {
        InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNKNOWN);
        return;
    }
    void *item = (void *)(uintptr_t)row[1];
    InterlockedExchange(&state->quickSlot, BridgeCrystalNativeQuickSlotIndex(hotbar, item));
    BOOL equipped = item && hotbar[4] == item;
    InterlockedExchange(&state->equipped, equipped ? 1 : 0);
    LONG previous = InterlockedExchange(&lastLoggedEquipped, equipped ? 1 : 0);
    if (previous != (equipped ? 1 : 0))
        Log("Magic Crystal state: %s", equipped ? "equipped in Pitfall" : "owned, not currently held");
}
#endif
