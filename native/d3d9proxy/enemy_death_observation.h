/* Guarded source observers for retail PC EIBeast hit/death and projectile attribution. */
#ifndef GIZMO86_ENEMY_DEATH_OBSERVATION_H
#define GIZMO86_ENEMY_DEATH_OBSERVATION_H

#define GZ_ENEMY_DEATH_MAGIC 0x474B4437L
#define GZ_ENEMY_DEATH_CAPACITY 128
#define GZ_ENEMY_HIT_CAPACITY 512
#define GZ_ENEMY_HIT_WINDOW_MS 60000UL
#define GZ_ENEMY_PROJECTILE_OWNER_CAPACITY 128
#define GZ_ENEMY_PROJECTILE_OWNER_WINDOW_MS 10000UL
#define GZ_ENEMY_PROJECTILE_THROW_ADDRESS 0x00559640UL
#define GZ_ENEMY_DEAD_FLAG_OFFSET 0x610
#define GZ_ENEMY_DYING_FLAG_OFFSET 0x6a4
#define GZ_ENEMY_INSTANCE_FLAGS_OFFSET 0x2c
#define GZ_ENEMY_HEALTH_OFFSET 0x490
#define GZ_ENEMY_LEVEL_VTABLE 0x008A5D08UL
#define GZ_ENEMY_TICK_ADDRESS 0x00414F80UL
#define GZ_ENEMY_SET_DEAD_ADDRESS 0x00418820UL
#define GZ_ENEMY_ENTITY_INDEX_OFFSET 0x59c
#define GZ_ENEMY_KILL_ALL_LIMIT 512
#define GZ_ENEMY_ID_HASH_SLOTS 8192
#define GZ_ENEMY_PROJECTILE_LAUNCH_MAGIC 0x47504C32L
#define GZ_ENEMY_PROJECTILE_LAUNCH_CAPACITY 128

typedef struct {
    volatile LONG sequence;
    volatile LONG entityId;
    volatile LONG vtableRva;
    volatile LONG levelCrc;
    volatile LONG tickMs;
    volatile LONG lastHitSourceVtableRva;
    volatile LONG lastHitFlags;
    volatile LONG lastHitAgeMs; /* -1 no hit retained; -2 terminal death came from Gizmo Kill All */
    volatile LONG lastHitSourceEqualsPlayer;
    volatile LONG lastHitSourceIsPlayerType; /* -1 unchecked, 0 no, 1 yes */
    volatile LONG lastHitProjectileFiredByPlayer; /* 1 only when a tracked throw matches the live player */
    volatile LONG lastHitCrossedHealthZero;
    volatile LONG lastHitTickMs; /* low 32 bits of the exact retained hit tick */
    volatile LONG lastHitCausedDeath; /* exact OnHit call synchronously entered SetDead */
} BridgeEnemyDeathRecord;

typedef struct {
    volatile LONG magic;
    volatile LONG total;
    BridgeEnemyDeathRecord records[GZ_ENEMY_DEATH_CAPACITY];
} BridgeEnemyDeathState;

#define GZ_ENEMY_KILL_ALL_MAGIC 0x474B4131L
typedef struct {
    volatile LONG magic;
    volatile LONG requestSequence;
    volatile LONG completedSequence;
    volatile LONG status; /* 0 idle, 1 queued, 3 applying, 2 complete, negative = refused */
    volatile LONG levelCrc;
    volatile LONG affected;
    volatile LONG expiresAtTick;
} BridgeEnemyKillAllState;

typedef void (__thiscall *BridgeBeastSetDeadFn)(void *);
static BridgeBeastSetDeadFn bridge_enemy_set_dead_original;
static BridgeEnemyDeathState *bridge_enemy_death_state;
static HANDLE bridge_enemy_death_map;
static LONG bridge_enemy_death_install_attempted;

typedef struct {
    volatile LONG sequence;
    volatile LONG entityAddress;
    volatile LONG entityId;
    volatile LONG levelCrc;
    volatile LONG sourceVtableRva;
    volatile LONG flags;
    volatile LONG sourceEqualsPlayer;
    volatile LONG sourceIsPlayerType;
    volatile LONG sourceProjectileFiredByPlayer;
    volatile LONG crossedHealthZero;
    volatile LONG causedDeath;
    volatile LONG tickMs;
} BridgeEnemyHitRecord;

typedef struct BridgeEnemyHitContext {
    void *entity;
    LONG sequence;
    LONG suppressAttribution;
    struct BridgeEnemyHitContext *parent;
} BridgeEnemyHitContext;

typedef struct {
    volatile LONG sequence;
    volatile LONG projectileAddress;
    volatile LONG projectileVtableRva;
    volatile LONG firedByPlayer;
    volatile LONG tickMs;
} BridgeEnemyProjectileOwnerRecord;

#define GZ_ENEMY_DEATH_IDENTITY_CAPACITY 128
typedef struct {
    volatile LONG sequence;
    volatile LONG entityAddress;
    volatile LONG entityId;
    volatile LONG levelCrc;
    volatile LONG tickMs;
} BridgeEnemyDeathIdentity;

typedef struct {
    volatile LONG sequence;
    volatile LONG projectileAddress;
    volatile LONG projectileVtableRva;
    volatile LONG levelCrc;
    volatile LONG tickMs;
    volatile LONG typeInfoResourceCrcCandidate;
} BridgeEnemyProjectileLaunchRecord;

typedef struct {
    volatile LONG magic;
    volatile LONG total;
    BridgeEnemyProjectileLaunchRecord records[GZ_ENEMY_PROJECTILE_LAUNCH_CAPACITY];
} BridgeEnemyProjectileLaunchState;

static BridgeEnemyHitRecord bridge_enemy_hit_records[GZ_ENEMY_HIT_CAPACITY];
static volatile LONG bridge_enemy_hit_total;
static BridgeEnemyDeathIdentity bridge_enemy_death_identities[GZ_ENEMY_DEATH_IDENTITY_CAPACITY];
static volatile LONG bridge_enemy_death_identity_cursor;
static BridgeEnemyProjectileOwnerRecord bridge_enemy_projectile_owners[GZ_ENEMY_PROJECTILE_OWNER_CAPACITY];
static volatile LONG bridge_enemy_projectile_owner_total;
static BridgeEnemyProjectileLaunchState *bridge_enemy_projectile_launch_state;
static HANDLE bridge_enemy_projectile_launch_map;
static volatile LONG bridge_enemy_projectile_throw_installed;
static volatile LONG bridge_enemy_projectile_throw_install_attempted;
static volatile LONG bridge_enemy_onhit_installed;
static volatile LONG bridge_enemy_type_check_ready;
static volatile LONG bridge_enemy_hit_diag_logs;
static DWORD bridge_enemy_hit_context_tls = TLS_OUT_OF_INDEXES;

typedef DWORD (__thiscall *BridgeBeastOnHitFn)(void *, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
typedef void (__thiscall *BridgeProjectileThrowFn)(void *, void *, void *, void *, float);
static BridgeProjectileThrowFn bridge_projectile_throw_original;
typedef struct {
    DWORD vtable;
    DWORD target;
} BridgeEnemyOnHitTarget;

/* Slot 50 was cross-checked for the tracked beast classes in the preserved PC
 * module captures. EINative's override forwards all six arguments to the base
 * handler and uses the same callee-cleanup size. Every expected function pointer
 * is checked again before any vtable is changed. */
static const BridgeEnemyOnHitTarget bridge_enemy_onhit_targets[] = {
    { 0x0086D1D8UL, 0x00428C70UL }, { 0x0086FD18UL, 0x00417F10UL },
    { 0x00873B68UL, 0x00417F10UL }, { 0x00874688UL, 0x00478DD0UL },
    { 0x00875240UL, 0x0047D5F0UL }, { 0x00875B30UL, 0x00480F50UL },
    { 0x00881BE8UL, 0x00500390UL }, { 0x008822D0UL, 0x005032E0UL },
    { 0x00889700UL, 0x00417F10UL }, { 0x0088A2C0UL, 0x00417F10UL },
    { 0x0088B4F0UL, 0x00417F10UL }, { 0x0088E8C8UL, 0x005368F0UL },
    { 0x0088F078UL, 0x00537DC0UL }, { 0x00890400UL, 0x00417F10UL },
    { 0x00890A40UL, 0x005464D0UL }, { 0x008925A8UL, 0x00555480UL },
    { 0x00893EA8UL, 0x00560A00UL }, { 0x00894398UL, 0x00417F10UL },
    { 0x00896438UL, 0x0057BCD0UL }, { 0x00898660UL, 0x00587C40UL },
    { 0x00898C20UL, 0x0058AD60UL }, { 0x008999C8UL, 0x0058FB00UL },
    { 0x0088AFE8UL, 0x00525D90UL } /* EINative_OnHit */
};
static BridgeEnemyKillAllState *bridge_enemy_kill_all_state;
static HANDLE bridge_enemy_kill_all_map;
typedef void (__thiscall *BridgeBeastTickFn)(void *);
static BridgeBeastTickFn bridge_enemy_tick_original;
static BOOL BridgeInstallEnemyKillAll(void);
static DWORD BridgeEnemyDeathReadLevelCrc(void *entity);

static BOOL BridgeEnemyVerifyPlayerTypeCheck(void) {
    static const BYTE expected[] = {
        0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x83,0x7d,0xfc,0x00,0x74,0x18,
        0x8b,0x45,0x08,0x50,0x8b,0x4d,0xfc,0x8b,0x11,0x8b,0x4d,0xfc,0xff,
        0x52,0x08,0x8b,0xc8,0xe8,0x2d,0xf7,0xff,0xff,0xeb,0x02,0x32,0xc0,
        0x8b,0xe5,0x5d,0xc2,0x04,0x00
    };
    BYTE *target = (BYTE *)(uintptr_t)0x006F38A0UL;
    return BridgeRange(target, sizeof(expected), FALSE) && !memcmp(target, expected, sizeof(expected)) &&
        BridgeRange((const void *)(uintptr_t)0x00910D30UL, 0x18, FALSE);
}

static LONG BridgeEnemySourceIsPlayerType(DWORD source, DWORD sourceVtableRva) {
    if (!InterlockedCompareExchange(&bridge_enemy_type_check_ready, 0, 0) || !source || !sourceVtableRva)
        return -1;
    DWORD vtable = 0x00400000UL + sourceVtableRva;
    if (!BridgeRange((const void *)(uintptr_t)(vtable + 8), sizeof(DWORD), FALSE)) return -1;
    DWORD getTypeInfo = *(const DWORD *)(uintptr_t)(vtable + 8);
    if (getTypeInfo < 0x00400000UL || getTypeInfo >= 0x00A00000UL ||
        !BridgeRange((const void *)(uintptr_t)getTypeInfo, sizeof(DWORD), FALSE)) return -1;
    typedef BOOL (__thiscall *BridgeIsInstanceOfTypeFn)(void *, void *);
    BridgeIsInstanceOfTypeFn isInstanceOfType = (BridgeIsInstanceOfTypeFn)(uintptr_t)0x006F38A0UL;
    return isInstanceOfType((void *)(uintptr_t)source, (void *)(uintptr_t)0x00910D30UL) ? 1 : 0;
}

static DWORD BridgeEnemySourceVtableRva(DWORD source);

static LONG BridgeEnemyProjectileFiredByPlayer(DWORD projectile) {
    if (!projectile || !BridgeRange((const void *)(uintptr_t)projectile, sizeof(DWORD), FALSE)) return 0;
    DWORD sourceVtableRva = BridgeEnemySourceVtableRva(projectile);
    if (!sourceVtableRva) return 0;
    DWORD now = GetTickCount();
    LONG total = InterlockedCompareExchange(&bridge_enemy_projectile_owner_total, 0, 0);
    if (total <= 0) return 0;
    LONG first = total > GZ_ENEMY_PROJECTILE_OWNER_CAPACITY
        ? total - GZ_ENEMY_PROJECTILE_OWNER_CAPACITY + 1 : 1;
    for (LONG sequence = total; sequence >= first; --sequence) {
        BridgeEnemyProjectileOwnerRecord *record =
            &bridge_enemy_projectile_owners[(sequence - 1) % GZ_ENEMY_PROJECTILE_OWNER_CAPACITY];
        LONG before = InterlockedCompareExchange(&record->sequence, 0, 0);
        if (before != sequence) continue;
        LONG address = record->projectileAddress;
        LONG vtableRva = record->projectileVtableRva;
        LONG firedByPlayer = record->firedByPlayer;
        DWORD tick = (DWORD)record->tickMs;
        LONG after = InterlockedCompareExchange(&record->sequence, 0, 0);
        if (before != after || address != (LONG)projectile ||
            (DWORD)vtableRva != sourceVtableRva || now - tick > GZ_ENEMY_PROJECTILE_OWNER_WINDOW_MS) continue;
        return firedByPlayer == 1 ? 1 : 0;
    }
    return 0;
}

static BOOL BridgeEnemyProjectileLaunchCreateChannel(void) {
    WCHAR name[96];
    _snwprintf(name, sizeof(name) / sizeof(name[0]),
        L"Local\\Gizmo86-ProjectileLaunches-v2-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeEnemyProjectileLaunchState), name);
    if (!map) return FALSE;
    BOOL existed = GetLastError() == ERROR_ALREADY_EXISTS;
    BridgeEnemyProjectileLaunchState *state = (BridgeEnemyProjectileLaunchState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(map); return FALSE; }
    if (existed) {
        UnmapViewOfFile(state);
        CloseHandle(map);
        return FALSE;
    }
    ZeroMemory(state, sizeof(*state));
    bridge_enemy_projectile_launch_state = state;
    bridge_enemy_projectile_launch_map = map;
    InterlockedExchange(&state->magic, GZ_ENEMY_PROJECTILE_LAUNCH_MAGIC);
    return TRUE;
}

static DWORD BridgeEnemyProjectileTypeInfoResourceCrcCandidate(DWORD projectileAddress) {
    /* Layout candidate from the preserved PC EIProjectile header: m_projectileTypeInfo is
     * layout-derived at +0x1F8 (not explicitly offset-asserted there). The field is typed void*
     * and its live target has not yet been independently confirmed, so only expose a diagnostic
     * candidate. Require a readable resource-shaped object, an in-image vtable, and an in-image
     * virtual target before reading the EResource::m_crc candidate at +0x0C. Never use this
     * value to change gameplay or to assign a TNT/Sling statistic here. */
    const DWORD typeInfoOffset = 0x1F8;
    if (projectileAddress > 0xFFFFFFFFUL - typeInfoOffset - sizeof(DWORD)) return 0;
    if (!projectileAddress || !BridgeRange((const void *)(uintptr_t)projectileAddress,
        typeInfoOffset + sizeof(DWORD), FALSE)) return 0;
    DWORD typeInfo = *(const DWORD *)(uintptr_t)(projectileAddress + typeInfoOffset);
    if (!typeInfo || typeInfo > 0xFFFFFFFFUL - 0x10 ||
        !BridgeRange((const void *)(uintptr_t)typeInfo, 0x10, FALSE)) return 0;
    DWORD vtable = *(const DWORD *)(uintptr_t)typeInfo;
    if (vtable < 0x00400000UL || vtable >= 0x00A00000UL ||
        !BridgeRange((const void *)(uintptr_t)vtable, sizeof(DWORD), FALSE)) return 0;
    DWORD firstVirtual = *(const DWORD *)(uintptr_t)vtable;
    if (firstVirtual < 0x00400000UL || firstVirtual >= 0x00A00000UL ||
        !BridgeRange((const void *)(uintptr_t)firstVirtual, 1, FALSE)) return 0;
    return *(const DWORD *)(uintptr_t)(typeInfo + 0x0C);
}

static void BridgeEnemyPublishProjectileLaunch(DWORD address, DWORD vtableRva, DWORD levelCrc,
    DWORD typeInfoResourceCrcCandidate) {
    BridgeEnemyProjectileLaunchState *state = bridge_enemy_projectile_launch_state;
    if (!state || InterlockedCompareExchange(&state->magic, 0, 0) != GZ_ENEMY_PROJECTILE_LAUNCH_MAGIC)
        return;
    LONG sequence = InterlockedIncrement(&state->total);
    if (sequence <= 0) return;
    BridgeEnemyProjectileLaunchRecord *record =
        &state->records[(sequence - 1) % GZ_ENEMY_PROJECTILE_LAUNCH_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->projectileAddress = (LONG)address;
    record->projectileVtableRva = (LONG)vtableRva;
    record->levelCrc = (LONG)levelCrc;
    record->tickMs = (LONG)GetTickCount();
    record->typeInfoResourceCrcCandidate = (LONG)typeInfoResourceCrcCandidate;
    InterlockedExchange(&record->sequence, sequence);
}
static void BridgeEnemyRecordProjectileThrow(void *projectile, void *source) {
    if (!projectile || !BridgeRange(projectile, sizeof(DWORD), FALSE)) return;
    DWORD projectileAddress = (DWORD)(uintptr_t)projectile;
    DWORD projectileVtableRva = BridgeEnemySourceVtableRva(projectileAddress);
    if (!projectileVtableRva) return;

    /* Record non-player throws too. Projectile objects may be pooled/reused; a
     * newer enemy-owned throw at the same address must invalidate an older
     * player ownership match. Missing owner data is conservatively non-player. */
    DWORD owner = 0;
    BOOL ownerAvailable = BridgeRange((BYTE *)projectile + 0x250, sizeof(owner), FALSE);
    if (ownerAvailable) owner = *(const DWORD *)((const BYTE *)projectile + 0x250);
    DWORD player = 0;
    DWORD *playerCell = (DWORD *)(uintptr_t)0x00917034UL;
    if (BridgeRange(playerCell, sizeof(*playerCell), FALSE)) player = *playerCell;
    LONG firedByPlayer = source && player && ownerAvailable &&
        (DWORD)(uintptr_t)source == player && owner == player ? 1 : 0;

    LONG sequence = InterlockedIncrement(&bridge_enemy_projectile_owner_total);
    if (sequence <= 0) return;
    BridgeEnemyProjectileOwnerRecord *record =
        &bridge_enemy_projectile_owners[(sequence - 1) % GZ_ENEMY_PROJECTILE_OWNER_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->projectileAddress = (LONG)projectileAddress;
    record->projectileVtableRva = (LONG)projectileVtableRva;
    record->firedByPlayer = firedByPlayer;
    record->tickMs = (LONG)GetTickCount();
    InterlockedExchange(&record->sequence, sequence);
    if (firedByPlayer == 1)
        BridgeEnemyPublishProjectileLaunch(projectileAddress, projectileVtableRva,
            BridgeEnemyDeathReadLevelCrc(projectile),
            BridgeEnemyProjectileTypeInfoResourceCrcCandidate(projectileAddress));
}

static void __attribute__((noinline)) __fastcall BridgeObserveProjectileThrow(void *projectile,
    void *unused, void *position, void *direction, void *source, float accuracy) {
    (void)unused;
    BridgeProjectileThrowFn original = bridge_projectile_throw_original;
    if (!original) return;
    original(projectile, position, direction, source, accuracy);
    /* Crystal state 5 can dispatch through the shared projectile entry rather
     * than its item-specific factory call sites. Inspect only after the engine
     * has filled owner/world/transform data, then bind the actual thrown object. */
    BridgeCrystalCaptureNativeThrow(projectile, source);
    BridgeEnemyRecordProjectileThrow(projectile, source);
}

static BOOL BridgeInstallProjectileThrowObservation(void) {
    if (InterlockedCompareExchange(&bridge_enemy_projectile_throw_installed, 0, 0)) return TRUE;
    if (InterlockedCompareExchange(&bridge_enemy_projectile_throw_install_attempted, 1, 0) != 0) return FALSE;
    /* Projectile ownership is useful to Crystal impacts and kill attribution
     * even when a particular enemy class does not expose the expected OnHit
     * slot. Install this observer independently of the optional hit observer. */
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x00400000UL) return FALSE;
    if (!bridge_enemy_projectile_launch_state && !BridgeEnemyProjectileLaunchCreateChannel())
        Log("projectile launch event channel unavailable; owner capture remains active");

    static const BYTE expected[] = {
        0x55,0x8b,0xec,0x83,0xe4,0xf0,0x81,0xec,0xb0,0x00,0x00,0x00
    };
    BYTE *target = (BYTE *)(uintptr_t)GZ_ENEMY_PROJECTILE_THROW_ADDRESS;
    if (!BridgeRange(target, sizeof(expected), FALSE) || memcmp(target, expected, sizeof(expected))) {
        Log("enemy-death projectile attribution skipped: EIProjectile_Throw signature differs");
        return FALSE;
    }

    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 24, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!trampoline) {
        Log("enemy-death projectile attribution skipped: trampoline allocation failed error=%lu",
            (unsigned long)GetLastError());
        return FALSE;
    }
    memcpy(trampoline, expected, sizeof(expected));
    trampoline[12] = 0x68;
    DWORD continuation = (DWORD)(uintptr_t)(target + sizeof(expected));
    memcpy(trampoline + 13, &continuation, sizeof(continuation));
    trampoline[17] = 0xc3;
    FlushInstructionCache(GetCurrentProcess(), trampoline, 18);

    DWORD protection, unused;
    if (!VirtualProtect(target, sizeof(expected), PAGE_EXECUTE_READWRITE, &protection)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        Log("enemy-death projectile attribution skipped: function page could not be patched error=%lu",
            (unsigned long)GetLastError());
        return FALSE;
    }
    bridge_projectile_throw_original = (BridgeProjectileThrowFn)trampoline;
    target[0] = 0xe9;
    DWORD relative = (DWORD)((uintptr_t)BridgeObserveProjectileThrow - ((uintptr_t)target + 5));
    memcpy(target + 1, &relative, sizeof(relative));
    memset(target + 5, 0x90, sizeof(expected) - 5);
    FlushInstructionCache(GetCurrentProcess(), target, sizeof(expected));
    BOOL restored = VirtualProtect(target, sizeof(expected), protection, &unused);
    InterlockedExchange(&bridge_enemy_projectile_throw_installed, 1);
    Log("enemy-death projectile attribution installed: guarded EIProjectile_Throw owner capture; protectionRestored=%d",
        restored ? 1 : 0);
    return TRUE;
}

static DWORD BridgeEnemySourceVtableRva(DWORD source) {
    if (!source || !BridgeRange((const void *)(uintptr_t)source, sizeof(DWORD), FALSE)) return 0;
    DWORD vtable = *(const DWORD *)(uintptr_t)source;
    if (vtable < 0x00400000UL || vtable >= 0x00A00000UL ||
        !BridgeRange((const void *)(uintptr_t)vtable, sizeof(DWORD), FALSE)) return 0;
    return vtable - 0x00400000UL;
}

static LONG BridgeEnemyRecordHit(void *entity, DWORD source, DWORD flags) {
    if (!entity || !bridge_enemy_death_state ||
        !BridgeRange((BYTE *)entity, 8, FALSE)) return 0;
    LONG sequence = InterlockedIncrement(&bridge_enemy_hit_total);
    if (sequence <= 0) return 0;
    BridgeEnemyHitRecord *record = &bridge_enemy_hit_records[(sequence - 1) % GZ_ENEMY_HIT_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->entityAddress = (LONG)(uintptr_t)entity;
    record->entityId = *(const DWORD *)((const BYTE *)entity + 4);
    record->levelCrc = (LONG)BridgeEnemyDeathReadLevelCrc(entity);
    DWORD sourceVtableRva = BridgeEnemySourceVtableRva(source);
    record->sourceVtableRva = (LONG)sourceVtableRva;
    record->flags = (LONG)flags;
    DWORD player = 0;
    DWORD *playerCell = (DWORD *)(uintptr_t)0x00917034UL;
    if (BridgeRange(playerCell, sizeof(*playerCell), FALSE)) player = *playerCell;
    record->sourceEqualsPlayer = source && source == player ? 1 : 0;
    record->sourceIsPlayerType = BridgeEnemySourceIsPlayerType(source, sourceVtableRva);
    record->sourceProjectileFiredByPlayer = BridgeEnemyProjectileFiredByPlayer(source);
    record->crossedHealthZero = 0;
    record->causedDeath = 0;
    record->tickMs = (LONG)GetTickCount();
    InterlockedExchange(&record->sequence, sequence);
    return sequence;
}

static void BridgeEnemyReadRecentHit(void *entity, LONG *sourceVtableRva, LONG *flags,
    LONG *ageMs, LONG *sourceEqualsPlayer, LONG *sourceIsPlayerType,
    LONG *sourceProjectileFiredByPlayer, LONG *crossedHealthZero, LONG *hitTickMs,
    LONG *causedDeath) {
    *sourceVtableRva = 0;
    *flags = 0;
    *ageMs = -1;
    *sourceEqualsPlayer = 0;
    *sourceIsPlayerType = -1;
    *sourceProjectileFiredByPlayer = 0;
    *crossedHealthZero = 0;
    *hitTickMs = 0;
    *causedDeath = 0;
    if (!entity || !BridgeRange((BYTE *)entity, 8, FALSE)) return;

    DWORD entityId = *(const DWORD *)((const BYTE *)entity + 4);
    DWORD levelCrc = BridgeEnemyDeathReadLevelCrc(entity);
    DWORD now = GetTickCount();
    LONG total = InterlockedCompareExchange(&bridge_enemy_hit_total, 0, 0);
    if (total <= 0) return;
    LONG first = total > GZ_ENEMY_HIT_CAPACITY ? total - GZ_ENEMY_HIT_CAPACITY + 1 : 1;
    LONG newestRecorded = 0;
    for (LONG sequence = total; sequence >= first; --sequence) {
        BridgeEnemyHitRecord *record = &bridge_enemy_hit_records[(sequence - 1) % GZ_ENEMY_HIT_CAPACITY];
        LONG before = InterlockedCompareExchange(&record->sequence, 0, 0);
        if (before != sequence) continue;
        LONG entityAddress = record->entityAddress;
        LONG recordedId = record->entityId;
        LONG recordedLevel = record->levelCrc;
        LONG recordedSourceVtable = record->sourceVtableRva;
        LONG recordedFlags = record->flags;
        LONG recordedPlayerMatch = record->sourceEqualsPlayer;
        LONG recordedPlayerType = record->sourceIsPlayerType;
        LONG recordedProjectileOwner = record->sourceProjectileFiredByPlayer;
        LONG recordedCrossedHealthZero = record->crossedHealthZero;
        LONG recordedCausedDeath = record->causedDeath;
        DWORD tick = (DWORD)record->tickMs;
        LONG after = InterlockedCompareExchange(&record->sequence, 0, 0);
        if (before != after || entityAddress != (LONG)(uintptr_t)entity ||
            (DWORD)recordedId != entityId || (DWORD)recordedLevel != levelCrc) continue;
        DWORD age = now - tick; /* unsigned subtraction intentionally handles GetTickCount wrap */
        if (age > GZ_ENEMY_HIT_WINDOW_MS) continue;
        BOOL recordedTerminalEvidence = recordedCrossedHealthZero || recordedCausedDeath;
        BOOL selectedTerminalEvidence = *crossedHealthZero || *causedDeath;
        if (!newestRecorded || (recordedTerminalEvidence && !selectedTerminalEvidence)) {
            *sourceVtableRva = recordedSourceVtable;
            *flags = recordedFlags;
            *ageMs = (LONG)age;
            *sourceEqualsPlayer = recordedPlayerMatch;
            *sourceIsPlayerType = recordedPlayerType;
            *sourceProjectileFiredByPlayer = recordedProjectileOwner;
            *crossedHealthZero = recordedCrossedHealthZero;
            *hitTickMs = (LONG)tick;
            *causedDeath = recordedCausedDeath;
            newestRecorded = 1;
        }
        /* Prefer the newest hit that actually reduced the common combat-health
         * field through zero. Later hits during a death animation must not
         * replace the causal hit; when no lethal hit is known, retain newest hit. */
        if (recordedTerminalEvidence) break;
    }
}

static BOOL BridgeEnemyReadCombatHealth(void *entity, float *health) {
    if (!entity || !health ||
        !BridgeRange((BYTE *)entity + GZ_ENEMY_HEALTH_OFFSET, sizeof(*health), FALSE)) return FALSE;
    float value = *(volatile float *)((BYTE *)entity + GZ_ENEMY_HEALTH_OFFSET);
    /* These ordered comparisons also reject NaN without relying on a CRT helper. */
    if (!(value > -1000000.0f && value < 1000000.0f)) return FALSE;
    *health = value;
    return TRUE;
}

static void BridgeEnemyMarkLethalHit(LONG sequence) {
    if (sequence <= 0) return;
    BridgeEnemyHitRecord *record =
        &bridge_enemy_hit_records[(sequence - 1) % GZ_ENEMY_HIT_CAPACITY];
    if (InterlockedCompareExchange(&record->sequence, 0, 0) == sequence)
        InterlockedExchange(&record->crossedHealthZero, 1);
}

static void BridgeEnemyMarkHitCausedDeath(LONG sequence) {
    if (sequence <= 0) return;
    BridgeEnemyHitRecord *record =
        &bridge_enemy_hit_records[(sequence - 1) % GZ_ENEMY_HIT_CAPACITY];
    if (InterlockedCompareExchange(&record->sequence, 0, 0) == sequence)
        InterlockedExchange(&record->causedDeath, 1);
}

static BOOL BridgeEnemyDeathIdentityWasPublished(void *entity, DWORD entityId, DWORD levelCrc) {
    if (!entity || !entityId || !levelCrc) return FALSE;
    DWORD now = GetTickCount();
    for (unsigned index = 0; index < GZ_ENEMY_DEATH_IDENTITY_CAPACITY; ++index) {
        BridgeEnemyDeathIdentity *identity = &bridge_enemy_death_identities[index];
        LONG before = InterlockedCompareExchange(&identity->sequence, 0, 0);
        if (!before) continue;
        LONG address = identity->entityAddress;
        LONG id = identity->entityId;
        LONG level = identity->levelCrc;
        DWORD tick = (DWORD)identity->tickMs;
        LONG after = InterlockedCompareExchange(&identity->sequence, 0, 0);
        if (before == after && address == (LONG)(uintptr_t)entity &&
            (DWORD)id == entityId && (DWORD)level == levelCrc &&
            (DWORD)(now - tick) <= GZ_ENEMY_HIT_WINDOW_MS) return TRUE;
    }
    return FALSE;
}

static void BridgeEnemyRememberDeathIdentity(void *entity, DWORD entityId, DWORD levelCrc) {
    if (!entity || !entityId || !levelCrc) return;
    LONG next = InterlockedIncrement(&bridge_enemy_death_identity_cursor);
    if (next <= 0) return;
    BridgeEnemyDeathIdentity *identity = &bridge_enemy_death_identities[
        (next - 1) % GZ_ENEMY_DEATH_IDENTITY_CAPACITY];
    InterlockedExchange(&identity->sequence, 0);
    identity->entityAddress = (LONG)(uintptr_t)entity;
    identity->entityId = (LONG)entityId;
    identity->levelCrc = (LONG)levelCrc;
    identity->tickMs = (LONG)GetTickCount();
    InterlockedExchange(&identity->sequence, next);
}

static void BridgeEnemyForgetDeathIdentity(void *entity) {
    if (!entity) return;
    for (unsigned index = 0; index < GZ_ENEMY_DEATH_IDENTITY_CAPACITY; ++index) {
        BridgeEnemyDeathIdentity *identity = &bridge_enemy_death_identities[index];
        LONG sequence = InterlockedCompareExchange(&identity->sequence, 0, 0);
        if (sequence && identity->entityAddress == (LONG)(uintptr_t)entity &&
            InterlockedCompareExchange(&identity->sequence, 0, 0) == sequence)
            InterlockedExchange(&identity->sequence, 0);
    }
}

/* Some combat classes reduce health to zero without entering the shared
 * EIBeast_SetDead body. Publish the observed lethal transition as a death event
 * so Statistics still sees ordinary player kills. SetDead is deduplicated by
 * exact entity address/ID/level if it arrives later. */
static void BridgeEnemyPublishLethalHit(void *entity, LONG hitSequence) {
    BridgeEnemyDeathState *state = bridge_enemy_death_state;
    if (!state || hitSequence <= 0 || !entity || !BridgeRange((BYTE *)entity, 8, FALSE)) return;
    DWORD entityId = *(const DWORD *)((const BYTE *)entity + 4);
    DWORD levelCrc = BridgeEnemyDeathReadLevelCrc(entity);
    DWORD vtable = *(const DWORD *)entity;
    if (!entityId || !levelCrc || vtable < 0x00400000UL || vtable >= 0x00A00000UL ||
        BridgeEnemyDeathIdentityWasPublished(entity, entityId, levelCrc)) return;

    BridgeEnemyHitRecord *hit = &bridge_enemy_hit_records[(hitSequence - 1) % GZ_ENEMY_HIT_CAPACITY];
    if (InterlockedCompareExchange(&hit->sequence, 0, 0) != hitSequence ||
        hit->entityAddress != (LONG)(uintptr_t)entity || (DWORD)hit->entityId != entityId ||
        (DWORD)hit->levelCrc != levelCrc || !InterlockedCompareExchange(&hit->crossedHealthZero, 0, 0)) return;

    LONG sequence = InterlockedIncrement(&state->total);
    if (sequence <= 0) return;
    BridgeEnemyDeathRecord *record = &state->records[(sequence - 1) % GZ_ENEMY_DEATH_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->entityId = (LONG)entityId;
    record->vtableRva = (LONG)(vtable - 0x00400000UL);
    record->levelCrc = (LONG)levelCrc;
    record->tickMs = (LONG)GetTickCount();
    record->lastHitSourceVtableRva = hit->sourceVtableRva;
    record->lastHitFlags = hit->flags;
    record->lastHitAgeMs = (LONG)(DWORD)(GetTickCount() - (DWORD)hit->tickMs);
    record->lastHitSourceEqualsPlayer = hit->sourceEqualsPlayer;
    record->lastHitSourceIsPlayerType = hit->sourceIsPlayerType;
    record->lastHitProjectileFiredByPlayer = hit->sourceProjectileFiredByPlayer;
    record->lastHitCrossedHealthZero = 1;
    record->lastHitTickMs = hit->tickMs;
    record->lastHitCausedDeath = hit->causedDeath;
    InterlockedExchange(&record->sequence, sequence);
    BridgeEnemyRememberDeathIdentity(entity, entityId, levelCrc);
    Log("enemy-death fallback: lethal health transition entity=%p id=%08lX level=%08lX hitSequence=%ld",
        entity, (unsigned long)entityId, (unsigned long)levelCrc, (long)hitSequence);
}

/* Kill All deliberately bypasses damage, so it has no lethal OnHit record to
 * attribute. Publish an all-causes death only after Kill All has verified the
 * native terminal-dead flag. If EIBeast_SetDead already reached the observer,
 * its identity record deduplicates this fallback. */
static BOOL BridgeEnemyPublishConfirmedKillAllDeath(void *entity, DWORD entityId, DWORD levelCrc) {
    BridgeEnemyDeathState *state = bridge_enemy_death_state;
    if (!state || !entity || !entityId || !levelCrc ||
        !BridgeRange(entity, 8, FALSE) ||
        BridgeEnemyDeathIdentityWasPublished(entity, entityId, levelCrc)) return FALSE;
    DWORD vtable = *(const DWORD *)entity;
    if (vtable < 0x00400000UL || vtable >= 0x00A00000UL) return FALSE;

    LONG sequence = InterlockedIncrement(&state->total);
    if (sequence <= 0) return FALSE;
    BridgeEnemyDeathRecord *record = &state->records[(sequence - 1) % GZ_ENEMY_DEATH_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->entityId = (LONG)entityId;
    record->vtableRva = (LONG)(vtable - 0x00400000UL);
    record->levelCrc = (LONG)levelCrc;
    record->tickMs = (LONG)GetTickCount();
    record->lastHitSourceVtableRva = 0;
    record->lastHitFlags = 0;
    record->lastHitAgeMs = -2; /* explicit Kill All provenance for the statistics reader */
    record->lastHitSourceEqualsPlayer = 0;
    record->lastHitSourceIsPlayerType = -1;
    record->lastHitProjectileFiredByPlayer = 0;
    record->lastHitCrossedHealthZero = 0;
    record->lastHitTickMs = 0;
    record->lastHitCausedDeath = 0;
    InterlockedExchange(&record->sequence, sequence);
    BridgeEnemyRememberDeathIdentity(entity, entityId, levelCrc);
    Log("enemy-death fallback: confirmed Kill All death entity=%p id=%08lX level=%08lX",
        entity, (unsigned long)entityId, (unsigned long)levelCrc);
    return TRUE;
}

static DWORD __attribute__((noinline)) __fastcall BridgeObserveBeastOnHit(void *entity,
    void *unused, DWORD arg0, DWORD arg1, DWORD arg2, DWORD arg3, DWORD arg4, DWORD arg5) {
    (void)unused;
    if (!entity || !BridgeRange((BYTE *)entity, sizeof(DWORD), FALSE)) return 0;
    DWORD vtable = *(const DWORD *)entity;
    for (unsigned i = 0; i < sizeof(bridge_enemy_onhit_targets) / sizeof(bridge_enemy_onhit_targets[0]); ++i) {
        const BridgeEnemyOnHitTarget *entry = &bridge_enemy_onhit_targets[i];
        if (entry->vtable != vtable) continue;
        BridgeBeastOnHitFn original = (BridgeBeastOnHitFn)(uintptr_t)entry->target;
        /* OnHit's second stack argument is EStorable *source; the next word is
         * the damage flags. Capture before forwarding so a synchronous death
         * inside the handler can still be correlated, without changing damage. */
        LONG hitSequence = 0;
        float healthBefore = 0.0f, healthAfter = 0.0f;
        BOOL haveHealthBefore = BridgeEnemyReadCombatHealth(entity, &healthBefore);
        DWORD playerAtHit = 0;
        DWORD *playerCell = (DWORD *)(uintptr_t)0x00917034UL;
        if (BridgeRange(playerCell, sizeof(*playerCell), FALSE)) playerAtHit = *playerCell;
        if (haveHealthBefore && healthBefore > 0.0f &&
            BridgeRange((BYTE *)entity + GZ_ENEMY_DEAD_FLAG_OFFSET, 1, FALSE) &&
            *((volatile BYTE *)entity + GZ_ENEMY_DEAD_FLAG_OFFSET) == 0)
            BridgeEnemyForgetDeathIdentity(entity);
        DWORD sourceVtableRva = 0, entityIdAtHit = 0, levelCrcAtHit = 0;
        if (InterlockedCompareExchange(&bridge_enemy_onhit_installed, 0, 0)) {
            hitSequence = BridgeEnemyRecordHit(entity, arg1, arg2);
            if (hitSequence > 0) {
                entityIdAtHit = *(const DWORD *)((const BYTE *)entity + 4);
                levelCrcAtHit = BridgeEnemyDeathReadLevelCrc(entity);
                BridgeEnemyHitRecord *record = &bridge_enemy_hit_records[(hitSequence - 1) % GZ_ENEMY_HIT_CAPACITY];
                if (InterlockedCompareExchange(&record->sequence, 0, 0) == hitSequence)
                    sourceVtableRva = (DWORD)InterlockedCompareExchange(&record->sourceVtableRva, 0, 0);
            }
        }
        DWORD tlsIndex = bridge_enemy_hit_context_tls;
        BridgeEnemyHitContext hitContext;
        BridgeEnemyHitContext *previousHitContext = NULL;
        BOOL contextInstalled = FALSE;
        if (hitSequence > 0 && tlsIndex != TLS_OUT_OF_INDEXES) {
            previousHitContext = (BridgeEnemyHitContext *)TlsGetValue(tlsIndex);
            hitContext.entity = entity;
            hitContext.sequence = hitSequence;
            hitContext.suppressAttribution = 0;
            hitContext.parent = previousHitContext;
            contextInstalled = TlsSetValue(tlsIndex, &hitContext);
        }
        DWORD result = original(entity, arg0, arg1, arg2, arg3, arg4, arg5);
        if (contextInstalled) TlsSetValue(tlsIndex, previousHitContext);
        BOOL haveHealthAfter = hitSequence > 0 && haveHealthBefore && healthBefore > 0.0f &&
            BridgeEnemyReadCombatHealth(entity, &healthAfter);
        if (haveHealthAfter && healthAfter <= 0.0f) {
            BridgeEnemyMarkLethalHit(hitSequence);
            BridgeEnemyPublishLethalHit(entity, hitSequence);
        }
        LONG diagnosticIndex = InterlockedIncrement(&bridge_enemy_hit_diag_logs);
        if (hitSequence > 0 && diagnosticIndex <= 64) {
            Log("enemy-hit trace #%ld entity=%p id=%08lX level=%08lX source=%08lX playerAtHit=%08lX sourceVtableRva=%08lX flags=%08lX sourcePointerMatch=%d healthBeforeValid=%d healthBefore=%.3f healthAfterValid=%d healthAfter=%.3f result=%08lX",
                (long)hitSequence, entity, (unsigned long)entityIdAtHit,
                (unsigned long)levelCrcAtHit, (unsigned long)arg1,
                (unsigned long)playerAtHit, (unsigned long)sourceVtableRva, (unsigned long)arg2,
                arg1 && arg1 == playerAtHit, haveHealthBefore ? 1 : 0, healthBefore,
                haveHealthAfter ? 1 : 0, healthAfter, (unsigned long)result);
        }
        return result;
    }
    return 0;
}

static BOOL BridgeInstallEnemyOnHitObservation(void) {
    if (InterlockedCompareExchange(&bridge_enemy_onhit_installed, 0, 0)) return TRUE;
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x00400000UL || !bridge_enemy_death_state ||
        bridge_enemy_death_state->magic != GZ_ENEMY_DEATH_MAGIC) return FALSE;
    InterlockedExchange(&bridge_enemy_type_check_ready, BridgeEnemyVerifyPlayerTypeCheck() ? 1 : 0);

    const unsigned count = sizeof(bridge_enemy_onhit_targets) / sizeof(bridge_enemy_onhit_targets[0]);

    if (bridge_enemy_hit_context_tls == TLS_OUT_OF_INDEXES) {
        bridge_enemy_hit_context_tls = TlsAlloc();
        if (bridge_enemy_hit_context_tls == TLS_OUT_OF_INDEXES) {
            Log("enemy-death source observer skipped: thread-local hit context allocation failed error=%lu",
                (unsigned long)GetLastError());
            return FALSE;
        }
    }

    unsigned patched = 0, skipped = 0;
    for (unsigned i = 0; i < count; ++i) {
        DWORD *slot = (DWORD *)(uintptr_t)(bridge_enemy_onhit_targets[i].vtable + 50 * sizeof(DWORD));
        if (!BridgeRange(slot, sizeof(*slot), FALSE) || *slot != bridge_enemy_onhit_targets[i].target) {
            ++skipped;
            Log("enemy-death source observer skipped only this class: guarded OnHit slot 50 mismatch at vtable 0x%08lx",
                (unsigned long)bridge_enemy_onhit_targets[i].vtable);
            continue;
        }
        DWORD protection, unused;
        if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) {
            ++skipped;
            Log("enemy-death source observer skipped only this class: vtable protection failed at 0x%08lx error=%lu",
                (unsigned long)bridge_enemy_onhit_targets[i].vtable, (unsigned long)GetLastError());
            continue;
        }
        *slot = (DWORD)(uintptr_t)BridgeObserveBeastOnHit;
        BOOL restored = VirtualProtect(slot, sizeof(*slot), protection, &unused);
        if (!restored) {
            Log("enemy-death source observer warning: vtable protection restore failed at 0x%08lx",
                (unsigned long)bridge_enemy_onhit_targets[i].vtable);
        }
        ++patched;
    }
    if (patched == 0) {
        Log("enemy-death source observer unavailable: no guarded OnHit slots matched");
        return FALSE;
    }
    InterlockedExchange(&bridge_enemy_onhit_installed, 1);
    Log("enemy-death source observer installed: guarded OnHit slot 50 on %u of %u tracked beast handlers; skipped=%u; 60s evidence window",
        patched, count, skipped);
    return TRUE;
}

static BOOL BridgeEnemyDeathIsCombatVtable(DWORD vtable) {
    /* Actual addresses are image base 0x00400000 plus the checked type RVAs. */
    static const DWORD types[] = {
        0x0086D1D8, 0x0086FD18, 0x00873B68, 0x00874688, 0x00875240,
        0x00875B30, 0x00881BE8, 0x008822D0, 0x00889700, 0x0088A2C0,
        0x0088AFE8, /* EINative: guarded slot-50 handler verified at 0x00525D90 */
        0x0088B4F0, 0x0088E8C8, 0x0088F078, 0x00890400, 0x00890A40,
        0x008925A8, 0x00893EA8, 0x00894398, 0x00896438, 0x00898660,
        0x00898C20, 0x008999C8
    };
    for (unsigned i = 0; i < sizeof(types) / sizeof(types[0]); ++i)
        if (types[i] == vtable) return TRUE;
    return FALSE;
}

static BOOL BridgeEnemyKillAllIsEligibleVtable(DWORD vtable) {
    if (!BridgeEnemyDeathIsCombatVtable(vtable)) return FALSE;
    /* Leave named boss actors to the game's ordinary progression flow. */
    switch (vtable) {
        case 0x00874688: /* Evil Harry (Mega Monkey) */
        case 0x00875240: /* Evil Harry */
        case 0x00875B30: /* Evil Harry (Snow) */
        case 0x00876400: /* EIExplorer */
        case 0x0086FD18: /* EICrocs: Gizmod deliberately skips crocs */
        case 0x0088A2C0: /* Mega Monkey */
        case 0x0088B868: /* EINPCBeast */
        case 0x00890400: /* EIPitMonster: preserve progression behavior */
        case 0x00896C10: /* EIShaman */
        case 0x00893EA8: /* Pusca */
        case 0x008999C8: /* Supai */
            return FALSE;
        default:
            return TRUE;
    }
}

static DWORD BridgeEnemyDeathReadLevelCrc(void *entity) {
    if (!entity || !BridgeRange((BYTE *)entity + 0x04, sizeof(DWORD), FALSE) ||
        !BridgeRange((BYTE *)entity + 0x0c, sizeof(DWORD), FALSE)) return 0;
    DWORD world = *(const DWORD *)((const BYTE *)entity + 0x0c);
    if (!world || !BridgeRange((const void *)(uintptr_t)world, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)world != GZ_ENEMY_LEVEL_VTABLE) return 0;
    return *(const DWORD *)(uintptr_t)(world + 0x0c);
}

static void __attribute__((noinline)) __fastcall BridgeObserveBeastSetDead(void *entity, void *unused) {
    (void)unused;
    BridgeBeastSetDeadFn original = bridge_enemy_set_dead_original;
    if (!original || !entity || !BridgeRange((BYTE *)entity, 8, FALSE) ||
        !BridgeRange((BYTE *)entity + GZ_ENEMY_DEAD_FLAG_OFFSET, 1, FALSE)) {
        if (original) original(entity);
        return;
    }

    BYTE wasDead = *((volatile BYTE *)entity + GZ_ENEMY_DEAD_FLAG_OFFSET);
    original(entity);
    BYTE isDead = *((volatile BYTE *)entity + GZ_ENEMY_DEAD_FLAG_OFFSET);
    if (wasDead || !isDead || !bridge_enemy_death_state) return;

    DWORD entityId = *(const DWORD *)((const BYTE *)entity + 4);
    DWORD levelCrc = BridgeEnemyDeathReadLevelCrc(entity);
    if (BridgeEnemyDeathIdentityWasPublished(entity, entityId, levelCrc)) return;

    DWORD vtable = *(const DWORD *)entity;

    /* Some class handlers enter SetDead before their OnHit call returns, so
     * the post-call health sample cannot observe their lethal crossing. Keep
     * this exact nested call as separate evidence instead of guessing from a
     * merely recent hit. */
    DWORD tlsIndex = bridge_enemy_hit_context_tls;
    BOOL suppressRecentHit = FALSE;
    BOOL killAllDeath = FALSE;
    if (tlsIndex != TLS_OUT_OF_INDEXES) {
        for (BridgeEnemyHitContext *context = (BridgeEnemyHitContext *)TlsGetValue(tlsIndex);
             context; context = context->parent) {
            if (context->entity != entity) continue;
            if (context->suppressAttribution) {
                suppressRecentHit = TRUE;
                killAllDeath = TRUE;
            }
            if (context->sequence > 0) BridgeEnemyMarkHitCausedDeath(context->sequence);
        }
    }

    LONG sequence = InterlockedIncrement(&bridge_enemy_death_state->total);
    if (sequence <= 0) return;
    BridgeEnemyDeathRecord *record = &bridge_enemy_death_state->records[(sequence - 1) % GZ_ENEMY_DEATH_CAPACITY];
    InterlockedExchange(&record->sequence, 0);
    record->entityId = (LONG)entityId;
    record->vtableRva = (LONG)(vtable - 0x00400000UL);
    record->levelCrc = (LONG)levelCrc;
    record->tickMs = (LONG)GetTickCount();
    LONG lastHitSourceVtableRva = 0, lastHitFlags = 0, lastHitAgeMs = killAllDeath ? -2 : -1, lastHitSourceEqualsPlayer = 0,
        lastHitSourceIsPlayerType = -1, lastHitProjectileFiredByPlayer = 0, lastHitCrossedHealthZero = 0,
        lastHitTickMs = 0, lastHitCausedDeath = 0;
    if (!suppressRecentHit)
        BridgeEnemyReadRecentHit(entity, &lastHitSourceVtableRva, &lastHitFlags, &lastHitAgeMs,
            &lastHitSourceEqualsPlayer, &lastHitSourceIsPlayerType, &lastHitProjectileFiredByPlayer,
            &lastHitCrossedHealthZero, &lastHitTickMs, &lastHitCausedDeath);
    else if (killAllDeath)
        lastHitAgeMs = -2;
    record->lastHitSourceVtableRva = lastHitSourceVtableRva;
    record->lastHitFlags = lastHitFlags;
    record->lastHitAgeMs = lastHitAgeMs;
    record->lastHitSourceEqualsPlayer = lastHitSourceEqualsPlayer;
    record->lastHitSourceIsPlayerType = lastHitSourceIsPlayerType;
    record->lastHitProjectileFiredByPlayer = lastHitProjectileFiredByPlayer;
    record->lastHitCrossedHealthZero = lastHitCrossedHealthZero;
    record->lastHitTickMs = lastHitTickMs;
    record->lastHitCausedDeath = lastHitCausedDeath;
    InterlockedExchange(&record->sequence, sequence);
    BridgeEnemyRememberDeathIdentity(entity, entityId, levelCrc);
}

static BOOL BridgeEnemyDeathCreateChannel(void) {
    WCHAR name[96];
    _snwprintf(name, sizeof(name) / sizeof(name[0]), L"Local\\Gizmo86-EnemyDeaths-v7-%lu",
        (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeEnemyDeathState), name);
    if (!map) return FALSE;
    BOOL existed = GetLastError() == ERROR_ALREADY_EXISTS;
    BridgeEnemyDeathState *state = (BridgeEnemyDeathState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(map); return FALSE; }
    if (existed && state->magic == GZ_ENEMY_DEATH_MAGIC) {
        UnmapViewOfFile(state);
        CloseHandle(map);
        return FALSE;
    }
    if (existed) {
        UnmapViewOfFile(state);
        CloseHandle(map);
        return FALSE;
    }
    ZeroMemory(state, sizeof(*state));
    bridge_enemy_death_state = state;
    bridge_enemy_death_map = map; /* Both handles live for the process lifetime. */
    return TRUE;
}

static void BridgeInstallEnemyDeathObservation(void) {
    if (InterlockedCompareExchange(&bridge_enemy_death_install_attempted, 1, 0) != 0) return;
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x00400000UL) return;

    static const BYTE expected[] = {
        0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,
        0xc6,0x80,0x10,0x06,0x00,0x00,0x01,0x8b,0x4d,0xfc,
        0xc6,0x81,0xa4,0x03,0x00,0x00,0x00,0x8b,0xe5,0x5d,0xc3
    };
    BYTE *target = (BYTE *)(uintptr_t)0x00418820UL;
    if (!BridgeRange(target, sizeof(expected), FALSE) || memcmp(target, expected, sizeof(expected))) {
        Log("enemy-death observer skipped: EIBeast_SetDead signature differs");
        return;
    }
    if (!BridgeEnemyDeathCreateChannel()) {
        Log("enemy-death observer skipped: shared event channel unavailable or already owned");
        return;
    }

    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 16, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!trampoline) {
        Log("enemy-death observer skipped: trampoline allocation failed error=%lu", (unsigned long)GetLastError());
        return;
    }
    /* The first seven bytes are complete, position-independent x86 instructions. */
    memcpy(trampoline, expected, 7);
    trampoline[7] = 0x68; /* push continuation; ret (absolute x86 jump) */
    DWORD continuation = (DWORD)(uintptr_t)(target + 7);
    memcpy(trampoline + 8, &continuation, sizeof(continuation));
    trampoline[12] = 0xc3;
    FlushInstructionCache(GetCurrentProcess(), trampoline, 13);

    DWORD protection, unused;
    if (!VirtualProtect(target, 7, PAGE_EXECUTE_READWRITE, &protection)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        Log("enemy-death observer skipped: function page could not be patched error=%lu", (unsigned long)GetLastError());
        return;
    }
    bridge_enemy_set_dead_original = (BridgeBeastSetDeadFn)trampoline;
    target[0] = 0xe9;
    DWORD relative = (DWORD)((uintptr_t)BridgeObserveBeastSetDead - ((uintptr_t)target + 5));
    memcpy(target + 1, &relative, sizeof(relative));
    target[5] = 0x90;
    target[6] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), target, 7);
    BOOL restored = VirtualProtect(target, 7, protection, &unused);
    InterlockedExchange(&bridge_enemy_death_state->magic, GZ_ENEMY_DEATH_MAGIC);
    Log("enemy-death observer installed: exact PC SetDead body, 23 combat types, original state writes preserved; protectionRestored=%d",
        restored ? 1 : 0);
    BridgeInstallEnemyOnHitObservation();
    BridgeInstallProjectileThrowObservation();
}

static void BridgeEnemyKillAllFinish(LONG sequence, LONG status, LONG affected) {
    BridgeEnemyKillAllState *state = bridge_enemy_kill_all_state;
    if (!state) return;
    InterlockedExchange(&state->affected, affected);
    InterlockedExchange(&state->status, status);
    /* The desktop poller treats completedSequence as the publication marker and
     * reads status/affected immediately after seeing it. Publish that marker last
     * so it cannot observe a completed request with the previous status value. */
    InterlockedExchange(&state->completedSequence, sequence);
}

static BOOL BridgeEnemyKillAllCreateChannel(void) {
    WCHAR name[96];
    _snwprintf(name, sizeof(name) / sizeof(name[0]), L"Local\\Gizmo86-KillAll-v1-%lu",
        (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeEnemyKillAllState), name);
    if (!map || GetLastError() == ERROR_ALREADY_EXISTS) {
        if (map) CloseHandle(map);
        return FALSE;
    }
    BridgeEnemyKillAllState *state = (BridgeEnemyKillAllState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(map); return FALSE; }
    ZeroMemory(state, sizeof(*state));
    bridge_enemy_kill_all_state = state;
    bridge_enemy_kill_all_map = map;
    InterlockedExchange(&state->magic, GZ_ENEMY_KILL_ALL_MAGIC);
    return TRUE;
}

static BOOL BridgeEnemyKillAllWorld(void *entity, DWORD *worldOut, DWORD *levelCrcOut) {
    if (!entity || !worldOut || !levelCrcOut ||
        !BridgeRange((BYTE *)entity, 0x10, FALSE)) return FALSE;
    DWORD world = *(const DWORD *)((const BYTE *)entity + 0x0c);
    if (!world || !BridgeRange((const void *)(uintptr_t)world, GZ_ENEMY_ENTITY_INDEX_OFFSET + 20, FALSE) ||
        *(const DWORD *)(uintptr_t)world != GZ_ENEMY_LEVEL_VTABLE) return FALSE;
    DWORD levelCrc = *(const DWORD *)(uintptr_t)(world + 0x0c);
    if (!levelCrc) return FALSE;
    *worldOut = world;
    *levelCrcOut = levelCrc;
    return TRUE;
}

static BOOL BridgeEnemyKillAllApplyWorld(void *world, DWORD expectedLevelCrc, LONG *affectedOut) {
    DWORD candidates[GZ_ENEMY_KILL_ALL_LIMIT];
    DWORD candidateIds[GZ_ENEMY_KILL_ALL_LIMIT];
    DWORD idKeys[GZ_ENEMY_ID_HASH_SLOTS];
    BYTE idCounts[GZ_ENEMY_ID_HASH_SLOTS];
    DWORD count, node, found = 0;
    DWORD zeroRows = 0, duplicateRows = 0, duplicateIds = 0;
    BYTE header[20];
    if (!world || !affectedOut) return FALSE;
    *affectedOut = 0;
    if (
        !BridgeRange((BYTE *)world + GZ_ENEMY_ENTITY_INDEX_OFFSET, sizeof(header), FALSE) ||
        *(const DWORD *)world != GZ_ENEMY_LEVEL_VTABLE ||
        *(const DWORD *)((const BYTE *)world + 0x0c) != expectedLevelCrc) return FALSE;

    BYTE *map = (BYTE *)world + GZ_ENEMY_ENTITY_INDEX_OFFSET;
    memcpy(header, map, sizeof(header));
    count = *(DWORD *)(map + 16);
    node = *(DWORD *)(map + 4);
    if (count > 4096 || (count == 0 && node != 0) || (count != 0 && node == 0)) return FALSE;
    memset(idKeys, 0, sizeof(idKeys));
    memset(idCounts, 0, sizeof(idCounts));

    /* First index identities only. Some retail lists include zero IDs and
     * repeated IDs; neither is safe to act on, but unrelated rows should not
     * disable Kill All for the rest of the level. */
    for (DWORD index = 0; index < count; ++index) {
        if (!node || !BridgeRange((const void *)(uintptr_t)node, 20, FALSE)) return FALSE;
        DWORD next = *(const DWORD *)(uintptr_t)node;
        DWORD id = *(const DWORD *)(uintptr_t)(node + 12);
        if (!id) {
            ++zeroRows;
            node = next;
            continue;
        }
        DWORD slot = (id * 2654435761u) & (GZ_ENEMY_ID_HASH_SLOTS - 1);
        DWORD probes = 0;
        while (idKeys[slot] && idKeys[slot] != id && probes++ < GZ_ENEMY_ID_HASH_SLOTS)
            slot = (slot + 1) & (GZ_ENEMY_ID_HASH_SLOTS - 1);
        if (probes >= GZ_ENEMY_ID_HASH_SLOTS) return FALSE;
        if (!idKeys[slot]) {
            idKeys[slot] = id;
            idCounts[slot] = 1;
        } else {
            ++duplicateRows;
            if (idCounts[slot] == 1) ++duplicateIds;
            idCounts[slot] = 2;
        }
        node = next;
    }
    if (node || memcmp(header, map, sizeof(header)) != 0 ||
        *(const DWORD *)((const BYTE *)world + 0x0c) != expectedLevelCrc) return FALSE;

    /* Only unique, non-zero identities become candidates. This second pass
     * means a repeated ID discovered late cannot leave its first row staged. */
    node = *(DWORD *)(map + 4);
    for (DWORD index = 0; index < count; ++index) {
        if (!node || !BridgeRange((const void *)(uintptr_t)node, 20, FALSE)) return FALSE;
        DWORD next = *(const DWORD *)(uintptr_t)node;
        DWORD id = *(const DWORD *)(uintptr_t)(node + 12);
        DWORD instance = *(const DWORD *)(uintptr_t)(node + 16);
        if (!id) { node = next; continue; }
        DWORD slot = (id * 2654435761u) & (GZ_ENEMY_ID_HASH_SLOTS - 1);
        DWORD probes = 0;
        while (idKeys[slot] && idKeys[slot] != id && probes++ < GZ_ENEMY_ID_HASH_SLOTS)
            slot = (slot + 1) & (GZ_ENEMY_ID_HASH_SLOTS - 1);
        if (probes >= GZ_ENEMY_ID_HASH_SLOTS || idKeys[slot] != id) return FALSE;
        if (idCounts[slot] != 1) { node = next; continue; }
        if (instance) {
            if (!BridgeRange((const void *)(uintptr_t)instance, 16, FALSE) ||
                *(const DWORD *)(uintptr_t)(instance + 4) != id ||
                *(const DWORD *)(uintptr_t)(instance + 0x0c) != (DWORD)(uintptr_t)world) return FALSE;
            DWORD vtable = *(const DWORD *)(uintptr_t)instance;
            if (BridgeEnemyKillAllIsEligibleVtable(vtable)) {
                if (!BridgeRange((const void *)(uintptr_t)instance,
                        GZ_ENEMY_INSTANCE_FLAGS_OFFSET + sizeof(DWORD), TRUE) ||
                    !BridgeRange((const void *)(uintptr_t)instance, GZ_ENEMY_DYING_FLAG_OFFSET + 1, FALSE))
                    return FALSE;
                BYTE dead = *((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DEAD_FLAG_OFFSET);
                BYTE dying = *((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DYING_FLAG_OFFSET);
                if (dead > 1 || dying > 1) return FALSE;
                if (!dead && !dying) {
                    if (found >= GZ_ENEMY_KILL_ALL_LIMIT) { *affectedOut = -3; return FALSE; }
                    candidates[found] = instance;
                    candidateIds[found++] = id;
                }
            }
        }
        node = next;
    }
    if (node || memcmp(header, map, sizeof(header)) != 0 ||
        *(const DWORD *)((const BYTE *)world + 0x0c) != expectedLevelCrc) return FALSE;

    if (zeroRows || duplicateRows)
        Log("kill all preflight: ignored zero-id rows=%lu, repeated-id rows=%lu across %lu ambiguous identities",
            (unsigned long)zeroRows, (unsigned long)duplicateRows, (unsigned long)duplicateIds);
    BridgeBeastSetDeadFn setDead = (BridgeBeastSetDeadFn)(uintptr_t)GZ_ENEMY_SET_DEAD_ADDRESS;
    LONG affected = 0;
    for (DWORD index = 0; index < found; ++index) {
        DWORD instance = candidates[index];
        if (!BridgeRange((const void *)(uintptr_t)instance,
                GZ_ENEMY_INSTANCE_FLAGS_OFFSET + sizeof(DWORD), TRUE) ||
            !BridgeRange((const void *)(uintptr_t)instance, GZ_ENEMY_DYING_FLAG_OFFSET + 1, FALSE) ||
            *(const DWORD *)(uintptr_t)(instance + 4) != candidateIds[index] ||
            *(const DWORD *)(uintptr_t)(instance + 0x0c) != (DWORD)(uintptr_t)world ||
            !BridgeEnemyKillAllIsEligibleVtable(*(const DWORD *)(uintptr_t)instance)) {
            /* A previous target may already have entered its normal death path.
             * Preserve that count so the caller can report a partial result. */
            *affectedOut = affected;
            return FALSE;
        }
        if (*((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DEAD_FLAG_OFFSET) ||
            *((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DYING_FLAG_OFFSET)) continue;
        /* A level reset can revive the same entity allocation and ID. The
         * normal OnHit hook clears its prior death identity when it observes
         * positive health, but Kill All intentionally bypasses OnHit. Since
         * this preflight has just verified the entity is alive, clear any
         * stale dedupe entry so this new SetDead transition is published to
         * the statistics observer. */
        BridgeEnemyForgetDeathIdentity((void *)(uintptr_t)instance);
        DWORD attributionTls = bridge_enemy_hit_context_tls;
        BridgeEnemyHitContext killAllContext;
        BridgeEnemyHitContext *previousContext = NULL;
        BOOL killAllContextInstalled = FALSE;
        if (attributionTls != TLS_OUT_OF_INDEXES) {
            previousContext = (BridgeEnemyHitContext *)TlsGetValue(attributionTls);
            killAllContext.entity = (void *)(uintptr_t)instance;
            killAllContext.sequence = 0;
            killAllContext.suppressAttribution = 1;
            killAllContext.parent = previousContext;
            killAllContextInstalled = TlsSetValue(attributionTls, &killAllContext);
        }
        setDead((void *)(uintptr_t)instance);
        if (killAllContextInstalled) TlsSetValue(attributionTls, previousContext);
        /* EIBeast_SetDead may run callbacks that remove or recycle an entity.
         * Revalidate the memory and identity before reading post-call flags. */
        if (!BridgeRange((const void *)(uintptr_t)instance,
                GZ_ENEMY_DYING_FLAG_OFFSET + 1, FALSE) ||
            !BridgeRange((const void *)(uintptr_t)instance,
                GZ_ENEMY_INSTANCE_FLAGS_OFFSET + sizeof(DWORD), TRUE) ||
            !BridgeRange(world, 0x10, FALSE) ||
            *(const DWORD *)world != GZ_ENEMY_LEVEL_VTABLE ||
            *(const DWORD *)((const BYTE *)world + 0x0c) != expectedLevelCrc ||
            *(const DWORD *)(uintptr_t)(instance + 4) != candidateIds[index] ||
            *(const DWORD *)(uintptr_t)(instance + 0x0c) != (DWORD)(uintptr_t)world) {
            *affectedOut = affected;
            Log("kill all diagnostic: entity=%lu or active level changed after EIBeast_SetDead; stopping safely",
                (unsigned long)candidateIds[index]);
            return FALSE;
        }
        BYTE deadAfter = *((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DEAD_FLAG_OFFSET);
        BYTE dyingAfter = *((const BYTE *)(uintptr_t)instance + GZ_ENEMY_DYING_FLAG_OFFSET);
        if (!deadAfter) {
            *affectedOut = affected;
            Log("kill all diagnostic: EIBeast_SetDead did not mark entity=%lu dead=%u dying=%u",
                (unsigned long)candidateIds[index],
                (unsigned)deadAfter, (unsigned)dyingAfter);
            return FALSE;
        }
        /* Count a target once the terminal dead flag is confirmed. If visibility
         * cleanup fails below, the result still reports this partial success. */
        ++affected;
        /* Some builds call the original SetDead entry directly, bypassing the
         * vtable observer. Keep the all-causes statistics channel complete
         * without ever labeling this command as a player kill. */
        BridgeEnemyPublishConfirmedKillAllDeath((void *)(uintptr_t)instance,
            candidateIds[index], expectedLevelCrc);
        /* Keep the identity check adjacent to the write in case native death
         * handling changed the entity index or repurposed its storage. */
        if (!BridgeRange((const void *)(uintptr_t)instance,
                GZ_ENEMY_INSTANCE_FLAGS_OFFSET + sizeof(DWORD), TRUE) ||
            !BridgeRange(world, 0x10, FALSE) ||
            *(const DWORD *)world != GZ_ENEMY_LEVEL_VTABLE ||
            *(const DWORD *)((const BYTE *)world + 0x0c) != expectedLevelCrc ||
            *(const DWORD *)(uintptr_t)(instance + 4) != candidateIds[index] ||
            *(const DWORD *)(uintptr_t)(instance + 0x0c) != (DWORD)(uintptr_t)world) {
            *affectedOut = affected;
            Log("kill all diagnostic: entity=%lu or active level changed before visibility cleanup; stopping safely",
                (unsigned long)candidateIds[index]);
            return FALSE;
        }
        volatile DWORD *flags = (volatile DWORD *)((BYTE *)(uintptr_t)instance + GZ_ENEMY_INSTANCE_FLAGS_OFFSET);
        *flags &= ~1UL; /* EInstance::m_flags bit 0 is the visibility flag in Gizmod's PC source. */
        if (*flags & 1UL) {
            *affectedOut = affected;
            Log("kill all diagnostic: entity=%lu is dead but its visible flag did not clear",
                (unsigned long)candidateIds[index]);
            return FALSE;
        }
        if (index < 32 || dyingAfter)
            Log("kill all diagnostic: EIBeast_SetDead entity=%lu type=0x%08lx dead=%u dying=%u visible=%u",
                (unsigned long)candidateIds[index],
                (unsigned long)*(const DWORD *)(uintptr_t)instance,
                (unsigned)deadAfter, (unsigned)dyingAfter, (unsigned)(*flags & 1UL));
    }
    *affectedOut = affected;
    return TRUE;
}

static void BridgeEnemyKillAllPump(void *entity) {
    BridgeEnemyKillAllState *state = bridge_enemy_kill_all_state;
    if (!state || InterlockedCompareExchange(&state->status, 3, 1) != 1) return;
    LONG sequence = InterlockedCompareExchange(&state->requestSequence, 0, 0);
    if (sequence <= 0 || sequence == InterlockedCompareExchange(&state->completedSequence, 0, 0)) {
        InterlockedExchange(&state->status, 0);
        return;
    }
    DWORD expiresAt = (DWORD)InterlockedCompareExchange(&state->expiresAtTick, 0, 0);
    if ((LONG)(expiresAt - GetTickCount()) <= 0) {
        BridgeEnemyKillAllFinish(sequence, -4, 0);
        return;
    }
    DWORD world = 0, levelCrc = 0;
    if (!BridgeEnemyKillAllWorld(entity, &world, &levelCrc)) {
        BridgeEnemyKillAllFinish(sequence, -1, 0);
        return;
    }
    DWORD requestedLevel = (DWORD)InterlockedCompareExchange(&state->levelCrc, 0, 0);
    if (levelCrc != requestedLevel) {
        BridgeEnemyKillAllFinish(sequence, -2, 0);
        return;
    }
    LONG affected = 0;
    if (!BridgeEnemyKillAllApplyWorld((void *)(uintptr_t)world, requestedLevel, &affected)) {
        LONG status = affected == -3 ? -3 : affected > 0 ? -5 : -1;
        BridgeEnemyKillAllFinish(sequence, status, affected > 0 ? affected : 0);
        return;
    }
    BridgeEnemyKillAllFinish(sequence, 2, affected);
    Log("kill all enemies: %ld recognized enemies marked dead and visibility cleared in level 0x%08lx",
        affected, (unsigned long)requestedLevel);
}

static void __fastcall BridgeEnemyKillAllTick(void *entity, void *unused) {
    (void)unused;
    BridgeEnemyKillAllPump(entity);
    BridgeBeastTickFn original = bridge_enemy_tick_original;
    if (original) original(entity);
}

static void BridgeEnemyKillAllDestroyChannel(void) {
    if (bridge_enemy_kill_all_state) UnmapViewOfFile(bridge_enemy_kill_all_state);
    if (bridge_enemy_kill_all_map) CloseHandle(bridge_enemy_kill_all_map);
    bridge_enemy_kill_all_state = NULL;
    bridge_enemy_kill_all_map = NULL;
}

static BOOL BridgeInstallEnemyKillAll(void) {
    if (bridge_enemy_tick_original) return TRUE;
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x00400000UL || !BridgeEnemyKillAllCreateChannel()) {
        Log("kill all enemies: skipped; PC image or command channel is not supported");
        return FALSE;
    }
    static const BYTE expectedTick[] = { 0x55,0x8b,0xec,0x83,0xe4,0xf0,0x83,0xec,0x70 };
    static const BYTE expectedSetDead[] = {
        0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,
        0xc6,0x80,0x10,0x06,0x00,0x00,0x01,0x8b,0x4d,0xfc,
        0xc6,0x81,0xa4,0x03,0x00,0x00,0x00,0x8b,0xe5,0x5d,0xc3
    };
    BYTE *tick = (BYTE *)(uintptr_t)GZ_ENEMY_TICK_ADDRESS;
    BYTE *setDead = (BYTE *)(uintptr_t)GZ_ENEMY_SET_DEAD_ADDRESS;
    BOOL setDeadVerified = bridge_enemy_set_dead_original != NULL ||
        (BridgeRange(setDead, sizeof(expectedSetDead), FALSE) &&
         memcmp(setDead, expectedSetDead, sizeof(expectedSetDead)) == 0);
    if (!BridgeRange(tick, sizeof(expectedTick), FALSE) || memcmp(tick, expectedTick, sizeof(expectedTick)) ||
        !setDeadVerified) {
        BridgeEnemyKillAllDestroyChannel();
        Log("kill all enemies: skipped; EIBeast tick or SetDead signature differs");
        return FALSE;
    }
    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 16, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!trampoline) {
        BridgeEnemyKillAllDestroyChannel();
        Log("kill all enemies: skipped; tick trampoline allocation failed error=%lu", (unsigned long)GetLastError());
        return FALSE;
    }
    memcpy(trampoline, expectedTick, sizeof(expectedTick));
    trampoline[9] = 0x68;
    DWORD continuation = GZ_ENEMY_TICK_ADDRESS + (DWORD)sizeof(expectedTick);
    memcpy(trampoline + 10, &continuation, sizeof(continuation));
    trampoline[14] = 0xc3;
    FlushInstructionCache(GetCurrentProcess(), trampoline, 15);

    DWORD protection, unused;
    if (!VirtualProtect(tick, sizeof(expectedTick), PAGE_EXECUTE_READWRITE, &protection)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        BridgeEnemyKillAllDestroyChannel();
        Log("kill all enemies: skipped; EIBeast tick page could not be patched error=%lu", (unsigned long)GetLastError());
        return FALSE;
    }
    bridge_enemy_tick_original = (BridgeBeastTickFn)trampoline;
    tick[0] = 0xe9;
    DWORD relative = (DWORD)((uintptr_t)BridgeEnemyKillAllTick - ((uintptr_t)tick + 5));
    memcpy(tick + 1, &relative, sizeof(relative));
    for (DWORD index = 5; index < sizeof(expectedTick); ++index) tick[index] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), tick, sizeof(expectedTick));
    BOOL restored = VirtualProtect(tick, sizeof(expectedTick), protection, &unused);
    Log("kill all enemies: guarded game-thread command hook installed at EIBeast_Tick; SetDead signature verified; protectionRestored=%d",
        restored ? 1 : 0);
    return TRUE;
}

#endif
