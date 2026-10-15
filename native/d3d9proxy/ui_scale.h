/* Engine UI draw callsites, plus the dedicated startup still submission. */
#include <stddef.h>
#include <stdint.h>

static DWORD bridge_ui_width, bridge_ui_height;
static LONG bridge_ui_scaled;
static LONG bridge_ui_outside;
static IDirect3DTexture9 *bridge_startup_splash_texture;
#define BRIDGE_IMAGE_TRACE_MAX 24
typedef struct BridgeFullscreenImageTraceKey {
    uintptr_t texture;
    BOOL startupProducer;
} BridgeFullscreenImageTraceKey;
static BridgeFullscreenImageTraceKey bridge_fullscreen_image_trace_keys[BRIDGE_IMAGE_TRACE_MAX];
static volatile LONG bridge_fullscreen_image_trace_count;
static volatile LONG bridge_fullscreen_image_trace_lock;
typedef HRESULT (STDMETHODCALLTYPE *BridgeUiDrawIndexedPrimitiveUPFn)(IDirect3DDevice9 *,
    D3DPRIMITIVETYPE, UINT, UINT, UINT, const void *, D3DFORMAT, const void *, UINT);
static BridgeUiDrawIndexedPrimitiveUPFn bridge_ui_draw_original;
static void **bridge_ui_draw_vtable;
static LONG bridge_ui_quad_fit_logs;
static LONG bridge_ui_quad_reject_logs;
static LONG bridge_ui_letterbox_bypass_logs;
static volatile LONG bridge_pause_snapshot_tick;

static void BridgeTraceFullscreenImage(IDirect3DDevice9 *device, BOOL startupProducer, IDirect3DTexture9 *texture,
    const D3DSURFACE_DESC *desc, const void *source, const void *output,
    float sourceAspect, float fitAspect, BOOL startupSplash, BOOL pauseSnapshot,
    BOOL menuBackgroundFill, BOOL changed) {
    if (!texture || !desc || !source || !output) return;
    uintptr_t address = (uintptr_t)texture;
    BOOL shouldLog = FALSE;
    while (InterlockedCompareExchange(&bridge_fullscreen_image_trace_lock, 1, 0) != 0)
        Sleep(0);
    LONG count = bridge_fullscreen_image_trace_count;
    if (count > BRIDGE_IMAGE_TRACE_MAX) count = BRIDGE_IMAGE_TRACE_MAX;
    for (LONG i = 0; i < count; ++i) {
        if (bridge_fullscreen_image_trace_keys[i].texture == address &&
            bridge_fullscreen_image_trace_keys[i].startupProducer == startupProducer) {
            InterlockedExchange(&bridge_fullscreen_image_trace_lock, 0);
            return;
        }
    }
    if (count < BRIDGE_IMAGE_TRACE_MAX) {
        bridge_fullscreen_image_trace_keys[count].texture = address;
        bridge_fullscreen_image_trace_keys[count].startupProducer = startupProducer;
        bridge_fullscreen_image_trace_count = count + 1;
        shouldLog = TRUE;
    }
    InterlockedExchange(&bridge_fullscreen_image_trace_lock, 0);
    if (!shouldLog) return;

    float sourceMinX = INFINITY, sourceMinY = INFINITY;
    float sourceMaxX = -INFINITY, sourceMaxY = -INFINITY;
    float outputMinX = INFINITY, outputMinY = INFINITY;
    float outputMaxX = -INFINITY, outputMaxY = -INFINITY;
    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    float outputMinU = INFINITY, outputMinV = INFINITY;
    float outputMaxU = -INFINITY, outputMaxV = -INFINITY;
    for (unsigned n = 0; n < 4; ++n) {
        float inputXY[2], outputXY[2], uv[2];
        memcpy(inputXY, (const BYTE *)source + n * 28, sizeof(inputXY));
        memcpy(outputXY, (const BYTE *)output + n * 28, sizeof(outputXY));
        memcpy(uv, (const BYTE *)source + n * 28 + 20, sizeof(uv));
        sourceMinX = fminf(sourceMinX, inputXY[0]); sourceMaxX = fmaxf(sourceMaxX, inputXY[0]);
        sourceMinY = fminf(sourceMinY, inputXY[1]); sourceMaxY = fmaxf(sourceMaxY, inputXY[1]);
        outputMinX = fminf(outputMinX, outputXY[0]); outputMaxX = fmaxf(outputMaxX, outputXY[0]);
        outputMinY = fminf(outputMinY, outputXY[1]); outputMaxY = fmaxf(outputMaxY, outputXY[1]);
        minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
        minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
        memcpy(uv, (const BYTE *)output + n * 28 + 20, sizeof(uv));
        outputMinU = fminf(outputMinU, uv[0]); outputMaxU = fmaxf(outputMaxU, uv[0]);
        outputMinV = fminf(outputMinV, uv[1]); outputMaxV = fmaxf(outputMaxV, uv[1]);
    }
    D3DVIEWPORT9 viewport; ZeroMemory(&viewport, sizeof(viewport));
    HRESULT viewportResult = device ? IDirect3DDevice9_GetViewport(device, &viewport) : E_POINTER;
    Log("fullscreen image trace (%s): texture=%p %lux%lu uv=%.4f,%.4f..%.4f,%.4f "
        "source_aspect=%.6f fit_aspect=%.6f startup_splash=%d pause_snapshot=%d menu_background_fill=%d changed=%d "
        "output_uv=%.4f,%.4f..%.4f,%.4f "
        "viewport_hr=0x%08lx viewport=%lu,%lu %lux%lu bounds=%.3f,%.3f..%.3f,%.3f -> %.3f,%.3f..%.3f,%.3f tick=%lu",
        startupProducer ? "startup producer" : "image producer", texture,
        (unsigned long)desc->Width, (unsigned long)desc->Height,
        minU, minV, maxU, maxV, sourceAspect, fitAspect,
        startupSplash ? 1 : 0, pauseSnapshot ? 1 : 0, menuBackgroundFill ? 1 : 0, changed ? 1 : 0,
        outputMinU, outputMinV, outputMaxU, outputMaxV,
        (unsigned long)viewportResult, (unsigned long)viewport.X, (unsigned long)viewport.Y,
        (unsigned long)viewport.Width, (unsigned long)viewport.Height,
        sourceMinX, sourceMinY, sourceMaxX, sourceMaxY,
        outputMinX, outputMinY, outputMaxX, outputMaxY, (unsigned long)GetTickCount());
}

static BOOL BridgeBottomBandAtlas(IDirect3DDevice9 *device);

static BOOL BridgeUiQuadIndexPattern(const void *indexData) {
    static const WORD expectedA[] = { 0, 1, 3, 1, 2, 3 };
    static const WORD expectedB[] = { 0, 1, 2, 0, 2, 3 };
    return BridgeRange(indexData, sizeof(expectedA), FALSE) &&
        (memcmp(indexData, expectedA, sizeof(expectedA)) == 0 ||
         memcmp(indexData, expectedB, sizeof(expectedB)) == 0);
}

static void BridgeApplyUiFit(BYTE *vertices, UINT stride, float fx, float fy, float ox, float oy) {
    for (unsigned n = 0; n < 4; ++n) {
        float xy[2];
        memcpy(xy, vertices + n * stride, sizeof(xy));
        xy[0] = (xy[0] + 0.5f) * fx + ox - 0.5f;
        xy[1] = (xy[1] + 0.5f) * fy + oy - 0.5f;
        memcpy(vertices + n * stride, xy, sizeof(xy));
    }
}

/* Text is emitted one glyph quad at a time. Learn each rendered line's extent
 * from one pass, cache a geometry-only fit, and apply it on subsequent frames.
 * This keeps long/right-anchored messages inside their book page without
 * knowing the string, page name, or unlock state. */
#define BRIDGE_BOOK_TEXT_CACHE_MAX 96
typedef struct BridgeBookTextCorrection {
    BOOL valid;
    int side;
    BOOL crossesFold;
    uint32_t glyph;
    float startX, centerY, glyphHeight;
    float minX, maxX;
    float anchorX, dx, scaleX;
    DWORD lastUse;
} BridgeBookTextCorrection;
typedef struct BridgeBookTextRun {
    BOOL active;
    int side;
    BOOL crossesFold;
    uint32_t glyph;
    float startX, centerY, glyphHeight;
    float minX, maxX, lastMinX, lastMaxX;
    float anchorX, dx, scaleX;
    DWORD lastTick;
} BridgeBookTextRun;
static BridgeBookTextCorrection bridge_book_text_cache[BRIDGE_BOOK_TEXT_CACHE_MAX];
static volatile LONG bridge_book_text_cache_lock;
static volatile LONG bridge_book_text_fit_logs;
static volatile LONG bridge_book_text_geometry_logs;
static __thread BridgeBookTextRun bridge_book_text_run;

static BOOL BridgePauseBookRecentlyDrawn(void) {
    LONG stamp = InterlockedCompareExchange(&bridge_pause_snapshot_tick, 0, 0);
    return stamp != 0 && (DWORD)(GetTickCount() - (DWORD)stamp) < 100u;
}

static void BridgeBookTextPageBounds(int side, float *left, float *right) {
    float scale = fminf((float)bridge_ui_width / 640.0f, (float)bridge_ui_height / 480.0f);
    float canvasWidth = 640.0f * scale;
    float canvasLeft = ((float)bridge_ui_width - canvasWidth) * 0.5f;
    float canvasRight = canvasLeft + canvasWidth;
    float inset = (float)bridge_ui_height * 0.035f;
    float gutter = (float)bridge_ui_height * 0.0125f;
    if (side == 2) {
        *left = canvasLeft + inset;
        *right = canvasRight - inset;
    } else if (side == 0) {
        *left = canvasLeft + inset;
        *right = (float)bridge_ui_width * 0.5f - gutter;
    } else {
        *left = (float)bridge_ui_width * 0.5f + gutter;
        *right = canvasRight - inset;
    }
    if (*right <= *left) {
        *left = canvasLeft;
        *right = canvasRight;
    }
}

static void BridgeBookTextCacheEnter(void) {
    while (InterlockedCompareExchange(&bridge_book_text_cache_lock, 1, 0) != 0) Sleep(0);
}
static void BridgeBookTextCacheLeave(void) {
    InterlockedExchange(&bridge_book_text_cache_lock, 0);
}

static BOOL BridgeBookTextCacheGet(int side, uint32_t glyph, float startX, float centerY,
    float glyphHeight, DWORD now, float *anchorX, float *dx, float *scaleX) {
    BOOL found = FALSE;
    float xTolerance = fmaxf(12.0f, glyphHeight * 0.30f);
    float yTolerance = fmaxf(8.0f, glyphHeight * 0.20f);
    BridgeBookTextCacheEnter();
    for (unsigned i = 0; i < BRIDGE_BOOK_TEXT_CACHE_MAX; ++i) {
        BridgeBookTextCorrection *entry = &bridge_book_text_cache[i];
        if (!entry->valid || entry->side != side || entry->glyph != glyph ||
            (DWORD)(now - entry->lastUse) > 250u ||
            fabsf(entry->startX - startX) > xTolerance ||
            fabsf(entry->centerY - centerY) > yTolerance) continue;
        entry->lastUse = now;
        *anchorX = entry->anchorX; *dx = entry->dx; *scaleX = entry->scaleX;
        found = TRUE;
        break;
    }
    BridgeBookTextCacheLeave();
    return found;
}

static void BridgeBookTextCachePut(int side, BOOL crossesFold, uint32_t glyph, float startX, float centerY,
    float glyphHeight, float minX, float maxX, float anchorX, float dx, float scaleX, DWORD now) {
    unsigned chosen = 0;
    DWORD oldest = 0;
    BridgeBookTextCacheEnter();
    for (unsigned i = 0; i < BRIDGE_BOOK_TEXT_CACHE_MAX; ++i) {
        BridgeBookTextCorrection *entry = &bridge_book_text_cache[i];
        if (entry->valid && entry->side == side && entry->glyph == glyph &&
            fabsf(entry->startX - startX) <= fmaxf(12.0f, glyphHeight * 0.30f) &&
            fabsf(entry->centerY - centerY) <= fmaxf(8.0f, glyphHeight * 0.20f)) {
            chosen = i;
            oldest = 0;
            break;
        }
        if (!entry->valid) { chosen = i; oldest = 0; break; }
        DWORD age = now - entry->lastUse;
        if (age >= oldest) { oldest = age; chosen = i; }
    }
    BridgeBookTextCorrection *entry = &bridge_book_text_cache[chosen];
    entry->valid = TRUE; entry->side = side; entry->crossesFold = crossesFold; entry->glyph = glyph;
    entry->startX = startX; entry->centerY = centerY; entry->glyphHeight = glyphHeight;
    entry->minX = minX; entry->maxX = maxX;
    entry->anchorX = anchorX; entry->dx = dx; entry->scaleX = scaleX; entry->lastUse = now;
    BridgeBookTextCacheLeave();
}

static void BridgeBookTextFitForBounds(int side, float minX, float maxX,
    float *anchorX, float *dx, float *scaleX, float *pageLeft, float *pageRight) {
    BridgeBookTextPageBounds(side, pageLeft, pageRight);
    float width = maxX - minX, available = *pageRight - *pageLeft;
    *anchorX = minX; *dx = 0.0f; *scaleX = 1.0f;
    if (!(width > 0.0f) || !(available > 0.0f)) return;
    if (width > available) {
        *scaleX = available / width;
        *dx = *pageLeft - minX;
    } else if (minX < *pageLeft) {
        *dx = *pageLeft - minX;
    } else if (maxX > *pageRight) {
        *dx = *pageRight - maxX;
    }
}

static void BridgeBookTextFinishRun(DWORD now) {
    BridgeBookTextRun *run = &bridge_book_text_run;
    if (!run->active) return;
    if (BridgePauseBookRecentlyDrawn()) {
        float left, right, anchor, dx, scaleX;
        int fitSide = run->crossesFold ? 2 : run->side;
        BridgeBookTextFitForBounds(fitSide, run->minX, run->maxX,
            &anchor, &dx, &scaleX, &left, &right);
        BridgeBookTextCachePut(run->side, run->crossesFold, run->glyph, run->startX,
            run->centerY, run->glyphHeight, run->minX, run->maxX, anchor, dx, scaleX, now);
        if (InterlockedIncrement(&bridge_book_text_geometry_logs) <= 160)
            Log("pause-book text geometry: side=%d fold=%d row=%.2f x=%.2f..%.2f height=%.2f",
                run->side, run->crossesFold ? 1 : 0, run->centerY,
                run->minX, run->maxX, run->glyphHeight);
        if ((fabsf(dx) > 0.5f || scaleX < 0.995f || run->crossesFold) &&
            InterlockedIncrement(&bridge_book_text_fit_logs) <= 96)
            Log("pause-book text fit: scope=%s line=%.2f,%.2f..%.2f safe=%.2f..%.2f "
                "translate_x=%.2f scale_x=%.5f",
                run->crossesFold ? "whole-book" : "page",
                run->minX, run->centerY, run->maxX, left, right, dx, scaleX);
    }
    run->active = FALSE;
}

static uint32_t BridgeBookGlyphSignature(const BYTE *vertices, UINT stride) {
    uint32_t hash = UINT32_C(2166136261);
    for (unsigned n = 0; n < 4; ++n) {
        float uv[2]; memcpy(uv, vertices + n * stride + 20, sizeof(uv));
        for (unsigned axis = 0; axis < 2; ++axis) {
            int quantized = (int)floorf(uv[axis] * 4096.0f + 0.5f);
            hash = (hash ^ (uint32_t)quantized) * UINT32_C(16777619);
        }
    }
    return hash;
}

static void BridgeBookTextFitGlyph(BYTE *vertices, UINT stride) {
    if (!BridgePauseBookRecentlyDrawn() || stride != 28 ||
        !BridgeRange(vertices, 4 * stride, FALSE)) {
        bridge_book_text_run.active = FALSE;
        return;
    }
    float minX = INFINITY, maxX = -INFINITY, minY = INFINITY, maxY = -INFINITY;
    for (unsigned n = 0; n < 4; ++n) {
        float xy[2]; memcpy(xy, vertices + n * stride, sizeof(xy));
        if (!isfinite(xy[0]) || !isfinite(xy[1])) return;
        minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
        minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
    }
    if (!(maxX > minX) || !(maxY > minY)) return;
    float centerY = (minY + maxY) * 0.5f, glyphHeight = maxY - minY;
    int side = ((minX + maxX) * 0.5f) < (float)bridge_ui_width * 0.5f ? 0 : 1;
    DWORD now = GetTickCount();
    BridgeBookTextRun *run = &bridge_book_text_run;
    float gapLimit = fmaxf(24.0f, glyphHeight * 1.75f);
    BOOL sameRun = run->active &&
        fabsf(centerY - run->centerY) <= fmaxf(3.0f, glyphHeight * 0.12f) &&
        minX >= run->lastMinX - 1.5f && minX - run->lastMaxX <= gapLimit &&
        (DWORD)(now - run->lastTick) <= 100u;
    if (!sameRun) {
        BridgeBookTextFinishRun(now);
        ZeroMemory(run, sizeof(*run));
        run->active = TRUE; run->side = side;
        run->startX = minX; run->centerY = centerY; run->glyphHeight = glyphHeight;
        run->minX = minX; run->maxX = maxX; run->lastMinX = minX; run->lastMaxX = maxX;
        run->glyph = BridgeBookGlyphSignature(vertices, stride);
        run->anchorX = minX; run->scaleX = 1.0f;
        BridgeBookTextCacheGet(side, run->glyph, run->startX, run->centerY,
            glyphHeight, now, &run->anchorX, &run->dx, &run->scaleX);
    } else {
        run->minX = fminf(run->minX, minX); run->maxX = fmaxf(run->maxX, maxX);
        run->crossesFold = run->crossesFold || side != run->side;
        run->lastMinX = minX; run->lastMaxX = maxX;
    }
    run->lastTick = now;
    if (fabsf(run->dx) > 0.001f || fabsf(run->scaleX - 1.0f) > 0.00001f) {
        for (unsigned n = 0; n < 4; ++n) {
            float x; memcpy(&x, vertices + n * stride, sizeof(x));
            x = run->anchorX + (x - run->anchorX) * run->scaleX + run->dx;
            memcpy(vertices + n * stride, &x, sizeof(x));
        }
    }
}

static BOOL BridgeBookTextGetNearestCorrection(float centerX, float centerY,
    float *anchorX, float *dx, float *scaleX) {
    if (!BridgePauseBookRecentlyDrawn()) return FALSE;
    int side = centerX < (float)bridge_ui_width * 0.5f ? 0 : 1;
    float best = (float)bridge_ui_height * 0.06f;
    BOOL found = FALSE;
    DWORD now = GetTickCount();
    BridgeBookTextCacheEnter();
    for (unsigned i = 0; i < BRIDGE_BOOK_TEXT_CACHE_MAX; ++i) {
        BridgeBookTextCorrection *entry = &bridge_book_text_cache[i];
        if (!entry->valid || entry->side != side || entry->crossesFold ||
            (DWORD)(now - entry->lastUse) > 250u) continue;
        float distance = fabsf(centerY - entry->centerY);
        if (distance >= best) continue;
        best = distance;
        *anchorX = entry->anchorX; *dx = entry->dx; *scaleX = entry->scaleX;
        entry->lastUse = now;
        found = TRUE;
    }
    BridgeBookTextCacheLeave();
    return found && (fabsf(*dx) > 0.5f || *scaleX < 0.995f);
}

static BOOL BridgeBookTextGetNearestGeometry(float centerX, float centerY,
    float *textCenterY, float *textMinX, float *textMaxX, float *textHeight) {
    if (!BridgePauseBookRecentlyDrawn()) return FALSE;
    int side = centerX < (float)bridge_ui_width * 0.5f ? 0 : 1;
    float best = (float)bridge_ui_height * 0.08f;
    BOOL found = FALSE;
    DWORD now = GetTickCount();
    BridgeBookTextCacheEnter();
    for (unsigned i = 0; i < BRIDGE_BOOK_TEXT_CACHE_MAX; ++i) {
        BridgeBookTextCorrection *entry = &bridge_book_text_cache[i];
        if (!entry->valid || entry->side != side || entry->crossesFold ||
            (DWORD)(now - entry->lastUse) > 250u) continue;
        float distance = fabsf(centerY - entry->centerY);
        if (distance >= best) continue;
        best = distance;
        *textCenterY = entry->centerY; *textMinX = entry->minX;
        *textMaxX = entry->maxX; *textHeight = entry->glyphHeight;
        entry->lastUse = now;
        found = TRUE;
    }
    BridgeBookTextCacheLeave();
    return found;
}

static void BridgeBookTextApplyCorrection(BYTE *vertices, UINT stride,
    float anchorX, float dx, float scaleX) {
    for (unsigned n = 0; n < 4; ++n) {
        float x; memcpy(&x, vertices + n * stride, sizeof(x));
        x = anchorX + (x - anchorX) * scaleX + dx;
        memcpy(vertices + n * stride, &x, sizeof(x));
    }
}

/* The engine's animated letterbox masks are full-backbuffer edge quads using
 * the shared 8x8 DXT1 black texture. They already span the display. Applying
 * the centered 640x480 UI fit narrows them to the logical 4:3 area, exposing
 * gray corners. Keep their X coordinates full width while retaining the
 * normal vertical fit for other display shapes. */
static BOOL BridgeIsFullWidthLetterboxMask(IDirect3DDevice9 *device,
    const void *vertices, UINT stride, float minX, float minY, float maxX, float maxY) {
    if (stride != 28 || !BridgeRange(vertices, 4 * stride, FALSE) ||
        minX > 1.5f || maxX < (float)bridge_ui_width - 1.5f) return FALSE;

    float bandHeight = maxY - minY;
    if (bandHeight < 2.0f || bandHeight > (float)bridge_ui_height * 0.20f) return FALSE;
    BOOL topBand = minY <= 1.5f && maxY <= (float)bridge_ui_height * 0.20f;
    BOOL bottomBand = maxY >= (float)bridge_ui_height - 1.5f &&
        minY >= (float)bridge_ui_height * 0.80f;
    if (!topBand && !bottomBand) return FALSE;

    for (unsigned n = 0; n < 4; ++n) {
        DWORD color;
        memcpy(&color, (const BYTE *)vertices + n * stride + 16, sizeof(color));
        if (color != 0x7f000000u) return FALSE;
    }

    IDirect3DBaseTexture9 *texture = NULL;
    if (FAILED(IDirect3DDevice9_GetTexture(device, 0, &texture)) || !texture) return FALSE;
    BOOL matches = FALSE;
    if (IDirect3DBaseTexture9_GetType(texture) == D3DRTYPE_TEXTURE) {
        D3DSURFACE_DESC desc;
        IDirect3DTexture9 *texture2d = (IDirect3DTexture9 *)texture;
        matches = SUCCEEDED(IDirect3DTexture9_GetLevelDesc(texture2d, 0, &desc)) &&
            desc.Width == 8 && desc.Height == 8 && desc.Format == D3DFMT_DXT1;
    }
    IDirect3DBaseTexture9_Release(texture);
    return matches;
}
static HRESULT BridgeSubmitUiQuadAlreadyFitted(IDirect3DDevice9 *device,
    D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT vertexCount, UINT primitiveCount,
    const void *indexData, D3DFORMAT indexDataFormat, const void *vertices, UINT stride) {
    if (g_cfg.ui_scale && bridge_ui_draw_original)
        return bridge_ui_draw_original(device, type, minVertexIndex, vertexCount,
            primitiveCount, indexData, indexDataFormat, vertices, stride);
    return IDirect3DDevice9_DrawIndexedPrimitiveUP(device, type, minVertexIndex, vertexCount,
        primitiveCount, indexData, indexDataFormat, vertices, stride);
}

#define BRIDGE_UI_UNDERLINE_CACHE_MAX 3
typedef struct BridgeUiUnderlineTexture {
    IDirect3DTexture9 *texture;
    int asset;
} BridgeUiUnderlineTexture;
static BridgeUiUnderlineTexture bridge_ui_underline_textures[BRIDGE_UI_UNDERLINE_CACHE_MAX];
static volatile LONG bridge_ui_underline_texture_count;
static volatile LONG bridge_ui_underline_cache_lock;
static volatile LONG bridge_ui_underline_seen[16][3];

static int BridgeUiUnderlineAsset(IDirect3DDevice9 *device) {
    static const GUID textureIID =
        {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};
    IDirect3DBaseTexture9 *base = NULL;
    IDirect3DTexture9 *texture = NULL;
    if (!device || FAILED(IDirect3DDevice9_GetTexture(device, 0, &base)) || !base) return -1;
    int asset = -1;
    if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, &textureIID, (void **)&texture)) && texture) {
        D3DSURFACE_DESC desc;
        if (SUCCEEDED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)) &&
            desc.Width == 128 && desc.Height == 64 && desc.Format == D3DFMT_A8R8G8B8) {
            while (InterlockedCompareExchange(&bridge_ui_underline_cache_lock, 1, 0) != 0)
                Sleep(0);
            LONG count = bridge_ui_underline_texture_count;
            if (count > BRIDGE_UI_UNDERLINE_CACHE_MAX) count = BRIDGE_UI_UNDERLINE_CACHE_MAX;
            for (LONG i = 0; i < count; ++i) {
                if (bridge_ui_underline_textures[i].texture == texture) {
                    asset = bridge_ui_underline_textures[i].asset;
                    InterlockedExchange(&bridge_ui_underline_cache_lock, 0);
                    IDirect3DTexture9_Release(texture);
                    IDirect3DBaseTexture9_Release(base);
                    return asset;
                }
            }
            InterlockedExchange(&bridge_ui_underline_cache_lock, 0);

            D3DLOCKED_RECT locked; ZeroMemory(&locked, sizeof(locked));
            HRESULT lockResult = IDirect3DTexture9_LockRect(texture, 0, &locked, NULL, D3DLOCK_READONLY);
            const UINT rowBytes = 128u * 4u;
            BOOL readable = SUCCEEDED(lockResult) && locked.pBits && locked.Pitch >= (INT)rowBytes;
            uint64_t hash = UINT64_C(14695981039346656037);
            if (readable) {
                for (UINT y = 0; y < 64; ++y) {
                    const BYTE *row = (const BYTE *)locked.pBits + (size_t)y * (UINT)locked.Pitch;
                    for (UINT x = 0; x < rowBytes; ++x) {
                        hash ^= row[x];
                        hash *= UINT64_C(1099511628211);
                    }
                }
                if (hash == UINT64_C(0xd74f7507b2d498f9)) asset = 0;
                else if (hash == UINT64_C(0x064d5db78ff26104)) asset = 1;
                else if (hash == UINT64_C(0x6167a86b11721ef9)) asset = 2;
            }
            if (SUCCEEDED(lockResult)) IDirect3DTexture9_UnlockRect(texture, 0);
            /* Cache only fingerprinted assets. Keep the QI reference alive so
             * the COM address cannot be recycled into a different texture. */
            if (asset >= 0) {
                while (InterlockedCompareExchange(&bridge_ui_underline_cache_lock, 1, 0) != 0)
                    Sleep(0);
                LONG index = bridge_ui_underline_texture_count;
                for (LONG i = 0; i < index; ++i) {
                    if (bridge_ui_underline_textures[i].texture == texture) {
                        asset = bridge_ui_underline_textures[i].asset;
                        index = -1;
                        break;
                    }
                }
                if (index >= 0 && index < BRIDGE_UI_UNDERLINE_CACHE_MAX) {
                    bridge_ui_underline_textures[index].texture = texture;
                    bridge_ui_underline_textures[index].asset = asset;
                    bridge_ui_underline_texture_count = index + 1;
                    texture = NULL; /* the cache now owns the QI reference */
                }
                InterlockedExchange(&bridge_ui_underline_cache_lock, 0);
            }
        }
        if (texture) IDirect3DTexture9_Release(texture);
    }
    IDirect3DBaseTexture9_Release(base);
    return asset;
}

static BOOL BridgeAdjustUiQuad(IDirect3DDevice9 *device,
    D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT vertexCount, UINT primitiveCount,
    const void *indexData, D3DFORMAT indexDataFormat, const void *vertices,
    UINT stride, BYTE *adjusted, BOOL trustedUiProducer) {
    if (!g_cfg.ui_scale || !bridge_ui_width || !bridge_ui_height) return FALSE;

    BOOL quadSignature = type == D3DPT_TRIANGLELIST && minVertexIndex == 0 && vertexCount == 4 &&
        primitiveCount == 2 && indexDataFormat == D3DFMT_INDEX16 && stride == 28 &&
        BridgeRange(vertices, 4 * 28, FALSE) && BridgeUiQuadIndexPattern(indexData);
    if (!quadSignature) return FALSE;

    DWORD fvf = 0;
    if (FAILED(IDirect3DDevice9_GetFVF(device, &fvf)) ||
        fvf != (D3DFVF_XYZRHW | D3DFVF_DIFFUSE | D3DFVF_TEX1)) {
        if (!trustedUiProducer) return FALSE;
    }

    IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
    HRESULT targetResult = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
    HRESULT backbufferResult = IDirect3DDevice9_GetBackBuffer(device, 0, 0,
        D3DBACKBUFFER_TYPE_MONO, &backbuffer);
    BOOL equalTargets = target == backbuffer;
    BOOL mainTarget = SUCCEEDED(targetResult) && SUCCEEDED(backbufferResult) && equalTargets;
    if (target) IDirect3DSurface9_Release(target);
    if (backbuffer) IDirect3DSurface9_Release(backbuffer);
    if (!mainTarget) {
        if (InterlockedIncrement(&bridge_ui_quad_reject_logs) <= 8)
            Log("screen-space UI fit rejected: target differs from backbuffer (target hr=0x%08lx backbuffer hr=0x%08lx equal=%d)",
                (unsigned long)targetResult, (unsigned long)backbufferResult, equalTargets);
        return FALSE;
    }

    D3DVIEWPORT9 viewport;
    ZeroMemory(&viewport, sizeof(viewport));
    HRESULT viewportResult = IDirect3DDevice9_GetViewport(device, &viewport);
    if (FAILED(viewportResult) || viewport.X != 0 || viewport.Y != 0 ||
        viewport.Width != bridge_ui_width || viewport.Height != bridge_ui_height) {
        if (InterlockedIncrement(&bridge_ui_quad_reject_logs) <= 8)
            Log("screen-space UI fit rejected: viewport hr=0x%08lx %lu,%lu %lux%lu expected=0,0 %lux%lu",
                (unsigned long)viewportResult, (unsigned long)viewport.X, (unsigned long)viewport.Y,
                (unsigned long)viewport.Width, (unsigned long)viewport.Height,
                (unsigned long)bridge_ui_width, (unsigned long)bridge_ui_height);
        return FALSE;
    }

    float scale = fminf((float)bridge_ui_width / 640.0f, (float)bridge_ui_height / 480.0f);
    float fx = 640.0f * scale / bridge_ui_width, fy = 480.0f * scale / bridge_ui_height;
    float ox = ((float)bridge_ui_width - 640.0f * scale) * 0.5f;
    float oy = ((float)bridge_ui_height - 480.0f * scale) * 0.5f;
    if (fx == 1.0f && fy == 1.0f && ox == 0.0f && oy == 0.0f) return FALSE;

    memcpy(adjusted, vertices, 4 * 28);
    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    /* Keep even animated segments whose width temporarily reaches zero. */
    for (unsigned n = 0; n < 4; ++n) {
        float xy[2];
        memcpy(xy, adjusted + n * 28, sizeof(xy));
        if (!isfinite(xy[0]) || !isfinite(xy[1])) return FALSE;
        minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
        minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
    }
    if (maxX < 0 || minX > (float)bridge_ui_width ||
        maxY < 0 || minY > (float)bridge_ui_height) return FALSE;
    BOOL coversScreen = minX <= 0.5f && minY <= 0.5f &&
        maxX >= (float)bridge_ui_width - 1.5f && maxY >= (float)bridge_ui_height - 1.5f;
    if (coversScreen) return FALSE;

    if (BridgeIsFullWidthLetterboxMask(device, vertices, 28, minX, minY, maxX, maxY)) {
        memcpy(adjusted, vertices, 4 * 28);
        BridgeApplyUiFit(adjusted, 28, 1.0f, fy, 0.0f, oy);
        if (InterlockedIncrement(&bridge_ui_letterbox_bypass_logs) <= 16)
            Log("screen-space UI fit: kept full-width letterbox mask at %.3f,%.3f..%.3f,%.3f; vertical fit %.6f,%.3f",
                minX, minY, maxX, maxY, fy, oy);
        return TRUE;
    }

    /* Book selection lines use three fingerprinted textures. Their horizontal
     * extent animates, so classify the lower-right Purchase line from its stable
     * screen position and apply the shared page correction to every other use.
     * This covers arbitrary pause-book pages and row counts without label lists. */
    float fittedCenterY = ((minY + maxY) * 0.5f + 0.5f) * fy + oy - 0.5f;
    float fittedCenterX = ((minX + maxX) * 0.5f + 0.5f) * fx + ox - 0.5f;
    int underlineAsset = BridgeUiUnderlineAsset(device);
    float centerRatio = fittedCenterY / (float)bridge_ui_height;
    float centerXRatio = fittedCenterX / (float)bridge_ui_width;
    BOOL bookUnderline = underlineAsset >= 0;
    BOOL shamanPurchase = bookUnderline && centerXRatio > 0.50f && centerRatio >= 0.84f;
    BridgeApplyUiFit(adjusted, 28, fx, fy, ox, oy);
    if (bookUnderline) {
        /* The three underline texture quads already track the selected label's
         * horizontal position. A shared rightward offset moves the composite
         * squiggle away from its label, so retain the engine's X placement. */
        float dx = 0.0f;
        float dy = (float)bridge_ui_height * 0.010f;
        for (unsigned n = 0; n < 4; ++n) {
            float xy[2];
            memcpy(xy, adjusted + n * 28, sizeof(xy));
            xy[0] += dx; xy[1] += dy;
            memcpy(adjusted + n * 28, xy, sizeof(xy));
        }
        float textAnchorX, textDx, textScaleX;
        if (BridgeBookTextGetNearestCorrection(fittedCenterX + dx, fittedCenterY + dy,
                &textAnchorX, &textDx, &textScaleX))
            BridgeBookTextApplyCorrection(adjusted, 28, textAnchorX, textDx, textScaleX);
        float textCenterY = 0.0f, textMinX = 0.0f, textMaxX = 0.0f, textHeight = 0.0f;
        BOOL hasTextGeometry = BridgeBookTextGetNearestGeometry(fittedCenterX + dx,
            fittedCenterY + dy, &textCenterY, &textMinX, &textMaxX, &textHeight);
        int traceRow = (int)(centerRatio * 16.0f);
        if (traceRow < 0) traceRow = 0;
        if (traceRow > 15) traceRow = 15;
        if (InterlockedCompareExchange(&bridge_ui_underline_seen[traceRow][underlineAsset], 1, 0) == 0) {
            Log("Book underline geometry: asset=%d y_band=%d purchase=%d center=%.3f,%.3f "
                "quad=%.3f,%.3f..%.3f,%.3f correction=%.3f,%.3f "
                "nearest_text=%d centerY=%.3f x=%.3f..%.3f height=%.3f gap=%.3f",
                underlineAsset, traceRow, shamanPurchase ? 1 : 0,
                fittedCenterX, fittedCenterY, minX, minY, maxX, maxY, dx, dy,
                hasTextGeometry ? 1 : 0, textCenterY, textMinX, textMaxX, textHeight,
                hasTextGeometry ? fittedCenterY + dy - textCenterY : 0.0f);
        }
    }
    if (InterlockedIncrement(&bridge_ui_quad_fit_logs) <= 24)
        Log("screen-space UI fit: source %.3f,%.3f..%.3f,%.3f factors %.6f,%.6f offsets %.3f,%.3f",
            minX, minY, maxX, maxY, fx, fy, ox, oy);
    return TRUE;
}

static HRESULT STDMETHODCALLTYPE BridgeUiDrawIndexedPrimitiveUP(IDirect3DDevice9 *device,
    D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT vertexCount, UINT primitiveCount,
    const void *indexData, D3DFORMAT indexDataFormat, const void *vertices, UINT stride) {
    BYTE adjusted[4 * 28];
    const void *output = vertices;
    if (BridgeAdjustUiQuad(device, type, minVertexIndex, vertexCount, primitiveCount,
            indexData, indexDataFormat, vertices, stride, adjusted, FALSE))
        output = adjusted;
    return bridge_ui_draw_original(device, type, minVertexIndex, vertexCount,
        primitiveCount, indexData, indexDataFormat, output, stride);
}

static void BridgeInstallUiQuadScale(IDirect3DDevice9 *device) {
    if (!g_cfg.ui_scale || !device || !bridge_ui_width || !bridge_ui_height) return;
    const size_t vtableBytes = sizeof(struct IDirect3DDevice9Vtbl);
    const size_t slot = offsetof(struct IDirect3DDevice9Vtbl, DrawIndexedPrimitiveUP) / sizeof(void *);
    void **vtable = (void **)device->lpVtbl;
    if (slot != 84 || !BridgeRange(vtable, vtableBytes, FALSE)) {
        Log("screen-space UI fit: D3D9 vtable check failed");
        return;
    }
    if (bridge_ui_draw_vtable == vtable && vtable[slot] == (void *)BridgeUiDrawIndexedPrimitiveUP)
        return;

    DWORD protection, unused;
    if (!VirtualProtect(&vtable[slot], sizeof(void *), PAGE_EXECUTE_READWRITE, &protection)) {
        Log("screen-space UI fit: could not make DrawIndexedPrimitiveUP writable error=%lu",
            (unsigned long)GetLastError());
        return;
    }
    bridge_ui_draw_original = (BridgeUiDrawIndexedPrimitiveUPFn)vtable[slot];
    if (!bridge_ui_draw_original || bridge_ui_draw_original == BridgeUiDrawIndexedPrimitiveUP) {
        VirtualProtect(&vtable[slot], sizeof(void *), protection, &unused);
        Log("screen-space UI fit: original DrawIndexedPrimitiveUP is invalid");
        return;
    }
    vtable[slot] = (void *)BridgeUiDrawIndexedPrimitiveUP;
    BOOL restored = VirtualProtect(&vtable[slot], sizeof(void *), protection, &unused);
    bridge_ui_draw_vtable = vtable;
    Log("screen-space UI fit: installed DrawIndexedPrimitiveUP wrapper slot=%u protected=%d",
        (unsigned)slot, restored ? 1 : 0);
}

static BOOL BridgeBottomBandAtlas(IDirect3DDevice9 *device) {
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

static BOOL BridgeCropFullImage(IDirect3DDevice9 *device, const void *vertices,
                                BYTE *adjusted, BOOL forceFit) {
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
    if (FAILED(result) || desc.Width < 128 || desc.Height < 128) {
        IDirect3DTexture9_Release(texture);
        return FALSE;
    }

    float minU = INFINITY, minV = INFINITY, maxU = -INFINITY, maxV = -INFINITY;
    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    for (unsigned n = 0; n < 4; ++n) {
        float xy[2], uv[2];
        memcpy(xy, (const BYTE *)vertices + n * 28, sizeof(xy));
        memcpy(uv, (const BYTE *)vertices + n * 28 + 20, sizeof(uv));
        if (!isfinite(xy[0]) || !isfinite(xy[1]) || !isfinite(uv[0]) || !isfinite(uv[1])) {
            IDirect3DTexture9_Release(texture);
            return FALSE;
        }
        minX = fminf(minX, xy[0]); maxX = fmaxf(maxX, xy[0]);
        minY = fminf(minY, xy[1]); maxY = fmaxf(maxY, xy[1]);
        minU = fminf(minU, uv[0]); maxU = fmaxf(maxU, uv[0]);
        minV = fminf(minV, uv[1]); maxV = fmaxf(maxV, uv[1]);
    }
    if (minX > 0.5f || minY > 0.5f ||
        maxX < (float)bridge_ui_width - 1.5f || maxY < (float)bridge_ui_height - 1.5f ||
        !(maxU > minU && maxV > minV)) {
        IDirect3DTexture9_Release(texture);
        return FALSE;
    }

    float sourceAspect = ((maxU - minU) * desc.Width) / ((maxV - minV) * desc.Height);
    BOOL startupSplash = FALSE;
    if (forceFit) {
        IDirect3DTexture9 *cached = (IDirect3DTexture9 *)InterlockedCompareExchangePointer(
            (PVOID volatile *)&bridge_startup_splash_texture, NULL, NULL);
        if (cached == texture) {
            startupSplash = TRUE;
        } else if (!cached && desc.Width == 512 && desc.Height == 512 &&
            fabsf(sourceAspect - 1.0f) < 0.01f) {
            /* The first qualifying full-screen square texture on this dedicated
             * startup path is the Splash.arc still. Retain its identity so later
             * fullscreen pause/menu quads cannot inherit the 4:3 startup fit. */
            IDirect3DTexture9_AddRef(texture);
            PVOID previous = InterlockedCompareExchangePointer(
                (PVOID volatile *)&bridge_startup_splash_texture, texture, NULL);
            if (!previous) startupSplash = TRUE;
            else {
                IDirect3DTexture9_Release(texture); /* discard the extra cache reference */
                startupSplash = previous == texture;
            }
        }
    }
    /* The game reuses rotating square capture buffers for the pause and shop
     * backdrop. Fill the viewport by cropping the captured square, which keeps
     * the captured image's proportions and avoids 4:3 side bars on widescreen.
     * The startup splash is a distinct 512x512 texture and keeps its authored
     * centered 4:3 placement. */
    BOOL pauseSnapshot = forceFit && !startupSplash &&
        desc.Width == 256 && desc.Height == 256 &&
        fabsf(sourceAspect - 1.0f) < 0.01f;
    /* The 512x256 still on the dedicated startup image path is the title/menu
     * background observed after the intro videos. Fill the viewport by cropping
     * its sides, even when the global image mode is Fit. The square splash,
     * pause snapshots, and video producer keep their separate display rules. */
    BOOL menuBackgroundFill = forceFit && !startupSplash && !pauseSnapshot &&
        desc.Width == 512 && desc.Height == 256 &&
        fabsf(sourceAspect - 2.0f) < 0.01f;
    if (pauseSnapshot)
        InterlockedExchange(&bridge_pause_snapshot_tick, (LONG)GetTickCount());
    BOOL fit = startupSplash || (!pauseSnapshot && !menuBackgroundFill && g_cfg.image_fit);
    BOOL hasImageMode = startupSplash || pauseSnapshot || menuBackgroundFill ||
        g_cfg.image_fit || g_cfg.image_crop;
    float fitAspect = startupSplash ? (4.0f / 3.0f) : sourceAspect;
    BOOL changed = FALSE;
    if (hasImageMode) {
        changed = fit ? BridgeFitQuad(fitAspect, vertices, adjusted) :
            BridgeCropQuad(sourceAspect, .5f, .5f, vertices, adjusted);
    }
    BridgeTraceFullscreenImage(device, forceFit, texture, &desc, vertices,
        changed ? adjusted : vertices, sourceAspect, fitAspect, startupSplash, pauseSnapshot,
        menuBackgroundFill, changed);
    IDirect3DTexture9_Release(texture);
    return changed;
}

static HRESULT WINAPI BridgeUiPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride, BOOL glyphs) {
    const void *output = vertices;
    BOOL alreadyFitted = FALSE;
    BOOL leaveStartupAtlas = FALSE;
    BYTE adjusted[4 * 28];
#ifdef GIZMO_STARTUP_TRACE
    if (type == D3DPT_TRIANGLELIST && vertexCount == 4 && stride == 28)
        BridgeStartupLogQuad(glyphs ? "glyph" : "image", device, format, vertices, stride);
#endif
    if (type == D3DPT_TRIANGLELIST && minimum == 0 && vertexCount == 4 && primitiveCount == 2 &&
        format == D3DFMT_INDEX16 && stride == 28 && BridgeRange(vertices, sizeof(adjusted), FALSE)) {
        if (g_cfg.ui_scale && !glyphs) {
            float minY = INFINITY;
            for (unsigned n = 0; n < 4; ++n) {
                float xy[2]; memcpy(xy, (const BYTE *)vertices + n * stride, sizeof(xy));
                if (!isfinite(xy[1])) { minY = -INFINITY; break; }
                minY = fminf(minY, xy[1]);
            }
            leaveStartupAtlas = minY >= (float)bridge_ui_height * 0.80f && BridgeBottomBandAtlas(device);
        }
        float scale = fminf((float)bridge_ui_width / 640.0f, (float)bridge_ui_height / 480.0f);
        float fx = 640.0f * scale / bridge_ui_width, fy = 480.0f * scale / bridge_ui_height;
        D3DVIEWPORT9 viewport;
        BOOL hudCornerScope = g_cfg.hud_position &&
            (bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER ||
             bridge_hud_position_scope == BRIDGE_HUD_POSITION_INVENTORY) &&
            (float)bridge_ui_width > (float)bridge_ui_height * (4.0f / 3.0f) + 0.5f;
        if ((g_cfg.image_crop || g_cfg.image_fit || hudCornerScope ||
                (g_cfg.ui_scale && (fx != 1.0f || fy != 1.0f ||
                    (glyphs && BridgePauseBookRecentlyDrawn())))) &&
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
            BOOL coversScreen = minX <= 0.5f && minY <= 0.5f &&
                maxX >= bridge_ui_width - 1.5f && maxY >= bridge_ui_height - 1.5f;

            if (!glyphs && finite && coversScreen &&
                (g_cfg.image_crop || g_cfg.image_fit) &&
                BridgeCropFullImage(device, vertices, adjusted, FALSE)) {
                output = adjusted;
                alreadyFitted = TRUE;
            }

            if ((g_cfg.ui_scale || hudCornerScope) && finite && !coversScreen && !leaveStartupAtlas) {
                IDirect3DSurface9 *target = NULL, *backbuffer = NULL;
                HRESULT tr = IDirect3DDevice9_GetRenderTarget(device, 0, &target);
                HRESULT br = IDirect3DDevice9_GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &backbuffer);
                BOOL mainTarget = SUCCEEDED(tr) && SUCCEEDED(br) && target == backbuffer;
                BOOL sameSizeTarget = mainTarget;
                if (!mainTarget && hudCornerScope && target && backbuffer) {
                    D3DSURFACE_DESC targetDesc, backbufferDesc;
                    sameSizeTarget =
                        SUCCEEDED(IDirect3DSurface9_GetDesc(target, &targetDesc)) &&
                        SUCCEEDED(IDirect3DSurface9_GetDesc(backbuffer, &backbufferDesc)) &&
                        targetDesc.Width == bridge_ui_width && targetDesc.Height == bridge_ui_height &&
                        backbufferDesc.Width == bridge_ui_width && backbufferDesc.Height == bridge_ui_height;
                }
                mainTarget = mainTarget || (hudCornerScope && sameSizeTarget);
                if (hudCornerScope && InterlockedIncrement(&bridge_hud_position_screen_quads) <= 24) {
                    Log("HUD screen quad candidate: scope=%s target=%p backbuffer=%p same_size=%d viewport=%lux%lu bounds=%.1f,%.1f..%.1f,%.1f",
                        bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                        target, backbuffer, sameSizeTarget ? 1 : 0,
                        (unsigned long)viewport.Width, (unsigned long)viewport.Height,
                        minX, minY, maxX, maxY);
                }
                if (target) IDirect3DSurface9_Release(target);
                if (backbuffer) IDirect3DSurface9_Release(backbuffer);
                if (mainTarget) {
                    memcpy(adjusted, vertices, sizeof(adjusted));
                    float ox = ((float)bridge_ui_width - 640.0f * scale) * 0.5f;
                    float oy = ((float)bridge_ui_height - 480.0f * scale) * 0.5f;
                    if (g_cfg.ui_scale) {
                        BridgeApplyUiFit(adjusted, stride, fx, fy, ox, oy);
                        if (glyphs) BridgeBookTextFitGlyph(adjusted, stride);
                    }
                    if (hudCornerScope) {
                        float sideOffset = ((float)bridge_ui_width -
                            (float)bridge_ui_height * (4.0f / 3.0f)) * 0.5f;
                        if (sideOffset > 0.5f && isfinite(sideOffset)) {
                            float dx = bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER
                                ? -sideOffset : sideOffset;
                            for (unsigned n = 0; n < 4; ++n) {
                                float xy[2];
                                memcpy(xy, adjusted + n * stride, sizeof(xy));
                                xy[0] += dx;
                                memcpy(adjusted + n * stride, xy, sizeof(xy));
                            }
                            LONG sample = InterlockedIncrement(&bridge_hud_position_screen_quads);
                            if (sample <= 48)
                                Log("HUD screen quad adjusted: scope=%s aspect=%.6f horizontal_offset=%.3f fitted=%d",
                                    bridge_hud_position_scope == BRIDGE_HUD_POSITION_LIFE_METER ? "LifeMeter" : "HudInventory",
                                    (float)bridge_ui_width / (float)bridge_ui_height, dx, g_cfg.ui_scale ? 1 : 0);
                        }
                    }
                    output = adjusted;
                    alreadyFitted = TRUE;
                    if (g_cfg.ui_scale) {
                        LONG sample = InterlockedIncrement(&bridge_ui_scaled);
                        if (sample <= 8 || (sample <= 4096 && (sample % 256) == 0))
                            Log("UI uniform scale: sample=%ld factors %.6f %.6f offsets %.3f %.3f; %s quad %.3f %.3f..%.3f %.3f",
                                (long)sample, fx, fy, ox, oy, glyphs ? "glyph" : "image", minX, minY, maxX, maxY);
                    }
                }
            } else if (g_cfg.ui_scale && finite && leaveStartupAtlas) {
                if (InterlockedIncrement(&bridge_ui_outside) <= 32)
                    Log("UI uniform scale: left bottom-band 512x512 image at %.3f %.3f..%.3f %.3f",
                        minX, minY, maxX, maxY);
            }
        }
    }
    if (alreadyFitted || leaveStartupAtlas)
        return BridgeSubmitUiQuadAlreadyFitted(device, type, minimum, vertexCount,
            primitiveCount, indices, format, output, stride);
    return IDirect3DDevice9_DrawIndexedPrimitiveUP(device, type, minimum, vertexCount,
        primitiveCount, indices, format, output, stride);
}

static HRESULT WINAPI BridgeUiImagePrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride) {
    return BridgeUiPrimitive(device, type, minimum, vertexCount, primitiveCount,
        indices, format, vertices, stride, FALSE);
}

static HRESULT WINAPI BridgeUiGlyphPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride) {
    return BridgeUiPrimitive(device, type, minimum, vertexCount, primitiveCount,
        indices, format, vertices, stride, TRUE);
}

static HRESULT WINAPI BridgeStartupStillPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
    UINT minimum, UINT vertexCount, UINT primitiveCount, const void *indices,
    D3DFORMAT format, const void *vertices, UINT stride) {
    BYTE adjusted[4 * 28];
    BOOL fitted = type == D3DPT_TRIANGLELIST && minimum == 0 && vertexCount == 4 && primitiveCount == 2 &&
        format == D3DFMT_INDEX16 && stride == 28 && BridgeRange(vertices, sizeof(adjusted), FALSE) &&
        BridgeCropFullImage(device, vertices, adjusted, TRUE);
    if (fitted)
        return BridgeSubmitUiQuadAlreadyFitted(device, type, minimum, vertexCount,
            primitiveCount, indices, format, adjusted, stride);
    if (BridgeAdjustUiQuad(device, type, minimum, vertexCount, primitiveCount,
            indices, format, vertices, stride, adjusted, TRUE))
        return BridgeSubmitUiQuadAlreadyFitted(device, type, minimum, vertexCount,
            primitiveCount, indices, format, adjusted, stride);
    return IDirect3DDevice9_DrawIndexedPrimitiveUP(device, type, minimum, vertexCount,
        primitiveCount, indices, format, vertices, stride);
}

static BOOL BridgePatchUiDrawCall(BYTE *call, const BYTE expected[6], void *replacement) {
    DWORD protection, unused;
    if (!BridgeRange(call, 6, FALSE) || memcmp(call, expected, 6)) {
        Log("UI scale: draw signature mismatch at %p", call);
        return FALSE;
    }
    if (!VirtualProtect(call, 6, PAGE_EXECUTE_READWRITE, &protection)) {
        Log("UI scale: could not patch draw at %p error=%lu", call, (unsigned long)GetLastError());
        return FALSE;
    }
    DWORD displacement = (DWORD)((uintptr_t)replacement - ((uintptr_t)call + 5));
    call[0] = 0xe8;
    memcpy(call + 1, &displacement, 4);
    call[5] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), call, 6);
    VirtualProtect(call, 6, protection, &unused);
    return TRUE;
}

static void BridgeInstallUiScale(const D3DPRESENT_PARAMETERS *actual) {
    if (!actual->BackBufferWidth || !actual->BackBufferHeight) return;
    bridge_ui_width = actual->BackBufferWidth;
    bridge_ui_height = actual->BackBufferHeight;

    BYTE *startupStill = (BYTE *)(uintptr_t)0x69c74c;
    static const BYTE startupExpected[6] = {0xff,0x90,0x50,0x01,0,0};
    if (BridgePatchUiDrawCall(startupStill, startupExpected, (void *)BridgeStartupStillPrimitive))
        Log("startup still: dedicated startup splash draw fitted to a 4:3 frame");

    if (!g_cfg.ui_scale && !g_cfg.image_crop && !g_cfg.image_fit && !g_cfg.hud_position) return;
    BYTE *image = (BYTE *)(uintptr_t)0x69cc35;
    BYTE *glyph = (BYTE *)(uintptr_t)0x69edce;
    static const BYTE imageExpected[6] = {0xff,0x92,0x50,0x01,0,0};
    static const BYTE glyphExpected[6] = {0xff,0x90,0x50,0x01,0,0};
    if (!BridgePatchUiDrawCall(image, imageExpected, (void *)BridgeUiImagePrimitive)) return;
    if (!BridgePatchUiDrawCall(glyph, glyphExpected, (void *)BridgeUiGlyphPrimitive)) return;
    Log("screen-space UI fit: image and glyph producers installed; 2D quads use centered 640x480 fit");
}
