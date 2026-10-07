/* Bounded diagnostics for engine-owned UI render methods.
 * This does not replace any native D3D vtable entry or alter render data. */
typedef void (__thiscall *BridgeUiGraphicsRenderFn)(void *, void *, void *);
static BridgeUiGraphicsRenderFn bridge_ui_menu_icon_render;
static BridgeUiGraphicsRenderFn bridge_ui_shader_icon_render;
static BridgeUiGraphicsRenderFn bridge_ui_hud_main_render;
static BridgeUiGraphicsRenderFn bridge_ui_hud_life_meter_render;
static volatile LONG bridge_ui_menu_icon_samples;
static volatile LONG bridge_ui_shader_icon_samples;
static volatile LONG bridge_ui_hud_main_samples;
static volatile LONG bridge_ui_hud_life_meter_samples;
static volatile LONG bridge_ui_matrix_samples;

typedef struct BridgeUiGraphicsOwner {
    void *owner;
    const char *class_name;
    struct BridgeUiGraphicsOwner *previous;
} BridgeUiGraphicsOwner;
static __thread BridgeUiGraphicsOwner *bridge_ui_graphics_owner;

static void BridgeUiGraphicsLogOwner(const char *className, void *owner, void *arg1, void *arg2,
                                     volatile LONG *counter) {
    LONG sample = InterlockedIncrement(counter);
    if (sample > 12) return;
    void **vtable = NULL;
    if (BridgeRange(owner, sizeof(void *), FALSE)) vtable = *(void ***)owner;
    void **contextVtable = NULL;
    if (BridgeRange(arg1, sizeof(void *), FALSE)) contextVtable = *(void ***)arg1;

    Log("UI graphics owner sample%ld: class=%s owner=%p vtable=%p arg1=%p arg1_vtable=%p arg2=%p",
        sample, className, owner, vtable, arg1, contextVtable, arg2);

    /* MenuIconItem's +0x80/+0x88 node position and +0xc8/+0xcc size words
       were separately observed in the prior icon-context trace. */
    if (className[0] == 'M' && BridgeRange(owner, 0xd0, FALSE)) {
        Log("UI graphics menu item sample%ld: position=%.9g,%.9g size_words=%lu,%lu effect=%p",
            sample, *(float *)((BYTE *)owner + 0x80), *(float *)((BYTE *)owner + 0x88),
            (unsigned long)*(DWORD *)((BYTE *)owner + 0xc8),
            (unsigned long)*(DWORD *)((BYTE *)owner + 0xcc),
            BridgeRange((BYTE *)owner + 0xf4, sizeof(void *), FALSE) ?
                *(void **)((BYTE *)owner + 0xf4) : NULL);
    } else if (className[0] == 'S' && BridgeRange(owner, 0x104, FALSE)) {
        Log("UI graphics shader icon sample%ld: scale_product_inputs=%.9g,%.9g",
            sample, *(float *)((BYTE *)owner + 0xfc), *(float *)((BYTE *)owner + 0x100));
    } else if (className[0] == 'H' && BridgeRange(owner, 0x100, FALSE)) {
        const unsigned offsets[] = {0xf8, 0xfc};
        for (unsigned n = 0; n < 2; ++n) {
            void *child = *(void **)((BYTE *)owner + offsets[n]);
            void **childVtable = BridgeRange(child, sizeof(void *), FALSE) ? *(void ***)child : NULL;
            Log("UI graphics HUD main sample%ld: child%u=%p child_vtable=%p render_arg2 follows as 5",
                sample, n, child, childVtable);
        }
        void *camera = *(void **)((BYTE *)owner + 0xc4);
        void **cameraVtable = BridgeRange(camera, sizeof(void *), FALSE) ? *(void ***)camera : NULL;
        void *method4 = NULL, *method24 = NULL;
        if (BridgeRange(cameraVtable, 0x28, FALSE)) {
            method4 = cameraVtable[1];
            method24 = cameraVtable[9];
        }
        Log("UI graphics HUD main sample%ld: camera_c4=%p vtable=%p method_plus4=%p method_plus24=%p",
            sample, camera, cameraVtable, method4, method24);
    } else if (className[0] == 'L' && BridgeRange(owner, 0x1ac, FALSE)) {
        Log("UI graphics HUD life meter sample%ld: flags=%u,%u child_or_state=%p",
            sample, (unsigned)*(BYTE *)((BYTE *)owner + 0x1a8),
            (unsigned)*(BYTE *)((BYTE *)owner + 0x1aa), *(void **)((BYTE *)owner + 0x1a4));
    }
}

static void __fastcall BridgeUiGraphicsMenuIcon(void *owner, void *unused,
                                                void *arg1, void *arg2) {
    (void)unused;
    BridgeUiGraphicsOwner scope = { owner, "MenuIconItem", bridge_ui_graphics_owner };
    bridge_ui_graphics_owner = &scope;
    BridgeUiGraphicsLogOwner(scope.class_name, owner, arg1, arg2, &bridge_ui_menu_icon_samples);
    bridge_ui_menu_icon_render(owner, arg1, arg2);
    bridge_ui_graphics_owner = scope.previous;
}

static void __fastcall BridgeUiGraphicsShaderIcon(void *owner, void *unused,
                                                  void *arg1, void *arg2) {
    (void)unused;
    BridgeUiGraphicsOwner scope = { owner, "ShaderIcon", bridge_ui_graphics_owner };
    bridge_ui_graphics_owner = &scope;
    BridgeUiGraphicsLogOwner(scope.class_name, owner, arg1, arg2, &bridge_ui_shader_icon_samples);
    bridge_ui_shader_icon_render(owner, arg1, arg2);
    bridge_ui_graphics_owner = scope.previous;
}

static void __fastcall BridgeUiGraphicsHudMain(void *owner, void *unused,
                                               void *arg1, void *arg2) {
    (void)unused;
    BridgeUiGraphicsOwner scope = { owner, "HudMain", bridge_ui_graphics_owner };
    bridge_ui_graphics_owner = &scope;
    BridgeUiGraphicsLogOwner(scope.class_name, owner, arg1, arg2, &bridge_ui_hud_main_samples);
    bridge_ui_hud_main_render(owner, arg1, arg2);
    bridge_ui_graphics_owner = scope.previous;
}

static void __fastcall BridgeUiGraphicsHudLifeMeter(void *owner, void *unused,
                                                     void *arg1, void *arg2) {
    (void)unused;
    BridgeUiGraphicsOwner scope = { owner, "LifeMeter", bridge_ui_graphics_owner };
    bridge_ui_graphics_owner = &scope;
    BridgeUiGraphicsLogOwner(scope.class_name, owner, arg1, arg2, &bridge_ui_hud_life_meter_samples);
    bridge_ui_hud_life_meter_render(owner, arg1, arg2);
    bridge_ui_graphics_owner = scope.previous;
}

/* The renderer context's +0x148 method copies a matrix and two range values
 * into opcode 0x0c. This is synchronous with the scoped owner Render call. */
typedef void (__thiscall *BridgeUiGraphicsMatrixEnqueueFn)(void *, const float *, int, int);
static BridgeUiGraphicsMatrixEnqueueFn bridge_ui_graphics_matrix_enqueue;
static volatile LONG bridge_ui_graphics_enqueue_samples;

static void __fastcall BridgeUiGraphicsEnqueueMatrix(void *context, void *unused,
                                                      const float *matrix, int first, int count) {
    (void)unused;
    BridgeUiGraphicsOwner *scope = bridge_ui_graphics_owner;
    if (scope && InterlockedIncrement(&bridge_ui_graphics_enqueue_samples) <= 16) {
        void **contextVtable = BridgeRange(context, sizeof(void *), FALSE) ? *(void ***)context : NULL;
        Log("UI graphics enqueue sample: class=%s owner=%p context=%p context_vtable=%p matrix=%p range=%d,%d",
            scope->class_name, scope->owner, context, contextVtable, matrix, first, count);
        if (BridgeRange(matrix, 16 * sizeof(float), FALSE)) {
            Log("UI graphics enqueue matrix row0: %.9g %.9g %.9g %.9g",
                matrix[0], matrix[1], matrix[2], matrix[3]);
            Log("UI graphics enqueue matrix row1: %.9g %.9g %.9g %.9g",
                matrix[4], matrix[5], matrix[6], matrix[7]);
            Log("UI graphics enqueue matrix row2: %.9g %.9g %.9g %.9g",
                matrix[8], matrix[9], matrix[10], matrix[11]);
            Log("UI graphics enqueue matrix row3: %.9g %.9g %.9g %.9g",
                matrix[12], matrix[13], matrix[14], matrix[15]);
        }
    }
    bridge_ui_graphics_matrix_enqueue(context, matrix, first, count);
}

/* Call from an existing engine-command diagnostic while an owner render is
 * active. It tags the queued matrix with the active producer, without changing it. */
static void BridgeUiGraphicsTraceQueuedMatrix(const char *stage, void *renderer,
                                               const void *command, const void *source,
                                               const float *matrix) {
    BridgeUiGraphicsOwner *scope = bridge_ui_graphics_owner;
    if (!scope || InterlockedIncrement(&bridge_ui_matrix_samples) > 16) return;
    if (!BridgeRange(matrix, 16 * sizeof(float), FALSE)) matrix = NULL;
    Log("UI graphics queued matrix: class=%s owner=%p stage=%s renderer=%p command=%p source=%p matrix=%p",
        scope->class_name, scope->owner, stage, renderer, command, source, matrix);
    if (matrix) {
        Log("UI graphics matrix row0: %.9g %.9g %.9g %.9g",
            matrix[0], matrix[1], matrix[2], matrix[3]);
        Log("UI graphics matrix row1: %.9g %.9g %.9g %.9g",
            matrix[4], matrix[5], matrix[6], matrix[7]);
        Log("UI graphics matrix row2: %.9g %.9g %.9g %.9g",
            matrix[8], matrix[9], matrix[10], matrix[11]);
        Log("UI graphics matrix row3: %.9g %.9g %.9g %.9g",
            matrix[12], matrix[13], matrix[14], matrix[15]);
    }
}

static void BridgeInstallUiGraphicsHudTrace(void) {
    void **mainSlot = (void **)(uintptr_t)0x8a0714; /* EUIHudMain vtable 0x8a06e0, slot 13 */
    void **lifeSlot = (void **)(uintptr_t)0x8a050c; /* EUIHudLifeMeter vtable 0x8a04d8, slot 13 */
    static const BYTE mainCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x83,0xb8,0xb4,0,0,0};
    static const BYTE lifeCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0x0f,0xb6,0x88,0xa8,0x01,0};
    static const BYTE ret8[] = {0xc2,0x08,0x00};
    if (!BridgeRange(mainSlot, sizeof(*mainSlot), FALSE) || *mainSlot != (void *)(uintptr_t)0x5d3520 ||
        !BridgeRange(lifeSlot, sizeof(*lifeSlot), FALSE) || *lifeSlot != (void *)(uintptr_t)0x5d1e20 ||
        !BridgeRange((void *)(uintptr_t)0x5d3520, sizeof(mainCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d3520, mainCode, sizeof(mainCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5d1e20, sizeof(lifeCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d1e20, lifeCode, sizeof(lifeCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5d3613, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d3613, ret8, sizeof(ret8)) ||
        !BridgeRange((void *)(uintptr_t)0x5d1e6f, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5d1e6f, ret8, sizeof(ret8))) {
        Log("UI graphics HUD trace: signature mismatch; HUD owner scopes skipped");
        return;
    }
    DWORD mainProtection, lifeProtection, unused;
    if (!VirtualProtect(mainSlot, sizeof(*mainSlot), PAGE_READWRITE, &mainProtection)) return;
    if (!VirtualProtect(lifeSlot, sizeof(*lifeSlot), PAGE_READWRITE, &lifeProtection)) {
        VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);
        return;
    }
    bridge_ui_hud_main_render = (BridgeUiGraphicsRenderFn)*mainSlot;
    bridge_ui_hud_life_meter_render = (BridgeUiGraphicsRenderFn)*lifeSlot;
    InterlockedExchangePointer((PVOID volatile *)mainSlot, (PVOID)BridgeUiGraphicsHudMain);
    InterlockedExchangePointer((PVOID volatile *)lifeSlot, (PVOID)BridgeUiGraphicsHudLifeMeter);
    VirtualProtect(mainSlot, sizeof(*mainSlot), mainProtection, &unused);
    VirtualProtect(lifeSlot, sizeof(*lifeSlot), lifeProtection, &unused);
    Log("UI graphics HUD trace: installed bounded EUIHudMain/LifeMeter scopes (12 samples each)");
}

static void BridgeInstallUiGraphicsTrace(void) {
    void **menuSlot = (void **)(uintptr_t)0x89d90c; /* vtable 0x89d8d8, slot 13 */
    void **shaderSlot = (void **)(uintptr_t)0x89e424; /* vtable 0x89e3f0, slot 13 */
    void **enqueueSlot = (void **)(uintptr_t)0x8a9f08; /* render context vtable 0x8a9dc0, slot +0x148 */
    static const BYTE menuCode[] = {0x55,0x8b,0xec,0x83,0xec,0x28,0x89,0x4d,0xdc};
    static const BYTE shaderCode[] = {0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc};
    static const BYTE ret8[] = {0xc2,0x08,0x00};
    static const BYTE enqueueCode[] = {0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xf8};
    static const BYTE ret12[] = {0xc2,0x0c,0x00};

    if (!BridgeRange(menuSlot, sizeof(*menuSlot), FALSE) ||
        !BridgeRange(shaderSlot, sizeof(*shaderSlot), FALSE) ||
        !BridgeRange(enqueueSlot, sizeof(*enqueueSlot), FALSE) ||
        *menuSlot != (void *)(uintptr_t)0x5b1f00 ||
        *shaderSlot != (void *)(uintptr_t)0x5bc570 ||
        *enqueueSlot != (void *)(uintptr_t)0x6ce150 ||
        !BridgeRange((void *)(uintptr_t)0x5b1f00, sizeof(menuCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5b1f00, menuCode, sizeof(menuCode)) ||
        !BridgeRange((void *)(uintptr_t)0x5bc570, sizeof(shaderCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5bc570, shaderCode, sizeof(shaderCode)) ||
        !BridgeRange((void *)(uintptr_t)0x6ce150, sizeof(enqueueCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x6ce150, enqueueCode, sizeof(enqueueCode)) ||
        !BridgeRange((void *)(uintptr_t)0x6ce1a7, sizeof(ret12), FALSE) ||
        memcmp((void *)(uintptr_t)0x6ce1a7, ret12, sizeof(ret12)) ||
        !BridgeRange((void *)(uintptr_t)0x5b2923, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5b2923, ret8, sizeof(ret8)) ||
        !BridgeRange((void *)(uintptr_t)0x5bc59e, sizeof(ret8), FALSE) ||
        memcmp((void *)(uintptr_t)0x5bc59e, ret8, sizeof(ret8))) {
        Log("UI graphics trace: render vtable/signature mismatch; no hooks installed");
        return;
    }

    DWORD menuProtection, shaderProtection, enqueueProtection, unused;
    if (!VirtualProtect(menuSlot, sizeof(*menuSlot), PAGE_READWRITE, &menuProtection)) return;
    if (!VirtualProtect(shaderSlot, sizeof(*shaderSlot), PAGE_READWRITE, &shaderProtection)) {
        VirtualProtect(menuSlot, sizeof(*menuSlot), menuProtection, &unused);
        return;
    }
    if (!VirtualProtect(enqueueSlot, sizeof(*enqueueSlot), PAGE_READWRITE, &enqueueProtection)) {
        VirtualProtect(shaderSlot, sizeof(*shaderSlot), shaderProtection, &unused);
        VirtualProtect(menuSlot, sizeof(*menuSlot), menuProtection, &unused);
        return;
    }
    bridge_ui_menu_icon_render = (BridgeUiGraphicsRenderFn)*menuSlot;
    bridge_ui_shader_icon_render = (BridgeUiGraphicsRenderFn)*shaderSlot;
    bridge_ui_graphics_matrix_enqueue = (BridgeUiGraphicsMatrixEnqueueFn)*enqueueSlot;
    InterlockedExchangePointer((PVOID volatile *)menuSlot, (PVOID)BridgeUiGraphicsMenuIcon);
    InterlockedExchangePointer((PVOID volatile *)shaderSlot, (PVOID)BridgeUiGraphicsShaderIcon);
    InterlockedExchangePointer((PVOID volatile *)enqueueSlot, (PVOID)BridgeUiGraphicsEnqueueMatrix);
    VirtualProtect(menuSlot, sizeof(*menuSlot), menuProtection, &unused);
    VirtualProtect(shaderSlot, sizeof(*shaderSlot), shaderProtection, &unused);
    VirtualProtect(enqueueSlot, sizeof(*enqueueSlot), enqueueProtection, &unused);
    Log("UI graphics trace: installed bounded MenuIconItem/ShaderIcon scopes and synchronous matrix enqueue trace");
    BridgeInstallUiGraphicsHudTrace();
}

