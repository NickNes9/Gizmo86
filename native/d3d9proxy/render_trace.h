/* Diagnostic-only engine command tracing. Compile with GIZMO_RENDER_TRACE.
 * No draw state or matrix values are modified. Never wrap native D3D vtables. */
typedef void (__thiscall *BridgeRenderCommandFn)(void *, const BYTE *);
static BridgeRenderCommandFn bridge_matrix_commands[3];
static float bridge_trace_matrices[3][24][16];
static unsigned bridge_trace_count[3];
static BridgeRenderCommandFn bridge_viewport_command;
static D3DVIEWPORT9 bridge_trace_viewport;
static unsigned bridge_viewport_trace_count;

static void __fastcall BridgeTraceViewport(BYTE *renderer, void *unused, const BYTE *command) {
    (void)unused;
    bridge_viewport_command(renderer, command);
    if (renderer == (BYTE *)(uintptr_t)0x926790 && bridge_viewport_trace_count < 32) {
        IDirect3DDevice9 *device = *(IDirect3DDevice9 **)(renderer + 0x74);
        D3DVIEWPORT9 viewport;
        if (device && SUCCEEDED(IDirect3DDevice9_GetViewport(device, &viewport)) &&
            (!bridge_viewport_trace_count || memcmp(&viewport, &bridge_trace_viewport, sizeof(viewport)))) {
            bridge_trace_viewport = viewport;
            Log("render viewport sample%u tick=%lu: x=%lu y=%lu width=%lu height=%lu depth=%.9g..%.9g",
                bridge_viewport_trace_count++, (unsigned long)GetTickCount(),
                (unsigned long)viewport.X, (unsigned long)viewport.Y,
                (unsigned long)viewport.Width, (unsigned long)viewport.Height, viewport.MinZ, viewport.MaxZ);
        }
    }
}

static void BridgeTraceMatrix(BYTE *renderer, const BYTE *command, unsigned kind) {
    if (renderer == (BYTE *)(uintptr_t)0x926790 && bridge_trace_count[kind] < 24 &&
        BridgeRange(command, 8, FALSE)) {
        const float *m = *(const float **)(command + 4);
        if (m && BridgeRange(m, 64, FALSE)) {
            unsigned n;
            for (n = 0; n < bridge_trace_count[kind]; ++n)
                if (!memcmp(m, bridge_trace_matrices[kind][n], 64)) break;
            if (n == bridge_trace_count[kind]) {
                memcpy(bridge_trace_matrices[kind][bridge_trace_count[kind]++], m, 64);
                Log("render matrix kind%u sample%u: cmd=%p source=%p opcode=%u", kind + 13, n, command, m, command[0]);
                IDirect3DDevice9 *device = *(IDirect3DDevice9 **)(renderer + 0x74);
                D3DVIEWPORT9 viewport;
                if (device && SUCCEEDED(IDirect3DDevice9_GetViewport(device, &viewport)))
                    Log("render matrix kind%u sample%u viewport: x=%lu y=%lu width=%lu height=%lu", kind + 13, n,
                        (unsigned long)viewport.X, (unsigned long)viewport.Y,
                        (unsigned long)viewport.Width, (unsigned long)viewport.Height);
                for (unsigned r = 0; r < 4; ++r)
                    Log("render matrix kind%u sample%u row%u: %.9g %.9g %.9g %.9g", kind + 13, n, r,
                        m[r*4], m[r*4+1], m[r*4+2], m[r*4+3]);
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
    Log("render trace: engine matrix commands 13/14/15 installed (24 distinct matrices each maximum)");
}
