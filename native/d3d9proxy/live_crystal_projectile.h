/* Magic Crystal projectile instance adapter.
 * Pitfall uses one EIProjectile C++ class with a separate projectile-type
 * record. Until that type record is decoded, Crystal throws use the safe
 * first-impact Coconut profile, but each instance owns the Crystal model. */
#ifndef GIZMO86_LIVE_CRYSTAL_PROJECTILE_H
#define GIZMO86_LIVE_CRYSTAL_PROJECTILE_H

#include <math.h>

#define BRIDGE_CRYSTAL_PROJECTILE_TYPE 0x984B0C66UL /* Coconut that destroys on first impact. */
#define BRIDGE_CRYSTAL_NATIVE_THROW_KEY 0xBBCAC492UL /* Hash for Pitfall's playertnt projectile request. */
#define BRIDGE_CRYSTAL_PROJECTILE_FACTORY 0x00557840UL
#define BRIDGE_CRYSTAL_PROJECTILE_THROW 0x00559640UL
#define BRIDGE_CRYSTAL_PROJECTILE_HIT 0x00559200UL
#define BRIDGE_CRYSTAL_PROJECTILE_VTABLE 0x00893210UL
#define BRIDGE_CRYSTAL_PROJECTILE_SOURCE 0x250
#define BRIDGE_CRYSTAL_PROJECTILE_TRANSFORM 0x0C0
#define BRIDGE_CRYSTAL_PROJECTILE_MODEL_CRC 0x144
#define BRIDGE_CRYSTAL_PROJECTILE_MODEL_RESOURCE 0x15C
#define BRIDGE_CRYSTAL_MODEL_RESOURCE_VTABLE 0x008A5B4CUL
#define BRIDGE_CRYSTAL_MODEL_RESOURCE_REFCOUNT 0x10
#define BRIDGE_CRYSTAL_PROJECTILE_TAGS 32
#define BRIDGE_CRYSTAL_PROJECTILE_TTL_MS 20000UL

static BYTE *BridgeCrystalCurrentHarry(void);

typedef void *(__cdecl *BridgeCrystalCreateProjectileFn)(DWORD);
typedef void (__thiscall *BridgeCrystalThrowProjectileFn)(void *, const float *, const float *, void *, float);
typedef void (__thiscall *BridgeCrystalHitProjectileFn)(void *, void *);
typedef void (__thiscall *BridgeCrystalTeleportPlayerFn)(void *, const float *, BOOL, float);

typedef struct {
    volatile LONG projectile;
    volatile LONG sequence;
    volatile LONG tick;
    volatile LONG impacted;
    volatile LONG world;
    volatile LONG owner;
    volatile LONG uniqueId;
} BridgeCrystalProjectileTag;

static volatile LONG bridge_crystal_projectile_installed;
static volatile LONG bridge_crystal_projectile_tag_cursor;
static volatile LONG bridge_crystal_projectile_log_count;
static volatile LONG bridge_crystal_projectile_model_assignments;
static volatile LONG bridge_crystal_projectile_model_failures;
static DWORD bridge_crystal_projectile_last_expiry_poll;
static BridgeCrystalProjectileTag bridge_crystal_projectile_tags[BRIDGE_CRYSTAL_PROJECTILE_TAGS];

static void *BridgeCrystalPendingProjectile(void);
static void *BridgeCrystalPendingOwner(void);
static DWORD BridgeCrystalPendingSequence(void);
static BOOL BridgeCrystalCaptureNativeThrow(void *projectile, void *source);
static void BridgeCrystalClearPendingThrowContext(DWORD expectedSequence);

static BridgeCrystalProjectileTag *BridgeCrystalProjectileFindTag(void *projectile);
static void BridgeCrystalProjectileForget(BridgeCrystalProjectileTag *tag);

/* Give this projectile its own retained Crystal model reference. The object
 * remains an EIProjectile for native movement/collision/destruction, while its
 * EIStaticModel resource fields identify the Crystal mesh for every draw. */
static BOOL BridgeCrystalProjectileAttachModel(void *projectile) {
    if (!projectile || !BridgeRange(projectile,
            BRIDGE_CRYSTAL_PROJECTILE_MODEL_RESOURCE + sizeof(void *), TRUE) ||
        *(const DWORD *)projectile != BRIDGE_CRYSTAL_PROJECTILE_VTABLE ||
        !BridgeCrystalPrepareModel() ||
        !BridgeRange(bridge_crystal_mesh, BRIDGE_CRYSTAL_MODEL_RESOURCE_REFCOUNT + sizeof(LONG), TRUE) ||
        *(const DWORD *)bridge_crystal_mesh != BRIDGE_CRYSTAL_MODEL_RESOURCE_VTABLE ||
        *(const DWORD *)((const BYTE *)bridge_crystal_mesh + 0x0c) != BRIDGE_CRYSTAL_INVENTORY_ASSET) {
        LONG failures = InterlockedIncrement(&bridge_crystal_projectile_model_failures);
        if (failures <= 16) Log("Magic Crystal projectile: model resource could not be validated");
        return FALSE;
    }

    DWORD *modelCrc = (DWORD *)((BYTE *)projectile + BRIDGE_CRYSTAL_PROJECTILE_MODEL_CRC);
    void **modelSlot = (void **)((BYTE *)projectile + BRIDGE_CRYSTAL_PROJECTILE_MODEL_RESOURCE);
    void *oldModel = *modelSlot;
    if (oldModel == bridge_crystal_mesh && *modelCrc == BRIDGE_CRYSTAL_INVENTORY_ASSET) return TRUE;

    /* Replacing a resource pointer must balance the model reference already
     * owned by the stock projectile. If its resource identity is not the exact
     * expected ERModel shape, leave it alone and keep the guarded draw fallback. */
    if (oldModel && (!BridgeRange(oldModel, BRIDGE_CRYSTAL_MODEL_RESOURCE_REFCOUNT + sizeof(LONG), TRUE) ||
            *(const DWORD *)oldModel != BRIDGE_CRYSTAL_MODEL_RESOURCE_VTABLE)) {
        LONG failures = InterlockedIncrement(&bridge_crystal_projectile_model_failures);
        if (failures <= 16)
            Log("Magic Crystal projectile: stock model pointer is not a validated ERModel; leaving instance unchanged (%p)", oldModel);
        return FALSE;
    }

    volatile LONG *newRefCount = (volatile LONG *)((BYTE *)bridge_crystal_mesh +
        BRIDGE_CRYSTAL_MODEL_RESOURCE_REFCOUNT);
    LONG references = InterlockedCompareExchange(newRefCount, 0, 0);
    if (references <= 0 || references == 0x7fffffffL) {
        LONG failures = InterlockedIncrement(&bridge_crystal_projectile_model_failures);
        if (failures <= 16) Log("Magic Crystal projectile: model reference count is invalid (%ld)", (long)references);
        return FALSE;
    }

    InterlockedIncrement(newRefCount);
    *modelSlot = bridge_crystal_mesh;
    *modelCrc = BRIDGE_CRYSTAL_INVENTORY_ASSET;
    if (oldModel && oldModel != bridge_crystal_mesh)
        ((BridgeCrystalReleaseModelFn)(uintptr_t)0x6180b0UL)(oldModel);

    LONG assignments = InterlockedIncrement(&bridge_crystal_projectile_model_assignments);
    if (assignments <= 16)
        Log("Magic Crystal projectile model attached: instance=%p mesh=%p crc=%08lX retained=%ld",
            projectile, bridge_crystal_mesh, (unsigned long)*modelCrc,
            (long)InterlockedCompareExchange(newRefCount, 0, 0));
    return TRUE;
}

static void BridgeCrystalLogImpactFailure(const char *reason) {
    LONG logged = InterlockedIncrement(&bridge_crystal_projectile_log_count);
    if (logged <= 32) Log("Magic Crystal teleport unavailable: %s", reason);
}

static DWORD BridgeCrystalProjectileCallTarget(const BYTE *call) {
    LONG relative = 0;
    memcpy(&relative, call + 1, sizeof(relative));
    return (DWORD)(uintptr_t)(call + 5) + (DWORD)relative;
}

static BOOL BridgeCrystalProjectileWriteCall(BYTE *site, DWORD expectedTarget,
    void *replacement, BYTE original[5]) {
    if (!BridgeRange(site, 5, FALSE) || site[0] != 0xe8 ||
        BridgeCrystalProjectileCallTarget(site) != expectedTarget) return FALSE;
    memcpy(original, site, 5);
    DWORD protection = 0, ignored = 0;
    if (!VirtualProtect(site, 5, PAGE_EXECUTE_READWRITE, &protection)) return FALSE;
    BYTE patch[5] = { 0xe8 };
    DWORD relative = (DWORD)((uintptr_t)replacement - ((uintptr_t)site + sizeof(patch)));
    memcpy(patch + 1, &relative, sizeof(relative));
    memcpy(site, patch, sizeof(patch));
    FlushInstructionCache(GetCurrentProcess(), site, sizeof(patch));
    if (!VirtualProtect(site, 5, protection, &ignored))
        Log("Magic Crystal: could not restore call-site page protection at %p", site);
    return !memcmp(site, patch, sizeof(patch));
}

static void BridgeCrystalProjectileRestoreCall(BYTE *site, const BYTE original[5], void *replacement) {
    if (!BridgeRange(site, 5, FALSE) || site[0] != 0xe8 ||
        BridgeCrystalProjectileCallTarget(site) != (DWORD)(uintptr_t)replacement) return;
    DWORD protection = 0, ignored = 0;
    if (!VirtualProtect(site, 5, PAGE_EXECUTE_READWRITE, &protection)) return;
    memcpy(site, original, 5);
    FlushInstructionCache(GetCurrentProcess(), site, 5);
    VirtualProtect(site, 5, protection, &ignored);
}

static void BridgeCrystalProjectileRemember(void *projectile, DWORD sequence) {
    BridgeCrystalProjectileTag *prior = BridgeCrystalProjectileFindTag(projectile);
    if (prior) {
        DWORD priorSequence = (DWORD)InterlockedCompareExchange(&prior->sequence, 0, 0);
        BridgeCrystalProjectileForget(prior);
        if (priorSequence)
            BridgeCrystalInventoryFinishThrow(priorSequence, BRIDGE_CRYSTAL_RESULT_TIMEOUT);
    }
    LONG slotIndex = InterlockedIncrement(&bridge_crystal_projectile_tag_cursor) % BRIDGE_CRYSTAL_PROJECTILE_TAGS;
    if (slotIndex < 0) slotIndex += BRIDGE_CRYSTAL_PROJECTILE_TAGS;
    BridgeCrystalProjectileTag *tag = &bridge_crystal_projectile_tags[slotIndex];
    DWORD replacedSequence = (DWORD)InterlockedCompareExchange(&tag->sequence, 0, 0);
    if (InterlockedCompareExchange(&tag->projectile, 0, 0) && replacedSequence) {
        BridgeCrystalInventoryFinishThrow(replacedSequence, BRIDGE_CRYSTAL_RESULT_TIMEOUT);
    }
    InterlockedExchange(&tag->projectile, 0);
    InterlockedExchange(&tag->sequence, (LONG)sequence);
    InterlockedExchange(&tag->tick, (LONG)GetTickCount());
    InterlockedExchange(&tag->impacted, 0);
    InterlockedExchange(&tag->world, 0);
    InterlockedExchange(&tag->owner, 0);
    InterlockedExchange(&tag->uniqueId, 0);
    InterlockedExchange(&tag->projectile, (LONG)(uintptr_t)projectile);
}

static BridgeCrystalProjectileTag *BridgeCrystalProjectileFindTag(void *projectile) {
    if (!projectile) return NULL;
    LONG identity = (LONG)(uintptr_t)projectile;
    for (unsigned index = 0; index < BRIDGE_CRYSTAL_PROJECTILE_TAGS; ++index) {
        BridgeCrystalProjectileTag *tag = &bridge_crystal_projectile_tags[index];
        if (InterlockedCompareExchange(&tag->projectile, 0, 0) == identity) return tag;
    }
    return NULL;
}

static void BridgeCrystalProjectileForget(BridgeCrystalProjectileTag *tag) {
    if (!tag) return;
    InterlockedExchange(&tag->projectile, 0);
    InterlockedExchange(&tag->sequence, 0);
    InterlockedExchange(&tag->impacted, 0);
    InterlockedExchange(&tag->world, 0);
    InterlockedExchange(&tag->owner, 0);
    InterlockedExchange(&tag->uniqueId, 0);
}

static BOOL BridgeCrystalProjectileBindIdentity(void *projectile, BYTE *expectedOwner) {
    BridgeCrystalProjectileTag *tag = BridgeCrystalProjectileFindTag(projectile);
    if (!tag || !expectedOwner || BridgeCrystalCurrentHarry() != expectedOwner ||
        !BridgeRange(projectile, BRIDGE_CRYSTAL_PROJECTILE_TRANSFORM + 16 * sizeof(float), FALSE) ||
        *(const DWORD *)projectile != BRIDGE_CRYSTAL_PROJECTILE_VTABLE ||
        !BridgeRange(expectedOwner, 0x10, FALSE)) return FALSE;
    /* This Coconut-backed native projectile does not keep its owner/world in
     * the offsets used by generic projectiles. The verified EIProjectile_Throw
     * callback already supplied Harry as source, so capture from that pointer. */
    DWORD owner = (DWORD)(uintptr_t)expectedOwner;
    DWORD world = *(const DWORD *)(expectedOwner + 0x0c);
    DWORD uniqueId = *(const DWORD *)((const BYTE *)projectile + 0x04);
    if (!world || !owner || !BridgeRange((const void *)(uintptr_t)world, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)world != 0x008A5D08UL) return FALSE;
    InterlockedExchange(&tag->world, (LONG)world);
    InterlockedExchange(&tag->owner, (LONG)owner);
    InterlockedExchange(&tag->uniqueId, (LONG)uniqueId);
    return TRUE;
}

/* The throw observer can run before this projectile's final owner/world data
 * is populated. At impact, retry binding only if it is still the exact object
 * created for the active Crystal throw and Harry is still the recorded owner. */
static BOOL BridgeCrystalProjectileBindPendingCandidate(void *projectile) {
    DWORD sequence = BridgeCrystalPendingSequence();
    void *candidate = BridgeCrystalPendingProjectile();
    BYTE *owner = (BYTE *)BridgeCrystalPendingOwner();
    if (!sequence || !candidate || candidate != projectile || !owner ||
        BridgeCrystalCurrentHarry() != owner ||
        !BridgeRange(projectile, BRIDGE_CRYSTAL_PROJECTILE_TRANSFORM + 16 * sizeof(float), FALSE) ||
        *(const DWORD *)projectile != BRIDGE_CRYSTAL_PROJECTILE_VTABLE) {
        BridgeCrystalLogImpactFailure("pending projectile no longer matches the exact Crystal throw");
        return FALSE;
    }

    /* The factory usually attaches the mesh before Throw. Retry here as well
     * in case that early model-manager load was unavailable during creation. */
    BridgeCrystalProjectileAttachModel(projectile);
    BridgeCrystalProjectileRemember(projectile, sequence);
    if (!BridgeCrystalProjectileBindIdentity(projectile, owner)) {
        BridgeCrystalProjectileForget(BridgeCrystalProjectileFindTag(projectile));
        BridgeCrystalLogImpactFailure("owner/world identity was still unavailable on impact");
        return FALSE;
    }

    BridgeCrystalInventoryReportLaunch(sequence, BRIDGE_CRYSTAL_RESULT_APPLIED);
    BridgeCrystalClearPendingThrowContext(sequence);
    Log("Magic Crystal: late-bound exact throw candidate at impact seq=%lu projectile=%p",
        (unsigned long)sequence, projectile);
    return TRUE;
}

/* Called by the model hook. It only observes tags and never mutates the game object. */
static BOOL BridgeCrystalProjectileIsTracked(void *projectile) {
    BridgeCrystalProjectileTag *tag = BridgeCrystalProjectileFindTag(projectile);
    if (!tag || !BridgeRange(projectile,
            BRIDGE_CRYSTAL_PROJECTILE_TRANSFORM + 16 * sizeof(float), FALSE) ||
        *(const DWORD *)projectile != BRIDGE_CRYSTAL_PROJECTILE_VTABLE) return FALSE;
    DWORD expectedWorld = (DWORD)InterlockedCompareExchange(&tag->world, 0, 0);
    DWORD expectedOwner = (DWORD)InterlockedCompareExchange(&tag->owner, 0, 0);
    DWORD expectedId = (DWORD)InterlockedCompareExchange(&tag->uniqueId, 0, 0);
    DWORD actualId = *(const DWORD *)((const BYTE *)projectile + 0x04);
    BYTE *currentOwner = BridgeCrystalCurrentHarry();
    if (!expectedWorld || !expectedOwner || !currentOwner ||
        (DWORD)(uintptr_t)currentOwner != expectedOwner ||
        !BridgeRange(currentOwner, 0x10, FALSE) ||
        *(const DWORD *)(currentOwner + 0x0c) != expectedWorld ||
        !BridgeRange((const void *)(uintptr_t)expectedWorld, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)expectedWorld != 0x008A5D08UL ||
        (expectedId && actualId != expectedId)) return FALSE;
    DWORD created = (DWORD)InterlockedCompareExchange(&tag->tick, 0, 0);
    return (DWORD)(GetTickCount() - created) <= BRIDGE_CRYSTAL_PROJECTILE_TTL_MS;
}

static BOOL BridgeCrystalProjectileCaptureImpact(void *projectile, DWORD *ownerOut,
    DWORD *worldOut, float impactPosition[3]) {
    if (!projectile || !ownerOut || !worldOut || !impactPosition ||
        !BridgeCrystalProjectileIsTracked(projectile)) {
        BridgeCrystalLogImpactFailure("impact object is not a tracked Crystal throw in Harry's current world");
        return FALSE;
    }
    BridgeCrystalProjectileTag *tag = BridgeCrystalProjectileFindTag(projectile);
    DWORD owner = tag ? (DWORD)InterlockedCompareExchange(&tag->owner, 0, 0) : 0;
    DWORD world = tag ? (DWORD)InterlockedCompareExchange(&tag->world, 0, 0) : 0;
    if (!owner || !world || !BridgeRange((const void *)(uintptr_t)world, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)world != 0x008A5D08UL) {
        BridgeCrystalLogImpactFailure("saved player/world identity is no longer valid");
        return FALSE;
    }
    const float *projectileMatrix = (const float *)((const BYTE *)projectile + BRIDGE_CRYSTAL_PROJECTILE_TRANSFORM);
    for (unsigned axis = 0; axis < 3; ++axis) {
        float coordinate = projectileMatrix[12 + axis];
        if (!isfinite(coordinate) || fabsf(coordinate) > 1000000.0f) {
            BridgeCrystalLogImpactFailure("projectile impact transform contains an invalid coordinate");
            return FALSE;
        }
        impactPosition[axis] = coordinate;
    }
    *ownerOut = owner;
    *worldOut = world;
    return TRUE;
}

static BOOL BridgeCrystalProjectileTeleportToImpact(DWORD expectedOwner, DWORD expectedWorld,
    const float impactPosition[3]) {
    if (!expectedOwner || !expectedWorld || !impactPosition ||
        !BridgeRange((const void *)(uintptr_t)0x00917034UL, sizeof(DWORD), FALSE)) {
        BridgeCrystalLogImpactFailure("player or impact arguments failed validation");
        return FALSE;
    }
    BYTE *harry = (BYTE *)(uintptr_t)*(const DWORD *)(uintptr_t)0x00917034UL;
    if (!harry || (DWORD)(uintptr_t)harry != expectedOwner || !BridgeRange(harry, 0x1a0, FALSE) ||
        *(const DWORD *)harry != 0x0087D300UL) {
        BridgeCrystalLogImpactFailure("Harry changed or failed live-object validation before teleport");
        return FALSE;
    }
    DWORD playerWorld = *(const DWORD *)(harry + 0x0c);
    if (!playerWorld || playerWorld != expectedWorld ||
        !BridgeRange((const void *)(uintptr_t)playerWorld, 0x10, FALSE) ||
        *(const DWORD *)(uintptr_t)playerWorld != 0x008A5D08UL) {
        BridgeCrystalLogImpactFailure("Harry is no longer in the projectile's recorded world");
        return FALSE;
    }

    float transform[16];
    memcpy(transform, harry + 0x160, sizeof(transform));
    for (unsigned axis = 0; axis < 3; ++axis) {
        if (!isfinite(impactPosition[axis]) || fabsf(impactPosition[axis]) > 1000000.0f) {
            BridgeCrystalLogImpactFailure("impact destination failed finite/range validation");
            return FALSE;
        }
        transform[12 + axis] = impactPosition[axis];
    }
    ((BridgeCrystalTeleportPlayerFn)(uintptr_t)0x004B55F0UL)(harry, transform, FALSE, 1.0f);
    LONG logged = InterlockedIncrement(&bridge_crystal_projectile_log_count);
    if (logged <= 32) {
        const float *actual = (const float *)(harry + 0x160);
        BOOL readable = BridgeRange(actual + 12, 3 * sizeof(float), FALSE) &&
            isfinite(actual[12]) && isfinite(actual[13]) && isfinite(actual[14]);
        Log("Magic Crystal teleport call issued: target=%.2f,%.2f,%.2f immediatePlayer=%s%.2f,%.2f,%.2f",
            transform[12], transform[13], transform[14], readable ? "" : "unreadable ",
            readable ? actual[12] : 0.0f, readable ? actual[13] : 0.0f, readable ? actual[14] : 0.0f);
    }
    return TRUE;
}

/* The current adapter routes a Coconut-backed throw through this callback and
 * suppresses Coconut's target-hit handler for the tagged Crystal. Projectile
 * cleanup/lifetime after that suppression is not established by this hook. */
static void __fastcall BridgeCrystalProjectileHit(void *projectile, void *unused, void *target) {
    (void)unused;
    BridgeCrystalHitProjectileFn original = (BridgeCrystalHitProjectileFn)(uintptr_t)BRIDGE_CRYSTAL_PROJECTILE_HIT;
    BridgeCrystalProjectileTag *tag = BridgeCrystalProjectileFindTag(projectile);
    if (!tag && projectile && projectile == BridgeCrystalPendingProjectile() &&
        BridgeCrystalPendingSequence() != 0 &&
        BridgeRange(projectile, sizeof(DWORD), FALSE) &&
        *(const DWORD *)projectile == BRIDGE_CRYSTAL_PROJECTILE_VTABLE) {
        /* Some builds finish populating owner/world data after the throw hook.
         * Retry only the exact object returned by the Crystal factory. */
        void *pendingOwner = BridgeCrystalPendingOwner();
        if (pendingOwner && BridgeCrystalProjectileBindPendingCandidate(projectile))
            tag = BridgeCrystalProjectileFindTag(projectile);
    }
    if (tag && BridgeRange(projectile, BRIDGE_CRYSTAL_PROJECTILE_SOURCE + sizeof(DWORD), FALSE) &&
        BridgeCrystalProjectileIsTracked(projectile) &&
        *(const DWORD *)projectile == BRIDGE_CRYSTAL_PROJECTILE_VTABLE) {
        if (InterlockedCompareExchange(&tag->impacted, 1, 0) == 0) {
            DWORD sequence = (DWORD)InterlockedCompareExchange(&tag->sequence, 0, 0);
            DWORD impactOwner = 0, impactWorld = 0;
            float impactPosition[3] = { 0, 0, 0 };
            BOOL impactCaptured = BridgeCrystalProjectileCaptureImpact(projectile,
                &impactOwner, &impactWorld, impactPosition);
            /* Do not call the Coconut hit handler: it applies its target impact
             * response and is the source of the unwanted TNT-like particles. */
            BOOL moved = impactCaptured && BridgeCrystalProjectileTeleportToImpact(
                impactOwner, impactWorld, impactPosition);
            BridgeCrystalInventoryFinishThrow(sequence,
                moved ? BRIDGE_CRYSTAL_RESULT_APPLIED : BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE);
            InterlockedExchange(&tag->sequence, 0);
            LONG logged = InterlockedIncrement(&bridge_crystal_projectile_log_count);
            if (logged <= 32)
                Log("Magic Crystal: suppressed native Coconut hit/effect callback at first impact; target=%p",
                    target);
            if (!moved) {
                if (logged <= 32) Log("Magic Crystal: impact was detected, but impact capture or teleport validation failed");
            }
        }
        return;
    }
    original(projectile, target);
}

static void BridgeCrystalExpireProjectiles(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_crystal_projectile_last_expiry_poll) >= 500u) {
        bridge_crystal_projectile_last_expiry_poll = now;
        for (unsigned index = 0; index < BRIDGE_CRYSTAL_PROJECTILE_TAGS; ++index) {
            BridgeCrystalProjectileTag *tag = &bridge_crystal_projectile_tags[index];
            LONG identity = InterlockedCompareExchange(&tag->projectile, 0, 0);
            if (!identity) continue;
            DWORD created = (DWORD)InterlockedCompareExchange(&tag->tick, 0, 0);
            if ((DWORD)(now - created) <= BRIDGE_CRYSTAL_PROJECTILE_TTL_MS) continue;
            DWORD sequence = (DWORD)InterlockedCompareExchange(&tag->sequence, 0, 0);
            BridgeCrystalProjectileForget(tag);
            if (sequence) BridgeCrystalInventoryFinishThrow(sequence, BRIDGE_CRYSTAL_RESULT_TIMEOUT);
        }
    }

}

static BOOL BridgeInstallCrystalProjectile(void) {
    if (InterlockedCompareExchange(&bridge_crystal_projectile_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    static const BYTE factorySignature[] = {0x55,0x8b,0xec,0x81,0xec,0xe0,0x00,0x00,0x00};
    static const BYTE throwSignature[] = {0x55,0x8b,0xec,0x83,0xe4,0xf0};
    BYTE *factory = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_PROJECTILE_FACTORY;
    BYTE *throwFn = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_PROJECTILE_THROW;
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !BridgeRange(factory, sizeof(factorySignature), FALSE) ||
        memcmp(factory, factorySignature, sizeof(factorySignature)) ||
        !BridgeRange(throwFn, sizeof(throwSignature), FALSE) ||
        memcmp(throwFn, throwSignature, sizeof(throwSignature))) {
        Log("Magic Crystal projectile unavailable: native factory or throw signature differs");
        return FALSE;
    }

    static const DWORD hitAddresses[] = { 0x0055B23CUL, 0x0055A523UL, 0x00425455UL };
    BYTE *sites[3];
    BYTE originals[3][5];
    for (unsigned index = 0; index < 3; ++index) {
        sites[index] = (BYTE *)(uintptr_t)hitAddresses[index];
        if (!BridgeRange(sites[index], 5, FALSE) || sites[index][0] != 0xe8 ||
            BridgeCrystalProjectileCallTarget(sites[index]) != BRIDGE_CRYSTAL_PROJECTILE_HIT) {
            Log("Magic Crystal projectile unavailable: a native collision notification call site differs");
            return FALSE;
        }
    }
    unsigned patched = 0;
    for (; patched < 3; ++patched) {
        if (!BridgeCrystalProjectileWriteCall(sites[patched], BRIDGE_CRYSTAL_PROJECTILE_HIT,
                (void *)BridgeCrystalProjectileHit, originals[patched])) break;
    }
    if (patched != 3) {
        while (patched > 0) {
            --patched;
            BridgeCrystalProjectileRestoreCall(sites[patched], originals[patched],
                (void *)BridgeCrystalProjectileHit);
        }
        Log("Magic Crystal projectile unavailable: hit-hook installation was incomplete");
        return FALSE;
    }
    InterlockedExchange(&bridge_crystal_projectile_installed, 1);
    Log("Magic Crystal adapter ready: Coconut-backed projectile with guarded render and impact handling");
    return TRUE;
}

#endif /* GIZMO86_LIVE_CRYSTAL_PROJECTILE_H */
