/* Optional, low-overhead FPS counter drawn into Pitfall's Direct3D 9 frame. */
#ifndef GIZMO86_FPS_OVERLAY_H
#define GIZMO86_FPS_OVERLAY_H

typedef HRESULT (STDMETHODCALLTYPE *BridgeFpsEndSceneFn)(IDirect3DDevice9 *);
typedef HRESULT (STDMETHODCALLTYPE *BridgeFpsPresentFn)(IDirect3DDevice9 *, const RECT *,
    const RECT *, HWND, const RGNDATA *);

typedef struct {
    float x, y, z, rhw;
    D3DCOLOR color;
} BridgeFpsVertex;

#define BRIDGE_FPS_MAX_VERTICES 1800

static BridgeFpsEndSceneFn bridge_fps_real_end_scene;
static BridgeFpsPresentFn bridge_fps_real_present;
static IDirect3DDevice9 *bridge_fps_device;
static IDirect3DDevice9Vtbl *bridge_fps_vtable;
static IDirect3DStateBlock9 *bridge_fps_state_block;
static volatile LONG bridge_fps_frame_count;
static volatile LONG bridge_fps_value;
static DWORD bridge_fps_window_start;
static UINT bridge_fps_width;
static UINT bridge_fps_height;
static BridgeFpsVertex bridge_fps_vertices[BRIDGE_FPS_MAX_VERTICES];

static void BridgeFpsUpdate(void) {
    DWORD now = GetTickCount();
    LONG frames;
    if (!bridge_fps_window_start) {
        bridge_fps_window_start = now;
        InterlockedExchange(&bridge_fps_frame_count, 1);
        return;
    }
    InterlockedIncrement(&bridge_fps_frame_count);
    DWORD elapsed = now - bridge_fps_window_start;
    if (elapsed >= 1000) {
        frames = InterlockedExchange(&bridge_fps_frame_count, 0);
        if (frames < 0) frames = 0;
        InterlockedExchange(&bridge_fps_value,
            (LONG)(((unsigned long)frames * 1000UL + elapsed / 2) / elapsed));
        bridge_fps_window_start = now;
    }
}

static void BridgeFpsAddVertex(BridgeFpsVertex *vertex, float x, float y, D3DCOLOR color) {
    vertex->x = x;
    vertex->y = y;
    vertex->z = 0.0f;
    vertex->rhw = 1.0f;
    vertex->color = color;
}

static void BridgeFpsAddRect(BridgeFpsVertex *vertices, UINT *count,
    float x, float y, float width, float height, D3DCOLOR color) {
    if (*count + 6 > BRIDGE_FPS_MAX_VERTICES) return;
    BridgeFpsAddVertex(&vertices[*count + 0], x,         y,          color);
    BridgeFpsAddVertex(&vertices[*count + 1], x + width, y,          color);
    BridgeFpsAddVertex(&vertices[*count + 2], x,         y + height, color);
    BridgeFpsAddVertex(&vertices[*count + 3], x,         y + height, color);
    BridgeFpsAddVertex(&vertices[*count + 4], x + width, y,          color);
    BridgeFpsAddVertex(&vertices[*count + 5], x + width, y + height, color);
    *count += 6;
}

static const BYTE *BridgeFpsGlyph(char character) {
    static const BYTE glyphs[][7] = {
        {0x1f,0x10,0x10,0x1e,0x10,0x10,0x10}, /* F */
        {0x1e,0x11,0x11,0x1e,0x10,0x10,0x10}, /* P */
        {0x0f,0x10,0x10,0x0e,0x01,0x01,0x1e}, /* S */
        {0x00,0x00,0x00,0x00,0x00,0x00,0x00}, /* space */
        {0x0e,0x11,0x13,0x15,0x19,0x11,0x0e}, /* 0 */
        {0x04,0x0c,0x04,0x04,0x04,0x04,0x0e}, /* 1 */
        {0x0e,0x11,0x01,0x02,0x04,0x08,0x1f}, /* 2 */
        {0x1e,0x01,0x01,0x0e,0x01,0x01,0x1e}, /* 3 */
        {0x02,0x06,0x0a,0x12,0x1f,0x02,0x02}, /* 4 */
        {0x1f,0x10,0x10,0x1e,0x01,0x01,0x1e}, /* 5 */
        {0x0e,0x10,0x10,0x1e,0x11,0x11,0x0e}, /* 6 */
        {0x1f,0x01,0x02,0x04,0x08,0x08,0x08}, /* 7 */
        {0x0e,0x11,0x11,0x0e,0x11,0x11,0x0e}, /* 8 */
        {0x0e,0x11,0x11,0x0f,0x01,0x01,0x0e}  /* 9 */
    };
    if (character == 'F') return glyphs[0];
    if (character == 'P') return glyphs[1];
    if (character == 'S') return glyphs[2];
    if (character == ' ') return glyphs[3];
    if (character >= '0' && character <= '9') return glyphs[4 + character - '0'];
    return glyphs[3];
}

static BOOL BridgeFpsIsBackBuffer(IDirect3DDevice9 *device) {
    IDirect3DSurface9 *target = NULL;
    IDirect3DSurface9 *backbuffer = NULL;
    HRESULT targetResult = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
    HRESULT backbufferResult = IDirect3DDevice9_GetBackBuffer(device, 0, 0,
        D3DBACKBUFFER_TYPE_MONO, &backbuffer);
    BOOL isBackBuffer = SUCCEEDED(targetResult) && SUCCEEDED(backbufferResult) &&
        target && backbuffer && target == backbuffer;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);
    return isBackBuffer;
}

static void BridgeFpsDraw(IDirect3DDevice9 *device) {
    char text[16];
    UINT length, scale, x, y, textWidth, textHeight, count = 0;
    LONG fps = InterlockedCompareExchange(&bridge_fps_value, 0, 0);
    IDirect3DStateBlock9 *state = bridge_fps_state_block;
    if (!device || device != bridge_fps_device || !state ||
        !bridge_fps_width || !bridge_fps_height || !BridgeFpsIsBackBuffer(device)) return;
    if (FAILED(IDirect3DStateBlock9_Capture(state))) return;

    _snprintf_s(text, sizeof(text), _TRUNCATE, "FPS %03lu",
        (unsigned long)(fps > 999 ? 999 : fps));
    length = (UINT)strlen(text);
    scale = bridge_fps_height / 360;
    if (scale < 2) scale = 2;
    if (scale > 6) scale = 6;
    textWidth = (length * 6 - 1) * scale;
    textHeight = 7 * scale;
    x = bridge_fps_width > textWidth + 24 * scale
        ? (bridge_fps_width - textWidth - 4 * scale) / 2 : 4 * scale;
    y = 8 * scale;

    IDirect3DDevice9_SetVertexShader(device, NULL);
    IDirect3DDevice9_SetPixelShader(device, NULL);
    IDirect3DDevice9_SetTexture(device, 0, NULL);
    IDirect3DDevice9_SetFVF(device, D3DFVF_XYZRHW | D3DFVF_DIFFUSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZWRITEENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_LIGHTING, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_FOGENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHATESTENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, TRUE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SRCBLEND, D3DBLEND_SRCALPHA);
    IDirect3DDevice9_SetRenderState(device, D3DRS_DESTBLEND, D3DBLEND_INVSRCALPHA);
    IDirect3DDevice9_SetRenderState(device, D3DRS_CULLMODE, D3DCULL_NONE);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLORARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 1, D3DTSS_COLOROP, D3DTOP_DISABLE);

    BridgeFpsVertex background[4];
    float left = (float)x - 2.0f * scale;
    float top = (float)y - 2.0f * scale;
    float right = left + (float)textWidth + 4.0f * scale;
    float bottom = top + (float)textHeight + 4.0f * scale;
    BridgeFpsAddVertex(&background[0], left,  top,    D3DCOLOR_ARGB(176, 0, 0, 0));
    BridgeFpsAddVertex(&background[1], right, top,    D3DCOLOR_ARGB(176, 0, 0, 0));
    BridgeFpsAddVertex(&background[2], left,  bottom, D3DCOLOR_ARGB(176, 0, 0, 0));
    BridgeFpsAddVertex(&background[3], right, bottom, D3DCOLOR_ARGB(176, 0, 0, 0));
    IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLESTRIP, 2, background, sizeof(BridgeFpsVertex));

    for (UINT column = 0; column < length; ++column) {
        const BYTE *glyph = BridgeFpsGlyph(text[column]);
        for (UINT row = 0; row < 7; ++row) {
            for (UINT pixel = 0; pixel < 5; ++pixel) {
                if ((glyph[row] & (1u << (4 - pixel))) != 0)
                    BridgeFpsAddRect(bridge_fps_vertices, &count,
                        (float)x + (column * 6 + pixel) * scale,
                        (float)y + row * scale,
                        (float)scale, (float)scale, D3DCOLOR_ARGB(255, 140, 255, 140));
            }
        }
    }
    if (count)
        IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLELIST, count / 3,
            bridge_fps_vertices, sizeof(BridgeFpsVertex));
    IDirect3DStateBlock9_Apply(state);
}

static HRESULT STDMETHODCALLTYPE BridgeFpsEndScene(IDirect3DDevice9 *device) {
    if (device == bridge_fps_device) BridgeFpsDraw(device);
    return bridge_fps_real_end_scene(device);
}

static HRESULT STDMETHODCALLTYPE BridgeFpsPresent(IDirect3DDevice9 *device,
    const RECT *source, const RECT *destination, HWND overrideWindow, const RGNDATA *dirtyRegion) {
    if (device == bridge_fps_device) BridgeFpsUpdate();
    return bridge_fps_real_present(device, source, destination, overrideWindow, dirtyRegion);
}

static void BridgeInstallFpsOverlay(IDirect3DDevice9 *device, UINT width, UINT height) {
    if (!g_cfg.fps_counter || !device) return;
    IDirect3DDevice9Vtbl *vtable = device->lpVtbl;
    const size_t vtableBytes = sizeof(struct IDirect3DDevice9Vtbl);
    if (!vtable || !BridgeRange(vtable, vtableBytes, FALSE)) {
        Log("FPS overlay: original D3D9 vtable is unreadable");
        return;
    }
    if (bridge_fps_vtable == vtable &&
        vtable->EndScene == BridgeFpsEndScene && vtable->Present == BridgeFpsPresent) {
        bridge_fps_width = width;
        bridge_fps_height = height;
        return;
    }
    if (vtable->EndScene == BridgeFpsEndScene || vtable->Present == BridgeFpsPresent) {
        Log("FPS overlay: refusing a partially hooked D3D9 vtable");
        return;
    }
    BridgeFpsEndSceneFn originalEndScene = vtable->EndScene;
    BridgeFpsPresentFn originalPresent = vtable->Present;
    if (!originalEndScene || !originalPresent ||
        FAILED(IDirect3DDevice9_CreateStateBlock(device, D3DSBT_ALL, &bridge_fps_state_block))) {
        Log("FPS overlay: Direct3D state setup failed");
        return;
    }

    DWORD oldProtect = 0, ignored = 0;
    if (!VirtualProtect(vtable, vtableBytes, PAGE_EXECUTE_READWRITE, &oldProtect)) {
        IDirect3DStateBlock9_Release(bridge_fps_state_block);
        bridge_fps_state_block = NULL;
        Log("FPS overlay: original vtable could not be patched (error=%lu)",
            (unsigned long)GetLastError());
        return;
    }
    bridge_fps_real_end_scene = originalEndScene;
    bridge_fps_real_present = originalPresent;
    bridge_fps_device = device;
    bridge_fps_vtable = vtable;
    bridge_fps_width = width;
    bridge_fps_height = height;
    vtable->EndScene = BridgeFpsEndScene;
    vtable->Present = BridgeFpsPresent;
    BOOL protectionRestored = VirtualProtect(vtable, vtableBytes, oldProtect, &ignored);
    FlushInstructionCache(GetCurrentProcess(), vtable, vtableBytes);
    if (!protectionRestored)
        Log("FPS overlay: warning: original vtable protection could not be restored (error=%lu)",
            (unsigned long)GetLastError());
    Log("FPS overlay: patched EndScene and Present in original D3D9 vtable at %p; vtable identity preserved; backbuffer-only drawing at %ux%u",
        (void *)vtable, (unsigned)width, (unsigned)height);
}

#endif
