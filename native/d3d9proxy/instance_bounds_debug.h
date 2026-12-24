/* Opt-in read-only renderer for the PC build's candidate EInstance AABBs. */
#ifndef GIZMO86_INSTANCE_BOUNDS_DEBUG_H
#define GIZMO86_INSTANCE_BOUNDS_DEBUG_H

#include <stddef.h>

#define BRIDGE_INSTANCE_BOUNDS_MAX_ENTITIES 4096u
#define BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT 192u
#define BRIDGE_INSTANCE_BOUNDS_VERTICES (BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT * 48u)
#define BRIDGE_INSTANCE_BOUNDS_ACTOR_VTABLE 0x0087D300u
#define BRIDGE_INSTANCE_BOUNDS_LEVEL_VTABLE_RVA 0x004A5D08u
#define BRIDGE_INSTANCE_BOUNDS_REGISTRATION_RVA 0x00226930u
#define BRIDGE_INSTANCE_BOUNDS_PLAYER_RVA 0x00517034u
#define BRIDGE_INSTANCE_BOUNDS_LIFECYCLE_RVA 0x0051062Cu
#define BRIDGE_INSTANCE_BOUNDS_WORLD_OFFSET 0x0Cu
#define BRIDGE_INSTANCE_BOUNDS_MAP_OFFSET 0x59Cu
#define BRIDGE_INSTANCE_BOUNDS_INSTANCE_OFFSET 0x3Cu

typedef struct {
    float minX, minY, minZ;
    float maxX, maxY, maxZ;
} BridgeInstanceBoundsBox;

typedef struct {
    DWORD address, id, vtable;
} BridgeInstanceBoundsRef;

typedef struct {
    float x, y, z;
    D3DCOLOR color;
} BridgeInstanceBoundsVertex;

static IDirect3DDevice9 *bridge_instance_bounds_device;
static IDirect3DStateBlock9 *bridge_instance_bounds_state;
static D3DMATRIX bridge_instance_bounds_view;
static D3DMATRIX bridge_instance_bounds_projection;
static D3DVIEWPORT9 bridge_instance_bounds_viewport;
static BOOL bridge_instance_bounds_camera_ready;
static LONG bridge_instance_bounds_draw_logs;
static volatile LONG bridge_instance_bounds_enabled;
static LONG bridge_instance_bounds_generation;
static BOOL bridge_instance_bounds_worker_ready;
static SRWLOCK bridge_instance_bounds_lock = SRWLOCK_INIT;
static BridgeInstanceBoundsRef bridge_instance_bounds_refs[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
static BridgeInstanceBoundsBox bridge_instance_static_boxes[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
static UINT bridge_instance_static_count;
static DWORD bridge_instance_bounds_world;
static UINT bridge_instance_bounds_box_count;
static DWORD bridge_instance_bounds_level_crc;
static volatile LONG bridge_instance_bounds_snapshot_logged;
static BridgeInstanceBoundsVertex bridge_instance_bounds_vertices[BRIDGE_INSTANCE_BOUNDS_VERTICES];

static BOOL BridgeInstanceBoundsRead(const void *address, void *buffer, SIZE_T length) {
    SIZE_T read = 0;
    return address && buffer && length &&
        ReadProcessMemory(GetCurrentProcess(), address, buffer, length, &read) && read == length;
}

static BOOL BridgeInstanceBoundsPointer(DWORD value) {
    return value >= 0x10000u && value <= 0x7FFEF000u;
}

static BOOL BridgeInstanceBoundsFloat(float value) {
    return isfinite(value) && fabsf(value) <= 100000.0f;
}

static BOOL BridgeInstanceBoundsMatrixFinite(const D3DMATRIX *matrix) {
    const float *values = (const float *)matrix;
    if (!matrix) return FALSE;
    for (UINT i = 0; i < 16; ++i)
        if (!isfinite(values[i]) || fabsf(values[i]) > 1000000.0f) return FALSE;
    return TRUE;
}

static BOOL BridgeInstanceBoundsViewPlausible(const D3DMATRIX *matrix) {
    if (!BridgeInstanceBoundsMatrixFinite(matrix) || fabsf(matrix->_44 - 1.0f) > 0.05f) return FALSE;
    float lengths[3] = {
        sqrtf(matrix->_11 * matrix->_11 + matrix->_12 * matrix->_12 + matrix->_13 * matrix->_13),
        sqrtf(matrix->_21 * matrix->_21 + matrix->_22 * matrix->_22 + matrix->_23 * matrix->_23),
        sqrtf(matrix->_31 * matrix->_31 + matrix->_32 * matrix->_32 + matrix->_33 * matrix->_33)
    };
    for (UINT i = 0; i < 3; ++i)
        if (!isfinite(lengths[i]) || lengths[i] < 0.5f || lengths[i] > 1.5f) return FALSE;
    return TRUE;
}

static BOOL BridgeInstanceBoundsProjectionPlausible(const D3DMATRIX *matrix) {
    return BridgeInstanceBoundsMatrixFinite(matrix) && fabsf(matrix->_44) < 0.05f &&
        fabsf(matrix->_34) > 0.05f;
}

/* Render-only portal definitions supplied by the desktop through a PID-scoped
 * shared view. The sequence and heartbeat keep stale or torn data invisible. */
#define GZ_PORTAL_VISUAL_MAGIC 0x475A5056L
#define GZ_PORTAL_VISUAL_LIMIT 16
typedef struct { DWORD level; float x, y, z, radius; } BridgePortalVisualRow;
typedef struct {
    volatile LONG magic, sequence, heartbeat, count;
    BridgePortalVisualRow rows[GZ_PORTAL_VISUAL_LIMIT];
} BridgePortalVisualControl;
static BridgePortalVisualControl *bridge_portal_visual;
static HANDLE bridge_portal_visual_map;
static BridgePortalVisualRow bridge_portal_rows[GZ_PORTAL_VISUAL_LIMIT];
static UINT bridge_portal_count;
static BOOL bridge_portal_renderer_attempted;
static LONG bridge_portal_draw_logs;

static void BridgePortalVisualStart(void) {
    if (bridge_portal_visual || !BridgeFingerprint()) return;
    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-PortalVisual-v1-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0,
                                    sizeof(BridgePortalVisualControl), name);
    if (!map) return;
    if (GetLastError() == ERROR_ALREADY_EXISTS) { CloseHandle(map); return; }
    BridgePortalVisualControl *control = MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*control));
    if (!control) { CloseHandle(map); return; }
    bridge_portal_visual_map = map;
    bridge_portal_visual = control;
    InterlockedExchange(&control->magic, GZ_PORTAL_VISUAL_MAGIC);
}

static void BridgePortalVisualRead(void) {
    bridge_portal_count = 0;
    BridgePortalVisualControl *control = bridge_portal_visual;
    if (!control) return;
    LONG seq = InterlockedCompareExchange(&control->sequence, 0, 0);
    if (!seq || (seq & 1)) return;
    LONG count = control->count;
    DWORD heartbeat = (DWORD)control->heartbeat;
    if (count <= 0 || count > GZ_PORTAL_VISUAL_LIMIT || GetTickCount() - heartbeat > 2000) return;
    memcpy(bridge_portal_rows, control->rows, (size_t)count * sizeof(BridgePortalVisualRow));
    if (seq != InterlockedCompareExchange(&control->sequence, 0, 0)) return;
    for (LONG i = 0; i < count; ++i) {
        BridgePortalVisualRow *r = &bridge_portal_rows[i];
        if (!r->level || !BridgeInstanceBoundsFloat(r->x) || !BridgeInstanceBoundsFloat(r->y) ||
            !BridgeInstanceBoundsFloat(r->z) || !isfinite(r->radius) || r->radius <= 0 || r->radius > 100)
            return;
    }
    bridge_portal_count = (UINT)count;
}

static BOOL BridgeInstanceBoundsNeedsCamera(void) {
    return InterlockedCompareExchange(&bridge_instance_bounds_enabled, 0, 0) != 0 || bridge_portal_count != 0;
}

static void BridgeInstanceBoundsCaptureCamera(IDirect3DDevice9 *device, const void *view,
        const void *projection, const D3DVIEWPORT9 *viewport) {
    if (device != bridge_instance_bounds_device || !BridgeInstanceBoundsNeedsCamera() ||
        !BridgeRange(view, sizeof(D3DMATRIX), FALSE)) return;
    D3DMATRIX v, p;
    memcpy(&v, view, sizeof(v));
    memcpy(&p, projection, sizeof(p));
    if (!BridgeInstanceBoundsViewPlausible(&v) ||
        !BridgeInstanceBoundsProjectionPlausible(&p)) return;
    bridge_instance_bounds_view = v;
    bridge_instance_bounds_projection = p;
    bridge_instance_bounds_viewport = *viewport;
    bridge_instance_bounds_camera_ready = TRUE;
}

static BOOL BridgeInstanceBoundsProfileValid(BYTE *base) {
    BYTE actual[57];
    if ((uintptr_t)base != 0x400000u || !BridgeFingerprint() ||
        !BridgeInstanceBoundsRead(base + BRIDGE_INSTANCE_BOUNDS_REGISTRATION_RVA,
            actual, sizeof(actual))) return FALSE;
    /* Exact signature shared with the read-only entity-index reader. */
    static const BYTE expected[57] = {
        0x55,0x8B,0xEC,0x83,0xEC,0x08,0x89,0x4D,0xF8,0x8B,0x45,0x08,0x83,0x78,0x04,0x00,
        0x74,0x21,0x8B,0x4D,0x08,0x8B,0x51,0x04,0x89,0x55,0xFC,0x6A,0x01,0x8B,0x45,0x08,
        0x50,0x8B,0x4D,0xFC,0x51,0x8B,0x4D,0xF8,0x81,0xC1,0x9C,0x05,0x00,0x00,0xE8,0x8D,
        0x30,0x0D,0x00,0x8B,0xE5,0x5D,0xC2,0x04,0x00
    };
    return memcmp(actual, expected, sizeof(expected)) == 0;
}

static BOOL BridgeInstanceBoundsValid(const BridgeInstanceBoundsBox *b) {
    return BridgeInstanceBoundsFloat(b->minX) && BridgeInstanceBoundsFloat(b->minY) &&
        BridgeInstanceBoundsFloat(b->minZ) && BridgeInstanceBoundsFloat(b->maxX) &&
        BridgeInstanceBoundsFloat(b->maxY) && BridgeInstanceBoundsFloat(b->maxZ) &&
        b->minX <= b->maxX && b->minY <= b->maxY && b->minZ <= b->maxZ &&
        (b->minX < b->maxX || b->minY < b->maxY || b->minZ < b->maxZ);
}

/* Walk the level tree on the worker, independently of the registered-entity map.
 * Only verified static-submodel leaves use the EInstance bounds layout. */
static UINT BridgeInstanceBoundsStatic(DWORD world, BridgeInstanceBoundsBox *boxes, const float *center) {
    DWORD header[2], after[2];
    if (!BridgeInstanceBoundsRead((BYTE *)(uintptr_t)world + 0x38, header, sizeof(header)) ||
        !BridgeInstanceBoundsPointer(header[0]) || !header[1] || header[1] > 128) return 0;
    UINT count = 0, visited = 0;
    float scores[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
    for (DWORD tree = 0; tree < header[1] && visited < 8192; tree++) {
        DWORD stack[128], roots[2];
        if (!BridgeInstanceBoundsRead((BYTE *)(uintptr_t)header[0] + tree * 0x3c,
            roots, sizeof(roots))) continue;
        UINT pending = 0;
        /* Level loading uses the first tree pointer; restart also rebuilds the
         * instance tree at +4. Static leaves can be in the former. */
        if (roots[1] && roots[1] != roots[0]) stack[pending++] = roots[1];
        if (roots[0]) stack[pending++] = roots[0];
        while (pending && visited++ < 8192) {
            DWORD node = stack[--pending], type;
            if (!BridgeInstanceBoundsPointer(node) ||
                !BridgeInstanceBoundsRead((void *)(uintptr_t)node, &type, sizeof(type))) continue;
            if (type == 0x8B0FD4u) {
                DWORD children[2];
                if (pending <= 126 && BridgeInstanceBoundsRead((BYTE *)(uintptr_t)node + 0x24,
                        children, sizeof(children))) {
                    if (children[0] && children[0] != node) stack[pending++] = children[0];
                    if (children[1] && children[1] != node) stack[pending++] = children[1];
                }
            } else if (type == 0x8B01A0u) {
                BridgeInstanceBoundsBox box;
                if (!BridgeInstanceBoundsRead((BYTE *)(uintptr_t)node + BRIDGE_INSTANCE_BOUNDS_INSTANCE_OFFSET,
                        &box, sizeof(box)) || !BridgeInstanceBoundsValid(&box)) continue;
                float x = fmaxf(0, fmaxf(box.minX - center[0], center[0] - box.maxX));
                float y = fmaxf(0, fmaxf(box.minY - center[1], center[1] - box.maxY));
                float z = fmaxf(0, fmaxf(box.minZ - center[2], center[2] - box.maxZ));
                float score = x*x + y*y + z*z;
                UINT target = count;
                if (count == BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT) {
                    target = 0;
                    for (UINT i = 1; i < count; i++) if (scores[i] > scores[target]) target = i;
                    if (score >= scores[target]) continue;
                }
                BOOL duplicate = FALSE;
                for (UINT i = 0; i < count; i++)
                    if (!memcmp(&boxes[i], &box, sizeof(box))) { duplicate = TRUE; break; }
                if (duplicate) continue;
                boxes[target] = box;
                scores[target] = score;
                if (target == count) count++;
            }
        }
    }
    return BridgeInstanceBoundsRead((BYTE *)(uintptr_t)world + 0x38, after, sizeof(after)) &&
        !memcmp(header, after, sizeof(header)) ? count : 0;
}

static BOOL BridgeInstanceBoundsReadSnapshot(BridgeInstanceBoundsRef *refs, UINT *boxCount,
        BridgeInstanceBoundsBox *staticBoxes, UINT *staticCount, DWORD *world,
        DWORD *levelCrc, BOOL *truncated) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    DWORD lifecycle[2], actorAddress, initialActorAddress, actorHeader[4], worldAddress, initialWorldAddress, worldVtable, crc, initialCrc;
    DWORD mapHeader[5], mapAfter[5], node, count;
    UINT collected = 0;
    BOOL wasTruncated = FALSE;
    if (!refs || !boxCount || !levelCrc || !truncated || !base || (uintptr_t)base != 0x400000u ||
        !BridgeInstanceBoundsRead(base + BRIDGE_INSTANCE_BOUNDS_LIFECYCLE_RVA, lifecycle, sizeof(lifecycle)) ||
        lifecycle[0] != 0x2Cu || lifecycle[1] != 0x2Cu ||
        !BridgeInstanceBoundsRead(base + BRIDGE_INSTANCE_BOUNDS_PLAYER_RVA, &actorAddress, sizeof(actorAddress)) ||
        !BridgeInstanceBoundsPointer(actorAddress) ||
        !BridgeInstanceBoundsRead((void *)(uintptr_t)actorAddress, actorHeader, sizeof(actorHeader)) ||
        actorHeader[0] != BRIDGE_INSTANCE_BOUNDS_ACTOR_VTABLE) return FALSE;
    initialActorAddress = actorAddress;
    worldAddress = actorHeader[BRIDGE_INSTANCE_BOUNDS_WORLD_OFFSET / sizeof(DWORD)];
    if (!BridgeInstanceBoundsPointer(worldAddress) ||
        !BridgeInstanceBoundsRead((void *)(uintptr_t)worldAddress, &worldVtable, sizeof(worldVtable)) ||
        worldVtable != (DWORD)(uintptr_t)(base + BRIDGE_INSTANCE_BOUNDS_LEVEL_VTABLE_RVA) ||
        !BridgeInstanceBoundsRead((BYTE *)(uintptr_t)worldAddress + 0x0Cu, &crc, sizeof(crc)) || !crc ||
        !BridgeInstanceBoundsRead((BYTE *)(uintptr_t)worldAddress + BRIDGE_INSTANCE_BOUNDS_MAP_OFFSET,
            mapHeader, sizeof(mapHeader))) return FALSE;
    initialWorldAddress = worldAddress;
    initialCrc = crc;
    node = mapHeader[1];
    count = mapHeader[4];
    if (count > BRIDGE_INSTANCE_BOUNDS_MAX_ENTITIES || (!count && node)) return FALSE;

    for (DWORD index = 0; index < count; ++index) {
        DWORD entry[5], id, instanceAddress;
        if (!BridgeInstanceBoundsPointer(node) ||
            !BridgeInstanceBoundsRead((void *)(uintptr_t)node, entry, sizeof(entry))) return FALSE;
        id = entry[3];
        instanceAddress = entry[4];
        if (!id) return FALSE;
        if (instanceAddress) {
            BYTE instance[BRIDGE_INSTANCE_BOUNDS_INSTANCE_OFFSET + sizeof(BridgeInstanceBoundsBox)];
            DWORD *identity = (DWORD *)(void *)instance;
            if (!BridgeInstanceBoundsPointer(instanceAddress) ||
                !BridgeInstanceBoundsRead((void *)(uintptr_t)instanceAddress, instance, sizeof(instance)) ||
                identity[1] != id || identity[3] != worldAddress)
                return FALSE;
            if (identity[0] != 0x8B01A0u) {
                if (collected < BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT)
                    refs[collected++] = (BridgeInstanceBoundsRef){instanceAddress, id, identity[0]};
                else wasTruncated = TRUE;
            }
        }
        node = entry[0];
    }
    float center[3];
    *staticCount = BridgeInstanceBoundsRead((BYTE *)(uintptr_t)initialActorAddress + 0x320, center, sizeof(center)) &&
        BridgeInstanceBoundsFloat(center[0]) && BridgeInstanceBoundsFloat(center[1]) &&
        BridgeInstanceBoundsFloat(center[2]) ? BridgeInstanceBoundsStatic(initialWorldAddress, staticBoxes, center) : 0;
    if (node || !BridgeInstanceBoundsRead((BYTE *)(uintptr_t)worldAddress + BRIDGE_INSTANCE_BOUNDS_MAP_OFFSET,
            mapAfter, sizeof(mapAfter)) || memcmp(mapHeader, mapAfter, sizeof(mapHeader)) != 0 ||
        !BridgeInstanceBoundsRead(base + BRIDGE_INSTANCE_BOUNDS_LIFECYCLE_RVA, lifecycle, sizeof(lifecycle)) ||
        lifecycle[0] != 0x2Cu || lifecycle[1] != 0x2Cu ||
        !BridgeInstanceBoundsRead(base + BRIDGE_INSTANCE_BOUNDS_PLAYER_RVA, &actorAddress, sizeof(actorAddress)) ||
        actorAddress != initialActorAddress ||
        !BridgeInstanceBoundsRead((BYTE *)(uintptr_t)actorAddress + BRIDGE_INSTANCE_BOUNDS_WORLD_OFFSET,
            &worldAddress, sizeof(worldAddress)) || worldAddress != initialWorldAddress ||
        !BridgeInstanceBoundsRead((BYTE *)(uintptr_t)worldAddress + 0x0Cu, &crc, sizeof(crc)) || crc != initialCrc) {
        return FALSE;
    }
    *boxCount = collected;
    *levelCrc = crc;
    *world = worldAddress;
    *truncated = wasTruncated;
    return TRUE;
}

static DWORD WINAPI BridgeInstanceBoundsSnapshotThread(void *unused) {
    (void)unused;
    HANDLE process = GetCurrentProcess();
    DWORD lastCrc = 0;
    while (WaitForSingleObject(process, 500) == WAIT_TIMEOUT) {
        AcquireSRWLockShared(&bridge_instance_bounds_lock);
        BOOL enabled = InterlockedCompareExchange(&bridge_instance_bounds_enabled, 0, 0) != 0;
        LONG generation = bridge_instance_bounds_generation;
        ReleaseSRWLockShared(&bridge_instance_bounds_lock);
        if (!enabled) continue;
        BridgeInstanceBoundsRef fresh[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
        BridgeInstanceBoundsBox staticBoxes[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
        UINT count = 0, staticCount = 0;
        DWORD crc = 0, world = 0;
        BOOL truncated = FALSE;
        BOOL valid = BridgeInstanceBoundsReadSnapshot(fresh, &count, staticBoxes, &staticCount, &world, &crc, &truncated);
        AcquireSRWLockExclusive(&bridge_instance_bounds_lock);
        if (generation != bridge_instance_bounds_generation) {
            ReleaseSRWLockExclusive(&bridge_instance_bounds_lock);
            continue;
        }
        bridge_instance_bounds_box_count = valid ? count : 0;
        bridge_instance_bounds_level_crc = valid ? crc : 0;
        bridge_instance_bounds_world = valid ? world : 0;
        bridge_instance_static_count = valid ? staticCount : 0;
        if (valid && count) memcpy(bridge_instance_bounds_refs, fresh, count * sizeof(fresh[0]));
        if (valid && staticCount) memcpy(bridge_instance_static_boxes, staticBoxes, staticCount * sizeof(staticBoxes[0]));
        ReleaseSRWLockExclusive(&bridge_instance_bounds_lock);
        if (valid && (crc != lastCrc || InterlockedCompareExchange(&bridge_instance_bounds_snapshot_logged, 1, 0) == 0)) {
            Log("instance bounds: read-only snapshot level=0x%08lx entities=%u static=%u%s; provisional AABBs",
                (unsigned long)crc, (unsigned)count, (unsigned)staticCount, truncated ? " (draw cap reached)" : "");
            lastCrc = crc;
        }
    }
    return 0;
}

static void BridgeInstanceBoundsAddLine(UINT *vertexCount, float x1, float y1, float z1,
        float x2, float y2, float z2, D3DCOLOR color) {
    if (!vertexCount || *vertexCount + 2 > BRIDGE_INSTANCE_BOUNDS_VERTICES) return;
    BridgeInstanceBoundsVertex *v = &bridge_instance_bounds_vertices[*vertexCount];
    v[0].x = x1; v[0].y = y1; v[0].z = z1; v[0].color = color;
    v[1].x = x2; v[1].y = y2; v[1].z = z2; v[1].color = color;
    *vertexCount += 2;
}

static void BridgeInstanceBoundsDrawBox(UINT *vertexCount, const BridgeInstanceBoundsBox *box, D3DCOLOR color) {
    float x[2] = { box->minX, box->maxX }, y[2] = { box->minY, box->maxY }, z[2] = { box->minZ, box->maxZ };
    static const BYTE edges[12][2] = {
        {0,1},{2,3},{4,5},{6,7}, {0,2},{1,3},{4,6},{5,7}, {0,4},{1,5},{2,6},{3,7}
    };
    for (UINT i = 0; i < 12; ++i) {
        BYTE a = edges[i][0], b = edges[i][1];
        BridgeInstanceBoundsAddLine(vertexCount, x[a & 1], y[(a >> 1) & 1], z[(a >> 2) & 1],
            x[b & 1], y[(b >> 1) & 1], z[(b >> 2) & 1], color);
    }
}

static void BridgePortalVisualLines(UINT *count) {
    DWORD world, crc;
    if (!bridge_portal_count || !BridgeFreeCameraReadLevel(&world, &crc)) return;
    const BYTE *owner = (const BYTE *)(uintptr_t)0x917028;
    const BYTE *committedWorld = NULL;
    if (!BridgeRange(owner, 0x64, FALSE) || owner[0x5c] != 0 ||
        BridgeTimingReadWorld(owner, &committedWorld) != crc ||
        (DWORD)(uintptr_t)committedWorld != world) return;
    const D3DCOLOR color = D3DCOLOR_ARGB(245, 87, 231, 255);
    const D3DCOLOR core = D3DCOLOR_ARGB(245, 239, 250, 255);
    const UINT segments = 32;
    for (UINT index = 0; index < bridge_portal_count; ++index) {
        const BridgePortalVisualRow *r = &bridge_portal_rows[index];
        if (r->level != crc) continue;
        for (UINT i = 0; i < segments; ++i) {
            float a = 6.28318530718f * (float)i / segments;
            float b = 6.28318530718f * (float)(i + 1) / segments;
            float ca = cosf(a) * r->radius, sa = sinf(a) * r->radius;
            float cb = cosf(b) * r->radius, sb = sinf(b) * r->radius;
            BridgeInstanceBoundsAddLine(count, r->x+ca,r->y+sa,r->z, r->x+cb,r->y+sb,r->z,color);
            BridgeInstanceBoundsAddLine(count, r->x+ca,r->y,r->z+sa, r->x+cb,r->y,r->z+sb,color);
            BridgeInstanceBoundsAddLine(count, r->x,r->y+ca,r->z+sa, r->x,r->y+cb,r->z+sb,color);
        }
        /* Central beacon remains visible even when the lower sphere is below ground. */
        BridgeInstanceBoundsAddLine(count,r->x,r->y,r->z,r->x,r->y,r->z+r->radius*1.5f,core);
    }
}

static void BridgeInstanceBoundsDraw(IDirect3DDevice9 *device) {
    UINT vertexCount = 0;
    IDirect3DStateBlock9 *state = bridge_instance_bounds_state;
    if (!device || device != bridge_instance_bounds_device || !state ||
        !bridge_instance_bounds_camera_ready) return;
    bridge_instance_bounds_camera_ready = FALSE;
    D3DVIEWPORT9 previousViewport;
    if (FAILED(IDirect3DDevice9_GetViewport(device, &previousViewport)) ||
        FAILED(IDirect3DStateBlock9_Capture(state))) return;

    BridgePortalVisualLines(&vertexCount);
    UINT portalVertices = vertexCount;
    AcquireSRWLockShared(&bridge_instance_bounds_lock);
    UINT boxCount = bridge_instance_bounds_box_count;
    DWORD world = bridge_instance_bounds_world, crc = bridge_instance_bounds_level_crc;
    BridgeInstanceBoundsRef refs[BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT];
    if (boxCount) memcpy(refs, bridge_instance_bounds_refs, boxCount * sizeof(refs[0]));
    DWORD liveWorld, liveCrc;
    BOOL sameLevel = world && BridgeFreeCameraReadLevel(&liveWorld, &liveCrc) &&
        liveWorld == world && liveCrc == crc;
    if (sameLevel)
        for (UINT i = 0; i < bridge_instance_static_count; i++)
            BridgeInstanceBoundsDrawBox(&vertexCount, &bridge_instance_static_boxes[i], D3DCOLOR_ARGB(210, 255, 177, 55));
    ReleaseSRWLockShared(&bridge_instance_bounds_lock);
    for (UINT i = 0; sameLevel && i < boxCount; i++) {
        struct {
            DWORD vtable, id, pad, world;
            BYTE reserved[BRIDGE_INSTANCE_BOUNDS_INSTANCE_OFFSET - 16];
            BridgeInstanceBoundsBox box;
        } instance;
        if (BridgeInstanceBoundsRead((void *)(uintptr_t)refs[i].address, &instance, sizeof(instance)) &&
            instance.vtable == refs[i].vtable && instance.id == refs[i].id && instance.world == world &&
            BridgeInstanceBoundsValid(&instance.box))
            BridgeInstanceBoundsDrawBox(&vertexCount, &instance.box, D3DCOLOR_ARGB(220, 255, 48, 48));
    }
    if (!vertexCount) {
        IDirect3DStateBlock9_Apply(state);
        return;
    }

    IDirect3DDevice9_SetViewport(device, &bridge_instance_bounds_viewport);
    D3DMATRIX identity;
    memset(&identity, 0, sizeof(identity));
    identity._11 = identity._22 = identity._33 = identity._44 = 1.0f;
    IDirect3DDevice9_SetVertexShader(device, NULL);
    IDirect3DDevice9_SetPixelShader(device, NULL);
    IDirect3DDevice9_SetTexture(device, 0, NULL);
    IDirect3DDevice9_SetFVF(device, D3DFVF_XYZ | D3DFVF_DIFFUSE);
    IDirect3DDevice9_SetTransform(device, D3DTS_WORLD, &identity);
    IDirect3DDevice9_SetTransform(device, D3DTS_VIEW, &bridge_instance_bounds_view);
    IDirect3DDevice9_SetTransform(device, D3DTS_PROJECTION, &bridge_instance_bounds_projection);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZENABLE, D3DZB_TRUE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZFUNC, D3DCMP_LESSEQUAL);
    /* Keep overlapping outlines visible without drawing through nearer geometry. */
    float bias = -0.00001f;
    DWORD biasBits;
    memcpy(&biasBits, &bias, sizeof(biasBits));
    IDirect3DDevice9_SetRenderState(device, D3DRS_DEPTHBIAS, biasBits);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SLOPESCALEDEPTHBIAS, 0);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHATESTENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SCISSORTESTENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_COLORWRITEENABLE, 0xF);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLOROP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_COLORARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAOP, D3DTOP_SELECTARG1);
    IDirect3DDevice9_SetTextureStageState(device, 0, D3DTSS_ALPHAARG1, D3DTA_DIFFUSE);
    IDirect3DDevice9_SetTextureStageState(device, 1, D3DTSS_COLOROP, D3DTOP_DISABLE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZWRITEENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_LIGHTING, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_FOGENABLE, FALSE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, TRUE);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SRCBLEND, D3DBLEND_SRCALPHA);
    IDirect3DDevice9_SetRenderState(device, D3DRS_DESTBLEND, D3DBLEND_INVSRCALPHA);
    IDirect3DDevice9_SetRenderState(device, D3DRS_CULLMODE, D3DCULL_NONE);
    HRESULT draw = IDirect3DDevice9_DrawPrimitiveUP(device, D3DPT_LINELIST, vertexCount / 2,
        bridge_instance_bounds_vertices, sizeof(BridgeInstanceBoundsVertex));
    IDirect3DStateBlock9_Apply(state);
    IDirect3DDevice9_SetViewport(device, &previousViewport);
    if (portalVertices && bridge_portal_draw_logs++ < 6)
        Log("portal visual: submitted %u world-space lines, hr=0x%08lx", portalVertices / 2, (unsigned long)draw);
    if (vertexCount > portalVertices && bridge_instance_bounds_draw_logs++ < 6)
        Log("instance bounds: submitted %u lines using engine world camera, hr=0x%08lx",
            vertexCount / 2, (unsigned long)draw);
}

static void BridgeInstallInstanceBoundsDebug(IDirect3DDevice9 *device) {
    if (!device) return;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (!BridgeInstanceBoundsProfileValid(base)) {
        Log("instance bounds: skipped; executable fingerprint or entity-registration signature did not match");
        return;
    }
    if (bridge_instance_bounds_device == device && bridge_instance_bounds_state)
        return;
    IDirect3DStateBlock9 *state = NULL;
    if (!bridge_world_matrix || FAILED(IDirect3DDevice9_CreateStateBlock(device, D3DSBT_ALL, &state))) {
        Log("instance bounds: engine world camera or D3D9 state block unavailable");
        return;
    }
    if (bridge_instance_bounds_state) IDirect3DStateBlock9_Release(bridge_instance_bounds_state);
    bridge_instance_bounds_state = state;
    bridge_instance_bounds_device = device;
    if (bridge_instance_bounds_worker_ready) return;
    HANDLE thread = CreateThread(NULL, 0, BridgeInstanceBoundsSnapshotThread, NULL, 0, NULL);
    if (thread) {
        bridge_instance_bounds_worker_ready = TRUE;
        CloseHandle(thread);
    }
    else {
        Log("instance bounds: snapshot observer could not start (error=%lu)", (unsigned long)GetLastError());
    }
    Log("instance bounds: engine world camera selected; capped at %u boxes",
        (unsigned)BRIDGE_INSTANCE_BOUNDS_DRAW_LIMIT);
}

static void BridgePortalVisualPump(IDirect3DDevice9 *device) {
    BridgePortalVisualRead();
    if (bridge_portal_count && bridge_instance_bounds_device != device && !bridge_portal_renderer_attempted) {
        bridge_portal_renderer_attempted = TRUE;
        BridgeInstallInstanceBoundsDebug(device);
    }
    if (bridge_portal_count && bridge_instance_bounds_device != device) bridge_portal_count = 0;
}

static BOOL BridgeSetInstanceBounds(IDirect3DDevice9 *device, BOOL enabled) {
    if (enabled) {
        BridgeInstallInstanceBoundsDebug(device);
        if (bridge_instance_bounds_device != device || !bridge_instance_bounds_state ||
            !bridge_instance_bounds_worker_ready) return FALSE;

    }
    AcquireSRWLockExclusive(&bridge_instance_bounds_lock);
    bridge_instance_bounds_generation++;
    bridge_instance_bounds_camera_ready = FALSE;
    bridge_instance_bounds_draw_logs = 0;
    bridge_instance_bounds_box_count = 0;
    bridge_instance_bounds_level_crc = 0;
    bridge_instance_bounds_world = 0;
    bridge_instance_static_count = 0;
    InterlockedExchange(&bridge_instance_bounds_enabled, enabled ? 1 : 0);
    ReleaseSRWLockExclusive(&bridge_instance_bounds_lock);
    return TRUE;
}

#endif
