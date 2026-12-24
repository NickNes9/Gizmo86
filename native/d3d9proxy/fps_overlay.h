/* Optional, low-overhead FPS counter drawn into Pitfall's Direct3D 9 frame. */
#ifndef GIZMO86_FPS_OVERLAY_H
#define GIZMO86_FPS_OVERLAY_H

#include "crystal_selector_overlay.h"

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
static LONGLONG bridge_frame_limit_frequency;
static LONGLONG bridge_frame_limit_next;
static UINT bridge_frame_limit_refresh_hz;
static BOOL bridge_frame_limit_vsync_active;
static HANDLE bridge_frame_limit_timer;
static BOOL bridge_frame_limit_high_res;
static volatile LONG bridge_frame_limit_wait_timeout_logged;
static volatile LONG bridge_frame_limit_vsync_bypass_logged;
static LONGLONG bridge_fps_diagnostic_frequency;
static LONGLONG bridge_fps_last_present_entry;
static LONGLONG bridge_fps_last_diagnostic_log;
static LONGLONG bridge_fps_last_pacing_log;
static volatile LONG bridge_fps_present_phase;
static volatile LONG bridge_fps_present_phase_tick;
static volatile LONG bridge_fps_last_progress_tick;
static volatile LONG bridge_fps_present_thread_id;
static volatile LONG bridge_fps_watchdog_last_log_tick;
static volatile LONG bridge_fps_watchdog_started;
static volatile LONG bridge_fps_present_completion_count;
static volatile LONG bridge_fps_last_present_hresult;
static HANDLE bridge_frame_counter_mapping;
static volatile LONG64 *bridge_frame_counter_shared;

static void BridgeFrameCounterStart(void) {
    if (!g_cfg.frame_counter || bridge_frame_counter_shared) return;
    WCHAR name[96];
    int n = _snwprintf(name, 96, L"Local\\Gizmo86-Pitfall-Frames-%lu", (unsigned long)GetCurrentProcessId());
    if (n < 0 || n >= 96) return;
    SetLastError(ERROR_SUCCESS);
    bridge_frame_counter_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, 2 * sizeof(LONG64), name);
    if (!bridge_frame_counter_mapping) {
        Log("speedrun frame counter: shared mapping creation failed (error=%lu)", (unsigned long)GetLastError());
        return;
    }
    DWORD mappingError = GetLastError();
    bridge_frame_counter_shared = (volatile LONG64 *)MapViewOfFile(bridge_frame_counter_mapping,
        FILE_MAP_WRITE, 0, 0, 2 * sizeof(LONG64));
    if (!bridge_frame_counter_shared) {
        Log("speedrun frame counter: mapping view failed (error=%lu)", (unsigned long)GetLastError());
        CloseHandle(bridge_frame_counter_mapping);
        bridge_frame_counter_mapping = NULL;
        return;
    }
    if (mappingError != ERROR_ALREADY_EXISTS) {
        InterlockedExchange64(bridge_frame_counter_shared, 0);
        InterlockedExchange64(bridge_frame_counter_shared + 1, 0);
    }
    Log("speedrun frame counter: shared counter ready for process %lu", (unsigned long)GetCurrentProcessId());
}

static void BridgeFrameLimitStart(void) {
    if (g_cfg.frame_limit_fps <= 0 || bridge_frame_limit_timer) return;
    typedef HANDLE (WINAPI *CreateWaitableTimerExWFn)(LPSECURITY_ATTRIBUTES, LPCWSTR, DWORD, DWORD);
    HMODULE kernel = GetModuleHandleW(L"kernel32.dll");
    CreateWaitableTimerExWFn createEx = kernel
        ? (CreateWaitableTimerExWFn)GetProcAddress(kernel, "CreateWaitableTimerExW") : NULL;
    if (createEx) {
        bridge_frame_limit_timer = createEx(NULL, NULL, 0x00000002, TIMER_ALL_ACCESS);
        bridge_frame_limit_high_res = bridge_frame_limit_timer != NULL;
    }
    if (!bridge_frame_limit_timer) {
        typedef HANDLE (WINAPI *CreateWaitableTimerWFn)(LPSECURITY_ATTRIBUTES, BOOL, LPCWSTR);
        CreateWaitableTimerWFn createBasic = kernel
            ? (CreateWaitableTimerWFn)GetProcAddress(kernel, "CreateWaitableTimerW") : NULL;
        if (createBasic) bridge_frame_limit_timer = createBasic(NULL, FALSE, NULL);
    }
    if (bridge_frame_limit_high_res)
        Log("frame limiter: high-resolution waitable timer enabled for %d FPS", g_cfg.frame_limit_fps);
    else if (bridge_frame_limit_timer)
        Log("frame limiter: standard waitable timer enabled for %d FPS; platform timer resolution may limit precision", g_cfg.frame_limit_fps);
    else
        Log("frame limiter: waitable timer unavailable; Sleep fallback enabled for %d FPS", g_cfg.frame_limit_fps);
}

static void BridgeFrameLimitStop(void) {
    if (bridge_frame_limit_timer) CloseHandle(bridge_frame_limit_timer);
    bridge_frame_limit_timer = NULL;
    bridge_frame_limit_high_res = FALSE;
    if (bridge_frame_counter_shared) UnmapViewOfFile((const void *)bridge_frame_counter_shared);
    bridge_frame_counter_shared = NULL;
    if (bridge_frame_counter_mapping) CloseHandle(bridge_frame_counter_mapping);
    bridge_frame_counter_mapping = NULL;
}

static void BridgeFrameLimitWait(void) {
    int target = g_cfg.frame_limit_fps;
    static int previousTarget;
    if (target > 60) {
        BOOL book = InterlockedExchange(&bridge_book_frame, 0) != 0;
        if (bridge_native_frame_sleep_frequency &&
            (book || !BridgeLivePlayerReady((BYTE *)GetModuleHandleW(NULL))))
            target = 60;
    }
    if (target != previousTarget) {
        previousTarget = target;
        bridge_frame_limit_next = 0;
        if (g_cfg.frame_limit_fps > 60)
            Log("frame limiter: active cap %d FPS (configured %d)", target, g_cfg.frame_limit_fps);
    }
    LARGE_INTEGER now, frequency;
    if (target < 1 || target > 240 || !QueryPerformanceCounter(&now)) return;
    /* VSync already limits completed Presents to the adapter refresh. Avoid a
     * second wait when the requested cap cannot further constrain that rate. */
    if (bridge_frame_limit_vsync_active && bridge_frame_limit_refresh_hz > 0 &&
        target >= (int)bridge_frame_limit_refresh_hz) {
        bridge_frame_limit_next = 0;
        if (InterlockedCompareExchange(&bridge_frame_limit_vsync_bypass_logged, 1, 0) == 0)
            Log("frame limiter: %d FPS cap is at or above the synchronized %u Hz display; VSync is pacing Presents",
                target, bridge_frame_limit_refresh_hz);
        return;
    }
    if (bridge_frame_limit_frequency == 0) {
        if (!QueryPerformanceFrequency(&frequency) || frequency.QuadPart <= 0) return;
        bridge_frame_limit_frequency = frequency.QuadPart;
    }
    /* QPC deadlines are measured in counter ticks. Dividing the frequency by
     * FPS gives ticks per frame; multiplying by 1000 here would wait 1000x too long. */
    LONGLONG period = (bridge_frame_limit_frequency + target / 2) / target;
    if (period <= 0) return;
    if (bridge_frame_limit_next == 0) {
        bridge_frame_limit_next = now.QuadPart + period;
        Log("frame limiter: pacing at %d FPS (%lld QPC ticks per frame)", target, period);
        return;
    }
    LONGLONG deadline = bridge_frame_limit_next;
    /* A late game/GPU frame has already consumed this pacing interval.
     * Rebase without another full wait; the next frame gets a fresh deadline.
     * Adding a period here penalizes workloads already slower than the cap. */
    if (now.QuadPart > deadline + period) deadline = now.QuadPart;
    while (now.QuadPart < deadline) {
        LONGLONG remaining = deadline - now.QuadPart;
        if (bridge_frame_limit_timer && remaining > bridge_frame_limit_frequency / 20000) {
            LONGLONG units100ns = remaining * 10000000 / bridge_frame_limit_frequency;
            LARGE_INTEGER due;
            due.QuadPart = - (units100ns > 0 ? units100ns : 1);
            if (SetWaitableTimer(bridge_frame_limit_timer, &due, 0, NULL, NULL, FALSE)) {
                DWORD timeoutMs = (DWORD)(units100ns / 10000) + 100;
                if (timeoutMs > 2000) timeoutMs = 2000;
                DWORD waitResult = WaitForSingleObject(bridge_frame_limit_timer, timeoutMs);
                if (waitResult != WAIT_OBJECT_0) {
                    if (InterlockedCompareExchange(&bridge_frame_limit_wait_timeout_logged, 1, 0) == 0)
                        Log("frame limiter: waitable timer did not signal within %lu ms (wait=%lu); recovering the frame deadline",
                            (unsigned long)timeoutMs, (unsigned long)waitResult);
                    if (waitResult == WAIT_FAILED) CancelWaitableTimer(bridge_frame_limit_timer);
                    Sleep(1);
                }
            } else {
                if (InterlockedCompareExchange(&bridge_frame_limit_wait_timeout_logged, 1, 0) == 0)
                    Log("frame limiter: SetWaitableTimer failed (error=%lu); using short fallback waits",
                        (unsigned long)GetLastError());
                Sleep(1);
            }
        } else if (remaining > bridge_frame_limit_frequency / 1000) {
            Sleep(1);
        } else {
            SwitchToThread();
        }
        if (!QueryPerformanceCounter(&now)) break;
    }
    bridge_frame_limit_next = deadline + period;
}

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
    static const BYTE letterA[7] = {0x0e,0x11,0x11,0x1f,0x11,0x11,0x11};
    static const BYTE letterD[7] = {0x1e,0x11,0x11,0x11,0x11,0x11,0x1e};
    static const BYTE letterE[7] = {0x1f,0x10,0x10,0x1e,0x10,0x10,0x1f};
    static const BYTE letterG[7] = {0x0e,0x11,0x10,0x17,0x11,0x11,0x0f};
    static const BYTE letterI[7] = {0x0e,0x04,0x04,0x04,0x04,0x04,0x0e};
    static const BYTE letterM[7] = {0x11,0x1b,0x15,0x15,0x11,0x11,0x11};
    static const BYTE letterN[7] = {0x11,0x19,0x15,0x13,0x11,0x11,0x11};
    static const BYTE letterO[7] = {0x0e,0x11,0x11,0x11,0x11,0x11,0x0e};
    static const BYTE letterR[7] = {0x1e,0x11,0x11,0x1e,0x14,0x12,0x11};
    static const BYTE letterT[7] = {0x1f,0x04,0x04,0x04,0x04,0x04,0x04};
    static const BYTE letterU[7] = {0x11,0x11,0x11,0x11,0x11,0x11,0x0e};
    static const BYTE slash[7] = {0x01,0x02,0x02,0x04,0x08,0x08,0x10};
    static const BYTE leftArrow[7] = {0x02,0x04,0x08,0x10,0x08,0x04,0x02};
    static const BYTE rightArrow[7] = {0x08,0x04,0x02,0x01,0x02,0x04,0x08};
    static const BYTE leftBracket[7] = {0x0c,0x08,0x08,0x08,0x08,0x08,0x0c};
    static const BYTE rightBracket[7] = {0x06,0x02,0x02,0x02,0x02,0x02,0x06};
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
    if (character == 'A') return letterA;
    if (character == 'D') return letterD;
    if (character == 'E') return letterE;
    if (character == 'G') return letterG;
    if (character == 'I') return letterI;
    if (character == 'M') return letterM;
    if (character == 'N') return letterN;
    if (character == 'O') return letterO;
    if (character == 'R') return letterR;
    if (character == 'T') return letterT;
    if (character == 'U') return letterU;
    if (character == '/') return slash;
    if (character == '<') return leftArrow;
    if (character == '>') return rightArrow;
    if (character == '[') return leftBracket;
    if (character == ']') return rightBracket;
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
    x = 8 * scale;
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

/* The item chooser uses process-local extra entries and therefore needs an
 * unmistakable paging hint in the game itself.  The notice file remains useful
 * for diagnostics, but is not consumed by the desktop app.  Draw the hint only
 * while the native chooser renderer has been seen recently. */
static void BridgeSelectorDrawPageHint(IDirect3DDevice9 *device) {
    char text[48];
    UINT length, scale, x, y, textWidth, textHeight, count = 0;
    unsigned pages = BridgeSelectorPageCount();
    IDirect3DStateBlock9 *state = bridge_fps_state_block;
    if (!device || device != bridge_fps_device || !state ||
        pages <= 1 || !BridgeSelectorMenuRecentlyRendered() ||
        !bridge_fps_width || !bridge_fps_height || !BridgeFpsIsBackBuffer(device)) return;
    if (FAILED(IDirect3DStateBlock9_Capture(state))) return;

    _snprintf_s(text, sizeof(text), _TRUNCATE, "[ %u/%u ]",
        BridgeSelectorPage() + 1, pages);
    length = (UINT)strlen(text);
    scale = bridge_fps_height / 360;
    if (scale < 2) scale = 2;
    if (scale > 6) scale = 6;
    textWidth = (length * 6 - 1) * scale;
    textHeight = 7 * scale;
    x = textWidth < bridge_fps_width
        ? (bridge_fps_width - textWidth) / 2
        : 8 * scale;
    y = bridge_fps_height > textHeight + 24 * scale
        ? bridge_fps_height - textHeight - 18 * scale
        : (g_cfg.fps_counter ? 22 : 8) * scale;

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
    BridgeFpsAddVertex(&background[0], left, top, D3DCOLOR_ARGB(200, 0, 0, 0));
    BridgeFpsAddVertex(&background[1], right, top, D3DCOLOR_ARGB(200, 0, 0, 0));
    BridgeFpsAddVertex(&background[2], left, bottom, D3DCOLOR_ARGB(200, 0, 0, 0));
    BridgeFpsAddVertex(&background[3], right, bottom, D3DCOLOR_ARGB(200, 0, 0, 0));
    IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLESTRIP, 2,
        background, sizeof(BridgeFpsVertex));

    for (UINT column = 0; column < length; ++column) {
        const BYTE *glyph = BridgeFpsGlyph(text[column]);
        for (UINT row = 0; row < 7; ++row) {
            for (UINT pixel = 0; pixel < 5; ++pixel) {
                if ((glyph[row] & (1u << (4 - pixel))) != 0)
                    BridgeFpsAddRect(bridge_fps_vertices, &count,
                        (float)x + (column * 6 + pixel) * scale,
                        (float)y + row * scale,
                        (float)scale, (float)scale, D3DCOLOR_ARGB(255, 255, 213, 125));
            }
        }
    }
    if (count)
        IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLELIST, count / 3,
            bridge_fps_vertices, sizeof(BridgeFpsVertex));
    IDirect3DStateBlock9_Apply(state);
}

static ULONGLONG BridgeFrameFileTimeTicks(FILETIME value) {
    ULARGE_INTEGER ticks;
    ticks.LowPart = value.dwLowDateTime;
    ticks.HighPart = value.dwHighDateTime;
    return ticks.QuadPart;
}

static BOOL BridgeFrameThreadCpuTicks(HANDLE thread, ULONGLONG *ticks) {
    FILETIME created, exited, kernel, user;
    if (!thread || !ticks || !GetThreadTimes(thread, &created, &exited, &kernel, &user)) return FALSE;
    *ticks = BridgeFrameFileTimeTicks(kernel) + BridgeFrameFileTimeTicks(user);
    return TRUE;
}

/* This process-local observer keeps running when the game/render thread is
 * blocked inside the limiter or D3D Present. It also samples CPU time for the
 * thread that calls Present, so a stall can be distinguished as busy work or
 * mostly waiting without changing frame pacing or game state. */
static DWORD WINAPI BridgeFrameWatchdogThread(void *unused) {
    (void)unused;
    HANDLE process = GetCurrentProcess();
    HANDLE renderThread = NULL;
    DWORD renderThreadId = 0;
    DWORD cpuBaselineProgressTick = 0;
    ULONGLONG cpuBaselineTicks = 0;
    BOOL haveCpuBaseline = FALSE;
    DWORD sampleWindowTick = GetTickCount();
    DWORD sampleWindowThreadId = 0;
    DWORD sampleWindowFrames = (DWORD)InterlockedCompareExchange(&bridge_fps_present_completion_count, 0, 0);
    ULONGLONG sampleWindowCpuTicks = 0;
    BOOL sampleWindowCpuAvailable = FALSE;
    BridgeWindowWatchState windowObservation = {0};
    while (WaitForSingleObject(process, 250) == WAIT_TIMEOUT) {
        DWORD now = GetTickCount();
        LONG phase = InterlockedCompareExchange(&bridge_fps_present_phase, 0, 0);
        DWORD phaseTick = (DWORD)InterlockedCompareExchange(&bridge_fps_present_phase_tick, 0, 0);
        DWORD lastProgress = (DWORD)InterlockedCompareExchange(&bridge_fps_last_progress_tick, 0, 0);
        DWORD lastLog = (DWORD)InterlockedCompareExchange(&bridge_fps_watchdog_last_log_tick, 0, 0);
        DWORD observedThreadId = (DWORD)InterlockedCompareExchange(&bridge_fps_present_thread_id, 0, 0);
        DWORD lastPresentResult = (DWORD)InterlockedCompareExchange(&bridge_fps_last_present_hresult, 0, 0);
        ULONGLONG cpuNowTicks = 0;
        DWORD cpuMs = 0;
        DWORD cpuWallAge = now - lastProgress;
        BOOL cpuAvailable = FALSE;
        BridgePollWindowObservation(&windowObservation, now, phase, cpuWallAge, observedThreadId,
            (DWORD)InterlockedCompareExchange(&bridge_fps_present_completion_count, 0, 0),
            lastPresentResult);

        if (observedThreadId != renderThreadId) {
            if (renderThread) CloseHandle(renderThread);
            renderThread = NULL;
            renderThreadId = observedThreadId;
            haveCpuBaseline = FALSE;
            if (renderThreadId)
                renderThread = OpenThread(THREAD_QUERY_INFORMATION, FALSE, renderThreadId);
            sampleWindowTick = now;
            sampleWindowThreadId = renderThreadId;
            sampleWindowFrames = (DWORD)InterlockedCompareExchange(&bridge_fps_present_completion_count, 0, 0);
            sampleWindowCpuTicks = 0;
            sampleWindowCpuAvailable = FALSE;
        }
        if (BridgeFrameThreadCpuTicks(renderThread, &cpuNowTicks)) {
            cpuAvailable = TRUE;
            if (!haveCpuBaseline || cpuBaselineProgressTick != lastProgress) {
                cpuBaselineTicks = cpuNowTicks;
                cpuBaselineProgressTick = lastProgress;
                haveCpuBaseline = TRUE;
            } else if (cpuNowTicks >= cpuBaselineTicks) {
                ULONGLONG elapsedCpuMs = (cpuNowTicks - cpuBaselineTicks) / 10000;
                cpuMs = elapsedCpuMs > 0xFFFFFFFFULL ? 0xFFFFFFFFUL : (DWORD)elapsedCpuMs;
            }
        } else {
            haveCpuBaseline = FALSE;
            cpuBaselineProgressTick = lastProgress;
        }
        if (observedThreadId != sampleWindowThreadId) {
            sampleWindowThreadId = observedThreadId;
            sampleWindowTick = now;
            sampleWindowFrames = (DWORD)InterlockedCompareExchange(&bridge_fps_present_completion_count, 0, 0);
            sampleWindowCpuTicks = 0;
            sampleWindowCpuAvailable = FALSE;
        }
        if (cpuAvailable && !sampleWindowCpuAvailable) {
            sampleWindowCpuTicks = cpuNowTicks;
            sampleWindowCpuAvailable = TRUE;
        }
        DWORD sampleElapsed = now - sampleWindowTick;
        if (sampleElapsed >= 5000) {
            DWORD completedFrames = (DWORD)InterlockedCompareExchange(&bridge_fps_present_completion_count, 0, 0);
            DWORD frameDelta = completedFrames - sampleWindowFrames;
            DWORD averageFps = (DWORD)(((ULONGLONG)frameDelta * 1000ULL + sampleElapsed / 2) / sampleElapsed);
            DWORD sampleCpuMs = cpuAvailable && sampleWindowCpuAvailable && cpuNowTicks >= sampleWindowCpuTicks
                ? (DWORD)((cpuNowTicks - sampleWindowCpuTicks) / 10000ULL) : 0;
            if (averageFps < 45 && (g_cfg.frame_limit_fps == 0 || g_cfg.frame_limit_fps >= 45))
                Log("frame diagnostics: low throughput: %lu successful Presents / %lu ms (~%lu FPS), render_thread_cpu=%s:%lu ms, last_present_hr=0x%08lX, fps_limit=%d vsync=%d",
                    (unsigned long)frameDelta, (unsigned long)sampleElapsed, (unsigned long)averageFps,
                    cpuAvailable && sampleWindowCpuAvailable ? "sampled" : "unavailable",
                    (unsigned long)sampleCpuMs, (unsigned long)lastPresentResult,
                    g_cfg.frame_limit_fps, g_cfg.vsync);
            sampleWindowTick = now;
            sampleWindowFrames = completedFrames;
            sampleWindowCpuTicks = cpuNowTicks;
            sampleWindowCpuAvailable = cpuAvailable;
        }
        DWORD age = phase ? now - phaseTick : now - lastProgress;
        DWORD threshold = phase ? 1000 : 3000;
        if (age < threshold || (lastLog && now - lastLog < 5000)) continue;
        InterlockedExchange(&bridge_fps_watchdog_last_log_tick, (LONG)now);
        const char *cpuDetail = cpuAvailable ? "sampled" : "unavailable";
        if (phase == 1)
            Log("frame watchdog: Present thread has not left the frame limiter for %lu ms (render_thread_cpu=%s:%lu ms over %lu ms, last_present_hr=0x%08lX, fps_limit=%d vsync=%d)",
                (unsigned long)age, cpuDetail, (unsigned long)cpuMs, (unsigned long)cpuWallAge,
                (unsigned long)lastPresentResult, g_cfg.frame_limit_fps, g_cfg.vsync);
        else if (phase == 2)
            Log("frame watchdog: original D3D Present has not returned for %lu ms (render_thread_cpu=%s:%lu ms over %lu ms, last_present_hr=0x%08lX, fps_limit=%d vsync=%d)",
                (unsigned long)age, cpuDetail, (unsigned long)cpuMs, (unsigned long)cpuWallAge,
                (unsigned long)lastPresentResult, g_cfg.frame_limit_fps, g_cfg.vsync);
        else
            Log("frame watchdog: no Present completion for %lu ms; game/render work before Present may be stalled (render_thread_cpu=%s:%lu ms over %lu ms, last_present_hr=0x%08lX, fps_limit=%d vsync=%d)",
                (unsigned long)age, cpuDetail, (unsigned long)cpuMs, (unsigned long)cpuWallAge,
                (unsigned long)lastPresentResult, g_cfg.frame_limit_fps, g_cfg.vsync);
    }
    if (renderThread) CloseHandle(renderThread);
    return 0;
}

static void BridgeFrameWatchdogStart(void) {
    if (!g_cfg.log || (!g_cfg.fps_counter && g_cfg.frame_limit_fps <= 0 && !g_cfg.frame_counter) ||
        InterlockedCompareExchange(&bridge_fps_watchdog_started, 1, 0) != 0) return;
    InterlockedExchange(&bridge_fps_last_progress_tick, (LONG)GetTickCount());
    HANDLE thread = CreateThread(NULL, 0, BridgeFrameWatchdogThread, NULL, 0, NULL);
    if (!thread) {
        InterlockedExchange(&bridge_fps_watchdog_started, 0);
        Log("frame watchdog: unable to start observer thread (error=%lu)", (unsigned long)GetLastError());
        return;
    }
    CloseHandle(thread);
    Log("frame watchdog: observing limiter and D3D Present progress");
}

/* Custom inventory artwork belongs to the live gameplay HUD only. During a
 * level transition Pitfall can retain the old player pointer while replacing
 * the world; requiring the player's world to match the committed controller
 * prevents the page additions from leaking onto loading screens. */
static BOOL BridgeFpsCustomInventoryHudReady(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeLivePlayerReady(base) ||
        !BridgeRange(base + 0x517034, sizeof(BYTE *), FALSE)) return FALSE;
    const BYTE *worldOwner = (const BYTE *)(uintptr_t)0x917028;
    if (!BridgeRange(worldOwner, 0x64, FALSE) || worldOwner[0x5c] != 0) return FALSE;
    BYTE *player = *(BYTE **)(base + 0x517034);
    if (!BridgeRange(player, 0x10, FALSE)) return FALSE;
    const BYTE *world = NULL;
    DWORD worldKey = BridgeTimingReadWorld(worldOwner, &world);
    return worldKey && world && *(const BYTE *const *)(player + 0x0c) == world;
}

static HRESULT STDMETHODCALLTYPE BridgeFpsEndScene(IDirect3DDevice9 *device) {
    if (device == bridge_fps_device) {
        BridgeSelectorPollPageKeys();
        BridgeLiveDebugPump(device);
        BridgePortalVisualPump(device);
        if (BridgeInstanceBoundsNeedsCamera())
            BridgeInstanceBoundsDraw(device);
        if (g_cfg.fps_counter) BridgeFpsDraw(device);
        if (bridge_chooser_icon_count && BridgeFpsIsBackBuffer(device))
            BridgeChooserDrawArtwork(device, bridge_fps_state_block, bridge_fps_width, bridge_fps_height);
        BridgeSelectorDrawPageHint(device);
        if (BridgeFpsCustomInventoryHudReady()) {
            BridgeCrystalDrawWheelIcon(device, bridge_fps_width, bridge_fps_height);
            BridgePuscaDrawWheelIcons(device, bridge_fps_width, bridge_fps_height);
        }
    }
    return bridge_fps_real_end_scene(device);
}

static HRESULT STDMETHODCALLTYPE BridgeFpsPresent(IDirect3DDevice9 *device,
    const RECT *source, const RECT *destination, HWND overrideWindow, const RGNDATA *dirtyRegion) {
    LARGE_INTEGER entry = { 0 }, presentStart = { 0 }, presentEnd = { 0 };
    static LONGLONG driverTicks;
    static unsigned driverPresents;
    static BOOL bookOpen;
    static unsigned bookMissingFrames;
    static LONGLONG bookMissingSince;
    if (device == bridge_fps_device) {
        InterlockedExchange(&bridge_fps_present_thread_id, (LONG)GetCurrentThreadId());
        InterlockedExchange(&bridge_fps_present_phase_tick, (LONG)GetTickCount());
        InterlockedExchange(&bridge_fps_present_phase, 1);
        if (!bridge_fps_diagnostic_frequency) {
            LARGE_INTEGER frequency;
            if (QueryPerformanceFrequency(&frequency) && frequency.QuadPart > 0)
                bridge_fps_diagnostic_frequency = frequency.QuadPart;
        }
        if (bridge_fps_diagnostic_frequency && QueryPerformanceCounter(&entry)) {
            if (bridge_frame_counter_shared) {
                BOOL bookDrawn = InterlockedExchange(&bridge_book_timing_frame, 0) != 0;
                if (bookDrawn) {
                    bookMissingFrames = 0;
                    if (!bookOpen) {
                        bookOpen = TRUE;
                        InterlockedExchange64(bridge_frame_counter_shared + 1, (entry.QuadPart << 1) | 1);
                    }
                } else if (bookOpen) {
                    if (!bookMissingFrames++) bookMissingSince = entry.QuadPart;
                    if (bookMissingFrames >= 3) {
                        bookOpen = FALSE;
                        InterlockedExchange64(bridge_frame_counter_shared + 1, bookMissingSince << 1);
                    }
                }
            }
            if (bridge_fps_last_present_entry &&
                entry.QuadPart - bridge_fps_last_present_entry > bridge_fps_diagnostic_frequency * 2 &&
                (!bridge_fps_last_diagnostic_log ||
                 entry.QuadPart - bridge_fps_last_diagnostic_log > bridge_fps_diagnostic_frequency * 5)) {
                double gapSeconds = (double)(entry.QuadPart - bridge_fps_last_present_entry) /
                    (double)bridge_fps_diagnostic_frequency;
                Log("frame diagnostics: %.3f seconds between Present entries; render work or the previous Present stalled",
                    gapSeconds);
                bridge_fps_last_diagnostic_log = entry.QuadPart;
            }
            bridge_fps_last_present_entry = entry.QuadPart;
        }
        LARGE_INTEGER pacingStart = { 0 }, pacingEnd = { 0 };
        if (g_cfg.frame_limit_fps > 0 && bridge_fps_diagnostic_frequency)
            QueryPerformanceCounter(&pacingStart);
        BridgeFrameLimitWait();
        InterlockedExchange(&bridge_fps_present_phase_tick, (LONG)GetTickCount());
        InterlockedExchange(&bridge_fps_present_phase, 2);
        if (pacingStart.QuadPart && QueryPerformanceCounter(&pacingEnd) &&
            pacingEnd.QuadPart - pacingStart.QuadPart > bridge_fps_diagnostic_frequency / 4 &&
            (!bridge_fps_last_pacing_log ||
             pacingEnd.QuadPart - bridge_fps_last_pacing_log > bridge_fps_diagnostic_frequency * 5)) {
            double waitSeconds = (double)(pacingEnd.QuadPart - pacingStart.QuadPart) /
                (double)bridge_fps_diagnostic_frequency;
            Log("frame diagnostics: frame limiter wait took %.3f seconds", waitSeconds);
            bridge_fps_last_pacing_log = pacingEnd.QuadPart;
        }
        if (g_cfg.frame_limit_fps > 60 && entry.QuadPart && bridge_fps_diagnostic_frequency) {
            static LONGLONG sampleStart, limiterTicks;
            static unsigned presents;
            static ULONGLONG previousCpu;
            static DWORD previousThread;
            static BOOL haveCpuSample;
            if (!sampleStart) sampleStart = entry.QuadPart;
            ++presents;
            if (pacingEnd.QuadPart >= pacingStart.QuadPart)
                limiterTicks += pacingEnd.QuadPart - pacingStart.QuadPart;
            LONGLONG elapsed = entry.QuadPart - sampleStart;
            if (elapsed >= bridge_fps_diagnostic_frequency * 5) {
                double seconds = (double)elapsed / bridge_fps_diagnostic_frequency;
                LONG inputTicks = InterlockedExchange(&bridge_game_input_ticks, 0);
                LONG helperUs = InterlockedExchange(&bridge_helper_update_us, 0);
                LONG worldUs = InterlockedExchange(&bridge_world_update_us, 0);
                Log("high FPS work: Gizmo frame update=%.2f ms/frame world dispatch=%.2f ms/frame",
                    helperUs / 1000.0 / presents, worldUs / 1000.0 / presents);
                if (bridge_world_clock_frequency) {
                    LONG updates = InterlockedExchange(&bridge_world_updates, 0);
                    LONG adjusted = InterlockedExchange(&bridge_world_delta_adjusted, 0);
                    Log("world pacing experiment: updates=%.1f/s delta adjusted=%.1f/s",
                        updates / seconds, adjusted / seconds);
                }
                if (bridge_native_frame_sleep_frequency) {
                    LONG sleeps = InterlockedExchange(&bridge_native_frame_sleeps, 0);
                    LONG requested = InterlockedExchange(&bridge_native_frame_sleep_requested_ms, 0);
                    LONG elapsedUs = InterlockedExchange(&bridge_native_frame_sleep_elapsed_us, 0);
                    Log("high FPS native wait: Sleep requests=%.1f/s requested=%.2f ms/frame elapsed=%.2f ms/frame",
                        sleeps / seconds, (double)requested / presents, elapsedUs / 1000.0 / presents);
                }
                FILETIME created, exited, kernel, user;
                DWORD thread = GetCurrentThreadId();
                if (GetThreadTimes(GetCurrentThread(), &created, &exited, &kernel, &user)) {
                    ULONGLONG cpu = (((ULONGLONG)kernel.dwHighDateTime << 32) | kernel.dwLowDateTime) +
                                    (((ULONGLONG)user.dwHighDateTime << 32) | user.dwLowDateTime);
                    if (haveCpuSample && previousThread == thread && cpu >= previousCpu)
                        Log("high FPS CPU: Present thread=%lu CPU=%.2f ms/frame wall=%.2f ms/frame",
                            (unsigned long)thread, (double)(cpu - previousCpu) / 10000.0 / presents,
                            seconds * 1000.0 / presents);
                    previousCpu = cpu;
                    previousThread = thread;
                    haveCpuSample = TRUE;
                } else haveCpuSample = FALSE;
                Log("high FPS: cap=%d sync=%d display=%u Hz Present calls=%.1f/s engine input polls=%.1f/s limiter wait=%.2f ms/frame D3D Present=%.2f ms/frame",
                    g_cfg.frame_limit_fps, (int)bridge_frame_limit_vsync_active,
                    bridge_frame_limit_refresh_hz, presents / seconds, inputTicks / seconds,
                    (double)limiterTicks * 1000.0 / bridge_fps_diagnostic_frequency / presents,
                    driverPresents ? (double)driverTicks * 1000.0 / bridge_fps_diagnostic_frequency / driverPresents : 0.0);
                driverTicks = 0;
                driverPresents = 0;
                presents = 0;
                limiterTicks = 0;
                sampleStart = entry.QuadPart;
            }
        }
        if (g_cfg.fps_counter) BridgeFpsUpdate();
        if (bridge_fps_diagnostic_frequency) QueryPerformanceCounter(&presentStart);
    }
    HRESULT result = bridge_fps_real_present(device, source, destination, overrideWindow, dirtyRegion);
    if (device == bridge_fps_device && g_cfg.frame_limit_fps > 60 &&
        presentStart.QuadPart && QueryPerformanceCounter(&presentEnd)) {
        driverTicks += presentEnd.QuadPart - presentStart.QuadPart;
        ++driverPresents;
    }
    if (device == bridge_fps_device && bridge_fps_diagnostic_frequency && presentStart.QuadPart &&
        QueryPerformanceCounter(&presentEnd) &&
        presentEnd.QuadPart - presentStart.QuadPart > bridge_fps_diagnostic_frequency / 4 &&
        (!bridge_fps_last_diagnostic_log ||
         presentEnd.QuadPart - bridge_fps_last_diagnostic_log > bridge_fps_diagnostic_frequency * 5)) {
        double presentSeconds = (double)(presentEnd.QuadPart - presentStart.QuadPart) /
            (double)bridge_fps_diagnostic_frequency;
        Log("frame diagnostics: original D3D Present took %.3f seconds", presentSeconds);
        bridge_fps_last_diagnostic_log = presentEnd.QuadPart;
    }
    if (device == bridge_fps_device) {
        InterlockedExchange(&bridge_fps_last_progress_tick, (LONG)GetTickCount());
        InterlockedExchange(&bridge_fps_present_phase, 0);
    }
    if (device == bridge_fps_device) {
        InterlockedExchange(&bridge_fps_last_present_hresult, (LONG)result);
        if (SUCCEEDED(result)) {
            InterlockedIncrement(&bridge_fps_present_completion_count);
            if (bridge_frame_counter_shared) InterlockedIncrement64(bridge_frame_counter_shared);
        }
    }
    return result;
}

static void BridgeInstallFpsOverlay(IDirect3DDevice9 *device, UINT width, UINT height) {
    const BOOL debug = !g_cfg.performance_baseline;
    BridgePortalVisualStart();
    const BOOL endScene = g_cfg.fps_counter || debug || bridge_crystal_native_registry_installed || bridge_portal_visual != NULL;
    if (!device) return;
    /* Presence of this PID-scoped channel tells Gizmo that the native helper
       reached a real D3D device. It does not claim that gameplay is loaded. */
    BridgeLiveDebugStart();
    if (!endScene && g_cfg.frame_limit_fps <= 0 && !g_cfg.frame_counter) return;
    if (g_cfg.frame_limit_fps > 0) BridgeFrameLimitStart();
    IDirect3DDevice9Vtbl *vtable = device->lpVtbl;
    const size_t vtableBytes = sizeof(struct IDirect3DDevice9Vtbl);
    if (!vtable || !BridgeRange(vtable, vtableBytes, FALSE)) {
        Log("FPS overlay: original D3D9 vtable is unreadable");
        return;
    }
    if (bridge_fps_vtable == vtable && vtable->Present == BridgeFpsPresent &&
        (!endScene || vtable->EndScene == BridgeFpsEndScene)) {
        bridge_fps_width = width;
        bridge_fps_height = height;
        if (g_cfg.frame_counter) BridgeFrameCounterStart();
        return;
    }
    if (vtable->EndScene == BridgeFpsEndScene || vtable->Present == BridgeFpsPresent) {
        Log("FPS overlay: refusing a partially hooked D3D9 vtable");
        return;
    }
    BridgeFpsEndSceneFn originalEndScene = vtable->EndScene;
    BridgeFpsPresentFn originalPresent = vtable->Present;
    if (!originalPresent || (endScene && !originalEndScene)) {
        Log("FPS overlay/limiter: Direct3D hook setup failed");
        return;
    }
    if (endScene) {
        HRESULT stateBlockResult = IDirect3DDevice9_CreateStateBlock(
            device, D3DSBT_ALL, &bridge_fps_state_block);
        if (FAILED(stateBlockResult)) {
            Log("D3D overlay state block unavailable (hr=0x%08lx)",
                (unsigned long)stateBlockResult);
            if (g_cfg.fps_counter) return;
        }
    }

    DWORD oldProtect = 0, ignored = 0;
    if (!VirtualProtect(vtable, vtableBytes, PAGE_EXECUTE_READWRITE, &oldProtect)) {
        if (bridge_fps_state_block) IDirect3DStateBlock9_Release(bridge_fps_state_block);
        bridge_fps_state_block = NULL;
        Log("FPS overlay: original vtable could not be patched (error=%lu)",
            (unsigned long)GetLastError());
        return;
    }
    if (g_cfg.frame_counter) BridgeFrameCounterStart();
    bridge_fps_real_end_scene = originalEndScene;
    bridge_fps_real_present = originalPresent;
    bridge_fps_device = device;
    bridge_fps_vtable = vtable;
    bridge_fps_width = width;
    bridge_fps_height = height;
    if (endScene) vtable->EndScene = BridgeFpsEndScene;
    vtable->Present = BridgeFpsPresent;
    BOOL protectionRestored = VirtualProtect(vtable, vtableBytes, oldProtect, &ignored);
    FlushInstructionCache(GetCurrentProcess(), vtable, vtableBytes);
    if (!protectionRestored)
        Log("FPS overlay: warning: original vtable protection could not be restored (error=%lu)",
            (unsigned long)GetLastError());
    Log("D3D9 pacing hook: Present patched at %p; overlay=%d frameLimit=%d; EndScene overlay=%s bounds=%d; vtable identity preserved at %ux%u",
        (void *)vtable, g_cfg.fps_counter, g_cfg.frame_limit_fps,
        endScene ? "on" : "off", debug,
        (unsigned)width, (unsigned)height);
    BridgeFrameWatchdogStart();
}

#endif
