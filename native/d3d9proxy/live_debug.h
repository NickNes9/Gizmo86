/* Live debug requests, scoped to the selected local game process. */
#ifndef GIZMO86_LIVE_DEBUG_H
#define GIZMO86_LIVE_DEBUG_H

enum { GZ_DEBUG_WIRE, GZ_DEBUG_EFFECTOR, GZ_DEBUG_BOUNDS, GZ_DEBUG_CAMERA, GZ_DEBUG_COUNT };
#define GZ_DEBUG_MAGIC 0x47384432L

typedef struct {
    volatile LONG magic;
    volatile LONG requested[GZ_DEBUG_COUNT];
    volatile LONG state[GZ_DEBUG_COUNT]; /* 0 off, 1 on, 2 waiting for level, -1 refused */
} BridgeLiveDebugState;

static BridgeLiveDebugState *bridge_live_debug;
static HANDLE bridge_live_debug_map;

static void BridgeLiveDebugStart(void) {
    if (bridge_live_debug) return;
    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-LiveDebug-v2-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeLiveDebugState), name);
    if (!map) return;
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        CloseHandle(map);
        return;
    }
    BridgeLiveDebugState *state = (BridgeLiveDebugState *)MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) { CloseHandle(map); return; }
    state->requested[GZ_DEBUG_WIRE] = g_cfg.wireframe_mode;
    state->requested[GZ_DEBUG_EFFECTOR] = g_cfg.effector_debug_draw;
    state->requested[GZ_DEBUG_BOUNDS] = g_cfg.instance_bounds_debug;
    bridge_live_debug = state;
    bridge_live_debug_map = map; /* Kept for the life of the helper. */
    InterlockedExchange(&state->magic, GZ_DEBUG_MAGIC);
    Log("live debug: control channel ready");
}

static void BridgeDebugCameraChanged(BOOL enabled) {
    if (!bridge_live_debug) return;
    InterlockedExchange(&bridge_live_debug->requested[GZ_DEBUG_CAMERA], enabled ? 1 : 0);
    InterlockedExchange(&bridge_live_debug->state[GZ_DEBUG_CAMERA], enabled ? 1 : 0);
}

static LONG BridgeLiveDebugCamera(BOOL enabled) {
    if (!enabled) {
        if (bridge_free_camera_active) BridgeFreeCameraDisable("Gizmo");
        return 0;
    }
    if (!BridgeInstallFreeCameraExperiment()) return -1;
    DWORD world = 0, crc = 0;
    if (!BridgeFreeCameraReadLevel(&world, &crc)) return 2;
    bridge_free_camera_world = world;
    bridge_free_camera_level_crc = crc;
    bridge_free_camera_pose_ready = FALSE;
    bridge_free_camera_last_tick.QuadPart = 0;
    bridge_free_camera_active = TRUE;
    Log("free camera experiment: enabled by Gizmo; level=0x%08lx", (unsigned long)crc);
    return 1;
}

static void BridgeLiveDebugPump(IDirect3DDevice9 *device) {
    BridgeLiveDebugState *state = bridge_live_debug;
    if (!state) return;
    for (int i = 0; i < GZ_DEBUG_COUNT; i++) {
        LONG wanted = state->requested[i];
        LONG actual = state->state[i];
        if ((wanted != 0 && wanted != 1) || wanted == actual || (actual == -1 && wanted == 1)) continue;
        LONG next;
        switch (i) {
            case GZ_DEBUG_WIRE: next = BridgeSetWireframe(device, wanted != 0) ? wanted : -1; break;
            case GZ_DEBUG_EFFECTOR: next = BridgeSetEffectorDebugDraw(wanted != 0) ? wanted : -1; break;
            case GZ_DEBUG_BOUNDS: next = BridgeSetInstanceBounds(device, wanted != 0) ? wanted : -1; break;
            default: next = BridgeLiveDebugCamera(wanted != 0); break;
        }
        if (next != actual) {
            InterlockedExchange(&state->state[i], next);
            Log("live debug: option=%d requested=%ld state=%ld", i, (long)wanted, (long)next);
        }
    }
}

#endif
