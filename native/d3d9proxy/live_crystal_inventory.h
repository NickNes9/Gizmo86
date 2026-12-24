/* Independent, process-local session state for the experimental Magic Crystal.
 * This deliberately does not extend or mutate Pitfall's nine saved inventory rows.
 * Gizmo owns this mapping; game-thread polling applies state transitions. */
#ifndef GIZMO86_LIVE_CRYSTAL_INVENTORY_H
#define GIZMO86_LIVE_CRYSTAL_INVENTORY_H

#define BRIDGE_CRYSTAL_INVENTORY_MAGIC 0x47384349L /* G8CI */
#define BRIDGE_CRYSTAL_INVENTORY_VERSION 2L
#define BRIDGE_CRYSTAL_INVENTORY_ASSET 0x8D758C1BUL /* "magic crystal" model CRC */
#define BRIDGE_CRYSTAL_RENDER_SCALE 0.01f /* shared render-only scale for held and thrown Crystal */
#define BRIDGE_CRYSTAL_QUICK_SLOT_UNKNOWN (-2L)
#define BRIDGE_CRYSTAL_QUICK_SLOT_UNASSIGNED (-1L)

enum {
    BRIDGE_CRYSTAL_COMMAND_NONE = 0,
    BRIDGE_CRYSTAL_COMMAND_GRANT = 1,
    BRIDGE_CRYSTAL_COMMAND_REMOVE = 2,
    BRIDGE_CRYSTAL_COMMAND_EQUIP = 3,
    BRIDGE_CRYSTAL_COMMAND_UNEQUIP = 4,
    BRIDGE_CRYSTAL_COMMAND_RESERVED = 0x7ffffffeL,
    BRIDGE_CRYSTAL_COMMAND_PROCESSING = 0x7fffffffL
};

enum {
    BRIDGE_CRYSTAL_STATUS_STARTING = 0,
    BRIDGE_CRYSTAL_STATUS_READY = 1,
    BRIDGE_CRYSTAL_STATUS_IN_FLIGHT = 3,
    BRIDGE_CRYSTAL_STATUS_ERROR = 4
};

enum {
    BRIDGE_CRYSTAL_RESULT_NONE = 0,
    BRIDGE_CRYSTAL_RESULT_APPLIED = 1,
    BRIDGE_CRYSTAL_RESULT_NOT_OWNED = 2,
    BRIDGE_CRYSTAL_RESULT_BUSY = 4,
    BRIDGE_CRYSTAL_RESULT_INVALID_COMMAND = 5,
    BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE = 6, BRIDGE_CRYSTAL_RESULT_TIMEOUT = 7
};

/* Stable 32-bit shared-memory layout for the managed controller.
 * Offsets: magic 0, version 4, command 8, requestSequence 12,
 * completedSequence 16, status 20, result 24, owned 28, equipped 32,
 * throwSequence 36, quickSlot 40 (-2 unknown, -1 unassigned, 0-3 wheel slot), lastThrowSequence 44,
 * lastThrowResult 48. Total size: 52 bytes. */
typedef struct {
    volatile LONG magic;
    volatile LONG version;
    volatile LONG command;
    volatile LONG requestSequence;
    volatile LONG completedSequence;
    volatile LONG status;
    volatile LONG result;
    volatile LONG owned;
    volatile LONG equipped;
    volatile LONG throwSequence;
    volatile LONG quickSlot;
    volatile LONG lastThrowSequence;
    volatile LONG lastThrowResult;
} BridgeCrystalInventoryState;

static BridgeCrystalInventoryState *bridge_crystal_inventory_state;
static HANDLE bridge_crystal_inventory_mapping;
static volatile LONG bridge_crystal_inventory_installed;

static BOOL BridgeCrystalInventoryCreateChannel(void) {
    if (bridge_crystal_inventory_state && bridge_crystal_inventory_mapping &&
        InterlockedCompareExchange(&bridge_crystal_inventory_state->magic, 0, 0) ==
            BRIDGE_CRYSTAL_INVENTORY_MAGIC) return TRUE;

    WCHAR name[100];
    _snwprintf(name, sizeof(name) / sizeof(name[0]),
        L"Local\\Gizmo86-CrystalInventory-v2-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeCrystalInventoryState), name);
    if (!mapping) return FALSE;
    BOOL existed = GetLastError() == ERROR_ALREADY_EXISTS;
    BridgeCrystalInventoryState *state = (BridgeCrystalInventoryState *)MapViewOfFile(
        mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(mapping); return FALSE; }

    if (existed) {
        if (InterlockedCompareExchange(&state->magic, 0, 0) != BRIDGE_CRYSTAL_INVENTORY_MAGIC ||
            InterlockedCompareExchange(&state->version, 0, 0) != BRIDGE_CRYSTAL_INVENTORY_VERSION) {
            UnmapViewOfFile(state);
            CloseHandle(mapping);
            return FALSE;
        }
    } else {
        ZeroMemory(state, sizeof(*state));
        InterlockedExchange(&state->version, BRIDGE_CRYSTAL_INVENTORY_VERSION);
        InterlockedExchange(&state->status, BRIDGE_CRYSTAL_STATUS_READY);
        InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNKNOWN);
        /* Publish magic last so readers never see a partly initialized block. */
        InterlockedExchange(&state->magic, BRIDGE_CRYSTAL_INVENTORY_MAGIC);
    }
    bridge_crystal_inventory_state = state;
    bridge_crystal_inventory_mapping = mapping;
    return TRUE;
}

/* Called from the verified PC executable's device initialization path. */
static BOOL BridgeInstallCrystalInventory(void) {
    if (InterlockedCompareExchange(&bridge_crystal_inventory_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint()) return FALSE;
    if (!BridgeCrystalInventoryCreateChannel()) {
        Log("Crystal session inventory unavailable: control channel could not be created");
        return FALSE;
    }
    InterlockedExchange(&bridge_crystal_inventory_installed, 1);
    Log("Crystal session inventory ready: independent ownership/equip channel initialized (no native save slot)");
    return TRUE;
}

/* These game-owned routes are implemented in crystal_native_control.h. */
static BOOL BridgeCrystalNativeGrant(void);
static BOOL BridgeCrystalNativeRemove(void);
static BOOL BridgeCrystalNativeEquip(BOOL equip);

/* Game-thread polling: atomically claims the single command slot. The managed
 * writer reserves it with RESERVED, writes requestSequence, then publishes the
 * command. The PROCESSING value prevents overlapping writes until completion. */
static void BridgeProcessCrystalInventoryRequest(void) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!state || InterlockedCompareExchange(&state->magic, 0, 0) != BRIDGE_CRYSTAL_INVENTORY_MAGIC ||
        InterlockedCompareExchange(&state->version, 0, 0) != BRIDGE_CRYSTAL_INVENTORY_VERSION) return;

    LONG command = InterlockedCompareExchange(&state->command, 0, 0);
    if (command <= BRIDGE_CRYSTAL_COMMAND_NONE || command >= BRIDGE_CRYSTAL_COMMAND_RESERVED) return;
    if (InterlockedCompareExchange(&state->command, BRIDGE_CRYSTAL_COMMAND_PROCESSING, command) != command) return;

    LONG sequence = InterlockedCompareExchange(&state->requestSequence, 0, 0);
    LONG owned = InterlockedCompareExchange(&state->owned, 0, 0) ? 1 : 0;
    LONG equipped = InterlockedCompareExchange(&state->equipped, 0, 0) ? 1 : 0;
    LONG result = BRIDGE_CRYSTAL_RESULT_APPLIED;
    LONG status = BRIDGE_CRYSTAL_STATUS_READY;

    switch (command) {
        case BRIDGE_CRYSTAL_COMMAND_GRANT:
            if (owned) result = BRIDGE_CRYSTAL_RESULT_BUSY;
            else if (!BridgeCrystalNativeGrant()) result = BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE;
            else {
                InterlockedExchange(&state->owned, 1);
                InterlockedExchange(&state->equipped, 0);
            }
            break;
        case BRIDGE_CRYSTAL_COMMAND_REMOVE:
            if (!owned) result = BRIDGE_CRYSTAL_RESULT_NOT_OWNED;
            else if (!BridgeCrystalNativeRemove()) result = BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE;
            else {
                InterlockedExchange(&state->equipped, 0);
                InterlockedExchange(&state->owned, 0);
                InterlockedExchange(&state->quickSlot, BRIDGE_CRYSTAL_QUICK_SLOT_UNASSIGNED);
            }
            break;
        case BRIDGE_CRYSTAL_COMMAND_EQUIP:
            if (!owned) result = BRIDGE_CRYSTAL_RESULT_NOT_OWNED;
            else if (!BridgeCrystalNativeEquip(TRUE)) result = BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE;
            break;
        case BRIDGE_CRYSTAL_COMMAND_UNEQUIP:
            if (!owned) result = BRIDGE_CRYSTAL_RESULT_NOT_OWNED;
            else if (!BridgeCrystalNativeEquip(FALSE)) result = BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE;
            break;
        default:
            result = BRIDGE_CRYSTAL_RESULT_INVALID_COMMAND;
            status = BRIDGE_CRYSTAL_STATUS_ERROR;
            break;
    }

    /* The Crystal uses a separate session channel from ordinary item requests.
     * Re-evaluate the native selector gate immediately after ownership changes,
     * just as the Pogo and stock inventory paths do. */
    if (result == BRIDGE_CRYSTAL_RESULT_APPLIED &&
        (command == BRIDGE_CRYSTAL_COMMAND_GRANT || command == BRIDGE_CRYSTAL_COMMAND_REMOVE))
        BridgeMaybeUnlockItemSwitch((BYTE *)GetModuleHandleW(NULL));

    InterlockedExchange(&state->status, status);
    InterlockedExchange(&state->result, result);
    InterlockedExchange(&state->completedSequence, sequence);
    InterlockedExchange(&state->command, BRIDGE_CRYSTAL_COMMAND_NONE);
}


/* Backend API: report actual launch success/failure for a consumed request. */
static void BridgeCrystalInventoryReportLaunch(DWORD sequence, LONG result) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!state || sequence == 0 ||
        InterlockedCompareExchange(&state->throwSequence, 0, 0) != (LONG)sequence) return;
    InterlockedExchange(&state->lastThrowSequence, (LONG)sequence);
    InterlockedExchange(&state->lastThrowResult, result);
    InterlockedExchange(&state->result, result);
    InterlockedExchange(&state->status,
        result == BRIDGE_CRYSTAL_RESULT_APPLIED ? BRIDGE_CRYSTAL_STATUS_IN_FLIGHT : BRIDGE_CRYSTAL_STATUS_ERROR);
}

/* Backend API: call on impact, timeout, or projectile destruction so another
 * Crystal can be used. Does not alter ownership or native inventory/save rows. */
static void BridgeCrystalInventoryFinishThrow(DWORD sequence, LONG result) {
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!state || sequence == 0 ||
        InterlockedCompareExchange(&state->throwSequence, 0, 0) != (LONG)sequence) return;
    InterlockedExchange(&state->lastThrowSequence, (LONG)sequence);
    InterlockedExchange(&state->lastThrowResult, result);
    InterlockedExchange(&state->result, result);
    InterlockedExchange(&state->status, BRIDGE_CRYSTAL_STATUS_READY);
}

#endif /* GIZMO86_LIVE_CRYSTAL_INVENTORY_H */
