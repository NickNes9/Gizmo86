/* The HudMain constructor owns this camera; child offscreen cameras are separate. */
static LONG bridge_hud_logs;

static void __fastcall BridgeHudPerspective(BYTE *camera, void *unused,
    float fov, float aspect, float nearPlane, float farPlane) {
    (void)unused;
    BridgeUiPerspective(camera, fov, aspect, nearPlane, farPlane, "HUD", &bridge_hud_logs);
}

static void BridgeInstallHudScale(const D3DPRESENT_PARAMETERS *actual) {
    if (!g_cfg.ui_scale || !actual->BackBufferWidth || !actual->BackBufferHeight) return;
    BYTE *call = (BYTE *)(uintptr_t)0x5d2dd0;
    /* ECX already contains [HudMain+C4]. Replace mov edx,[eax]; call [edx+24]. */
    static const BYTE expected[] = {0x8b,0x10,0xff,0x52,0x24};
    static const BYTE receiver[] = {0x8b,0x4d,0x90,0x8b,0x89,0xc4,0,0,0};
    if (!BridgeRange(call - sizeof(receiver), sizeof(receiver) + sizeof(expected), FALSE) ||
        memcmp(call - sizeof(receiver), receiver, sizeof(receiver)) ||
        memcmp(call, expected, sizeof(expected))) {
        Log("HUD UI producer: signature mismatch"); return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(call, sizeof(expected), PAGE_EXECUTE_READWRITE, &protection)) return;
    float scale = fminf((float)actual->BackBufferWidth / 640.0f, (float)actual->BackBufferHeight / 480.0f);
    bridge_book_fx = 640.0f * scale / actual->BackBufferWidth;
    bridge_book_fy = 480.0f * scale / actual->BackBufferHeight;
    DWORD relative = (DWORD)((uintptr_t)BridgeHudPerspective - ((uintptr_t)call + 5));
    call[0] = 0xe8; memcpy(call + 1, &relative, 4);
    FlushInstructionCache(GetCurrentProcess(), call, sizeof(expected));
    VirtualProtect(call, sizeof(expected), protection, &unused);
    Log("HUD UI producer: installed verified HudMain camera setup; fit %.6f,%.6f",
        bridge_book_fx, bridge_book_fy);
}
