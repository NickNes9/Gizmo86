/* Movie command ownership and final quad are independently verified in the PC image. */
typedef void (__thiscall *BridgeMovieCommandFn)(BYTE *, const BYTE *);
typedef void *(WINAPI *BridgeBinkOpenFn)(const char *, DWORD);
static BridgeMovieCommandFn bridge_movie_command;
static BridgeBinkOpenFn bridge_bink_open;
static DWORD bridge_movie_tls = TLS_OUT_OF_INDEXES;
static struct { void *handle; int profile; } bridge_movie_profiles[8];
static unsigned bridge_movie_profile_next;
static LONG bridge_video_crops;
static volatile LONG bridge_video_profile_logged[6];
static volatile LONG bridge_video_scope_failed;

static HRESULT BridgeSubmitUiQuadAlreadyFitted(IDirect3DDevice9 *device,
    D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT vertexCount, UINT primitiveCount,
    const void *indexData, D3DFORMAT indexDataFormat, const void *vertices, UINT stride);

static int BridgeMovieProfile(void *handle) {
    int profile = -1;
    EnterCriticalSection(&g_lock);
    for (unsigned n = 0; n < 8; ++n)
        if (bridge_movie_profiles[n].handle == handle) { profile = bridge_movie_profiles[n].profile; break; }
    LeaveCriticalSection(&g_lock);
    return profile;
}

static void *WINAPI BridgeVideoOpen(const char *filename, DWORD flags) {
    void *handle = bridge_bink_open(filename, flags);
    if (handle && BridgeRange(filename, MAX_PATH, FALSE) && strnlen(filename, MAX_PATH) < MAX_PATH) {
        const char *base = filename;
        for (const char *at = filename; *at; ++at) if (*at == '/' || *at == '\\') base = at + 1;
        for (unsigned profile = 0; profile < 6; ++profile) {
            char expected[32];
            _snprintf_s(expected, sizeof(expected), _TRUNCATE, "%s.smo", g_video_profiles[profile].name);
            if (_stricmp(base, expected)) continue;
            EnterCriticalSection(&g_lock);
            unsigned n;
            for (n = 0; n < 8; ++n) if (bridge_movie_profiles[n].handle == handle) break;
            if (n == 8) n = bridge_movie_profile_next++ % 8;
            bridge_movie_profiles[n].handle = handle; bridge_movie_profiles[n].profile = (int)profile;
            LeaveCriticalSection(&g_lock);
            Log("video crop: opened %s handle=%p", expected, handle);
            break;
        }
    }
    return handle;
}

static void BridgeRefreshVideoCrop(void) {
    if (!(g_cfg.video_crop || g_cfg.video_fit || g_cfg.configured) || !bridge_movie_command || bridge_bink_open) return;
    HMODULE bink = GetModuleHandleW(L"binkw32.dll");
    void *open = bink ? (void *)GetProcAddress(bink, "_BinkOpen@8") : NULL;
    void **slot = (void **)(uintptr_t)0x869284;
    if (!open || !BridgeRange(slot, sizeof(*slot), FALSE) || *slot != open) return;
    DWORD protection, unused;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) return;
    bridge_bink_open = (BridgeBinkOpenFn)open;
    InterlockedExchangePointer(slot, (void *)BridgeVideoOpen);
    VirtualProtect(slot, sizeof(*slot), protection, &unused);
    Log("video crop: verified BinkOpen slot mapped for per-clip profiles");
}

static void __fastcall BridgeMovieCommand(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused;
    void *previous = TlsGetValue(bridge_movie_tls);
    BYTE *owner = NULL;
    if (renderer == (BYTE *)(uintptr_t)0x926790 && BridgeRange(command, 8, FALSE)) {
        owner = *(BYTE **)(command + 4);
        if (!BridgeRange(owner, 0x78, FALSE) || *(DWORD *)owner != 0x8af198) owner = NULL;
    }
    if (!TlsSetValue(bridge_movie_tls, owner)) {
        InterlockedExchange(&bridge_video_scope_failed, 1);
        Log("video crop: TLS scope failed; further movie crops disabled");
    }
    bridge_movie_command(renderer, command);
    TlsSetValue(bridge_movie_tls, previous);
}

static HRESULT WINAPI BridgeVideoPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride) {
    const void *output = vertices;
    BYTE adjusted[112];
    BYTE *owner = bridge_movie_tls == TLS_OUT_OF_INDEXES ? NULL : (BYTE *)TlsGetValue(bridge_movie_tls);
    if (!bridge_video_scope_failed && owner && BridgeRange(owner, 0x78, FALSE) &&
        device == *(IDirect3DDevice9 **)(uintptr_t)(0x926790 + 0x74) &&
        type == D3DPT_TRIANGLELIST && minimum == 0 && vertexCount == 4 && primitiveCount == 2 &&
        format == D3DFMT_INDEX16 && stride == 28 && BridgeRange(vertices, sizeof(adjusted), FALSE)) {
        DWORD width = *(DWORD *)(owner + 0x68), height = *(DWORD *)(owner + 0x6c);
        if (width && height && width <= 8192 && height <= 8192) {
            int profile = BridgeMovieProfile(*(void **)(owner + 0x64));
            float aspect = (float)width / height, ax = .5f, ay = .5f;
            if (profile >= 0 && profile < 6) {
                ax = g_video_profiles[profile].anchor_x; ay = g_video_profiles[profile].anchor_y;
                if (g_video_profiles[profile].aspect > 0) aspect = g_video_profiles[profile].aspect;
            }
            int scaling = g_cfg.video_crop ? 1 : g_cfg.video_fit ? 0 : g_cfg.video_scaling;
            BOOL changed = scaling == 0 ? BridgeFitQuad(aspect, vertices, adjusted) :
                scaling == 1 ? BridgeCropQuad(aspect, ax, ay, vertices, adjusted) : FALSE;
            if (changed) {
                output = adjusted;
                BOOL logClip = profile >= 0 && profile < 6 ?
                    InterlockedCompareExchange(&bridge_video_profile_logged[profile], 1, 0) == 0 :
                    InterlockedIncrement(&bridge_video_crops) <= 8;
                if (logClip)
                    Log("video aspect (%s): clip=%s %lux%lu aspect=%.6f anchor=%.3f,%.3f; active UV bounds retained",
                        scaling == 0 ? "fit" : "crop",
                        profile >= 0 && profile < 6 ? g_video_profiles[profile].name : "unmapped",
                        (unsigned long)width, (unsigned long)height, aspect, ax, ay);
            }
        }
    }
    if (output != vertices)
        return BridgeSubmitUiQuadAlreadyFitted(device, type, minimum, vertexCount,
            primitiveCount, indices, format, output, stride);
    return IDirect3DDevice9_DrawIndexedPrimitiveUP(device, type, minimum, vertexCount,
        primitiveCount, indices, format, output, stride);
}

static void BridgeInstallVideoCrop(void) {
    if (!(g_cfg.video_crop || g_cfg.video_fit || g_cfg.configured) || bridge_movie_command) return;
    void **slot = (void **)(uintptr_t)0x900060;
    BYTE *call = (BYTE *)(uintptr_t)0x69e72e;
    static const BYTE commandBytes[] = {0x55,0x8b,0xec,0x81,0xec,0xf8,0,0,0};
    static const BYTE drawBytes[] = {0xff,0x91,0x50,0x01,0,0};
    if (!BridgeRange(slot, sizeof(*slot), FALSE) || *slot != (void *)(uintptr_t)0x69e2e0 ||
        !BridgeRange((void *)(uintptr_t)0x69e2e0, sizeof(commandBytes), FALSE) ||
        memcmp((void *)(uintptr_t)0x69e2e0, commandBytes, sizeof(commandBytes)) ||
        !BridgeRange(call, sizeof(drawBytes), FALSE) || memcmp(call, drawBytes, sizeof(drawBytes))) {
        Log("video crop: engine signatures mismatch"); return;
    }
    DWORD tls = TlsAlloc(), slotProtection, callProtection, unused;
    if (tls == TLS_OUT_OF_INDEXES) return;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &slotProtection)) { TlsFree(tls); return; }
    if (!VirtualProtect(call, 6, PAGE_EXECUTE_READWRITE, &callProtection)) {
        VirtualProtect(slot, sizeof(*slot), slotProtection, &unused); TlsFree(tls); return;
    }
    bridge_movie_tls = tls;
    bridge_movie_command = (BridgeMovieCommandFn)*slot;
    InterlockedExchangePointer(slot, (void *)BridgeMovieCommand);
    DWORD displacement = (DWORD)((uintptr_t)BridgeVideoPrimitive - ((uintptr_t)call + 5));
    call[0] = 0xe8; memcpy(call + 1, &displacement, 4); call[5] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), call, 6);
    VirtualProtect(call, 6, callProtection, &unused);
    VirtualProtect(slot, sizeof(*slot), slotProtection, &unused);
    Log("video crop: verified movie command and final quad installed");
    BridgeRefreshVideoCrop();
}
