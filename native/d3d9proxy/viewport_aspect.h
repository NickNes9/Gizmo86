/* World aspect follows both projection submissions and viewport changes. */
typedef void (__thiscall *BridgeWorldMatrixFn)(BYTE *, const BYTE *);
static BridgeWorldMatrixFn bridge_world_matrix, bridge_world_viewport;
static DWORD bridge_output_width, bridge_output_height;
static float bridge_world_source[16];
static BOOL bridge_world_source_valid;
static LONG bridge_viewport_corrections;
static BOOL BridgeInstanceBoundsNeedsCamera(void);
static void BridgeInstanceBoundsCaptureCamera(IDirect3DDevice9 *device, const void *view,
    const void *projection, const D3DVIEWPORT9 *viewport);
#ifdef GIZMO_PAUSE_SHOP_TRACE
static LONG bridge_focused_world_viewport_logs;
#endif

static BOOL BridgeWorldPerspective(const float *source) {
    return source && BridgeRange(source, 64, FALSE) && source[11] == -1.0f && source[15] == 0.0f &&
        source[0] > 0 && source[5] > 0 && isfinite(source[0]) && isfinite(source[5]) &&
        fabsf(source[5] / source[0] - bridge_camera_aspect) < 0.0001f;
}

static BOOL BridgeWorldViewportMatrix(BYTE *renderer, const float *source, float *matrix, const char *phase) {
    IDirect3DDevice9 *device = *(IDirect3DDevice9 **)(renderer + 0x74);
    D3DVIEWPORT9 viewport;
    if (!device || FAILED(IDirect3DDevice9_GetViewport(device, &viewport)) ||
        !viewport.Width || !viewport.Height || viewport.Height > bridge_output_height ||
        viewport.Y > bridge_output_height - viewport.Height) return FALSE;
#ifdef GIZMO_PAUSE_SHOP_TRACE
    float viewportAspect = (float)viewport.Width / viewport.Height;
    if ((viewport.X != 0 || viewport.Width != bridge_output_width) &&
        BridgeTraceAspect43(viewportAspect) &&
        InterlockedIncrement(&bridge_focused_world_viewport_logs) <= 24)
        Log("pause/shop main-camera viewport candidate phase=%s rect=%lu,%lu %lux%lu aspect=%.6f "
            "camera_aspect=%.6f source_projection_aspect=%.6f",
            phase,(unsigned long)viewport.X,(unsigned long)viewport.Y,
            (unsigned long)viewport.Width,(unsigned long)viewport.Height,viewportAspect,
            bridge_camera_aspect,source[0]>0.0f?source[5]/source[0]:0.0f);
#endif
    if (viewport.X != 0 || viewport.Width != bridge_output_width) return FALSE;
    IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
    HRESULT targetResult = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
    HRESULT bufferResult = IDirect3DDevice9_GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &backbuffer);
    BOOL isBackbuffer = SUCCEEDED(targetResult) && SUCCEEDED(bufferResult) && target == backbuffer;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);
    if (!isBackbuffer) return FALSE;
    memcpy(matrix, source, 64);
    float aspect = (float)viewport.Width / (float)viewport.Height;
    if (viewport.Height != bridge_output_height) {
        matrix[0] = matrix[5] / aspect;
        if (InterlockedIncrement(&bridge_viewport_corrections) <= 20)
            Log("world viewport aspect (%s): %lux%lu y=%lu aspect %.6f -> %.6f; horizontal diagonal %.9g -> %.9g",
                phase, (unsigned long)viewport.Width, (unsigned long)viewport.Height, (unsigned long)viewport.Y,
                bridge_camera_aspect, aspect, source[0], matrix[0]);
    }
    if (BridgeInstanceBoundsNeedsCamera())
        BridgeInstanceBoundsCaptureCamera(device, renderer + 0x2f0, matrix, &viewport);
    return TRUE;
}

static void __fastcall BridgeWorldProjection(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused;
    if (renderer == (BYTE *)(uintptr_t)0x926790 && BridgeRange(command, 8, FALSE)) {
        const float *source = *(const float **)(command + 4);
        bridge_world_source_valid = BridgeWorldPerspective(source);
        if (bridge_world_source_valid) {
            memcpy(bridge_world_source, source, sizeof(bridge_world_source));
            float matrix[16];
            if (BridgeWorldViewportMatrix(renderer, source, matrix, "projection") && memcmp(matrix, source, 64)) {
                BYTE adjustedCommand[8];
                memcpy(adjustedCommand, command, sizeof(adjustedCommand));
                const float *adjusted = matrix;
                memcpy(adjustedCommand + 4, &adjusted, sizeof(adjusted));
                bridge_world_matrix(renderer, adjustedCommand);
                return;
            }
        }
    }
    bridge_world_matrix(renderer, command);
}

static void __fastcall BridgeViewportProjection(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused;
    bridge_world_viewport(renderer, command);
    if (renderer == (BYTE *)(uintptr_t)0x926790 && bridge_world_source_valid) {
        float matrix[16];
        if (BridgeWorldViewportMatrix(renderer, bridge_world_source, matrix, "viewport") &&
            memcmp(matrix, renderer + 0x2b0, sizeof(matrix))) {
            BYTE adjustedCommand[8] = {14, 0, 0, 0};
            const float *adjusted = matrix;
            memcpy(adjustedCommand + 4, &adjusted, sizeof(adjusted));
            bridge_world_matrix(renderer, adjustedCommand);
        }
    }
}

static void BridgeInstallViewportAspect(const D3DPRESENT_PARAMETERS *actual) {
    if (!bridge_projection_original || bridge_world_viewport) return;
    void **slot = (void **)(uintptr_t)0x8fffa4, **matrixSlot = (void **)(uintptr_t)0x8fffb8;
    static const BYTE bytes[] = {0x55,0x8b,0xec,0x83,0xec,0x0c,0x89,0x4d,0xf4};
    static const BYTE viewportBytes[] = {0x55,0x8b,0xec,0x83,0xec,0x44,0x89,0x4d,0xc0};
    if (!BridgeRange(slot, 24, FALSE) ||
        !BridgeRange((void *)(uintptr_t)0x69b150, sizeof(viewportBytes), FALSE) ||
        memcmp((void *)(uintptr_t)0x69b150, viewportBytes, sizeof(viewportBytes)) ||
        !BridgeRange((void *)(uintptr_t)0x69b600, sizeof(bytes), FALSE) ||
        memcmp((void *)(uintptr_t)0x69b600, bytes, sizeof(bytes))) return;
    BOOL knownConsumer = *matrixSlot == (void *)(uintptr_t)0x69b600;
    BOOL knownViewport = *slot == (void *)(uintptr_t)0x69b150;
#ifdef GIZMO_RENDER_TRACE
    knownConsumer = knownConsumer || *matrixSlot == (void *)BridgeTrace14;
    knownViewport = knownViewport || *slot == (void *)BridgeTraceViewport;
#endif
    if (!knownConsumer || !knownViewport) { Log("world viewport aspect: command consumer mismatch"); return; }
    DWORD protection, unused;
    if (!VirtualProtect(slot, 24, PAGE_READWRITE, &protection)) return;
    bridge_output_width = actual->BackBufferWidth;
    bridge_output_height = actual->BackBufferHeight;
    bridge_world_matrix = (BridgeWorldMatrixFn)*matrixSlot;
    bridge_world_viewport = (BridgeWorldMatrixFn)*slot;
    InterlockedExchangePointer(matrixSlot, (void *)BridgeWorldProjection);
    InterlockedExchangePointer(slot, (void *)BridgeViewportProjection);
    VirtualProtect(slot, 24, protection, &unused);
    Log("world viewport aspect: installed paired projection/viewport correction for backbuffer letterboxing");
}
