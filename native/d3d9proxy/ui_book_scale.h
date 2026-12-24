/* Two verified book-camera perspective producers; preserve their dynamic camera ABI. */
static float bridge_book_fx = 1.0f, bridge_book_fy = 1.0f;
static LONG bridge_book_logs;
static volatile LONG bridge_book_frame;
static volatile LONG bridge_book_timing_frame;

static void BridgeUiPerspective(BYTE *camera, float fov, float aspect, float nearPlane,
    float farPlane, const char *kind, LONG *logs) {
    /* The original instructions dispatch this same camera virtual slot. */
    void **vtable = *(void ***)camera;
    BridgeProjectionFn perspective = (BridgeProjectionFn)vtable[0x24 / 4];
    float originalFov = fov, originalAspect = aspect;
    if (bridge_book_fy != 1.0f && fov > 0 && fov < 180) {
        const float halfRadians = 0.008726646259971648f;
        fov = atanf(tanf(fov * halfRadians) / bridge_book_fy) / halfRadians;
    }
    if (bridge_book_fx != 1.0f || bridge_book_fy != 1.0f) aspect *= bridge_book_fy / bridge_book_fx;
    if (InterlockedIncrement(logs) <= 6)
        Log("%s UI producer: camera=%p vtable=%p consumer=%p fit=%.6f,%.6f FOV=%.3f->%.3f aspect=%.6f->%.6f",
            kind, camera, vtable, (void *)perspective, bridge_book_fx, bridge_book_fy,
            originalFov, fov, originalAspect, aspect);
    perspective(camera, fov, aspect, nearPlane, farPlane);
}

static void __fastcall BridgeBookPerspective(BYTE *camera, void *unused,
    float fov, float aspect, float nearPlane, float farPlane) {
    (void)unused;
    if (g_cfg.frame_limit_fps > 60) InterlockedExchange(&bridge_book_frame, 1);
    if (g_cfg.frame_counter) InterlockedExchange(&bridge_book_timing_frame, 1);
    BridgeUiPerspective(camera, fov, aspect, nearPlane, farPlane, "book", &bridge_book_logs);
}

static void BridgeInstallBookScale(const D3DPRESENT_PARAMETERS *actual) {
    if ((!g_cfg.ui_scale && g_cfg.frame_limit_fps <= 60 && !g_cfg.frame_counter) ||
        !actual->BackBufferWidth || !actual->BackBufferHeight) return;
    BYTE *calls[] = {(BYTE *)(uintptr_t)0x5dcdc7, (BYTE *)(uintptr_t)0x5dd1fa};
    static const BYTE expected[] = {0x8b,0x82,0xc0,0,0,0,0xff,0x50,0x24};
    DWORD protections[2], unused;
    for (unsigned n = 0; n < 2; ++n)
        if (!BridgeRange(calls[n], sizeof(expected), FALSE) || memcmp(calls[n], expected, sizeof(expected))) {
            Log("book UI producer: signature mismatch"); return;
        }
    if (!VirtualProtect(calls[0], sizeof(expected), PAGE_EXECUTE_READWRITE, &protections[0])) return;
    if (!VirtualProtect(calls[1], sizeof(expected), PAGE_EXECUTE_READWRITE, &protections[1])) {
        VirtualProtect(calls[0], sizeof(expected), protections[0], &unused); return;
    }
    if (g_cfg.ui_scale) {
        float scale = fminf((float)actual->BackBufferWidth / 640.0f, (float)actual->BackBufferHeight / 480.0f);
        bridge_book_fx = 640.0f * scale / actual->BackBufferWidth;
        bridge_book_fy = 480.0f * scale / actual->BackBufferHeight;
    }
    for (unsigned n = 0; n < 2; ++n) {
        DWORD relative = (DWORD)((uintptr_t)BridgeBookPerspective - ((uintptr_t)calls[n] + 5));
        calls[n][0] = 0xe8; memcpy(calls[n] + 1, &relative, 4);
        memset(calls[n] + 5, 0x90, sizeof(expected) - 5);
        FlushInstructionCache(GetCurrentProcess(), calls[n], sizeof(expected));
        VirtualProtect(calls[n], sizeof(expected), protections[n], &unused);
    }
    Log("book UI producer: installed two verified perspective calls; fit %.6f,%.6f", bridge_book_fx, bridge_book_fy);
}
