/* Bounded, read-only diagnostic for the two open R03 items: the menu selection
 * underline and the startup still image. Compile with GIZMO_STARTUP_TRACE.
 *
 * Neither item has an established producer. This adds no geometry change and
 * replaces no native D3D vtable entry; it forwards to the original and logs.
 *
 * Why these two hooks and not the ones already present:
 *
 *   - `ui_graphics_trace.h` scopes EUIDDMenuIconItem (0x89D8D8) and EUIDDShaderIcon
 *     (0x89E3F0). The pause capture in docs/RUNTIME-HUD-TRACE.md recorded zero
 *     entries for both, so those classes are ruled out as the underline producer.
 *     Re-running them would only confirm that again.
 *
 *   - The underline is a book/menu element, and the book's own render vtable never
 *     produced an entry either (`EUIInventoryMenu` Render hook had zero entries).
 *     So the producer is still unidentified, which means the useful thing to
 *     measure is the boundary every UI image shares, not any one class.
 *
 *   - `ui_scale.h` already installs a draw interceptor at the two engine UI
 *     draw callsites (0x69CC35 / 0x69EDCE) but only logs when it *changes* a quad,
 *     and only the first four. That is right for a shipping build and useless for
 *     this question: a path that should be corrected but is not produces no log at
 *     all. BridgeStartupImageLog records the decision either way.
 *
 * Proven facts this relies on, all read from
 * artifacts/research/runtime-r00b-20261005/module.bin (mapped base 0x400000):
 *
 *   - EUIMenu vtable 0x8A6398, slot 13 (+0x34) is cell 0x8A63CC -> 0x63D3E0.
 *     Prologue `55 8b ec 83 ec 7c 89 4d a8`, epilogue `8b e5 5d c2 08 00`.
 *   - 0x63D3E0 early-outs when `[this+0xB4]` is null, so that field is the resource.
 *   - It divides the screen descriptor at 0x920DF0 (+0x0C and +0x10) by the stored
 *     image dimensions at `[this+0xB8]` and `[this+0xBC]`, independently per axis.
 *     That per-axis divide is the mechanism that stretches a square splash to the
 *     window's aspect, and it is why a 512x512 Splash.arc member distorts at 16:9.
 *   - `Data/Splash.arc` (string 0x8AD224) is referenced once, from 0x696F62 inside
 *     callback 0x696F00, which loads it at 512x512 through archive loader 0x714C39.
 *   - `FB_texture%d.bmp` (string 0x8AD234) is referenced once, from 0x6973F6 inside
 *     callback 0x6973E0, driven by the counter at global 0x925D48.
 *   - `SplashBig` (string 0x87D208) is referenced once, from 0x4BA6E0.
 *   - Both splash callbacks sit in one resource-method table: 0x6973E0 at cell
 *     0x8AD264 and 0x696F00 at cell 0x8AD26C, between 0x8AD248 and 0x8AD278. That
 *     table is what this file patches rather than a class vtable.
 *
 * Which of these actually feeds the startup screen is unproven, and that is the
 * question. If EUIMenu renders it, the log names the owner, the texture dimensions
 * and the quad rectangle, and the fix is a per-axis correction at a known boundary.
 * If EUIMenu never fires during startup, the image arrives by a different route
 * entirely and the splash callbacks need the scope instead.
 */

typedef void (__thiscall *BridgeStartupImageRenderFn)(void *, void *, void *);
static BridgeStartupImageRenderFn bridge_startup_menu_render;
static BridgeStartupImageRenderFn bridge_startup_icon_render;
static volatile LONG bridge_startup_menu_samples;
static volatile LONG bridge_startup_icon_samples;
static volatile LONG bridge_startup_image_samples;
static volatile LONG bridge_startup_splash_loads;

/* One decision record per distinct image quad, so a run answers the question
 * whether or not ui_scale.h would have corrected anything. */
static void BridgeStartupImageLog(const char *ownerLabel, void *owner, void *resource,
                                  const void *vertices, BOOL wouldChange) {
    if (InterlockedIncrement(&bridge_startup_image_samples) > 24) return;
    if (!vertices) return;

    /* The texture IID is written out here rather than named, matching ui_scale.h:
     * this proxy deliberately imports nothing but the kernel, so a named
     * IDirect3DTexture9 variable would need d3d9guid at link time. */
    static const GUID textureInterface =
        {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};
    IDirect3DTexture9 *texture = NULL;
    D3DSURFACE_DESC desc;
    memset(&desc, 0, sizeof(desc));
    if (resource && SUCCEEDED(IDirect3DResource9_QueryInterface((IDirect3DResource9 *)resource,
            &textureInterface, (void **)&texture))) {
        if (FAILED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)))
            memset(&desc, 0, sizeof(desc));
        IDirect3DTexture9_Release(texture);
    }

    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    float uv[2], xy[2];
    unsigned n;
    for (n = 0; n < 4; ++n) {
        memcpy(uv, (const BYTE *)vertices + n * 28 + 20, sizeof(uv));
        memcpy(xy, (const BYTE *)vertices + n * 28, sizeof(xy));
        minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
        minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
        minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
        minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
    }

    Log("startup image sample: owner=%s this=%p vtable=%p resource=%p texture=%lux%lu "
        "uv=%.6f,%.6f..%.6f,%.6f quad=%.2f,%.2f..%.2f,%.2f would_adjust=%d",
        ownerLabel, owner, BridgeRange(owner, sizeof(void *), FALSE) ? *(void **)owner : NULL,
        resource, (unsigned long)desc.Width, (unsigned long)desc.Height,
        minU, minV, maxU, maxV, minX, minY, maxX, maxY, wouldChange ? 1 : 0);
    if (desc.Width && desc.Height && maxU > minU && maxV > minV)
        Log("startup image aspect: texture %lux%lu active %.6f quad %.6f (%.3f:1)",
            (unsigned long)desc.Width, (unsigned long)desc.Height,
            ((maxU - minU) * (float)desc.Width) / ((maxV - minV) * (float)desc.Height),
            (maxX - minX) / (maxY - minY), (maxX - minX) / (maxY - minY));
}

/* EUIMenu slot 13. Logs the resource and the two stored dimensions the producer
 * divides the screen descriptor by, which is the per-axis stretch itself. */
static void __fastcall BridgeStartupMenuImage(void *owner, void *unused, void *arg1, void *arg2) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_startup_menu_samples);
    if (sample <= 16 && BridgeRange(owner, 0xC0, FALSE)) {
        IDirect3DTexture9 *texture = NULL;
        void *resource = *(void **)((BYTE *)owner + 0xb4);
        DWORD width = *(DWORD *)((BYTE *)owner + 0xb8);
        DWORD height = *(DWORD *)((BYTE *)owner + 0xbc);
        DWORD screenWidth = 0, screenHeight = 0;
        void *descriptor = *(void **)(uintptr_t)0x920DF0;
        if (descriptor && BridgeRange(descriptor, 0x14, FALSE)) {
            screenWidth = *(DWORD *)((BYTE *)descriptor + 0x0c);
            screenHeight = *(DWORD *)((BYTE *)descriptor + 0x10);
        }
        BridgeStartupImageLog("EUIMenu", owner, resource, NULL, FALSE);
        Log("startup EUIMenu sample%ld: owner=%p arg1=%p arg2=%p resource=%p "
            "image_dims=%lux%lu screen=%lux%lu per_axis=%.6f,%.6f",
            sample, owner, arg1, arg2, resource,
            (unsigned long)width, (unsigned long)height,
            (unsigned long)screenWidth, (unsigned long)screenHeight,
            width ? (float)screenWidth / (float)width : 0.0f,
            height ? (float)screenHeight / (float)height : 0.0f);
    }
    bridge_startup_menu_render(owner, arg1, arg2);
}

/* EUIIcon slot 13. Shares the icon helper with EUIMenu, so it is logged for the
 * same reason: it is one of the two owners of opcode 0x29. */
static void __fastcall BridgeStartupIconImage(void *owner, void *unused, void *arg1, void *arg2) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_startup_icon_samples);
    if (sample <= 16 && BridgeRange(owner, 0xC0, FALSE))
        Log("startup EUIIcon sample%ld: owner=%p arg1=%p arg2=%p scale_product=%.6f,%.6f",
            sample, owner, arg1, arg2,
            *(float *)((BYTE *)owner + 0xfc), *(float *)((BYTE *)owner + 0x100));
    bridge_startup_icon_render(owner, arg1, arg2);
}

/* The splash archive callback, entered at 0x696F00. Scoped rather than patched:
 * it is a resource load, so seeing it execute at all is the answer to whether the
 * startup image comes through Splash.arc at all. */
typedef void (__thiscall *BridgeSplashLoadFn)(void *, void *);
static BridgeSplashLoadFn bridge_splash_load;
static BridgeSplashLoadFn bridge_texture_load;
static volatile LONG bridge_startup_texture_loads;

static void __fastcall BridgeStartupSplashLoad(void *owner, void *unused, void *arg) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_startup_splash_loads);
    if (sample <= 8)
        Log("startup splash load sample%ld: owner=%p arg=%p result_slot=%p",
            sample, owner, arg,
            BridgeRange((BYTE *)owner + 0x34, sizeof(void *), FALSE) ?
                *(void **)((BYTE *)owner + 0x34) : NULL);
    bridge_splash_load(owner, arg);
}

/* Counter only. Whether the FB_texture path runs at all is itself the finding. */
static void __fastcall BridgeStartupTextureLoad(void *owner, void *unused, void *arg) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_startup_texture_loads);
    if (sample <= 8)
        Log("startup FB_texture load sample%ld: owner=%p arg=%p slot_28=%p",
            sample, owner, arg,
            BridgeRange((BYTE *)owner + 0x28, sizeof(void *), FALSE) ?
                *(void **)((BYTE *)owner + 0x28) : NULL);
    bridge_texture_load(owner, arg);
}

/* Report every engine UI quad, owner unknown.
 *
 * Three separate class guesses have now produced zero samples - EUIDDMenuIconItem,
 * EUIDDShaderIcon and EUIInventoryMenu - so the underline's draw path is outside
 * every named scope tried so far. Rather than guess a fourth class, this is called
 * from BridgeUiPrimitive, which every flat UI quad must pass through on its way to
 * the image draw at 0x69cc35 or the glyph draw at 0x69edce.
 *
 * Unconditional on purpose. The uniform scaler below only logs when it *changes* a
 * quad, which is right for a shipping build and useless for this question: a path
 * that should be corrected but is not produces no line at all, which is exactly the
 * shape of the bug being chased. The scaler's own log already covers changed quads,
 * so this adds the half it left alone.
 *
 * The 640x480 question is answered by the log rather than assumed. The 2026-10-07 run
 * showed seven quads at y 602..648 scaled by factors 0.75/1.0, and y>480 means they
 * are not in the logical space the scaler assumes. Whether they are screen-space
 * already - in which case scaling them is wrong - or belong to a different layer is
 * decided by printing each quad's rectangle next to the backbuffer size, not by
 * picking a reading here.
 *
 * One line per distinct quad, not per draw. Run 2 spent all 160 samples on eight publisher
 * marks redrawn about twenty times each, and the main menu - where the underline actually
 * lives - never reached the log at all. Counting draws is the wrong budget when a static
 * screen redraws itself every frame: what identifies a quad is its rectangle and UV range,
 * not how often it is submitted. A repeat bumps a counter and returns silently, so the
 * first sighting is logged in full and the menu gets the remaining budget.
 *
 * Comparison is quantised to a quarter pixel, because the redraw carries sub-pixel jitter
 * and an exact float compare would call every frame a new quad. Bounded at 128 distinct
 * quads - comfortably more than any one screen in this game, and small enough that a screen
 * of unique geometry cannot flood the log either.
 */
typedef struct BridgeStartupSeenQuad {
    float minX, minY, maxX, maxY, minU, minV, maxU, maxV;
    unsigned width, height, draws;
} BridgeStartupSeenQuad;
#define BRIDGE_STARTUP_SEEN_MAX 128
static BridgeStartupSeenQuad bridge_startup_seen[BRIDGE_STARTUP_SEEN_MAX];
static volatile LONG bridge_startup_seen_count;
static volatile LONG bridge_startup_duplicate_draws;

/* Quantise so redraw jitter does not read as a different quad. */
static LONG BridgeStartupQuadKey(float minX, float minY, float maxX, float maxY,
                                 float minU, float minV, float maxU, float maxV) {
    return (LONG)((minX + 8192.0f) * 4.0f) | (LONG)((minY + 8192.0f) * 4.0f) << 10 |
           (LONG)((maxX + 8192.0f) * 4.0f) << 20 | (LONG)((maxY + 8192.0f) * 4.0f) << 30;
}

static void BridgeStartupLogQuad(const char *kind, IDirect3DDevice9 *device,
                                D3DFORMAT format, const void *vertices, UINT stride) {
    if (device != *(IDirect3DDevice9 **)(uintptr_t)(0x926790 + 0x74) ||
        !BridgeRange(vertices, 4 * (SIZE_T)stride, FALSE)) return;

    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    float xy[2], uv[2];
    unsigned n;
    for (n = 0; n < 4; ++n) {
        memcpy(xy, (const BYTE *)vertices + n * stride, sizeof(xy));
        memcpy(uv, (const BYTE *)vertices + n * stride + 20, sizeof(uv));
        if (!isfinite(xy[0]) || !isfinite(xy[1]) || !isfinite(uv[0]) || !isfinite(uv[1])) return;
        minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
        minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
        minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
        minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
    }

    /* A redraw of an already-logged quad only counts. */
    LONG key = BridgeStartupQuadKey(minX, minY, maxX, maxY, minU, minV, maxU, maxV);
    LONG index, count = bridge_startup_seen_count;
    for (index = 0; index < count && index < BRIDGE_STARTUP_SEEN_MAX; ++index) {
        if (BridgeStartupQuadKey(bridge_startup_seen[index].minX, bridge_startup_seen[index].minY,
                                 bridge_startup_seen[index].maxX, bridge_startup_seen[index].maxY,
                                 bridge_startup_seen[index].minU, bridge_startup_seen[index].minV,
                                 bridge_startup_seen[index].maxU, bridge_startup_seen[index].maxV) == key) {
            bridge_startup_seen[index].draws++;
            InterlockedIncrement(&bridge_startup_duplicate_draws);
            return;
        }
    }
    index = InterlockedIncrement(&bridge_startup_seen_count) - 1;
    if (index < 0 || index >= BRIDGE_STARTUP_SEEN_MAX) {
        /* Table full: every later draw is a duplicate for budget purposes. */
        InterlockedIncrement(&bridge_startup_duplicate_draws);
        return;
    }
    bridge_startup_seen[index].minX = minX; bridge_startup_seen[index].minY = minY;
    bridge_startup_seen[index].maxX = maxX; bridge_startup_seen[index].maxY = maxY;
    bridge_startup_seen[index].minU = minU; bridge_startup_seen[index].minV = minV;
    bridge_startup_seen[index].maxU = maxU; bridge_startup_seen[index].maxV = maxV;
    bridge_startup_seen[index].draws = 1;

    static const GUID textureIID =
        {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};
    IDirect3DBaseTexture9 *base = NULL;
    IDirect3DTexture9 *texture = NULL;
    D3DSURFACE_DESC desc;
    memset(&desc, 0, sizeof(desc));
    if (SUCCEEDED(IDirect3DDevice9_GetTexture(device, 0, &base)) && base) {
        if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, &textureIID, (void **)&texture)) && texture) {
            if (FAILED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)))
                memset(&desc, 0, sizeof(desc));
            IDirect3DTexture9_Release(texture);
        }
        IDirect3DBaseTexture9_Release(base);
    }
    bridge_startup_seen[index].width = desc.Width;
    bridge_startup_seen[index].height = desc.Height;

    /* The startup publisher-mark band. Measured at y 592..663 at both window sizes tested,
     * far below any book menu row, whose lowest ends at y 354. Expressed against the
     * backbuffer height from the viewport rather than from bridge_ui_height, which lives in
     * ui_scale.h and is included after this file - startup_trace.h has to come first because
     * engine_bridge.h uses its install hook.
     *
     * This replaces an earlier outside_640x480 flag, which was not measuring what its name
     * implied - it recorded that a quad's coordinates exceeded 640x480, not that it lived in
     * a different coordinate space, and it was read as the latter. The book's two text
     * columns straddle x=640, so that flag separated the two columns instead of separating
     * startup artwork from menu text. */
    D3DVIEWPORT9 bandViewport;
    float bandHeight = 0.0f;
    if (SUCCEEDED(IDirect3DDevice9_GetViewport(device, &bandViewport)))
        bandHeight = (float)bandViewport.Height;
    BOOL startupBand = bandHeight > 0.0f && minY >= bandHeight * 0.80f;
    D3DVIEWPORT9 viewport;
    if (SUCCEEDED(IDirect3DDevice9_GetViewport(device, &viewport)))
        Log("ui quad %ld: kind=%s format=%u texture=%lux%lu quad=%.3f,%.3f..%.3f,%.3f "
            "size=%.3fx%.3f uv=%.4f,%.4f..%.4f,%.4f startup_band=%d viewport=%lux%lu",
            index, kind, (unsigned)format, (unsigned long)desc.Width, (unsigned long)desc.Height,
            minX, minY, maxX, maxY, maxX - minX, maxY - minY,
            minU, minV, maxU, maxV, startupBand ? 1 : 0,
            (unsigned long)viewport.Width, (unsigned long)viewport.Height);
    else
        Log("ui quad %ld: kind=%s format=%u texture=%lux%lu quad=%.3f,%.3f..%.3f,%.3f "
            "size=%.3fx%.3f uv=%.4f,%.4f..%.4f,%.4f startup_band=%d",
            index, kind, (unsigned)format, (unsigned long)desc.Width, (unsigned long)desc.Height,
            minX, minY, maxX, maxY, maxX - minX, maxY - minY,
            minU, minV, maxU, maxV, startupBand ? 1 : 0);
}

static void *bridge_startup_text_owners[64];
static BridgeStartupImageRenderFn bridge_startup_text_render;
static volatile LONG bridge_startup_menu_text_owner_count;
#ifdef GIZMO_R09_TRACE
static void BridgeR09LogMarker(const char *event);
#endif

static DWORD BridgeStartupTextWord(void *owner, unsigned offset) {
    DWORD value = 0;
    if (BridgeRange((BYTE *)owner + offset, sizeof(value), FALSE))
        memcpy(&value, (BYTE *)owner + offset, sizeof(value));
    return value;
}

static void BridgeStartupLogTextOwner(void *owner) {
    if (!BridgeRange(owner, 0xe8, FALSE)) return;
    void *vtable = *(void **)owner;
    for (unsigned i = 0; i < 64; ++i) {
        void *seen = InterlockedCompareExchangePointer(
            (PVOID volatile *)&bridge_startup_text_owners[i], NULL, NULL);
        if (seen == owner) return;
    }
    for (unsigned i = 0; i < 64; ++i) {
        if (InterlockedCompareExchangePointer(
                (PVOID volatile *)&bridge_startup_text_owners[i], owner, NULL) == NULL) {
            DWORD f80 = BridgeStartupTextWord(owner, 0x80);
            DWORD f84 = BridgeStartupTextWord(owner, 0x84);
            DWORD f88 = BridgeStartupTextWord(owner, 0x88);
            DWORD f8c = BridgeStartupTextWord(owner, 0x8c);
            DWORD f90 = BridgeStartupTextWord(owner, 0x90);
            DWORD f94 = BridgeStartupTextWord(owner, 0x94);
            float layout80, layout84, layout88, layout8c, offset90, offset94;
            memcpy(&layout80, &f80, sizeof(layout80));
            memcpy(&layout84, &f84, sizeof(layout84));
            memcpy(&layout88, &f88, sizeof(layout88));
            memcpy(&layout8c, &f8c, sizeof(layout8c));
            memcpy(&offset90, &f90, sizeof(offset90));
            memcpy(&offset94, &f94, sizeof(offset94));
            Log("startup menu text: class=%s owner=%p vtable=%p visible=%08lx text=%p children=%p "
                "layout=%g,%g,%g,%g offsets=%g,%g",
                vtable == (void *)(uintptr_t)0x8a64b0 ? "EUITextIcon" : "EUIDDMenuTextItem",
                owner, vtable, (unsigned long)BridgeStartupTextWord(owner, 0x74),
                (void *)(uintptr_t)BridgeStartupTextWord(owner, 0xe4),
                (void *)(uintptr_t)BridgeStartupTextWord(owner, 0x64),
                layout80, layout84, layout88, layout8c, offset90, offset94);
#if defined(GIZMO_DRAW_TRACE) || defined(GIZMO_R09_TRACE)
            /* The main book menu has five EUIDDMenuTextItem rows. Arm the small-
             * mesh diagnostic only after that live owner set appears, so intro,
             * publisher, and gameplay meshes do not consume its bounded budget. */
            if (vtable == (void *)(uintptr_t)0x89ded0 &&
                InterlockedIncrement(&bridge_startup_menu_text_owner_count) == 5) {
#ifdef GIZMO_DRAW_TRACE
                InterlockedExchange(&bridge_draw_menu_phase, 1);
                Log("menu D3D trace: armed after five main-menu text owners");
#endif
#ifdef GIZMO_R09_TRACE
                BridgeR09LogMarker("main_menu");
#endif
            }
#endif
            return;
        }
    }
}

static void __fastcall BridgeStartupTextRender(void *owner, void *unused, void *arg1, void *arg2) {
    (void)unused;
    BridgeStartupLogTextOwner(owner);
    bridge_startup_text_render(owner, arg1, arg2);
}

static void BridgeInstallStartupTextTrace(void) {
    void **textIconSlot = (void **)(uintptr_t)0x8a64e4; /* EUITextIcon, slot 13 */
    void **menuTextSlot = (void **)(uintptr_t)0x89df04; /* EUIDDMenuTextItem, slot 13 */
    static const BYTE renderCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc};
    if (!BridgeRange(textIconSlot, sizeof(*textIconSlot), FALSE) ||
        !BridgeRange(menuTextSlot, sizeof(*menuTextSlot), FALSE) ||
        !BridgeRange((void *)(uintptr_t)0x63eaa0, sizeof(renderCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x63eaa0, renderCode, sizeof(renderCode)) ||
        *textIconSlot != (void *)(uintptr_t)0x63eaa0 ||
        *menuTextSlot != (void *)(uintptr_t)0x63eaa0) {
        Log("startup trace: EUITextIcon/menu-text render slots or signature mismatch");
        return;
    }

    DWORD textProtection, itemProtection, unused;
    if (!VirtualProtect(textIconSlot, sizeof(*textIconSlot), PAGE_READWRITE, &textProtection)) {
        Log("startup trace: could not make EUITextIcon render slot writable");
        return;
    }
    if (!VirtualProtect(menuTextSlot, sizeof(*menuTextSlot), PAGE_READWRITE, &itemProtection)) {
        VirtualProtect(textIconSlot, sizeof(*textIconSlot), textProtection, &unused);
        Log("startup trace: could not make EUIDDMenuTextItem render slot writable");
        return;
    }

    bridge_startup_text_render = (BridgeStartupImageRenderFn)*textIconSlot;
    InterlockedExchangePointer((PVOID volatile *)textIconSlot, (PVOID)BridgeStartupTextRender);
    InterlockedExchangePointer((PVOID volatile *)menuTextSlot, (PVOID)BridgeStartupTextRender);
    VirtualProtect(textIconSlot, sizeof(*textIconSlot), textProtection, &unused);
    VirtualProtect(menuTextSlot, sizeof(*menuTextSlot), itemProtection, &unused);
    Log("startup trace: EUITextIcon and EUIDDMenuTextItem layout/child scopes installed");
}
static void BridgeInstallStartupTrace(void) {
    void **menuSlot = (void **)(uintptr_t)0x8a63cc; /* EUIMenu vtable 0x8a6398, slot 13 */
    void **iconSlot = (void **)(uintptr_t)0x8a65f4;  /* EUIIcon vtable 0x8a65c0, slot 13 */
    /* Corrected cell after the 2026-10-07 run. The first pass wired 0x8ad264, which
     * the log reported as not holding 0x696f00 - correctly, because that cell holds
     * the other callback. The resource-method table reads:
     *   0x8ad264 -> 0x6973e0  (FB_texture%d.bmp loader)
     *   0x8ad26c -> 0x696f00  (Splash.arc loader)
     * so the splash loader is one dword further on. Verified against the run's own
     * log rather than against the header comment, which had it right all along. */
    void **splashSlot = (void **)(uintptr_t)0x8ad26c;
    void **textureSlot = (void **)(uintptr_t)0x8ad264;
    static const BYTE menuCode[] = {0x55,0x8b,0xec,0x83,0xec,0x7c,0x89,0x4d,0xa8};
    static const BYTE iconCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc};
    static const BYTE ret8[] = {0xc2,0x08,0x00};

    if (!BridgeRange(menuSlot, sizeof(*menuSlot), FALSE) ||
        !BridgeRange(iconSlot, sizeof(*iconSlot), FALSE) ||
        !BridgeRange((void *)(uintptr_t)0x63d3e0, sizeof(menuCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x63d3e0, menuCode, sizeof(menuCode)) ||
        !BridgeRange((void *)(uintptr_t)0x63fe40, sizeof(iconCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x63fe40, iconCode, sizeof(iconCode)) ||
        *menuSlot != (void *)(uintptr_t)0x63d3e0 ||
        *iconSlot != (void *)(uintptr_t)0x63fe40) {
        Log("startup trace: EUIMenu/EUIIcon slot or signature mismatch; image owners not scoped");
    } else {
        DWORD menuProtection, iconProtection, unused;
        if (VirtualProtect(menuSlot, sizeof(*menuSlot), PAGE_READWRITE, &menuProtection) &&
            VirtualProtect(iconSlot, sizeof(*iconSlot), PAGE_READWRITE, &iconProtection)) {
            bridge_startup_menu_render = (BridgeStartupImageRenderFn)*menuSlot;
            bridge_startup_icon_render = (BridgeStartupImageRenderFn)*iconSlot;
            InterlockedExchangePointer((PVOID volatile *)menuSlot, (PVOID)BridgeStartupMenuImage);
            InterlockedExchangePointer((PVOID volatile *)iconSlot, (PVOID)BridgeStartupIconImage);
            VirtualProtect(menuSlot, sizeof(*menuSlot), menuProtection, &unused);
            VirtualProtect(iconSlot, sizeof(*iconSlot), iconProtection, &unused);
            Log("startup trace: EUIMenu and EUIIcon image producers scoped (16 samples each)");
        } else {
            Log("startup trace: could not write the image producer vtable cells");
            VirtualProtect(menuSlot, sizeof(*menuSlot), PAGE_READWRITE, &unused);
        }
    }

    /* The splash loaders live in a resource-method table rather than a vtable, so
     * each is only scoped if its cell still holds the traced address. A mismatch is
     * reported rather than ignored: the 2026-10-07 run showed that a cell addressed
     * one dword early fails silently and costs a whole run. */
    if (BridgeRange(splashSlot, sizeof(*splashSlot), FALSE) &&
        *splashSlot == (void *)(uintptr_t)0x696f00) {
        DWORD splashProtection, unused;
        if (VirtualProtect(splashSlot, sizeof(*splashSlot), PAGE_READWRITE, &splashProtection)) {
            bridge_splash_load = (BridgeSplashLoadFn)*splashSlot;
            InterlockedExchangePointer((PVOID volatile *)splashSlot, (PVOID)BridgeStartupSplashLoad);
            VirtualProtect(splashSlot, sizeof(*splashSlot), splashProtection, &unused);
            Log("startup trace: Splash.arc loader 0x696f00 scoped at cell 0x8ad26c (8 samples)");
        } else {
            Log("startup trace: cell 0x8ad26c held 0x696f00 but could not be made writable");
        }
    } else {
        Log("startup trace: Splash.arc loader cell 0x8ad26c does not hold 0x696f00 (found %p); not scoped",
            BridgeRange(splashSlot, sizeof(*splashSlot), FALSE) ? *splashSlot : NULL);
    }

    /* The FB_texture loader is scoped only as a counter. It is not a candidate
     * producer for either open item, and seeing whether it runs at all separates
     * "the startup still image never loads a texture" from "it loads one by a route
     * we have not found yet". */
    if (BridgeRange(textureSlot, sizeof(*textureSlot), FALSE) &&
        *textureSlot == (void *)(uintptr_t)0x6973e0) {
        DWORD textureProtection, unused;
        if (VirtualProtect(textureSlot, sizeof(*textureSlot), PAGE_READWRITE, &textureProtection)) {
            bridge_texture_load = (BridgeSplashLoadFn)*textureSlot;
            InterlockedExchangePointer((PVOID volatile *)textureSlot, (PVOID)BridgeStartupTextureLoad);
            VirtualProtect(textureSlot, sizeof(*textureSlot), textureProtection, &unused);
            Log("startup trace: FB_texture loader 0x6973e0 scoped at cell 0x8ad264 (counter only)");
        }
    } else {
        Log("startup trace: FB_texture loader cell 0x8ad264 does not hold 0x6973e0; not scoped");
    }
    BridgeInstallStartupTextTrace();
}
