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

static void BridgeInstallStartupTrace(void) {
    void **menuSlot = (void **)(uintptr_t)0x8a63cc; /* EUIMenu vtable 0x8a6398, slot 13 */
    void **iconSlot = (void **)(uintptr_t)0x8a65f4;  /* EUIIcon vtable 0x8a65c0, slot 13 */
    void **splashSlot = (void **)(uintptr_t)0x8ad264;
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

    /* The splash loader lives in a resource-method table rather than a vtable, so
     * it is only reached if that table still holds the traced address. A mismatch
     * here is a finding too: it means the static address no longer names it. */
    if (BridgeRange(splashSlot, sizeof(*splashSlot), FALSE) &&
        *splashSlot == (void *)(uintptr_t)0x696f00) {
        DWORD splashProtection, unused;
        if (VirtualProtect(splashSlot, sizeof(*splashSlot), PAGE_READWRITE, &splashProtection)) {
            bridge_splash_load = (BridgeSplashLoadFn)*splashSlot;
            InterlockedExchangePointer((PVOID volatile *)splashSlot, (PVOID)BridgeStartupSplashLoad);
            VirtualProtect(splashSlot, sizeof(*splashSlot), splashProtection, &unused);
            Log("startup trace: Splash.arc loader 0x696f00 scoped (8 samples)");
        }
    } else {
        Log("startup trace: Splash.arc loader cell 0x8ad264 does not hold 0x696f00; not scoped");
    }
}