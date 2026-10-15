/* Bounded read-only trace for cached LifeMeter and HudInventory command lists.
 * Compile with GIZMO_HUD_CACHE_TRACE and GIZMO_RENDER_TRACE. Every hook forwards
 * unchanged; list replay and matrix samples have fixed caps for one capture.
 */
#define BRIDGE_HUD_CACHE_LIST_LIMIT 64
#define BRIDGE_HUD_CACHE_REPLAY_DEPTH 8
#define BRIDGE_HUD_CACHE_MATRIX_LIMIT 128

typedef void (__thiscall *BridgeHudCacheEnqueueFn)(void *, const void *);
typedef void (__thiscall *BridgeHudCacheOpcodeFn)(void *, const BYTE *);
typedef void (__fastcall *BridgeHudCacheDispatchFn)(void *, void *, const BYTE *);

typedef struct BridgeHudCacheListRecord {
    volatile LONG ready;
    const void *list;
    const void *stream;
    void *owner;
    DWORD caller;
    DWORD ownerVtable;
    int group;
    BYTE flagA, flagB;
    volatile LONG submissions;
    volatile LONG replays;
} BridgeHudCacheListRecord;

typedef struct BridgeHudCacheReplayFrame {
    const void *stream;
    int recordIndex;
    DWORD depth;
} BridgeHudCacheReplayFrame;

typedef struct BridgeHudCacheReplayState {
    void *renderer;
    unsigned count;
    BridgeHudCacheReplayFrame frames[BRIDGE_HUD_CACHE_REPLAY_DEPTH];
} BridgeHudCacheReplayState;

typedef struct BridgeHudCacheMatrixObservation {
    const BYTE *command;
    const void *stream;
    const float *matrix;
    float scaleX, scaleY, scaleZ, x, z;
    BYTE first, count;
    LONG samples;
} BridgeHudCacheMatrixObservation;

static BridgeHudCacheEnqueueFn bridge_hud_cache_enqueue_original;
static BridgeHudCacheOpcodeFn bridge_hud_cache_opcode6_original;
static BridgeHudCacheDispatchFn bridge_hud_cache_opcode12_original;
static BridgeHudCacheListRecord bridge_hud_cache_lists[BRIDGE_HUD_CACHE_LIST_LIMIT];
static LONG bridge_hud_cache_list_lock;
static LONG bridge_hud_cache_list_used;
static BridgeHudCacheReplayState bridge_hud_cache_replays[4];
static BridgeHudCacheMatrixObservation bridge_hud_cache_matrices[BRIDGE_HUD_CACHE_MATRIX_LIMIT];
static unsigned bridge_hud_cache_matrix_used;
static volatile LONG bridge_hud_cache_install_state;
static volatile LONG bridge_hud_cache_unmatched_overflow_logs;
static volatile LONG bridge_hud_cache_pop_logs;
static volatile LONG bridge_hud_cache_matrix_change_logs;

static const char *BridgeHudCacheGroupName(int group) {
    return group == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" :
        group == BRIDGE_HUD_POSITION_INVENTORY ? "HudInventory" : "unknown";
}

static int BridgeHudCacheClassifyCaller(DWORD caller) {
    if (bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER)
        return BRIDGE_HUD_POSITION_LIFE_METER;
    if (bridge_hud_position_scope == BRIDGE_HUD_POSITION_INVENTORY)
        return BRIDGE_HUD_POSITION_INVENTORY;

    /* Return addresses of the cached-list submission sites established from the
     * fingerprinted executable's LifeMeter and HudInventory render paths. */
    if (caller >= 0x5d1e50 && caller <= 0x5d1e65)
        return BRIDGE_HUD_POSITION_LIFE_METER;
    if (caller >= 0x5c78a0 && caller <= 0x5c78c0)
        return BRIDGE_HUD_POSITION_INVENTORY;
    return BRIDGE_HUD_POSITION_NONE;
}

static void BridgeHudCacheReadFlags(void *owner, int group, BYTE *flagA, BYTE *flagB) {
    *flagA = *flagB = 0xff;
    if (!owner) return;
    BYTE *first = (BYTE *)owner + (group == BRIDGE_HUD_POSITION_LIFE_METER ? 0x1a8 : 0x494);
    BYTE *second = (BYTE *)owner + (group == BRIDGE_HUD_POSITION_LIFE_METER ? 0x1aa : 0x495);
    if (BridgeRange(first, 1, FALSE)) *flagA = *first;
    if (BridgeRange(second, 1, FALSE)) *flagB = *second;
}

static int BridgeHudCacheFindList(const void *stream) {
    LONG used = InterlockedCompareExchange(&bridge_hud_cache_list_used, 0, 0);
    for (LONG i = 0; i < used; ++i) {
        BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[i];
        if (InterlockedCompareExchange(&record->ready, 0, 0) &&
            record->stream == stream)
            return (int)i;
    }
    return -1;
}

static int BridgeHudCacheRememberList(const void *list, const void *stream, void *owner,
    DWORD caller, DWORD vtable, int group, BYTE flagA, BYTE flagB, BOOL *isNew, BOOL *flagsChanged) {
    int result = -1;
    *isNew = FALSE;
    *flagsChanged = FALSE;
    while (InterlockedCompareExchange(&bridge_hud_cache_list_lock, 1, 0) != 0)
        SwitchToThread();

    LONG used = bridge_hud_cache_list_used;
    for (LONG i = 0; i < used; ++i) {
        BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[i];
        if (record->ready && record->stream == stream &&
            record->group == group && record->owner == owner) {
            result = (int)i;
            if (record->flagA != flagA || record->flagB != flagB) {
                record->flagA = flagA;
                record->flagB = flagB;
                *flagsChanged = TRUE;
            }
            InterlockedIncrement(&record->submissions);
            break;
        }
    }

    if (result < 0 && used < BRIDGE_HUD_CACHE_LIST_LIMIT) {
        BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[used];
        record->list = list;
        record->stream = stream;
        record->owner = owner;
        record->caller = caller;
        record->ownerVtable = vtable;
        record->group = group;
        record->flagA = flagA;
        record->flagB = flagB;
        record->submissions = 1;
        record->replays = 0;
        MemoryBarrier();
        InterlockedExchange(&record->ready, 1);
        InterlockedExchange(&bridge_hud_cache_list_used, used + 1);
        result = (int)used;
        *isNew = TRUE;
    }

    InterlockedExchange(&bridge_hud_cache_list_lock, 0);
    return result;
}

static void __fastcall BridgeHudCacheEnqueue(void *context, void *unused, const void *list) {
    (void)unused;
    if (list && BridgeRange(list, 0x20, FALSE)) {
        const void *stream = *(const void *const *)((const BYTE *)list + 0x1c);
        uintptr_t callerValue = (uintptr_t)__builtin_return_address(0);
        DWORD caller = (DWORD)callerValue;
        int group = BridgeHudCacheClassifyCaller(caller);
        if (stream && group != BRIDGE_HUD_POSITION_NONE &&
            BridgeRange(stream, 8, FALSE)) {
            void *owner = bridge_hud_position_owner;
            DWORD vtable = owner && BridgeRange(owner, sizeof(void *), FALSE)
                ? (DWORD)(uintptr_t)*(void **)owner : 0;
            BYTE flagA, flagB;
            BridgeHudCacheReadFlags(owner, group, &flagA, &flagB);
            BOOL isNew, flagsChanged;
            int index = BridgeHudCacheRememberList(list, stream, owner, caller, vtable,
                group, flagA, flagB, &isNew, &flagsChanged);
            if (index >= 0) {
                BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[index];
                LONG submissions = InterlockedCompareExchange(&record->submissions, 0, 0);
                if (isNew || flagsChanged || submissions == 1 || (submissions % 1200) == 0) {
                    Log("HUD cache enqueue: group=%s owner=%p vtable=%08lx scope=%d caller=%08lx list=%p stream=%p flags=%02x/%02x submissions=%ld new=%d changed=%d",
                        BridgeHudCacheGroupName(group), owner, (unsigned long)vtable,
                        bridge_hud_position_scope, (unsigned long)caller, list, stream,
                        flagA, flagB, (long)submissions, isNew ? 1 : 0, flagsChanged ? 1 : 0);
                }
            }
        } else if (stream && group == BRIDGE_HUD_POSITION_NONE &&
            InterlockedIncrement(&bridge_hud_cache_unmatched_overflow_logs) <= 8) {
            Log("HUD cache enqueue: unclassified caller=%08lx scope=%d list=%p stream=%p",
                (unsigned long)caller, bridge_hud_position_scope, list, stream);
        }
    }
    bridge_hud_cache_enqueue_original(context, list);
}

static BridgeHudCacheReplayState *BridgeHudCacheReplayFor(void *renderer, BOOL create) {
    BridgeHudCacheReplayState *empty = NULL;
    for (unsigned i = 0; i < sizeof(bridge_hud_cache_replays) / sizeof(bridge_hud_cache_replays[0]); ++i) {
        BridgeHudCacheReplayState *state = &bridge_hud_cache_replays[i];
        if (state->renderer == renderer) return state;
        if (!state->renderer && !empty) empty = state;
    }
    if (create && empty) {
        empty->renderer = renderer;
        empty->count = 0;
        return empty;
    }
    return NULL;
}

static void BridgeHudCachePruneReplay(BridgeHudCacheReplayState *state, DWORD depth) {
    if (!state) return;
    while (state->count && depth < state->frames[state->count - 1].depth) {
        BridgeHudCacheReplayFrame frame = state->frames[--state->count];
        LONG sample = InterlockedIncrement(&bridge_hud_cache_pop_logs);
        if (sample <= 16)
            Log("HUD cache replay returned: renderer=%p stream=%p owner=%s depth=%lu",
                state->renderer, frame.stream,
                BridgeHudCacheGroupName(bridge_hud_cache_lists[frame.recordIndex].group),
                (unsigned long)depth);
    }
}

static void __fastcall BridgeHudCacheOpcode6(void *renderer, void *unused, const BYTE *command) {
    (void)unused;
    DWORD beforeDepth = 0, afterDepth = 0;
    const void *beforeCursor = NULL, *afterCursor = NULL;
    BOOL depthReadable = BridgeRange((BYTE *)renderer + 0xf44, sizeof(DWORD), FALSE);
    BOOL cursorReadable = BridgeRange((BYTE *)renderer + 0xf18, sizeof(void *), FALSE);
    if (depthReadable) beforeDepth = *(DWORD *)((BYTE *)renderer + 0xf44);
    if (cursorReadable) beforeCursor = *(const void **)((BYTE *)renderer + 0xf18);
    BridgeHudCacheReplayState *state = BridgeHudCacheReplayFor(renderer, FALSE);
    BridgeHudCachePruneReplay(state, beforeDepth);

    const void *stream = NULL;
    int recordIndex = -1;
    if (BridgeRange(command, 8, FALSE)) {
        stream = *(const void *const *)(command + 4);
        if (stream && BridgeRange(stream, 8, FALSE))
            recordIndex = BridgeHudCacheFindList(stream);
    }

    bridge_hud_cache_opcode6_original(renderer, command);
    if (cursorReadable) afterCursor = *(const void **)((BYTE *)renderer + 0xf18);
    if (recordIndex < 0 || !depthReadable) return;

    afterDepth = *(DWORD *)((BYTE *)renderer + 0xf44);
    if (afterDepth <= beforeDepth) return;

    state = BridgeHudCacheReplayFor(renderer, TRUE);
    if (!state || state->count >= BRIDGE_HUD_CACHE_REPLAY_DEPTH) {
        Log("HUD cache replay stack full: renderer=%p stream=%p before=%lu after=%lu",
            renderer, stream, (unsigned long)beforeDepth, (unsigned long)afterDepth);
        return;
    }

    BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[recordIndex];
    LONG replay = InterlockedIncrement(&record->replays);
    state->frames[state->count].stream = stream;
    state->frames[state->count].recordIndex = recordIndex;
    state->frames[state->count].depth = afterDepth;
    ++state->count;

    if (replay <= 12 || (replay % 600) == 0)
        Log("HUD cache replay: group=%s renderer=%p stream=%p command=%p cursor=%p->%p depth=%lu->%lu replay=%ld",
            BridgeHudCacheGroupName(record->group), renderer, stream, command,
            beforeCursor, afterCursor, (unsigned long)beforeDepth,
            (unsigned long)afterDepth, (long)replay);
}

static void BridgeHudCacheObserveMatrix(void *renderer, const BYTE *command,
    BridgeHudCacheReplayFrame *frame, DWORD depth) {
    if (!BridgeRange(command, 8, FALSE)) return;
    BYTE first = command[1], count = command[2];
    const float *matrix = *(const float *const *)(command + 4);
    if (!matrix || !count || count > 16 || !BridgeRange(matrix, 16 * sizeof(float), FALSE))
        return;

    float scaleX = matrix[0], scaleY = matrix[5], scaleZ = matrix[10];
    float x = matrix[12], z = matrix[14];
    const char *shape = "other";
    int group = BRIDGE_HUD_POSITION_NONE;
    if (count == 1) {
        group = BridgeHudPositionHudMainMatrixGroup(matrix, first, count);
        if (group == BRIDGE_HUD_POSITION_LIFE_METER) shape = "life-shape";
        else if (group == BRIDGE_HUD_POSITION_INVENTORY) shape = "inventory-shape";
    }

    BridgeHudCacheMatrixObservation *observation = NULL;
    BOOL changed = FALSE, isNew = FALSE;
    for (unsigned i = 0; i < bridge_hud_cache_matrix_used; ++i) {
        BridgeHudCacheMatrixObservation *candidate = &bridge_hud_cache_matrices[i];
        if (candidate->command == command && candidate->stream == frame->stream) {
            observation = candidate;
            if (fabsf(candidate->scaleX - scaleX) > 0.001f ||
                fabsf(candidate->scaleY - scaleY) > 0.001f ||
                fabsf(candidate->scaleZ - scaleZ) > 0.001f ||
                fabsf(candidate->x - x) > 0.001f || fabsf(candidate->z - z) > 0.001f) {
                candidate->scaleX = scaleX;
                candidate->scaleY = scaleY;
                candidate->scaleZ = scaleZ;
                candidate->x = x;
                candidate->z = z;
                changed = TRUE;
            }
            ++candidate->samples;
            break;
        }
    }
    if (!observation && bridge_hud_cache_matrix_used < BRIDGE_HUD_CACHE_MATRIX_LIMIT) {
        observation = &bridge_hud_cache_matrices[bridge_hud_cache_matrix_used++];
        observation->command = command;
        observation->stream = frame->stream;
        observation->matrix = matrix;
        observation->first = first;
        observation->count = count;
        observation->scaleX = scaleX;
        observation->scaleY = scaleY;
        observation->scaleZ = scaleZ;
        observation->x = x;
        observation->z = z;
        observation->samples = 1;
        isNew = TRUE;
    }
    if (!observation) return;

    LONG sample = 0;
    if (changed) sample = InterlockedIncrement(&bridge_hud_cache_matrix_change_logs);
    if (isNew || (changed && sample <= 64)) {
        BridgeHudCacheListRecord *record = &bridge_hud_cache_lists[frame->recordIndex];
        Log("HUD cache matrix %s: owner=%s renderer=%p depth=%lu stream=%p command=%p data=%p first=%u count=%u shape=%s scale=%.4f/%.4f/%.4f x=%.4f z=%.4f samples=%ld",
            isNew ? "first" : "changed", BridgeHudCacheGroupName(record->group),
            renderer, (unsigned long)depth, frame->stream, command, matrix,
            (unsigned)first, (unsigned)count, shape, scaleX, scaleY, scaleZ, x, z,
            (long)observation->samples);
    }
}

static void __fastcall BridgeHudCacheOpcode12(void *renderer, void *unused, const BYTE *command) {
    (void)unused;
    if (BridgeRange(command, 1, FALSE) && command[0] == 0x0c) {
        BYTE *depthPointer = (BYTE *)renderer + 0xf44;
        if (BridgeRange(depthPointer, sizeof(DWORD), FALSE)) {
            DWORD depth = *(DWORD *)depthPointer;
            BridgeHudCacheReplayState *state = BridgeHudCacheReplayFor(renderer, FALSE);
            BridgeHudCachePruneReplay(state, depth);
            if (state && state->count && depth >= state->frames[state->count - 1].depth)
                BridgeHudCacheObserveMatrix(renderer, command, &state->frames[state->count - 1], depth);
        }
    }
    bridge_hud_cache_opcode12_original(renderer, unused, command);
}

static BOOL BridgeHudCacheWritable(void **slot, DWORD *protection) {
    return BridgeRange(slot, sizeof(*slot), FALSE) &&
        VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, protection);
}

static void BridgeInstallHudCacheTrace(void) {
    if (!bridge_hud_position_life_original || !bridge_hud_position_inventory_original ||
        !bridge_hud_position_matrix_original) {
        Log("HUD cache trace: HUD owner scopes not installed; diagnostic skipped");
        return;
    }

    void **enqueueSlot = (void **)(uintptr_t)0x8a9e0c; /* context vtable +0x4c */
    void **opcode6Slot = (void **)(uintptr_t)0x8fff98; /* command table opcode 0x06 */
    void **opcode12Slot = (void **)(uintptr_t)0x8fffb0; /* command table opcode 0x0c */
    static const BYTE enqueueCode[] = {0x55,0x8b,0xec,0x83,0xec,0x10,0x89,0x4d,0xf4,0x83,0x7d,0x08,0x00,0x75,0x05,0xe9};
    static const BYTE opcode6Code[] = {0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8,0x8b,0x45,0x08,0x89,0x45,0xfc,0x8b};
    static const BYTE opcode12Code[] = {0x55,0x8b,0xec,0x83,0xec,0x2c,0x89,0x4d,0xd4,0x8b,0x45,0x08,0x89,0x45,0xfc,0x8b};
    void **slots[] = { enqueueSlot, opcode6Slot, opcode12Slot };
    DWORD protections[3] = {0,0,0}, unused = 0;
    unsigned writable = 0;

    if (!BridgeRange(enqueueSlot, sizeof(*enqueueSlot), FALSE) ||
        *enqueueSlot != (void *)(uintptr_t)0x6cdbc0 ||
        !BridgeRange((void *)(uintptr_t)0x6cdbc0, sizeof(enqueueCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x6cdbc0, enqueueCode, sizeof(enqueueCode)) ||
        !BridgeRange(opcode6Slot, sizeof(*opcode6Slot), FALSE) ||
        *opcode6Slot != (void *)(uintptr_t)0x69aef0 ||
        !BridgeRange((void *)(uintptr_t)0x69aef0, sizeof(opcode6Code), FALSE) ||
        memcmp((void *)(uintptr_t)0x69aef0, opcode6Code, sizeof(opcode6Code)) ||
        !BridgeRange(opcode12Slot, sizeof(*opcode12Slot), FALSE) ||
        *opcode12Slot != (void *)BridgeTraceCommand12 ||
        !BridgeRange((void *)(uintptr_t)0x69b290, sizeof(opcode12Code), FALSE) ||
        memcmp((void *)(uintptr_t)0x69b290, opcode12Code, sizeof(opcode12Code))) {
        Log("HUD cache trace: measured list/dispatch signatures differ; no hooks installed");
        return;
    }

    for (writable = 0; writable < 3; ++writable) {
        if (!BridgeHudCacheWritable(slots[writable], &protections[writable])) {
            while (writable > 0) {
                --writable;
                VirtualProtect(slots[writable], sizeof(*slots[writable]), protections[writable], &unused);
            }
            Log("HUD cache trace: could not prepare dispatch cells; no hooks installed");
            return;
        }
    }

    bridge_hud_cache_enqueue_original = (BridgeHudCacheEnqueueFn)*enqueueSlot;
    bridge_hud_cache_opcode6_original = (BridgeHudCacheOpcodeFn)*opcode6Slot;
    bridge_hud_cache_opcode12_original = (BridgeHudCacheDispatchFn)*opcode12Slot;
    InterlockedExchangePointer((PVOID volatile *)enqueueSlot, (PVOID)BridgeHudCacheEnqueue);
    InterlockedExchangePointer((PVOID volatile *)opcode6Slot, (PVOID)BridgeHudCacheOpcode6);
    InterlockedExchangePointer((PVOID volatile *)opcode12Slot, (PVOID)BridgeHudCacheOpcode12);

    for (unsigned i = 0; i < 3; ++i)
        VirtualProtect(slots[i], sizeof(*slots[i]), protections[i], &unused);

    InterlockedExchange(&bridge_hud_cache_install_state, 1);
    Log("HUD cache trace: installed bounded forwarding hooks at context+4c, command 06, and command 0c; max lists=%u replay depth=%u matrix commands=%u",
        BRIDGE_HUD_CACHE_LIST_LIMIT, BRIDGE_HUD_CACHE_REPLAY_DEPTH, BRIDGE_HUD_CACHE_MATRIX_LIMIT);
}
