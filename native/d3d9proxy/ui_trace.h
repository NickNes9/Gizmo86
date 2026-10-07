/* Diagnostic-only UI icon forwarding. Compile with GIZMO_UI_TRACE. */
typedef void (__thiscall *BridgeUiDrawFn)(BYTE *, BYTE *, int, const float *);
static BridgeUiDrawFn bridge_ui_draw;
static BYTE *bridge_ui_contexts[16];
static unsigned bridge_ui_context_count;

static void __fastcall BridgeTraceUi(BYTE *icon, void *unused, BYTE *context,
                                    int variant, const float *transform) {
    (void)unused;
    if (bridge_ui_context_count < 16 && BridgeRange(context, sizeof(void *), FALSE)) {
        unsigned n;
        for (n = 0; n < bridge_ui_context_count; ++n)
            if (bridge_ui_contexts[n] == context) break;
        if (n == bridge_ui_context_count) {
            void **vtable = *(void ***)context;
            bridge_ui_contexts[bridge_ui_context_count++] = context;
            if (BridgeRange(vtable, 0xcc, FALSE)) {
                Log("UI icon sample%u: icon=%p context=%p context_vtable=%p draw_c8=%p variant=%d",
                    n, icon, context, vtable, vtable[0xc8 / 4], variant);
                if (BridgeRange(transform, 16, FALSE))
                    Log("UI icon sample%u transform: %.9g %.9g %.9g %.9g", n,
                        transform[0], transform[1], transform[2], transform[3]);
                if (variant >= 0 && variant < 2 && BridgeRange(icon, 0xe0, FALSE))
                    Log("UI icon sample%u raw_size_words: %lu %lu node_position: %.9g %.9g", n,
                        (unsigned long)*(DWORD *)(icon + 0xc8 + variant * 8),
                        (unsigned long)*(DWORD *)(icon + 0xcc + variant * 8),
                        *(float *)(icon + 0x80), *(float *)(icon + 0x88));
            }
        }
    }
    bridge_ui_draw(icon, context, variant, transform);
}

static void BridgeInstallUiTrace(void) {
    void **slot = (void **)(uintptr_t)0x8a669c;
    static const BYTE bytes[] = {0x55,0x8b,0xec,0x81,0xec,0x80,0,0,0,0x89,0x4d,0xa4};
    if (!BridgeRange(slot, sizeof(*slot), FALSE) || *slot != (void *)(uintptr_t)0x63fb90 ||
        !BridgeRange((void *)(uintptr_t)0x63fb90, sizeof(bytes), FALSE) ||
        memcmp((void *)(uintptr_t)0x63fb90, bytes, sizeof(bytes))) {
        Log("UI trace: signature mismatch"); return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) return;
    bridge_ui_draw = (BridgeUiDrawFn)*slot;
    InterlockedExchangePointer(slot, (void *)BridgeTraceUi);
    VirtualProtect(slot, sizeof(*slot), protection, &unused);
    Log("UI trace: verified icon slot diagnostic installed (16 contexts maximum)");
}
