/*
 * gizmo86-d3d9-proxy
 *
 * Gives *Pitfall: The Lost Expedition* windowed mode and arbitrary resolutions.
 *
 * WHY THIS EXISTS. The game requests exclusive fullscreen at a fixed 1600x1200 and
 * offers exactly five resolutions (docs/GAME-RUNTIME.md § 4). Its executable is
 * packed - .text entropy 7.943 of 8.0, importing only kernel32.dll - so it can be
 * neither rebuilt nor usefully patched. But it resolves "d3d9.dll" by plain name,
 * so a DLL placed beside it is the one that loads (GAME-RUNTIME.md § 3). That is
 * the only lever available, and it needs no change to any game file.
 *
 * HOW IT WORKS, per the Phase A measurement (GAME-RUNTIME.md § 8): the engine calls
 * Direct3DCreate9 - never the Ex interface - and calls CreateDevice exactly once,
 * never calling Reset. So the presentation mode and size are decided in a single
 * call, and this proxy rewrites a LOCAL COPY of D3DPRESENT_PARAMETERS there. The
 * engine keeps its format, swap effect and depth stencil; only Windowed and the
 * backbuffer size are ours. No IDirect3DDevice9 wrapper is involved, which is where
 * a D3D9 wrapper normally gets expensive.
 *
 * VTABLE ORDER IS MEASURED, NOT ASSUMED. CreateDevice is vtable slot 16, established
 * by sweeping slots 3..20 one process per slot. Every one of the 17 slots has an
 * explicit forwarder: copying the real vtable and patching only CreateDevice would
 * hand our address to the real interface as `this` and corrupt it.
 *
 * CONFIG, gizmo86-d3d9.ini beside this DLL:
 *     windowed=1        windowed presentation is always enforced for desktop safety
 *     width=1600        backbuffer width;  0 means the adapter's current mode
 *     height=1200       backbuffer height; 0 means the adapter's current mode
 *     log=1             write gizmo86-d3d9.log next to this DLL (default 1)
 *     engine_display=1  opt-in fingerprinted engine dimensions/focus research fix
 *     camera_aspect=1   correct recognized world-camera aspect (requires engine_display)
 *     fov_scale=1.0     0.5..2.0 view multiplier; 1 preserves game FOV/zoom
 *     ui_scale=1        opt-in centered uniform UI image/text fit (research)
 *     hud_position=modern  move HUD groups outward on widescreen, preserving size
 *     fps_counter=1    draw the optional live FPS overlay
 *
 * NO INI FILE MEANS PURE PASS-THROUGH. That is deliberate: it is how this build was
 * used to measure the engine in the first place, and it stays that way so the
 * measurement can be repeated after any game update.
 *
 * Configured launches stay windowed. If a requested mode is rejected, the helper
 * retries at the adapter's current size with multisampling disabled; it never falls
 * back to the game's exclusive-fullscreen parameters.
 */

#define D3D_DISABLE_9EX
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdarg.h>
#include <string.h>
#include <d3d9.h>
#include <math.h>

/* Opaque: the real IDirect3D9Ex is only ever passed through. */
typedef struct IDirect3D9Ex IDirect3D9Ex;

static HMODULE g_real = NULL;
static HANDLE  g_log  = NULL;
static BOOL    g_log_failed = FALSE;
static CRITICAL_SECTION g_lock;
static HMODULE g_self  = NULL;

typedef struct {
    int windowed;
    int width;
    int height;
    int log;
    int configured;      /* 0 => pass-through, i.e. the measurement build */
    int engine_display;   /* fingerprinted research correction; opt-in */
    int camera_aspect;    /* recognized 3D camera, preserve vertical FOV */
    float fov_scale;      /* tangent-half-angle multiplier; 1 follows game */
    int ui_scale;        /* opt-in uniform image/glyph quad scaling */
    int hud_position;    /* 0 original; 1 aspect-proportional HUD corner translation */
    int image_crop;      /* fullscreen large images preserve proportions */
    int video_crop;      /* Bink crop-to-fill, optional per-clip framing */
    int image_fit;       /* fullscreen images show the complete frame */
    int video_fit;       /* Bink videos show the complete frame */
    int video_scaling;   /* 0 fit, 1 crop, 2 stretch */
    int skip_intro;      /* opt-in bypass for the opening startup movies */
    int fullscreen;      /* 0 off, 1 borderless */
    int fps_counter;     /* opt-in live FPS overlay */
} GzConfig;

typedef struct { const char *name; float anchor_x, anchor_y, aspect; } GzVideoProfile;
static GzVideoProfile g_video_profiles[] = {
    {"001b", .5f, .5f, 0}, {"001", .5f, .5f, 0}, {"001c", .5f, .5f, 0},
    /* Fourth in the observed intro sequence. The encoded raster is 512x448,
     * but the intended display shape is 4:3; Fit must use display aspect. */
    {"002", .5f, .5f, 4.0f / 3.0f}, {"003", .5f, .5f, 0}, {"004", .5f, .5f, 0}
};

static GzConfig g_cfg = { .log = 1, .fov_scale = 1.0f };

static void Log(const char *fmt, ...);   /* forward declaration; defined below */

/* Defined locally rather than linked from d3d9guid/ole32: a proxy that
 * deliberately imports nothing but the kernel should not gain import-table
 * entries in order to compare two GUIDs. */
static const GUID kIID_IUnknown =
    { 0x00000000, 0x0000, 0x0000, { 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 } };
static const GUID kIID_IDirect3D9 =
    { 0x81BDCBCA, 0x64D4, 0x426D, { 0xAE, 0x8D, 0xAD, 0x01, 0x47, 0xF4, 0x27, 0x5C } };

/* ---------------------------------------------------------------- logging */

static void LogDisable(DWORD error, const char *operation) {
    char message[192];
    _snprintf_s(message, sizeof(message), _TRUNCATE,
        "gizmo86 d3d9 proxy: log %s failed (error=%lu)\r\n",
        operation, (unsigned long)error);
    OutputDebugStringA(message);
    if (g_log && g_log != INVALID_HANDLE_VALUE) CloseHandle(g_log);
    g_log = NULL;
    g_log_failed = TRUE;
}

static void Log(const char *fmt, ...) {
    char buf[2048];
    va_list ap;

    if (!g_cfg.log || g_log_failed) return;

    va_start(ap, fmt);
    int n = _vsnprintf_s(buf, sizeof(buf), _TRUNCATE, fmt, ap);
    va_end(ap);
    if (n <= 0) return;

    if (!g_log && g_self) {
        char path[MAX_PATH];
        if (!GetModuleFileNameA(g_self, path, MAX_PATH)) {
            LogDisable(GetLastError(), "module path lookup");
            return;
        }
        char *slash = strrchr(path, '\\');
        if (slash) { *(slash + 1) = '\0'; strcat_s(path, MAX_PATH, "gizmo86-d3d9.log"); }
        else        { strcpy_s(path, MAX_PATH, "gizmo86-d3d9.log"); }

        HANDLE opened = CreateFileA(path, GENERIC_WRITE, FILE_SHARE_READ, NULL,
                                    CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
        if (opened == INVALID_HANDLE_VALUE) {
            LogDisable(GetLastError(), "file open");
            return;
        }
        g_log = opened;

        char head[512];
        int hn = _snprintf_s(head, sizeof(head), _TRUNCATE,
            "gizmo86 d3d9 proxy\r\npid=%lu tick=%lu configured=%d\r\n\r\n",
            (unsigned long)GetCurrentProcessId(), (unsigned long)GetTickCount(),
            g_cfg.configured);
        DWORD headerWritten = 0;
        BOOL headerOk = hn > 0 && WriteFile(g_log, head, (DWORD)hn, &headerWritten, NULL);
        if (!headerOk || headerWritten != (DWORD)hn) {
            DWORD error = headerOk ? ERROR_WRITE_FAULT : (hn > 0 ? GetLastError() : ERROR_WRITE_FAULT);
            LogDisable(error, "header write");
            return;
        }
    }
    if (!g_log || g_log == INVALID_HANDLE_VALUE) return;

    EnterCriticalSection(&g_lock);
    DWORD written = 0;
    BOOL recordOk = WriteFile(g_log, buf, (DWORD)n, &written, NULL);
    DWORD error = recordOk ? ERROR_SUCCESS : GetLastError();
    recordOk = recordOk && written == (DWORD)n;
    if (recordOk) {
        BOOL newlineOk = WriteFile(g_log, "\r\n", 2, &written, NULL);
        if (!newlineOk || written != 2) {
            error = newlineOk ? ERROR_WRITE_FAULT : GetLastError();
            recordOk = FALSE;
        }
    }
    if (!recordOk) {
        LeaveCriticalSection(&g_lock);
        LogDisable(error, "record write");
        return;
    }
    LeaveCriticalSection(&g_lock);
}

/* --------------------------------------------------------- config reading */

static char *Trim(char *s) {
    while (*s == ' ' || *s == '\t') s++;
    size_t n = strlen(s);
    while (n && (s[n-1] == ' ' || s[n-1] == '\t' || s[n-1] == '\r' || s[n-1] == '\n')) s[--n] = '\0';
    return s;
}

static void LoadVideoProfile(const char *key, const char *value) {
    static const char *fields[] = {"anchor_x", "anchor_y", "aspect"};
    for (unsigned n = 0; n < sizeof(g_video_profiles) / sizeof(g_video_profiles[0]); ++n) {
        for (unsigned field = 0; field < 3; ++field) {
            char expected[64];
            _snprintf_s(expected, sizeof(expected), _TRUNCATE, "video_%s_%s", g_video_profiles[n].name, fields[field]);
            if (_stricmp(key, expected)) continue;
            char *end;
            float parsed = strtof(value, &end);
            BOOL valid = end != value && !*end && isfinite(parsed) &&
                (field == 2 ? (parsed == 0 || (parsed >= .1f && parsed <= 10.0f)) : (parsed >= 0 && parsed <= 1));
            if (!valid) { Log("invalid video profile %s; retaining default/current value", key); return; }
            if (field == 0) g_video_profiles[n].anchor_x = parsed;
            else if (field == 1) g_video_profiles[n].anchor_y = parsed;
            else g_video_profiles[n].aspect = parsed;
            return;
        }
    }
}

static void LoadConfig(void) {
    char path[MAX_PATH];
    if (!g_self || !GetModuleFileNameA(g_self, path, MAX_PATH)) return;
    char *slash = strrchr(path, '\\');
    if (!slash) return;
    *(slash + 1) = '\0';
    strcat_s(path, MAX_PATH, "gizmo86-d3d9.ini");

    HANDLE f = CreateFileA(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) {
        Log("no gizmo86-d3d9.ini beside the DLL -> PASS-THROUGH (measurement mode)");
        return;
    }

    char buf[4096];
    DWORD got = 0;
    ReadFile(f, buf, sizeof(buf) - 1, &got, NULL);
    CloseHandle(f);
    buf[got] = '\0';

    g_cfg.windowed = 1;      /* an existing ini means the user asked for windowed */
    g_cfg.configured = 1;

    char *save = NULL;
    for (char *line = strtok_r(buf, "\r\n", &save); line; line = strtok_r(NULL, "\r\n", &save)) {
        char *s = Trim(line);
        if (!*s || *s == '#' || *s == ';') continue;
        char *eq = strchr(s, '=');
        if (!eq) continue;
        *eq = '\0';
        char *key = Trim(s);
        char *val = Trim(eq + 1);

        if      (_stricmp(key, "windowed") == 0) g_cfg.windowed = atoi(val);
        else if (_stricmp(key, "fullscreen") == 0) {
            if (_stricmp(val, "borderless") == 0) g_cfg.fullscreen = 1;
            else if (_stricmp(val, "off") == 0) g_cfg.fullscreen = 0;
            else Log("invalid fullscreen; expected borderless or off");
        }
        else if (_stricmp(key, "width")    == 0) g_cfg.width    = atoi(val);
        else if (_stricmp(key, "height")   == 0) g_cfg.height   = atoi(val);
        else if (_stricmp(key, "log")      == 0) g_cfg.log      = atoi(val);
        else if (_stricmp(key, "engine_display") == 0) g_cfg.engine_display = atoi(val) == 1;
        else if (_stricmp(key, "camera_aspect") == 0) g_cfg.camera_aspect = atoi(val) == 1;
        else if (_stricmp(key, "ui_scale") == 0) g_cfg.ui_scale = atoi(val) == 1;
        else if (_stricmp(key, "hud_position") == 0) {
            if (_stricmp(val, "modern") == 0 || _stricmp(val, "modern_corners") == 0) g_cfg.hud_position = 1;
            else if (_stricmp(val, "original") == 0) g_cfg.hud_position = 0;
            else Log("invalid hud_position; expected original or modern");
        }
        else if (_stricmp(key, "image_crop") == 0) g_cfg.image_crop = atoi(val) == 1;
        else if (_stricmp(key, "video_crop") == 0) g_cfg.video_crop = atoi(val) == 1;
        else if (_stricmp(key, "image_fit") == 0) g_cfg.image_fit = atoi(val) == 1;
        else if (_stricmp(key, "video_fit") == 0) g_cfg.video_fit = atoi(val) == 1;
        else if (_stricmp(key, "skip_intro") == 0) g_cfg.skip_intro = atoi(val) == 1;
        else if (_stricmp(key, "fps_counter") == 0) g_cfg.fps_counter = atoi(val) == 1;
        else if (_stricmp(key, "video_scaling") == 0) {
            if (_stricmp(val, "fit") == 0) g_cfg.video_scaling = 0;
            else if (_stricmp(val, "crop") == 0) g_cfg.video_scaling = 1;
            else if (_stricmp(val, "stretch") == 0) g_cfg.video_scaling = 2;
            else Log("invalid video_scaling; expected fit, crop, or stretch");
        }
        else if (_stricmp(key, "fov_scale") == 0) {
            char *end;
            float scale = strtof(val, &end);
            if (end != val && !*end && isfinite(scale) && scale >= 0.5f && scale <= 2.0f)
                g_cfg.fov_scale = scale;
            else Log("invalid fov_scale; expected 0.5..2.0, retaining %.3f", g_cfg.fov_scale);
        }
        else LoadVideoProfile(key, val);
    }

    Log("config: windowed=%d width=%d height=%d log=%d skip_intro=%d fps_counter=%d hud_position=%s",
        g_cfg.windowed, g_cfg.width, g_cfg.height, g_cfg.log, g_cfg.skip_intro,
        g_cfg.fps_counter,
        g_cfg.hud_position ? "modern" : "original");
}

/* --------------------------------------------------- real library loading */

typedef IDirect3D9*  (WINAPI *PFN_Create9)(UINT);
typedef IDirect3D9Ex*(WINAPI *PFN_Create9Ex)(UINT);

static void LoadReal(void) {
    if (g_real) return;
    char path[MAX_PATH];
    if (!GetSystemDirectoryA(path, MAX_PATH)) return;
    strcat_s(path, MAX_PATH, "\\d3d9.dll");
    g_real = LoadLibraryA(path);
}

/* --------------------------------------------- IDirect3D9 forwarding shim */

typedef struct Proxy9 {
    IDirect3D9  base;   /* MUST be first: this object *is* the IDirect3D9 */
    IDirect3D9 *real;
    LONG        refs;
} Proxy9;

#define REAL(s) (((Proxy9 *)(s))->real)

static const char *FmtName(D3DFORMAT f) {
    switch (f) {
    case D3DFMT_UNKNOWN:     return "UNKNOWN";
    case D3DFMT_A8R8G8B8:    return "A8R8G8B8";
    case D3DFMT_X8R8G8B8:    return "X8R8G8B8";
    case D3DFMT_R5G6B5:      return "R5G6B5";
    case D3DFMT_A1R5G5B5:    return "A1R5G5B5";
    case D3DFMT_A4R4G4B4:    return "A4R4G4B4";
    case D3DFMT_A2B10G10R10: return "A2B10G10R10";
    case D3DFMT_D16:         return "D16";
    case D3DFMT_D24S8:       return "D24S8";
    case D3DFMT_D32:         return "D32";
    default:                 return "other";
    }
}

/* The adapter's current desktop mode, i.e. the real physical resolution.
 * GetSystemMetrics would be wrong here: on this machine it reports the DPI-virtualised
 * 1829x1143 rather than the panel's 3200x2000. */
static void NativeSize(IDirect3D9 *real, UINT adapter, UINT *w, UINT *h) {
    D3DDISPLAYMODE dm;
    ZeroMemory(&dm, sizeof(dm));
    if (SUCCEEDED(real->lpVtbl->GetAdapterDisplayMode(real, adapter, &dm)) && dm.Width && dm.Height) {
        *w = dm.Width; *h = dm.Height;
    } else {
        *w = (UINT)GetSystemMetrics(SM_CXSCREEN);
        *h = (UINT)GetSystemMetrics(SM_CYSCREEN);
    }
}

#include "engine_bridge.h"
#include "fps_overlay.h"
#ifdef GIZMO_BINK_DISPLAY_TRACE
#include "bink_display_mode_trace.h"
#endif

static HRESULT STDMETHODCALLTYPE P9_CreateDevice(IDirect3D9 *s, UINT Adapter, D3DDEVTYPE DevType,
                                                 HWND hFocusWindow, DWORD BehaviorFlags,
                                                 D3DPRESENT_PARAMETERS *pp,
                                                 IDirect3DDevice9 **ppDevice) {
    Proxy9 *self = (Proxy9 *)s;
    if (!pp) return self->real->lpVtbl->CreateDevice(self->real, Adapter, DevType,
                                                     hFocusWindow, BehaviorFlags, pp, ppDevice);

    const D3DPRESENT_PARAMETERS orig = *pp;   /* retained for the diagnostic log */
    D3DPRESENT_PARAMETERS mod = *pp;

    Log("CreateDevice adapter=%u devType=%u hwnd=%p behaviour=0x%08lx",
        (unsigned)Adapter, (unsigned)DevType, (void *)hFocusWindow, (unsigned long)BehaviorFlags);
    Log("   requested %ux%u %s Windowed=%d SwapEffect=%u BackBufferCount=%d MSAA=%d/%u",
        (unsigned)orig.BackBufferWidth, (unsigned)orig.BackBufferHeight,
        FmtName(orig.BackBufferFormat), orig.Windowed ? 1 : 0, (unsigned)orig.SwapEffect,
        orig.BackBufferCount, orig.MultiSampleType ? 1 : 0, (unsigned)orig.MultiSampleQuality);

    if (!g_cfg.configured) {
        /* An installed helper without a readable config must still fail safe. The
         * Gizmo launcher normally blocks this state; this also protects manual runs. */
        mod.Windowed = TRUE;
        Log("   SAFE DEFAULT: no configuration present; forcing windowed presentation");
        HRESULT hr = self->real->lpVtbl->CreateDevice(self->real, Adapter, DevType,
                                                      hFocusWindow, BehaviorFlags, &mod, ppDevice);
        Log("   -> hr=0x%08lx", (unsigned long)hr);
        return hr;
    }

    /* Resolve 0 = "whatever the adapter is doing now", so the user can ask for
     * native without us hard-coding one resolution into the shim. */
    UINT wantW = (UINT)g_cfg.width, wantH = (UINT)g_cfg.height;
    if (wantW == 0 || wantH == 0) {
        UINT nw, nh;
        NativeSize(self->real, Adapter, &nw, &nh);
        if (wantW == 0) wantW = nw;
        if (wantH == 0) wantH = nh;
        Log("   resolving 0 to the adapter's current mode: %ux%u", (unsigned)wantW, (unsigned)wantH);
    }

    if (!g_cfg.windowed)
        Log("   configured exclusive fullscreen ignored; keeping desktop-safe windowed presentation");
    mod.Windowed = TRUE;
    if (wantW && wantH) { mod.BackBufferWidth = wantW; mod.BackBufferHeight = wantH; }

    Log("   applying  %ux%u %s Windowed=%d SwapEffect=%u BackBufferCount=%d",
        (unsigned)mod.BackBufferWidth, (unsigned)mod.BackBufferHeight,
        FmtName(mod.BackBufferFormat), mod.Windowed ? 1 : 0,
        (unsigned)mod.SwapEffect, mod.BackBufferCount);

    HRESULT hr = self->real->lpVtbl->CreateDevice(self->real, Adapter, DevType,
                                                  hFocusWindow, BehaviorFlags, &mod, ppDevice);
    Log("   -> hr=0x%08lx device=%p", (unsigned long)hr, ppDevice ? (void *)*ppDevice : NULL);

    if (FAILED(hr)) {
        /* Never retry the engine's original Windowed=0 parameters: that switches the
         * desktop into exclusive mode and leaves the taskbar vulnerable to force quit. */
        D3DPRESENT_PARAMETERS safe = mod;
        UINT safeW = 0, safeH = 0;
        NativeSize(self->real, Adapter, &safeW, &safeH);
        if (!safeW || !safeH) {
            Log("   adapter size unavailable; refusing unsafe fullscreen retry");
            return hr;
        }
        safe.BackBufferWidth = safeW;
        safe.BackBufferHeight = safeH;
        safe.MultiSampleType = D3DMULTISAMPLE_NONE;
        safe.MultiSampleQuality = 0;
        if (ppDevice) *ppDevice = NULL;
        Log("   requested windowed mode refused (hr=0x%08lx); retrying windowed at current adapter size %ux%u without multisampling",
            (unsigned long)hr, (unsigned)safeW, (unsigned)safeH);
        hr = self->real->lpVtbl->CreateDevice(self->real, Adapter, DevType,
                                              hFocusWindow, BehaviorFlags, &safe, ppDevice);
        Log("   -> safe windowed fallback hr=0x%08lx device=%p",
            (unsigned long)hr, ppDevice ? (void *)*ppDevice : NULL);
        if (FAILED(hr)) {
            Log("   safe windowed fallback refused; no exclusive-fullscreen fallback attempted");
            return hr;
        }
        mod = safe;
    }

    /* In windowed mode the backbuffer is the render target, so the window's client
     * area has to match it or the engine renders at one size and is shown at
     * another. Done here rather than via a device wrapper: it is one window call. */
    if (mod.Windowed && hFocusWindow && mod.BackBufferWidth && mod.BackBufferHeight && !g_cfg.fullscreen) {
        typedef UINT (WINAPI *GetDpiForWindowFn)(HWND);
        typedef BOOL (WINAPI *AdjustWindowRectExForDpiFn)(LPRECT, DWORD, BOOL, DWORD, UINT);
        HMODULE user32 = GetModuleHandleA("user32.dll");
        GetDpiForWindowFn getDpiForWindow = user32
            ? (GetDpiForWindowFn)GetProcAddress(user32, "GetDpiForWindow") : NULL;
        AdjustWindowRectExForDpiFn adjustForDpi = user32
            ? (AdjustWindowRectExForDpiFn)GetProcAddress(user32, "AdjustWindowRectExForDpi") : NULL;
        DWORD style = (DWORD)GetWindowLongPtr(hFocusWindow, GWL_STYLE);
        DWORD exStyle = (DWORD)GetWindowLongPtr(hFocusWindow, GWL_EXSTYLE);
        BOOL hasMenu = GetMenu(hFocusWindow) != NULL;
        UINT dpi = getDpiForWindow ? getDpiForWindow(hFocusWindow) : 0;
        RECT client = { 0, 0, (LONG)mod.BackBufferWidth, (LONG)mod.BackBufferHeight };
        BOOL adjusted = adjustForDpi && dpi
            ? adjustForDpi(&client, style, hasMenu, exStyle, dpi)
            : AdjustWindowRectEx(&client, style, hasMenu, exStyle);
        RECT actual;
        if (!adjusted) {
            Log("   ERROR: could not calculate outer window size for client %ux%u (error=%lu)",
                (unsigned)mod.BackBufferWidth, (unsigned)mod.BackBufferHeight,
                (unsigned long)GetLastError());
        } else if (!GetClientRect(hFocusWindow, &actual)) {
            Log("   ERROR: GetClientRect before resize failed (error=%lu)",
                (unsigned long)GetLastError());
        } else if ((actual.right - actual.left) != (LONG)mod.BackBufferWidth ||
                   (actual.bottom - actual.top) != (LONG)mod.BackBufferHeight) {
            Log("   resizing client area %dx%d -> %ux%u; outer size %ldx%ld (dpi=%u, dpi-aware=%d)",
                actual.right - actual.left, actual.bottom - actual.top,
                (unsigned)mod.BackBufferWidth, (unsigned)mod.BackBufferHeight,
                client.right - client.left, client.bottom - client.top,
                dpi, (adjustForDpi && dpi) ? 1 : 0);
            if (!SetWindowPos(hFocusWindow, NULL, 0, 0,
                              client.right - client.left, client.bottom - client.top,
                              SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED)) {
                Log("   ERROR: SetWindowPos failed (error=%lu)", (unsigned long)GetLastError());
            }
        }
        if (GetClientRect(hFocusWindow, &actual)) {
            Log("   client area after sizing: %dx%d (target %ux%u)",
                actual.right - actual.left, actual.bottom - actual.top,
                (unsigned)mod.BackBufferWidth, (unsigned)mod.BackBufferHeight);
        } else {
            Log("   ERROR: GetClientRect after sizing failed (error=%lu)",
                (unsigned long)GetLastError());
        }
    }
    if (g_cfg.fullscreen && mod.Windowed && hFocusWindow) {
        HMONITOR mon = MonitorFromWindow(hFocusWindow, MONITOR_DEFAULTTONEAREST);
        MONITORINFO mi;
        mi.cbSize = sizeof(mi);
        if (mon && GetMonitorInfo(mon, &mi)) {
            DWORD exStyle = (DWORD)GetWindowLongPtr(hFocusWindow, GWL_EXSTYLE);
            LONG_PTR style = GetWindowLongPtr(hFocusWindow, GWL_STYLE);
            style = (style & ~WS_OVERLAPPEDWINDOW) | WS_POPUP | WS_VISIBLE;
            SetWindowLongPtr(hFocusWindow, GWL_STYLE, style);
            SetWindowLongPtr(hFocusWindow, GWL_EXSTYLE, exStyle & ~(WS_EX_CLIENTEDGE | WS_EX_WINDOWEDGE));
            RECT rc = mi.rcMonitor;
            BOOL ok = SetWindowPos(hFocusWindow, HWND_TOP, rc.left, rc.top,
                                   rc.right - rc.left, rc.bottom - rc.top,
                                   SWP_NOACTIVATE | SWP_FRAMECHANGED);
            Log("   borderless fullscreen: monitor %lux%lu at %ld,%ld, set window %s",
                (unsigned long)(rc.right - rc.left), (unsigned long)(rc.bottom - rc.top),
                rc.left, rc.top, ok ? "OK" : "FAILED");
        } else {
            Log("   borderless fullscreen requested but monitor info unavailable");
        }
    }
    if (g_cfg.engine_display && SUCCEEDED(hr) && ppDevice && *ppDevice &&
        ApplyEngineDisplay(hFocusWindow, *ppDevice, &orig, &mod)) {
        *pp = mod;
        Log("engine bridge: synchronized engine presentation parameters");
    }
#ifdef GIZMO_DRAW_TRACE
    /* Keep the broad device trace independent of the optional engine-display/UI patches.
     * A configured windowed CreateDevice call is sufficient to attach it. */
    if (SUCCEEDED(hr) && ppDevice && *ppDevice) BridgeInstallDrawTrace(*ppDevice);
#endif
#ifdef GIZMO_PAUSE_SHOP_TRACE
    if (SUCCEEDED(hr) && ppDevice && *ppDevice) BridgeInstallD3DViewportTrace(*ppDevice);
#endif
#ifdef GIZMO_SHADOW_TRACE
    if (SUCCEEDED(hr) && ppDevice && *ppDevice) {
        BYTE *game = (BYTE *)GetModuleHandleW(NULL);
        if ((uintptr_t)game == 0x400000 && BridgeFingerprint()) {
            if (BridgeAnimationRetargetInstallModelDrawHook())
                Log("shadow trace: installed bounded read-only EIDY model draw probe; first %u unique draw signatures will be logged",
                    (unsigned)BRIDGE_SHADOW_TRACE_MAX_MODELS);
            else
                Log("shadow trace: EIDY model draw probe could not install; signature mismatch or memory unavailable");
        } else {
            Log("shadow trace: skipped because the game executable fingerprint did not match");
        }
    }
#endif
    if (SUCCEEDED(hr) && ppDevice && *ppDevice) BridgeInstallUiQuadScale(*ppDevice);
    if (SUCCEEDED(hr) && ppDevice && *ppDevice)
        BridgeInstallFpsOverlay(*ppDevice, mod.BackBufferWidth, mod.BackBufferHeight);
    return hr;
}

/* -- the remaining IDirect3D9 methods, in the MEASURED order (slots 3..15) -- */

static HRESULT STDMETHODCALLTYPE P9_QueryInterface(IDirect3D9 *s, REFIID riid, void **out) {
    Proxy9 *self = (Proxy9 *)s;
    HRESULT hr = self->real->lpVtbl->QueryInterface(self->real, riid, out);
    if (SUCCEEDED(hr) && out && *out == (void *)self->real &&
        (IsEqualIID(riid, &kIID_IUnknown) || IsEqualIID(riid, &kIID_IDirect3D9))) {
        *out = (void *)self;
        self->base.lpVtbl->AddRef((IDirect3D9 *)self);
    }
    return hr;
}
static ULONG STDMETHODCALLTYPE P9_AddRef(IDirect3D9 *s) {
    return (ULONG)InterlockedIncrement(&((Proxy9 *)s)->refs);
}
static ULONG STDMETHODCALLTYPE P9_Release(IDirect3D9 *s) {
    Proxy9 *self = (Proxy9 *)s;
    LONG n = InterlockedDecrement(&self->refs);
    if (n == 0) {
        self->real->lpVtbl->Release(self->real);
        HeapFree(GetProcessHeap(), 0, self);
    }
    return (ULONG)n;
}
static HRESULT STDMETHODCALLTYPE P9_RegisterSoftwareDevice(IDirect3D9 *s, void *p) {
    return REAL(s)->lpVtbl->RegisterSoftwareDevice(REAL(s), p);
}
static UINT STDMETHODCALLTYPE P9_GetAdapterCount(IDirect3D9 *s) {
    return REAL(s)->lpVtbl->GetAdapterCount(REAL(s));
}
static HRESULT STDMETHODCALLTYPE P9_GetAdapterIdentifier(IDirect3D9 *s, UINT a, DWORD f, D3DADAPTER_IDENTIFIER9 *o) {
    return REAL(s)->lpVtbl->GetAdapterIdentifier(REAL(s), a, f, o);
}
static UINT STDMETHODCALLTYPE P9_GetAdapterModeCount(IDirect3D9 *s, UINT a, D3DFORMAT f) {
    return REAL(s)->lpVtbl->GetAdapterModeCount(REAL(s), a, f);
}
static HRESULT STDMETHODCALLTYPE P9_EnumAdapterModes(IDirect3D9 *s, UINT a, D3DFORMAT f, UINT m, D3DDISPLAYMODE *o) {
    return REAL(s)->lpVtbl->EnumAdapterModes(REAL(s), a, f, m, o);
}
static HRESULT STDMETHODCALLTYPE P9_GetAdapterDisplayMode(IDirect3D9 *s, UINT a, D3DDISPLAYMODE *o) {
    return REAL(s)->lpVtbl->GetAdapterDisplayMode(REAL(s), a, o);
}
static HRESULT STDMETHODCALLTYPE P9_CheckDeviceType(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DFORMAT f, D3DFORMAT b, WINBOOL w) {
    return REAL(s)->lpVtbl->CheckDeviceType(REAL(s), a, t, f, b, w);
}
static HRESULT STDMETHODCALLTYPE P9_CheckDeviceFormat(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DFORMAT af, DWORD u, D3DRESOURCETYPE rt, D3DFORMAT cf) {
    return REAL(s)->lpVtbl->CheckDeviceFormat(REAL(s), a, t, af, u, rt, cf);
}
static HRESULT STDMETHODCALLTYPE P9_CheckDeviceMultiSampleType(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DFORMAT f, WINBOOL w, D3DMULTISAMPLE_TYPE m, DWORD *q) {
    return REAL(s)->lpVtbl->CheckDeviceMultiSampleType(REAL(s), a, t, f, w, m, q);
}
static HRESULT STDMETHODCALLTYPE P9_CheckDepthStencilMatch(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DFORMAT f, D3DFORMAT d, D3DFORMAT e) {
    return REAL(s)->lpVtbl->CheckDepthStencilMatch(REAL(s), a, t, f, d, e);
}
static HRESULT STDMETHODCALLTYPE P9_CheckDeviceFormatConversion(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DFORMAT src, D3DFORMAT dst) {
    return REAL(s)->lpVtbl->CheckDeviceFormatConversion(REAL(s), a, t, src, dst);
}
static HRESULT STDMETHODCALLTYPE P9_GetDeviceCaps(IDirect3D9 *s, UINT a, D3DDEVTYPE t, D3DCAPS9 *c) {
    return REAL(s)->lpVtbl->GetDeviceCaps(REAL(s), a, t, c);
}
static HMONITOR STDMETHODCALLTYPE P9_GetAdapterMonitor(IDirect3D9 *s, UINT a) {
    return REAL(s)->lpVtbl->GetAdapterMonitor(REAL(s), a);
}

static IDirect3D9Vtbl *BuildVtbl(IDirect3D9 *real) {
    static IDirect3D9Vtbl v;
    /* Copy the real table first, so a slot nobody thought of still behaves, then
     * install a correct forwarder in every slot. */
    memcpy(&v, real->lpVtbl, sizeof(v));
    v.QueryInterface              = (PVOID)P9_QueryInterface;
    v.AddRef                      = (PVOID)P9_AddRef;
    v.Release                     = (PVOID)P9_Release;
    v.RegisterSoftwareDevice      = (PVOID)P9_RegisterSoftwareDevice;
    v.GetAdapterCount             = (PVOID)P9_GetAdapterCount;
    v.GetAdapterIdentifier        = (PVOID)P9_GetAdapterIdentifier;
    v.GetAdapterModeCount         = (PVOID)P9_GetAdapterModeCount;
    v.EnumAdapterModes            = (PVOID)P9_EnumAdapterModes;
    v.GetAdapterDisplayMode       = (PVOID)P9_GetAdapterDisplayMode;
    v.CheckDeviceType             = (PVOID)P9_CheckDeviceType;
    v.CheckDeviceFormat           = (PVOID)P9_CheckDeviceFormat;
    v.CheckDeviceMultiSampleType  = (PVOID)P9_CheckDeviceMultiSampleType;
    v.CheckDepthStencilMatch      = (PVOID)P9_CheckDepthStencilMatch;
    v.CheckDeviceFormatConversion = (PVOID)P9_CheckDeviceFormatConversion;
    v.GetDeviceCaps               = (PVOID)P9_GetDeviceCaps;
    v.GetAdapterMonitor           = (PVOID)P9_GetAdapterMonitor;
    v.CreateDevice                = (PVOID)P9_CreateDevice;
    return &v;
}

static IDirect3D9 *Wrap9(IDirect3D9 *real) {
    static IDirect3D9Vtbl *vtbl = NULL;
    if (!vtbl) vtbl = BuildVtbl(real);

    Proxy9 *p = (Proxy9 *)HeapAlloc(GetProcessHeap(), 0, sizeof(Proxy9));
    if (!p) return real;
    memset(p, 0, sizeof(*p));
    p->base.lpVtbl = vtbl;
    p->real = real;
    p->refs = 1;
    return (IDirect3D9 *)p;
}

/* ------------------------------------------------------------- entry point */

IDirect3D9 * WINAPI Direct3DCreate9(UINT sdk_version) {
    BridgeTryInstallTaskbarGuard();
    LoadReal();
    if (!g_real) return NULL;
    PFN_Create9 real = (PFN_Create9)GetProcAddress(g_real, "Direct3DCreate9");
    if (!real) return NULL;
    Log("Direct3DCreate9(sdkVersion=%u)", (unsigned)sdk_version);
    IDirect3D9 *r = real(sdk_version);
    return r ? Wrap9(r) : NULL;
}

/* The real export takes one argument and returns the object; MinGW's declaration
 * takes two and returns HRESULT. Ours matches the real one, hence D3D_DISABLE_9EX. */
IDirect3D9Ex * WINAPI Direct3DCreate9Ex(UINT sdk_version) {
    LoadReal();
    if (!g_real) return NULL;
    PFN_Create9Ex real = (PFN_Create9Ex)GetProcAddress(g_real, "Direct3DCreate9Ex");
    if (!real) return NULL;
    Log("Direct3DCreate9Ex(sdkVersion=%u) [passed through unwrapped]", (unsigned)sdk_version);
    return real(sdk_version);
}

/* Forwarded verbatim. d3d9.dll exports these and the engine may resolve any of
 * them; a missing export is a load-time failure, so they exist even though this
 * build does not call them. Signatures follow MinGW's declarations, which are
 * stdcall-compatible with the real ones. */
int  WINAPI D3DPERF_BeginEvent(D3DCOLOR color, const WCHAR *name) {
    static int (WINAPI *fn)(D3DCOLOR, const WCHAR *);
    if (!fn && g_real) fn = (int (WINAPI *)(D3DCOLOR, const WCHAR *))GetProcAddress(g_real, "D3DPERF_BeginEvent");
    return fn ? fn(color, name) : 0;
}
int  WINAPI D3DPERF_EndEvent(void) {
    static int (WINAPI *fn)(void);
    if (!fn && g_real) fn = (int (WINAPI *)(void))GetProcAddress(g_real, "D3DPERF_EndEvent");
    return fn ? fn() : 0;
}
DWORD WINAPI D3DPERF_GetStatus(void) {
    static DWORD (WINAPI *fn)(void);
    if (!fn && g_real) fn = (DWORD (WINAPI *)(void))GetProcAddress(g_real, "D3DPERF_GetStatus");
    return fn ? fn() : 0;
}
WINBOOL WINAPI D3DPERF_QueryRepeatFrame(void) {
    static WINBOOL (WINAPI *fn)(void);
    if (!fn && g_real) fn = (WINBOOL (WINAPI *)(void))GetProcAddress(g_real, "D3DPERF_QueryRepeatFrame");
    return fn ? fn() : FALSE;
}
void WINAPI D3DPERF_SetMarker(D3DCOLOR color, const WCHAR *name) {
    static void (WINAPI *fn)(D3DCOLOR, const WCHAR *);
    if (!fn && g_real) fn = (void (WINAPI *)(D3DCOLOR, const WCHAR *))GetProcAddress(g_real, "D3DPERF_SetMarker");
    if (fn) fn(color, name);
}
void WINAPI D3DPERF_SetOptions(DWORD options) {
    static void (WINAPI *fn)(DWORD);
    if (!fn && g_real) fn = (void (WINAPI *)(DWORD))GetProcAddress(g_real, "D3DPERF_SetOptions");
    if (fn) fn(options);
}
void WINAPI D3DPERF_SetRegion(D3DCOLOR color, const WCHAR *name) {
    static void (WINAPI *fn)(D3DCOLOR, const WCHAR *);
    if (!fn && g_real) fn = (void (WINAPI *)(D3DCOLOR, const WCHAR *))GetProcAddress(g_real, "D3DPERF_SetRegion");
    if (fn) fn(color, name);
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved) {
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        g_self = (HMODULE)hinst;
        InitializeCriticalSection(&g_lock);
        DisableThreadLibraryCalls(hinst);
        LoadConfig();
        BridgeStartTaskbarGuard();
        BridgeStartStartupWindowPriorityGuard();
#ifdef GIZMO_BINK_DISPLAY_TRACE
        BridgeStartBinkDisplayModeTrace();
#endif
    } else if (reason == DLL_PROCESS_DETACH) {
        if (g_log) { CloseHandle(g_log); g_log = NULL; }
        DeleteCriticalSection(&g_lock);
    }
    return TRUE;
}
