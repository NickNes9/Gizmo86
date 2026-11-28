/* Retail PC R00B Harry virtual methods. See docs/DEVELOPER-DEBUG-RESEARCH.md. */
typedef void (__thiscall *BridgeHarryHitFn)(void *, float, void *, DWORD, const void *, float, int);
typedef void (__thiscall *BridgeHarryDamageFn)(void *, float);
typedef BOOL (__thiscall *BridgeHarryDamageEventFn)(void *, DWORD, void *, float, DWORD);

enum { BRIDGE_HIT_NORMAL, BRIDGE_HIT_IGNORE, BRIDGE_HIT_KEEP_HEALTH };
typedef struct { volatile LONG magic, mode; } BridgeInvincibilityState;
static BridgeInvincibilityState *bridge_invincibility;

static LONG BridgeHarryHitMode(const void *player) {
    if (*(void *volatile *)(uintptr_t)0x917034 != player) return BRIDGE_HIT_NORMAL;
    return InterlockedCompareExchange(&bridge_invincibility->mode, 0, 0);
}

static void __fastcall BridgeHarryOnHit(void *player, void *unused, float damage,
                                       void *source, DWORD flags, const void *direction,
                                       float force, int effect) {
    (void)unused;
    if (BridgeHarryHitMode(player) != BRIDGE_HIT_IGNORE)
        ((BridgeHarryHitFn)(uintptr_t)0x4ba910)(player, damage, source, flags, direction, force, effect);
}

static void __fastcall BridgeHarryInflictDamage(void *player, void *unused, float damage) {
    (void)unused;
    switch (BridgeHarryHitMode(player)) {
        case BRIDGE_HIT_IGNORE:
            return;
        case BRIDGE_HIT_KEEP_HEALTH:
            /* InflictDamage dispatches this event before its health mutations.
             * Keep the dispatch, including for fractional damage. */
            ((BridgeHarryDamageEventFn)(uintptr_t)0x61ebb0)(
                (void *)(uintptr_t)0x91a940, 0x45d903d4, player, 0.0f, 0);
            return;
        default:
            ((BridgeHarryDamageFn)(uintptr_t)0x4b9c90)(player, damage);
    }
}

static void BridgeInstallLiveInvincibility(void) {
    static const BYTE hit[] = {0x55,0x8b,0xec,0x81,0xec,0xb8,0x00,0x00,0x00,0x89,0x8d,0x68,0xff,0xff,0xff};
    static const BYTE hitDamageCall[] = {0xff,0x90,0xd4,0x01,0x00,0x00};
    static const BYTE damage[] = {
        0x55,0x8b,0xec,0x83,0xec,0x24,0x89,0x4d,0xf8,0x6a,0x00,0x6a,0x00,0x8b,0x45,0xf8,
        0x50,0x68,0xd4,0x03,0xd9,0x45,0xb9,0x40,0xa9,0x91,0x00,0xe8,0x00,0x4f,0x16,0x00
    };
    PVOID volatile *hitSlot = (PVOID volatile *)(uintptr_t)0x87d3c8;
    PVOID volatile *damageSlot = (PVOID volatile *)(uintptr_t)0x87d4d4;
    if (bridge_invincibility) return;
    if (!BridgeRange((const void *)hitSlot, 4, FALSE) || *hitSlot != (void *)(uintptr_t)0x4ba910 ||
        !BridgeRange((const void *)damageSlot, 4, FALSE) || *damageSlot != (void *)(uintptr_t)0x4b9c90 ||
        !BridgeRange((void *)(uintptr_t)0x917034, 4, FALSE) ||
        !BridgeRange((void *)(uintptr_t)0x4ba910, sizeof(hit), FALSE) ||
        memcmp((void *)(uintptr_t)0x4ba910, hit, sizeof(hit)) ||
        !BridgeRange((void *)(uintptr_t)0x4bab8a, sizeof(hitDamageCall), FALSE) ||
        memcmp((void *)(uintptr_t)0x4bab8a, hitDamageCall, sizeof(hitDamageCall)) ||
        !BridgeRange((void *)(uintptr_t)0x4b9c90, sizeof(damage), FALSE) ||
        memcmp((void *)(uintptr_t)0x4b9c90, damage, sizeof(damage))) {
        Log("PC invincibility unavailable: Harry virtual methods did not match");
        return;
    }

    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-Invincibility-v1-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, sizeof(BridgeInvincibilityState), name);
    if (!map) return;
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        CloseHandle(map);
        return;
    }
    BridgeInvincibilityState *state = (BridgeInvincibilityState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    DWORD protection, ignored;
    /* Both slots are on the same page. Publish atomic pointer updates while
     * the mode is disabled, then expose the mapped control for this process. */
    SIZE_T slotsSize = (uintptr_t)damageSlot - (uintptr_t)hitSlot + sizeof(*damageSlot);
    if (!state || !VirtualProtect((void *)hitSlot, slotsSize, PAGE_READWRITE, &protection)) {
        if (state) UnmapViewOfFile(state);
        CloseHandle(map);
        return;
    }
    bridge_invincibility = state;
    InterlockedExchangePointer(damageSlot, (void *)BridgeHarryInflictDamage);
    InterlockedExchangePointer(hitSlot, (void *)BridgeHarryOnHit);
    if (!VirtualProtect((void *)hitSlot, slotsSize, protection, &ignored))
        Log("PC invincibility: could not restore Harry vtable protection");
    InterlockedExchange(&state->magic, 0x47384931);
    /* Keep the map and view alive with the pinned bridge until process exit. */
    Log("PC invincibility ready: verified Harry hit and damage methods");
}
