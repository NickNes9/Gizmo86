/* Source-only candidate. Queued on the verified keyboard/game thread. No direct flag writes.
 * Native ABI corroborated by saved unpacked script wrappers at 0x4e9e00 / 0x4e9e60.
 * See docs/RUNTIME-U06-INVENTORY.md for provenance and the pending gameplay gate. */
#define BRIDGE_INVENTORY_HEADER "GIZMO86ITEM1\n"
static DWORD bridge_inventory_last_poll;
static volatile LONG bridge_item_switch_unlock_state;
/* -1 follows the verified five-item rule; 1 forces the selector on for this process. */
static volatile LONG bridge_item_switch_manual_override = -1;
static volatile LONG bridge_item_switch_auto_refresh;
static volatile LONG bridge_stink_bomb_manual_override = 0; /* Default disabled; explicit Gizmo Add/Remove enables or disables it. */
static DWORD bridge_stink_bomb_last_enforce_tick;
static volatile LONG bridge_stink_bomb_enforce_logs;
static const BYTE bridge_inventory_add_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8,0x8b,0x45,0x08,0x50,0xe8,0x4e,0x0d,
    0x00,0x00,0x83,0xc4,0x04,0x89,0x45,0xfc,0x83,0x7d,0xfc,0x00,0x74,0x0f,0x8b,0x4d,
    0xfc,0xe8,0x5a,0x15,0x00,0x00,0xb8,0x01,0x00,0x00,0x00,0xeb,0x02,0x33,0xc0,0x8b,
    0xe5,0x5d,0xc2,0x04,0x00,
};
static const BYTE bridge_inventory_remove_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8,0x8b,0x45,0x08,0x50,0xe8,0x0e,0x0d,
    0x00,0x00,0x83,0xc4,0x04,0x89,0x45,0xfc,0x83,0x7d,0xfc,0x00,0x74,0x76,0x8b,0x4d,
    0xf8,0x8b,0x55,0xfc,0x3b,0x51,0x10,0x75,0x0a,0x6a,0x00,0x8b,0x4d,0xf8,0xe8,0xad,
    0x04,0x00,0x00,0x8b,0x45,0xf8,0x8b,0x08,0x3b,0x4d,0xfc,0x75,0x09,0x8b,0x55,0xf8,
    0xc7,0x02,0x00,0x00,0x00,0x00,0x8b,0x45,0xf8,0x8b,0x48,0x04,0x3b,0x4d,0xfc,0x75,
    0x0a,0x8b,0x55,0xf8,0xc7,0x42,0x04,0x00,0x00,0x00,0x00,0x8b,0x45,0xf8,0x8b,0x48,
    0x08,0x3b,0x4d,0xfc,0x75,0x0a,0x8b,0x55,0xf8,0xc7,0x42,0x08,0x00,0x00,0x00,0x00,
    0x8b,0x45,0xf8,0x8b,0x48,0x0c,0x3b,0x4d,0xfc,0x75,0x0a,0x8b,0x55,0xf8,0xc7,0x42,
    0x0c,0x00,0x00,0x00,0x00,0x8b,0x4d,0xfc,0xe8,0x33,0x14,0x00,0x00,0xb8,0x01,0x00,
    0x00,0x00,0xeb,0x02,0x33,0xc0,0x8b,0xe5,0x5d,0xc2,0x04,0x00,
};
static const BYTE bridge_inventory_lookup_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x08,0x8b,0x45,0x08,0x3b,0x05,0x7c,0xec,0x8e,0x00,0x75,
    0x15,0x8a,0x0d,0x22,0xda,0x90,0x00,0x88,0x4d,0xfb,0x0f,0xb6,0x55,0xfb,0x85,0xd2,
    0x75,0x04,0x33,0xc0,0xeb,0x45,0xc7,0x05,0x84,0xec,0x8e,0x00,0x01,0x00,0x00,0x00,
    0xc7,0x45,0xfc,0x00,0x00,0x00,0x00,0xeb,0x09,0x8b,0x45,0xfc,0x83,0xc0,0x01,0x89,
    0x45,0xfc,0x83,0x7d,0xfc,0x09,0x7d,0x21,0x8b,0x4d,0xfc,0x6b,0xc9,0x1c,0x8b,0x55,
    0x08,0x3b,0x91,0x9c,0xeb,0x8e,0x00,0x75,0x0e,0x8b,0x45,0xfc,0x6b,0xc0,0x1c,0x8b,
    0x80,0x94,0xeb,0x8e,0x00,0xeb,0x04,0xeb,0xd0,0x33,0xc0,0x8b,0xe5,0x5d,0xc3,
};
static const BYTE bridge_inventory_unlock_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x24,0x89,0x4d,0xdc,0x8b,0x45,0xdc,0x8b,0x10,0x8b,0x4d,
    0xdc,0xff,0x52,0x38,0x89,0x45,0xf8,0x8b,0x45,0xf8,0xc7,0x40,0x14,0x01,0x00,0x00,
    0x00,0x8b,0x4d,0xf8,0x83,0xc1,0x14,0x51,0x8b,0x55,0xf8,0x8b,0x42,0x18,0x50,0x8b,
    0x0d,0x58,0x00,0x92,0x00,0xe8,0xe6,0x85,0x15,0x00,0x8b,0x4d,0xf8,0x8b,0x51,0x04,
    0x8b,0x45,0xf8,0x8b,0x48,0x04,0x8b,0x12,0xff,0x52,0x34,0x85,0xc0,0x75,0x21,0xa1,
    0xa0,0x70,0x91,0x00,0x89,0x45,0xf0,0x83,0x7d,0xf0,0x00,0x74,0x13,0x8b,0x0d,0xa0,
    0x70,0x91,0x00,0x89,0x4d,0xec,0x8b,0x55,0xec,0xc6,0x82,0xf4,0x18,0x00,0x00,0x01,
    0xa1,0x34,0x70,0x91,0x00,0x89,0x45,0xe8,0x8b,0x4d,0xe8,0x8b,0x91,0x3c,0x09,0x00,
    0x00,0x89,0x55,0xfc,0x83,0x7d,0xfc,0x00,0x0f,0x84,0xbf,0x00,0x00,0x00,0x8b,0x45,
    0xf8,0x8b,0x48,0x04,0x89,0x4d,0xe4,0x8b,0x55,0xfc,0x8b,0x02,0x3b,0x45,0xe4,0x75,
    0x06,0xc6,0x45,0xe3,0x01,0xeb,0x37,0x8b,0x4d,0xfc,0x8b,0x51,0x04,0x3b,0x55,0xe4,
    0x75,0x06,0xc6,0x45,0xe3,0x01,0xeb,0x26,0x8b,0x45,0xfc,0x8b,0x48,0x08,0x3b,0x4d,
    0xe4,0x75,0x06,0xc6,0x45,0xe3,0x01,0xeb,0x15,0x8b,0x55,0xfc,0x8b,0x42,0x0c,0x3b,
    0x45,0xe4,0x75,0x06,0xc6,0x45,0xe3,0x01,0xeb,0x04,0xc6,0x45,0xe3,0x00,0x0f,0xb6,
    0x4d,0xe3,0x85,0xc9,0x75,0x67,0x8b,0x55,0xfc,0x83,0x3a,0x00,0x75,0x09,0xc7,0x45,
    0xf4,0x00,0x00,0x00,0x00,0xeb,0x3d,0x8b,0x45,0xfc,0x83,0x78,0x04,0x00,0x75,0x09,
    0xc7,0x45,0xf4,0x01,0x00,0x00,0x00,0xeb,0x2b,0x8b,0x4d,0xfc,0x83,0x79,0x08,0x00,
    0x75,0x09,0xc7,0x45,0xf4,0x02,0x00,0x00,0x00,0xeb,0x19,0x8b,0x55,0xfc,0x83,0x7a,
    0x0c,0x00,0x75,0x09,0xc7,0x45,0xf4,0x03,0x00,0x00,0x00,0xeb,0x07,0xc7,0x45,0xf4,
    0xff,0xff,0xff,0xff,0x83,0x7d,0xf4,0xff,0x74,0x13,0x8b,0x45,0xf8,0x8b,0x48,0x0c,
    0x51,0x8b,0x55,0xf4,0x52,0x8b,0x4d,0xfc,0xe8,0x03,0xe5,0xff,0xff,0x8b,0xe5,0x5d,
    0xc3,
};
static const BYTE bridge_inventory_disable_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x10,0x89,0x4d,0xf0,0x8b,0x45,0xf0,0x8b,0x10,0x8b,0x4d,
    0xf0,0xff,0x52,0x38,0x89,0x45,0xfc,0x8b,0x45,0xfc,0x8b,0x48,0x04,0x8b,0x55,0xfc,
    0x8b,0x42,0x04,0x8b,0x11,0x8b,0xc8,0xff,0x52,0x34,0x85,0xc0,0x75,0x21,0xa1,0xa0,
    0x70,0x91,0x00,0x89,0x45,0xf8,0x83,0x7d,0xf8,0x00,0x74,0x13,0x8b,0x0d,0xa0,0x70,
    0x91,0x00,0x89,0x4d,0xf4,0x8b,0x55,0xf4,0xc6,0x82,0xf4,0x18,0x00,0x00,0x00,0x8b,
    0x45,0xfc,0xc7,0x40,0x14,0x00,0x00,0x00,0x00,0x8b,0x4d,0xfc,0x83,0xc1,0x14,0x51,
    0x8b,0x55,0xfc,0x8b,0x42,0x18,0x50,0x8b,0x0d,0x58,0x00,0x92,0x00,0xe8,0x2e,0x86,
    0x15,0x00,0x8b,0xe5,0x5d,0xc3,
};
static BOOL BridgeInventoryCodeMatches(BYTE *base) {
    if (!BridgeRange(base + 0x106170, sizeof(bridge_inventory_add_code), FALSE) || memcmp(base + 0x106170, bridge_inventory_add_code, sizeof(bridge_inventory_add_code))) return FALSE;
    if (!BridgeRange(base + 0x1061B0, sizeof(bridge_inventory_remove_code), FALSE) || memcmp(base + 0x1061B0, bridge_inventory_remove_code, sizeof(bridge_inventory_remove_code))) return FALSE;
    const BYTE *lookup = base + 0x106ED0;
    if (!BridgeRange(lookup, sizeof(bridge_inventory_lookup_code), FALSE) ||
        (memcmp(lookup, bridge_inventory_lookup_code, sizeof(bridge_inventory_lookup_code)) &&
         !BridgeCrystalOwnsInventoryLookup(lookup))) return FALSE;
    if (!BridgeRange(base + 0x1076F0, sizeof(bridge_inventory_unlock_code), FALSE) || memcmp(base + 0x1076F0, bridge_inventory_unlock_code, sizeof(bridge_inventory_unlock_code))) return FALSE;
    if (!BridgeRange(base + 0x107670, sizeof(bridge_inventory_disable_code), FALSE) || memcmp(base + 0x107670, bridge_inventory_disable_code, sizeof(bridge_inventory_disable_code))) return FALSE;
    return TRUE;
}
static BOOL BridgeInventoryWriteBoolean(BYTE *address, BYTE value, const char *label) {
    if (value > 1 || !BridgeRange(address, 1, FALSE) || *address > 1) return FALSE;
    if (*address == value) return TRUE;
    DWORD oldProtection = 0, unused = 0;
    if (!VirtualProtect(address, 1, PAGE_EXECUTE_READWRITE, &oldProtection)) {
        Log("inventory gate: could not open %s for update error=%lu", label, (unsigned long)GetLastError());
        return FALSE;
    }
    *address = value;
    FlushInstructionCache(GetCurrentProcess(), address, 1);
    BOOL restored = VirtualProtect(address, 1, oldProtection, &unused);
    if (!restored || *address != value)
        Log("inventory gate: %s update did not verify value=%u protectionRestored=%d",
            label, (unsigned)*address, restored ? 1 : 0);
    return restored && *address == value;
}
static int BridgeInventoryIndex(uint32_t hash) {
    switch (hash) {
        case 0x915AA574u: return 0; case 0x04ADF9C7u: return 1;
        case 0xC024157Cu: return 2; case 0x9608A818u: return 3;
        case 0xEE6B156Eu: return 4; case 0xFB3D82ACu: return 5;
        case 0xCFC909C3u: return 6; case 0xE51C8F72u: return 7;
        case 0x55A51DABu: return 8;
        default: return -1;
    }
}
static void BridgeMaybeSyncStinkBombGate(BYTE *base) {
    if ((uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base) || !BridgeInventoryCodeMatches(base)) return;
    BYTE *item = base + 0x4EEB90 + 8 * 0x1c;
    BYTE *gate = base + 0x50DA22;
    if (!BridgeRange(item, 28, FALSE) || *(DWORD *)(item + 12) != 0x55A51DABu ||
        *(DWORD *)(item + 20) > 1 || !BridgeRange(gate, 1, FALSE) || *gate > 1) return;
    BOOL owned = *(DWORD *)(item + 20) != 0;
    LONG manualOverride = InterlockedCompareExchange(&bridge_stink_bomb_manual_override, -1, -1);
    BYTE desired = manualOverride >= 0 ? (manualOverride ? 1 : 0) : (owned ? 1 : 0);
    if (*gate == desired) return;
    if (BridgeInventoryWriteBoolean(gate, desired, "Stink Bomb item lookup"))
        Log("Stink Bomb item gate: %s (ownership=%u source=%s)", desired ? "enabled" : "disabled",
            (unsigned)owned, manualOverride >= 0 ? "Gizmo override" : "live ownership");
}
/* The game can reassert the Stink Bomb ownership row after its own inventory
 * refresh. When the user has explicitly disabled it, reconcile that row with
 * the same native Remove routine used by the UI. This runs from the verified
 * keyboard/game-thread poll and is throttled so it never becomes a render-loop
 * write. */
static void BridgeEnforceStinkBombRemoval(BYTE *base) {
    if (InterlockedCompareExchange(&bridge_stink_bomb_manual_override, -1, -1) != 0 ||
        (uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base) ||
        !BridgeInventoryCodeMatches(base)) return;
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_stink_bomb_last_enforce_tick) < 250u) return;
    bridge_stink_bomb_last_enforce_tick = now;

    BYTE *item = base + 0x4EEB90 + 8 * 0x1c;
    DWORD *playerSlot = (DWORD *)(base + 0x517034);
    BYTE *player = (BYTE *)(uintptr_t)*playerSlot;
    if (!BridgeRange(item, 28, TRUE) || *(DWORD *)(item + 12) != 0x55A51DABu ||
        *(DWORD *)(item + 20) > 1 ||
        !BridgeRange(player, 0x940, FALSE)) return;
    BYTE *hotbar = *(BYTE **)(player + 0x93c);
    BYTE *gate = base + 0x50DA22;
    BYTE *object = *(BYTE **)(item + 4);
    if (!BridgeRange(hotbar, 6 * sizeof(void *), TRUE) ||
        !BridgeRange(object, sizeof(void *), FALSE) ||
        !BridgeRange(gate, 1, FALSE) || *gate > 1) return;

    BOOL referencedBefore = FALSE;
    for (unsigned slot = 0; slot < 6; ++slot)
        if (((void **)hotbar)[slot] == object) referencedBefore = TRUE;
    if (!*(DWORD *)(item + 20) && !referencedBefore) return;

    BOOL gateWasOff = *gate == 0;
    if (gateWasOff && !BridgeInventoryWriteBoolean(gate, 1, "Stink Bomb item lookup for disabled-state reconciliation"))
        return;
    typedef int (__thiscall *InventoryRemoveFn)(void *, uint32_t);
    int accepted = ((InventoryRemoveFn)(base + 0x1061B0))(hotbar, 0x55A51DABu);
    if (*playerSlot != (DWORD)(uintptr_t)player || *(BYTE **)(player + 0x93c) != hotbar ||
        !BridgeRange(hotbar, 6 * sizeof(void *), FALSE) ||
        !BridgeRange(item, 28, FALSE) || *(DWORD *)(item + 12) != 0x55A51DABu ||
        *(BYTE **)(item + 4) != object) {
        if (gateWasOff) BridgeInventoryWriteBoolean(gate, 0, "Stink Bomb item lookup");
        return;
    }
    BOOL owned = *(DWORD *)(item + 20) != 0;
    BOOL referenced = FALSE;
    for (unsigned slot = 0; slot < 6; ++slot)
        if (((void **)hotbar)[slot] == object) referenced = TRUE;
    if (gateWasOff) BridgeInventoryWriteBoolean(gate, 0, "Stink Bomb item lookup");
    LONG sample = InterlockedIncrement(&bridge_stink_bomb_enforce_logs);
    if (!owned && !referenced) {
        if (sample <= 8)
            Log("Stink Bomb disabled-state reconciliation removed the game-reasserted item");
    } else if (sample <= 16 || (sample % 16) == 0) {
        Log("Stink Bomb disabled-state reconciliation remains pending accepted=%d owned=%u referenced=%u",
            accepted ? 1 : 0, owned ? 1 : 0, referenced ? 1 : 0);
    }
}
static volatile LONG bridge_inventory_hud_guard_code_verified;
static int BridgeInventoryReadOwnedState(BYTE *base, DWORD *ownedMask, const char **reason) {
    if (ownedMask) *ownedMask = 0;
    if (reason) *reason = "unknown";
    /* Fail open unless this is the same ready PC build and the game-owned
     * inventory routines match the signatures already required for grants. */
    if ((uintptr_t)base != 0x400000) {
        if (reason) *reason = "build-mismatch";
        return -1;
    }
    if (!BridgeLivePlayerReady(base)) {
        if (reason) *reason = "player-not-ready";
        return -1;
    }
    if (InterlockedCompareExchange(&bridge_inventory_hud_guard_code_verified, 0, 0) != 1) {
        if (!BridgeInventoryCodeMatches(base)) {
            if (reason) *reason = "function-signature-mismatch";
            return -1;
        }
        InterlockedExchange(&bridge_inventory_hud_guard_code_verified, 1);
    }

    /* One contiguous range covers the fixed nine-row table. Avoid nine
     * VirtualQuery calls on every HUD render/replay, keeping all row checks. */
    if (!BridgeRange(base + 0x4EEB90, 9 * 0x1c, FALSE)) {
        if (reason) *reason = "table-unreadable";
        return -1;
    }
    DWORD mask = 0;
    for (unsigned i = 0; i < 9; ++i) {
        BYTE *item = base + 0x4EEB90 + i * 0x1c;
        if (BridgeInventoryIndex(*(DWORD *)(item + 12)) != (int)i) {
            if (reason) *reason = "row-id-mismatch";
            return -1;
        }
        DWORD owned = *(DWORD *)(item + 20);
        if (owned > 1) {
            if (reason) *reason = "invalid-ownership-flag";
            return -1;
        }
        if (owned) mask |= 1u << i;
    }

    if (ownedMask) *ownedMask = mask;
    if (reason) *reason = mask ? "owned" : "empty";
    return mask ? 1 : 0;
}
static BOOL BridgeInventoryHasAnyOwnedItem(BYTE *base) {
    static volatile LONG lastLoggedState = -2;
    static volatile LONG lastLoggedMask = -1;
    DWORD ownedMask = 0;
    const char *reason = "unknown";
    int state = BridgeInventoryReadOwnedState(base, &ownedMask, &reason);
    LONG previousState = InterlockedExchange(&lastLoggedState, state);
    LONG previousMask = InterlockedExchange(&lastLoggedMask, (LONG)ownedMask);
    if (previousState != state || previousMask != (LONG)ownedMask)
        Log("inventory HUD ownership state: state=%d reason=%s mask=%03lX",
            state, reason, (unsigned long)ownedMask);
    /* Unknown ownership fails open; suppress only after all nine rows validate empty. */
    if (state < 0) return TRUE;
    /* The validated ownership table is authoritative after a game-owned Remove.
     * Pitfall may retain a stale hotbar pointer; do not let it keep an empty HUD wheel visible. */
    return state != 0;
}
/* Sample recurring HUD diagnostics without changing HUD state. A quick slot can
 * alternate between classified and unclassified every frame during transitions. */
static BOOL BridgeInventoryLogHudEvent(volatile LONG *count) {
    LONG n = InterlockedIncrement(count);
    return n > 0 && (n <= 4 || (n & (n - 1)) == 0);
}
/* The wheel shows equipped slots. The selector uses full inventory ownership.
 * Resolve known pointers against ownership so stale removed items do not count. */
static BOOL BridgeInventoryHasEquippedQuickItem(BYTE *base) {
    static volatile LONG lastUnclassifiedItems[4];
    static volatile LONG lastStaleItems[4];
    static volatile LONG unclassifiedSeen[4], unclassifiedCleared[4];
    DWORD ownedMask;
    int state = BridgeInventoryReadOwnedState(base, &ownedMask, NULL);
    if (state <= 0) {
        if (state == 0) {
            for (unsigned slot = 0; slot < 4; ++slot) {
                if (InterlockedExchange(&lastUnclassifiedItems[slot], 0) != 0 &&
                    BridgeInventoryLogHudEvent(&unclassifiedCleared[slot]))
                    Log("inventory HUD unclassified quick-slot reference cleared: slot=%u", slot);
                if (InterlockedExchange(&lastStaleItems[slot], 0) != 0)
                    Log("inventory HUD stale quick-slot reference cleared: slot=%u", slot);
            }
        }
        return state < 0;
    }

    BYTE *player = *(BYTE **)(base + 0x517034);
    if (!BridgeRange(player, 0x940, FALSE)) return TRUE;
    void *const *hotbar = *(void *const **)(player + 0x93c);
    if (!BridgeRange(hotbar, 4 * sizeof(*hotbar), FALSE)) return TRUE;

    DWORD unclassifiedSlots = 0, staleSlots = 0;
    BOOL hasEquippedOwnedItem = FALSE;
    for (unsigned slot = 0; slot < 4; ++slot) {
        const void *equipped = hotbar[slot];
        if (!equipped) continue;
        BOOL known = FALSE;
        for (unsigned row = 0; row < 9; ++row) {
            const BYTE *item = base + 0x4eeb90 + row * 0x1c;
            if (*(void *const *)(item + 4) != equipped) continue;
            known = TRUE;
            if (ownedMask & (1u << row)) {
                hasEquippedOwnedItem = TRUE;
                break;
            }
            staleSlots |= 1u << slot;
            LONG previousPointer = InterlockedExchange(&lastStaleItems[slot], (LONG)(uintptr_t)equipped);
            if (previousPointer != (LONG)(uintptr_t)equipped &&
                BridgeInventoryLogHudEvent(&unclassifiedSeen[slot]))
                Log("inventory HUD ignored stale quick-slot reference: slot=%u row=%u item=%p ownership=0",
                    slot, row, equipped);
            break;
        }
        if (!known) {
            unclassifiedSlots |= 1u << slot;
            LONG previousPointer = InterlockedExchange(&lastUnclassifiedItems[slot], (LONG)(uintptr_t)equipped);
            if (previousPointer != (LONG)(uintptr_t)equipped)
                Log("inventory HUD visibility retained for unclassified quick-slot reference: slot=%u item=%p",
                    slot, equipped);
        }
    }
    for (unsigned slot = 0; slot < 4; ++slot) {
        if (!(unclassifiedSlots & (1u << slot)) &&
            InterlockedExchange(&lastUnclassifiedItems[slot], 0) != 0 &&
            BridgeInventoryLogHudEvent(&unclassifiedCleared[slot]))
            Log("inventory HUD unclassified quick-slot reference cleared: slot=%u", slot);
        if (!(staleSlots & (1u << slot)) && InterlockedExchange(&lastStaleItems[slot], 0) != 0)
            Log("inventory HUD stale quick-slot reference cleared: slot=%u", slot);
    }
    return hasEquippedOwnedItem || unclassifiedSlots != 0;
}

static void BridgeMaybeUnlockItemSwitch(BYTE *base) {
    LONG unlocked = InterlockedCompareExchange(&bridge_item_switch_unlock_state, 0, 0);
    LONG manualOverride = InterlockedCompareExchange(&bridge_item_switch_manual_override, 0, 0);
    LONG autoRefresh = InterlockedCompareExchange(&bridge_item_switch_auto_refresh, 0, 0);
    if (unlocked < 0 || (uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base) ||
        !BridgeInventoryCodeMatches(base) || (manualOverride != -1 && manualOverride != 1)) return;

    unsigned owned = 0;
    unsigned totalOwned = 0;
    for (unsigned i = 0; i < 9; ++i) {
        BYTE *item = base + 0x4EEB90 + i * 0x1c;
        if (!BridgeRange(item, 28, FALSE) || BridgeInventoryIndex(*(DWORD *)(item + 12)) != (int)i)
            return;
        DWORD state = *(DWORD *)(item + 20);
        if (state > 1) return;
        if (state) {
            ++totalOwned;
            if (i < 8) ++owned;
        }
    }

    /* Reaching the game's fifth-item milestone unlocks the selector for this session.
     * Keep that progression unlock through ordinary removals and level reloads while
     * any inventory remains; close it only when the entire inventory is empty. */
    /* An empty inventory always closes the selector, including a save that
     * already enabled it before Gizmo observed the unlock. Preserve a manual
     * preference so granting an item later can reactivate it. */
    unsigned extraOwned = BridgeExtraInventoryOwnedCount();
    totalOwned += extraOwned;
    int unslottedExtra = extraOwned ? BridgeExtraInventoryUnslottedState(base) : 0;
    BOOL needsExtraSlot = unslottedExtra > 0 || (unslottedExtra < 0 && extraOwned && totalOwned > 4);
    BOOL shouldEnable = totalOwned > 0 &&
        (manualOverride == 1 || owned >= 5 || needsExtraSlot || unlocked == 1);
    BOOL shouldRelock = totalOwned == 0 ||
        (manualOverride != 1 && autoRefresh == 1 && owned < 5);
    if (!shouldEnable && !shouldRelock) return;

    /* Archived PC Randomizer source: ensure_item_swap writes false to VA 0x9106A2
     * after LevelLoaded; CheatLab labels false as swapping enabled. Convert to RVA
     * for this fixed 0x400000 build and change it only after inventory code and all
     * nine ownership rows have matched. Gizmo preserves the unlock while any item
     * remains, restores the locked state only when all nine rows are empty, and
     * reapplies the unlocked value after level loads. */
    BYTE *gate = base + 0x5106A2;
    if (!BridgeRange(gate, 1, FALSE)) {
        InterlockedExchange(&bridge_item_switch_unlock_state, -1);
        Log("item switch gate: owned=%u/8 but candidate RVA 0x5106A2 is unreadable; left unchanged", owned);
        return;
    }
    BYTE before = *gate;
    if (before > 1) {
        InterlockedExchange(&bridge_item_switch_unlock_state, -1);
        Log("item switch gate: owned=%u/8 but candidate RVA 0x5106A2 was 0x%02X, not a boolean; left unchanged", owned, before);
        return;
    }
    BYTE desired = shouldEnable ? 0 : 1;
    if (before == desired) {
        if (shouldEnable && unlocked == 0) {
            InterlockedExchange(&bridge_item_switch_unlock_state, 1);
            Log("item switch gate: owned=%u/8; candidate was already enabled (RVA 0x5106A2=0)", owned);
        } else if (shouldRelock && unlocked == 1) {
            InterlockedExchange(&bridge_item_switch_unlock_state, 0);
            Log("item switch gate: relocked at empty inventory; candidate already set (RVA 0x5106A2=1)");
        }
        if (autoRefresh == 1) InterlockedExchange(&bridge_item_switch_auto_refresh, 0);
        return;
    }
    BOOL written = BridgeInventoryWriteBoolean(gate, desired, "item-switch selector");
    BYTE after = *gate;
    if (!written || after != desired) {
        InterlockedExchange(&bridge_item_switch_unlock_state, -1);
        Log("item switch gate: owned=%u/8 candidate RVA 0x5106A2 %u->%u result=verify-failed",
            owned, (unsigned)before, (unsigned)after);
        return;
    }
    InterlockedExchange(&bridge_item_switch_unlock_state, shouldEnable ? 1 : 0);
    if (autoRefresh == 1) InterlockedExchange(&bridge_item_switch_auto_refresh, 0);
    Log("item switch gate: owned=%u/8 total=%u/9 candidate RVA 0x5106A2 %u->%u result=%s",
        owned, totalOwned, (unsigned)before, (unsigned)after,
        shouldEnable ? (manualOverride == 1 ? "manually-unlocked" : "unlocked-or-preserved") :
        (autoRefresh == 1 ? "restored-five-item-rule" : "relocked-empty-inventory"));
}
static BOOL BridgeSetItemSwitchMode(BYTE *base, BOOL unlockImmediately, BOOL *unlocked) {
    if (!unlocked || (uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base) ||
        !BridgeInventoryCodeMatches(base)) return FALSE;
    unsigned ordinaryOwned = 0, totalOwned = 0;
    for (unsigned i = 0; i < 9; ++i) {
        BYTE *item = base + 0x4EEB90 + i * 0x1c;
        if (!BridgeRange(item, 28, FALSE) || BridgeInventoryIndex(*(DWORD *)(item + 12)) != (int)i ||
            *(DWORD *)(item + 20) > 1) return FALSE;
        if (*(DWORD *)(item + 20)) {
            ++totalOwned;
            if (i < 8) ++ordinaryOwned;
        }
    }
    BYTE *gate = base + 0x5106A2;
    if (!BridgeRange(gate, 1, FALSE) || *gate > 1) return FALSE;

    /* U is a process-session override. P returns to the existing automatic rule,
     * including immediately locking below five ordinary items. */
    InterlockedExchange(&bridge_item_switch_manual_override, unlockImmediately ? 1 : -1);
    InterlockedExchange(&bridge_item_switch_unlock_state, 0);
    InterlockedExchange(&bridge_item_switch_auto_refresh, unlockImmediately ? 0 : 1);
    BridgeMaybeUnlockItemSwitch(base);
    if (!BridgeRange(gate, 1, FALSE) || *gate > 1) return FALSE;
    BOOL expectedUnlocked = totalOwned > 0 && (unlockImmediately || ordinaryOwned >= 5);
    *unlocked = *gate == 0;
    return *unlocked == expectedUnlocked;
}
static BOOL BridgeInventoryHex64(const char *text, unsigned count, uint64_t *value) {
    *value = 0;
    for (unsigned i = 0; i < count; ++i) {
        int digit = BridgeLiveHexDigit(text[i]);
        if (digit < 0) return FALSE;
        *value = (*value << 4) | (unsigned)digit;
    }
    return TRUE;
}
static uint64_t BridgeInventoryFileTime(FILETIME value) {
    return ((uint64_t)value.dwHighDateTime << 32) | value.dwLowDateTime;
}
static BOOL BridgeInventoryWriteResult(const WCHAR *directory, const WCHAR *id,
    const char *status, uint32_t hash, BOOL owned, unsigned slots) {
    WCHAR leaf[MAX_PATH], path[MAX_PATH], temporary[MAX_PATH];
    int n = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-inventory-%lu-%ls.result", (unsigned long)GetCurrentProcessId(), id);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) return FALSE;
    n = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-inventory-%lu-%ls.result.tmp", (unsigned long)GetCurrentProcessId(), id);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH)) return FALSE;
    char body[160];
    n = _snprintf(body, sizeof(body), BRIDGE_INVENTORY_HEADER "%ls\n%s\n%08lx\n%d\n%X\nEND\n", id, status, (unsigned long)hash, owned ? 1 : 0, slots);
    if (n < 0 || n >= (int)sizeof(body)) return FALSE;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)n, &written, NULL) && written == (DWORD)n && FlushFileBuffers(file);
    CloseHandle(file);
    if (ok) ok = MoveFileExW(temporary, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    if (!ok) DeleteFileW(temporary);
    return ok;
}
static const char *BridgeInventoryApply(BYTE *base, uint32_t hash, BOOL grant, BOOL *owned, unsigned *slots) {
    int index = BridgeInventoryIndex(hash);
    if (index < 0 || !BridgeLivePlayerReady(base) || !BridgeInventoryCodeMatches(base)) return "REJECTED";
    DWORD *playerSlot = (DWORD *)(base + 0x517034);
    BYTE *player = (BYTE *)(uintptr_t)*playerSlot;
    if (!BridgeRange(player, 0x940, FALSE)) return "REJECTED";
    BYTE *hotbar = *(BYTE **)(player + 0x93c);
    BYTE *item = base + 0x4EEB90 + index * 0x1c;
    if (!BridgeRange(hotbar, 24, TRUE) || !BridgeRange(item, 28, TRUE) ||
        *(DWORD *)(item + 12) != hash || *(DWORD *)(item + 20) > 1) return "REJECTED";
    BYTE *object = *(BYTE **)(item + 4);
    if (!BridgeRange(object, sizeof(void *), FALSE)) return "REJECTED";
    BYTE *vtable = *(BYTE **)object;
    if (!BridgeRange(vtable, 0x3c, FALSE) || !BridgeRange(*(void **)(vtable + 0x38), 6, FALSE)) return "REJECTED";
    /* Unlock reads the save manager and selected player internally. Refuse absent dependencies. */
    if (!BridgeRange(base + 0x520058, sizeof(void *), FALSE) ||
        !BridgeRange(*(void **)(base + 0x520058), sizeof(void *), FALSE) || *playerSlot != (DWORD)(uintptr_t)player) return "REJECTED";
    /* A failed first native Remove must still enter the existing throttled
     * reconciliation path. Previously the explicit disabled override was set
     * only after readback verified removal, so the retry path could never run
     * for the very case it was designed to recover. */
    if (index == 8 && !grant)
        InterlockedExchange(&bridge_stink_bomb_manual_override, 0);
    BYTE *stinkGate = NULL;
    BOOL stinkGateWasOff = FALSE;
    if (index == 8) {
        stinkGate = base + 0x50DA22;
        if (!BridgeRange(stinkGate, 1, FALSE) || *stinkGate > 1) return "REJECTED";
        if (*stinkGate == 0) {
            if (!BridgeInventoryWriteBoolean(stinkGate, 1, "Stink Bomb item lookup")) return "REJECTED";
            stinkGateWasOff = TRUE;
        }
    }
    typedef int (__thiscall *InventoryFn)(void *, uint32_t);
    int accepted = ((InventoryFn)(base + (grant ? 0x106170 : 0x1061B0)))(hotbar, hash);
    /* The retail Remove routine's bool is not the ownership authority: on the
     * Stink Bomb row it can report failure after clearing the save-backed
     * ownership bit and wheel references. Let the verified readback decide for
     * that one item; keep the original return-value guard for all other items. */
    if (*playerSlot != (DWORD)(uintptr_t)player || *(BYTE **)(player + 0x93c) != hotbar) {
        if (stinkGateWasOff) {
            BridgeInventoryWriteBoolean(stinkGate, 0, "Stink Bomb item lookup");
        }
        return "VERIFY_FAILED";
    }
    if (!accepted) {
        if (index == 8 && !grant)
            Log("Stink Bomb Remove returned false; checking ownership and all six slots before deciding");
        else {
            if (stinkGateWasOff)
                BridgeInventoryWriteBoolean(stinkGate, 0, "Stink Bomb item lookup");
            return "VERIFY_FAILED";
        }
    }
    *owned = *(DWORD *)(item + 20) != 0;
    *slots = 0;
    for (unsigned i = 0; i < 4; ++i) if (((void **)hotbar)[i] == object) *slots |= 1u << i;
    BOOL verified = *owned == grant && (grant || (!*slots && ((void **)hotbar)[4] != object && ((void **)hotbar)[5] != object));
    if (index == 8) {
        if (verified) {
            /* The live game can re-enable this lookup gate after a manual remove.
             * Preserve the explicit Add/Remove choice for the rest of this process. */
            InterlockedExchange(&bridge_stink_bomb_manual_override, grant ? 1 : 0);
            BYTE desiredGate = grant ? 1 : 0;
            if (!BridgeInventoryWriteBoolean(stinkGate, desiredGate, "Stink Bomb item lookup"))
                Log("Stink Bomb ownership changed, but immediate lookup-gate synchronization failed; retrying on the next inventory poll");
        } else if (stinkGateWasOff && !*owned) {
            BridgeInventoryWriteBoolean(stinkGate, 0, "Stink Bomb item lookup");
        }
    }
    if (!verified) return "VERIFY_FAILED";
    return grant && !*slots ? "OWNED_NO_SLOT" : "APPLIED";
}
static void BridgeProcessLiveInventoryRequest(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_inventory_last_poll) < 250) return;
    bridge_inventory_last_poll = now;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return;
    BridgeMaybeUnlockItemSwitch(base);
    BridgeMaybeSyncStinkBombGate(base);
    BridgeEnforceStinkBombRemoval(base);
    WCHAR directory[MAX_PATH], prefix[80], leaf[MAX_PATH], pattern[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int n = _snwprintf(prefix, 80, L"gizmo86-live-inventory-%lu-", (unsigned long)GetCurrentProcessId());
    if (n < 0 || n >= 80) return;
    n = _snwprintf(leaf, MAX_PATH, L"%ls*.request", prefix);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, pattern, MAX_PATH)) return;
    WIN32_FIND_DATAW found;
    HANDLE search = FindFirstFileW(pattern, &found);
    if (search == INVALID_HANDLE_VALUE) return;
    FindClose(search);
    SIZE_T prefixLength = wcslen(prefix);
    if (wcslen(found.cFileName) != prefixLength + 40 || wcsncmp(found.cFileName, prefix, prefixLength) ||
        (found.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT))) return;
    WCHAR id[33]; memcpy(id, found.cFileName + prefixLength, 32 * sizeof(WCHAR)); id[32] = 0;
    if (!BridgeLiveIdIsHex(id) || wcscmp(found.cFileName + prefixLength + 32, L".request")) return;
    WCHAR pending[MAX_PATH], working[MAX_PATH];
    n = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-inventory-%lu-%ls.processing", (unsigned long)GetCurrentProcessId(), id);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, found.cFileName, pending, MAX_PATH) ||
        !BridgeLiveJoinPath(directory, leaf, working, MAX_PATH) || !MoveFileW(pending, working)) return;
    char body[128] = {0}; DWORD count = 0; BOOL readOk = FALSE;
    HANDLE file = CreateFileW(working, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (file != INVALID_HANDLE_VALUE) {
        BY_HANDLE_FILE_INFORMATION info;
        readOk = GetFileInformationByHandle(file, &info) && !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
            info.nFileSizeHigh == 0 && info.nFileSizeLow == 91 && ReadFile(file, body, sizeof(body), &count, NULL) && count == 91;
        CloseHandle(file);
    }
    uint64_t created = 0, expires = 0, hash64 = 0; BOOL owned = FALSE; unsigned slots = 0;
    BOOL isInventoryAction = body[80] == 'A' || body[80] == 'R';
    BOOL isSelectorAction = body[80] == 'U' || body[80] == 'P';
    BOOL valid = readOk && !memcmp(body, BRIDGE_INVENTORY_HEADER, 13) && body[45] == '\n' && body[62] == '\n' &&
        body[79] == '\n' && body[81] == '\n' && body[90] == '\n' && (isInventoryAction || isSelectorAction);
    for (unsigned i = 0; valid && i < 32; ++i) {
        int actual = BridgeLiveHexDigit(body[13 + i]);
        int expected = BridgeLiveHexDigit((char)id[i]);
        if (actual < 0 || actual != expected) valid = FALSE;
    }
    valid = valid && BridgeInventoryHex64(body + 46, 16, &created) && BridgeInventoryHex64(body + 63, 16, &expires) &&
        BridgeInventoryHex64(body + 82, 8, &hash64) &&
        (isInventoryAction ? BridgeInventoryIndex((uint32_t)hash64) >= 0 : hash64 == 0);
    FILETIME creation, exit, kernel, user, current; GetSystemTimeAsFileTime(&current);
    valid = valid && GetProcessTimes(GetCurrentProcess(), &creation, &exit, &kernel, &user) && created == BridgeInventoryFileTime(creation);
    uint64_t currentTime = BridgeInventoryFileTime(current);
    const char *status = "REJECTED";
    if (valid && (expires <= currentTime || expires - currentTime > 100000000ULL)) status = "EXPIRED";
    else if (valid && isSelectorAction) {
        BOOL selectorUnlocked = FALSE;
        if (BridgeSetItemSwitchMode(base, body[80] == 'U', &selectorUnlocked)) {
            owned = selectorUnlocked;
            status = "APPLIED";
        } else status = "VERIFY_FAILED";
    }
    else if (valid) status = BridgeInventoryApply(base, (uint32_t)hash64, body[80] == 'A', &owned, &slots);
    if (valid && body[80] == 'R' && strcmp(status, "APPLIED") == 0) {
        BOOL inventoryKnown = TRUE;
        BOOL inventoryEmpty = TRUE;
        for (unsigned i = 0; i < 9; ++i) {
            BYTE *item = base + 0x4EEB90 + i * 0x1c;
            if (!BridgeRange(item, 28, FALSE) || BridgeInventoryIndex(*(DWORD *)(item + 12)) != (int)i ||
                *(DWORD *)(item + 20) > 1) {
                inventoryKnown = FALSE;
                break;
            }
            if (*(DWORD *)(item + 20)) inventoryEmpty = FALSE;
        }
        if (inventoryKnown && inventoryEmpty) {
            /* A manual selector unlock survives ordinary item edits, but is cleared
             * after the last live removal leaves all inventory rows empty. */
            InterlockedExchange(&bridge_item_switch_manual_override, -1);
        }
    }
    if (strcmp(status, "APPLIED") == 0 || strcmp(status, "OWNED_NO_SLOT") == 0)
        BridgeMaybeUnlockItemSwitch(base);
    BridgeInventoryWriteResult(directory, id, status, (uint32_t)hash64, owned, slots);
    Log("live inventory request hash=%08lx operation=%c result=%s owned=%d slots=%X", (unsigned long)hash64,
        valid ? body[80] : '?', status, owned ? 1 : 0, slots);
    DeleteFileW(working);
}
