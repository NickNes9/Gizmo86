/* Draw the Crystal artwork over its assigned tile in the visible HUD wheel. */
#ifndef GIZMO86_CRYSTAL_SELECTOR_OVERLAY_H
#define GIZMO86_CRYSTAL_SELECTOR_OVERLAY_H

typedef struct {
    float x, y, z, rhw, u, v;
} BridgeCrystalIconVertex;

static void BridgeCrystalDrawWheelIcon(IDirect3DDevice9 *device, UINT width, UINT height) {
    static IDirect3DTexture9 *texture;
    static IDirect3DDevice9 *textureDevice;
    static const DWORD pixels[32 * 32] = {
#include "crystal_icon.inc"
    };
    if (!bridge_crystal_inventory_state || !bridge_crystal_inventory_state->owned ||
        !width || !height) return;
    int slot = BridgeCrystalQuickSlot((BYTE *)GetModuleHandleW(NULL));
    if (slot < 0) return;
    if (textureDevice != device) {
        if (texture) IDirect3DTexture9_Release(texture);
        texture = NULL;
        textureDevice = device;
    }
    if (!texture) {
        if (FAILED(IDirect3DDevice9_CreateTexture(device, 32, 32, 1, 0,
            D3DFMT_A8R8G8B8, D3DPOOL_MANAGED, &texture, NULL))) return;
        D3DLOCKED_RECT lock;
        if (FAILED(IDirect3DTexture9_LockRect(texture, 0, &lock, NULL, 0))) {
            IDirect3DTexture9_Release(texture);
            texture = NULL;
            return;
        }
        for (unsigned row = 0; row < 32; ++row)
            memcpy((BYTE *)lock.pBits + row * lock.Pitch, pixels + row * 32, 32 * sizeof(DWORD));
        IDirect3DTexture9_UnlockRect(texture, 0);
    }

    IDirect3DStateBlock9 *state = NULL;
    if (FAILED(IDirect3DDevice9_CreateStateBlock(device, D3DSBT_ALL, &state))) return;
    if (SUCCEEDED(IDirect3DStateBlock9_Capture(state))) {
        static const float slotX[] = { 0, 1, 0, -1 };
        static const float slotY[] = { -1, 0, 1, 0 };
        const float scale = (float)height / 720.0f;
        const float aspect = (float)width / (float)height;
        float wheelX = (float)width * .5f + bridge_hud_inventory_anchor_x * scale;
        if (g_cfg.hud_position && aspect > 4.0f / 3.0f)
            wheelX += bridge_hud_inventory_anchor_x * (aspect * .75f - 1.0f) *
                bridge_hud_inventory_inward_factor * scale;
        const float edge = 55.0f * scale;
        /* Keep the custom icon centered over the four native wheel diamonds;
         * the previous 24-pixel correction left it visibly right-shifted. */
        const float x = wheelX + 16.0f * scale + 54.0f * scale * slotX[slot] - edge * .5f;
        const float y = (143.0f + 54.0f * slotY[slot]) * scale - edge * .5f;
        const BridgeCrystalIconVertex vertices[] = {
            {x, y, 0, 1, 0, 0}, {x + edge, y, 0, 1, 1, 0},
            {x, y + edge, 0, 1, 0, 1}, {x + edge, y + edge, 0, 1, 1, 1}
        };
        IDirect3DDevice9_SetVertexShader(device, NULL);
        IDirect3DDevice9_SetPixelShader(device, NULL);
        IDirect3DDevice9_SetFVF(device, D3DFVF_XYZRHW | D3DFVF_TEX1);
        IDirect3DDevice9_SetTexture(device, 0, (IDirect3DBaseTexture9 *)texture);
        IDirect3DDevice9_SetRenderState(device, D3DRS_ZENABLE, FALSE);
        IDirect3DDevice9_SetRenderState(device, D3DRS_CULLMODE, D3DCULL_NONE);
        IDirect3DDevice9_SetRenderState(device, D3DRS_SCISSORTESTENABLE, FALSE);
        IDirect3DDevice9_SetRenderState(device, D3DRS_LIGHTING, FALSE);
        IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, TRUE);
        IDirect3DDevice9_SetRenderState(device, D3DRS_SRCBLEND, D3DBLEND_SRCALPHA);
        IDirect3DDevice9_SetRenderState(device, D3DRS_DESTBLEND, D3DBLEND_INVSRCALPHA);
        IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHATESTENABLE, FALSE);
        IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
        IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLORARG1, D3DTA_TEXTURE);
        IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
        IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAARG1, D3DTA_TEXTURE);
        IDirect3DDevice9_SetTextureStageState(device, 1, D3DTSS_COLOROP, D3DTOP_DISABLE);
        IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLESTRIP, 2, vertices, sizeof(vertices[0]));
        IDirect3DStateBlock9_Apply(state);
    }
    IDirect3DStateBlock9_Release(state);
}

#endif
