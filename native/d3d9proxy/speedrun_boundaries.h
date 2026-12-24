/* Read-only timing observations for the fingerprinted retail PC helper.
 * All observations use the same QPC clock as the desktop sampler. */
static DWORD bridge_timing_world;
static const BYTE *bridge_timing_world_instance;
static DWORD bridge_timing_destination;
static DWORD bridge_timing_player_world;
static LONG bridge_timing_request;
static int bridge_timing_owner_phase = -1;
static BOOL bridge_timing_moved;
static float bridge_timing_initial_x, bridge_timing_initial_y;
static DWORD bridge_timing_camera = MAXDWORD;
static BOOL bridge_timing_jump_down;
static unsigned bridge_timing_jump_samples;

enum { TIMING_LOAD = 1, TIMING_PHASE, TIMING_WORLD, TIMING_CLEARED, TIMING_PLAYER,
    TIMING_MOVEMENT, TIMING_CAMERA, TIMING_JUMP_REQUEST, TIMING_WORLD_COMMIT };
#define BRIDGE_TIMING_CAPACITY 128
typedef struct {
    volatile LONG sequence;
    DWORD kind;
    LONGLONG qpc;
    DWORD world, detail;
    LONG request;
    DWORD reserved;
} BridgeTimingEvent;
_Static_assert(sizeof(BridgeTimingEvent) == 32, "speedrun event layout");
static HANDLE bridge_timing_mapping;
static BridgeTimingEvent *bridge_timing_events;
static LONG bridge_timing_sequence;

static void BridgeTimingLogAt(DWORD kind, const char *event, DWORD world, DWORD detail, LONGLONG stamp) {
    LARGE_INTEGER frequency;
    if (!QueryPerformanceFrequency(&frequency)) return;
    if (!bridge_timing_mapping) {
        WCHAR name[96];
        _snwprintf(name, 96, L"Local\\Gizmo86-Pitfall-Timing-v2-%lu", (unsigned long)GetCurrentProcessId());
        bridge_timing_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
            0, sizeof(BridgeTimingEvent) * BRIDGE_TIMING_CAPACITY, name);
        if (bridge_timing_mapping)
            bridge_timing_events = MapViewOfFile(bridge_timing_mapping, FILE_MAP_WRITE, 0, 0, 0);
    }
    if (bridge_timing_events) {
        LONG sequence = ++bridge_timing_sequence;
        BridgeTimingEvent *slot = &bridge_timing_events[(sequence - 1) % BRIDGE_TIMING_CAPACITY];
        InterlockedExchange(&slot->sequence, 0);
        slot->kind = kind;
        slot->qpc = stamp;
        slot->world = world;
        slot->detail = detail;
        slot->request = bridge_timing_request;
        InterlockedExchange(&slot->sequence, sequence);
    }
    Log("speedrun boundary: event=%s request=%ld qpc=%lld frequency=%lld world=%08lX detail=%08lX",
        event, (long)bridge_timing_request, (long long)stamp,
        (long long)frequency.QuadPart, (unsigned long)world, (unsigned long)detail);
}

static void BridgeTimingLog(DWORD kind, const char *event, DWORD world, DWORD detail) {
    LARGE_INTEGER stamp;
    if (QueryPerformanceCounter(&stamp))
        BridgeTimingLogAt(kind, event, world, detail, stamp.QuadPart);
}

static DWORD BridgeTimingReadWorld(const void *owner, const BYTE **instance) {
    *instance = NULL;
    const BYTE *bytes = owner;
    if ((uintptr_t)bytes != 0x917028 || !BridgeRange(bytes, 0x64, FALSE)) return 0;
    DWORD key = *(const DWORD *)(bytes + 0x60);
    void *const *controller = *(void *const *const *)(bytes + 4);
    if (!key || !BridgeRange(controller, sizeof(*controller), FALSE)) return 0;
    const BYTE *world = *controller;
    if (!BridgeRange(world, 0x10, FALSE) || *(const DWORD *)world != 0x8A5D08 ||
        *(const DWORD *)(world + 0x0c) != key) return 0;
    *instance = world;
    return key;
}

static void BridgeTimingSetWorld(DWORD key, const BYTE *instance) {
    bridge_timing_world = key;
    bridge_timing_world_instance = instance;
    bridge_timing_player_world = 0;
    bridge_timing_camera = MAXDWORD;
    if (key && key == bridge_timing_destination) bridge_timing_destination = 0;
}

/* 0x509326 loads the controller into ECX and stores the resource pointer in
 * EAX into controller[0]. This pass-through preserves that store exactly. */
static void BridgeTimingCommitStore(const BYTE *volatile *controller, const BYTE *world)
    __asm__("BridgeTimingCommitStore") __attribute__((cdecl, used, noinline));
static void BridgeTimingCommitStore(const BYTE *volatile *controller, const BYTE *world) {
    const BYTE *owner = (const BYTE *)(uintptr_t)0x917028;
    DWORD key = 0;
    if (BridgeRange(owner, 0x64, FALSE) &&
        *(const void *const *)(owner + 4) == controller &&
        BridgeRange(world, 0x10, FALSE) && *(const DWORD *)world == 0x8A5D08) {
        key = *(const DWORD *)(world + 0x0c);
        if (key != *(const DWORD *)(owner + 0x60) ||
            (key == bridge_timing_world && world == bridge_timing_world_instance)) key = 0;
    }
    LARGE_INTEGER before, after;
    BOOL timed = key && QueryPerformanceCounter(&before);
    *controller = world;
    if (!timed || !QueryPerformanceCounter(&after) || after.QuadPart < before.QuadPart) return;
    LONGLONG span = after.QuadPart - before.QuadPart;
    if (span > MAXDWORD) return;
    BridgeTimingSetWorld(key, world);
    BridgeTimingLogAt(TIMING_WORLD_COMMIT, "world-commit", key, (DWORD)span, after.QuadPart);
}

static void __attribute__((naked)) BridgeTimingCommitThunk(void) {
    __asm__ volatile(
        "movl -0x20(%ebp), %ecx\n\t"
        "pushfl\n\t"
        "pushal\n\t"
        "pushl %eax\n\t"
        "pushl %ecx\n\t"
        "call BridgeTimingCommitStore\n\t"
        "addl $8, %esp\n\t"
        "popal\n\t"
        "popfl\n\t"
        "retl");
}

static void BridgeInstallTimingCommitObservation(void) {
    if (!g_cfg.frame_counter || (uintptr_t)GetModuleHandleW(NULL) != 0x400000) return;
    BYTE *site = (BYTE *)(uintptr_t)0x509326;
    static const BYTE signature[] = {
        0xe8,0xfa,0x7d,0x11,0x00, 0x8b,0x4d,0xe0,0x89,0x01, 0x8b,0x55,0xe0,0x8b,0x42,0x04
    };
    if (!BridgeRange(site - 5, sizeof(signature), FALSE) ||
        memcmp(site - 5, signature, sizeof(signature)) != 0) {
        Log("speedrun world commit observer skipped: registration signature differs");
        return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(site, 5, PAGE_EXECUTE_READWRITE, &protection)) return;
    DWORD relative = (DWORD)((uintptr_t)BridgeTimingCommitThunk - (uintptr_t)(site + 5));
    site[0] = 0xe8;
    memcpy(site + 1, &relative, sizeof(relative));
    FlushInstructionCache(GetCurrentProcess(), site, 5);
    BOOL restored = VirtualProtect(site, 5, protection, &unused);
    Log("speedrun world commit observer installed at 0x509326; protectionRestored=%d", restored ? 1 : 0);
}

static void BridgeTimingObserveLoad(void *owner, DWORD destination) {
    if (!g_cfg.frame_counter || (uintptr_t)owner != 0x917028 || !destination) return;
    ++bridge_timing_request;
    bridge_timing_destination = destination;
    bridge_timing_player_world = 0;
    const BYTE *instance;
    BridgeTimingLog(TIMING_LOAD, "load-start", BridgeTimingReadWorld(owner, &instance), destination);
}

static DWORD BridgeTimingObserveWorld(const void *owner) {
    if (!g_cfg.frame_counter || (uintptr_t)owner != 0x917028 ||
        !BridgeRange(owner, 0x64, FALSE)) return 0;
    int phase = ((const BYTE *)owner)[0x5c];
    if (phase != bridge_timing_owner_phase) {
        bridge_timing_owner_phase = phase;
        BridgeTimingLog(TIMING_PHASE, "owner-phase", bridge_timing_world, (DWORD)phase);
    }
    const BYTE *instance;
    DWORD world = BridgeTimingReadWorld(owner, &instance);
    if (world != bridge_timing_world || instance != bridge_timing_world_instance) {
        DWORD previous = bridge_timing_world;
        BridgeTimingSetWorld(world, instance);
        if (world) {
            BridgeTimingLog(TIMING_WORLD, "world-active", world, previous);
        } else {
            BridgeTimingLog(TIMING_CLEARED, "world-cleared", previous, 0);
        }
    }
    if (world) {
        const BYTE *manager = *(const BYTE *const *)(uintptr_t)0x90f0ac;
        if (BridgeRange(manager, 0x6410, FALSE) && *(const DWORD *)manager == 0x873658) {
            BOOL override = manager[0x5d84] != 0;
            const void *active = *(void *const *)(manager + (override ? 0x5e1c : 0x5d70));
            const void *follow = *(void *const *)(manager + 0x640c);
            DWORD camera = (active && active == follow ? 1u : 0u) |
                (manager[0x62d9] ? 2u : 0u) | (override ? 4u : 0u);
            if (camera != bridge_timing_camera) {
                bridge_timing_camera = camera;
                BridgeTimingLog(TIMING_CAMERA, "camera-state", world, camera);
            }
        }
    }
    return world;
}

static void BridgeTimingObservePlayerTick(const BYTE *actor) {
    if (!g_cfg.frame_counter) return;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base) ||
        *(BYTE *const *)(base + 0x517034) != actor || !BridgeRange(actor, 0xbb8, FALSE)) return;
    const BYTE *world = *(const BYTE *const *)(actor + 0x0c);
    if (!BridgeRange(world, 0x10, FALSE) || *(const DWORD *)world != 0x8A5D08) return;
    DWORD key = *(const DWORD *)(world + 0x0c);
    BOOL jumpDown = *(const DWORD *)(actor + 0xbb4) != 0;
    if (key && key == bridge_timing_player_world && world == bridge_timing_world_instance) {
        if (jumpDown && !bridge_timing_jump_down && bridge_timing_jump_samples < 4) {
            ++bridge_timing_jump_samples;
            BridgeTimingLog(TIMING_JUMP_REQUEST, "jump-request-edge", key,
                (DWORD)(unsigned short)*(const short *)(actor + 0x3dc));
        }
        bridge_timing_jump_down = jumpDown;
        if (bridge_timing_moved) return;
        const float *position = (const float *)(actor + 0x320);
        float x = position[0] - bridge_timing_initial_x, y = position[1] - bridge_timing_initial_y;
        if (isfinite(x) && isfinite(y) && x*x + y*y >= 0.0625f) {
            bridge_timing_moved = TRUE;
            BridgeTimingLog(TIMING_MOVEMENT, "first-xy-movement", key, 0);
        }
        return;
    }
    if (!key ||
        (bridge_timing_destination && key != bridge_timing_destination) ||
        key != BridgeTimingObserveWorld(base + 0x517028) || world != bridge_timing_world_instance) return;
    if (bridge_timing_destination) return;
    bridge_timing_player_world = key;
    const float *position = (const float *)(actor + 0x320);
    bridge_timing_initial_x = position[0];
    bridge_timing_initial_y = position[1];
    bridge_timing_moved = FALSE;
    bridge_timing_jump_down = jumpDown;
    bridge_timing_jump_samples = 0;
    BridgeTimingLog(TIMING_PLAYER, "first-player-update", key, (DWORD)(unsigned short)*(const short *)(actor + 0x3dc));
}
