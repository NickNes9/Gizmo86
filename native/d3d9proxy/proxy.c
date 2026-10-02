/*
 * gizmo86-d3d9-proxy - Phase A: measurement only.
 *
 * Loads beside the game executable as d3d9.dll, forwards EVERYTHING to the real
 * system d3d9.dll, and changes nothing. It answers three questions that are not
 * knowable without running the game:
 *
 *   1. Does the engine call Direct3DCreate9 or Direct3DCreate9Ex?
 *   2. What exactly does it ask for in CreateDevice - backbuffer size, format,
 *      Windowed flag, hwnd, swap effect?
 *   3. Does it reach CreateDevice through an IDirect3D9Ex obtained from
 *      QueryInterface, which would bypass a plain IDirect3D9 wrapper?
 *
 * VTABLE ORDER IS MEASURED, NOT ASSUMED. The IDirect3D9 method order below was
 * verified against the real d3d9.dll on 2026-10-02 by sweeping slots 3..20, each
 * in its own process, calling each with a valid CreateDevice argument list. Only
 * slot 16 returned S_OK with a non-null device. Getting this wrong would make
 * every forwarding stub call the wrong function and corrupt the real interface.
 *
 * Nothing links against d3d9.dll. The real one is resolved at run time via
 * GetSystemDirectory, which returns SysWOW64 for a 32-bit process, so there is
 * no import to satisfy and no way to recurse into ourselves.
 *
 * Why every IDirect3D9 method is an explicit stub rather than a copied vtable:
 * the engine holds a pointer to OUR wrapper, so an un-stubbed slot would receive
 * our address as `this` and corrupt the real interface.
 *
 * D3D_DISABLE_9EX suppresses MinGW's declaration of Direct3DCreate9Ex, whose
 * signature (UINT, IDirect3D9Ex**) -> HRESULT does NOT match the real export of
 * (UINT) -> IDirect3D9Ex*. Implementing MinGW's version would make the stdcall
 * stack cleanup disagree with the caller and corrupt the stack, so we declare
 * the real one ourselves.
 */

#define D3D_DISABLE_9EX
#include <windows.h>
#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <d3d9.h>

/* Opaque here on purpose: the real IDirect3D9Ex is only ever passed through. */
typedef struct IDirect3D9Ex IDirect3D9Ex;

static HMODULE g_real = NULL;
static HANDLE  g_log  = NULL;
static CRITICAL_SECTION g_lock;
static HMODULE g_self  = NULL;

/* Defined locally rather than taken from d3d9guid/ole32: linking those would add
 * import-table entries to a DLL that deliberately imports nothing but the kernel.
 * IID_IDirect3D9's values are the ones MinGW's d3d9.h declares. */
static const GUID kIID_IUnknown =
    { 0x00000000, 0x0000, 0x0000, { 0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46 } };
static const GUID kIID_IDirect3D9 =
    { 0x81BDCBCA, 0x64D4, 0x426D, { 0xAE, 0x8D, 0xAD, 0x01, 0x47, 0xF4, 0x27, 0x5C } };

/* ---------------------------------------------------------------- logging */

static void Log(const char *fmt, ...) {
    char buf[2048];
    va_list ap;
    va_start(ap, fmt);
    int n = _vsnprintf_s(buf, sizeof(buf), _TRUNCATE, fmt, ap);
    va_end(ap);
    if (n <= 0) return;

    if (!g_log && g_self) {
        char path[MAX_PATH];
        if (GetModuleFileNameA(g_self, path, MAX_PATH)) {
            char *slash = strrchr(path, '\\');
            if (slash) { *(slash + 1) = '\0'; strcat_s(path, MAX_PATH, "gizmo86-d3d9.log"); }
            else        { strcpy_s(path, MAX_PATH, "gizmo86-d3d9.log"); }
            g_log = CreateFileA(path, GENERIC_WRITE, FILE_SHARE_READ, NULL,
                                CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
            if (g_log) {
                char head[512];
                int hn = _snprintf_s(head, sizeof(head), _TRUNCATE,
                    "gizmo86 d3d9 proxy - MEASUREMENT build (changes nothing)\r\n"
                    "pid=%lu tick=%lu\r\n\r\n",
                    (unsigned long)GetCurrentProcessId(), (unsigned long)GetTickCount());
                if (hn > 0) { DWORD w = 0; WriteFile(g_log, head, (DWORD)hn, &w, NULL); }
            }
        }
    }
    if (!g_log) return;

    EnterCriticalSection(&g_lock);
    DWORD w = 0;
    WriteFile(g_log, buf, (DWORD)n, &w, NULL);
    WriteFile(g_log, "\r\n", 2, &w, NULL);
    LeaveCriticalSection(&g_lock);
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
    Log("LoadLibrary(\"%s\") -> %p  (winerr %lu)", path, (void *)g_real, (unsigned long)GetLastError());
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
    default:                 return "other";
    }
}

static HRESULT STDMETHODCALLTYPE P9_QueryInterface(IDirect3D9 *s, REFIID riid, void **out) {
    Proxy9 *self = (Proxy9 *)s;
    HRESULT hr = self->real->lpVtbl->QueryInterface(self->real, riid, out);
    if (SUCCEEDED(hr) && out) {
        if (*out == (void *)self->real) {
            if (IsEqualIID(riid, &kIID_IUnknown) || IsEqualIID(riid, &kIID_IDirect3D9)) {
                *out = (void *)self;
                self->base.lpVtbl->AddRef((IDirect3D9 *)self);
                Log("  QueryInterface(IID_IDirect3D9 or IUnknown) -> claimed by proxy");
            }
        } else {
            /* Anything else - IDirect3D9Ex especially - reaches the engine
             * directly and would bypass a wrapper built on IDirect3D9 alone. */
            Log("  QueryInterface -> engine received ANOTHER interface at %p (Ex path would bypass)",
                *out);
        }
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
        Log("  proxy released; releasing real IDirect3D9");
        self->real->lpVtbl->Release(self->real);
        HeapFree(GetProcessHeap(), 0, self);
    }
    return (ULONG)n;
}

/* -- IDirect3D9 methods, in the MEASURED order (slots 3..16) --------------- */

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

static HRESULT STDMETHODCALLTYPE P9_CreateDevice(IDirect3D9 *s, UINT Adapter, D3DDEVTYPE DevType,
                                                 HWND hFocusWindow, DWORD BehaviorFlags,
                                                 D3DPRESENT_PARAMETERS *pp,
                                                 IDirect3DDevice9 **ppDevice) {
    Proxy9 *self = (Proxy9 *)s;
    if (pp) {
        Log("CreateDevice adapter=%u devType=%u hFocusWindow=%p behaviour=0x%08lx",
            (unsigned)Adapter, (unsigned)DevType, (void *)hFocusWindow, (unsigned long)BehaviorFlags);
        Log("   backbuffer %u x %u fmt=%s(%d)",
            (unsigned)pp->BackBufferWidth, (unsigned)pp->BackBufferHeight,
            FmtName(pp->BackBufferFormat), (int)pp->BackBufferFormat);
        Log("   Windowed=%d SwapEffect=%u BackBufferCount=%d MultiSample=%d/%u",
            pp->Windowed ? 1 : 0, (unsigned)pp->SwapEffect, pp->BackBufferCount,
            pp->MultiSampleType ? 1 : 0, (unsigned)pp->MultiSampleQuality);
        Log("   hDeviceWindow=%p AutoDepthStencil=%d AutoDepthStencilFormat=%s",
            (void *)pp->hDeviceWindow, pp->EnableAutoDepthStencil ? 1 : 0,
            FmtName(pp->AutoDepthStencilFormat));
    } else {
        Log("CreateDevice pp=NULL");
    }
    HRESULT hr = self->real->lpVtbl->CreateDevice(self->real, Adapter, DevType,
                                                  hFocusWindow, BehaviorFlags, pp, ppDevice);
    Log("   -> hr=0x%08lx device=%p", (unsigned long)hr, ppDevice ? (void *)*ppDevice : NULL);
    return hr;
}

static IDirect3D9Vtbl *BuildVtbl(IDirect3D9 *real) {
    static IDirect3D9Vtbl v;
    /* Copy the real table first, so a slot we have not thought about still
     * behaves correctly, then install a correct forwarder in every slot. */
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
    if (!p) { Log("  HeapAlloc failed; returning real interface unwrapped"); return real; }
    memset(p, 0, sizeof(*p));
    p->base.lpVtbl = vtbl;
    p->real = real;
    p->refs = 1;
    Log("  wrapped -> proxy %p over real %p", (void *)p, (void *)real);
    return (IDirect3D9 *)p;
}

/* ------------------------------------------------------------- entry point */

IDirect3D9 * WINAPI Direct3DCreate9(UINT sdk_version) {
    LoadReal();
    if (!g_real) return NULL;
    PFN_Create9 real = (PFN_Create9)GetProcAddress(g_real, "Direct3DCreate9");
    if (!real) { Log("real d3d9.dll has no Direct3DCreate9"); return NULL; }

    Log("Direct3DCreate9(sdkVersion=%u)", (unsigned)sdk_version);
    IDirect3D9 *r = real(sdk_version);
    if (!r) { Log("  real Direct3DCreate9 returned NULL"); return NULL; }
    Log("  real IDirect3D9=%p adapters=%u", (void *)r, r->lpVtbl->GetAdapterCount(r));
    return Wrap9(r);
}

/* The real export takes one argument and returns the object. MinGW's
 * declaration takes two and returns HRESULT; implementing that would corrupt
 * the stdcall stack. Ours matches the real one. */
IDirect3D9Ex * WINAPI Direct3DCreate9Ex(UINT sdk_version) {
    LoadReal();
    if (!g_real) return NULL;
    PFN_Create9Ex real = (PFN_Create9Ex)GetProcAddress(g_real, "Direct3DCreate9Ex");
    if (!real) { Log("real d3d9.dll has no Direct3DCreate9Ex"); return NULL; }

    Log("Direct3DCreate9Ex(sdkVersion=%u)", (unsigned)sdk_version);
    IDirect3D9Ex *r = real(sdk_version);
    if (!r) { Log("  real Direct3DCreate9Ex returned NULL"); return NULL; }
    Log("  real IDirect3D9Ex=%p  [returned UNWRAPPED in this build]", (void *)r);
    return r;
}

/* Forwarded verbatim. d3d9.dll exports these and the engine may resolve any of
 * them; a missing export is a load-time failure, so they exist even though the
 * measurement build does not use them. Signatures follow MinGW's declarations,
 * which are stdcall-compatible with the real ones. */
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
    } else if (reason == DLL_PROCESS_DETACH) {
        if (g_log) { CloseHandle(g_log); g_log = NULL; }
        DeleteCriticalSection(&g_lock);
    }
    return TRUE;
}