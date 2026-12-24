/* Diagnostic-only engine and D3D viewport tracing. Compile with GIZMO_RENDER_TRACE.
 * The focused build observes viewport, render-target, and scissor state changes. */
typedef void (__thiscall *BridgeRenderCommandFn)(void *, const BYTE *);
#define BRIDGE_RENDER_MATRIX_MAX 96
#define BRIDGE_RENDER_VIEWPORT_MAX 128
#define BRIDGE_RENDER_43_MAX 64

typedef struct BridgeRenderViewportSample {
    D3DVIEWPORT9 viewport;
    UINT targetWidth, targetHeight, backbufferWidth, backbufferHeight;
    D3DFORMAT targetFormat, backbufferFormat;
    BOOL sameSurface;
} BridgeRenderViewportSample;

static BridgeRenderCommandFn bridge_matrix_commands[3];
static float bridge_trace_matrices[3][BRIDGE_RENDER_MATRIX_MAX][16];
static unsigned bridge_trace_count[3];
static float bridge_trace_43_matrices[BRIDGE_RENDER_43_MAX][16];
static volatile LONG bridge_trace_43_count;
static BridgeRenderCommandFn bridge_viewport_command;
static BridgeRenderViewportSample bridge_trace_viewports[BRIDGE_RENDER_VIEWPORT_MAX];
static volatile LONG bridge_viewport_trace_count;
#ifdef GIZMO_PAUSE_SHOP_TRACE
#define BRIDGE_FOCUSED_VIEWPORT_MAX 256
#define BRIDGE_FOCUSED_PROJECTION_MAX 64
typedef struct BridgeFocusedViewportSample {
    D3DVIEWPORT9 viewport;
    RECT scissor;
    uintptr_t targetObject, backbufferObject;
    UINT targetWidth, targetHeight, backbufferWidth, backbufferHeight;
    D3DFORMAT targetFormat, backbufferFormat;
    DWORD scissorEnabled;
    DWORD lastLogTick;
    const char *lastEvent;
    uintptr_t lastCaller;
    BOOL sameSurface;
} BridgeFocusedViewportSample;
static BridgeFocusedViewportSample bridge_focused_viewports[BRIDGE_FOCUSED_VIEWPORT_MAX];
static volatile LONG bridge_focused_viewport_count;
static float bridge_focused_projections[BRIDGE_FOCUSED_PROJECTION_MAX][16];
static volatile LONG bridge_focused_projection_count;

static BOOL BridgeTraceAspect43(float aspect) {
    return isfinite(aspect) && aspect >= 1.25f && aspect <= 1.45f;
}
#endif

static void BridgeTraceOutputState(IDirect3DDevice9 *device,
        D3DSURFACE_DESC *targetDesc, D3DSURFACE_DESC *backbufferDesc, BOOL *sameSurface) {
    IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
    memset(targetDesc, 0, sizeof(*targetDesc));
    memset(backbufferDesc, 0, sizeof(*backbufferDesc));
    *sameSurface = FALSE;
    if (!device) return;
    if (SUCCEEDED(IDirect3DDevice9_GetRenderTarget(device, 0, &target)) && target)
        IDirect3DSurface9_GetDesc(target, targetDesc);
    if (SUCCEEDED(IDirect3DDevice9_GetBackBuffer(device, 0, 0,
            D3DBACKBUFFER_TYPE_MONO, &backbuffer)) && backbuffer)
        IDirect3DSurface9_GetDesc(backbuffer, backbufferDesc);
    *sameSurface = target && backbuffer && target == backbuffer;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);
}

static BOOL BridgeTraceSameViewportSample(const BridgeRenderViewportSample *sample,
        const D3DVIEWPORT9 *viewport, const D3DSURFACE_DESC *targetDesc,
        const D3DSURFACE_DESC *backbufferDesc, BOOL sameSurface) {
    return !memcmp(&sample->viewport, viewport, sizeof(*viewport)) &&
        sample->targetWidth == targetDesc->Width && sample->targetHeight == targetDesc->Height &&
        sample->targetFormat == targetDesc->Format &&
        sample->backbufferWidth == backbufferDesc->Width &&
        sample->backbufferHeight == backbufferDesc->Height &&
        sample->backbufferFormat == backbufferDesc->Format && sample->sameSurface == sameSurface;
}

#ifdef GIZMO_PAUSE_SHOP_TRACE
static void BridgeTraceFocusedDeviceState(IDirect3DDevice9 *device,
        const char *event, const void *caller, HRESULT operationResult) {
    if (!device || FAILED(operationResult)) return;
    D3DVIEWPORT9 viewport; ZeroMemory(&viewport, sizeof(viewport));
    if (FAILED(IDirect3DDevice9_GetViewport(device, &viewport))) return;
    D3DSURFACE_DESC targetDesc, backbufferDesc; BOOL sameSurface;
    BridgeTraceOutputState(device, &targetDesc, &backbufferDesc, &sameSurface);
    float viewAspect = viewport.Height ? (float)viewport.Width / viewport.Height : 0.0f;
    float targetAspect = targetDesc.Height ? (float)targetDesc.Width / targetDesc.Height : 0.0f;
    BOOL centeredViewport = sameSurface &&
        (viewport.X != 0 || viewport.Width != backbufferDesc.Width);
    BOOL offscreen43 = !sameSurface && BridgeTraceAspect43(targetAspect);
    IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
    IDirect3DDevice9_GetRenderTarget(device, 0, &target);
    IDirect3DDevice9_GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &backbuffer);
    uintptr_t targetObject = (uintptr_t)target, backbufferObject = (uintptr_t)backbuffer;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);

    RECT scissor; ZeroMemory(&scissor, sizeof(scissor));
    DWORD scissorEnabled = 0;
    HRESULT scissorResult = IDirect3DDevice9_GetScissorRect(device, &scissor);
    HRESULT enabledResult = IDirect3DDevice9_GetRenderState(device, D3DRS_SCISSORTESTENABLE,
        &scissorEnabled);
    BOOL constrainedScissor = SUCCEEDED(scissorResult) && SUCCEEDED(enabledResult) && scissorEnabled &&
        (scissor.left > 0 || scissor.top > 0 ||
         scissor.right < (LONG)targetDesc.Width || scissor.bottom < (LONG)targetDesc.Height);
    BOOL relevantOffscreen = !sameSurface &&
        (offscreen43 || (targetDesc.Width >= backbufferDesc.Width / 2 &&
                         targetDesc.Height >= backbufferDesc.Height / 2));
    if (!(BridgeTraceAspect43(viewAspect) || relevantOffscreen || centeredViewport || constrainedScissor)) return;

    LONG count = bridge_focused_viewport_count;
    if (count > BRIDGE_FOCUSED_VIEWPORT_MAX) count = BRIDGE_FOCUSED_VIEWPORT_MAX;
    DWORD now = GetTickCount();
    uintptr_t callerAddress = (uintptr_t)caller;
    for (LONG i = 0; i < count; ++i) {
        BridgeFocusedViewportSample *seen = &bridge_focused_viewports[i];
        BOOL sameState = !memcmp(&seen->viewport, &viewport, sizeof(viewport)) &&
            seen->targetObject == targetObject && seen->backbufferObject == backbufferObject &&
            seen->targetWidth == targetDesc.Width && seen->targetHeight == targetDesc.Height &&
            seen->targetFormat == targetDesc.Format &&
            seen->backbufferWidth == backbufferDesc.Width &&
            seen->backbufferHeight == backbufferDesc.Height &&
            seen->backbufferFormat == backbufferDesc.Format &&
            seen->sameSurface == sameSurface && seen->scissorEnabled == scissorEnabled &&
            !memcmp(&seen->scissor, &scissor, sizeof(scissor));
        if (!sameState || seen->lastEvent != event || seen->lastCaller != callerAddress) continue;
        if (now - seen->lastLogTick < 1000) return;
        seen->lastLogTick = now; seen->lastEvent = event; seen->lastCaller = callerAddress;
        Log("pause/shop D3D state sample%ld tick=%lu event=%s caller=%p result=0x%08lx "
            "view=%lu,%lu %lux%lu aspect=%.6f target=%p %lux%lu fmt=%u "
            "backbuffer=%p %lux%lu fmt=%u same=%d scissor_hr=0x%08lx enabled_hr=0x%08lx "
            "scissor=%ld,%ld..%ld,%ld enabled=%lu",
            i, (unsigned long)now, event, caller, (unsigned long)operationResult,
            (unsigned long)viewport.X, (unsigned long)viewport.Y,
            (unsigned long)viewport.Width, (unsigned long)viewport.Height, viewAspect,
            (void *)targetObject, (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height,
            (unsigned)targetDesc.Format, (void *)backbufferObject,
            (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height,
            (unsigned)backbufferDesc.Format, sameSurface ? 1 : 0,
            (unsigned long)scissorResult, (unsigned long)enabledResult,
            (long)scissor.left, (long)scissor.top, (long)scissor.right, (long)scissor.bottom,
            (unsigned long)scissorEnabled);
        return;
    }

    LONG index = InterlockedIncrement(&bridge_focused_viewport_count) - 1;
    if (index < 0 || index >= BRIDGE_FOCUSED_VIEWPORT_MAX) return;
    BridgeFocusedViewportSample *sample = &bridge_focused_viewports[index];
    sample->viewport = viewport; sample->scissor = scissor;
    sample->targetObject = targetObject; sample->backbufferObject = backbufferObject;
    sample->targetWidth = targetDesc.Width; sample->targetHeight = targetDesc.Height;
    sample->targetFormat = targetDesc.Format;
    sample->backbufferWidth = backbufferDesc.Width; sample->backbufferHeight = backbufferDesc.Height;
    sample->backbufferFormat = backbufferDesc.Format;
    sample->scissorEnabled = scissorEnabled; sample->sameSurface = sameSurface;
    sample->lastLogTick = now; sample->lastEvent = event; sample->lastCaller = callerAddress;
    Log("pause/shop D3D state sample%ld tick=%lu event=%s caller=%p result=0x%08lx "
        "view=%lu,%lu %lux%lu aspect=%.6f target=%p %lux%lu fmt=%u "
        "backbuffer=%p %lux%lu fmt=%u same=%d scissor_hr=0x%08lx enabled_hr=0x%08lx "
        "scissor=%ld,%ld..%ld,%ld enabled=%lu",
        index, (unsigned long)now, event, caller, (unsigned long)operationResult,
        (unsigned long)viewport.X, (unsigned long)viewport.Y,
        (unsigned long)viewport.Width, (unsigned long)viewport.Height, viewAspect,
        (void *)targetObject, (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height,
        (unsigned)targetDesc.Format, (void *)backbufferObject,
        (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height,
        (unsigned)backbufferDesc.Format, sameSurface ? 1 : 0,
        (unsigned long)scissorResult, (unsigned long)enabledResult,
        (long)scissor.left, (long)scissor.top, (long)scissor.right, (long)scissor.bottom,
        (unsigned long)scissorEnabled);
}

typedef HRESULT (STDMETHODCALLTYPE *BridgeSetViewportFn)(IDirect3DDevice9 *, const D3DVIEWPORT9 *);
typedef HRESULT (STDMETHODCALLTYPE *BridgeSetRenderTargetFn)(IDirect3DDevice9 *, DWORD, IDirect3DSurface9 *);
typedef HRESULT (STDMETHODCALLTYPE *BridgeSetScissorRectFn)(IDirect3DDevice9 *, const RECT *);
typedef HRESULT (STDMETHODCALLTYPE *BridgeSetRenderStateFn)(IDirect3DDevice9 *, D3DRENDERSTATETYPE, DWORD);
static BridgeSetViewportFn bridge_d3d_set_viewport_original;
static BridgeSetRenderTargetFn bridge_d3d_set_render_target_original;
static BridgeSetScissorRectFn bridge_d3d_set_scissor_rect_original;
static BridgeSetRenderStateFn bridge_d3d_set_render_state_original;
static void **bridge_d3d_state_vtable;

static HRESULT STDMETHODCALLTYPE BridgeTraceD3DSetViewport(IDirect3DDevice9 *device,
        const D3DVIEWPORT9 *viewport) {
    const void *caller = __builtin_return_address(0);
    HRESULT result = bridge_d3d_set_viewport_original(device, viewport);
    if (viewport) BridgeTraceFocusedDeviceState(device, "SetViewport", caller, result);
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceD3DSetRenderTarget(IDirect3DDevice9 *device,
        DWORD index, IDirect3DSurface9 *target) {
    const void *caller = __builtin_return_address(0);
    HRESULT result = bridge_d3d_set_render_target_original(device, index, target);
    if (index == 0) BridgeTraceFocusedDeviceState(device, "SetRenderTarget", caller, result);
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceD3DSetScissorRect(IDirect3DDevice9 *device,
        const RECT *rect) {
    const void *caller = __builtin_return_address(0);
    HRESULT result = bridge_d3d_set_scissor_rect_original(device, rect);
    BridgeTraceFocusedDeviceState(device, "SetScissorRect", caller, result);
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceD3DSetRenderState(IDirect3DDevice9 *device,
        D3DRENDERSTATETYPE state, DWORD value) {
    const void *caller = __builtin_return_address(0);
    HRESULT result = bridge_d3d_set_render_state_original(device, state, value);
    if (state == D3DRS_SCISSORTESTENABLE)
        BridgeTraceFocusedDeviceState(device, "SetScissorTest", caller, result);
    return result;
}

static BOOL BridgePatchD3DTraceSlot(IDirect3DDevice9 *device, size_t slot,
        void *replacement, void **original, const char *name) {
    void **vtable = (void **)device->lpVtbl;
    DWORD protection = 0, restored = 0;
    if (!*original && vtable[slot] != replacement) *original = vtable[slot];
    if (!*original || *original == replacement) {
        Log("pause/shop D3D state trace: original %s is invalid", name);
        return FALSE;
    }
    if (vtable[slot] == replacement) return TRUE;
    if (!VirtualProtect(&vtable[slot], sizeof(void *), PAGE_EXECUTE_READWRITE, &protection)) {
        Log("pause/shop D3D state trace: cannot patch %s error=%lu", name,
            (unsigned long)GetLastError());
        return FALSE;
    }
    vtable[slot] = replacement;
    BOOL ok = VirtualProtect(&vtable[slot], sizeof(void *), protection, &restored);
    Log("pause/shop D3D state trace: installed %s slot=%u protected=%d",
        name, (unsigned)slot, ok ? 1 : 0);
    return TRUE;
}

static void BridgeInstallD3DViewportTrace(IDirect3DDevice9 *device) {
    if (!device) return;
    void **vtable = (void **)device->lpVtbl;
    const size_t entries = sizeof(struct IDirect3DDevice9Vtbl) / sizeof(void *);
    const size_t bytes = sizeof(struct IDirect3DDevice9Vtbl);
    const size_t viewportSlot = offsetof(struct IDirect3DDevice9Vtbl, SetViewport) / sizeof(void *);
    const size_t renderTargetSlot = offsetof(struct IDirect3DDevice9Vtbl, SetRenderTarget) / sizeof(void *);
    const size_t scissorSlot = offsetof(struct IDirect3DDevice9Vtbl, SetScissorRect) / sizeof(void *);
    const size_t renderStateSlot = offsetof(struct IDirect3DDevice9Vtbl, SetRenderState) / sizeof(void *);
    if (bridge_d3d_state_vtable == vtable) return;
    if (entries != 119 || viewportSlot != 47 || renderTargetSlot != 37 ||
        scissorSlot != 75 || renderStateSlot != 57 || !BridgeRange(vtable, bytes, FALSE)) {
        Log("pause/shop D3D state trace: vtable check failed entries=%u slots=%u,%u,%u,%u",
            (unsigned)entries, (unsigned)renderTargetSlot, (unsigned)viewportSlot,
            (unsigned)renderStateSlot, (unsigned)scissorSlot);
        return;
    }
    BOOL installed = TRUE;
    installed &= BridgePatchD3DTraceSlot(device, renderTargetSlot,
        (void *)BridgeTraceD3DSetRenderTarget, (void **)&bridge_d3d_set_render_target_original, "SetRenderTarget");
    installed &= BridgePatchD3DTraceSlot(device, viewportSlot,
        (void *)BridgeTraceD3DSetViewport, (void **)&bridge_d3d_set_viewport_original, "SetViewport");
    installed &= BridgePatchD3DTraceSlot(device, renderStateSlot,
        (void *)BridgeTraceD3DSetRenderState, (void **)&bridge_d3d_set_render_state_original, "SetRenderState");
    installed &= BridgePatchD3DTraceSlot(device, scissorSlot,
        (void *)BridgeTraceD3DSetScissorRect, (void **)&bridge_d3d_set_scissor_rect_original, "SetScissorRect");
    if (installed) bridge_d3d_state_vtable = vtable;
    else Log("pause/shop D3D state trace: one or more hooks could not be installed");
}

static void BridgeTraceFocusedProjection(const float *matrix, const BYTE *command,
        const D3DVIEWPORT9 *viewport, IDirect3DDevice9 *device) {
    if (!matrix || !(matrix[0] > 0.0f) || !(matrix[5] > 0.0f) ||
        !isfinite(matrix[0]) || !isfinite(matrix[5]) ||
        !BridgeTraceAspect43(matrix[5] / matrix[0])) return;
    LONG count = bridge_focused_projection_count;
    if (count > BRIDGE_FOCUSED_PROJECTION_MAX) count = BRIDGE_FOCUSED_PROJECTION_MAX;
    for (LONG i = 0; i < count; ++i)
        if (!memcmp(matrix, bridge_focused_projections[i], 64)) return;
    LONG index = InterlockedIncrement(&bridge_focused_projection_count) - 1;
    if (index < 0 || index >= BRIDGE_FOCUSED_PROJECTION_MAX) return;
    memcpy(bridge_focused_projections[index], matrix, 64);
    D3DSURFACE_DESC targetDesc, backbufferDesc; BOOL sameSurface;
    BridgeTraceOutputState(device, &targetDesc, &backbufferDesc, &sameSurface);
    BOOL perspective = matrix[11] == -1.0f && matrix[15] == 0.0f;
    Log("pause/shop projection candidate%ld: ratio=%.7g perspective=%d cmd=%p "
        "viewport=%lu,%lu %lux%lu target=%lux%lu backbuffer=%lux%lu same=%d",
        index, matrix[5] / matrix[0], perspective ? 1 : 0, command,
        (unsigned long)viewport->X, (unsigned long)viewport->Y,
        (unsigned long)viewport->Width, (unsigned long)viewport->Height,
        (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height,
        (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height,
        sameSurface ? 1 : 0);
    for (unsigned row = 0; row < 4; ++row)
        Log("pause/shop projection candidate%ld row%u: %.9g %.9g %.9g %.9g",
            index, row, matrix[row*4], matrix[row*4+1], matrix[row*4+2], matrix[row*4+3]);
}
#endif

static void __fastcall BridgeTraceViewport(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused;
    bridge_viewport_command(renderer, command);
    if (renderer != (BYTE *)(uintptr_t)0x926790) return;
    IDirect3DDevice9 *device = *(IDirect3DDevice9 **)(renderer + 0x74);
    D3DVIEWPORT9 viewport;
    if (!device || FAILED(IDirect3DDevice9_GetViewport(device, &viewport))) return;
    D3DSURFACE_DESC targetDesc, backbufferDesc;
    BOOL sameSurface;
    BridgeTraceOutputState(device, &targetDesc, &backbufferDesc, &sameSurface);
#ifdef GIZMO_PAUSE_SHOP_TRACE
    BridgeTraceFocusedDeviceState(device, "engine viewport", command, S_OK);
#endif
    if (bridge_viewport_trace_count >= BRIDGE_RENDER_VIEWPORT_MAX) return;
    LONG count = bridge_viewport_trace_count;
    if (count > BRIDGE_RENDER_VIEWPORT_MAX) count = BRIDGE_RENDER_VIEWPORT_MAX;
    for (LONG i = 0; i < count; ++i)
        if (BridgeTraceSameViewportSample(&bridge_trace_viewports[i], &viewport,
                &targetDesc, &backbufferDesc, sameSurface)) return;
    LONG index = InterlockedIncrement(&bridge_viewport_trace_count) - 1;
    if (index < 0 || index >= BRIDGE_RENDER_VIEWPORT_MAX) return;
    BridgeRenderViewportSample *sample = &bridge_trace_viewports[index];
    sample->viewport = viewport;
    sample->targetWidth = targetDesc.Width; sample->targetHeight = targetDesc.Height;
    sample->targetFormat = targetDesc.Format;
    sample->backbufferWidth = backbufferDesc.Width; sample->backbufferHeight = backbufferDesc.Height;
    sample->backbufferFormat = backbufferDesc.Format; sample->sameSurface = sameSurface;
    Log("render viewport sample%ld tick=%lu: view=%lu,%lu %lux%lu depth=%.6g..%.6g "
        "target=%lux%lu fmt=%u backbuffer=%lux%lu fmt=%u same=%d",
        index, (unsigned long)GetTickCount(), (unsigned long)viewport.X, (unsigned long)viewport.Y,
        (unsigned long)viewport.Width, (unsigned long)viewport.Height, viewport.MinZ, viewport.MaxZ,
        (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height, (unsigned)targetDesc.Format,
        (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height,
        (unsigned)backbufferDesc.Format, sameSurface ? 1 : 0);
}

static void BridgeTraceProjection43(const float *matrix, const BYTE *command,
        const D3DVIEWPORT9 *viewport, IDirect3DDevice9 *device) {
    if (!matrix || matrix[11] != -1.0f || matrix[15] != 0.0f || !(matrix[0] > 0.0f) ||
        !(matrix[5] > 0.0f) || !isfinite(matrix[0]) || !isfinite(matrix[5])) return;
    float aspect = matrix[5] / matrix[0];
    if (aspect < 1.25f || aspect > 1.45f) return;
    LONG count = bridge_trace_43_count;
    if (count > BRIDGE_RENDER_43_MAX) count = BRIDGE_RENDER_43_MAX;
    for (LONG i = 0; i < count; ++i)
        if (!memcmp(matrix, bridge_trace_43_matrices[i], 64)) return;
    LONG index = InterlockedIncrement(&bridge_trace_43_count) - 1;
    if (index < 0 || index >= BRIDGE_RENDER_43_MAX) return;
    memcpy(bridge_trace_43_matrices[index], matrix, 64);
    D3DSURFACE_DESC targetDesc, backbufferDesc;
    BOOL sameSurface;
    BridgeTraceOutputState(device, &targetDesc, &backbufferDesc, &sameSurface);
    Log("render 4:3 projection candidate%ld: aspect=%.7g m00=%.7g m11=%.7g cmd=%p source=%p "
        "viewport=%lu,%lu %lux%lu target=%lux%lu backbuffer=%lux%lu same=%d",
        index, aspect, matrix[0], matrix[5], command, matrix,
        (unsigned long)viewport->X, (unsigned long)viewport->Y,
        (unsigned long)viewport->Width, (unsigned long)viewport->Height,
        (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height,
        (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height, sameSurface ? 1 : 0);
}

static void BridgeTraceMatrix(BYTE *renderer, const BYTE *command, unsigned kind) {
    if (renderer == (BYTE *)(uintptr_t)0x926790 && BridgeRange(command, 8, FALSE)) {
        const float *m = *(const float **)(command + 4);
        if (m && BridgeRange(m, 64, FALSE)) {
            IDirect3DDevice9 *device = *(IDirect3DDevice9 **)(renderer + 0x74);
            D3DVIEWPORT9 viewport;
            ZeroMemory(&viewport, sizeof(viewport));
            if (device) IDirect3DDevice9_GetViewport(device, &viewport);
#ifdef GIZMO_PAUSE_SHOP_TRACE
            if (kind == 1) BridgeTraceFocusedProjection(m, command, &viewport, device);
#endif
            if (kind == 1) BridgeTraceProjection43(m, command, &viewport, device);
            if (bridge_trace_count[kind] < BRIDGE_RENDER_MATRIX_MAX) {
                unsigned n;
                for (n = 0; n < bridge_trace_count[kind]; ++n)
                    if (!memcmp(m, bridge_trace_matrices[kind][n], 64)) break;
                if (n == bridge_trace_count[kind]) {
                    memcpy(bridge_trace_matrices[kind][bridge_trace_count[kind]++], m, 64);
                    D3DSURFACE_DESC targetDesc, backbufferDesc;
                    BOOL sameSurface;
                    BridgeTraceOutputState(device, &targetDesc, &backbufferDesc, &sameSurface);
                    Log("render matrix kind%u sample%u: cmd=%p source=%p opcode=%u viewport=%lu,%lu %lux%lu "
                        "target=%lux%lu backbuffer=%lux%lu same=%d",
                        kind + 13, n, command, m, command[0], (unsigned long)viewport.X,
                        (unsigned long)viewport.Y, (unsigned long)viewport.Width, (unsigned long)viewport.Height,
                        (unsigned long)targetDesc.Width, (unsigned long)targetDesc.Height,
                        (unsigned long)backbufferDesc.Width, (unsigned long)backbufferDesc.Height, sameSurface ? 1 : 0);
                    for (unsigned r = 0; r < 4; ++r)
                        Log("render matrix kind%u sample%u row%u: %.9g %.9g %.9g %.9g", kind + 13, n, r,
                            m[r*4], m[r*4+1], m[r*4+2], m[r*4+3]);
                }
            }
        }
    }
    bridge_matrix_commands[kind](renderer, command);
}

static void __fastcall BridgeTrace13(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused; BridgeTraceMatrix(renderer, command, 0);
}
static void __fastcall BridgeTrace14(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused; BridgeTraceMatrix(renderer, command, 1);
}
static void __fastcall BridgeTrace15(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused; BridgeTraceMatrix(renderer, command, 2);
}

static void BridgeInstallRenderTrace(void) {
    void **slots = (void **)(uintptr_t)0x8fffb4;
    const uintptr_t functions[] = {0x69b5b0, 0x69b600, 0x69b650};
    void *callbacks[] = {(void *)BridgeTrace13, (void *)BridgeTrace14, (void *)BridgeTrace15};
    static const BYTE bytes[] = {0x55,0x8b,0xec,0x83,0xec,0x0c,0x89,0x4d,0xf4};
    if (!BridgeRange(slots, 3 * sizeof(*slots), FALSE)) return;
    for (unsigned n = 0; n < 3; ++n) {
        if (slots[n] != (void *)functions[n] ||
            !BridgeRange((void *)functions[n], sizeof(bytes), FALSE) ||
            memcmp((void *)functions[n], bytes, sizeof(bytes))) {
            Log("render trace: signature mismatch"); return;
        }
    }
    void **viewportSlot = (void **)(uintptr_t)0x8fffa4;
    static const BYTE viewportBytes[] = {0x55,0x8b,0xec,0x83,0xec,0x44,0x89,0x4d,0xc0};
    if (!BridgeRange(viewportSlot, sizeof(*viewportSlot), FALSE) ||
        *viewportSlot != (void *)(uintptr_t)0x69b150 ||
        !BridgeRange((void *)(uintptr_t)0x69b150, sizeof(viewportBytes), FALSE) ||
        memcmp((void *)(uintptr_t)0x69b150, viewportBytes, sizeof(viewportBytes))) {
        Log("render trace: viewport signature mismatch"); return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(slots, 3 * sizeof(*slots), PAGE_READWRITE, &protection)) return;
    for (unsigned n = 0; n < 3; ++n) {
        bridge_matrix_commands[n] = (BridgeRenderCommandFn)slots[n];
        InterlockedExchangePointer(slots + n, callbacks[n]);
    }
    VirtualProtect(slots, 3 * sizeof(*slots), protection, &unused);
    if (VirtualProtect(viewportSlot, sizeof(*viewportSlot), PAGE_READWRITE, &protection)) {
        bridge_viewport_command = (BridgeRenderCommandFn)*viewportSlot;
        InterlockedExchangePointer(viewportSlot, (void *)BridgeTraceViewport);
        VirtualProtect(viewportSlot, sizeof(*viewportSlot), protection, &unused);
    }
    Log("render trace: matrix commands 13/14/15 installed (96 distinct matrices each); "
        "128 distinct viewport/target states and 64 distinct 4:3 projections maximum");
}
