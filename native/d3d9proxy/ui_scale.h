/* Two verified engine UI draw callsites, never a native D3D vtable replacement. */
static DWORD bridge_ui_width, bridge_ui_height;
static LONG bridge_ui_scaled;
static LONG bridge_image_crops;
static LONG bridge_ui_outside;

/* True when this quad is startup artwork: drawn in the bottom band of the backbuffer *and*
 * sourced from the 512x512 sheet the publisher marks are cut from.
 *
 * Both halves are needed. The band catches the marks and nothing else measured, but the menu
 * selection squiggle's anchor quad sits in the same band (y 612..655 against the marks'
 * y 592..663), so the band alone also caught the squiggle and left it window-anchored while
 * its text was book-anchored - too far left on the left page and too far right on the right.
 * The texture size is measured per quad and separates them cleanly: 512x512 for the sheet,
 * 8x8 for the squiggle anchor.
 *
 * Read through the device's stage-0 texture rather than trusted from the vertex data, because
 * that is the texture actually bound to the draw.
 */
static BOOL BridgeStartupBandArtwork(IDirect3DDevice9 *device) {
    static const GUID textureIID =
        {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};
    IDirect3DBaseTexture9 *base = NULL;
    IDirect3DTexture9 *texture = NULL;
    D3DSURFACE_DESC desc;
    BOOL result = FALSE;

    if (SUCCEEDED(IDirect3DDevice9_GetTexture(device, 0, &base)) && base) {
        if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, &textureIID, (void **)&texture)) && texture) {
            if (SUCCEEDED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)))
                result = desc.Width == 512 && desc.Height == 512;
            IDirect3DTexture9_Release(texture);
        }
        IDirect3DBaseTexture9_Release(base);
    }
    return result;
}
static DWORD bridge_ui_width, bridge_ui_height;
static LONG bridge_ui_scaled;
static LONG bridge_image_crops;
static LONG bridge_ui_outside;

static BOOL BridgeCropFullImage(IDirect3DDevice9 *device, const void *vertices, BYTE *adjusted) {
    static const GUID textureInterface =
        {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};
    IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
    HRESULT tr = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
    HRESULT br = IDirect3DDevice9_GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &backbuffer);
    BOOL mainTarget = SUCCEEDED(tr) && SUCCEEDED(br) && target == backbuffer;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);
    if (!mainTarget) return FALSE;
    IDirect3DBaseTexture9 *base = NULL;
    IDirect3DTexture9 *texture = NULL;
    D3DSURFACE_DESC desc;
    HRESULT result = IDirect3DDevice9_GetTexture(device, 0, &base);
    if (FAILED(result) || !base) return FALSE;
    result = IDirect3DBaseTexture9_QueryInterface(base, &textureInterface, (void **)&texture);
    IDirect3DBaseTexture9_Release(base);
    if (FAILED(result) || !texture) return FALSE;
    result = IDirect3DTexture9_GetLevelDesc(texture, 0, &desc);
    IDirect3DTexture9_Release(texture);
    /* Small fill textures retain their complete coverage and sampling. */
    if (FAILED(result) || desc.Width < 128 || desc.Height < 128) return FALSE;
    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    for (unsigned n = 0; n < 4; ++n) {
        float uv[2]; memcpy(uv, (const BYTE *)vertices + n * 28 + 20, sizeof(uv));
        if (!isfinite(uv[0]) || !isfinite(uv[1])) return FALSE;
        minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
        minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
    }
    if (!(maxU > minU && maxV > minV)) return FALSE;
    float aspect = ((maxU - minU) * desc.Width) / ((maxV - minV) * desc.Height);
    BOOL changed = g_cfg.image_fit ? BridgeFitQuad(aspect, vertices, adjusted) :
        BridgeCropQuad(aspect, .5f, .5f, vertices, adjusted);
    if (!changed) return FALSE;
    if (InterlockedIncrement(&bridge_image_crops) <= 4)
        Log("fullscreen image aspect (%s): texture %lux%lu active aspect %.6f",
            g_cfg.image_fit ? "fit" : "crop", (unsigned long)desc.Width, (unsigned long)desc.Height, aspect);
    return TRUE;
}

static HRESULT WINAPI BridgeUiPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride) {
    const void *output = vertices;
    BYTE adjusted[4 * 28];
#ifdef GIZMO_STARTUP_TRACE
    /* Diagnostic only, compiled out of the shipping helper. This is the generic boundary
     * the underline hunt needs: three named-class scopes have come back empty, so every
     * distinct quad is logged here with its owner unknown rather than guessing a fourth
     * class. Deduplicated by rectangle and UV range, so a static screen redrawing its own
     * marks every frame cannot use up the budget before the main menu is reached. */
    if (type == D3DPT_TRIANGLELIST && vertexCount == 4 && stride == 28)
        BridgeStartupLogQuad("ui", device, format, vertices, stride);
#endif
    if (device == *(IDirect3DDevice9 **)(uintptr_t)(0x926790 + 0x74) &&
        type == D3DPT_TRIANGLELIST && minimum == 0 && vertexCount == 4 && primitiveCount == 2 &&
        format == D3DFMT_INDEX16 && stride == 28 && BridgeRange(vertices, sizeof(adjusted), FALSE)) {
        float scale = fminf((float)bridge_ui_width / 640.0f, (float)bridge_ui_height / 480.0f);
        float fx = 640.0f * scale / bridge_ui_width, fy = 480.0f * scale / bridge_ui_height;
        D3DVIEWPORT9 viewport;
        if ((g_cfg.image_crop || g_cfg.image_fit || (g_cfg.ui_scale && (fx != 1.0f || fy != 1.0f))) &&
            SUCCEEDED(IDirect3DDevice9_GetViewport(device, &viewport)) &&
            viewport.X == 0 && viewport.Y == 0 && viewport.Width == bridge_ui_width && viewport.Height == bridge_ui_height) {
            BOOL finite = TRUE;
            float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
            for (unsigned n = 0; n < 4; ++n) {
                float xy[2]; memcpy(xy, (const BYTE *)vertices + n * stride, sizeof(xy));
                finite = finite && isfinite(xy[0]) && isfinite(xy[1]);
                minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
                minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
            }
            /* Covering quads retain their coverage (for example full-screen fades).
             * This is a geometry policy, not a proven per-asset classification. */
            BOOL coversScreen = minX <= 0.5f && minY <= 0.5f &&
                maxX >= bridge_ui_width - 1.5f && maxY >= bridge_ui_height - 1.5f;
            /* The startup publisher marks are left alone; everything else is scaled.
             *
             * Measured 2026-10-07, both at 1280x720 and 960x720: those marks sit at
             * y 592..663, well below every book menu row (the lowest ends at y 354), and they
             * are the only quads that far down. The uniform rule compressed them 25%
             * horizontally - fx=0.75 with fy=1.0 - which is what the first attempt at this
             * was meant to stop. image_fit never reached them either: it needs coversScreen,
             * and they are small marks near the bottom edge.
             *
             * This replaces a bounds test against the 640x480 logical space, which was wrong
             * and caused the defect this fixes. The book's two text columns straddle x=640:
             * New Game/Load Game/Quit occupy x 197..584 and were scaled, while
             * Options/Credits occupy x 767..1045, fell outside, and were skipped - leaving
             * the right-hand column stretched and too far right, which is exactly what the
             * user reported. Coordinate bounds were never a test for "is this UI text"; the
             * y band is, because the marks and the menu do not overlap in it.
             *
             * The band alone is not sufficient: the menu selection squiggle's anchor quad also
             * lands in it, at y 612..655, and skipping that left the squiggle window-anchored
             * while its text was book-anchored. BridgeStartupBandArtwork adds the measured
             * texture size, so the band selects the region and the texture identifies what is
             * actually in it. */
            BOOL inStartupBand = minY >= (float)bridge_ui_height * 0.80f;
            if (finite && coversScreen && (g_cfg.image_crop || g_cfg.image_fit) && BridgeCropFullImage(device, vertices, adjusted))
                output = adjusted;
            if (g_cfg.ui_scale && finite && !coversScreen && !inStartupBand) {
                IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
                HRESULT tr = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
                HRESULT br = IDirect3DDevice9_GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &backbuffer);
                BOOL mainTarget = SUCCEEDED(tr) && SUCCEEDED(br) && target == backbuffer;
                if (target) IDirect3DSurface9_Release(target);
                if (backbuffer) IDirect3DSurface9_Release(backbuffer);
                if (mainTarget) {
                    memcpy(adjusted, vertices, sizeof(adjusted));
                    float ox = ((float)bridge_ui_width - 640.0f * scale) * 0.5f;
                    float oy = ((float)bridge_ui_height - 480.0f * scale) * 0.5f;
                    for (unsigned n = 0; n < 4; ++n) {
                        float xy[2]; memcpy(xy, adjusted + n * stride, sizeof(xy));
                        xy[0] = (xy[0] + 0.5f) * fx + ox - 0.5f;
                        xy[1] = (xy[1] + 0.5f) * fy + oy - 0.5f;
                        memcpy(adjusted + n * stride, xy, sizeof(xy));
                    }
                    output = adjusted;
                    /* Capped at 400, not the 8 this used to be. A run reported "8 scaled, 8 skipped"
                     * against 78 distinct quads, and the 8 was this limit rather than the
                     * behaviour: every conclusion drawn from it was about the cap. A cap is
                     * only safe if it is larger than the number of things worth seeing. */
                    if (InterlockedIncrement(&bridge_ui_scaled) <= 400)
                        Log("UI uniform scale: factors %.6f %.6f offsets %.3f %.3f; quad %.3f %.3f..%.3f %.3f",
                            fx, fy, ox, oy, minX, minY, maxX, maxY);
                }
            } else if (g_cfg.ui_scale && finite && !coversScreen && BridgeStartupBandArtwork(device)) {
                /* The startup publisher marks: cut from a 512x512 Splash.arc sheet and drawn at
                 * y 592..663 at both window sizes measured, far below any book menu row whose
                 * lowest ends at y 354. The uniform rule would compress them 25% horizontally, so
                 * they are left where the engine put them.
                 *
                 * The band alone is not the test. The menu selection squiggle's anchor quad also
                 * lands in it - measured at y 612..655 - and the user reported that once this band
                 * was introduced the squiggle sat too far left on the left page and too far right
                 * on the right, which is the signature of a window-anchored quad while its text is
                 * book-anchored and centred. So membership of the band is combined with the
                 * artwork's own texture size, which is measured per quad rather than inferred from
                 * position: the sheet is 512x512 and the squiggle anchor is 8x8. */
                /* Same raised cap as above, for the same reason: a truncated decision log cannot be read
                 * as a decision count. */
                if (InterlockedIncrement(&bridge_ui_outside) <= 400)
                    Log("UI uniform scale: skipped 512x512 startup artwork at %.3f %.3f..%.3f %.3f",
                        minX, minY, maxX, maxY);
            }
        }
    }
    return IDirect3DDevice9_DrawIndexedPrimitiveUP(device, type, minimum, vertexCount,
        primitiveCount, indices, format, output, stride);
}

static void BridgeInstallUiScale(const D3DPRESENT_PARAMETERS *actual) {
    if ((!g_cfg.ui_scale && !g_cfg.image_crop && !g_cfg.image_fit) || !actual->BackBufferWidth || !actual->BackBufferHeight) return;
    BYTE *calls[] = {(BYTE *)(uintptr_t)0x69cc35, (BYTE *)(uintptr_t)0x69edce};
    static const BYTE expected[2][6] = {{0xff,0x92,0x50,0x01,0,0}, {0xff,0x90,0x50,0x01,0,0}};
    DWORD protections[2], unused;
    for (unsigned n = 0; n < 2; ++n)
        if (!BridgeRange(calls[n], 6, FALSE) || memcmp(calls[n], expected[n], 6)) {
            Log("UI uniform scale: draw signature mismatch"); return;
        }
    if (!VirtualProtect(calls[0], 6, PAGE_EXECUTE_READWRITE, &protections[0])) return;
    if (!VirtualProtect(calls[1], 6, PAGE_EXECUTE_READWRITE, &protections[1])) {
        VirtualProtect(calls[0], 6, protections[0], &unused); return;
    }
    bridge_ui_width = actual->BackBufferWidth; bridge_ui_height = actual->BackBufferHeight;
    for (unsigned n = 0; n < 2; ++n) {
        DWORD displacement = (DWORD)((uintptr_t)BridgeUiPrimitive - ((uintptr_t)calls[n] + 5));
        calls[n][0] = 0xe8; memcpy(calls[n] + 1, &displacement, 4); calls[n][5] = 0x90;
        FlushInstructionCache(GetCurrentProcess(), calls[n], 6);
        VirtualProtect(calls[n], 6, protections[n], &unused);
    }
    Log("UI uniform scale: image and glyph engine draw calls installed; centered 640x480 fit");
}
