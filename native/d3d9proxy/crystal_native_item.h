/* Session-owned inventory object for the Crystal. Its item vtable is customized,
 * but its current thrown projectile adapter still reuses the Coconut class until
 * Pitfall's native Crystal projectile identity and launch effects are decoded. */
#ifndef GIZMO86_CRYSTAL_NATIVE_ITEM_H
#define GIZMO86_CRYSTAL_NATIVE_ITEM_H

#define BRIDGE_CRYSTAL_ITEM_KEY 0x8D758C1Bu
#define BRIDGE_CRYSTAL_OWNERSHIP_KEY 0xDF877388u
#define BRIDGE_CRYSTAL_ITEM_BYTES 0xC0u
#define BRIDGE_CRYSTAL_ITEM_VTABLE_BYTES 0x98u

static DWORD bridge_crystal_native_vtable[BRIDGE_CRYSTAL_ITEM_VTABLE_BYTES / sizeof(DWORD)];
static DWORD bridge_crystal_original_draw;
static void *bridge_crystal_native_descriptor;
/* The engine can enter item-state and projectile callbacks on different
 * worker threads. Keep the one outstanding Crystal throw process-wide so the
 * factory, throw observer, and impact path see the same armed sequence. */
static PVOID volatile bridge_crystal_pending_projectile;
static PVOID volatile bridge_crystal_pending_owner;
static PVOID volatile bridge_crystal_pending_item;
static volatile LONG bridge_crystal_native_throw_sequence;
static volatile LONG bridge_crystal_pending_throw_tick;
static BridgeCrystalCreateProjectileFn bridge_crystal_original_projectile_factory;
static volatile LONG bridge_crystal_aim_installed;
static volatile LONG bridge_crystal_factory_hook_installed;
static volatile LONG bridge_crystal_throw_state_trace_count;
static volatile LONG bridge_crystal_item_state_trace_count;
static volatile LONG bridge_crystal_factory_trace_count;
static volatile LONG bridge_crystal_capture_trace_count;

#define BRIDGE_CRYSTAL_PENDING_THROW_TTL_MS 10000UL

static BYTE *BridgeCrystalCurrentHarry(void);

static DWORD BridgeCrystalPendingSequence(void) {
    return (DWORD)InterlockedCompareExchange(&bridge_crystal_native_throw_sequence, 0, 0);
}

static void *BridgeCrystalPendingProjectile(void) {
    return InterlockedCompareExchangePointer(&bridge_crystal_pending_projectile, NULL, NULL);
}

static void *BridgeCrystalPendingOwner(void) {
    return InterlockedCompareExchangePointer(&bridge_crystal_pending_owner, NULL, NULL);
}

static DWORD BridgeCrystalPendingTick(void) {
    return (DWORD)InterlockedCompareExchange(&bridge_crystal_pending_throw_tick, 0, 0);
}

static void BridgeCrystalClearPendingThrowContext(DWORD expectedSequence) {
    if (!expectedSequence || InterlockedCompareExchange(&bridge_crystal_native_throw_sequence,
            0, (LONG)expectedSequence) != (LONG)expectedSequence) return;
    InterlockedExchangePointer(&bridge_crystal_pending_projectile, NULL);
    InterlockedExchangePointer(&bridge_crystal_pending_owner, NULL);
    InterlockedExchangePointer(&bridge_crystal_pending_item, NULL);
    InterlockedExchange(&bridge_crystal_pending_throw_tick, 0);
}

static void BridgeCrystalFailPendingThrow(DWORD sequence, LONG result) {
    BridgeCrystalClearPendingThrowContext(sequence);
    BridgeCrystalInventoryFinishThrow(sequence, result);
}

static BOOL BridgeCrystalPendingAimIsActive(void) {
    DWORD *row = (DWORD *)bridge_crystal_native_descriptor;
    BYTE *item = row ? (BYTE *)(uintptr_t)row[1] : NULL;
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!item || !harry || !BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, FALSE) ||
        !BridgeRange(harry, 0x940, FALSE) ||
        *(const DWORD *)item != (DWORD)(uintptr_t)bridge_crystal_native_vtable ||
        *(BYTE **)(item + 0x20) != harry || *(const DWORD *)(item + 0x70) != 5)
        return FALSE;

    void **hotbar = *(void ***)(harry + 0x93c);
    return BridgeRange(hotbar, 6 * sizeof(*hotbar), FALSE) && hotbar[4] == item;
}

static void BridgeCrystalExpirePendingThrow(void) {
    DWORD sequence = BridgeCrystalPendingSequence();
    DWORD now = GetTickCount();
    if (!sequence || (DWORD)(now - BridgeCrystalPendingTick()) <=
            BRIDGE_CRYSTAL_PENDING_THROW_TTL_MS) return;
    /* Aiming may legitimately last longer than the initial timeout. Keep the
     * substitution armed only while this exact native Crystal is still held
     * and in Pitfall's aim state; abandoned or stale aim still expires. */
    if (BridgeCrystalPendingAimIsActive()) {
        InterlockedExchange(&bridge_crystal_pending_throw_tick, (LONG)now);
        static volatile LONG lastKeepAliveLog;
        LONG previous = InterlockedCompareExchange(&lastKeepAliveLog, 0, 0);
        if ((DWORD)(now - (DWORD)previous) >= BRIDGE_CRYSTAL_PENDING_THROW_TTL_MS &&
            InterlockedCompareExchange(&lastKeepAliveLog, (LONG)now, previous) == previous)
            Log("Magic Crystal: keeping aimed throw armed while the equipped item remains in state 5");
        return;
    }
    Log("Magic Crystal: pending native throw expired before projectile release seq=%lu",
        (unsigned long)sequence);
    BridgeCrystalFailPendingThrow(sequence, BRIDGE_CRYSTAL_RESULT_TIMEOUT);
}

static void *__fastcall BridgeCrystalNativeDescribe(void *item, void *unused) {
    (void)item;
    (void)unused;
    return bridge_crystal_native_descriptor;
}

static void *__fastcall BridgeCrystalNativeDestroy(void *item, void *unused, DWORD flags) {
    (void)unused;
    DWORD *row = (DWORD *)bridge_crystal_native_descriptor;
    if (row && row[1] == (DWORD)(uintptr_t)item) row[1] = 0;
    /* The stock destructor can dispatch through the object's current vtable.
     * Restore the validated base table first so teardown cannot re-enter the
     * Crystal wrappers (or leave a virtual call targeting code in the proxy). */
    DWORD *baseTable = (DWORD *)(uintptr_t)0x89a160;
    if (item && BridgeRange(item, sizeof(DWORD), TRUE) &&
        *(DWORD *)item == (DWORD)(uintptr_t)bridge_crystal_native_vtable &&
        BridgeRange(baseTable, BRIDGE_CRYSTAL_ITEM_VTABLE_BYTES, FALSE) &&
        baseTable[0] == 0x595b30UL) {
        *(DWORD *)item = (DWORD)(uintptr_t)baseTable;
        Log("Magic Crystal cleanup: restored stock inventory vtable before native destruction");
    }
    typedef void *(__thiscall *DestroyFn)(void *, DWORD);
    return ((DestroyFn)(uintptr_t)0x595b30)(item, flags);
}

static DWORD __fastcall BridgeCrystalProjectileType(void *item, void *unused) {
    (void)item;
    (void)unused;
    /* The stock +0x94 getter returns Pitfall's shared "playertnt" key. The
     * Crystal currently requests Coconut class 0x984B0C66 instead; this is a
     * temporary native class reuse, not a decoded Crystal projectile class. */
    return BRIDGE_CRYSTAL_PROJECTILE_TYPE;
}

/* The launch observer uses the verified factory argument to classify the
 * projectile later, when EIProjectile_Throw confirms that Harry actually used it. */
static void BridgeEnemyRememberProjectileFactory(void *projectile, DWORD factoryTypeId,
    BOOL isMagicCrystal);

static void *BridgeCrystalCreateObservedProjectile(BridgeCrystalCreateProjectileFn create,
    DWORD type, BOOL isMagicCrystal) {
    void *projectile = create(type);
    BridgeEnemyRememberProjectileFactory(projectile, type, isMagicCrystal);
    if (isMagicCrystal && projectile &&
        BridgeRange(projectile, sizeof(DWORD), TRUE) &&
        *(const DWORD *)projectile == BRIDGE_CRYSTAL_PROJECTILE_VTABLE &&
        !BridgeCrystalProjectileAttachModel(projectile)) {
        Log("Magic Crystal factory: per-instance model attach deferred to release/render hooks projectile=%p", projectile);
    }
    return projectile;
}

static void *__cdecl BridgeCrystalThrowFactory(DWORD type) {
    BridgeCrystalCreateProjectileFn create = bridge_crystal_original_projectile_factory;
    if (!create) create = (BridgeCrystalCreateProjectileFn)(uintptr_t)BRIDGE_CRYSTAL_PROJECTILE_FACTORY;
    DWORD sequence = BridgeCrystalPendingSequence();
    void *pending = BridgeCrystalPendingProjectile();
    if (sequence) {
        LONG sample = InterlockedIncrement(&bridge_crystal_factory_trace_count);
        if (sample <= 32)
            Log("Magic Crystal factory trace #%ld thread=%lu requestedType=%08lX seq=%lu pending=%p",
                (long)sample, (unsigned long)GetCurrentThreadId(), (unsigned long)type,
                (unsigned long)sequence, pending);
    }
    if (!sequence) return BridgeCrystalCreateObservedProjectile(create, type, FALSE);

    /* Only substitute while the exact Crystal validated at state entry is still
     * the active aimed item. Pitfall can create helper projectiles during this
     * interval, but outside this narrow native aim state all types pass through. */
    if (!BridgeCrystalPendingAimIsActive())
        return BridgeCrystalCreateObservedProjectile(create, type, FALSE);

    /* The Crystal's +0x94 vtable getter now requests the Coconut class directly.
     * Keep a narrow fallback for the stock playertnt key if another engine path
     * bypasses that getter. Other projectiles created during this brief window
     * retain their requested class and are never substituted. */
    if (type != BRIDGE_CRYSTAL_PROJECTILE_TYPE && type != BRIDGE_CRYSTAL_NATIVE_THROW_KEY)
        return BridgeCrystalCreateObservedProjectile(create, type, FALSE);
    DWORD projectileType = type == BRIDGE_CRYSTAL_NATIVE_THROW_KEY
        ? BRIDGE_CRYSTAL_PROJECTILE_TYPE : type;
    void *projectile = BridgeCrystalCreateObservedProjectile(create, projectileType, TRUE);
    if (!projectile || !BridgeRange(projectile, sizeof(DWORD), TRUE) ||
        *(const DWORD *)projectile != BRIDGE_CRYSTAL_PROJECTILE_VTABLE) {
        Log("Magic Crystal factory: requested projectile did not resolve to the supported native class type=%08lX object=%p",
            (unsigned long)projectileType, projectile);
        if (projectileType != type)
            return BridgeCrystalCreateObservedProjectile(create, type, TRUE);
        return projectile;
    }
    InterlockedExchangePointer(&bridge_crystal_pending_projectile, projectile);
    Log("Magic Crystal factory: Coconut-backed Crystal throw candidate created seq=%lu requestedType=%08lX projectile=%p",
        (unsigned long)sequence, (unsigned long)type, projectile);
    return projectile;
}

/* Hook the verified factory entry rather than relying on a small set of call
 * sites. Pitfall reaches InstantiateProjectile from multiple item/use paths. */
static BOOL BridgeCrystalInstallProjectileFactory(void) {
    if (InterlockedCompareExchange(&bridge_crystal_factory_hook_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    BYTE *factory = (BYTE *)(uintptr_t)BRIDGE_CRYSTAL_PROJECTILE_FACTORY;
    static const BYTE signature[] = { 0x55,0x8b,0xec,0x81,0xec,0xe0,0x00,0x00,0x00 };
    const SIZE_T patchLength = sizeof(signature);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !BridgeRange(factory, patchLength, FALSE) || memcmp(factory, signature, patchLength)) {
        Log("Magic Crystal factory unavailable: InstantiateProjectile signature differs");
        return FALSE;
    }

    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 32, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!trampoline) {
        Log("Magic Crystal factory unavailable: trampoline allocation failed error=%lu",
            (unsigned long)GetLastError());
        return FALSE;
    }
    memcpy(trampoline, signature, patchLength);
    trampoline[patchLength] = 0x68; /* push continuation */
    DWORD continuation = (DWORD)(uintptr_t)(factory + patchLength);
    memcpy(trampoline + patchLength + 1, &continuation, sizeof(continuation));
    trampoline[patchLength + 5] = 0xc3; /* ret */
    FlushInstructionCache(GetCurrentProcess(), trampoline, patchLength + 6);

    bridge_crystal_original_projectile_factory = (BridgeCrystalCreateProjectileFn)trampoline;
    DWORD protection = 0, ignored = 0;
    if (!VirtualProtect(factory, patchLength, PAGE_EXECUTE_READWRITE, &protection)) {
        bridge_crystal_original_projectile_factory = NULL;
        VirtualFree(trampoline, 0, MEM_RELEASE);
        Log("Magic Crystal factory unavailable: code page could not be patched error=%lu",
            (unsigned long)GetLastError());
        return FALSE;
    }
    BYTE patch[sizeof(signature)] = { 0xe9 };
    DWORD relative = (DWORD)((uintptr_t)BridgeCrystalThrowFactory - ((uintptr_t)factory + 5));
    memcpy(patch + 1, &relative, sizeof(relative));
    memset(patch + 5, 0x90, patchLength - 5);
    memcpy(factory, patch, patchLength);
    FlushInstructionCache(GetCurrentProcess(), factory, patchLength);
    BOOL restored = VirtualProtect(factory, patchLength, protection, &ignored);
    if (memcmp(factory, patch, patchLength)) {
        DWORD recoveryProtection = 0, recoveryIgnored = 0;
        BOOL recovered = VirtualProtect(factory, patchLength, PAGE_EXECUTE_READWRITE, &recoveryProtection);
        if (recovered) {
            memcpy(factory, signature, patchLength);
            FlushInstructionCache(GetCurrentProcess(), factory, patchLength);
            VirtualProtect(factory, patchLength, recoveryProtection, &recoveryIgnored);
            recovered = memcmp(factory, signature, patchLength) == 0;
        }
        if (recovered) {
            bridge_crystal_original_projectile_factory = NULL;
            VirtualFree(trampoline, 0, MEM_RELEASE);
        } else {
            /* Keep the trampoline alive if an incomplete write may still jump to
             * the hook. A leaked process-local page is safer than a dangling jump. */
            Log("Magic Crystal factory warning: partial entry patch could not be restored; trampoline retained");
        }
        Log("Magic Crystal factory unavailable: entry patch verification failed protectionRestored=%d",
            restored ? 1 : 0);
        return FALSE;
    }
    if (!restored)
        Log("Magic Crystal factory warning: patch is verified but page protection could not be restored");
    InterlockedExchange(&bridge_crystal_factory_hook_installed, 1);
    Log("Magic Crystal factory hook installed at InstantiateProjectile entry; protectionRestored=%d",
        restored ? 1 : 0);
    return TRUE;
}

/* The retail item state transition is the reliable indicator that Harry is
 * aiming the Crystal, but it does not necessarily pass through item-specific
 * projectile call sites. The shared EIProjectile_Throw observer runs after the
 * factory-created projectile is initialized and binds its live owner/world. */
static BOOL BridgeCrystalCaptureNativeThrow(void *projectile, void *source) {
    DWORD sequence = BridgeCrystalPendingSequence();
    if (!sequence || !projectile || !source) return FALSE;

    LONG captureSample = InterlockedIncrement(&bridge_crystal_capture_trace_count);
    BOOL traceCapture = captureSample <= 32;

    BYTE *harry = BridgeCrystalCurrentHarry();
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    DWORD *row = (DWORD *)bridge_crystal_native_descriptor;
    void *item = row ? (void *)(uintptr_t)row[1] : NULL;
    BOOL owned = state && InterlockedCompareExchange(&state->owned, 0, 0);
    void *pendingOwner = InterlockedCompareExchangePointer(&bridge_crystal_pending_owner, NULL, NULL);
    void *pendingItem = InterlockedCompareExchangePointer(&bridge_crystal_pending_item, NULL, NULL);
    if (!harry || source != harry || pendingOwner != harry || pendingItem != item || !owned ||
        !BridgeRange(harry, 0x940, FALSE) || !item ||
        !BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, FALSE) ||
        *(const DWORD *)item != (DWORD)(uintptr_t)bridge_crystal_native_vtable ||
        *(BYTE **)((BYTE *)item + 0x20) != harry) {
        if (traceCapture)
            Log("Magic Crystal observer rejected throw seq=%lu harry=%p source=%p item=%p owned=%d",
                (unsigned long)sequence, harry, source, item, owned ? 1 : 0);
        return FALSE;
    }
    void *pending = BridgeCrystalPendingProjectile();
    if (pending && projectile != pending) {
        if (traceCapture)
            Log("Magic Crystal observer: live throw seq=%lu is %p; binding it instead of last factory candidate %p",
                (unsigned long)sequence, projectile, pending);
    }

    /* SetThrowState already verified slot 4 contained this owned item before it
     * entered state 5 and saved that exact item/owner pair. Do not re-check wheel
     * slots after release: Pitfall moves or clears those pointers as it consumes
     * a throw, which otherwise leaves the stock TNT/Coconut render untagged. */

    DWORD vtable = 0;
    if (!BridgeRange(projectile, sizeof(vtable), FALSE)) {
        Log("Magic Crystal: aimed throw produced an unreadable projectile seq=%lu", (unsigned long)sequence);
        BridgeCrystalFailPendingThrow(sequence, BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE);
        return FALSE;
    }
    vtable = *(DWORD *)projectile;
    Log("Magic Crystal: observed native aimed projectile seq=%lu projectile=%p vtable=%08lX source=%p",
        (unsigned long)sequence, projectile, (unsigned long)vtable, source);
    if (vtable != BRIDGE_CRYSTAL_PROJECTILE_VTABLE) {
        /* The shared EIProjectile_Throw observer also sees other projectiles
         * while a Crystal aim is pending. Do not consume the Crystal sequence
         * for a different object: the actual released projectile may be
         * observed immediately afterward. The factory candidate is only a
         * useful identity hint, not proof that this callback is the release. */
        if (!pending || projectile != pending) {
            if (traceCapture)
                Log("Magic Crystal observer ignored unrelated projectile seq=%lu projectile=%p vtable=%08lX factoryCandidate=%p; keeping release armed",
                    (unsigned long)sequence, projectile, (unsigned long)vtable, pending);
            return FALSE;
        }
        Log("Magic Crystal: native projectile class is not yet supported for Crystal rendering/impact handling");
        BridgeCrystalFailPendingThrow(sequence, BRIDGE_CRYSTAL_RESULT_BACKEND_UNAVAILABLE);
        return FALSE;
    }

    /* Factory classification can precede the final object used by the native
     * release path. Attach to the exact object Harry actually threw too. */
    if (!BridgeCrystalProjectileAttachModel(projectile))
        Log("Magic Crystal observer: model attach deferred to guarded render fallback projectile=%p", projectile);

    BridgeCrystalProjectileRemember(projectile, sequence);
    if (!BridgeCrystalProjectileBindIdentity(projectile, harry)) {
        BridgeCrystalProjectileForget(BridgeCrystalProjectileFindTag(projectile));
        /* Keep the exact factory candidate armed. If the object finished
         * populating its world fields after this callback, the impact hook can
         * retry the guarded bind before deciding whether to run Coconut hit. */
        Log("Magic Crystal: projectile identity not ready at release; retaining exact candidate for impact retry seq=%lu",
            (unsigned long)sequence);
        return FALSE;
    }

    BridgeCrystalInventoryReportLaunch(sequence, BRIDGE_CRYSTAL_RESULT_APPLIED);
    Log("Magic Crystal: native aimed projectile tracked for Crystal render and impact teleport seq=%lu",
        (unsigned long)sequence);
    BridgeCrystalClearPendingThrowContext(sequence);
    return TRUE;
}

static void __fastcall BridgeCrystalSetThrowState(void *item, void *unused, DWORD next) {
    (void)unused;
    typedef void (__thiscall *SetStateFn)(void *, DWORD);
    SetStateFn setState = (SetStateFn)(uintptr_t)0x595970;
    if (!BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, FALSE)) {
        setState(item, next);
        return;
    }
    DWORD current = *(const DWORD *)((const BYTE *)item + 0x70);
    LONG stateTrace = InterlockedIncrement(&bridge_crystal_item_state_trace_count);
    if (stateTrace <= 64)
        Log("Magic Crystal item state transition #%ld thread=%lu item=%p current=%lu next=%lu pendingSeq=%lu",
            (long)stateTrace, (unsigned long)GetCurrentThreadId(), item,
            (unsigned long)current, (unsigned long)next,
            (unsigned long)BridgeCrystalPendingSequence());
    if (next != 5) {
        setState(item, next);
        return;
    }
    if (current == next) return;

    LONG trace = InterlockedIncrement(&bridge_crystal_throw_state_trace_count);
    if (trace <= 32)
        Log("Magic Crystal: native throw-state request #%ld item=%p current=%lu next=%lu",
            (long)trace, item, (unsigned long)*(const DWORD *)((const BYTE *)item + 0x70),
            (unsigned long)next);

    BYTE *harry = BridgeCrystalCurrentHarry();
    BridgeCrystalInventoryState *state = bridge_crystal_inventory_state;
    if (!state || !InterlockedCompareExchange(&state->owned, 0, 0) ||
        !harry || !BridgeRange(harry, 0x940, FALSE) ||
        *(BYTE **)((BYTE *)item + 0x20) != harry || !BridgeCrystalPrepareModel()) {
        setState(item, 0);
        return;
    }
    void **inventory = *(void ***)(harry + 0x93c);
    if (!BridgeRange(inventory, 6 * sizeof(*inventory), FALSE) || inventory[4] != item) {
        setState(item, 0);
        return;
    }
    DWORD sequence = (DWORD)InterlockedIncrement(&state->throwSequence);
    if (!sequence) sequence = (DWORD)InterlockedIncrement(&state->throwSequence);
    InterlockedExchangePointer(&bridge_crystal_pending_projectile, NULL);
    InterlockedExchangePointer(&bridge_crystal_pending_owner, harry);
    InterlockedExchangePointer(&bridge_crystal_pending_item, item);
    InterlockedExchange(&bridge_crystal_pending_throw_tick, (LONG)GetTickCount());
    InterlockedExchange(&bridge_crystal_native_throw_sequence, (LONG)sequence);
    setState(item, next); /* Let Pitfall run the native aim and release flow. */
    if (BridgeCrystalPendingSequence() == sequence)
        Log("Magic Crystal: state entered; awaiting native projectile factory and release seq=%lu",
            (unsigned long)sequence);
}

/* Pitfall's verified held-item draw routine copies item+0x30 into its own
 * render matrix before drawing. Draw the Crystal from a stack copy with only
 * the basis vectors scaled, keeping the live item transform and gameplay data
 * untouched. This mirrors the established Canteen attachment draw wrapper. */
static void __fastcall BridgeCrystalNativeDraw(void *item, void *unused,
    void *context, DWORD flags) {
    (void)unused;
    typedef void (__thiscall *DrawFn)(void *, void *, DWORD);
    DrawFn draw = (DrawFn)(uintptr_t)InterlockedCompareExchange(
        (volatile LONG *)&bridge_crystal_original_draw, 0, 0);
    if (!draw) return;
    if (!item || !BridgeRange(item, BRIDGE_CRYSTAL_ITEM_BYTES, FALSE) ||
        *(const DWORD *)item != (DWORD)(uintptr_t)bridge_crystal_native_vtable) {
        draw(item, context, flags);
        return;
    }

    __attribute__((aligned(16))) BYTE shadow[BRIDGE_CRYSTAL_ITEM_BYTES];
    memcpy(shadow, item, sizeof(shadow));
    float *matrix = (float *)(shadow + 0x30);
    static const unsigned basisIndices[9] = { 0, 1, 2, 4, 5, 6, 8, 9, 10 };
    for (unsigned index = 0; index < 16; ++index) {
        if (!isfinite(matrix[index])) {
            draw(item, context, flags);
            return;
        }
    }
    /* The previous 0.1 scale still looked oversized in the hand; shrink the
     * render-only copy by another factor of ten without changing collision,
     * inventory, or the item's world transform. */
    for (unsigned index = 0; index < 9; ++index)
        matrix[basisIndices[index]] *= BRIDGE_CRYSTAL_RENDER_SCALE;
    draw(shadow, context, flags);
}

static BOOL BridgeInstallCrystalAim(void) {
    if (bridge_crystal_aim_installed) return TRUE;
    if (!BridgeCrystalInstallProjectileFactory()) return FALSE;
    InterlockedExchange(&bridge_crystal_aim_installed, 1);
    return TRUE;
}

static BOOL BridgeCrystalNativePrepareFactory(void *descriptor) {
    const DWORD *baseTable = (const DWORD *)(uintptr_t)0x89a160;
    if (!descriptor || !bridge_crystal_aim_installed ||
        !BridgeRange(baseTable, sizeof(bridge_crystal_native_vtable), FALSE) ||
        baseTable[0] != 0x595b30 || baseTable[0x1c / 4] != 0x595970 ||
        baseTable[0x38 / 4] != 0x506e70 || baseTable[0x94 / 4] != 0x594f00) return FALSE;
    memcpy(bridge_crystal_native_vtable, baseTable, sizeof(bridge_crystal_native_vtable));
    bridge_crystal_native_vtable[0] = (DWORD)(uintptr_t)BridgeCrystalNativeDestroy;
    DWORD originalDraw = baseTable[0x10 / sizeof(DWORD)];
    if (originalDraw && BridgeRange((const void *)(uintptr_t)originalDraw, 1, FALSE)) {
        InterlockedExchange((volatile LONG *)&bridge_crystal_original_draw, (LONG)originalDraw);
        bridge_crystal_native_vtable[0x10 / sizeof(DWORD)] = (DWORD)(uintptr_t)BridgeCrystalNativeDraw;
        Log("Magic Crystal held render scale enabled using the verified item draw slot 0x%08lX",
            (unsigned long)originalDraw);
    } else {
        Log("Magic Crystal held render scale unavailable: item draw slot is outside the game image");
    }
    bridge_crystal_native_vtable[0x1c / 4] = (DWORD)(uintptr_t)BridgeCrystalSetThrowState;
    bridge_crystal_native_vtable[0x94 / 4] = (DWORD)(uintptr_t)BridgeCrystalProjectileType;
    bridge_crystal_native_vtable[0x38 / 4] = (DWORD)(uintptr_t)BridgeCrystalNativeDescribe;
    bridge_crystal_native_descriptor = descriptor;
    return TRUE;
}

/* DaveUltra's PC item layout identifies +0x20 as the owning EIHarry pointer.
 * The equip path reads fields through that owner, so a null owner is unsafe. */
static BYTE *BridgeCrystalCurrentHarry(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !BridgeLivePlayerReady(base)) return NULL;
    BYTE *harry = *(BYTE **)(base + 0x517034);
    return BridgeRange(harry, 0x298, FALSE) ? harry : NULL;
}

static void *__cdecl BridgeCrystalCreateNativeItem(void) {
    typedef void *(__cdecl *AllocateFn)(DWORD, DWORD);
    typedef void *(__thiscall *ConstructFn)(void *);
    typedef void (__thiscall *SetModelFn)(void *, DWORD);
    BYTE *harry = BridgeCrystalCurrentHarry();
    if (!bridge_crystal_native_descriptor || !harry) return NULL;
    void *item = ((AllocateFn)(uintptr_t)0x617d70)(BRIDGE_CRYSTAL_ITEM_BYTES, 16);
    if (!item) return NULL;
    ZeroMemory(item, BRIDGE_CRYSTAL_ITEM_BYTES);
    ((ConstructFn)(uintptr_t)0x594f10)(item);
    if (!*(void **)((BYTE *)item + 0xa0)) {
        typedef void *(__thiscall *DestroyFn)(void *, DWORD);
        ((DestroyFn)(uintptr_t)0x595b30)(item, 1);
        return NULL;
    }
    *(DWORD *)item = (DWORD)(uintptr_t)bridge_crystal_native_vtable;
    ((SetModelFn)(uintptr_t)0x507270)(item, BRIDGE_CRYSTAL_INVENTORY_ASSET);
    *(BYTE **)((BYTE *)item + 0x20) = harry;
    return item;
}

#endif
