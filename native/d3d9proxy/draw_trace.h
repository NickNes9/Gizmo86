/* Opt-in, process-local D3D9 submission trace. Compile with GIZMO_DRAW_TRACE.
 *
 * Use the IDirect3DDevice9 ABI slots and signatures. The game's D3D runtime crashes if the
 * device is given a copied vtable, even when the copied entries are unchanged. Patch the
 * original table entries in place, restoring its page protection immediately. The narrow
 * diagnostic build hooks slot 84 only; the broad build observes all four draw families.
 * Only the two UP methods provide a vertex pointer; vertex-buffer methods are logged without
 * trying to read engine-owned buffers.
 *
 * The game creates one device and does not recreate it in-process. Leave the diagnostic
 * method pointers installed until process teardown rather than intercepting Release. This
 * mutates a runtime vtable page only in the traced process. The diagnostic is opt-in and
 * ordinary builds do not include this file.
 */

#include <stdint.h>
#include <limits.h>
#include <math.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>

#define BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX 81
#define BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVE_INDEX 82
#define BRIDGE_DEVICE_DRAWPRIMITIVEUP_INDEX 83
#define BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX 84
#define BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX 26

static const GUID kBridgeTextureIID =
    {0x85c31227,0x3de5,0x4f00,{0x9b,0x3a,0xf1,0x1a,0xc3,0x8c,0x18,0xb5}};

typedef HRESULT (STDMETHODCALLTYPE *BridgeDrawPrimitiveFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE,
                                                           UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeDrawIndexedPrimitiveFn)(IDirect3DDevice9 *,
        D3DPRIMITIVETYPE, INT, UINT, UINT, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeDrawPrimitiveUPFn)(IDirect3DDevice9 *,
        D3DPRIMITIVETYPE, UINT, const void *, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeDrawIndexedPrimitiveUPFn)(IDirect3DDevice9 *,
        D3DPRIMITIVETYPE, UINT, UINT, UINT, const void *, D3DFORMAT, const void *, UINT);

static IDirect3DDevice9 *bridge_traced_device;
static void **bridge_draw_vtable;
static volatile LONG bridge_draw_entries[4];
static volatile LONG bridge_draw_samples[4];
static volatile LONG bridge_draw_large_samples[4];
static BridgeDrawPrimitiveFn bridge_real_draw_primitive;
static BridgeDrawIndexedPrimitiveFn bridge_real_draw_indexed_primitive;
static BridgeDrawPrimitiveUPFn bridge_real_draw_primitive_up;
static BridgeDrawIndexedPrimitiveUPFn bridge_real_draw_indexed_primitive_up;
static IDirect3DTexture9 *BridgeBoundTexture(IDirect3DDevice9 *device);

#ifdef GIZMO_MENU_VERTEX_TRACE
#define BRIDGE_TRACKED_VERTEX_BUFFER_MAX 1024
#define BRIDGE_TRACKED_VERTEX_BUFFER_BYTES 2048
#define BRIDGE_MENU_VERTEX_SAMPLE_MAX 16
#define BRIDGE_MENU_VERTEX_SAMPLE_BYTES 768
typedef struct BridgeTrackedVertexBuffer {
    IDirect3DVertexBuffer9 *buffer;
    UINT size;
    DWORD usage, fvf;
    D3DPOOL pool;
    void *lockedData;
    UINT lockOffset, lockSize;
    DWORD lockFlags;
    BOOL lockActive;
    BYTE data[BRIDGE_TRACKED_VERTEX_BUFFER_BYTES];
    BYTE valid[BRIDGE_TRACKED_VERTEX_BUFFER_BYTES];
} BridgeTrackedVertexBuffer;
typedef struct BridgeMenuVertexSample {
    IDirect3DVertexBuffer9 *buffer;
    void *texture;
    UINT primitiveCount, startVertex, offset, stride, lastSize;
    BOOL hasData, missingDataLogged;
    BYTE lastData[BRIDGE_MENU_VERTEX_SAMPLE_BYTES];
} BridgeMenuVertexSample;
typedef HRESULT (STDMETHODCALLTYPE *BridgeCreateVertexBufferFn)(IDirect3DDevice9 *, UINT,
        DWORD, DWORD, D3DPOOL, IDirect3DVertexBuffer9 **, HANDLE *);
typedef HRESULT (STDMETHODCALLTYPE *BridgeVertexBufferLockFn)(IDirect3DVertexBuffer9 *,
        UINT, UINT, void **, DWORD);
typedef HRESULT (STDMETHODCALLTYPE *BridgeVertexBufferUnlockFn)(IDirect3DVertexBuffer9 *);
static HRESULT STDMETHODCALLTYPE BridgeTraceVertexBufferLock(IDirect3DVertexBuffer9 *,
        UINT, UINT, void **, DWORD);
static HRESULT STDMETHODCALLTYPE BridgeTraceVertexBufferUnlock(IDirect3DVertexBuffer9 *);

static BridgeTrackedVertexBuffer bridge_tracked_vertex_buffers[BRIDGE_TRACKED_VERTEX_BUFFER_MAX];
static volatile LONG bridge_tracked_vertex_buffer_count;
static BridgeMenuVertexSample bridge_menu_vertex_samples[BRIDGE_MENU_VERTEX_SAMPLE_MAX];
static volatile LONG bridge_menu_vertex_sample_count;
static void **bridge_vertex_buffer_vtable;
static BridgeVertexBufferLockFn bridge_real_vertex_buffer_lock;
static BridgeVertexBufferUnlockFn bridge_real_vertex_buffer_unlock;
static BridgeCreateVertexBufferFn bridge_real_create_vertex_buffer;

static BridgeTrackedVertexBuffer *BridgeFindTrackedVertexBuffer(IDirect3DVertexBuffer9 *buffer) {
    LONG count = bridge_tracked_vertex_buffer_count;
    if (count > BRIDGE_TRACKED_VERTEX_BUFFER_MAX) count = BRIDGE_TRACKED_VERTEX_BUFFER_MAX;
    for (LONG i = 0; i < count; ++i)
        if (bridge_tracked_vertex_buffers[i].buffer == buffer) return &bridge_tracked_vertex_buffers[i];
    return NULL;
}

static BOOL BridgeInstallVertexBufferHooks(IDirect3DVertexBuffer9 *buffer) {
    void **vtable = (void **)buffer->lpVtbl;
    if (bridge_vertex_buffer_vtable) return bridge_vertex_buffer_vtable == vtable;
    size_t lockIndex = offsetof(struct IDirect3DVertexBuffer9Vtbl, Lock) / sizeof(void *);
    size_t unlockIndex = offsetof(struct IDirect3DVertexBuffer9Vtbl, Unlock) / sizeof(void *);
    size_t vtableBytes = sizeof(struct IDirect3DVertexBuffer9Vtbl);
    DWORD oldProtection = 0, restoredProtection = 0;
    if (!BridgeRange(vtable, vtableBytes, FALSE) || lockIndex >= vtableBytes / sizeof(void *) ||
        unlockIndex >= vtableBytes / sizeof(void *)) return FALSE;
    bridge_real_vertex_buffer_lock = (BridgeVertexBufferLockFn)vtable[lockIndex];
    bridge_real_vertex_buffer_unlock = (BridgeVertexBufferUnlockFn)vtable[unlockIndex];
    if (!bridge_real_vertex_buffer_lock || !bridge_real_vertex_buffer_unlock ||
        !VirtualProtect(vtable, vtableBytes, PAGE_EXECUTE_READWRITE, &oldProtection)) {
        Log("menu VB trace: could not prepare vertex-buffer vtable; error=%lu",
            (unsigned long)GetLastError());
        return FALSE;
    }
    bridge_vertex_buffer_vtable = vtable;
    vtable[lockIndex] = (void *)BridgeTraceVertexBufferLock;
    vtable[unlockIndex] = (void *)BridgeTraceVertexBufferUnlock;
    if (!VirtualProtect(vtable, vtableBytes, oldProtection, &restoredProtection))
        Log("menu VB trace: warning: could not restore vtable protection; error=%lu",
            (unsigned long)GetLastError());
    return TRUE;
}

static void BridgeTrackVertexBuffer(IDirect3DVertexBuffer9 *buffer, UINT size,
        DWORD usage, DWORD fvf, D3DPOOL pool) {
    if (!buffer || size == 0 || size > BRIDGE_TRACKED_VERTEX_BUFFER_BYTES ||
        !(usage & D3DUSAGE_WRITEONLY)) return;
    if (!BridgeInstallVertexBufferHooks(buffer)) return;
    if (BridgeFindTrackedVertexBuffer(buffer)) return;
    LONG index = InterlockedIncrement(&bridge_tracked_vertex_buffer_count) - 1;
    if (index < 0 || index >= BRIDGE_TRACKED_VERTEX_BUFFER_MAX) return;
    BridgeTrackedVertexBuffer *tracked = &bridge_tracked_vertex_buffers[index];
    memset(tracked, 0, sizeof(*tracked));
    tracked->buffer = buffer;
    tracked->size = size;
    tracked->usage = usage;
    tracked->fvf = fvf;
    tracked->pool = pool;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceVertexBufferLock(IDirect3DVertexBuffer9 *buffer,
        UINT offset, UINT size, void **data, DWORD flags) {
    HRESULT hr = bridge_real_vertex_buffer_lock(buffer, offset, size, data, flags);
    BridgeTrackedVertexBuffer *tracked = BridgeFindTrackedVertexBuffer(buffer);
    if (SUCCEEDED(hr) && tracked && data && *data && offset <= tracked->size) {
        UINT actualSize = size ? size : tracked->size - offset;
        if (actualSize <= tracked->size - offset && actualSize <= BRIDGE_TRACKED_VERTEX_BUFFER_BYTES) {
            tracked->lockedData = *data;
            tracked->lockOffset = offset;
            tracked->lockSize = actualSize;
            tracked->lockFlags = flags;
            tracked->lockActive = TRUE;
        }
    }
    return hr;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceVertexBufferUnlock(IDirect3DVertexBuffer9 *buffer) {
    BridgeTrackedVertexBuffer *tracked = BridgeFindTrackedVertexBuffer(buffer);
    BYTE written[BRIDGE_TRACKED_VERTEX_BUFFER_BYTES];
    BOOL capture = tracked && tracked->lockActive && tracked->lockedData && tracked->lockSize &&
                  tracked->lockOffset <= tracked->size &&
                  tracked->lockSize <= tracked->size - tracked->lockOffset;
    UINT offset = capture ? tracked->lockOffset : 0;
    UINT size = capture ? tracked->lockSize : 0;
    DWORD flags = capture ? tracked->lockFlags : 0;
    if (capture) memcpy(written, tracked->lockedData, size);
    HRESULT hr = bridge_real_vertex_buffer_unlock(buffer);
    if (tracked) tracked->lockActive = FALSE;
    if (SUCCEEDED(hr) && capture) {
        memcpy(tracked->data + offset, written, size);
        memset(tracked->valid + offset, 1, size);
        if (flags & D3DLOCK_DISCARD) {
            /* DISCARD invalidates bytes outside the range supplied by this lock. */
            memset(tracked->valid, 0, tracked->size);
            memset(tracked->valid + offset, 1, size);
        }
    }
    return hr;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceCreateVertexBuffer(IDirect3DDevice9 *device,
        UINT length, DWORD usage, DWORD fvf, D3DPOOL pool, IDirect3DVertexBuffer9 **buffer,
        HANDLE *sharedHandle) {
    HRESULT hr = bridge_real_create_vertex_buffer(device, length, usage, fvf, pool,
                                                  buffer, sharedHandle);
    if (SUCCEEDED(hr) && buffer && *buffer) BridgeTrackVertexBuffer(*buffer, length, usage, fvf, pool);
    return hr;
}

/* Read the CPU-side copy captured at Unlock. WRITEONLY buffers must not be locked
 * with D3DLOCK_READONLY; this avoids reading device memory or altering GPU state. */
static void BridgeTraceMenuVertexBuffer(IDirect3DVertexBuffer9 *buffer, void *texture,
        UINT primitiveCount, UINT startVertex, UINT offset, UINT stride,
        const D3DVERTEXBUFFER_DESC *desc) {
    if (primitiveCount > 8 || stride < 16 || stride > 128) return;
    UINT vertexCount = primitiveCount + 2;
    size_t byteOffset = (size_t)offset + (size_t)startVertex * stride;
    size_t byteCount = (size_t)vertexCount * stride;
    if (byteCount > BRIDGE_MENU_VERTEX_SAMPLE_BYTES || byteOffset > desc->Size ||
        byteCount > (size_t)desc->Size - byteOffset) return;

    BridgeMenuVertexSample *sample = NULL;
    LONG count = bridge_menu_vertex_sample_count;
    for (LONG i = 0; i < count && i < BRIDGE_MENU_VERTEX_SAMPLE_MAX; ++i) {
        BridgeMenuVertexSample *candidate = &bridge_menu_vertex_samples[i];
        if (candidate->buffer == buffer && candidate->texture == texture &&
            candidate->primitiveCount == primitiveCount && candidate->startVertex == startVertex &&
            candidate->offset == offset && candidate->stride == stride) {
            sample = candidate;
            break;
        }
    }
    if (!sample) {
        LONG index = InterlockedIncrement(&bridge_menu_vertex_sample_count) - 1;
        if (index < 0 || index >= BRIDGE_MENU_VERTEX_SAMPLE_MAX) return;
        sample = &bridge_menu_vertex_samples[index];
        memset(sample, 0, sizeof(*sample));
        sample->buffer = buffer;
        sample->texture = texture;
        sample->primitiveCount = primitiveCount;
        sample->startVertex = startVertex;
        sample->offset = offset;
        sample->stride = stride;
    }

    BridgeTrackedVertexBuffer *tracked = BridgeFindTrackedVertexBuffer(buffer);
    if (!tracked || tracked->size < desc->Size) {
        if (!sample->missingDataLogged) {
            Log("menu VB sample: no captured CPU writes for vb=%p texture=%p size=%lu primitives=%u",
                buffer, texture, (unsigned long)desc->Size, primitiveCount);
            sample->missingDataLogged = TRUE;
        }
        return;
    }
    for (size_t i = 0; i < byteCount; ++i) {
        if (!tracked->valid[byteOffset + i]) {
            if (!sample->missingDataLogged) {
                Log("menu VB sample: captured bytes incomplete for vb=%p texture=%p offset=%lu bytes=%lu",
                    buffer, texture, (unsigned long)byteOffset, (unsigned long)byteCount);
                sample->missingDataLogged = TRUE;
            }
            return;
        }
    }

    const BYTE *current = tracked->data + byteOffset;
    BOOL changed = !sample->hasData || sample->lastSize != (UINT)byteCount ||
                   memcmp(sample->lastData, current, byteCount) != 0;
    if (!changed) return;
    static const char digits[] = "0123456789ABCDEF";
    char hex[BRIDGE_MENU_VERTEX_SAMPLE_BYTES * 2 + 1];
    for (size_t i = 0; i < byteCount; ++i) {
        hex[i * 2] = digits[current[i] >> 4];
        hex[i * 2 + 1] = digits[current[i] & 0x0F];
    }
    hex[byteCount * 2] = '\0';
    Log("menu VB sample: vb=%p texture=%p primitives=%u vertices=%u stride=%u start=%u offset=%u bytes=%u fvf=0x%08lx data=%s",
        buffer, texture, primitiveCount, vertexCount, stride, startVertex, offset,
        (unsigned)byteCount, (unsigned long)tracked->fvf, hex);
    memcpy(sample->lastData, current, byteCount);
    sample->lastSize = (UINT)byteCount;
    sample->hasData = TRUE;
}
#endif

/* The startup trace arms this after the five main-menu text owners are seen.
 * This keeps the extra stream-state reads away from boot and gameplay draws. */
static volatile LONG bridge_draw_menu_phase;

#ifdef GIZMO_MENU_VERTEX_TRACE
#define BRIDGE_MENU_TEXTURE_CAPTURE_MAX 32
typedef struct BridgeMenuDdsPixelFormat {
    DWORD size, flags, fourCC, rgbBitCount, rMask, gMask, bMask, aMask;
} BridgeMenuDdsPixelFormat;
typedef struct BridgeMenuDdsHeader {
    DWORD size, flags, height, width, pitchOrLinearSize, depth, mipMapCount, reserved1[11];
    BridgeMenuDdsPixelFormat pixelFormat;
    DWORD caps, caps2, caps3, caps4, reserved2;
} BridgeMenuDdsHeader;
static void *bridge_menu_texture_captures[BRIDGE_MENU_TEXTURE_CAPTURE_MAX];
static volatile LONG bridge_menu_texture_capture_count;

static const char *BridgeMenuTextureFormatName(D3DFORMAT format) {
    switch (format) {
    case D3DFMT_DXT1: return "DXT1";
    case D3DFMT_DXT2: return "DXT2";
    case D3DFMT_DXT3: return "DXT3";
    case D3DFMT_DXT4: return "DXT4";
    case D3DFMT_DXT5: return "DXT5";
    case D3DFMT_A8R8G8B8: return "A8R8G8B8";
    case D3DFMT_X8R8G8B8: return "X8R8G8B8";
    case D3DFMT_A8B8G8R8: return "A8B8G8R8";
    case D3DFMT_X8B8G8R8: return "X8B8G8R8";
    case D3DFMT_R5G6B5: return "R5G6B5";
    case D3DFMT_X1R5G5B5: return "X1R5G5B5";
    case D3DFMT_A1R5G5B5: return "A1R5G5B5";
    case D3DFMT_A4R4G4B4: return "A4R4G4B4";
    default: return "unknown";
    }
}

static DWORD BridgeMenuTextureFourCC(D3DFORMAT format) {
    switch (format) {
    case D3DFMT_DXT1: return 0x31545844; /* DXT1 */
    case D3DFMT_DXT2: return 0x32545844; /* DXT2 */
    case D3DFMT_DXT3: return 0x33545844; /* DXT3 */
    case D3DFMT_DXT4: return 0x34545844; /* DXT4 */
    case D3DFMT_DXT5: return 0x35545844; /* DXT5 */
    default: return 0;
    }
}

static BOOL BridgeMenuTexturePixelFormat(D3DFORMAT format, BridgeMenuDdsPixelFormat *pixel,
        UINT *bytesPerPixel) {
    memset(pixel, 0, sizeof(*pixel));
    pixel->size = sizeof(*pixel);
    pixel->flags = 0x40; /* DDPF_RGB */
    switch (format) {
    case D3DFMT_A8R8G8B8:
        pixel->flags |= 0x1; pixel->rgbBitCount = 32;
        pixel->rMask = 0x00ff0000; pixel->gMask = 0x0000ff00;
        pixel->bMask = 0x000000ff; pixel->aMask = 0xff000000; *bytesPerPixel = 4; return TRUE;
    case D3DFMT_X8R8G8B8:
        pixel->rgbBitCount = 32; pixel->rMask = 0x00ff0000;
        pixel->gMask = 0x0000ff00; pixel->bMask = 0x000000ff; *bytesPerPixel = 4; return TRUE;
    case D3DFMT_A8B8G8R8:
        pixel->flags |= 0x1; pixel->rgbBitCount = 32;
        pixel->rMask = 0x000000ff; pixel->gMask = 0x0000ff00;
        pixel->bMask = 0x00ff0000; pixel->aMask = 0xff000000; *bytesPerPixel = 4; return TRUE;
    case D3DFMT_X8B8G8R8:
        pixel->rgbBitCount = 32; pixel->rMask = 0x000000ff;
        pixel->gMask = 0x0000ff00; pixel->bMask = 0x00ff0000; *bytesPerPixel = 4; return TRUE;
    case D3DFMT_R5G6B5:
        pixel->rgbBitCount = 16; pixel->rMask = 0xf800;
        pixel->gMask = 0x07e0; pixel->bMask = 0x001f; *bytesPerPixel = 2; return TRUE;
    case D3DFMT_X1R5G5B5:
        pixel->rgbBitCount = 16; pixel->rMask = 0x7c00;
        pixel->gMask = 0x03e0; pixel->bMask = 0x001f; *bytesPerPixel = 2; return TRUE;
    case D3DFMT_A1R5G5B5:
        pixel->flags |= 0x1; pixel->rgbBitCount = 16; pixel->rMask = 0x7c00;
        pixel->gMask = 0x03e0; pixel->bMask = 0x001f; pixel->aMask = 0x8000;
        *bytesPerPixel = 2; return TRUE;
    case D3DFMT_A4R4G4B4:
        pixel->flags |= 0x1; pixel->rgbBitCount = 16; pixel->rMask = 0x0f00;
        pixel->gMask = 0x00f0; pixel->bMask = 0x000f; pixel->aMask = 0xf000;
        *bytesPerPixel = 2; return TRUE;
    default: return FALSE;
    }
}

static BOOL BridgeMenuWriteAll(HANDLE file, const void *data, DWORD bytes) {
    const BYTE *cursor = (const BYTE *)data;
    while (bytes) {
        DWORD written = 0;
        if (!WriteFile(file, cursor, bytes, &written, NULL) || !written) return FALSE;
        cursor += written;
        bytes -= written;
    }
    return TRUE;
}

/* Dump only the small 256x256 textures attached to the candidate two-triangle
 * menu meshes. LockRect is read-only; unsupported or non-lockable textures are
 * reported and left untouched. Each file is a standard DDS beside this diagnostic DLL. */
static void BridgeTraceMenuTexture(IDirect3DTexture9 *texture, const D3DSURFACE_DESC *desc) {
    if (!texture || !desc ||
        !((desc->Width == 256 && desc->Height == 256) ||
          (desc->Width == 128 && desc->Height == 64))) return;
    LONG count = bridge_menu_texture_capture_count;
    for (LONG i = 0; i < count && i < BRIDGE_MENU_TEXTURE_CAPTURE_MAX; ++i)
        if (bridge_menu_texture_captures[i] == texture) return;
    LONG index = InterlockedIncrement(&bridge_menu_texture_capture_count) - 1;
    if (index < 0 || index >= BRIDGE_MENU_TEXTURE_CAPTURE_MAX) return;
    bridge_menu_texture_captures[index] = texture;

    DWORD fourCC = BridgeMenuTextureFourCC(desc->Format);
    UINT bytesPerPixel = 0;
    BridgeMenuDdsPixelFormat pixel;
    memset(&pixel, 0, sizeof(pixel));
    BOOL compressed = fourCC != 0;
    if (!compressed && !BridgeMenuTexturePixelFormat(desc->Format, &pixel, &bytesPerPixel)) {
        Log("menu texture capture: candidate=%ld texture=%p format=%u(%s) pool=%u usage=0x%lx unsupported",
            index, texture, (unsigned)desc->Format, BridgeMenuTextureFormatName(desc->Format),
            (unsigned)desc->Pool, (unsigned long)desc->Usage);
        return;
    }

    D3DLOCKED_RECT locked;
    ZeroMemory(&locked, sizeof(locked));
    HRESULT lockResult = IDirect3DTexture9_LockRect(texture, 0, &locked, NULL, D3DLOCK_READONLY);
    if (FAILED(lockResult) || !locked.pBits || locked.Pitch <= 0) {
        Log("menu texture capture: candidate=%ld texture=%p format=%u(%s) pool=%u usage=0x%lx lock_hr=0x%08lx pitch=%ld",
            index, texture, (unsigned)desc->Format, BridgeMenuTextureFormatName(desc->Format),
            (unsigned)desc->Pool, (unsigned long)desc->Usage, (unsigned long)lockResult,
            (long)locked.Pitch);
        return;
    }

    UINT rowCount, rowBytes;
    if (compressed) {
        UINT blockBytes = (desc->Format == D3DFMT_DXT1) ? 8 : 16;
        rowCount = (desc->Height + 3) / 4;
        rowBytes = ((desc->Width + 3) / 4) * blockBytes;
    } else {
        rowCount = desc->Height;
        rowBytes = desc->Width * bytesPerPixel;
    }
    if ((UINT)locked.Pitch < rowBytes || rowBytes == 0 ||
        (uint64_t)rowBytes * rowCount > 1024 * 1024) {
        IDirect3DTexture9_UnlockRect(texture, 0);
        Log("menu texture capture: candidate=%ld invalid pitch=%ld row_bytes=%u rows=%u",
            index, (long)locked.Pitch, rowBytes, rowCount);
        return;
    }

    BridgeMenuDdsHeader header;
    memset(&header, 0, sizeof(header));
    header.size = sizeof(header);
    header.flags = 0x00001007; /* CAPS | HEIGHT | WIDTH | PIXELFORMAT */
    header.height = desc->Height;
    header.width = desc->Width;
    header.pitchOrLinearSize = rowBytes * rowCount;
    header.pixelFormat = pixel;
    if (compressed) {
        header.flags |= 0x80000; /* DDSD_LINEARSIZE */
        header.pixelFormat.size = sizeof(header.pixelFormat);
        header.pixelFormat.flags = 0x4; /* DDPF_FOURCC */
        header.pixelFormat.fourCC = fourCC;
    } else {
        header.flags |= 0x8; /* DDSD_PITCH */
        header.pixelFormat.size = sizeof(header.pixelFormat);
        header.pitchOrLinearSize = rowBytes;
    }
    header.caps = 0x1000; /* DDSCAPS_TEXTURE */

    char modulePath[MAX_PATH], *separator;
    char outputPath[MAX_PATH];
    DWORD pathLength = GetModuleFileNameA(g_self, modulePath, MAX_PATH);
    if (!pathLength || pathLength >= MAX_PATH || !(separator = strrchr(modulePath, '\\'))) {
        IDirect3DTexture9_UnlockRect(texture, 0);
        Log("menu texture capture: candidate=%ld cannot resolve diagnostic DLL directory", index);
        return;
    }
    *separator = '\0';
    int outputLength = _snprintf(outputPath, sizeof(outputPath) - 1,
        "%s\\gizmo86-menu-texture-%lu-%02ld.dds", modulePath,
        (unsigned long)GetCurrentProcessId(), index);
    if (outputLength <= 0 || outputLength >= (int)sizeof(outputPath)) {
        IDirect3DTexture9_UnlockRect(texture, 0);
        Log("menu texture capture: candidate=%ld output path too long", index);
        return;
    }
    outputPath[sizeof(outputPath) - 1] = '\0';
    HANDLE file = CreateFileA(outputPath, GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_NEW,
                               FILE_ATTRIBUTE_NORMAL, NULL);
    BOOL ok = file != INVALID_HANDLE_VALUE;
    DWORD magic = 0x20534444; /* DDS */
    if (ok) ok = BridgeMenuWriteAll(file, &magic, sizeof(magic)) &&
                 BridgeMenuWriteAll(file, &header, sizeof(header));
    const BYTE *pixels = (const BYTE *)locked.pBits;
    for (UINT y = 0; ok && y < rowCount; ++y)
        ok = BridgeMenuWriteAll(file, pixels + (size_t)y * (UINT)locked.Pitch, rowBytes);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    IDirect3DTexture9_UnlockRect(texture, 0);
    Log("menu texture capture: candidate=%ld texture=%p format=%u(%s) dims=%ux%u pool=%u usage=0x%lx pitch=%ld path=%s result=%s error=%lu",
        index, texture, (unsigned)desc->Format, BridgeMenuTextureFormatName(desc->Format),
        (unsigned)desc->Width, (unsigned)desc->Height, (unsigned)desc->Pool,
        (unsigned long)desc->Usage, (long)locked.Pitch, outputPath,
        ok ? "saved" : "failed", ok ? 0ul : (unsigned long)GetLastError());
}

typedef struct BridgeMenuTextureBindingSeen {
    void *texture;
    const void *caller;
    UINT method, primitiveType, primitiveCount, vertexCount, stride;
} BridgeMenuTextureBindingSeen;
#define BRIDGE_MENU_TEXTURE_BINDING_SEEN_MAX 128
static BridgeMenuTextureBindingSeen bridge_menu_texture_binding_seen[BRIDGE_MENU_TEXTURE_BINDING_SEEN_MAX];
static volatile LONG bridge_menu_texture_binding_seen_count;

/* The known book underline TXFL assets are 128x64. Observe that texture size
 * across every draw caller after the main menu appears, rather than assuming
 * the underline uses one particular engine class or cached-mesh path. */
static void BridgeTraceMenuTextureBinding(IDirect3DTexture9 *texture,
        const char *kind, UINT method, D3DPRIMITIVETYPE type, UINT primitiveCount,
        UINT vertexCount, UINT stride, const void *caller) {
    if (!bridge_draw_menu_phase || !texture) return;
    D3DSURFACE_DESC desc;
    if (FAILED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)) ||
        desc.Width != 128 || desc.Height != 64) return;

    LONG count = bridge_menu_texture_binding_seen_count;
    if (count > BRIDGE_MENU_TEXTURE_BINDING_SEEN_MAX)
        count = BRIDGE_MENU_TEXTURE_BINDING_SEEN_MAX;
    for (LONG i = 0; i < count; ++i) {
        BridgeMenuTextureBindingSeen *seen = &bridge_menu_texture_binding_seen[i];
        if (seen->texture == texture && seen->caller == caller && seen->method == method &&
            seen->primitiveType == (UINT)type && seen->primitiveCount == primitiveCount &&
            seen->vertexCount == vertexCount && seen->stride == stride) return;
    }

    LONG index = InterlockedIncrement(&bridge_menu_texture_binding_seen_count) - 1;
    if (index >= 0 && index < BRIDGE_MENU_TEXTURE_BINDING_SEEN_MAX) {
        BridgeMenuTextureBindingSeen *seen = &bridge_menu_texture_binding_seen[index];
        seen->texture = texture;
        seen->caller = caller;
        seen->method = method;
        seen->primitiveType = (UINT)type;
        seen->primitiveCount = primitiveCount;
        seen->vertexCount = vertexCount;
        seen->stride = stride;
        Log("menu 128x64 texture draw %ld: texture=%p format=%u(%s) caller=%p method=%s "
            "primitive_type=%u primitives=%u vertices=%u stride=%u",
            index, texture, (unsigned)desc.Format, BridgeMenuTextureFormatName(desc.Format),
            caller, kind, (unsigned)type, primitiveCount, vertexCount, stride);
    }
    BridgeTraceMenuTexture(texture, &desc);
}
#endif

typedef struct BridgeMenuDrawSeen {
    void *vertexBuffer;
    void *texture;
    UINT primitiveType, primitiveCount, startVertex, offset, stride, fvf;
    D3DMATRIX world, view, projection;
    BOOL hasWorld, hasView, hasProjection;
} BridgeMenuDrawSeen;
#define BRIDGE_MENU_DRAW_SEEN_MAX 128
static BridgeMenuDrawSeen bridge_menu_draw_seen[BRIDGE_MENU_DRAW_SEEN_MAX];
static volatile LONG bridge_menu_draw_seen_count;

/* Record only distinct small mesh draws after the main menu has appeared.
 * The currently observed underline is absent from the flat-quad path, so this
 * captures the vertex stream and transforms at the remaining D3D boundary.
 * All queried interfaces are released and no vertex or render state is changed. */
static void BridgeTraceMenuDraw(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type,
        UINT startVertex, UINT primitiveCount, const void *caller) {
    if (!bridge_draw_menu_phase || type != D3DPT_TRIANGLESTRIP ||
        primitiveCount > 16 || caller != (const void *)(uintptr_t)0x69fcc1) return;

    IDirect3DVertexBuffer9 *stream = NULL;
    UINT offset = 0, stride = 0;
    if (FAILED(IDirect3DDevice9_GetStreamSource(device, 0, &stream, &offset, &stride)) || !stream)
        return;

    IDirect3DTexture9 *texture = BridgeBoundTexture(device);
    D3DSURFACE_DESC textureDesc; memset(&textureDesc, 0, sizeof(textureDesc));
    if (texture) IDirect3DTexture9_GetLevelDesc(texture, 0, &textureDesc);
#ifdef GIZMO_MENU_VERTEX_TRACE
    if (primitiveCount == 2 && stride == 64)
        BridgeTraceMenuTexture(texture, &textureDesc);
#endif
    DWORD fvf = 0; IDirect3DDevice9_GetFVF(device, &fvf);
    D3DVERTEXBUFFER_DESC vertexDesc; memset(&vertexDesc, 0, sizeof(vertexDesc));
    IDirect3DVertexBuffer9_GetDesc(stream, &vertexDesc);
#ifdef GIZMO_MENU_VERTEX_TRACE
    BridgeTraceMenuVertexBuffer(stream, texture, primitiveCount, startVertex, offset, stride, &vertexDesc);
#endif
    D3DMATRIX world, view, projection;
    BOOL hasWorld = SUCCEEDED(IDirect3DDevice9_GetTransform(device, D3DTS_WORLD, &world));
    BOOL hasView = SUCCEEDED(IDirect3DDevice9_GetTransform(device, D3DTS_VIEW, &view));
    BOOL hasProjection = SUCCEEDED(IDirect3DDevice9_GetTransform(device, D3DTS_PROJECTION, &projection));

    LONG count = bridge_menu_draw_seen_count;
    for (LONG i = 0; i < count && i < BRIDGE_MENU_DRAW_SEEN_MAX; ++i) {
        BridgeMenuDrawSeen *seen = &bridge_menu_draw_seen[i];
        if (seen->vertexBuffer == stream && seen->texture == texture &&
            seen->primitiveType == (UINT)type && seen->primitiveCount == primitiveCount &&
            seen->startVertex == startVertex && seen->offset == offset && seen->stride == stride &&
            seen->fvf == fvf && seen->hasWorld == hasWorld && seen->hasView == hasView &&
            seen->hasProjection == hasProjection &&
            (!hasWorld || !memcmp(&seen->world, &world, sizeof(world))) &&
            (!hasView || !memcmp(&seen->view, &view, sizeof(view))) &&
            (!hasProjection || !memcmp(&seen->projection, &projection, sizeof(projection)))) {
            if (texture) IDirect3DTexture9_Release(texture);
            IDirect3DVertexBuffer9_Release(stream);
            return;
        }
    }

    LONG index = InterlockedIncrement(&bridge_menu_draw_seen_count) - 1;
    if (index >= 0 && index < BRIDGE_MENU_DRAW_SEEN_MAX) {
        BridgeMenuDrawSeen *seen = &bridge_menu_draw_seen[index];
        seen->vertexBuffer = stream; seen->texture = texture;
        seen->primitiveType = (UINT)type; seen->primitiveCount = primitiveCount;
        seen->startVertex = startVertex; seen->offset = offset; seen->stride = stride; seen->fvf = fvf;
        seen->hasWorld = hasWorld; seen->hasView = hasView; seen->hasProjection = hasProjection;
        if (hasWorld) seen->world = world;
        if (hasView) seen->view = view;
        if (hasProjection) seen->projection = projection;
        Log("menu D3D candidate %ld: vb=%p bytes=%lu pool=%u usage=0x%lx offset=%u stride=%u "
            "start=%u primitives=%u fvf=0x%08lx texture=%p %lux%lu caller=%p "
            "world_x=%.7g,%.7g,%.7g world_scale=%.7g,%.7g,%.7g",
            index, stream, (unsigned long)vertexDesc.Size, (unsigned)vertexDesc.Pool,
            (unsigned long)vertexDesc.Usage, offset, stride, startVertex, primitiveCount,
            (unsigned long)fvf, texture, (unsigned long)textureDesc.Width,
            (unsigned long)textureDesc.Height, caller,
            hasWorld ? world._41 : 0.0f, hasWorld ? world._42 : 0.0f,
            hasWorld ? world._43 : 0.0f, hasWorld ? world._11 : 0.0f,
            hasWorld ? world._22 : 0.0f, hasWorld ? world._33 : 0.0f);
        if (hasView)
            Log("menu D3D candidate %ld view row0/row1: %.7g %.7g %.7g %.7g | %.7g %.7g %.7g %.7g",
                index, view._11, view._12, view._13, view._14, view._21, view._22, view._23, view._24);
        if (hasProjection)
            Log("menu D3D candidate %ld projection: %.7g %.7g %.7g %.7g | %.7g %.7g %.7g %.7g",
                index, projection._11, projection._12, projection._13, projection._14,
                projection._21, projection._22, projection._23, projection._24);
    }
    if (texture) IDirect3DTexture9_Release(texture);
    IDirect3DVertexBuffer9_Release(stream);
}

static BOOL BridgeVertexRangeReadable(UINT count, UINT stride, const void *vertices) {
    if (!vertices || stride < sizeof(float) * 2 || !count) return FALSE;
    if ((size_t)count > (((size_t)1 << 24) / stride)) return FALSE;
    return BridgeRange(vertices, (size_t)count * stride, FALSE);
}

static UINT BridgePrimitiveVertexCount(D3DPRIMITIVETYPE type, UINT primitives) {
    uint64_t count;
    switch (type) {
    case D3DPT_POINTLIST: count = primitives; break;
    case D3DPT_LINELIST: count = (uint64_t)primitives * 2; break;
    case D3DPT_LINESTRIP: count = primitives ? (uint64_t)primitives + 1 : 0; break;
    case D3DPT_TRIANGLELIST: count = (uint64_t)primitives * 3; break;
    case D3DPT_TRIANGLESTRIP:
    case D3DPT_TRIANGLEFAN: count = primitives ? (uint64_t)primitives + 2 : 0; break;
    default: return 0;
    }
    return count <= UINT_MAX ? (UINT)count : 0;
}

#ifdef GIZMO_MENU_VERTEX_TRACE
#define BRIDGE_MENU_UP_SAMPLE_MAX 64
#define BRIDGE_MENU_UP_SAMPLE_BYTES 512
#define BRIDGE_MENU_UP_INDEX_BYTES 128
#define BRIDGE_MENU_UP_UNIQUE_MAX 128
typedef struct BridgeMenuUpSample {
    const void *caller;
    void *texture;
    UINT method, type, primitiveCount, vertexCount, stride, indexFormat;
    UINT seenCount;
    uint64_t hashes[BRIDGE_MENU_UP_UNIQUE_MAX];
} BridgeMenuUpSample;
static BridgeMenuUpSample bridge_menu_up_samples[BRIDGE_MENU_UP_SAMPLE_MAX];
static volatile LONG bridge_menu_up_sample_count;

static uint64_t BridgeMenuUpHash(const BYTE *vertices, size_t vertexBytes, UINT stride,
        const BYTE *indices, size_t indexBytes) {
    uint64_t hash = 14695981039346656037ULL;
    for (size_t i = 0; i < vertexBytes; ++i) {
        /* For the observed 28-byte XYZRHW/diffuse/UV vertices, omit the packed
         * diffuse color from the fingerprint. Animated tint/alpha then cannot
         * consume one unique-geometry slot per frame. Raw bytes are still logged. */
        size_t field = stride ? i % stride : 0;
        if (stride == 28 && field >= 16 && field < 20) continue;
        hash ^= vertices[i];
        hash *= 1099511628211ULL;
    }
    for (size_t i = 0; i < indexBytes; ++i) {
        hash ^= indices[i];
        hash *= 1099511628211ULL;
    }
    return hash;
}
#ifdef GIZMO_PAUSE_SHOP_TRACE
#define BRIDGE_FOCUSED_TEXTURE_MAX 128
#define BRIDGE_FOCUSED_MENU_GEOMETRY_MAX 768
typedef struct BridgeFocusedTexture {
    IDirect3DTexture9 *texture;
    uint64_t hash;
    int asset;
} BridgeFocusedTexture;
typedef struct BridgeFocusedMenuGeometry {
    IDirect3DTexture9 *texture;
    uint64_t hash;
    int asset;
} BridgeFocusedMenuGeometry;
static BridgeFocusedTexture bridge_focused_textures[BRIDGE_FOCUSED_TEXTURE_MAX];
static volatile LONG bridge_focused_texture_count;
static BridgeFocusedMenuGeometry bridge_focused_menu_geometry[BRIDGE_FOCUSED_MENU_GEOMETRY_MAX];
static volatile LONG bridge_focused_menu_geometry_count;

static const char *BridgeFocusedUnderlineName(int asset) {
    static const char *names[] = {
        "book_ui_underline1a", "book_ui_underline1b", "book_ui_underline1c"
    };
    return asset >= 0 && asset < 3 ? names[asset] : "text";
}

static int BridgeFocusedUnderlineAsset(IDirect3DTexture9 *texture, uint64_t *hashOut) {
    if (!texture) return -1;
    D3DSURFACE_DESC desc;
    if (FAILED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc)) ||
        desc.Width != 128 || desc.Height != 64 || desc.Format != D3DFMT_A8R8G8B8) return -1;
    LONG count = bridge_focused_texture_count;
    if (count > BRIDGE_FOCUSED_TEXTURE_MAX) count = BRIDGE_FOCUSED_TEXTURE_MAX;
    for (LONG i = 0; i < count; ++i)
        if (bridge_focused_textures[i].texture == texture) {
            if (hashOut) *hashOut = bridge_focused_textures[i].hash;
            return bridge_focused_textures[i].asset;
        }

    D3DLOCKED_RECT locked; ZeroMemory(&locked, sizeof(locked));
    HRESULT lockResult = IDirect3DTexture9_LockRect(texture, 0, &locked, NULL, D3DLOCK_READONLY);
    const UINT rowBytes = 128u * 4u;
    BOOL readable = SUCCEEDED(lockResult) && locked.pBits && locked.Pitch >= (INT)rowBytes;
    uint64_t hash = UINT64_C(14695981039346656037);
    if (readable) {
        for (UINT y = 0; y < 64; ++y) {
            const BYTE *row = (const BYTE *)locked.pBits + (size_t)y * (UINT)locked.Pitch;
            for (UINT x = 0; x < rowBytes; ++x) { hash ^= row[x]; hash *= UINT64_C(1099511628211); }
        }
    }
    if (SUCCEEDED(lockResult)) IDirect3DTexture9_UnlockRect(texture, 0);
    int asset = -1;
    if (readable && hash == UINT64_C(0xd74f7507b2d498f9)) asset = 0;
    else if (readable && hash == UINT64_C(0x064d5db78ff26104)) asset = 1;
    else if (readable && hash == UINT64_C(0x6167a86b11721ef9)) asset = 2;
    if (readable && hashOut) *hashOut = hash;

    LONG index = InterlockedIncrement(&bridge_focused_texture_count) - 1;
    if (index >= 0 && index < BRIDGE_FOCUSED_TEXTURE_MAX) {
        bridge_focused_textures[index].texture = texture;
        bridge_focused_textures[index].hash = readable ? hash : 0;
        bridge_focused_textures[index].asset = asset;
    }
    if (asset >= 0)
        Log("pause/shop underline texture: asset=%s hash=%016llx texture=%p",
            BridgeFocusedUnderlineName(asset), (unsigned long long)hash, texture);
    return asset;
}

static void BridgeTraceFocusedMenuGeometry(IDirect3DDevice9 *device,
        D3DPRIMITIVETYPE type, UINT primitiveCount, UINT vertexCount,
        const void *vertexData, UINT stride, IDirect3DTexture9 *texture,
        const void *caller, const BYTE *indexData, UINT indexBytes) {
    if (!device || type != D3DPT_TRIANGLELIST || primitiveCount != 2 ||
        vertexCount != 4 || stride != 28) return;
    D3DVIEWPORT9 viewport; ZeroMemory(&viewport, sizeof(viewport));
    if (FAILED(IDirect3DDevice9_GetViewport(device, &viewport)) ||
        !viewport.Width || !viewport.Height) return;

    float minX=INFINITY, minY=INFINITY, maxX=-INFINITY, maxY=-INFINITY;
    float minU=INFINITY, minV=INFINITY, maxU=-INFINITY, maxV=-INFINITY;
    float xy[4][2], uv[4][2];
    for (unsigned n=0; n<4; ++n) {
        memcpy(xy[n], (const BYTE *)vertexData+n*stride, sizeof(xy[n]));
        memcpy(uv[n], (const BYTE *)vertexData+n*stride+20, sizeof(uv[n]));
        if (!isfinite(xy[n][0]) || !isfinite(xy[n][1]) ||
            !isfinite(uv[n][0]) || !isfinite(uv[n][1])) return;
        minX=fminf(minX,xy[n][0]); maxX=fmaxf(maxX,xy[n][0]);
        minY=fminf(minY,xy[n][1]); maxY=fmaxf(maxY,xy[n][1]);
        minU=fminf(minU,uv[n][0]); maxU=fmaxf(maxU,uv[n][0]);
        minV=fminf(minV,uv[n][1]); maxV=fmaxf(maxV,uv[n][1]);
    }
    float left=(float)viewport.Width*0.47f, right=(float)viewport.Width*0.87f;
    float top=(float)viewport.Height*0.60f, bottom=(float)viewport.Height*0.90f;
    if (maxX < left || minX > right || maxY < top || minY > bottom) return;

    int asset=BridgeFocusedUnderlineAsset(texture,NULL);
    float quadWidth=maxX-minX, quadHeight=maxY-minY;
    if (asset < 0 && (quadWidth > 160.0f || quadHeight > 100.0f)) return;
    uint64_t hash=BridgeMenuUpHash((const BYTE *)vertexData,(size_t)vertexCount*stride,stride,
        (const BYTE *)indexData,indexBytes);
    uint64_t fingerprint=hash ^ ((uint64_t)(uintptr_t)texture >> 4);
    LONG count=bridge_focused_menu_geometry_count;
    if (count > BRIDGE_FOCUSED_MENU_GEOMETRY_MAX) count=BRIDGE_FOCUSED_MENU_GEOMETRY_MAX;
    for (LONG i=0;i<count;++i) {
        BridgeFocusedMenuGeometry *seen=&bridge_focused_menu_geometry[i];
        if (seen->texture==texture && seen->asset==asset && seen->hash==fingerprint) return;
    }
    LONG index=InterlockedIncrement(&bridge_focused_menu_geometry_count)-1;
    if (index<0 || index>=BRIDGE_FOCUSED_MENU_GEOMETRY_MAX) return;
    bridge_focused_menu_geometry[index].texture=texture;
    bridge_focused_menu_geometry[index].asset=asset;
    bridge_focused_menu_geometry[index].hash=fingerprint;
    D3DSURFACE_DESC desc; ZeroMemory(&desc,sizeof(desc));
    if (texture) IDirect3DTexture9_GetLevelDesc(texture,0,&desc);
    Log("pause/shop %s geometry%ld tick=%lu asset=%s caller=%p texture=%p dims=%lux%lu "
        "bounds=%.3f,%.3f..%.3f,%.3f uv=%.5f,%.5f..%.5f,%.5f "
        "v0=%.3f,%.3f/%.5f,%.5f v1=%.3f,%.3f/%.5f,%.5f "
        "v2=%.3f,%.3f/%.5f,%.5f v3=%.3f,%.3f/%.5f,%.5f",
        asset>=0?"underline":"text",index,(unsigned long)GetTickCount(),
        BridgeFocusedUnderlineName(asset),caller,texture,(unsigned long)desc.Width,(unsigned long)desc.Height,
        minX,minY,maxX,maxY,minU,minV,maxU,maxV,
        xy[0][0],xy[0][1],uv[0][0],uv[0][1],xy[1][0],xy[1][1],uv[1][0],uv[1][1],
        xy[2][0],xy[2][1],uv[2][0],uv[2][1],xy[3][0],xy[3][1],uv[3][0],uv[3][1]);
}
#endif
static void BridgeTraceMenuUp(UINT method, D3DPRIMITIVETYPE type, UINT primitiveCount,
        UINT vertexCount, const void *indexData, UINT indexBytes, UINT indexFormat,
        const void *vertexData, UINT stride, IDirect3DTexture9 *texture,
        const void *caller) {
    if (!bridge_draw_menu_phase ||
        (type != D3DPT_TRIANGLELIST && type != D3DPT_TRIANGLESTRIP &&
         type != D3DPT_TRIANGLEFAN) ||
        primitiveCount == 0 || primitiveCount > 8 ||
        vertexCount < 3 || vertexCount > 12 || stride < 8 || stride > 64) return;
    size_t vertexBytes = (size_t)vertexCount * stride;
    if (vertexBytes > BRIDGE_MENU_UP_SAMPLE_BYTES ||
        !BridgeRange(vertexData, vertexBytes, FALSE)) return;
    if (indexBytes > BRIDGE_MENU_UP_INDEX_BYTES ||
        (indexBytes && !BridgeRange(indexData, indexBytes, FALSE))) return;
#ifdef GIZMO_PAUSE_SHOP_TRACE
    BridgeTraceFocusedMenuGeometry(bridge_traced_device, type, primitiveCount,
        vertexCount, vertexData, stride, texture, caller, indexData, indexBytes);
#endif

    BridgeMenuUpSample *sample = NULL;
    LONG count = bridge_menu_up_sample_count;
    if (count > BRIDGE_MENU_UP_SAMPLE_MAX) count = BRIDGE_MENU_UP_SAMPLE_MAX;
    for (LONG i = 0; i < count; ++i) {
        BridgeMenuUpSample *candidate = &bridge_menu_up_samples[i];
        if (candidate->caller == caller && candidate->texture == (void *)texture &&
            candidate->method == method && candidate->type == (UINT)type &&
            candidate->primitiveCount == primitiveCount && candidate->vertexCount == vertexCount &&
            candidate->stride == stride && candidate->indexFormat == indexFormat) {
            sample = candidate;
            break;
        }
    }
    if (!sample) {
        LONG index = InterlockedIncrement(&bridge_menu_up_sample_count) - 1;
        if (index < 0 || index >= BRIDGE_MENU_UP_SAMPLE_MAX) return;
        sample = &bridge_menu_up_samples[index];
        memset(sample, 0, sizeof(*sample));
        sample->caller = caller;
        sample->texture = (void *)texture;
        sample->method = method;
        sample->type = (UINT)type;
        sample->primitiveCount = primitiveCount;
        sample->vertexCount = vertexCount;
        sample->stride = stride;
        sample->indexFormat = indexFormat;
    }

    const BYTE *vertices = (const BYTE *)vertexData;
    const BYTE *indices = (const BYTE *)indexData;
    uint64_t hash = BridgeMenuUpHash(vertices, vertexBytes, stride, indices, indexBytes);
    for (UINT i = 0; i < sample->seenCount; ++i)
        if (sample->hashes[i] == hash) return;
    if (sample->seenCount >= BRIDGE_MENU_UP_UNIQUE_MAX) return;

    sample->hashes[sample->seenCount++] = hash;
    float minX = INFINITY, minY = INFINITY, maxX = -INFINITY, maxY = -INFINITY;
    BOOL hasBounds = TRUE;
    for (UINT i = 0; i < vertexCount; ++i) {
        float xy[2];
        memcpy(xy, vertices + (size_t)i * stride, sizeof(xy));
        if (!isfinite(xy[0]) || !isfinite(xy[1]) || fabsf(xy[0]) > 10000000.0f ||
            fabsf(xy[1]) > 10000000.0f) {
            hasBounds = FALSE;
            break;
        }
        if (xy[0] < minX) minX = xy[0];
        if (xy[0] > maxX) maxX = xy[0];
        if (xy[1] < minY) minY = xy[1];
        if (xy[1] > maxY) maxY = xy[1];
    }

    static const char digits[] = "0123456789ABCDEF";
    char vertexHex[BRIDGE_MENU_UP_SAMPLE_BYTES * 2 + 1];
    char indexHex[BRIDGE_MENU_UP_INDEX_BYTES * 2 + 1];
    for (size_t i = 0; i < vertexBytes; ++i) {
        vertexHex[i * 2] = digits[vertices[i] >> 4];
        vertexHex[i * 2 + 1] = digits[vertices[i] & 0x0F];
    }
    vertexHex[vertexBytes * 2] = '\0';
    for (UINT i = 0; i < indexBytes; ++i) {
        indexHex[i * 2] = digits[indices[i] >> 4];
        indexHex[i * 2 + 1] = digits[indices[i] & 0x0F];
    }
    indexHex[indexBytes * 2] = '\0';
    Log("menu UP geometry: method=%u caller=%p texture=%p type=%u primitives=%u vertices=%u stride=%u index_format=%u unique=%u bounds=%d,%.3f,%.3f..%.3f,%.3f vertex_data=%s index_data=%s",
        method, caller, (void *)texture, (unsigned)type, primitiveCount, vertexCount, stride,
        indexFormat, sample->seenCount, hasBounds ? 1 : 0,
        hasBounds ? minX : 0.0f, hasBounds ? minY : 0.0f,
        hasBounds ? maxX : 0.0f, hasBounds ? maxY : 0.0f, vertexHex, indexHex);
}
#endif
static IDirect3DTexture9 *BridgeBoundTexture(IDirect3DDevice9 *device) {
    IDirect3DBaseTexture9 *base = NULL;
    IDirect3DTexture9 *texture = NULL;
    if (SUCCEEDED(IDirect3DDevice9_GetTexture(device, 0, &base)) && base) {
        if (SUCCEEDED(IDirect3DBaseTexture9_QueryInterface(base, (REFIID)&kBridgeTextureIID,
                (void **)&texture)) && texture) {
            IDirect3DBaseTexture9_Release(base);
            return texture;
        }
        IDirect3DBaseTexture9_Release(base);
    }
    return NULL;
}

static LONG BridgeTraceDrawEntered(const char *kind, unsigned slot, const void *caller) {
    unsigned methodIndex = slot - BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX;
    if (methodIndex >= 4) return 0;
    LONG call = InterlockedIncrement(&bridge_draw_entries[methodIndex]);
    if (call <= 2)
        Log("draw hook entered %s slot%u call%ld caller=%p", kind, slot, call, caller);
    return call;
}

static void BridgeDrawRecord(const char *kind, unsigned slot, const char *arguments,
        const void *vertices, UINT vertexCount, UINT stride, IDirect3DTexture9 *texture,
        const void *caller) {
    unsigned methodIndex = slot - BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX;
    if (methodIndex >= 4) {
        if (texture) IDirect3DTexture9_Release(texture);
        return;
    }
    LONG sample = InterlockedIncrement(&bridge_draw_samples[methodIndex]);
    unsigned texW = 0, texH = 0;
    float minX = 0.0f, minY = 0.0f, maxX = 0.0f, maxY = 0.0f;
    BOOL readable = BridgeVertexRangeReadable(vertexCount, stride, vertices);
    unsigned n, probeCount = vertexCount < 4 ? vertexCount : 4;

    if (texture) {
        D3DSURFACE_DESC desc;
        if (SUCCEEDED(IDirect3DTexture9_GetLevelDesc(texture, 0, &desc))) {
            texW = desc.Width;
            texH = desc.Height;
        }
    }

    if (readable) {
        minX = minY = INFINITY;
        maxX = maxY = -INFINITY;
        for (n = 0; n < probeCount; ++n) {
            float xy[2];
            memcpy(xy, (const BYTE *)vertices + (size_t)n * stride, sizeof(xy));
            if (!isfinite(xy[0]) || !isfinite(xy[1])) { readable = FALSE; break; }
            if (xy[0] < minX) minX = xy[0];
            if (xy[0] > maxX) maxX = xy[0];
            if (xy[1] < minY) minY = xy[1];
            if (xy[1] > maxY) maxY = xy[1];
        }
    }

    /* Only four-vertex submissions are treated as quads for the large-UI counter. */
    BOOL largeQuad = readable && vertexCount == 4 &&
        (maxX - minX) > 200.0f && (maxY - minY) > 100.0f;
    LONG largeCount = largeQuad ? InterlockedIncrement(&bridge_draw_large_samples[methodIndex]) :
        InterlockedCompareExchange(&bridge_draw_large_samples[methodIndex], 0, 0);

    if (sample <= 96) {
        Log("draw %s slot%u sample%ld: %s vertices=%u stride=%u texture=%p %ux%u "
            "first4=%.2f,%.2f..%.2f,%.2f positions=%d large_quad=%d caller=%p",
            kind, slot, sample, arguments, vertexCount, stride, (void *)texture, texW, texH,
            readable ? minX : 0.0f, readable ? minY : 0.0f,
            readable ? maxX : 0.0f, readable ? maxY : 0.0f,
            readable ? 1 : 0, largeQuad ? 1 : 0, caller);
    } else if (sample == 97 || sample % 4096 == 0) {
        Log("draw %s slot%u: detailed sample cap reached; total=%ld large_quads=%ld",
            kind, slot, sample, largeCount);
    }

    if (texture) IDirect3DTexture9_Release(texture);
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDrawPrimitive(IDirect3DDevice9 *device,
        D3DPRIMITIVETYPE type, UINT startVertex, UINT primitiveCount) {
    char arguments[96];
    LONG call = BridgeTraceDrawEntered("DrawPrimitive", BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX,
        __builtin_return_address(0));
    _snprintf(arguments, sizeof(arguments) - 1,
        "primitive_type=%u start_vertex=%u primitive_count=%u",
        (unsigned)type, startVertex, primitiveCount);
    HRESULT result = bridge_real_draw_primitive(device, type, startVertex, primitiveCount);
    if (call <= 2) Log("draw hook forwarded DrawPrimitive result=0x%08lx", (unsigned long)result);
    BridgeTraceMenuDraw(device, type, startVertex, primitiveCount, __builtin_return_address(0));
    IDirect3DTexture9 *texture = BridgeBoundTexture(device);
#ifdef GIZMO_MENU_VERTEX_TRACE
    BridgeTraceMenuTextureBinding(texture, "DrawPrimitive", 0, type, primitiveCount,
        BridgePrimitiveVertexCount(type, primitiveCount), 0, __builtin_return_address(0));
#endif
    BridgeDrawRecord("DrawPrimitive", BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX, arguments,
        NULL, BridgePrimitiveVertexCount(type, primitiveCount), 0, texture,
        __builtin_return_address(0));
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDrawIndexedPrimitive(IDirect3DDevice9 *device,
        D3DPRIMITIVETYPE type, INT baseVertexIndex, UINT minVertexIndex, UINT numVertices,
        UINT startIndex, UINT primitiveCount) {
    char arguments[192];
    LONG call = BridgeTraceDrawEntered("DrawIndexedPrimitive",
        BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVE_INDEX, __builtin_return_address(0));
    _snprintf(arguments, sizeof(arguments) - 1,
        "primitive_type=%u base_vertex=%d min_vertex=%u vertex_count=%u start_index=%u primitive_count=%u",
        (unsigned)type, baseVertexIndex, minVertexIndex, numVertices, startIndex, primitiveCount);
    HRESULT result = bridge_real_draw_indexed_primitive(device, type, baseVertexIndex,
        minVertexIndex, numVertices, startIndex, primitiveCount);
    if (call <= 2) Log("draw hook forwarded DrawIndexedPrimitive result=0x%08lx", (unsigned long)result);
    if (baseVertexIndex >= 0)
        BridgeTraceMenuDraw(device, type, (UINT)baseVertexIndex + minVertexIndex,
            primitiveCount, __builtin_return_address(0));
    IDirect3DTexture9 *texture = BridgeBoundTexture(device);
#ifdef GIZMO_MENU_VERTEX_TRACE
    BridgeTraceMenuTextureBinding(texture, "DrawIndexedPrimitive", 1, type, primitiveCount,
        numVertices, 0, __builtin_return_address(0));
#endif
    BridgeDrawRecord("DrawIndexedPrimitive", BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVE_INDEX,
        arguments, NULL, numVertices, 0, texture, __builtin_return_address(0));
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDrawPrimitiveUP(IDirect3DDevice9 *device,
        D3DPRIMITIVETYPE type, UINT primitiveCount, const void *vertexData, UINT stride) {
    char arguments[96];
    LONG call = BridgeTraceDrawEntered("DrawPrimitiveUP", BRIDGE_DEVICE_DRAWPRIMITIVEUP_INDEX,
        __builtin_return_address(0));
    UINT vertexCount = BridgePrimitiveVertexCount(type, primitiveCount);
    _snprintf(arguments, sizeof(arguments) - 1,
        "primitive_type=%u primitive_count=%u", (unsigned)type, primitiveCount);
    HRESULT result = bridge_real_draw_primitive_up(device, type, primitiveCount, vertexData, stride);
    if (call <= 2) Log("draw hook forwarded DrawPrimitiveUP result=0x%08lx", (unsigned long)result);
    IDirect3DTexture9 *texture = BridgeBoundTexture(device);
    #ifdef GIZMO_MENU_VERTEX_TRACE
    BridgeTraceMenuUp(0, type, primitiveCount, vertexCount, NULL, 0, 0,
        vertexData, stride, texture, __builtin_return_address(0));
    BridgeTraceMenuTextureBinding(texture, "DrawPrimitiveUP", 2, type, primitiveCount,
        vertexCount, stride, __builtin_return_address(0));
#endif
    BridgeDrawRecord("DrawPrimitiveUP", BRIDGE_DEVICE_DRAWPRIMITIVEUP_INDEX, arguments,
        vertexData, vertexCount, stride, texture, __builtin_return_address(0));
    return result;
}

static HRESULT STDMETHODCALLTYPE BridgeTraceDrawIndexedPrimitiveUP(IDirect3DDevice9 *device,
        D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT numVertices, UINT primitiveCount,
        const void *indexData, D3DFORMAT indexDataFormat, const void *vertexData, UINT stride) {
    char arguments[144];
    LONG call = BridgeTraceDrawEntered("DrawIndexedPrimitiveUP",
        BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX, __builtin_return_address(0));
    _snprintf(arguments, sizeof(arguments) - 1,
        "primitive_type=%u min_vertex=%u vertex_count=%u primitive_count=%u index_format=%u",
        (unsigned)type, minVertexIndex, numVertices, primitiveCount, (unsigned)indexDataFormat);
    HRESULT result = bridge_real_draw_indexed_primitive_up(device, type, minVertexIndex,
        numVertices, primitiveCount, indexData, indexDataFormat, vertexData, stride);
    if (call <= 2) Log("draw hook forwarded DrawIndexedPrimitiveUP result=0x%08lx", (unsigned long)result);
    IDirect3DTexture9 *texture = BridgeBoundTexture(device);
    #ifdef GIZMO_MENU_VERTEX_TRACE
    UINT indexWidth = indexDataFormat == D3DFMT_INDEX16 ? 2 :
        (indexDataFormat == D3DFMT_INDEX32 ? 4 : 0);
    UINT indexCount = BridgePrimitiveVertexCount(type, primitiveCount);
    UINT indexBytes = indexWidth && indexCount <= BRIDGE_MENU_UP_INDEX_BYTES / indexWidth ?
        indexCount * indexWidth : 0;
    BridgeTraceMenuUp(1, type, primitiveCount, numVertices, indexData, indexBytes,
        (UINT)indexDataFormat, vertexData, stride, texture, __builtin_return_address(0));
    BridgeTraceMenuTextureBinding(texture, "DrawIndexedPrimitiveUP", 3, type, primitiveCount,
        numVertices, stride, __builtin_return_address(0));
#endif
    BridgeDrawRecord("DrawIndexedPrimitiveUP", BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX,
        arguments, vertexData, numVertices, stride, texture, __builtin_return_address(0));
    return result;
}

static void BridgeInstallDrawTrace(IDirect3DDevice9 *device) {
    if (!device || bridge_traced_device || bridge_draw_vtable) return;

    const size_t entryCount = sizeof(struct IDirect3DDevice9Vtbl) / sizeof(void *);
    const size_t vtableBytes = sizeof(struct IDirect3DDevice9Vtbl);
    const size_t createVertexBufferIndex =
        offsetof(struct IDirect3DDevice9Vtbl, CreateVertexBuffer) / sizeof(void *);
    void *const *real = (void *const *)device->lpVtbl;
    DWORD originalProtection = 0, restoredProtection = 0;

    if (entryCount != 119 || !BridgeRange(real, vtableBytes, FALSE)) {
        Log("draw trace: expected 119-entry D3D9 vtable; entries=%u address=%p",
            (unsigned)entryCount, (void *)real);
        return;
    }
    if (!VirtualProtect((LPVOID)real, vtableBytes, PAGE_EXECUTE_READWRITE,
            &originalProtection)) {
        Log("draw trace: could not make the original vtable writable; error=%lu",
            (unsigned long)GetLastError());
        return;
    }

    bridge_real_draw_primitive = (BridgeDrawPrimitiveFn)real[BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX];
    bridge_real_draw_indexed_primitive =
        (BridgeDrawIndexedPrimitiveFn)real[BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVE_INDEX];
    bridge_real_draw_primitive_up =
        (BridgeDrawPrimitiveUPFn)real[BRIDGE_DEVICE_DRAWPRIMITIVEUP_INDEX];
    bridge_real_draw_indexed_primitive_up =
        (BridgeDrawIndexedPrimitiveUPFn)real[BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX];
#ifdef GIZMO_MENU_VERTEX_TRACE
    if (createVertexBufferIndex != BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX) {
        VirtualProtect((LPVOID)real, vtableBytes, originalProtection, &restoredProtection);
        Log("menu VB trace: CreateVertexBuffer slot mismatch; expected=%u actual=%u",
            BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX, (unsigned)createVertexBufferIndex);
        return;
    }
    bridge_real_create_vertex_buffer =
        (BridgeCreateVertexBufferFn)real[BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX];
    if (!bridge_real_create_vertex_buffer) {
        VirtualProtect((LPVOID)real, vtableBytes, originalProtection, &restoredProtection);
        Log("menu VB trace: CreateVertexBuffer slot %u is null", BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX);
        return;
    }
    ((void **)real)[BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX] = (void *)BridgeTraceCreateVertexBuffer;
#endif

#ifdef GIZMO_DRAW_TRACE_INDEXED_UP_ONLY
    ((void **)real)[BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX] =
        (void *)BridgeTraceDrawIndexedPrimitiveUP;
#else
    ((void **)real)[BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX] = (void *)BridgeTraceDrawPrimitive;
    ((void **)real)[BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVE_INDEX] =
        (void *)BridgeTraceDrawIndexedPrimitive;
    ((void **)real)[BRIDGE_DEVICE_DRAWPRIMITIVEUP_INDEX] = (void *)BridgeTraceDrawPrimitiveUP;
    ((void **)real)[BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX] =
        (void *)BridgeTraceDrawIndexedPrimitiveUP;
#endif

    if (!VirtualProtect((LPVOID)real, vtableBytes, originalProtection, &restoredProtection))
        Log("draw trace: warning: failed to restore vtable protection; error=%lu",
            (unsigned long)GetLastError());

    bridge_draw_vtable = (void **)real;
    bridge_traced_device = device;
#ifdef GIZMO_DRAW_TRACE_INDEXED_UP_ONLY
    Log("draw trace: patched slot %u in original vtable %p on device %p; protection restored",
        BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX, (void *)real, (void *)device);
#else
    Log("draw trace: patched slots %u-%u in original vtable %p on device %p; protection restored",
        BRIDGE_DEVICE_DRAWPRIMITIVE_INDEX, BRIDGE_DEVICE_DRAWINDEXEDPRIMITIVEUP_INDEX,
        (void *)real, (void *)device);
#ifdef GIZMO_MENU_VERTEX_TRACE
    Log("menu VB trace: CreateVertexBuffer slot %u hooked; small WRITEONLY buffer Lock/Unlock data cached",
        BRIDGE_DEVICE_CREATEVERTEXBUFFER_INDEX);
#endif
#endif
}
