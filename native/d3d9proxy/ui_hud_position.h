/* Translation-only widescreen HUD placement and game-thread LifeMeter refresh on the fingerprinted PC build. */
typedef void (__thiscall *BridgeHudPositionRenderFn)(void *, void *, void *);
typedef void (__thiscall *BridgeHudPositionMatrixFn)(void *, const float *, int, int);
typedef void (__thiscall *BridgeHudRefreshFn)(void *);

static BridgeHudPositionRenderFn bridge_hud_position_life_original;
static BridgeHudPositionRenderFn bridge_hud_position_inventory_original;
static BridgeHudPositionRenderFn bridge_hud_position_main_original;
static BridgeHudPositionMatrixFn bridge_hud_position_matrix_original;
static __thread int bridge_hud_position_scope;
static __thread void *bridge_hud_position_owner;
/* Opcode 0x0C queues a pointer to the matrix for later renderer consumption.
 * Keep modified matrices alive beyond this call; a stack-local copy expires
 * before the queued draw is necessarily processed. */
#define BRIDGE_HUD_POSITION_MATRIX_RING_SIZE 1024
#define BRIDGE_HUD_POSITION_MATRIX_FLOATS (16 * 3)
static __thread float bridge_hud_position_matrix_ring[BRIDGE_HUD_POSITION_MATRIX_RING_SIZE][BRIDGE_HUD_POSITION_MATRIX_FLOATS];
static __thread unsigned bridge_hud_position_matrix_ring_index;
static volatile LONG bridge_hud_position_logs;
static volatile LONG bridge_hud_position_main_calls;
static volatile LONG bridge_hud_position_life_calls;
static volatile LONG bridge_hud_position_inventory_calls;
static volatile LONG bridge_hud_position_scoped_candidates;
static volatile LONG bridge_hud_position_matrices_adjusted;
static volatile LONG bridge_hud_position_matrices_passthrough;
static volatile LONG bridge_hud_position_matrices_total;
static volatile LONG bridge_hud_position_matrices_unscoped;
static volatile LONG bridge_hud_position_cached_matches;
static volatile LONG bridge_hud_position_uncached_shape_candidates;
static volatile LONG bridge_hud_position_screen_quads;
static volatile LONG bridge_hud_position_runtime_log_tick;
static DWORD bridge_hud_position_width, bridge_hud_position_height;
static PVOID volatile bridge_hud_life_owner;
static DWORD bridge_hud_refresh_last_poll;

#define BRIDGE_HUD_REFRESH_HEADER "GIZMO86HUD1\n"

/* Measured group centers in the native 4:3 HUD camera space. Keep each group's
 * child spacing intact by applying one shared delta instead of scaling every x. */
static const float bridge_hud_life_anchor_x = -382.7804f;
static const float bridge_hud_inventory_anchor_x = 378.2268f;
/* Screenshot comparison to 4:3 margins: tune each HUD group separately. */
static const float bridge_hud_life_inward_factor = 0.82f;
static const float bridge_hud_inventory_inward_factor = 0.69f;

enum {
    BRIDGE_HUD_POSITION_NONE,
    BRIDGE_HUD_POSITION_LIFE_METER,
    BRIDGE_HUD_POSITION_INVENTORY,
    BRIDGE_HUD_POSITION_HUD_MAIN
};

/* Production cached-list transform. The optional HUD cache trace build keeps
 * its independent read-only hooks; normal builds apply the position at opcode
 * 0x0C consumption, only for root lists submitted by the two verified owners. */
#if !defined(GIZMO_RENDER_TRACE) && !defined(GIZMO_HUD_CACHE_TRACE)
typedef void (__thiscall *BridgeHudPositionCachedListFn)(void *, const void *);
typedef void (__thiscall *BridgeHudPositionReplayListFn)(void *, const BYTE *);
typedef void (__fastcall *BridgeHudPositionCachedMatrixFn)(void *, void *, const BYTE *);

#define BRIDGE_HUD_CACHED_ROOT_LIMIT 64
#define BRIDGE_HUD_REPLAY_STACK_LIMIT 8

typedef struct BridgeHudCachedRoot {
    LONG ready;
    const void *stream;
    void *owner;
    DWORD ownerVtable;
    int group;
} BridgeHudCachedRoot;

typedef struct BridgeHudReplayFrame {
    const void *stream;
    void *owner;
    DWORD ownerVtable;
    int group;
    DWORD depth;
} BridgeHudReplayFrame;

static BridgeHudPositionCachedListFn bridge_hud_position_cached_list_original;
static BridgeHudPositionReplayListFn bridge_hud_position_replay_list_original;
static BridgeHudPositionCachedMatrixFn bridge_hud_position_cached_matrix_original;
static void __fastcall BridgeHudPositionCachedListEnqueue(void *, void *, const void *);
static BridgeHudCachedRoot bridge_hud_cached_roots[BRIDGE_HUD_CACHED_ROOT_LIMIT];
static volatile LONG bridge_hud_cached_root_used;
static volatile LONG bridge_hud_cached_root_lock;
static volatile LONG bridge_hud_cached_root_replace;
static __thread const void *bridge_hud_cached_root_last_stream;
static __thread BridgeHudCachedRoot bridge_hud_cached_root_last;
static __thread void *bridge_hud_replay_renderer;
static __thread BridgeHudReplayFrame bridge_hud_replay_stack[BRIDGE_HUD_REPLAY_STACK_LIMIT];
static __thread unsigned bridge_hud_replay_stack_count;
static volatile LONG bridge_hud_cached_root_logs;
static volatile LONG bridge_hud_cached_replay_logs;
static volatile LONG bridge_hud_cached_matrix_logs;
static volatile LONG bridge_hud_cached_matrices_adjusted;
/* Once both verified cache hooks are installed, unrelated scene matrices
 * bypass the HUD classifier. HUD lists are identified when rebuilt and
 * corrected on their cached replay path. */
static volatile LONG bridge_hud_cached_replay_installed;
#endif

typedef struct BridgeHudDiagnosticState {
    DWORD valid;
    DWORD actor, healthCurrent, healthMaximum;
    DWORD canteen, canteenCurrent, canteenMaximum;
    DWORD lifeMeter, lifeField4D0, lifeChildCount4D4;
    DWORD provider, providerVtable, providerCurrentGetter, providerMaximumGetter;
} BridgeHudDiagnosticState;

enum {
    BRIDGE_HUD_DIAG_ACTOR = 1,
    BRIDGE_HUD_DIAG_HEALTH = 2,
    BRIDGE_HUD_DIAG_CANTEEN = 4,
    BRIDGE_HUD_DIAG_LIFEMETER = 8,
    BRIDGE_HUD_DIAG_PROVIDER = 16,
    BRIDGE_HUD_DIAG_PROVIDER_GETTERS = 32
};

static BridgeHudDiagnosticState bridge_hud_diag_previous;
static DWORD bridge_hud_diag_last_sample_tick;
static BOOL bridge_hud_diag_has_previous;
static volatile LONG bridge_hud_diag_log_count;

/* Read only. Getter pointers are recorded but never invoked by this diagnostic. */
static void BridgeHudReadDiagnosticState(void *owner, BridgeHudDiagnosticState *state) {
    memset(state, 0, sizeof(*state));
    state->lifeMeter = (DWORD)(uintptr_t)owner;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return;

    DWORD *actorSlot = (DWORD *)(base + 0x517034);
    if (BridgeRange(actorSlot, sizeof(*actorSlot), FALSE)) {
        state->actor = *actorSlot;
        if (state->actor && BridgeRange((void *)(uintptr_t)state->actor, 0x63c, FALSE) &&
            *(DWORD *)(uintptr_t)state->actor == 0x87d300) {
            state->valid |= BRIDGE_HUD_DIAG_ACTOR;
            state->healthMaximum = *(DWORD *)(uintptr_t)(state->actor + 0x634);
            state->healthCurrent = *(DWORD *)(uintptr_t)(state->actor + 0x638);
            state->valid |= BRIDGE_HUD_DIAG_HEALTH;
        }
    }

    DWORD *canteenSlot = (DWORD *)(base + 0x4eec58);
    if (BridgeRange(canteenSlot, sizeof(*canteenSlot), FALSE)) {
        state->canteen = *canteenSlot;
        if (state->canteen && BridgeRange((void *)(uintptr_t)state->canteen, 0x80, FALSE)) {
            state->canteenCurrent = *(DWORD *)(uintptr_t)(state->canteen + 0x78);
            state->canteenMaximum = *(DWORD *)(uintptr_t)(state->canteen + 0x7c);
            state->valid |= BRIDGE_HUD_DIAG_CANTEEN;
        }
    }

    if (owner && BridgeRange((BYTE *)owner + 0x4d0, 8, FALSE) &&
        BridgeRange(owner, sizeof(void *), FALSE) && *(DWORD *)owner == 0x8a04d8) {
        state->lifeField4D0 = *(DWORD *)((BYTE *)owner + 0x4d0);
        state->lifeChildCount4D4 = *(DWORD *)((BYTE *)owner + 0x4d4);
        state->valid |= BRIDGE_HUD_DIAG_LIFEMETER;
    }

    DWORD *providerSlot = (DWORD *)(base + 0x512c98);
    if (BridgeRange(providerSlot, sizeof(*providerSlot), FALSE)) {
        state->provider = *providerSlot;
        void *provider = (void *)(uintptr_t)state->provider;
        if (provider && BridgeRange(provider, sizeof(void *), FALSE)) {
            void **vtable = *(void ***)provider;
            state->providerVtable = (DWORD)(uintptr_t)vtable;
            if (vtable && BridgeRange(vtable + 0x16c / sizeof(void *), sizeof(void *), FALSE) &&
                BridgeRange(vtable + 0x170 / sizeof(void *), sizeof(void *), FALSE)) {
                state->providerCurrentGetter = (DWORD)(uintptr_t)vtable[0x16c / sizeof(void *)];
                state->providerMaximumGetter = (DWORD)(uintptr_t)vtable[0x170 / sizeof(void *)];
                state->valid |= BRIDGE_HUD_DIAG_PROVIDER | BRIDGE_HUD_DIAG_PROVIDER_GETTERS;
            }
        }
    }
}

static void BridgeHudLogDiagnosticSample(const char *reason, const BridgeHudDiagnosticState *state) {
    Log("HUD diagnostic %s: valid=0x%02lX actor=%08lX health(current=%lu max=%lu) canteen=%08lX amount(current=%lu max=%lu) LifeMeter=%08lX field+4D0=%lu childCount+4D4=%lu provider=%08lX vtable=%08lX getters(+16C=%08lX +170=%08lX)",
        reason, (unsigned long)state->valid, (unsigned long)state->actor,
        (unsigned long)state->healthCurrent, (unsigned long)state->healthMaximum,
        (unsigned long)state->canteen, (unsigned long)state->canteenCurrent,
        (unsigned long)state->canteenMaximum, (unsigned long)state->lifeMeter,
        (unsigned long)state->lifeField4D0, (unsigned long)state->lifeChildCount4D4,
        (unsigned long)state->provider, (unsigned long)state->providerVtable,
        (unsigned long)state->providerCurrentGetter, (unsigned long)state->providerMaximumGetter);
}

static void BridgeHudLogDiagnosticState(const char *reason, void *owner) {
    BridgeHudDiagnosticState state;
    BridgeHudReadDiagnosticState(owner, &state);
    BridgeHudLogDiagnosticSample(reason, &state);
}

static void BridgeHudLogDiagnosticChanges(void *owner) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_hud_diag_last_sample_tick) < 500) return;
    bridge_hud_diag_last_sample_tick = now;

    BridgeHudDiagnosticState state;
    BridgeHudReadDiagnosticState(owner, &state);
    if (bridge_hud_diag_has_previous &&
        memcmp(&state, &bridge_hud_diag_previous, sizeof(state)) == 0) return;

    bridge_hud_diag_previous = state;
    bridge_hud_diag_has_previous = TRUE;
    if (InterlockedIncrement(&bridge_hud_diag_log_count) <= 64)
        BridgeHudLogDiagnosticSample("changed", &state);
}

/* The first position trace is not enough to detect a level-load path change.
 * Emit a low-rate runtime summary while HUD render calls continue. */
static void BridgeHudPositionLogRuntime(void *owner, void *context, const char *kind) {
    if (!g_cfg.hud_position) return;
    DWORD now = GetTickCount();
    LONG previous = InterlockedCompareExchange(&bridge_hud_position_runtime_log_tick, 0, 0);
    if ((DWORD)(now - (DWORD)previous) < 2000 ||
        InterlockedCompareExchange(&bridge_hud_position_runtime_log_tick, (LONG)now, previous) != previous)
        return;

    DWORD vtable = 0;
    if (owner && BridgeRange(owner, sizeof(void *), FALSE)) vtable = (DWORD)(uintptr_t)*(void **)owner;
    float aspect = bridge_hud_position_height
        ? (float)bridge_hud_position_width / (float)bridge_hud_position_height : 0.0f;
    Log("HUD position runtime: tick=%lu thread=%lu kind=%s owner=%p vtable=%08lX context=%p renders(main=%ld life=%ld inventory=%ld) matrices(total=%ld scoped-adjusted=%ld scoped-passthrough=%ld unscoped=%ld) backbuffer=%lux%lu aspect=%.6f",
        (unsigned long)now, (unsigned long)GetCurrentThreadId(), kind, owner, (unsigned long)vtable,
        context, (long)InterlockedCompareExchange(&bridge_hud_position_main_calls, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_life_calls, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_inventory_calls, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_matrices_total, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_matrices_adjusted, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_matrices_passthrough, 0, 0),
        (long)InterlockedCompareExchange(&bridge_hud_position_matrices_unscoped, 0, 0),
        (unsigned long)bridge_hud_position_width, (unsigned long)bridge_hud_position_height, aspect);
}

static void __fastcall BridgeHudPositionMain(void *owner, void *unused,
    void *context, void *mode) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_hud_position_main_calls);
    if (sample <= 8 || (sample <= 4096 && (sample % 256) == 0))
        Log("HUD position render: kind=HudMain thread=%lu owner=%p context=%p mode=%p",
            (unsigned long)GetCurrentThreadId(), owner, context, mode);
    int previous = bridge_hud_position_scope;
    void *previousOwner = bridge_hud_position_owner;
    bridge_hud_position_scope = BRIDGE_HUD_POSITION_HUD_MAIN;
    bridge_hud_position_owner = owner;
    bridge_hud_position_main_original(owner, context, mode);
    bridge_hud_position_scope = previous;
    bridge_hud_position_owner = previousOwner;
}

static void __fastcall BridgeHudPositionLifeMeter(void *owner, void *unused,
    void *context, void *mode) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_hud_position_life_calls);
    if (sample <= 8 || (sample <= 4096 && (sample % 256) == 0))
        Log("HUD position render: kind=LifeMeter thread=%lu owner=%p context=%p mode=%p",
            (unsigned long)GetCurrentThreadId(), owner, context, mode);
    if (BridgeRange(owner, sizeof(void *), FALSE) &&
        *(void **)owner == (void *)(uintptr_t)0x8a04d8) {
        PVOID previousOwner = InterlockedCompareExchangePointer(&bridge_hud_life_owner, NULL, NULL);
        if (previousOwner != owner)
            InterlockedExchangePointer(&bridge_hud_life_owner, owner);
    }
    int previous = bridge_hud_position_scope;
    void *previousOwner = bridge_hud_position_owner;
    bridge_hud_position_scope = BRIDGE_HUD_POSITION_LIFE_METER;
    bridge_hud_position_owner = owner;
    bridge_hud_position_life_original(owner, context, mode);
    bridge_hud_position_scope = previous;
    bridge_hud_position_owner = previousOwner;
    BridgeHudLogDiagnosticChanges(owner);
}

static void __fastcall BridgeHudPositionInventory(void *owner, void *unused,
    void *context, void *mode) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_hud_position_inventory_calls);
    if (sample <= 8 || (sample <= 4096 && (sample % 256) == 0))
        Log("HUD position render: kind=HudInventory thread=%lu owner=%p context=%p mode=%p",
            (unsigned long)GetCurrentThreadId(), owner, context, mode);
    int previous = bridge_hud_position_scope;
    void *previousOwner = bridge_hud_position_owner;
    bridge_hud_position_scope = BRIDGE_HUD_POSITION_INVENTORY;
    bridge_hud_position_owner = owner;
    bridge_hud_position_inventory_original(owner, context, mode);
    bridge_hud_position_scope = previous;
    bridge_hud_position_owner = previousOwner;
}

static BOOL BridgeHudPositionNear(float value, float expected, float tolerance) {
    return isfinite(value) && fabsf(value - expected) <= tolerance;
}

/* HudMain directly submits some of its 2D children, outside the LifeMeter and
 * HudInventory vtables. Accept only the measured life-segment and item-tile
 * matrix shapes; leave its larger count=3 parent transforms unchanged. */
static int BridgeHudPositionHudMainMatrixGroup(const float *matrix, int first, int count) {
    if (first != 0 || count != 1 ||
        !BridgeRange(matrix, 16 * sizeof(float), FALSE)) return BRIDGE_HUD_POSITION_NONE;

    BOOL lifeShape =
        BridgeHudPositionNear(matrix[0], 0.55f, 0.002f) &&
        BridgeHudPositionNear(matrix[5], 0.55f, 0.002f) &&
        BridgeHudPositionNear(matrix[10], 0.55f, 0.002f) &&
        BridgeHudPositionNear(matrix[15], 1.0f, 0.002f) &&
        fabsf(matrix[1]) < 0.002f && fabsf(matrix[2]) < 0.002f && fabsf(matrix[3]) < 0.002f &&
        fabsf(matrix[4]) < 0.002f && fabsf(matrix[6]) < 0.002f && fabsf(matrix[7]) < 0.002f &&
        fabsf(matrix[8]) < 0.002f && fabsf(matrix[9]) < 0.002f && fabsf(matrix[11]) < 0.002f &&
        fabsf(matrix[13]) < 0.002f && matrix[12] >= -500.0f && matrix[12] <= -250.0f &&
        matrix[14] >= 170.0f && matrix[14] <= 190.0f;
    if (lifeShape) return BRIDGE_HUD_POSITION_LIFE_METER;

    BOOL inventoryShape =
        BridgeHudPositionNear(matrix[0], 1.0f, 0.002f) &&
        BridgeHudPositionNear(matrix[5], 1.0f, 0.002f) &&
        BridgeHudPositionNear(matrix[10], 1.0f, 0.002f) &&
        BridgeHudPositionNear(matrix[15], 1.0f, 0.002f) &&
        fabsf(matrix[1]) < 0.002f && fabsf(matrix[2]) < 0.002f && fabsf(matrix[3]) < 0.002f &&
        fabsf(matrix[4]) < 0.002f && fabsf(matrix[6]) < 0.002f && fabsf(matrix[7]) < 0.002f &&
        fabsf(matrix[8]) < 0.002f && fabsf(matrix[9]) < 0.002f && fabsf(matrix[11]) < 0.002f &&
        fabsf(matrix[13]) < 0.002f && matrix[12] >= 250.0f && matrix[12] <= 450.0f &&
        matrix[14] >= 150.0f && matrix[14] <= 330.0f;
    if (inventoryShape) return BRIDGE_HUD_POSITION_INVENTORY;
    return BRIDGE_HUD_POSITION_NONE;
}

#define BRIDGE_HUD_MATRIX_CACHE_SIZE 256
typedef struct BridgeHudMatrixSource {
    const float *matrix;
    void *owner;
    DWORD ownerVtable;
    int group;
} BridgeHudMatrixSource;
static __thread BridgeHudMatrixSource bridge_hud_matrix_sources[BRIDGE_HUD_MATRIX_CACHE_SIZE];
static __thread unsigned bridge_hud_matrix_source_count;
static __thread unsigned bridge_hud_matrix_source_replace;

static BOOL BridgeHudPositionKnownOwner(void *owner, DWORD *vtable) {
    if (!owner || !BridgeRange(owner, sizeof(void *), FALSE)) return FALSE;
    DWORD observed = (DWORD)(uintptr_t)*(void **)owner;
    if (observed != 0x8a06e0 && observed != 0x8a04d8 && observed != 0x89f840)
        return FALSE;
    if (vtable) *vtable = observed;
    return TRUE;
}

#if !defined(GIZMO_RENDER_TRACE) && !defined(GIZMO_HUD_CACHE_TRACE)
static void BridgeHudPositionRememberCachedRoot(const void *list, DWORD caller) {
    int group = BRIDGE_HUD_POSITION_NONE;
    if (bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER && caller == 0x005d1e58)
        group = BRIDGE_HUD_POSITION_LIFE_METER;
    else if (bridge_hud_position_scope == BRIDGE_HUD_POSITION_INVENTORY && caller == 0x005c78aa)
        group = BRIDGE_HUD_POSITION_INVENTORY;
    if (group == BRIDGE_HUD_POSITION_NONE || !list || !BridgeRange(list, 0x20, FALSE)) return;

    void *owner = bridge_hud_position_owner;
    DWORD ownerVtable = 0;
    DWORD expectedVtable = group == BRIDGE_HUD_POSITION_LIFE_METER ? 0x8a04d8 : 0x89f840;
    if (!BridgeHudPositionKnownOwner(owner, &ownerVtable) || ownerVtable != expectedVtable) return;

    const void *stream = *(const void *const *)((const BYTE *)list + 0x1c);
    if (!stream || !BridgeRange(stream, 8, FALSE)) return;

    while (InterlockedCompareExchange(&bridge_hud_cached_root_lock, 1, 0) != 0)
        SwitchToThread();
    LONG used = InterlockedCompareExchange(&bridge_hud_cached_root_used, 0, 0);
    LONG slot = -1;
    for (LONG i = 0; i < used; ++i) {
        BridgeHudCachedRoot *entry = &bridge_hud_cached_roots[i];
        if (entry->ready && entry->stream == stream && entry->owner == owner && entry->group == group) {
            slot = i;
            break;
        }
    }
    BOOL isNew = slot < 0;
    if (slot < 0 && used < BRIDGE_HUD_CACHED_ROOT_LIMIT) {
        slot = used;
        InterlockedExchange(&bridge_hud_cached_root_used, used + 1);
    } else if (slot < 0) {
        slot = InterlockedIncrement(&bridge_hud_cached_root_replace) % BRIDGE_HUD_CACHED_ROOT_LIMIT;
    }
    BridgeHudCachedRoot *entry = &bridge_hud_cached_roots[slot];
    InterlockedExchange(&entry->ready, 0);
    entry->stream = stream;
    entry->owner = owner;
    entry->ownerVtable = ownerVtable;
    entry->group = group;
    MemoryBarrier();
    InterlockedExchange(&entry->ready, 1);
    InterlockedExchange(&bridge_hud_cached_root_lock, 0);
    if (bridge_hud_cached_root_last_stream == stream) {
        bridge_hud_cached_root_last.ready = 0;
        bridge_hud_cached_root_last_stream = NULL;
    }

    LONG sample = InterlockedIncrement(&bridge_hud_cached_root_logs);
    if (isNew && sample <= 32)
        Log("HUD cached root registered: group=%s owner=%p vtable=%08lX caller=%08lX stream=%p",
            group == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
            owner, (unsigned long)ownerVtable, (unsigned long)caller, stream);
}

static BOOL BridgeHudPositionFindCachedRoot(const void *stream, BridgeHudCachedRoot *root) {
    if (!stream || !root) return FALSE;
    if (bridge_hud_cached_root_last_stream == stream && bridge_hud_cached_root_last.ready) {
        *root = bridge_hud_cached_root_last;
        DWORD observedVtable = 0;
        DWORD expectedVtable = root->group == BRIDGE_HUD_POSITION_LIFE_METER ? 0x8a04d8 : 0x89f840;
        if (root->group != BRIDGE_HUD_POSITION_NONE &&
            BridgeHudPositionKnownOwner(root->owner, &observedVtable) &&
            observedVtable == root->ownerVtable && observedVtable == expectedVtable)
            return TRUE;
        bridge_hud_cached_root_last.ready = 0;
        bridge_hud_cached_root_last_stream = NULL;
        return FALSE;
    }

    BOOL found = FALSE;
    while (InterlockedCompareExchange(&bridge_hud_cached_root_lock, 1, 0) != 0)
        SwitchToThread();
    LONG used = InterlockedCompareExchange(&bridge_hud_cached_root_used, 0, 0);
    for (LONG i = 0; i < used; ++i) {
        BridgeHudCachedRoot *entry = &bridge_hud_cached_roots[i];
        if (entry->ready && entry->stream == stream) {
            root->stream = entry->stream;
            root->owner = entry->owner;
            root->ownerVtable = entry->ownerVtable;
            root->group = entry->group;
            root->ready = 1;
            found = TRUE;
            break;
        }
    }
    InterlockedExchange(&bridge_hud_cached_root_lock, 0);
    if (!found) return FALSE;

    DWORD observedVtable = 0;
    DWORD expectedVtable = root->group == BRIDGE_HUD_POSITION_LIFE_METER ? 0x8a04d8 : 0x89f840;
    BOOL valid = root->group != BRIDGE_HUD_POSITION_NONE &&
        BridgeHudPositionKnownOwner(root->owner, &observedVtable) &&
        observedVtable == root->ownerVtable && observedVtable == expectedVtable;
    if (valid) {
        bridge_hud_cached_root_last_stream = stream;
        bridge_hud_cached_root_last = *root;
    }
    return valid;
}

static void BridgeHudPositionPruneReplay(void *renderer, DWORD depth) {
    if (bridge_hud_replay_renderer != renderer) {
        bridge_hud_replay_renderer = renderer;
        bridge_hud_replay_stack_count = 0;
    }
    while (bridge_hud_replay_stack_count &&
        depth < bridge_hud_replay_stack[bridge_hud_replay_stack_count - 1].depth)
        --bridge_hud_replay_stack_count;
}

static void __fastcall BridgeHudPositionReplayList(void *renderer, void *unused,
    const BYTE *command) {
    (void)unused;
    if (!bridge_hud_position_replay_list_original) return;

    BYTE *depthPointer = (BYTE *)renderer + 0xf44;
    if (!renderer || !BridgeRange(depthPointer, sizeof(DWORD), FALSE) ||
        !BridgeRange(command, 8, FALSE)) {
        bridge_hud_position_replay_list_original(renderer, command);
        return;
    }

    DWORD beforeDepth = *(DWORD *)depthPointer;
    BridgeHudPositionPruneReplay(renderer, beforeDepth);
    const void *stream = *(const void *const *)(command + 4);
    BridgeHudCachedRoot root;
    BOOL trackedRoot = g_cfg.hud_position &&
        BridgeHudPositionFindCachedRoot(stream, &root);

    bridge_hud_position_replay_list_original(renderer, command);
    DWORD afterDepth = *(DWORD *)depthPointer;
    if (!trackedRoot || afterDepth <= beforeDepth ||
        bridge_hud_replay_stack_count >= BRIDGE_HUD_REPLAY_STACK_LIMIT)
        return;

    BridgeHudReplayFrame *frame = &bridge_hud_replay_stack[bridge_hud_replay_stack_count++];
    frame->stream = stream;
    frame->owner = root.owner;
    frame->ownerVtable = root.ownerVtable;
    frame->group = root.group;
    frame->depth = afterDepth;
    LONG sample = InterlockedIncrement(&bridge_hud_cached_replay_logs);
    if (sample <= 16)
        Log("HUD cached root replay: group=%s renderer=%p stream=%p depth=%lu",
            root.group == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
            renderer, stream, (unsigned long)afterDepth);
}

static void __fastcall BridgeHudPositionConsumeCachedMatrix(void *renderer, void *unused,
    const BYTE *command) {
    if (!bridge_hud_position_cached_matrix_original) return;

    /* This opcode hook is global to the renderer, so ordinary world transforms
     * also arrive here. If no tracked HUD replay is active, none of the checks
     * below can change the command; forward it before BridgeRange (which uses
     * VirtualQuery) runs on every cached matrix. */
    if (!g_cfg.hud_position || !bridge_hud_position_width ||
        !bridge_hud_position_height || bridge_hud_replay_stack_count == 0) {
        bridge_hud_position_cached_matrix_original(renderer, unused, command);
        return;
    }

    if (renderer && BridgeRange(command, 8, FALSE) && command[0] == 0x0c) {
        BYTE *depthPointer = (BYTE *)renderer + 0xf44;
        if (BridgeRange(depthPointer, sizeof(DWORD), FALSE)) {
            DWORD depth = *(DWORD *)depthPointer;
            BridgeHudPositionPruneReplay(renderer, depth);
            if (bridge_hud_replay_stack_count) {
                BridgeHudReplayFrame *frame = &bridge_hud_replay_stack[bridge_hud_replay_stack_count - 1];
                DWORD observedVtable = 0;
                BYTE first = command[1], count = command[2];
                const float *matrix = *(const float *const *)(command + 4);
                float aspect = (float)bridge_hud_position_width / (float)bridge_hud_position_height;
                float factor = aspect / (4.0f / 3.0f);
                if (depth == frame->depth && first == 0 && (count == 1 || count == 3) &&
                    BridgeHudPositionKnownOwner(frame->owner, &observedVtable) &&
                    observedVtable == frame->ownerVtable &&
                    ((frame->group == BRIDGE_HUD_POSITION_LIFE_METER && observedVtable == 0x8a04d8) ||
                     (frame->group == BRIDGE_HUD_POSITION_INVENTORY && observedVtable == 0x89f840)) &&
                    isfinite(aspect) && factor > 1.001f &&
                    BridgeRange(matrix, (SIZE_T)count * 16 * sizeof(float), FALSE)) {
                    float anchor = frame->group == BRIDGE_HUD_POSITION_LIFE_METER
                        ? bridge_hud_life_anchor_x : bridge_hud_inventory_anchor_x;
                    float inward = frame->group == BRIDGE_HUD_POSITION_LIFE_METER
                        ? bridge_hud_life_inward_factor : bridge_hud_inventory_inward_factor;
                    float offset = anchor * (factor - 1.0f) * inward;
                    BOOL valid = isfinite(offset);
                    for (int item = 0; valid && item < count; ++item)
                        valid = isfinite(matrix[item * 16 + 12]);
                    if (valid) {
                        float *adjusted = bridge_hud_position_matrix_ring[
                            bridge_hud_position_matrix_ring_index++ & (BRIDGE_HUD_POSITION_MATRIX_RING_SIZE - 1)];
                        memcpy(adjusted, matrix, (SIZE_T)count * 16 * sizeof(float));
                        for (int item = 0; item < count; ++item)
                            adjusted[item * 16 + 12] += offset;
                        BYTE adjustedCommand[8];
                        memcpy(adjustedCommand, command, sizeof(adjustedCommand));
                        memcpy(adjustedCommand + 4, &adjusted, sizeof(adjusted));
                        InterlockedIncrement(&bridge_hud_cached_matrices_adjusted);
                        LONG sample = InterlockedIncrement(&bridge_hud_cached_matrix_logs);
                        if (sample <= 16)
                            Log("HUD cached matrix position: group=%s stream=%p depth=%lu count=%u aspect=%.6f x=%.4f->%.4f offset=%.4f",
                                frame->group == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                                frame->stream, (unsigned long)depth, (unsigned)count,
                                aspect, matrix[12], adjusted[12], offset);
                        bridge_hud_position_cached_matrix_original(renderer, unused, adjustedCommand);
                        return;
                    }
                }
            }
        }
    }
    bridge_hud_position_cached_matrix_original(renderer, unused, command);
}

static void BridgeInstallHudCachedReplayPosition(void) {
    if (!g_cfg.hud_position || !bridge_hud_position_width || !bridge_hud_position_height ||
        (float)bridge_hud_position_width / (float)bridge_hud_position_height <= (4.0f / 3.0f) + 0.001f) {
        Log("HUD cached replay position: skipped; modern widescreen placement is disabled");
        return;
    }

    void **enqueueSlot = (void **)(uintptr_t)0x8a9e0c; /* renderer context vtable +0x4c */
    void **replaySlot = (void **)(uintptr_t)0x8fff98;  /* command table opcode 0x06 */
    void **matrixSlot = (void **)(uintptr_t)0x8fffb0;  /* command table opcode 0x0c */
    static const BYTE enqueueCode[] = {0x55,0x8b,0xec,0x83,0xec,0x10,0x89,0x4d,0xf4,0x83,0x7d,0x08,0x00,0x75,0x05,0xe9};
    static const BYTE replayCode[] = {0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8,0x8b,0x45,0x08,0x89,0x45,0xfc,0x8b};
    static const BYTE matrixCode[] = {0x55,0x8b,0xec,0x83,0xec,0x2c,0x89,0x4d,0xd4,0x8b,0x45,0x08,0x89,0x45,0xfc,0x8b};
    void **slots[] = { enqueueSlot, replaySlot, matrixSlot };
    void *targets[] = { (void *)(uintptr_t)0x6cdbc0, (void *)(uintptr_t)0x69aef0, (void *)(uintptr_t)0x69b290 };
    const BYTE *signatures[] = { enqueueCode, replayCode, matrixCode };
    const SIZE_T signatureSizes[] = { sizeof(enqueueCode), sizeof(replayCode), sizeof(matrixCode) };
    DWORD protections[3] = {0,0,0}, unused = 0;
    unsigned writable = 0;

    for (unsigned i = 0; i < 3; ++i) {
        if (!BridgeRange(slots[i], sizeof(*slots[i]), FALSE) || *slots[i] != targets[i] ||
            !BridgeRange(targets[i], signatureSizes[i], FALSE) ||
            memcmp(targets[i], signatures[i], signatureSizes[i])) {
            Log("HUD cached replay position: build signature mismatch; cached HUD transforms left unchanged");
            return;
        }
    }
    for (; writable < 3; ++writable) {
        if (!VirtualProtect(slots[writable], sizeof(*slots[writable]), PAGE_READWRITE, &protections[writable])) {
            while (writable > 0) {
                --writable;
                VirtualProtect(slots[writable], sizeof(*slots[writable]), protections[writable], &unused);
            }
            Log("HUD cached replay position: could not make verified command hooks writable");
            return;
        }
    }

    bridge_hud_position_cached_list_original = (BridgeHudPositionCachedListFn)*enqueueSlot;
    bridge_hud_position_replay_list_original = (BridgeHudPositionReplayListFn)*replaySlot;
    bridge_hud_position_cached_matrix_original = (BridgeHudPositionCachedMatrixFn)*matrixSlot;
    InterlockedExchangePointer((PVOID volatile *)enqueueSlot, (PVOID)BridgeHudPositionCachedListEnqueue);
    InterlockedExchangePointer((PVOID volatile *)replaySlot, (PVOID)BridgeHudPositionReplayList);
    InterlockedExchangePointer((PVOID volatile *)matrixSlot, (PVOID)BridgeHudPositionConsumeCachedMatrix);
    for (unsigned i = 3; i > 0; --i)
        VirtualProtect(slots[i - 1], sizeof(*slots[i - 1]), protections[i - 1], &unused);

    InterlockedExchange(&bridge_hud_cached_replay_installed, 1);
    Log("HUD cached replay position: verified root-list replay and opcode 0x0C transform hooks installed; unscoped matrix fast path enabled; aspect=%.6f",
        (float)bridge_hud_position_width / (float)bridge_hud_position_height);
}
#endif

static void BridgeHudPositionRememberMatrix(const float *matrix, int first, int count,
    int group, void *owner) {
    if (!matrix || (group != BRIDGE_HUD_POSITION_LIFE_METER &&
            group != BRIDGE_HUD_POSITION_INVENTORY) ||
        BridgeHudPositionHudMainMatrixGroup(matrix, first, count) != group)
        return;
    DWORD ownerVtable = 0;
    if (!BridgeHudPositionKnownOwner(owner, &ownerVtable)) return;
    if ((group == BRIDGE_HUD_POSITION_LIFE_METER && ownerVtable == 0x89f840) ||
        (group == BRIDGE_HUD_POSITION_INVENTORY && ownerVtable == 0x8a04d8))
        return;

    for (unsigned i = 0; i < bridge_hud_matrix_source_count; ++i) {
        BridgeHudMatrixSource *entry = &bridge_hud_matrix_sources[i];
        if (entry->matrix == matrix && entry->owner == owner && entry->group == group) {
            entry->ownerVtable = ownerVtable;
            return;
        }
    }
    unsigned slot;
    if (bridge_hud_matrix_source_count < BRIDGE_HUD_MATRIX_CACHE_SIZE)
        slot = bridge_hud_matrix_source_count++;
    else
        slot = bridge_hud_matrix_source_replace++ % BRIDGE_HUD_MATRIX_CACHE_SIZE;
    bridge_hud_matrix_sources[slot].matrix = matrix;
    bridge_hud_matrix_sources[slot].owner = owner;
    bridge_hud_matrix_sources[slot].ownerVtable = ownerVtable;
    bridge_hud_matrix_sources[slot].group = group;
}

#if !defined(GIZMO_RENDER_TRACE) && !defined(GIZMO_HUD_CACHE_TRACE)
static void __fastcall BridgeHudPositionCachedListEnqueue(void *context, void *unused,
    const void *list) {
    (void)unused;
    if (g_cfg.hud_position && list) {
        DWORD caller = (DWORD)(uintptr_t)__builtin_return_address(0);
        BridgeHudPositionRememberCachedRoot(list, caller);
    }
    bridge_hud_position_cached_list_original(context, list);
}
#endif

static int BridgeHudPositionFindCachedMatrix(const float *matrix, int first, int count) {
    if (!matrix || first != 0 || count != 1) return BRIDGE_HUD_POSITION_NONE;
    int candidateGroup = BridgeHudPositionHudMainMatrixGroup(matrix, first, count);
    if (candidateGroup == BRIDGE_HUD_POSITION_NONE) return BRIDGE_HUD_POSITION_NONE;
    for (unsigned i = 0; i < bridge_hud_matrix_source_count; ++i) {
        BridgeHudMatrixSource *entry = &bridge_hud_matrix_sources[i];
        if (entry->matrix != matrix || candidateGroup != entry->group)
            continue;
        DWORD observedVtable = 0;
        if (!BridgeHudPositionKnownOwner(entry->owner, &observedVtable) ||
            observedVtable != entry->ownerVtable)
            continue;
        LONG sample = InterlockedIncrement(&bridge_hud_position_cached_matches);
        if (sample <= 32)
            Log("HUD cached matrix reused outside owner scope: sample=%ld group=%s source=%p owner=%p x=%.3f z=%.3f",
                (long)sample,
                entry->group == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                matrix, entry->owner, matrix[12], matrix[14]);
        return entry->group;
    }
    return BRIDGE_HUD_POSITION_NONE;
}
static void __fastcall BridgeHudPositionEnqueueMatrix(void *context, void *unused,
    const float *matrix, int first, int count) {
    (void)unused;
    if (!g_cfg.hud_position) {
        bridge_hud_position_matrix_original(context, matrix, first, count);
        return;
    }
    LONG scope = bridge_hud_position_scope;
#if !defined(GIZMO_RENDER_TRACE) && !defined(GIZMO_HUD_CACHE_TRACE)
    /* The verified cached-list hooks handle LifeMeter and HudInventory on
     * rebuild/replay. Avoid per-matrix atomics, shape checks, and cache scans
     * for the unrelated world-render submissions that dominate this hook. */
    if (scope == BRIDGE_HUD_POSITION_NONE && bridge_hud_cached_replay_installed) {
        bridge_hud_position_matrix_original(context, matrix, first, count);
        return;
    }
#endif
    LONG sample = InterlockedIncrement(&bridge_hud_position_matrices_total);
    if (scope == BRIDGE_HUD_POSITION_NONE)
        InterlockedIncrement(&bridge_hud_position_matrices_unscoped);
    if ((sample & 1023) == 0)
        BridgeHudPositionLogRuntime(NULL, context,
            scope == BRIDGE_HUD_POSITION_LIFE_METER ? "Matrix/LifeMeter" :
            scope == BRIDGE_HUD_POSITION_INVENTORY ? "Matrix/HudInventory" :
            scope == BRIDGE_HUD_POSITION_HUD_MAIN ? "Matrix/HudMain" : "Matrix/unscoped");
    int matrixGroup = scope == BRIDGE_HUD_POSITION_HUD_MAIN
        ? BridgeHudPositionHudMainMatrixGroup(matrix, first, count) : scope;
    if (g_cfg.hud_position && matrixGroup != BRIDGE_HUD_POSITION_NONE &&
        first == 0 && count == 1)
        BridgeHudPositionRememberMatrix(matrix, first, count, matrixGroup, bridge_hud_position_owner);
    if (g_cfg.hud_position && scope == BRIDGE_HUD_POSITION_NONE) {
        matrixGroup = BridgeHudPositionFindCachedMatrix(matrix, first, count);
        if (matrixGroup == BRIDGE_HUD_POSITION_NONE && first == 0 && count == 1) {
            int shapeGroup = BridgeHudPositionHudMainMatrixGroup(matrix, first, count);
            if (shapeGroup != BRIDGE_HUD_POSITION_NONE) {
                LONG sample = InterlockedIncrement(&bridge_hud_position_uncached_shape_candidates);
                if (sample <= 32)
                    Log("HUD unscoped matrix shape candidate: sample=%ld group=%s matrix=%p x=%.3f z=%.3f",
                        (long)sample,
                        shapeGroup == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                        matrix, matrix[12], matrix[14]);
            }
        }
    }
    if (g_cfg.hud_position && scope != BRIDGE_HUD_POSITION_NONE) {
        LONG sample = InterlockedIncrement(&bridge_hud_position_scoped_candidates);
        if ((sample <= 64 || (sample <= 32768 && (sample % 512) == 0)) &&
            BridgeRange(matrix, 16 * sizeof(float), FALSE)) {
            void *owner = bridge_hud_position_owner;
            DWORD vtable = owner && BridgeRange(owner, sizeof(void *), FALSE)
                ? (DWORD)(uintptr_t)*(void **)owner : 0;
            const char *scopeName = scope == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" :
                scope == BRIDGE_HUD_POSITION_INVENTORY ? "HudInventory" : "HudMain";
            Log("HUD matrix candidate: sample=%ld scope=%s thread=%lu owner=%p vtable=%08lX context=%p matrix=%p first=%d count=%d class=%d scale=%.5f,%.5f,%.5f,%.5f translate=%.5f,%.5f,%.5f",
                (long)sample, scopeName, (unsigned long)GetCurrentThreadId(), owner, (unsigned long)vtable,
                context, matrix, first, count, matrixGroup,
                matrix[0], matrix[5], matrix[10], matrix[15], matrix[12], matrix[13], matrix[14]);
        }
    }
    if (g_cfg.hud_position && matrixGroup != BRIDGE_HUD_POSITION_NONE &&
        first == 0 && (count == 1 || count == 3) &&
        bridge_hud_position_width && bridge_hud_position_height &&
        BridgeRange(matrix, (SIZE_T)count * 16 * sizeof(float), FALSE)) {
        float aspect = (float)bridge_hud_position_width / (float)bridge_hud_position_height;
        float factor = aspect / (4.0f / 3.0f);
        if (isfinite(aspect) && factor > 1.001f && isfinite(matrix[12])) {
            float *adjusted = bridge_hud_position_matrix_ring[
                bridge_hud_position_matrix_ring_index++ & (BRIDGE_HUD_POSITION_MATRIX_RING_SIZE - 1)];
            SIZE_T matrixBytes = (SIZE_T)count * 16 * sizeof(float);
            memcpy(adjusted, matrix, matrixBytes);
            float anchor = matrixGroup == BRIDGE_HUD_POSITION_LIFE_METER
                ? bridge_hud_life_anchor_x : bridge_hud_inventory_anchor_x;
            float inward = matrixGroup == BRIDGE_HUD_POSITION_LIFE_METER
                ? bridge_hud_life_inward_factor : bridge_hud_inventory_inward_factor;
            float offset = anchor * (factor - 1.0f) * inward;
            for (int item = 0; item < count; ++item)
                adjusted[item * 16 + 12] += offset;
            InterlockedIncrement(&bridge_hud_position_matrices_adjusted);
            LONG sample = InterlockedIncrement(&bridge_hud_position_logs);
            if (sample <= 12)
                Log("HUD position: owner=%s count=%d aspect=%.6f first_x=%.6f->%.6f group_offset=%.6f",
                    matrixGroup == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                    count, aspect, matrix[12], adjusted[12], offset);
            bridge_hud_position_matrix_original(context, adjusted, first, count);
            return;
        }
    }
    if (scope != BRIDGE_HUD_POSITION_NONE)
        InterlockedIncrement(&bridge_hud_position_matrices_passthrough);
    bridge_hud_position_matrix_original(context, matrix, first, count);
}

static void BridgeInstallHudPosition(const D3DPRESENT_PARAMETERS *actual) {
    if (!actual || !actual->BackBufferWidth || !actual->BackBufferHeight) return;
    float aspect = (float)actual->BackBufferWidth / (float)actual->BackBufferHeight;
    if (!isfinite(aspect)) return;

    void **mainSlot = (void **)(uintptr_t)0x8a0714;      /* HudMain vtable 0x8A06E0, slot 13 */
    void **lifeSlot = (void **)(uintptr_t)0x8a050c;      /* LifeMeter vtable 0x8A04D8, slot 13 */
    void **inventorySlot = (void **)(uintptr_t)0x89f874; /* HudInventory vtable 0x89F840, slot 13 */
    void **matrixSlot = (void **)(uintptr_t)0x8a9f08;    /* renderer context vtable 0x8A9DC0, +0x148 */
    static const BYTE mainCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x83,0xb8,0xb4,0,0,0};
    static const BYTE lifeCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x0f,0xb6,0x88,0xa8,0x01,0};
    static const BYTE inventoryCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x0f,0xb6,0x88,0x94,0x04,0};
    static const BYTE matrixCode[] = {0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8};
    static const BYTE ret8[] = {0xc2,0x08,0x00};
    static const BYTE ret12[] = {0xc2,0x0c,0x00};

    if (!BridgeRange(mainSlot, sizeof(*mainSlot), FALSE) || *mainSlot != (void *)(uintptr_t)0x5d3520 ||
        !BridgeRange((void *)(uintptr_t)0x5d3520, sizeof(mainCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d3520, mainCode, sizeof(mainCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5d3613, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d3613, ret8, sizeof(ret8)) ||
        !BridgeRange(lifeSlot, sizeof(*lifeSlot), FALSE) || *lifeSlot != (void *)(uintptr_t)0x5d1e20 ||
        !BridgeRange(inventorySlot, sizeof(*inventorySlot), FALSE) || *inventorySlot != (void *)(uintptr_t)0x5c7880 ||
        !BridgeRange(matrixSlot, sizeof(*matrixSlot), FALSE) || *matrixSlot != (void *)(uintptr_t)0x6ce150 ||
        !BridgeRange((void *)(uintptr_t)0x5d1e20, sizeof(lifeCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d1e20, lifeCode, sizeof(lifeCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5c7880, sizeof(inventoryCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5c7880, inventoryCode, sizeof(inventoryCode)) ||
        !BridgeRange((void *)(uintptr_t)0x6ce150, sizeof(matrixCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x6ce150, matrixCode, sizeof(matrixCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5d1e6f, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d1e6f, ret8, sizeof(ret8)) ||
        !BridgeRange((void *)(uintptr_t)0x5c78c1, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5c78c1, ret8, sizeof(ret8)) ||
        !BridgeRange((void *)(uintptr_t)0x6ce1a7, sizeof(ret12), FALSE) ||
        memcmp((void *)(uintptr_t)0x6ce1a7, ret12, sizeof(ret12))) {
        Log("HUD position: build signatures differ; left original HUD coordinates unchanged");
        return;
    }

    DWORD mainProtection, lifeProtection, inventoryProtection, matrixProtection, unused;
    if (!VirtualProtect(mainSlot, sizeof(*mainSlot), PAGE_READWRITE, &mainProtection)) return;
    if (!VirtualProtect(lifeSlot, sizeof(*lifeSlot), PAGE_READWRITE, &lifeProtection)) {
        VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);
        return;
    }
    if (!VirtualProtect(inventorySlot, sizeof(*inventorySlot), PAGE_READWRITE, &inventoryProtection)) {
        VirtualProtect(lifeSlot, sizeof(*lifeSlot), lifeProtection, &unused);
        VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);
        return;
    }
    if (!VirtualProtect(matrixSlot, sizeof(*matrixSlot), PAGE_READWRITE, &matrixProtection)) {
        VirtualProtect(inventorySlot, sizeof(*inventorySlot), inventoryProtection, &unused);
        VirtualProtect(lifeSlot, sizeof(*lifeSlot), lifeProtection, &unused);
        VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);
        return;
    }

    bridge_hud_position_main_original = (BridgeHudPositionRenderFn)*mainSlot;
    bridge_hud_position_life_original = (BridgeHudPositionRenderFn)*lifeSlot;
    bridge_hud_position_inventory_original = (BridgeHudPositionRenderFn)*inventorySlot;
    bridge_hud_position_matrix_original = (BridgeHudPositionMatrixFn)*matrixSlot;
    bridge_hud_position_width = actual->BackBufferWidth;
    bridge_hud_position_height = actual->BackBufferHeight;
    InterlockedExchangePointer((PVOID volatile *)mainSlot, (PVOID)BridgeHudPositionMain);
    InterlockedExchangePointer((PVOID volatile *)lifeSlot, (PVOID)BridgeHudPositionLifeMeter);
    InterlockedExchangePointer((PVOID volatile *)inventorySlot, (PVOID)BridgeHudPositionInventory);
    InterlockedExchangePointer((PVOID volatile *)matrixSlot, (PVOID)BridgeHudPositionEnqueueMatrix);
    VirtualProtect(matrixSlot, sizeof(*matrixSlot), matrixProtection, &unused);
    VirtualProtect(inventorySlot, sizeof(*inventorySlot), inventoryProtection, &unused);
    VirtualProtect(lifeSlot, sizeof(*lifeSlot), lifeProtection, &unused);
    VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);

    if (g_cfg.hud_position && aspect > (4.0f / 3.0f) + 0.001f)
        Log("HUD position: widescreen corner placement enabled; guarded HudMain, LifeMeter, and HudInventory matrices; aspect %.6f, translation-only group factor %.6f, persistent matrix ring=%u",
            aspect, fmaxf(1.0f, aspect / (4.0f / 3.0f)), BRIDGE_HUD_POSITION_MATRIX_RING_SIZE);
    else
        Log("HUD position: original coordinates selected; LifeMeter refresh hook active at aspect %.6f", aspect);
#if !defined(GIZMO_RENDER_TRACE) && !defined(GIZMO_HUD_CACHE_TRACE)
    BridgeInstallHudCachedReplayPosition();
#endif
}

static BOOL BridgeHudWriteResult(const WCHAR *directory, DWORD processId,
                                 const WCHAR *id, const char *status) {
    WCHAR leaf[MAX_PATH], temporary[MAX_PATH], result[MAX_PATH];
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-hud-refresh-%lu-%ls.result",
                           (unsigned long)processId, id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, result, MAX_PATH)) return FALSE;
    count = _snwprintf(leaf, MAX_PATH, L"gizmo86-hud-refresh-%lu-%ls.result.tmp",
                       (unsigned long)processId, id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH)) return FALSE;
    char body[96];
    int length = _snprintf(body, sizeof(body), BRIDGE_HUD_REFRESH_HEADER "%ls\n%s\n", id, status);
    if (length < 0 || (SIZE_T)length >= sizeof(body)) return FALSE;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)length, &written, NULL) &&
              written == (DWORD)length && FlushFileBuffers(file);
    CloseHandle(file);
    if (!ok || !MoveFileExW(temporary, result, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(temporary);
        return FALSE;
    }
    return TRUE;
}

static void BridgeProcessLiveHudRefreshRequest(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_hud_refresh_last_poll) < 250) return;
    bridge_hud_refresh_last_poll = now;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return;
    WCHAR directory[MAX_PATH], pattern[MAX_PATH], prefix[80], wildcard[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int count = _snwprintf(prefix, 80, L"gizmo86-hud-refresh-%lu-", (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= 80) return;
    count = _snwprintf(wildcard, MAX_PATH, L"%ls*.request", prefix);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, wildcard, pattern, MAX_PATH)) return;

    WIN32_FIND_DATAW found;
    HANDLE search = FindFirstFileW(pattern, &found);
    if (search == INVALID_HANDLE_VALUE) return;
    FindClose(search);
    SIZE_T prefixLength = wcslen(prefix), nameLength = wcslen(found.cFileName);
    if (nameLength != prefixLength + 32 + 8 || wcsncmp(found.cFileName, prefix, prefixLength) != 0) return;
    WCHAR id[33];
    memcpy(id, found.cFileName + prefixLength, 32 * sizeof(WCHAR)); id[32] = L'\0';
    if (!BridgeLiveIdIsHex(id) || wcscmp(found.cFileName + prefixLength + 32, L".request") != 0) return;

    WCHAR pending[MAX_PATH], workingLeaf[MAX_PATH], working[MAX_PATH];
    if (!BridgeLiveJoinPath(directory, found.cFileName, pending, MAX_PATH)) return;
    count = _snwprintf(workingLeaf, MAX_PATH, L"gizmo86-hud-refresh-%lu-%ls.processing",
                       (unsigned long)GetCurrentProcessId(), id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, workingLeaf, working, MAX_PATH) ||
        !MoveFileW(pending, working)) return;

    char body[64]; DWORD bytesRead = 0;
    HANDLE file = CreateFileW(working, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    BOOL readOk = file != INVALID_HANDLE_VALUE && ReadFile(file, body, sizeof(body) - 1, &bytesRead, NULL);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    if (readOk) body[bytesRead] = '\0';

    BOOL valid = readOk && bytesRead == 12 + 32 + 1 &&
        !memcmp(body, BRIDGE_HUD_REFRESH_HEADER, 12) && body[44] == '\n' && body[45] == '\0';
    if (valid) {
        for (unsigned index = 0; index < 32; ++index) {
            int digit = BridgeLiveHexDigit(body[12 + index]);
            if (digit < 0) { valid = FALSE; break; }
            WCHAR expected = id[index];
            char actual = body[12 + index];
            if (expected >= L'A' && expected <= L'F') expected = (WCHAR)(expected - L'A' + L'a');
            if (actual >= 'A' && actual <= 'F') actual = (char)(actual - 'A' + 'a');
            if ((WCHAR)actual != expected) { valid = FALSE; break; }
        }
    }

    const char *status = "REJECTED";
    if (valid && BridgeRange(base + 0x51062C, 8, FALSE) &&
        *(DWORD *)(base + 0x51062C) == 0x2C && *(DWORD *)(base + 0x510630) == 0x2C) {
        void *owner = InterlockedCompareExchangePointer(&bridge_hud_life_owner, NULL, NULL);
        if (!owner) status = "NO_LIFEMETER";
        else if (BridgeRange(owner, 0x610, TRUE) && *(void **)owner == (void *)(uintptr_t)0x8a04d8) {
            void **vtable = *(void ***)owner;
            static const BYTE updateCode[] = {0x55,0x8b,0xec,0x81,0xec,0x3c,0x01,0x00,0x00,0x89,0x8d,0x54,0xff,0xff,0xff,0x8b};
            static const BYTE returnCode = 0xc3;
            void *update = (void *)(uintptr_t)0x5d03d0;
            if (BridgeRange(vtable + 67, sizeof(void *), FALSE) && vtable[67] == update &&
                BridgeRange(update, sizeof(updateCode), FALSE) && !memcmp(update, updateCode, sizeof(updateCode)) &&
                BridgeRange((void *)(uintptr_t)0x5d124f, sizeof(returnCode), FALSE) &&
                *(BYTE *)(uintptr_t)0x5d124f == returnCode) {
                DWORD *providerSlot = (DWORD *)(base + 0x512c98);
                if (!BridgeRange(providerSlot, sizeof(*providerSlot), FALSE) || !*providerSlot ||
                    !BridgeRange((void *)(uintptr_t)*providerSlot, sizeof(void *), FALSE)) {
                    BridgeHudLogDiagnosticState("provider_missing", owner);
                    status = "NO_PROVIDER";
                    Log("HUD amount refresh: skipped LifeMeter slot 67 because its live provider is null or unreadable");
                } else {
                    BridgeHudLogDiagnosticState("before_verified_refresh", owner);
                    ((BridgeHudRefreshFn)update)(owner);
                    BridgeHudLogDiagnosticState("after_verified_refresh", owner);
                    status = "REFRESHED";
                    Log("HUD amount refresh: invoked verified LifeMeter update slot 67 on the game thread");
                }
            }
        }
    }
    if (!strcmp(status, "REJECTED")) Log("HUD amount refresh request rejected by build, state, or LifeMeter validation");
    BridgeHudWriteResult(directory, GetCurrentProcessId(), id, status);
    DeleteFileW(working);
}
