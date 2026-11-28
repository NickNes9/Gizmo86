/* Live debug requests, scoped to the selected local game process. */
#ifndef GIZMO86_LIVE_DEBUG_H
#define GIZMO86_LIVE_DEBUG_H

enum { GZ_DEBUG_WIRE, GZ_DEBUG_EFFECTOR, GZ_DEBUG_BOUNDS, GZ_DEBUG_CAMERA, GZ_DEBUG_UFO, GZ_DEBUG_FIRST_PERSON, GZ_DEBUG_MOUSE_LOOK, GZ_DEBUG_COUNT };
#define GZ_DEBUG_MAGIC 0x47384437L

#define GZ_UFO_MANAGER_CELL 0x0090F0ACu
#define GZ_UFO_ACTIVE 0x5D70
#define GZ_UFO_OUTPUT 0x5D7C
#define GZ_UFO_GATE 0x62D8
#define GZ_UFO_CAMERA 0x6410

typedef void (__thiscall *BridgeSelectCameraFn)(void *, void *);
static BYTE *bridge_ufo_manager;
static BYTE *bridge_ufo_camera;
static BYTE *bridge_ufo_previous;
static DWORD bridge_ufo_previous_type, bridge_ufo_world, bridge_ufo_crc;

static void BridgeUfoSelect(BYTE *manager, BYTE *camera) {
    ((BridgeSelectCameraFn)(uintptr_t)0x00647730u)(manager, camera);
}

static BOOL BridgeUfoSupported(void) {
    static const BYTE setter[] = {
        0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x83,0xb8,0x70,0x5d,0,0,0,
        0x74,0x1e,0x8b,0x4d,0xfc,0x8b,0x91,0x70,0x5d,0,0,0x3b,0x55,0x08,0x74,0x10,
        0x6a,0,0x8b,0x45,0xfc,0x8b,0x88,0x70,0x5d,0,0,0xe8,0x8f,0x29,0,0,
        0x83,0x7d,0x08,0,0x74,0x0a,0x6a,1,0x8b,0x4d,0x08,0xe8,0x7f,0x29,0,0,
        0x8b,0x4d,0xfc,0x8b,0x55,0x08,0x89,0x91,0x70,0x5d,0,0,0x8b,0xe5,0x5d,0xc2,4,0
    };
    static const BYTE gateRead[] = {0x0f,0xb6,0x82,0xd8,0x62,0,0,0x85,0xc0,0x74,0x43};
    return (uintptr_t)GetModuleHandleW(NULL) == 0x400000 && BridgeFingerprint() &&
        BridgeRange((void *)0x647730u, sizeof(setter), FALSE) &&
        !memcmp((void *)0x647730u, setter, sizeof(setter)) &&
        BridgeRange((void *)0x46AFF8u, sizeof(gateRead), FALSE) &&
        !memcmp((void *)0x46AFF8u, gateRead, sizeof(gateRead));
}

static LONG BridgeLiveDebugUfo(BOOL enabled) {
    DWORD world = 0, crc = 0;
    if (!enabled && !bridge_ufo_manager) return 0;
    if (enabled && !bridge_ufo_manager && !BridgeUfoSupported()) return -1;
    BOOL ready = BridgeFreeCameraReadLevel(&world, &crc);
    BYTE *manager = BridgeRange((void *)GZ_UFO_MANAGER_CELL, sizeof(void *), FALSE)
        ? *(BYTE **)GZ_UFO_MANAGER_CELL : NULL;
    BOOL valid = manager && BridgeRange(manager, GZ_UFO_CAMERA + sizeof(void *), FALSE) &&
        BridgeRange(manager + GZ_UFO_GATE, 1, TRUE);
    BYTE *ufo = valid ? *(BYTE **)(manager + GZ_UFO_CAMERA) : NULL;
    BYTE *active = valid ? *(BYTE **)(manager + GZ_UFO_ACTIVE) : NULL;

    if (bridge_ufo_manager) {
        BOOL owned = valid && manager == bridge_ufo_manager && ufo == bridge_ufo_camera;
        BOOL sameLevel = ready && world == bridge_ufo_world && crc == bridge_ufo_crc;
        if (enabled && owned && sameLevel && active == ufo && manager[GZ_UFO_GATE] == 1 &&
            !bridge_free_camera_active) return 1;
        BOOL restored = !owned || active != ufo;
        if (owned) {
            manager[GZ_UFO_GATE] = 0;
            if (sameLevel && active == ufo &&
                BridgeRange(bridge_ufo_previous, 0x12C, FALSE) &&
                *(DWORD *)bridge_ufo_previous == bridge_ufo_previous_type) {
                BridgeUfoSelect(manager, bridge_ufo_previous);
                restored = *(BYTE **)(manager + GZ_UFO_ACTIVE) == bridge_ufo_previous;
            }
        }
        bridge_ufo_manager = NULL;
        if (!restored) Log("built-in UFO camera: previous camera could not be restored");
        return enabled || !restored ? -1 : 0;
    }

    if (!ready) return 2;
    BYTE *output = valid ? *(BYTE **)(manager + GZ_UFO_OUTPUT) : NULL;
    if (!valid || !ufo || !active || !output || active == ufo || manager[GZ_UFO_GATE] ||
        bridge_free_camera_active || !BridgeRange(active, 0x12C, FALSE) ||
        !BridgeRange(ufo, 0x180, FALSE) || *(DWORD *)ufo != 0x00872CC8u ||
        !BridgeRange(output + 0xE0, 12, TRUE)) return -1;

    bridge_ufo_previous = active;
    bridge_ufo_previous_type = *(DWORD *)active;
    bridge_ufo_world = world;
    bridge_ufo_crc = crc;
    BridgeUfoSelect(manager, ufo);
    if (*(BYTE **)(manager + GZ_UFO_ACTIVE) != ufo) return -1;
    manager[GZ_UFO_GATE] = 1;
    bridge_ufo_camera = ufo;
    bridge_ufo_manager = manager;
    return 1;
}

typedef struct {
    volatile LONG magic;
    volatile LONG requested[GZ_DEBUG_COUNT];
    volatile LONG state[GZ_DEBUG_COUNT]; /* 0 off, 1 on, 2 waiting for level, -1 refused */
    volatile LONG menu; /* 0 idle, 1 requested, 2 armed, 3 delivered, -1 unsupported, -2 expired */
    volatile LONG cameraSmoothing; /* 0 locked, 100 maximum smoothing */
} BridgeLiveDebugState;

static BridgeLiveDebugState *bridge_live_debug;
static HANDLE bridge_live_debug_map;
static void BridgeLiveDebugStart(void) {
    if (bridge_live_debug) return;
    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-LiveDebug-v7-%lu", (unsigned long)GetCurrentProcessId());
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
    state->menu = -1; /* No working retail-PC menu handler was found. */
    state->cameraSmoothing = 25;
    bridge_live_debug = state;
    bridge_live_debug_map = map; /* Kept for the life of the helper. */
    InterlockedExchange(&state->magic, GZ_DEBUG_MAGIC);
    Log("live debug: control channel ready");
}

static LONG BridgeLiveCameraSmoothing(void) {
    BridgeLiveDebugState *state = bridge_live_debug;
    if (!state || InterlockedCompareExchange(&state->magic, 0, 0) != GZ_DEBUG_MAGIC) return 25;
    LONG value = InterlockedCompareExchange(&state->cameraSmoothing, 0, 0);
    return value < 0 ? 0 : value > 100 ? 100 : value;
}

static void BridgeDebugCameraChanged(BOOL enabled) {
    if (!bridge_live_debug) return;
    InterlockedExchange(&bridge_live_debug->requested[GZ_DEBUG_CAMERA], enabled ? 1 : 0);
    InterlockedExchange(&bridge_live_debug->state[GZ_DEBUG_CAMERA], enabled ? 1 : 0);
}

static void BridgeDebugFirstPersonChanged(BOOL enabled) {
    bridge_mouse_look_enabled = enabled || bridge_free_camera_active;
    if (!bridge_live_debug) return;
    InterlockedExchange(&bridge_live_debug->requested[GZ_DEBUG_FIRST_PERSON], enabled ? 1 : 0);
    InterlockedExchange(&bridge_live_debug->state[GZ_DEBUG_FIRST_PERSON], enabled ? 1 : 0);
    /* Keep the existing control-channel slot as an internal mirror so older
       Gizmo builds cannot turn mouse capture into a separate game Look mode. */
    InterlockedExchange(&bridge_live_debug->requested[GZ_DEBUG_MOUSE_LOOK], enabled ? 1 : 0);
    InterlockedExchange(&bridge_live_debug->state[GZ_DEBUG_MOUSE_LOOK], enabled ? 1 : 0);
}

static LONG BridgeLiveDebugCamera(BOOL enabled) {
    if (!enabled) {
        if (bridge_free_camera_active) BridgeFreeCameraDisable("Gizmo");
        return 0;
    }
    if (!BridgeInstallFreeCameraExperiment()) return -1;
    if (bridge_first_person_active) BridgeFirstPersonDisable("free camera selected");
    DWORD world = 0, crc = 0;
    if (!BridgeFreeCameraReadLevel(&world, &crc)) return 2;
    bridge_free_camera_world = world;
    bridge_free_camera_level_crc = crc;
    bridge_free_camera_pose_ready = FALSE;
    bridge_free_camera_last_tick.QuadPart = 0;
    bridge_free_camera_active = TRUE;
    bridge_mouse_look_enabled = TRUE;
    Log("free camera experiment: enabled by Gizmo; level=0x%08lx", (unsigned long)crc);
    return 1;
}

static LONG BridgeLiveDebugFirstPerson(BOOL enabled) {
    if (!enabled) {
        if (bridge_first_person_active) BridgeFirstPersonDisable("Gizmo");
        return 0;
    }
    if (!BridgeInstallFreeCameraExperiment()) return -1;
    DWORD world = 0, crc = 0;
    if (!BridgeFreeCameraReadLevel(&world, &crc)) return 2;
    if (bridge_free_camera_active) BridgeFreeCameraDisable("first-person camera selected");
    bridge_free_camera_world = world;
    bridge_free_camera_level_crc = crc;
    bridge_free_camera_pose_ready = FALSE;
    bridge_free_camera_last_tick.QuadPart = 0;
    bridge_first_person_eye_offset_ready = FALSE;
    bridge_first_person_smoothing_ready = FALSE;
    bridge_first_person_smoothing_tick.QuadPart = 0;
    bridge_first_person_actor = bridge_first_person_model_key = 0;
    bridge_first_person_head_yaw = 0.0f;
    bridge_first_person_head_pitch = 0.0f;
    bridge_first_person_active = TRUE;
    bridge_mouse_look_enabled = TRUE;
    BridgeFirstPersonResetMouseLookInput();
    BridgeDebugFirstPersonChanged(TRUE);
    Log("first-person camera: attached to player head; level=0x%08lx", (unsigned long)crc);
    return 1;
}

static LONG BridgeLiveDebugMouseLook(BOOL enabled) {
    (void)enabled;
    BOOL active = bridge_first_person_active;
    bridge_mouse_look_enabled = active || bridge_free_camera_active;
    if (!bridge_mouse_look_enabled) BridgeFirstPersonResetMouseLookInput();
    if (bridge_live_debug) {
        InterlockedExchange(&bridge_live_debug->requested[GZ_DEBUG_MOUSE_LOOK], active ? 1 : 0);
        InterlockedExchange(&bridge_live_debug->state[GZ_DEBUG_MOUSE_LOOK], active ? 1 : 0);
    }
    return active ? 1 : 0;
}

static void BridgeLiveDebugPump(IDirect3DDevice9 *device) {
    BridgeLiveDebugState *state = bridge_live_debug;
    if (!state) return;
    for (int i = 0; i < GZ_DEBUG_COUNT; i++) {
        LONG wanted = state->requested[i];
        LONG actual = state->state[i];
        if ((wanted != 0 && wanted != 1) || (actual == -1 && wanted == 1)) continue;
        /* Apply game-side debug flags only when Gizmo changes the checkbox. In particular,
         * do not rewrite the effector flag on every rendered frame: if a level reset clears
         * it, the user can toggle the view off and on to request it again. */
        if (wanted == actual && !(i == GZ_DEBUG_UFO && actual == 1)) continue;
        LONG next;
        switch (i) {
            case GZ_DEBUG_WIRE: next = BridgeSetWireframe(device, wanted != 0) ? wanted : -1; break;
            case GZ_DEBUG_EFFECTOR: next = BridgeSetEffectorDebugDraw(wanted != 0) ? wanted : -1; break;
            case GZ_DEBUG_BOUNDS: next = BridgeSetInstanceBounds(device, wanted != 0) ? wanted : -1; break;
            case GZ_DEBUG_UFO: next = BridgeLiveDebugUfo(wanted != 0); break;
            case GZ_DEBUG_FIRST_PERSON: next = BridgeLiveDebugFirstPerson(wanted != 0); break;
            case GZ_DEBUG_MOUSE_LOOK: next = BridgeLiveDebugMouseLook(wanted != 0); break;
            default: next = BridgeLiveDebugCamera(wanted != 0); break;
        }
        if (next != actual) {
            InterlockedExchange(&state->state[i], next);
            Log("live debug: option=%d requested=%ld state=%ld", i, (long)wanted, (long)next);
        }
    }
}

#endif
