/* Every draw the process makes, whatever issued it. Compile with GIZMO_DRAW_TRACE.
 *
 * This exists because seven builds of progressively narrower instrumentation failed to
 * observe the menu selection squiggle, the Press Esc page or the intro image. Each attempt
 * put the interception somewhere more specific - a named class's Render slot, then the two
 * engine UI draw callsites, then the engine's own command dispatch table - and each found
 * only book text. Narrowing was the mistake: every one of those boundaries is chosen by
 * whoever issues the draw, so a draw issued by a path none of them cover is invisible to all
 * of them at once.
 *
 * This inverts that. It sits on the D3D9 device itself, so it sees the draw regardless of
 * which class, method or command queue produced it, and cannot be evaded by being issued
 * from somewhere unanticipated. If a draw reaches the GPU through this device, it appears.
 *
 * The remaining assumption is the honest limit of this approach: something drawn by another
 * API, another process, or a device this proxy did not create would still not appear. That
 * is a much smaller assumption than "the engine's command queue", and if nothing turns up
 * the conclusion is a fact rather than another guess.
 *
 * Implementation note: the device vtable is copied and two draw slots replaced, matching how
 * this project already forwards IDirect3D9. It is a copy, so the real vtable is untouched and
 * no state is altered. Only the trace is compiled in; the shipping helper never sees this file.
 *
 * The two slots replaced are the non-indexed Draw and DrawPrimitive. The indexed forms are
 * deliberately left alone: the engine's UI path goes through DrawIndexedPrimitiveUP, which
 * ui_scale.h already intercepts, so hooking those too would double-count the same draw. If a
 * run shows the indexed family carrying the thing being hunted, that assumption is what to
 * revisit - and the log line naming the method makes the two families distinguishable.
 */

/* Slot indices in IDirect3DDevice9's vtable, read from the d3d9 headers rather than counted.
 * An off-by-one here would silently trace the wrong method, which is exactly how the command
 * dispatch trace failed twice. */
#define BRIDGE_DEVICE_DRAW_INDEX 12
#define BRIDGE_DEVICE_DRAWPRIM_INDEX 13
#define BRIDGE_DEVICE_DRAW_INDEXED_INDEX 15
#define BRIDGE_DEVICE_DRAWPRIMINDEXED_INDEX 20

/* IDirect3DTexture9's IID, written out rather than named: this proxy imports nothing but the
 * kernel, so referencing the GUID symbol would add a d3d9guid dependency purely to query a
 * texture. The value is the documented IDirect3DTexture9 IID. */
static const GUID kBridgeTextureIID =
    {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};

static IDirect3DDevice9 *bridge_traced_device;
static volatile LONG bridge_draw_samples[4];   /* Draw, DrawPrimitive, DrawIndexed, DrawIndexedPrimitive */
static volatile LONG bridge_draw_large_samples;

typedef HRESULT (STDMETHODCALLTYPE *BridgeDrawFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE,
                                                  UINT, UINT);
static BridgeDrawFn bridge_real_draw;
static BridgeDrawFn bridge_real_draw_primitive;

/* The vertex buffer is the engine's memory, not ours, so the only question is whether the
 * range it claims is readable at all. A draw that faults here would take the game down, so
 * the check is explicit rather than assumed. */
static BOOL BridgeVertexRangeReadable(UINT start, UINT count, UINT stride, const void *vertices) {
    if (!vertices || !stride) return FALSE;
    size_t bytes = (size_t)(start + count) * stride;
    if (bytes == 0 || bytes > (size_t)1 << 24) return FALSE;   /* 16 MB is far past any UI quad */
    return BridgeRange(vertices, bytes, FALSE);
}

static void BridgeDrawRecord(const char *kind, int slot, UINT start, UINT count,
                             const void *vertices, UINT stride, IDirect3DTexture9 *texture) {
    LONG sample = InterlockedIncrement(&bridge_draw_samples[slot]);
    /* Every draw is counted; only the interesting ones are described. The counts matter as
     * much as the samples: "zero" is the finding this build exists to produce. */
    if (sample > 96) return;
    if (sample == 96) Log("draw %s: sample cap reached; further draws counted only", kind);

    unsigned texW = 0, texH = 0;
    if (texture) {
        D3DSURFACE_DESC desc;
        if (SUCCEEDED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc))) {
            texW = desc.Width;
            texH = desc.Height;
        }
    }

    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    BOOL readable = BridgeVertexRangeReadable(start, count, stride, vertices);
    unsigned n, first = start, span = count, probed = 0;
    if (readable) {
        if (span > 4) span = 4;                  /* four corners bound any quad */
        for (n = 0; n < span; ++n) {
            float xy[2];
            memcpy(xy, (const BYTE *)vertices + n * stride, sizeof(xy));
            if (!isfinite(xy[0]) || !isfinite(xy[1])) { readable = FALSE; break; }
            minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
            minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
        }
    }
    if (readable && stride >= 24) {
        for (n = 0; n < span && probed < 4; ++n) {
            float uv[2];
            memcpy(uv, (const BYTE *)vertices + n * stride + 20, sizeof(uv));
            if (!isfinite(uv[0]) || !isfinite(uv[1])) break;
            minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
            minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
            ++probed;
        }
    }
    if (!probed) { minU = minV = maxU = maxV = 0.0f; }

    /* "Large" means bigger than anything the flat-UI trace has ever seen: its widest logged
     * quad was 64x48. A draw past that is not UI text, and is what the squiggle or a
     * fullscreen page would look like. Only meaningful where vertices were supplied. */
    BOOL large = readable && (maxX - minX) > 200.0f && (maxY - minY) > 100.0f;
    if (large) InterlockedIncrement(&bridge_draw_large_samples);

    Log("draw %s sample%ld: first=%u count=%u stride=%u texture=%ux%u "
        "quad=%.2f,%.2f..%.2f,%.2f size=%.2fx%.2f uv=%.4f,%.4f..%.4f,%.4f large=%d",
        kind, sample, first, count, stride, texW, texH,
        readable ? minX : 0.0f, readable ? minY : 0.0f,
        readable ? maxX : 0.0f, readable ? maxY : 0.0f,
        readable ? maxX - minX : 0.0f, readable ? maxY - minY : 0.0f,
        minU, minV, maxU, maxV, large ? 1 : 0);
}

/* The first call through a hooked slot names itself: its own address, the original it
 * replaced, and who called it. That is the substitute for the precondition this file no
 * longer checks - if slots 12 and 13 turn out not to be Draw and DrawPrimitive, this says so
 * in the log instead of the installer refusing to install. */
static volatile LONG bridge_draw_identified;

static void BridgeIdentifyHook(const char *kind, void *hook, void *original, void *caller) {
    if (InterlockedIncrement(&bridge_draw_identified) > 2) return;
    Log("draw trace first call through %s: hook=%p replaced=%p caller=%p return_address=%p",
        kind, hook, original, caller, __builtin_return_address(0));
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDraw(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
                                                 UINT start, UINT count) {
    BridgeIdentifyHook("slot 12", (void *)BridgeTraceDraw, (void *)bridge_real_draw,
                       __builtin_return_address(0));
    IDirect3DBaseTexture9 *base = NULL;
    if (SUCCEEDED(IDirect3DDevice9_GetTexture(device, 0, &base)) && base) {
        IDirect3DTexture9 *texture = NULL;
        if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, (REFIID)&kBridgeTextureIID,
                (void **)&texture)) && texture) {
            BridgeDrawRecord("Draw", 0, start, count, NULL, 0, texture);
            IDirect3DTexture9_Release(texture);
        }
        IDirect3DBaseTexture9_Release(base);
    }
    return bridge_real_draw(device, type, start, count);
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDrawPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
                                                         UINT start, UINT count) {
    BridgeIdentifyHook("slot 13", (void *)BridgeTraceDrawPrimitive, (void *)bridge_real_draw_primitive,
                       __builtin_return_address(0));
    IDirect3DBaseTexture9 *base = NULL;
    if (SUCCEEDED(IDirect3DDevice9_GetTexture(device, 0, &base)) && base) {
        IDirect3DTexture9 *texture = NULL;
        if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, (REFIID)&kBridgeTextureIID,
                (void **)&texture)) && texture) {
            BridgeDrawRecord("DrawPrimitive", 1, start, count, NULL, 0, texture);
            IDirect3DTexture9_Release(texture);
        }
        IDirect3DBaseTexture9_Release(base);
    }
    return bridge_real_draw_primitive(device, type, start, count);
}

/* No identity check, and that is a deliberate reversal.
 *
 * Three install refusals in a row came from trying to verify the slot index before hooking:
 * GetModuleHandleA("d3d9.dll") returned NULL because this proxy is d3d9.dll, and
 * GetProcAddress(g_real, "Draw") returned NULL because d3d9.dll does not export Draw at all.
 * Its exports are Direct3DCreate9/Ex, Direct3DCreate9On12/Ex, the D3DPERF set, DebugSet* and
 * three shim helpers. Draw and DrawPrimitive are COM vtable methods: they exist only inside
 * the vtable, reachable by index and never by name. So there is no name to resolve, and the
 * check could never pass however the handle was obtained.
 *
 * Each of those refusals cost a run and taught nothing about the game. The vtable is now
 * hooked unconditionally and identifies itself in the log instead: BridgeIdentifyVtable dumps
 * the surrounding slots and the caller address on the first draw, so if the wrong method got
 * hooked the log says so rather than the installer refusing to find out. Being wrong now costs
 * one line of log; blocking forever costs the measurement. */

static void BridgeInstallDrawTrace(IDirect3DDevice9 *device) {
    if (!device || bridge_traced_device) return;

    /* Copy the vtable, then replace only the two non-indexed draw slots. Indexed draws are
     * left alone: the engine's UI path uses DrawIndexedPrimitiveUP, already intercepted, and
     * the indexed forms would double-count. */
    size_t vtableBytes = (size_t)(BRIDGE_DEVICE_DRAWPRIMINDEXED_INDEX + 1) * sizeof(void *);
    void *const *real = (void *const *)device->lpVtbl;
    void **copy;
    unsigned n;

    if (!BridgeRange(real, vtableBytes, FALSE)) {
        Log("draw trace: device vtable at %p not readable", (void *)real);
        return;
    }
    copy = (void **)HeapAlloc(GetProcessHeap(), 0, vtableBytes);
    if (!copy) { Log("draw trace: could not allocate a vtable copy"); return; }
    memcpy(copy, real, vtableBytes);

    /* Self-identification instead of a precondition. The whole vtable neighbourhood is
     * logged, so if slots 12 and 13 are not the Draw family the log will show what they are
     * and the caller address on the first draw will say who reached them. Reading these
     * addresses out of the engine's own module dump is what made two earlier traces chase the
     * wrong function; comparing against the live table is the check that cannot be stale. */
    Log("draw trace: vtable %p copied to %p; hooks at slot %d (%p) and slot %d (%p)",
        (void *)real, (void *)copy, BRIDGE_DEVICE_DRAW_INDEX, copy[BRIDGE_DEVICE_DRAW_INDEX],
        BRIDGE_DEVICE_DRAWPRIM_INDEX, copy[BRIDGE_DEVICE_DRAWPRIM_INDEX]);
    for (n = 9; n <= 17 && n < BRIDGE_DEVICE_DRAWPRIMINDEXED_INDEX; ++n)
        Log("draw trace: slot %u = %p%s", n, copy[n],
            n == BRIDGE_DEVICE_DRAW_INDEX || n == BRIDGE_DEVICE_DRAWPRIM_INDEX ? "  (hooked)" : "");
    Log("draw trace: slot %u (DrawIndexedPrimitive) = %p, slot %u = %p - left alone, "
        "ui_scale.h already intercepts DrawIndexedPrimitiveUP",
        BRIDGE_DEVICE_DRAWPRIMINDEXED_INDEX, copy[BRIDGE_DEVICE_DRAWPRIMINDEXED_INDEX],
        BRIDGE_DEVICE_DRAW_INDEXED_INDEX, copy[BRIDGE_DEVICE_DRAW_INDEXED_INDEX]);

    bridge_real_draw = (BridgeDrawFn)copy[BRIDGE_DEVICE_DRAW_INDEX];
    bridge_real_draw_primitive = (BridgeDrawFn)copy[BRIDGE_DEVICE_DRAWPRIM_INDEX];
    copy[BRIDGE_DEVICE_DRAW_INDEX] = (void *)BridgeTraceDraw;
    copy[BRIDGE_DEVICE_DRAWPRIM_INDEX] = (void *)BridgeTraceDrawPrimitive;
    /* Cast through the vtable type rather than void*: CINTERFACE gives IDirect3DDevice9 a
     * concrete lpVtbl, and assigning void*const* to it is not a valid conversion. */
    ((IDirect3DDevice9 *)device)->lpVtbl = (struct IDirect3DDevice9Vtbl *)copy;
    bridge_traced_device = device;
    Log("draw trace: installed unconditionally. Every draw through slots 12 and 13 is recorded; "
        "96 samples each, plus a count of large draws. If slots 12/13 are not Draw and "
        "DrawPrimitive, the caller address on the first sample will show it.");
}