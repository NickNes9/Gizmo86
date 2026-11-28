/* PC Ender Pearl: tagged Harry TNT teleports Harry to its first impact point. */
#ifndef GIZMO86_LIVE_ENDER_PEARL_H
#define GIZMO86_LIVE_ENDER_PEARL_H

#define BRIDGE_ENDER_PEARL_MAGIC 0x47384531L
#define BRIDGE_ENDER_PEARL_THROW_ADDRESS 0x00559640UL
#define BRIDGE_ENDER_PEARL_HIT_ADDRESS 0x00559200UL
#define BRIDGE_ENDER_PEARL_PROJECTILE_VTABLE 0x00893210UL
#define BRIDGE_ENDER_PEARL_HARRY_POINTER 0x00917034UL
#define BRIDGE_ENDER_PEARL_PROJECTILE_TRANSFORM 0x0C0
#define BRIDGE_ENDER_PEARL_PROJECTILE_SOURCE 0x250
#define BRIDGE_ENDER_PEARL_HARRY_TRANSFORM 0x160
#define BRIDGE_ENDER_PEARL_WORLD_POINTER 0x0C
#define BRIDGE_ENDER_PEARL_WORLD_VTABLE 0x008A5D08UL
#define BRIDGE_ENDER_PEARL_TAG_CAPACITY 128
#define BRIDGE_ENDER_PEARL_TAG_TTL_MS 15000UL

typedef struct {
    volatile LONG magic;
    volatile LONG enabled;
} BridgeEnderPearlState;

typedef struct {
    volatile LONG projectile;
    volatile LONG tick;
} BridgeEnderPearlTag;

typedef void (__thiscall *BridgeEnderPearlHitFn)(void *, void *);
typedef void (__thiscall *BridgeEnderPearlThrowFn)(void *, void *, void *, void *, float);
typedef void (__thiscall *BridgeEnderPearlTeleportFn)(void *, const float *, BOOL, float);

static BridgeEnderPearlState *bridge_ender_pearl_state;
static HANDLE bridge_ender_pearl_map;
static volatile LONG bridge_ender_pearl_installed;
static volatile LONG bridge_ender_pearl_tag_cursor;
static volatile LONG bridge_ender_pearl_log_count;
static BridgeEnderPearlTag bridge_ender_pearl_tags[BRIDGE_ENDER_PEARL_TAG_CAPACITY];

static DWORD BridgeEnderPearlCallTarget(const BYTE *call) {
    LONG relative = 0;
    memcpy(&relative, call + 1, sizeof(relative));
    return (DWORD)(uintptr_t)(call + 5) + (DWORD)relative;
}

static BOOL BridgeEnderPearlIsEnabled(void) {
    BridgeEnderPearlState *state = bridge_ender_pearl_state;
    return state && InterlockedCompareExchange(&state->magic, 0, 0) == BRIDGE_ENDER_PEARL_MAGIC &&
        InterlockedCompareExchange(&state->enabled, 0, 0) != 0;
}

static BOOL BridgeEnderPearlCreateChannel(void) {
    WCHAR name[96];
    _snwprintf(name, sizeof(name) / sizeof(name[0]), L"Local\\Gizmo86-Teleport-v1-%lu",
        (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeEnderPearlState), name);
    if (!map || GetLastError() == ERROR_ALREADY_EXISTS) {
        if (map) CloseHandle(map);
        return FALSE;
    }
    BridgeEnderPearlState *state = (BridgeEnderPearlState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(map); return FALSE; }
    ZeroMemory(state, sizeof(*state));
    bridge_ender_pearl_state = state;
    bridge_ender_pearl_map = map;
    return TRUE;
}

static BOOL BridgeEnderPearlWriteCall(BYTE *site, DWORD expectedTarget, void *replacement,
                                      BYTE original[5]) {
    if (!BridgeRange(site, 5, FALSE) || site[0] != 0xe8 ||
        BridgeEnderPearlCallTarget(site) != expectedTarget) return FALSE;
    memcpy(original, site, 5);
    DWORD protection = 0, unused = 0;
    if (!VirtualProtect(site, 5, PAGE_EXECUTE_READWRITE, &protection)) return FALSE;
    BYTE patch[5] = { 0xe8 };
    DWORD relative = (DWORD)((uintptr_t)replacement - ((uintptr_t)site + sizeof(patch)));
    memcpy(patch + 1, &relative, sizeof(relative));
    memcpy(site, patch, sizeof(patch));
    FlushInstructionCache(GetCurrentProcess(), site, sizeof(patch));
    BOOL restored = VirtualProtect(site, 5, protection, &unused);
    return restored && !memcmp(site, patch, sizeof(patch));
}

static void BridgeEnderPearlRestoreCall(BYTE *site, const BYTE original[5], void *replacement) {
    if (!BridgeRange(site, 5, FALSE) || site[0] != 0xe8 ||
        BridgeEnderPearlCallTarget(site) != (DWORD)(uintptr_t)replacement) return;
    DWORD protection = 0, unused = 0;
    if (!VirtualProtect(site, 5, PAGE_EXECUTE_READWRITE, &protection)) return;
    memcpy(site, original, 5);
    FlushInstructionCache(GetCurrentProcess(), site, 5);
    VirtualProtect(site, 5, protection, &unused);
}

static BOOL BridgeEnderPearlIsHarryThrow(void *projectile, void *source) {
    if (!BridgeEnderPearlIsEnabled() || !projectile || !source ||
        !BridgeRange((const void *)(uintptr_t)BRIDGE_ENDER_PEARL_HARRY_POINTER, sizeof(DWORD), FALSE) ||
        *(const DWORD *)(uintptr_t)BRIDGE_ENDER_PEARL_HARRY_POINTER != (DWORD)(uintptr_t)source ||
        !BridgeRange(projectile, BRIDGE_ENDER_PEARL_PROJECTILE_SOURCE + sizeof(DWORD), FALSE) ||
        *(const DWORD *)projectile != BRIDGE_ENDER_PEARL_PROJECTILE_VTABLE) return FALSE;
    return TRUE;
}

static void BridgeEnderPearlRemember(void *projectile) {
    LONG slot = InterlockedIncrement(&bridge_ender_pearl_tag_cursor) % BRIDGE_ENDER_PEARL_TAG_CAPACITY;
    if (slot < 0) slot += BRIDGE_ENDER_PEARL_TAG_CAPACITY;
    BridgeEnderPearlTag *tag = &bridge_ender_pearl_tags[slot];
    InterlockedExchange(&tag->projectile, 0);
    InterlockedExchange(&tag->tick, (LONG)GetTickCount());
    InterlockedExchange(&tag->projectile, (LONG)(uintptr_t)projectile);
}

static void BridgeEnderPearlForget(void *projectile) {
    if (!projectile) return;
    LONG identity = (LONG)(uintptr_t)projectile;
    for (unsigned index = 0; index < BRIDGE_ENDER_PEARL_TAG_CAPACITY; ++index)
        InterlockedCompareExchange(&bridge_ender_pearl_tags[index].projectile, 0, identity);
}

static BOOL BridgeEnderPearlConsume(void *projectile) {
    if (!projectile) return FALSE;
    LONG identity = (LONG)(uintptr_t)projectile;
    DWORD now = GetTickCount();
    for (unsigned index = 0; index < BRIDGE_ENDER_PEARL_TAG_CAPACITY; ++index) {
        BridgeEnderPearlTag *tag = &bridge_ender_pearl_tags[index];
        if (InterlockedCompareExchange(&tag->projectile, 0, 0) != identity) continue;
        DWORD created = (DWORD)InterlockedCompareExchange(&tag->tick, 0, 0);
        LONG elapsed = (LONG)(now - created);
        if (elapsed < 0 || (DWORD)elapsed > BRIDGE_ENDER_PEARL_TAG_TTL_MS) {
            InterlockedCompareExchange(&tag->projectile, 0, identity);
            return FALSE;
        }
        return InterlockedCompareExchange(&tag->projectile, 0, identity) == identity;
    }
    return FALSE;
}

static BOOL BridgeEnderPearlTeleport(void *projectile) {
    if (!projectile || !BridgeRange(projectile,
            BRIDGE_ENDER_PEARL_PROJECTILE_SOURCE + sizeof(DWORD), FALSE) ||
        !BridgeRange((const void *)(uintptr_t)BRIDGE_ENDER_PEARL_HARRY_POINTER, sizeof(DWORD), FALSE)) return FALSE;
    DWORD harryAddress = *(const DWORD *)(uintptr_t)BRIDGE_ENDER_PEARL_HARRY_POINTER;
    void *harry = (void *)(uintptr_t)harryAddress;
    if (!harry || !BridgeRange(harry, BRIDGE_ENDER_PEARL_HARRY_TRANSFORM + 64, FALSE) ||
        *(const DWORD *)harry != 0x0087D300UL ||
        *(const DWORD *)((const BYTE *)projectile + BRIDGE_ENDER_PEARL_PROJECTILE_SOURCE) !=
            (DWORD)(uintptr_t)harry) return FALSE;

    DWORD playerWorld = *(const DWORD *)((const BYTE *)harry + BRIDGE_ENDER_PEARL_WORLD_POINTER);
    DWORD projectileWorld = *(const DWORD *)((const BYTE *)projectile + BRIDGE_ENDER_PEARL_WORLD_POINTER);
    if (!playerWorld || playerWorld != projectileWorld ||
        !BridgeRange((const void *)(uintptr_t)playerWorld, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)playerWorld != BRIDGE_ENDER_PEARL_WORLD_VTABLE) return FALSE;

    float transform[16];
    memcpy(transform, (const BYTE *)harry + BRIDGE_ENDER_PEARL_HARRY_TRANSFORM, sizeof(transform));
    const float *projectileMatrix = (const float *)((const BYTE *)projectile + BRIDGE_ENDER_PEARL_PROJECTILE_TRANSFORM);
    /* Gizmod copies EIProjectile::m_worldTransform row 3 into Harry's transform. */
    for (unsigned axis = 0; axis < 3; ++axis) {
        float value = projectileMatrix[12 + axis];
        if (!(value > -1000000.0f && value < 1000000.0f)) return FALSE;
        transform[12 + axis] = value;
    }
    typedef void (__thiscall *TeleportFn)(void *, const float *, BOOL, float);
    ((TeleportFn)(uintptr_t)0x004B55F0UL)(harry, transform, FALSE, 1.0f);
    LONG logged = InterlockedIncrement(&bridge_ender_pearl_log_count);
    if (logged <= 32)
        Log("Teleport: Harry moved to Harry TNT impact at %.2f, %.2f, %.2f",
            transform[12], transform[13], transform[14]);
    return TRUE;
}

static void __fastcall BridgeEnderPearlThrow(void *projectile, void *unused,
    void *position, void *direction, void *source, float accuracy) {
    (void)unused;
    BridgeEnderPearlThrowFn original = (BridgeEnderPearlThrowFn)(uintptr_t)BRIDGE_ENDER_PEARL_THROW_ADDRESS;
    /* Match Gizmod's two EIProjectile_Throw call sites and further require the
     * current Harry object as owner. Sling shots use the separate Shoot path. */
    BOOL isHarryOwnedThrow = BridgeEnderPearlIsHarryThrow(projectile, source);
    BridgeEnderPearlForget(projectile);
    if (isHarryOwnedThrow) BridgeEnderPearlRemember(projectile);
    original(projectile, position, direction, source, accuracy);
}

static void __fastcall BridgeEnderPearlHit(void *projectile, void *unused, void *target) {
    (void)unused;
    BridgeEnderPearlHitFn original = (BridgeEnderPearlHitFn)(uintptr_t)BRIDGE_ENDER_PEARL_HIT_ADDRESS;
    BOOL taggedPearl = BridgeEnderPearlConsume(projectile);
    if (taggedPearl && BridgeEnderPearlIsEnabled() && !BridgeEnderPearlTeleport(projectile)) {
        LONG logged = InterlockedIncrement(&bridge_ender_pearl_log_count);
        if (logged <= 32)
            Log("Teleport skipped: live player, projectile owner, world, or impact transform failed validation");
    }
    original(projectile, target);
}

static BOOL BridgeInstallEnderPearl(void) {
    if (InterlockedCompareExchange(&bridge_ender_pearl_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint()) return FALSE;

    static const DWORD hitAddresses[] = { 0x0055B23CUL, 0x0055A523UL, 0x00425455UL };
    static const DWORD throwAddresses[] = { 0x00595867UL, 0x00595960UL };
    BYTE *sites[5];
    BYTE originals[5][5];
    for (unsigned index = 0; index < 3; ++index) {
        sites[index] = (BYTE *)(uintptr_t)hitAddresses[index];
        if (!BridgeRange(sites[index], 5, FALSE) || sites[index][0] != 0xe8 ||
            BridgeEnderPearlCallTarget(sites[index]) != BRIDGE_ENDER_PEARL_HIT_ADDRESS) {
            Log("Teleport unavailable: a PC projectile-hit call site differs");
            return FALSE;
        }
    }
    for (unsigned index = 0; index < 2; ++index) {
        sites[3 + index] = (BYTE *)(uintptr_t)throwAddresses[index];
        if (!BridgeRange(sites[3 + index], 5, FALSE) || sites[3 + index][0] != 0xe8 ||
            BridgeEnderPearlCallTarget(sites[3 + index]) != BRIDGE_ENDER_PEARL_THROW_ADDRESS) {
            Log("Teleport unavailable: a PC projectile-throw call site differs");
            return FALSE;
        }
    }
    if (!BridgeEnderPearlCreateChannel()) {
        Log("Teleport unavailable: process control channel could not be created");
        return FALSE;
    }

    unsigned patched = 0;
    for (; patched < 5; ++patched) {
        void *replacement = patched < 3 ? (void *)BridgeEnderPearlHit : (void *)BridgeEnderPearlThrow;
        DWORD expectedTarget = patched < 3 ? BRIDGE_ENDER_PEARL_HIT_ADDRESS : BRIDGE_ENDER_PEARL_THROW_ADDRESS;
        if (!BridgeEnderPearlWriteCall(sites[patched], expectedTarget, replacement, originals[patched])) break;
    }
    if (patched != 5) {
        while (patched > 0) {
            --patched;
            void *replacement = patched < 3 ? (void *)BridgeEnderPearlHit : (void *)BridgeEnderPearlThrow;
            BridgeEnderPearlRestoreCall(sites[patched], originals[patched], replacement);
        }
        bridge_ender_pearl_state->magic = 0;
        UnmapViewOfFile(bridge_ender_pearl_state);
        CloseHandle(bridge_ender_pearl_map);
        bridge_ender_pearl_state = NULL;
        bridge_ender_pearl_map = NULL;
        Log("Teleport unavailable: guarded call-site patch was incomplete");
        return FALSE;
    }
    InterlockedExchange(&bridge_ender_pearl_state->magic, BRIDGE_ENDER_PEARL_MAGIC);
    InterlockedExchange(&bridge_ender_pearl_installed, 1);
    Log("Teleport ready: guarded Harry TNT hit/throw call sites installed; disabled until selected in Gizmo");
    return TRUE;
}

#endif
