/* Recognized engine camera only. This is not a native D3D device vtable hook. */
static float bridge_camera_aspect;
static LONG bridge_camera_logs;
#ifdef GIZMO_RENDER_TRACE
#define BRIDGE_OTHER_CAMERA_CANDIDATE_MAX 64
typedef struct BridgeOtherCameraCandidate {
    BYTE *embedded;
    const void *caller;
    float aspect;
} BridgeOtherCameraCandidate;
static BridgeOtherCameraCandidate bridge_other_camera_candidates[BRIDGE_OTHER_CAMERA_CANDIDATE_MAX];
static volatile LONG bridge_other_camera_candidate_count;
static LONG bridge_other_camera_logs;
static void BridgeTraceOtherCamera(BYTE *embedded, const void *caller,
        float fov, float aspect, float nearPlane, float farPlane) {
    if (aspect < 1.25f || aspect > 1.45f) return;
    LONG count = bridge_other_camera_candidate_count;
    if (count > BRIDGE_OTHER_CAMERA_CANDIDATE_MAX) count = BRIDGE_OTHER_CAMERA_CANDIDATE_MAX;
    for (LONG i = 0; i < count; ++i) {
        BridgeOtherCameraCandidate *seen = &bridge_other_camera_candidates[i];
        if (seen->embedded == embedded && seen->caller == caller &&
            fabsf(seen->aspect - aspect) < 0.0001f) return;
    }
    LONG index = InterlockedIncrement(&bridge_other_camera_candidate_count) - 1;
    if (index < 0 || index >= BRIDGE_OTHER_CAMERA_CANDIDATE_MAX) return;
    bridge_other_camera_candidates[index].embedded = embedded;
    bridge_other_camera_candidates[index].caller = caller;
    bridge_other_camera_candidates[index].aspect = aspect;
    void *vtable = BridgeRange(embedded, sizeof(void *), FALSE) ? *(void **)embedded : NULL;
    Log("camera 4:3 candidate%ld: this=%p vtable=%p caller=%p FOV=%.3f aspect=%.6f near=%.3f far=%.3f",
        index, embedded, vtable, caller, fov, aspect, nearPlane, farPlane);
}
#endif
typedef void (__thiscall *BridgeProjectionFn)(void *, float, float, float, float);
static BridgeProjectionFn bridge_projection_original;

static float BridgeCameraFov(float fov) {
    /* Scale the view, not a fixed angle: game-controlled zoom remains dynamic.
     * Keep default bit-for-bit unchanged and never sanitize unknown engine data. */
    if (g_cfg.fov_scale == 1.0f || !(fov > 0.0f && fov < 180.0f)) return fov;
    const float degreesToHalfRadians = 0.008726646259971648f;
    return atanf(tanf(fov * degreesToHalfRadians) * g_cfg.fov_scale) / degreesToHalfRadians;
}

static BOOL BridgeMainCameraType(BYTE *embedded) {
    return (uintptr_t)embedded >= 0x10 && BridgeRange(embedded - 0x10, 0x5dfc, FALSE) &&
        *(DWORD *)(embedded - 0x10) == 0x873658 && *(DWORD *)embedded == 0x8a61f8;
}

static void __fastcall BridgeProjection(BYTE *embedded, void *unused,
                                       float fov, float aspect, float nearPlane, float farPlane) {
    (void)unused;
    if (BridgeMainCameraType(embedded) && bridge_camera_aspect > 0) {
        if (InterlockedIncrement(&bridge_camera_logs) <= 8)
            Log("camera aspect: vertical FOV %.3f -> %.3f (scale %.3f); aspect %.6f -> %.6f",
                fov, BridgeCameraFov(fov), g_cfg.fov_scale, aspect, bridge_camera_aspect);
        aspect = bridge_camera_aspect;
        fov = BridgeCameraFov(fov);
    }
#ifdef GIZMO_RENDER_TRACE
    else {
        if (InterlockedIncrement(&bridge_other_camera_logs) <= 8)
            Log("camera other: this=%p caller=%p FOV=%.3f aspect=%.6f near=%.3f far=%.3f",
                embedded, __builtin_return_address(0), fov, aspect, nearPlane, farPlane);
        BridgeTraceOtherCamera(embedded, __builtin_return_address(0), fov, aspect, nearPlane, farPlane);
    }
#endif
    bridge_projection_original(embedded, fov, aspect, nearPlane, farPlane);
}

static void BridgeRefreshCamera(void) {
    if (!bridge_projection_original || !bridge_camera_aspect) return;
    BYTE *outer = *(BYTE **)(uintptr_t)0x90f0ac;
    if (!outer || !BridgeMainCameraType(outer + 0x10)) return;
    BYTE *associated = *(BYTE **)(outer + 0x230);
    if (!associated || !BridgeRange(associated + 0x38, 20, FALSE)) return;
    /* Initialization can precede global camera assignment. Refresh once when it
     * becomes available; subsequent engine projection updates use the callback. */
    float fov = *(float *)(outer + 0x5d58) + *(float *)(outer + 0x5df0);
    float nearPlane = *(float *)(outer + 0x5d60), farPlane = *(float *)(outer + 0x5d64);
    if (!(fov > 0 && fov < 180 && nearPlane > 0 && farPlane > nearPlane)) return;
    if (*(float *)(associated + 0x3c) == bridge_camera_aspect &&
        *(float *)(associated + 0x38) == BridgeCameraFov(fov)) return;
    BridgeProjection(outer + 0x10, NULL, fov, *(float *)(associated + 0x3c), nearPlane, farPlane);
}

static BOOL BridgeInstallCameraAspect(const D3DPRESENT_PARAMETERS *actual) {
    if (!g_cfg.camera_aspect || bridge_projection_original) return FALSE;
    void **slot = (void **)(uintptr_t)(0x8a61f8 + 0x24);
    static const BYTE prologue[] = {0x55,0x8b,0xec,0x83,0xe4,0xf0,0x83,0xec,0x50,
        0x89,0x4c,0x24,0x4c};
    if (!actual->BackBufferWidth || !actual->BackBufferHeight ||
        !BridgeRange(slot, sizeof(*slot), FALSE) || *slot != (void *)(uintptr_t)0x634aa0 ||
        !BridgeRange((void *)(uintptr_t)0x634aa0, sizeof(prologue), FALSE) ||
        memcmp((void *)(uintptr_t)0x634aa0, prologue, sizeof(prologue)) ||
        !BridgeRange((void *)(uintptr_t)0x90f0ac, sizeof(void *), FALSE)) {
        Log("camera aspect: signatures mismatch; correction not installed"); return FALSE;
    }
    DWORD oldProtect, unused;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &oldProtect)) return FALSE;
    bridge_camera_aspect = (float)actual->BackBufferWidth / (float)actual->BackBufferHeight;
    bridge_projection_original = (BridgeProjectionFn)*slot;
    InterlockedExchangePointer(slot, (void *)BridgeProjection);
    VirtualProtect(slot, sizeof(*slot), oldProtect, &unused);
    Log("camera aspect: installed engine camera callback=%p; target %.6f; FOV scale %.3f",
        (void *)BridgeProjection, bridge_camera_aspect, g_cfg.fov_scale);
    return TRUE;
}
