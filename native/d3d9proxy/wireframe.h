/* Opt-in D3D9 polygon wireframe diagnostic view. */
#ifndef GIZMO86_WIREFRAME_H
#define GIZMO86_WIREFRAME_H

#include <stddef.h>

typedef HRESULT (STDMETHODCALLTYPE *BridgeWireframeSetRenderStateFn)(
    IDirect3DDevice9 *, D3DRENDERSTATETYPE, DWORD);

static BridgeWireframeSetRenderStateFn bridge_wireframe_real_set_render_state;
static void **bridge_wireframe_vtable;
static IDirect3DDevice9 *bridge_wireframe_device;
static BOOL bridge_wireframe_active;
static DWORD bridge_wireframe_fill_mode;

static HRESULT STDMETHODCALLTYPE BridgeWireframeSetRenderState(IDirect3DDevice9 *device,
        D3DRENDERSTATETYPE state, DWORD value) {
    if (device == bridge_wireframe_device && bridge_wireframe_active && state == D3DRS_FILLMODE) {
        bridge_wireframe_fill_mode = value;
        value = D3DFILL_WIREFRAME;
    }
    return bridge_wireframe_real_set_render_state(device, state, value);
}

static void BridgeInstallWireframe(IDirect3DDevice9 *device) {
    if (!device) return;
    void **vtable = (void **)device->lpVtbl;
    const size_t entries = sizeof(struct IDirect3DDevice9Vtbl) / sizeof(void *);
    const size_t bytes = sizeof(struct IDirect3DDevice9Vtbl);
    const size_t slot = offsetof(struct IDirect3DDevice9Vtbl, SetRenderState) / sizeof(void *);
    if (bridge_wireframe_vtable == vtable && vtable[slot] == (void *)BridgeWireframeSetRenderState)
        return;
    if (entries != 119 || slot != 57 || !BridgeRange(vtable, bytes, FALSE)) {
        Log("wireframe: D3D9 vtable validation failed");
        return;
    }
    if (vtable[slot] == (void *)BridgeWireframeSetRenderState) {
        Log("wireframe: hook already present but original function is unavailable");
        return;
    }

    DWORD oldProtection = 0, ignored = 0;
    if (!VirtualProtect(&vtable[slot], sizeof(void *), PAGE_EXECUTE_READWRITE, &oldProtection)) {
        Log("wireframe: SetRenderState hook could not be installed (error=%lu)",
            (unsigned long)GetLastError());
        return;
    }
    bridge_wireframe_real_set_render_state = (BridgeWireframeSetRenderStateFn)vtable[slot];
    if (!bridge_wireframe_real_set_render_state) {
        VirtualProtect(&vtable[slot], sizeof(void *), oldProtection, &ignored);
        Log("wireframe: original SetRenderState function is unavailable");
        return;
    }
    vtable[slot] = (void *)BridgeWireframeSetRenderState;
    BOOL restored = VirtualProtect(&vtable[slot], sizeof(void *), oldProtection, &ignored);
    FlushInstructionCache(GetCurrentProcess(), &vtable[slot], sizeof(void *));
    bridge_wireframe_vtable = vtable;
    Log("wireframe: SetRenderState hooked at slot %u; protected=%d", (unsigned)slot, restored ? 1 : 0);
}

static BOOL BridgeSetWireframe(IDirect3DDevice9 *device, BOOL enabled) {
    if (!enabled && !bridge_wireframe_active) return TRUE;
    if (enabled) {
        BridgeInstallWireframe(device);
        if ((void **)device->lpVtbl != bridge_wireframe_vtable ||
            device->lpVtbl->SetRenderState != BridgeWireframeSetRenderState ||
            FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_FILLMODE, &bridge_wireframe_fill_mode)) ||
            FAILED(bridge_wireframe_real_set_render_state(device, D3DRS_FILLMODE, D3DFILL_WIREFRAME)))
            return FALSE;
        bridge_wireframe_device = device;
        bridge_wireframe_active = TRUE;
        return TRUE;
    }
    if (bridge_wireframe_device == device &&
        FAILED(bridge_wireframe_real_set_render_state(device, D3DRS_FILLMODE, bridge_wireframe_fill_mode)))
        return FALSE;
    bridge_wireframe_active = FALSE;
    bridge_wireframe_device = NULL;
    return TRUE;
}

#endif
