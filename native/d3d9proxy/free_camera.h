/*
 * Experimental free camera for one measured PC executable.
 *
 * This wraps the game's existing look-at matrix builder at its two adjacent
 * gameplay camera call sites. It does not replace the builder or write camera
 * manager/FOV/clip fields. The feature is disabled by default and never patches
 * the call sites unless both call signatures and the target routine match.
 */
#ifndef GIZMO86_FREE_CAMERA_H
#define GIZMO86_FREE_CAMERA_H

typedef struct BridgeFreeCameraVec3 {
    float x, y, z;
} BridgeFreeCameraVec3;

typedef void *(__attribute__((thiscall)) *BridgeFreeCameraMatrixFn)(
    void *, const BridgeFreeCameraVec3 *, const BridgeFreeCameraVec3 *, const BridgeFreeCameraVec3 *);

static BridgeFreeCameraMatrixFn bridge_free_camera_original;
static BOOL bridge_free_camera_active;
static void BridgeDebugCameraChanged(BOOL enabled);
static BOOL bridge_free_camera_pose_ready;
static BOOL bridge_free_camera_toggle_was_down;
static DWORD bridge_free_camera_world;
static DWORD bridge_free_camera_level_crc;
static BridgeFreeCameraVec3 bridge_free_camera_position;
static BridgeFreeCameraVec3 bridge_free_camera_up = { 0.0f, 0.0f, 1.0f };
static float bridge_free_camera_yaw;
static float bridge_free_camera_pitch;
static LARGE_INTEGER bridge_free_camera_frequency;
static LARGE_INTEGER bridge_free_camera_last_tick;

static BOOL BridgeFreeCameraKeyDown(int key) {
    return (GetAsyncKeyState(key) & 0x8000) != 0;
}

static BOOL BridgeFreeCameraGameFocused(void) {
    HWND foreground = GetForegroundWindow();
    DWORD pid = 0;
    if (!foreground) return FALSE;
    GetWindowThreadProcessId(foreground, &pid);
    return pid == GetCurrentProcessId();
}

static float BridgeFreeCameraClamp(float value, float minimum, float maximum) {
    return value < minimum ? minimum : value > maximum ? maximum : value;
}

static float BridgeFreeCameraDeltaSeconds(void) {
    LARGE_INTEGER now;
    if (!QueryPerformanceCounter(&now) || bridge_free_camera_frequency.QuadPart <= 0) return 1.0f / 60.0f;
    float delta = bridge_free_camera_last_tick.QuadPart > 0
        ? (float)(now.QuadPart - bridge_free_camera_last_tick.QuadPart) /
          (float)bridge_free_camera_frequency.QuadPart
        : 1.0f / 60.0f;
    bridge_free_camera_last_tick = now;
    return BridgeFreeCameraClamp(delta, 0.0f, 0.05f);
}

/* Read the same player/world link used by the instance bounds snapshot.
 * Limit these reads to active free camera or a new chord press. */
static BOOL BridgeFreeCameraReadLevel(DWORD *world, DWORD *levelCrc) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !BridgeLivePlayerReady(base)) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*(DWORD *)(base + 0x517034);
    if (!actor || !BridgeRange(actor, 0x10, FALSE) || *(DWORD *)actor != 0x87D300u) return FALSE;
    BYTE *level = (BYTE *)(uintptr_t)*(DWORD *)(actor + 0x0C);
    if (!level || !BridgeRange(level, 0x10, FALSE) ||
        *(DWORD *)level != (DWORD)(uintptr_t)(base + 0x4A5D08)) return FALSE;
    *world = (DWORD)(uintptr_t)level;
    *levelCrc = *(DWORD *)(level + 0x0C);
    return *levelCrc != 0;
}

static void BridgeFreeCameraDisable(const char *reason) {
    bridge_free_camera_active = FALSE;
    bridge_free_camera_pose_ready = FALSE;
    bridge_free_camera_last_tick.QuadPart = 0;
    Log("free camera experiment: disabled; %s; follow camera restored", reason);
    BridgeDebugCameraChanged(FALSE);
}

static void BridgeFreeCameraCheckMode(void) {
    BOOL down = BridgeFreeCameraKeyDown(VK_CONTROL) && BridgeFreeCameraKeyDown(VK_F10);
    BOOL pressed = down && !bridge_free_camera_toggle_was_down;
    /* Latch physical key state even while unfocused, so alt-tab alone is not a new press. */
    bridge_free_camera_toggle_was_down = down;
    if (pressed && !BridgeFreeCameraGameFocused()) pressed = FALSE;

    if (pressed && bridge_free_camera_active) {
        BridgeFreeCameraDisable("Ctrl+F10");
        return;
    }
    if (!bridge_free_camera_active && !pressed) return;

    DWORD world = 0, levelCrc = 0;
    BOOL ready = BridgeFreeCameraReadLevel(&world, &levelCrc);
    if (bridge_free_camera_active) {
        if (!ready || world != bridge_free_camera_world || levelCrc != bridge_free_camera_level_crc)
            BridgeFreeCameraDisable("gameplay level changed or is no longer ready");
    } else if (ready) {
        bridge_free_camera_world = world;
        bridge_free_camera_level_crc = levelCrc;
        bridge_free_camera_active = TRUE;
        bridge_free_camera_pose_ready = FALSE;
        bridge_free_camera_last_tick.QuadPart = 0;
        Log("free camera experiment: enabled; level=0x%08lx", (unsigned long)levelCrc);
        BridgeDebugCameraChanged(TRUE);
    }
}

static BOOL BridgeFreeCameraVectorIsValid(const BridgeFreeCameraVec3 *vector) {
    return vector && BridgeRange(vector, sizeof(*vector), FALSE) &&
        isfinite(vector->x) && isfinite(vector->y) && isfinite(vector->z);
}

static void BridgeFreeCameraInitialize(const BridgeFreeCameraVec3 *eye,
                                       const BridgeFreeCameraVec3 *target,
                                       const BridgeFreeCameraVec3 *up) {
    float dx = target->x - eye->x;
    float dy = target->y - eye->y;
    float dz = target->z - eye->z;
    float length = sqrtf(dx * dx + dy * dy + dz * dz);
    bridge_free_camera_position = *eye;
    if (length > 0.0001f) {
        bridge_free_camera_yaw = atan2f(dy, dx);
        bridge_free_camera_pitch = asinf(BridgeFreeCameraClamp(dz / length, -1.0f, 1.0f));
    } else {
        bridge_free_camera_yaw = 0.0f;
        bridge_free_camera_pitch = 0.0f;
    }
    if (up && BridgeFreeCameraVectorIsValid(up) &&
        (fabsf(up->x) + fabsf(up->y) + fabsf(up->z)) > 0.0001f)
        bridge_free_camera_up = *up;
    bridge_free_camera_pose_ready = TRUE;
}

static void BridgeFreeCameraUpdatePose(void) {
    BOOL focused = BridgeFreeCameraGameFocused();
    float delta = BridgeFreeCameraDeltaSeconds();
    if (!focused || delta <= 0.0f) return;

    const float turnRate = 1.4f;
    float turn = (BridgeFreeCameraKeyDown('Q') ? 1.0f : 0.0f) -
                 (BridgeFreeCameraKeyDown('E') ? 1.0f : 0.0f);
    float tilt = (BridgeFreeCameraKeyDown('R') ? 1.0f : 0.0f) -
                 (BridgeFreeCameraKeyDown('F') ? 1.0f : 0.0f);
    bridge_free_camera_yaw += turn * turnRate * delta;
    bridge_free_camera_pitch = BridgeFreeCameraClamp(
        bridge_free_camera_pitch + tilt * turnRate * delta, -1.45f, 1.45f);

    float forward = (BridgeFreeCameraKeyDown('I') ? 1.0f : 0.0f) -
                    (BridgeFreeCameraKeyDown('K') ? 1.0f : 0.0f);
    float strafe = (BridgeFreeCameraKeyDown('J') ? 1.0f : 0.0f) -
                   (BridgeFreeCameraKeyDown('L') ? 1.0f : 0.0f);
    float vertical = (BridgeFreeCameraKeyDown('O') ? 1.0f : 0.0f) -
                     (BridgeFreeCameraKeyDown('U') ? 1.0f : 0.0f);
    float moveLength = sqrtf(forward * forward + strafe * strafe + vertical * vertical);
    if (moveLength > 1.0f) {
        forward /= moveLength;
        strafe /= moveLength;
        vertical /= moveLength;
    }

    float speed = BridgeFreeCameraKeyDown(VK_SHIFT) ? 100.0f : 25.0f;
    float horizontal = cosf(bridge_free_camera_yaw);
    float lateral = sinf(bridge_free_camera_yaw);
    bridge_free_camera_position.x += (horizontal * forward - lateral * strafe) * speed * delta;
    bridge_free_camera_position.y += (lateral * forward + horizontal * strafe) * speed * delta;
    bridge_free_camera_position.z += vertical * speed * delta;
}

/* __fastcall preserves the original thiscall's ECX self and callee stack cleanup. */
static void *__attribute__((fastcall)) BridgeFreeCameraMatrixHook(
    void *self, void *unusedEdx,
    const BridgeFreeCameraVec3 *eye, const BridgeFreeCameraVec3 *target,
    const BridgeFreeCameraVec3 *up) {
    (void)unusedEdx;
    if (!bridge_free_camera_original)
        return self;

    BridgeFreeCameraCheckMode();
    if (!bridge_free_camera_active || !BridgeRange(self, 16 * sizeof(float), TRUE) ||
        !BridgeFreeCameraVectorIsValid(eye) || !BridgeFreeCameraVectorIsValid(target) ||
        !BridgeFreeCameraVectorIsValid(up))
        return bridge_free_camera_original(self, eye, target, up);

    if (!bridge_free_camera_pose_ready) BridgeFreeCameraInitialize(eye, target, up);
    BridgeFreeCameraUpdatePose();

    BridgeFreeCameraVec3 freeTarget = {
        bridge_free_camera_position.x + cosf(bridge_free_camera_pitch) * cosf(bridge_free_camera_yaw),
        bridge_free_camera_position.y + cosf(bridge_free_camera_pitch) * sinf(bridge_free_camera_yaw),
        bridge_free_camera_position.z + sinf(bridge_free_camera_pitch)
    };
    return bridge_free_camera_original(self, &bridge_free_camera_position, &freeTarget,
                                       &bridge_free_camera_up);
}

static BOOL BridgeInstallFreeCameraExperiment(void) {
    if (bridge_free_camera_original) return TRUE;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    static const BYTE callA[] = { 0xE8, 0xC1, 0x49, 0x2A, 0x00 };
    static const BYTE callB[] = { 0xE8, 0x97, 0x49, 0x2A, 0x00 };
    static const BYTE matrixPrologue[] = {
        0x55, 0x8B, 0xEC, 0x81, 0xEC, 0xA4, 0x00, 0x00, 0x00, 0x89, 0x8D, 0x5C, 0xFF, 0xFF, 0xFF
    };
    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) {
        Log("free camera experiment: skipped; executable fingerprint does not match the measured PC game");
        return FALSE;
    }
    if (!BridgeRange(base + 0x49B9A, sizeof(callA), FALSE) ||
        memcmp(base + 0x49B9A, callA, sizeof(callA)) != 0 ||
        !BridgeRange(base + 0x49BC4, sizeof(callB), FALSE) ||
        memcmp(base + 0x49BC4, callB, sizeof(callB)) != 0 ||
        !BridgeRange(base + 0x2EE560, sizeof(matrixPrologue), FALSE) ||
        memcmp(base + 0x2EE560, matrixPrologue, sizeof(matrixPrologue)) != 0) {
        Log("free camera experiment: skipped; camera call sites or matrix routine signature changed");
        return FALSE;
    }

    HMODULE resident = NULL;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                            (LPCWSTR)(uintptr_t)BridgeFreeCameraMatrixHook, &resident)) {
        Log("free camera experiment: skipped; could not pin the helper callbacks");
        return FALSE;
    }

    BYTE *first = base + 0x49B9A;
    BYTE *second = base + 0x49BC4;
    DWORD firstProtection = 0, secondProtection = 0;
    if (!VirtualProtect(first, sizeof(callA), PAGE_EXECUTE_READWRITE, &firstProtection)) {
        Log("free camera experiment: skipped; could not make the first call site writable");
        return FALSE;
    }
    if (!VirtualProtect(second, sizeof(callB), PAGE_EXECUTE_READWRITE, &secondProtection)) {
        DWORD ignored;
        VirtualProtect(first, sizeof(callA), firstProtection, &ignored);
        Log("free camera experiment: skipped; could not make the second call site writable");
        return FALSE;
    }

    bridge_free_camera_original = (BridgeFreeCameraMatrixFn)(uintptr_t)0x6EE560;
    const uintptr_t hookAddress = (uintptr_t)BridgeFreeCameraMatrixHook;
    int32_t firstRelative = (int32_t)(hookAddress - ((uintptr_t)first + 5));
    int32_t secondRelative = (int32_t)(hookAddress - ((uintptr_t)second + 5));
    first[0] = second[0] = 0xE8;
    memcpy(first + 1, &firstRelative, sizeof(firstRelative));
    memcpy(second + 1, &secondRelative, sizeof(secondRelative));
    FlushInstructionCache(GetCurrentProcess(), first, sizeof(callA));
    FlushInstructionCache(GetCurrentProcess(), second, sizeof(callB));
    DWORD ignored;
    VirtualProtect(second, sizeof(callB), secondProtection, &ignored);
    VirtualProtect(first, sizeof(callA), firstProtection, &ignored);

    QueryPerformanceFrequency(&bridge_free_camera_frequency);
    Log("free camera experiment: installed on verified eye/target/up matrix calls; Ctrl+F10 toggles in-game");
    return TRUE;
}

#endif
