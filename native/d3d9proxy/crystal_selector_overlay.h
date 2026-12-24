/* Draw the Crystal artwork over its assigned tile in the visible HUD wheel. */
#ifndef GIZMO86_CRYSTAL_SELECTOR_OVERLAY_H
#define GIZMO86_CRYSTAL_SELECTOR_OVERLAY_H

#include <stdlib.h>

typedef struct {
    float x, y, z, rhw, u, v;
} BridgeCrystalIconVertex;

typedef struct {
    float x, y, z, rhw;
    DWORD color;
} BridgeChooserPlateVertex;

static const DWORD bridge_crystal_icon_pixels[32 * 32] = {
#include "crystal_icon.inc"
};
static const DWORD bridge_pogo_icon_pixels[32 * 32] = {
#include "pogo_icon.inc"
};
static DWORD bridge_pusca_icon_pixels[BRIDGE_PUSCA_ATTACK_COUNT][32 * 32];
static volatile LONG bridge_pusca_icon_pixels_ready;

static void BridgePuscaSetIconPixel(unsigned icon, int x, int y, DWORD color) {
    if (icon < BRIDGE_PUSCA_ATTACK_COUNT && x >= 0 && x < 32 && y >= 0 && y < 32)
        bridge_pusca_icon_pixels[icon][y * 32 + x] = color;
}

/* These small artwork sprites distinguish the session-only attacks in the
 * chooser and wheel; projectile models/effects still come from Pitfall's own
 * profile data. */
static void BridgePuscaBuildIconPixels(void) {
    if (InterlockedCompareExchange(&bridge_pusca_icon_pixels_ready, 0, 0)) return;
    const DWORD clear = D3DCOLOR_ARGB(0, 0, 0, 0);
    for (unsigned i = 0; i < BRIDGE_PUSCA_ATTACK_COUNT; ++i)
        for (unsigned p = 0; p < 32 * 32; ++p) bridge_pusca_icon_pixels[i][p] = clear;

    /* Rapid shot: compact orange projectile with a hot white tip and speed streaks. */
    for (int x = 3; x < 29; ++x) {
        float center = 23.0f - (float)x * .55f;
        int half = x < 8 ? 1 : x > 24 ? 1 : 3;
        for (int y = (int)center - half; y <= (int)center + half; ++y) {
            DWORD color = (x > 23 && abs(y - (int)center) <= 1) ?
                D3DCOLOR_XRGB(255, 246, 174) :
                (abs(y - (int)center) == half ? D3DCOLOR_XRGB(100, 41, 10) : D3DCOLOR_XRGB(255, 124, 22));
            BridgePuscaSetIconPixel(0, x, y, color);
        }
    }
    for (int x = 2; x < 12; ++x) {
        int y = 24 - x / 2;
        BridgePuscaSetIconPixel(0, x, y + 5, D3DCOLOR_ARGB(210, 199, 66, 16));
        BridgePuscaSetIconPixel(0, x, y + 8, D3DCOLOR_ARGB(170, 146, 47, 14));
    }

    /* Fireball: layered flame silhouette. */
    for (int y = 6; y < 29; ++y) {
        float taper = (float)(y - 6) / 23.0f;
        int half = (int)(4.0f + taper * 8.0f);
        int center = 16 + (y > 19 ? (y - 19) / 3 : 0);
        for (int x = center - half; x <= center + half; ++x) {
            int dx = abs(x - center);
            DWORD color = dx >= half - 1 ? D3DCOLOR_XRGB(112, 21, 10) :
                y < 14 ? D3DCOLOR_XRGB(255, 75, 12) : D3DCOLOR_XRGB(250, 138, 20);
            BridgePuscaSetIconPixel(1, x, y, color);
        }
    }
    for (int y = 13; y < 27; ++y) {
        int half = (y - 12) / 2;
        for (int x = 16 - half; x <= 16 + half; ++x)
            BridgePuscaSetIconPixel(1, x, y, y > 22 ? D3DCOLOR_XRGB(255, 225, 72) : D3DCOLOR_XRGB(255, 199, 45));
    }

    /* Heat seeker: cyan arrowhead and dark teal body. */
    for (int y = 4; y < 27; ++y) {
        int half = y < 12 ? y - 4 : 4;
        for (int x = 16 - half; x <= 16 + half; ++x) {
            DWORD color = y < 10 ? D3DCOLOR_XRGB(215, 255, 242) :
                (x == 12 || x == 20 ? D3DCOLOR_XRGB(9, 50, 58) : D3DCOLOR_XRGB(57, 212, 208));
            BridgePuscaSetIconPixel(2, x, y, color);
        }
    }
    for (int y = 25; y < 31; ++y) {
        int half = y == 30 ? 1 : 3;
        for (int x = 16 - half; x <= 16 + half; ++x)
            BridgePuscaSetIconPixel(2, x, y, y > 27 ? D3DCOLOR_XRGB(255, 190, 54) : D3DCOLOR_XRGB(255, 91, 23));
    }
    InterlockedExchange(&bridge_pusca_icon_pixels_ready, 1);
}
/* Read the original Hand from the selected installation at first use.
 * PC ARC records are CRC, payload offset, size, NUL-terminated name and FILETIME. */
static BOOL BridgeChooserDecodeHand(const BYTE *archive, DWORD length, DWORD pixels[64 * 64]) {
    static const char name[] = "icon_inv_emptyhands";
    static const char header[] = "TXFLicon_inv_emptyhands";
    if (length < 8) return FALSE;
    DWORD table;
    memcpy(&table, archive, sizeof(table));
    if (table < 4 || table > length - 4) return FALSE;
    DWORD count;
    memcpy(&count, archive + table, sizeof(count));
    const BYTE *record = archive + table + 4;
    const BYTE *end = archive + length;
    if (count > (DWORD)(end - record) / 21) return FALSE;

    while (count-- && end - record >= 21) {
        const BYTE *entryName = record + 12;
        const BYTE *terminator = memchr(entryName, 0, (size_t)(end - entryName));
        if (!terminator || end - terminator < 9) return FALSE;
        if (terminator - entryName == sizeof(name) - 1 && !memcmp(entryName, name, sizeof(name))) {
            DWORD offset, size;
            memcpy(&offset, record + 4, sizeof(offset));
            memcpy(&size, record + 8, sizeof(size));
            const unsigned headerSize = sizeof(header) + 20;
            if (offset < 4 || offset > table || size > table - offset ||
                size < headerSize + 64 * 64 + 256 * 4) return FALSE;
            const BYTE *image = archive + offset;
            const BYTE *fields = image + sizeof(header);
            const BYTE format[] = { 0x8d, 0x08, 64, 0, 64, 0 };
            if (memcmp(image, header, sizeof(header)) || memcmp(fields, format, sizeof(format)))
                return FALSE;
            const BYTE *indices = image + headerSize;
            const BYTE *palette = image + size - 256 * 4;
            for (unsigned y = 0; y < 64; ++y) {
                for (unsigned x = 0; x < 64; ++x) {
                    unsigned morton = 0;
                    for (unsigned bit = 0; bit < 6; ++bit)
                        morton |= (((x >> bit) & 1) | (((y >> bit) & 1) << 1)) << (2 * bit);
                    const BYTE *rgba = palette + 4 * indices[morton];
                    pixels[(63 - y) * 64 + x] = D3DCOLOR_ARGB(rgba[3], rgba[0], rgba[1], rgba[2]);
                }
            }
            return TRUE;
        }
        record = terminator + 9;
    }
    return FALSE;
}

static BOOL BridgeChooserReadHand(DWORD pixels[64 * 64]) {
    WCHAR directory[MAX_PATH], path[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH) ||
        !BridgeLiveJoinPath(directory, L"data\\textures.arc", path, MAX_PATH)) return FALSE;
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
        NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    LARGE_INTEGER length;
    HANDLE mapping = NULL;
    if (GetFileSizeEx(file, &length) && length.QuadPart >= 8 && length.QuadPart <= 128 * 1024 * 1024)
        mapping = CreateFileMappingW(file, NULL, PAGE_READONLY, 0, 0, NULL);
    const BYTE *archive = mapping ? MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, 0) : NULL;
    BOOL ok = archive && BridgeChooserDecodeHand(archive, (DWORD)length.QuadPart, pixels);
    if (archive) UnmapViewOfFile(archive);
    if (mapping) CloseHandle(mapping);
    CloseHandle(file);
    return ok;
}

static IDirect3DTexture9 *BridgeInventoryArtwork(IDirect3DDevice9 *device, DWORD key) {
    static IDirect3DDevice9 *textureDevice;
    static IDirect3DTexture9 *textures[3 + BRIDGE_PUSCA_ATTACK_COUNT];
    static DWORD hand[64 * 64];
    static BOOL handLoaded;
    static BOOL handTried;
    unsigned puscaIndex = BridgePuscaIndexForHash(key);
    unsigned index = key == BRIDGE_CRYSTAL_ITEM_KEY ? 0 : key == BRIDGE_POGO_ITEM_KEY ? 1 :
        puscaIndex < BRIDGE_PUSCA_ATTACK_COUNT ? 2 + puscaIndex : 2 + BRIDGE_PUSCA_ATTACK_COUNT;
    if (textureDevice != device) {
        for (unsigned i = 0; i < ARRAYSIZE(textures); ++i) {
            if (textures[i]) IDirect3DTexture9_Release(textures[i]);
            textures[i] = NULL;
        }
        textureDevice = device;
    }
    if (textures[index]) return textures[index];

    if (index == 2 + BRIDGE_PUSCA_ATTACK_COUNT && !handTried) {
        handTried = TRUE;
        handLoaded = BridgeChooserReadHand(hand);
        if (!handLoaded) Log("item chooser: could not load the Hand icon");
    }
    if (index == 2 + BRIDGE_PUSCA_ATTACK_COUNT && !handLoaded) return NULL;
    if (index >= 2 && index < 2 + BRIDGE_PUSCA_ATTACK_COUNT) BridgePuscaBuildIconPixels();
    const DWORD *pixels = index == 0 ? bridge_crystal_icon_pixels : index == 1 ? bridge_pogo_icon_pixels :
        index < 2 + BRIDGE_PUSCA_ATTACK_COUNT ? bridge_pusca_icon_pixels[index - 2] : hand;
    unsigned size = index == 2 + BRIDGE_PUSCA_ATTACK_COUNT ? 64 : 32;
    IDirect3DTexture9 *texture = NULL;
    if (FAILED(IDirect3DDevice9_CreateTexture(device, size, size, 1, 0,
        D3DFMT_A8R8G8B8, D3DPOOL_MANAGED, &texture, NULL))) return NULL;
    D3DLOCKED_RECT lock;
    if (FAILED(IDirect3DTexture9_LockRect(texture, 0, &lock, NULL, 0))) {
        IDirect3DTexture9_Release(texture);
        return NULL;
    }
    for (unsigned row = 0; row < size; ++row)
        memcpy((BYTE *)lock.pBits + row * lock.Pitch, pixels + row * size, size * sizeof(DWORD));
    IDirect3DTexture9_UnlockRect(texture, 0);
    return textures[index] = texture;
}

static void BridgeInventoryDrawArtwork(IDirect3DDevice9 *device, IDirect3DTexture9 *texture,
                                      float x, float y, float width, float height) {
    const BridgeCrystalIconVertex vertices[] = {
        {x, y, 0, 1, 0, 0}, {x + width, y, 0, 1, 1, 0},
        {x, y + height, 0, 1, 0, 1}, {x + width, y + height, 0, 1, 1, 1}
    };
    IDirect3DDevice9_SetTexture(device, 0, (IDirect3DBaseTexture9 *)texture);
    IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLESTRIP, 2, vertices, sizeof(vertices[0]));
}

static void BridgeChooserDrawBacking(IDirect3DDevice9 *device, float x, float y,
                                    float width, float height) {
    const BridgeChooserPlateVertex vertices[] = {
        { x, y, 0, 1, D3DCOLOR_XRGB(51, 51, 55) },
        { x + width, y, 0, 1, D3DCOLOR_XRGB(51, 51, 55) },
        { x, y + height, 0, 1, D3DCOLOR_XRGB(51, 51, 55) },
        { x + width, y + height, 0, 1, D3DCOLOR_XRGB(51, 51, 55) }
    };
    IDirect3DDevice9_SetTexture(device, 0, NULL);
    IDirect3DDevice9_SetFVF(device, D3DFVF_XYZRHW | D3DFVF_DIFFUSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, FALSE);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLORARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 1, D3DTSS_COLOROP, D3DTOP_DISABLE);
    IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_TRIANGLESTRIP, 2,
        vertices, sizeof(vertices[0]));
}

static void BridgeChooserDrawGridBacking(IDirect3DDevice9 *device,
                                         const BridgeChooserIcon *icons,
                                         unsigned count, const D3DVIEWPORT9 *viewport) {
    if (!icons || !viewport || count < BRIDGE_CHOOSER_SLOTS) return;
    float left = 2.0f, top = 2.0f, right = -1.0f, bottom = -1.0f;
    float cellWidth = 0.0f, cellHeight = 0.0f;
    for (unsigned i = 0; i < BRIDGE_CHOOSER_SLOTS; ++i) {
        if (i == BRIDGE_CHOOSER_CENTER) continue;
        const BridgeChooserIcon *icon = &icons[i];
        if (!(icon->width > 0.0f && icon->height > 0.0f) ||
            !isfinite(icon->x) || !isfinite(icon->y) ||
            !isfinite(icon->width) || !isfinite(icon->height)) return;
        if (icon->x < left) left = icon->x;
        if (icon->y < top) top = icon->y;
        if (icon->x + icon->width > right) right = icon->x + icon->width;
        if (icon->y + icon->height > bottom) bottom = icon->y + icon->height;
        if (icon->width > cellWidth) cellWidth = icon->width;
        if (icon->height > cellHeight) cellHeight = icon->height;
    }
    if (!(right > left && bottom > top && cellWidth > 0.0f && cellHeight > 0.0f)) return;
    /* Page-two's stock icons are still drawn by the game behind the replacement
     * artwork. Cover the complete eight-cell grid, including the gaps between
     * cells, so transparent pixels in a replacement sprite cannot reveal them. */
    /* The retail sprites extend beyond the EUIShaderIcon quad captured from
     * each page-two widget. A small gutter only hid the center of those old
     * sprites, leaving their edges visible around the replacement artwork.
     * Extend the opaque mask past the captured cells to cover those edges. */
    float padX = cellWidth * .48f;
    float padY = cellHeight * .48f;
    BridgeChooserDrawBacking(device,
        viewport->X + (left - padX) * viewport->Width,
        viewport->Y + (top - padY) * viewport->Height,
        (right - left + padX * 2.0f) * viewport->Width,
        (bottom - top + padY * 2.0f) * viewport->Height);
}

static void BridgeInventorySetArtworkState(IDirect3DDevice9 *device) {
    IDirect3DDevice9_SetVertexShader(device, NULL);
    IDirect3DDevice9_SetPixelShader(device, NULL);
    IDirect3DDevice9_SetFVF(device, D3DFVF_XYZRHW | D3DFVF_TEX1);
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
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZWRITEENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_FOGENABLE, FALSE);
    IDirect3DDevice9_SetSamplerState(device, 0, D3DSAMP_MINFILTER, D3DTEXF_LINEAR);
    IDirect3DDevice9_SetSamplerState(device, 0, D3DSAMP_MAGFILTER, D3DTEXF_LINEAR);
}

static void BridgeCrystalDrawWheelIcon(IDirect3DDevice9 *device, UINT width, UINT height) {
    if (!bridge_crystal_inventory_state || !bridge_crystal_inventory_state->owned ||
        !width || !height) return;
    int slot = BridgeCrystalQuickSlot((BYTE *)GetModuleHandleW(NULL));
    if (slot < 0) return;
    IDirect3DTexture9 *texture = BridgeInventoryArtwork(device, BRIDGE_CRYSTAL_ITEM_KEY);
    if (!texture) return;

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
        BridgeInventorySetArtworkState(device);
        BridgeInventoryDrawArtwork(device, texture, x, y, edge, edge);
        IDirect3DStateBlock9_Apply(state);
    }
    IDirect3DStateBlock9_Release(state);
}

static void BridgePuscaDrawWheelIcons(IDirect3DDevice9 *device, UINT width, UINT height) {
    (void)device; (void)width; (void)height;
    /* Pusca attack art is shown in the item chooser. On the in-game wheel these
     * extension rows intentionally keep the native Hand glyph, matching the
     * requested equipped state and avoiding a Hand sprite bleeding underneath
     * transparent custom attack artwork. */
}

static void BridgeChooserDrawArtwork(IDirect3DDevice9 *device, IDirect3DStateBlock9 *state,
                                    UINT width, UINT height) {
    unsigned count = bridge_chooser_icon_count;
    if (!count || !state || !width || !height || !bridge_chooser_drawn_page ||
        BridgeSelectorPage() != bridge_chooser_drawn_page ||
        (DWORD)(GetTickCount() - bridge_chooser_icon_tick) > 250u ||
        FAILED(IDirect3DStateBlock9_Capture(state))) return;
    D3DVIEWPORT9 viewport;
    if (FAILED(IDirect3DDevice9_GetViewport(device, &viewport)) ||
        !viewport.Width || !viewport.Height) {
        viewport.X = 0;
        viewport.Y = 0;
        viewport.Width = width;
        viewport.Height = height;
    }

    /* Erase the retail icon before drawing the replacement. Keep the clear
     * inside the game's active viewport and disable depth testing first: the
     * original 3D scene depth buffer otherwise lets the stale stock icon show
     * through the supposedly opaque tile. */
    BridgeInventorySetArtworkState(device);
    BridgeChooserDrawGridBacking(device, bridge_chooser_icons, count, &viewport);
    for (unsigned i = 0; i < count; ++i) {
        const BridgeChooserIcon *art = &bridge_chooser_icons[i];
        BridgeChooserDrawBacking(device,
            viewport.X + art->x * viewport.Width,
            viewport.Y + art->y * viewport.Height,
            art->width * viewport.Width, art->height * viewport.Height);
    }
    BridgeInventorySetArtworkState(device);
    for (unsigned i = 0; i < count; ++i) {
        const BridgeChooserIcon *art = &bridge_chooser_icons[i];
        if (!art->drawIcon) continue;
        IDirect3DTexture9 *texture = BridgeInventoryArtwork(device, art->icon);
        if (texture) BridgeInventoryDrawArtwork(device, texture,
            viewport.X + art->x * viewport.Width,
            viewport.Y + art->y * viewport.Height,
            art->width * viewport.Width, art->height * viewport.Height);
    }
    IDirect3DStateBlock9_Apply(state);
}

#endif
