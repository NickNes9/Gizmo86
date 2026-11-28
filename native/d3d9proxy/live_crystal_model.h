/* Render only the independent Crystal projectile with the Crystal model. */
#ifndef GIZMO86_LIVE_CRYSTAL_MODEL_H
#define GIZMO86_LIVE_CRYSTAL_MODEL_H

#define BRIDGE_CRYSTAL_MODEL_TRANSFORM_OFFSET 0x0C0

static BOOL BridgeCrystalProjectileIsTracked(void *projectile);
static void *BridgeCrystalPendingProjectile(void);
/* The shared EIProjectile_Throw observer is the primary binding point. If this
 * specific factory-created object reaches render first, bind that exact pending
 * candidate there so its Crystal mesh and impact behavior do not fall back to
 * the coconut model. Implemented after the native item state helpers. */
static BOOL BridgeCrystalBindFactoryProjectileForRender(void *projectile);

typedef void (__thiscall *BridgeCrystalRenderFn)(void *, void *, DWORD);
typedef void *(__thiscall *BridgeCrystalLoadModelFn)(void *, DWORD, void *, void *);
typedef void (__thiscall *BridgeCrystalReleaseModelFn)(void *);

static void *bridge_crystal_mesh;
static volatile LONG bridge_crystal_model_hook;
static BYTE *bridge_crystal_render_trampoline;
static volatile LONG bridge_crystal_render_trace_count;

static BOOL BridgeCrystalPrepareModel(void) {
    if (!InterlockedCompareExchange(&bridge_crystal_model_hook, 0, 0)) return FALSE;
    if (bridge_crystal_mesh) return TRUE;
    BridgeCrystalLoadModelFn load = (BridgeCrystalLoadModelFn)(uintptr_t)0x621120;
    void *mesh = load((void *)(uintptr_t)0x91a9b8, BRIDGE_CRYSTAL_INVENTORY_ASSET, NULL, NULL);
    if (!BridgeRange(mesh, 0x68, FALSE) || *(const DWORD *)mesh != 0x8a5b4c ||
        *(const DWORD *)((const BYTE *)mesh + 0x0c) != BRIDGE_CRYSTAL_INVENTORY_ASSET) {
        if (mesh && BridgeRange(mesh, sizeof(void *), FALSE))
            ((BridgeCrystalReleaseModelFn)(uintptr_t)0x6180b0)(mesh);
        return FALSE;
    }
    /* Keep the loader reference for queued draws for this process lifetime. */
    bridge_crystal_mesh = mesh;
    return TRUE;
}

static void __fastcall BridgeCrystalRenderModel(void *projectile, void *unused,
    void *context, DWORD flags) {
    (void)unused;
    BridgeCrystalRenderFn render = (BridgeCrystalRenderFn)bridge_crystal_render_trampoline;
    if (!render) return;
    BOOL projectileClass = projectile && BridgeRange(projectile, sizeof(DWORD), FALSE) &&
        *(const DWORD *)projectile == 0x893210;
    BOOL tracked = projectileClass && BridgeCrystalProjectileIsTracked(projectile);
    if (projectileClass && !tracked && projectile == BridgeCrystalPendingProjectile()) {
        BridgeCrystalBindFactoryProjectileForRender(projectile);
        tracked = BridgeCrystalProjectileIsTracked(projectile);
    }
    LONG trace = 0;
    if (projectileClass) {
        trace = InterlockedIncrement(&bridge_crystal_render_trace_count);
        if (trace <= 16)
            Log("Magic Crystal render route: sample=%ld projectile=%p tracked=%d mesh=%p model=%p",
                (long)trace, projectile, tracked ? 1 : 0, bridge_crystal_mesh,
                BridgeRange((BYTE *)projectile + 0x15c, sizeof(void *), FALSE)
                    ? *(void **)((BYTE *)projectile + 0x15c) : NULL);
    }
    if (!bridge_crystal_mesh || !tracked ||
        !BridgeRange(projectile, 0x160, TRUE) || !projectileClass) {
        render(projectile, context, flags);
        return;
    }
    /* The retail render function reads +0x15C. Keep the stock resource pointer
     * for object ownership, physics, destruction and save behavior. */
    void **slot = (void **)((BYTE *)projectile + 0x15c);
    void *originalModel = *slot;
    *slot = bridge_crystal_mesh;

    /* Keep the projectile collision/physics size intact; scale only its temporary
     * render transform. The prior one-hundredth scale made the Crystal vanish;
     * keep it one-tenth size while leaving collision and physics unchanged. */
    float *matrix = (float *)((BYTE *)projectile + BRIDGE_CRYSTAL_MODEL_TRANSFORM_OFFSET);
    float originalBasis[9];
    static const unsigned basisIndices[9] = { 0, 1, 2, 4, 5, 6, 8, 9, 10 };
    BOOL scaled = BridgeRange(matrix, 16 * sizeof(float), TRUE);
    if (scaled) {
        for (unsigned index = 0; index < 9; ++index) {
            unsigned component = basisIndices[index];
            originalBasis[index] = matrix[component];
            matrix[component] *= 0.1f;
        }
    }
    render(projectile, context, flags);
    if (scaled)
        for (unsigned index = 0; index < 9; ++index)
            matrix[basisIndices[index]] = originalBasis[index];
    *slot = originalModel;
}

static BOOL BridgeInstallCrystalModel(void) {
    static const BYTE signature[] = {
        0x55,0x8b,0xec,0x83,0xec,0x54,0x89,0x4d,0xac,0x8b,0x45,0xac,0x8b,0x0d,0x9c,0x77,0x91,0x00
    };
    if (InterlockedCompareExchange(&bridge_crystal_model_hook, 0, 0)) return TRUE;
    BYTE *original = (BYTE *)(uintptr_t)0x55adb0;
    const SIZE_T patchLength = 6; /* push ebp; mov ebp,esp; sub esp,54h */
    BYTE *trampoline = NULL;
    DWORD protection = 0, ignored = 0;
    if (!BridgeFingerprint() || !BridgeRange(original, sizeof(signature), FALSE) ||
        memcmp(original, signature, sizeof(signature))) return FALSE;
    trampoline = (BYTE *)VirtualAlloc(NULL, 16, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!trampoline) return FALSE;
    memcpy(trampoline, original, patchLength);
    trampoline[patchLength] = 0xe9;
    *(LONG *)(trampoline + patchLength + 1) = (LONG)((original + patchLength) -
        (trampoline + patchLength + 5));
    FlushInstructionCache(GetCurrentProcess(), trampoline, patchLength + 5);
    if (!VirtualProtect(original, patchLength, PAGE_EXECUTE_READWRITE, &protection)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        return FALSE;
    }
    BYTE patch[6] = { 0xe9, 0, 0, 0, 0, 0x90 };
    *(LONG *)(patch + 1) = (LONG)((BYTE *)BridgeCrystalRenderModel - (original + 5));
    bridge_crystal_render_trampoline = trampoline;
    memcpy(original, patch, sizeof(patch));
    FlushInstructionCache(GetCurrentProcess(), original, sizeof(patch));
    BOOL verified = memcmp(original, patch, sizeof(patch)) == 0;
    BOOL protectionRestored = VirtualProtect(original, patchLength, protection, &ignored);
    if (!verified) {
        DWORD recoveryProtection = 0, recoveryIgnored = 0;
        if (VirtualProtect(original, patchLength, PAGE_EXECUTE_READWRITE, &recoveryProtection)) {
            memcpy(original, signature, patchLength);
            FlushInstructionCache(GetCurrentProcess(), original, patchLength);
            VirtualProtect(original, patchLength, recoveryProtection, &recoveryIgnored);
        }
        bridge_crystal_render_trampoline = NULL;
        VirtualFree(trampoline, 0, MEM_RELEASE);
        return FALSE;
    }
    InterlockedExchange(&bridge_crystal_model_hook, 1);
    Log("Magic Crystal model render entry hook installed at 0x55ADB0; protectionRestored=%d",
        protectionRestored ? 1 : 0);
    return TRUE;
}

#endif
