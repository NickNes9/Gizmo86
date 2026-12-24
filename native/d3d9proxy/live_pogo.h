/* First PC PogoStilt ride prototype. Uses Harry's ordinary jump input path
 * and a separately owned native render model. See docs/PC-POGOSTILT-RESEARCH.md. */
enum { POGO_OFF, POGO_WAITING, POGO_RIDING, POGO_ASSET_UNAVAILABLE, POGO_DISMOUNTED };
enum { POGO_MAX_TIER = 4, POGO_COMPRESSION_MS = 180, POGO_EARLY_MS = 120 };
enum {
    POGO_IDLE_LOW = 1, POGO_IDLE_HIGH, POGO_FORWARD_LOW, POGO_FORWARD_HIGH,
    POGO_FALLING, POGO_RELEASE, POGO_CLIP_COUNT
};
typedef struct {
    volatile LONG magic, request, status, tier;
    volatile LONG inventoryCommand, inventoryResult, owned, quickSlot;
} BridgePogoControl;

typedef void (__thiscall *BridgePogoActorFn)(void *);
typedef void (__thiscall *BridgePogoItemRenderFn)(void *, void *, DWORD);
typedef void *(__thiscall *BridgePogoLoadAssetFn)(void *, DWORD, void *, void *);
typedef void (__thiscall *BridgePogoSetRigFn)(void *, DWORD);
typedef void (__thiscall *BridgePogoAddAnimationFn)(void *, int, DWORD);
typedef void (__thiscall *BridgePogoBlendFn)(void *, DWORD, float);
typedef void (__thiscall *BridgePogoSeekFn)(void *, DWORD, float, BYTE);
typedef void (__thiscall *BridgePogoModelRenderFn)(void *, void *, void *, const float *, DWORD);
typedef void (__thiscall *BridgePogoPoseFn)(void *, const float *, DWORD);
typedef void (__thiscall *BridgePogoBoneMatrixFn)(void *, int, float *, BYTE);
typedef void (__thiscall *BridgePogoCameraFn)(void *, int);
typedef void (__thiscall *BridgePogoCameraTargetFn)(void *, DWORD, DWORD, DWORD);
typedef void (__thiscall *BridgePogoCameraViewFn)(float *, const float *, const float *, const float *);
typedef void (__thiscall *BridgePogoMaterialFn)(void *, void *);
typedef BYTE (__thiscall *BridgePogoLedgeFn)(void *, float);
typedef void (__thiscall *BridgePogoJumpFn)(void *, BYTE);

static BridgePogoControl *bridge_pogo;
static BOOL bridge_pogo_was_selected;
static BYTE *bridge_pogo_actor;
static BYTE *bridge_pogo_camera_manager, *bridge_pogo_camera;
static BOOL bridge_pogo_camera_height_valid;
static float bridge_pogo_camera_height, bridge_pogo_camera_target_stage;
static DWORD bridge_pogo_camera_height_tick;
static void *bridge_pogo_world, *bridge_pogo_model;
static __attribute__((aligned(16))) BYTE bridge_pogo_controller[0x70];
static __attribute__((aligned(16))) BYTE bridge_pogo_rider[0x70];
static BOOL bridge_pogo_controller_live, bridge_pogo_rider_live;
typedef struct {
    DWORD frames[POGO_CLIP_COUNT];
    DWORD activeClip;
} BridgePogoClips;
static BridgePogoClips bridge_pogo_stick_clips, bridge_pogo_rider_clips;
static BOOL bridge_pogo_airborne, bridge_pogo_has_landed, bridge_pogo_buffered, bridge_pogo_timed;
static DWORD bridge_pogo_phase_start, bridge_pogo_airtime, bridge_pogo_pressed_at;
static unsigned bridge_pogo_tier;
static unsigned bridge_pogo_cycle;
static BOOL bridge_pogo_advance_cycle;
static BOOL bridge_pogo_forward, bridge_pogo_bounce_flight, bridge_pogo_falling;
static DWORD bridge_pogo_release_start, bridge_pogo_release_ms;
static float bridge_pogo_release_offset[3];
static const float bridge_pogo_stick_lift = 0.40f;
static float bridge_pogo_rider_center_height = 2.0f;
static void BridgeInfiniteJumpObserveInput(BYTE *actor);
static void BridgeInfiniteJumpUpdate(BYTE *player, void (__thiscall *update)(void *));
static struct {
    BOOL valid, contactsReady, stockPoseReady;
    DWORD frame, clip;
    float progress;
    float riderOffset[3];
} bridge_pogo_sample;

static BOOL BridgePogoPlayerValid(const BYTE *actor) {
    if (!actor || *(BYTE *const *)(uintptr_t)0x917034 != actor ||
        *(const DWORD *)(uintptr_t)0x91062c != 0x2c || *(const DWORD *)(uintptr_t)0x910630 != 0x2c ||
        !BridgeRange(actor, 0xbbc, FALSE) || *(const DWORD *)actor != 0x87d300 ||
        *(const int *)(actor + 0x638) <= 0) return FALSE;
    const DWORD *world = *(const DWORD *const *)(actor + 0xc);
    return BridgeRange(world, 0x10, FALSE) && world[0] == 0x8a5d08 && world[3] != 0;
}

static BYTE *BridgePogoCameraManager(void) {
    BYTE *manager = *(BYTE *const *)(uintptr_t)0x90f0ac;
    if (!BridgeRange(manager, 0x6440, FALSE) || *(const DWORD *)manager != 0x873658)
        return NULL;
    BYTE *follow = *(BYTE **)(manager + 0x640c);
    BYTE *pogo = *(BYTE **)(manager + 0x6438);
    if (!BridgeRange(follow, 4, FALSE) || !BridgeRange(pogo, 4, FALSE) ||
        *(const DWORD *)pogo != 0x871840) return NULL;
    return manager;
}

static void BridgePogoStartCamera(void) {
    BYTE *manager = BridgePogoCameraManager();
    if (!manager || manager[0x5d84] ||
        *(void **)(manager + 0x5d70) != *(void **)(manager + 0x640c)) return;
    bridge_pogo_camera_manager = manager;
    bridge_pogo_camera = *(BYTE **)(manager + 0x6438);
    bridge_pogo_camera_height_valid = FALSE;
    ((BridgePogoCameraFn)(uintptr_t)0x470060)(manager, 0);
    Log("PogoStilt: selected the native follow camera");
}

static void BridgePogoStopCamera(void) {
    BYTE *manager = bridge_pogo_camera_manager;
    if (manager && bridge_pogo_actor == *(BYTE *const *)(uintptr_t)0x917034 &&
        *(const DWORD *)(uintptr_t)0x91062c == 0x2c &&
        *(const DWORD *)(uintptr_t)0x910630 == 0x2c &&
        BridgeRange(bridge_pogo_actor, 0x10, FALSE) &&
        *(void **)(bridge_pogo_actor + 0xc) == bridge_pogo_world &&
        manager == BridgePogoCameraManager() &&
        *(BYTE **)(manager + 0x6438) == bridge_pogo_camera &&
        *(BYTE **)(manager + (manager[0x5d84] ? 0x5e1c : 0x5d70)) == bridge_pogo_camera)
        ((BridgePogoCameraFn)(uintptr_t)0x470ec0)(manager, 0);
    bridge_pogo_camera_manager = bridge_pogo_camera = NULL;
    bridge_pogo_camera_height_valid = FALSE;
}

static void __fastcall BridgePogoCameraTarget(BYTE *camera, void *unused, DWORD a, DWORD b, DWORD c) {
    (void)unused;
    ((BridgePogoCameraTargetFn)(uintptr_t)0x45b060)(camera, a, b, c);
    if (camera != bridge_pogo_camera || !bridge_pogo_actor || !bridge_pogo->request ||
        *(BYTE **)(camera + 0x64c) != bridge_pogo_actor) return;

    /* Anchor the follow solver to the rider's torso rather than the
     * stock tracking point, which changes with Harry's gameplay pose. */
    float *height = (float *)(camera + 0x194);
    float target = *(const float *)(bridge_pogo_actor + 0x198) + bridge_pogo_rider_center_height;
    if (!isfinite(target)) {
        bridge_pogo_camera_height_valid = FALSE;
        return;
    }
    DWORD now = GetTickCount();
    DWORD elapsed = now - bridge_pogo_camera_height_tick;
    bridge_pogo_camera_height_tick = now;
    if (!bridge_pogo_camera_height_valid || elapsed > 250 ||
        fabsf(target - bridge_pogo_camera_height) > 12.0f) {
        bridge_pogo_camera_height = bridge_pogo_camera_target_stage = target;
        bridge_pogo_camera_height_valid = TRUE;
    } else {
        float dt = (float)elapsed;
        float weight = dt / (65.0f + dt);
        bridge_pogo_camera_target_stage += (target - bridge_pogo_camera_target_stage) * weight;
        bridge_pogo_camera_height += (bridge_pogo_camera_target_stage - bridge_pogo_camera_height) * weight;
    }
    *height = bridge_pogo_camera_height;
}

static void __fastcall BridgePogoCameraView(float *matrix, void *unused, const float *eye,
                                           float *aim, const float *up) {
    (void)unused;
    BYTE *camera = (BYTE *)matrix - 0xe0;
    /* Keep the stock eye and horizontal look-ahead. Apply the torso center
     * after the follow solver has selected the final eye and look point. */
    if (camera == bridge_pogo_camera && bridge_pogo_actor && bridge_pogo->request &&
        bridge_pogo_camera_height_valid) {
        aim[2] = bridge_pogo_camera_height;
        *(float *)(camera + 0xc8) = aim[2];
    }
    ((BridgePogoCameraViewFn)(uintptr_t)0x6ee560)(matrix, eye, aim, up);
}

static void BridgePogoRelease(void) {
    BridgePogoStopCamera();
    bridge_pogo_actor = NULL;
    bridge_pogo_world = NULL;
    bridge_pogo_release_start = 0;
    bridge_pogo_release_ms = 0;
    bridge_pogo_forward = bridge_pogo_bounce_flight = bridge_pogo_falling = FALSE;
    bridge_pogo_airborne = bridge_pogo_has_landed = bridge_pogo_buffered = bridge_pogo_timed = FALSE;
    bridge_pogo_tier = 0;
    bridge_pogo_cycle = 0;
    bridge_pogo_advance_cycle = FALSE;
    bridge_pogo_phase_start = bridge_pogo_airtime = bridge_pogo_pressed_at = 0;
    bridge_pogo_sample.valid = FALSE;
    bridge_pogo_rider_center_height = 2.0f;
    ZeroMemory(bridge_pogo_sample.riderOffset, sizeof(bridge_pogo_sample.riderOffset));
    ZeroMemory(bridge_pogo_release_offset, sizeof(bridge_pogo_release_offset));
    bridge_pogo_stick_clips = (BridgePogoClips){0};
    bridge_pogo_rider_clips = (BridgePogoClips){0};
    if (bridge_pogo_rider_live) {
        ((BridgePogoActorFn)(uintptr_t)0x618480)(bridge_pogo_rider);
        bridge_pogo_rider_live = FALSE;
    }
    if (bridge_pogo_controller_live) {
        ((BridgePogoActorFn)(uintptr_t)0x618480)(bridge_pogo_controller);
        bridge_pogo_controller_live = FALSE;
    }
    if (bridge_pogo_model) {
        ((BridgePogoActorFn)(uintptr_t)0x6180b0)(bridge_pogo_model);
        bridge_pogo_model = NULL;
    }
}

static DWORD BridgePogoAddClip(void *controller, DWORD index, DWORD clipKey, DWORD minimum, DWORD maximum) {
    BridgePogoLoadAssetFn load = (BridgePogoLoadAssetFn)(uintptr_t)0x621120;
    DWORD *clip = (DWORD *)load((void *)(uintptr_t)0x91ebf8, clipKey, NULL, NULL);
    DWORD frames = 0;
    if (BridgeRange(clip, 0x18, FALSE) && clip[0] == 0x8ae110 && clip[3] == clipKey &&
        clip[5] >= minimum && clip[5] <= maximum) {
        frames = clip[5];
        ((BridgePogoAddAnimationFn)(uintptr_t)0x61cad0)(controller, index, clipKey);
        ((BridgePogoBlendFn)(uintptr_t)0x61cec0)(controller, index, 0.0f);
    }
    if (clip) ((BridgePogoActorFn)(uintptr_t)0x6180b0)(clip);
    return frames;
}

static BridgePogoClips BridgePogoLoadClips(void *controller, BOOL rider) {
    BridgePogoClips clips = {0};
    static const struct { DWORD rider, stick, minimum, maximum; } assets[POGO_CLIP_COUNT] = {
        [POGO_IDLE_LOW] = {0x98a5fac7, 0xaabad4ab, 113, 113},
        [POGO_IDLE_HIGH] = {0x6eb02d72, 0x2a861f2f, 193, 193},
        [POGO_FORWARD_LOW] = {0x544c3714, 0x938e01bb, 113, 1800},
        [POGO_FORWARD_HIGH] = {0x71a647d1, 0x37083b9e, 193, 1800},
        [POGO_FALLING] = {0x414fb7d9, 0x735099b5, 2, 1800},
        [POGO_RELEASE] = {0x2b365e10, 0x1929707c, 2, 1800}
    };
    for (DWORD slot = POGO_IDLE_LOW; slot < POGO_CLIP_COUNT; ++slot) {
        clips.frames[slot] = BridgePogoAddClip(controller, slot,
            rider ? assets[slot].rider : assets[slot].stick, assets[slot].minimum, assets[slot].maximum);
        if (slot <= POGO_IDLE_HIGH && !clips.frames[slot]) break;
    }
    return clips;
}

static BOOL BridgePogoHasPair(DWORD clip) {
    DWORD rider = bridge_pogo_rider_clips.frames[clip];
    DWORD stick = bridge_pogo_stick_clips.frames[clip];
    /* The shared bounce clock uses the authored 113/193-frame cycles.
     * A forward pair with different lengths cannot share that phase safely. */
    if (clip == POGO_FORWARD_LOW) return rider == 113 && stick == 113;
    if (clip == POGO_FORWARD_HIGH) return rider == 193 && stick == 193;
    return rider != 0 && stick != 0;
}

static BOOL BridgePogoIsHarryModel(const DWORD *model) {
    return BridgeRange(model, 0x10, FALSE) && model[0] == 0x8a5b4c && model[3] == 0xc9252a08;
}

static void BridgePogoLoadRider(const BYTE *actor) {
    const DWORD *rig = *(const DWORD *const *)(actor + 0xcc);
    const DWORD rigKey = 0x780bf795;
    /* The authored rider clip has 76 channels and matches the stock Harry model. */
    if (!BridgePogoIsHarryModel(*(const DWORD *const *)(actor + 0x1b4)) ||
        !BridgeRange(rig, 0x1c, FALSE) || rig[0] != 0x8a6258 || rig[3] != rigKey || rig[6] != 76) return;

    memset(bridge_pogo_rider, 0, sizeof(bridge_pogo_rider));
    ((BridgePogoActorFn)(uintptr_t)0x618360)(bridge_pogo_rider);
    ((BridgePogoSetRigFn)(uintptr_t)0x618620)(bridge_pogo_rider, rigKey);
    if (*(void **)(bridge_pogo_rider + 0x18) == rig)
        bridge_pogo_rider_clips = BridgePogoLoadClips(bridge_pogo_rider, TRUE);
    if (bridge_pogo_rider_clips.frames[POGO_IDLE_LOW]) {
        bridge_pogo_rider_live = TRUE;
        Log("PogoStilt: original Harry riding pose enabled");
    } else {
        ((BridgePogoActorFn)(uintptr_t)0x618480)(bridge_pogo_rider);
    }
}

static BOOL BridgePogoLoad(void) {
    const DWORD key = 0x658969a8;
    BridgePogoLoadAssetFn load = (BridgePogoLoadAssetFn)(uintptr_t)0x621120;
    BridgePogoActorFn release = (BridgePogoActorFn)(uintptr_t)0x6180b0;
    DWORD *model = (DWORD *)load((void *)(uintptr_t)0x91a9b8, key, NULL, NULL);
    DWORD *rig = (DWORD *)load((void *)(uintptr_t)0x91eb78, key, NULL, NULL);
    BOOL valid = BridgeRange(model, 0x68, FALSE) && model[0] == 0x8a5b4c && model[3] == key &&
        BridgeRange(rig, 0x1c, FALSE) && rig[0] == 0x8a6258 && rig[3] == key && rig[6] == 19;
    if (valid) {
        bridge_pogo_model = model;
        memset(bridge_pogo_controller, 0, sizeof(bridge_pogo_controller));
        ((BridgePogoActorFn)(uintptr_t)0x618360)(bridge_pogo_controller);
        bridge_pogo_controller_live = TRUE;
        ((BridgePogoSetRigFn)(uintptr_t)0x618620)(bridge_pogo_controller, key);
        valid = *(void **)(bridge_pogo_controller + 0x18) == rig;
    } else if (model) {
        release(model);
    }
    if (rig) release(rig);
    if (!valid) {
        BridgePogoRelease();
        return FALSE;
    }

    bridge_pogo_stick_clips = BridgePogoLoadClips(bridge_pogo_controller, FALSE);
    if (!bridge_pogo_stick_clips.frames[POGO_IDLE_LOW])
        Log("PogoStilt: low-bounce animation unavailable; drawing the original model in bind pose");
    return TRUE;
}

static void BridgePogoDismount(LONG status) {
    BridgePogoRelease();
    InterlockedExchange(&bridge_pogo->request, 0);
    InterlockedExchange(&bridge_pogo->status, status);
    InterlockedExchange(&bridge_pogo->tier, 0);
}

static void **BridgePogoInventory(BYTE *actor, BOOL writable) {
    if (!BridgeRange(actor, 0x940, FALSE)) return NULL;
    void **inventory = *(void ***)(actor + 0x93c);
    return BridgeRange(inventory, 6 * sizeof(*inventory), writable) ? inventory : NULL;
}

static BOOL BridgePogoHasQuickSlot(BYTE *base) {
    void *item = BridgePogoLookupItem();
    if (!item || (uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base)) return FALSE;
    return BridgeCrystalNativeQuickSlotContains(BridgePogoInventory(*(BYTE **)(base + 0x517034), FALSE), item);
}

static int BridgePogoQuickSlotIndex(BYTE *base) {
    void *item = BridgePogoLookupItem();
    if (!item) return -1;
    if ((uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base)) return -2;
    void **inventory = BridgePogoInventory(*(BYTE **)(base + 0x517034), FALSE);
    return inventory ? BridgeCrystalNativeQuickSlotIndex(inventory, item) : -2;
}

static BOOL BridgePogoChangeOwnership(BOOL grant) {
    void **inventory = NULL;
    if (!BridgeCrystalNativeContext(&inventory)) return FALSE;
    if (grant == (BridgePogoLookupItem() != NULL)) {
        if (grant) bridge_pogo_item_row.owned = 1;
        return TRUE;
    }
    typedef BOOL (__thiscall *ChangeItemFn)(void *, DWORD);
    if (grant) {
        if (!bridge_pogo_item_row.object)
            bridge_pogo_item_row.object = (DWORD)(uintptr_t)BridgePogoCreateInventoryItem();
        void *item = (void *)(uintptr_t)bridge_pogo_item_row.object;
        BYTE *harry = BridgeCrystalCurrentHarry();
        if (!harry || !BridgeRange(item, 0xa0, TRUE) ||
            *(DWORD *)item != (DWORD)(uintptr_t)bridge_pogo_item_vtable) return FALSE;
        *(BYTE **)((BYTE *)item + 0x20) = harry;
        bridge_pogo_item_row.owned = 1;
        InterlockedExchange(&bridge_pogo_item_owned, 1);
        if (((ChangeItemFn)(uintptr_t)0x506170)(inventory, BRIDGE_POGO_ITEM_KEY) && bridge_pogo_item_row.owned) {
            Log("PogoStilt: added to inventory, quick slot assigned=%d",
                BridgeCrystalNativeQuickSlotContains(inventory, item));
            return TRUE;
        }
        InterlockedExchange(&bridge_pogo_item_owned, 0);
        bridge_pogo_item_row.owned = 0;
        return FALSE;
    }

    void *item = BridgePogoLookupItem();
    if (bridge_pogo_actor || bridge_pogo->request) BridgePogoDismount(POGO_OFF);
    if (!((ChangeItemFn)(uintptr_t)0x5061b0)(inventory, BRIDGE_POGO_ITEM_KEY)) return FALSE;
    /* Remove clears the current item and quick slots. It leaves an unrelated
     * current item alone, so clear a pending Pogo selection separately. */
    if (inventory[5] == item) inventory[5] = inventory[4];
    for (unsigned slot = 0; slot < 6; ++slot) {
        if (inventory[slot] == item) {
            BOOL itemStillLive = BridgeRange(item, 0xa0, FALSE) &&
                *(DWORD *)item == (DWORD)(uintptr_t)bridge_pogo_item_vtable;
            if (itemStillLive) {
                bridge_pogo_item_row.object = (DWORD)(uintptr_t)item;
                bridge_pogo_item_row.owned = 1;
                InterlockedExchange(&bridge_pogo_item_owned, 1);
            } else {
                bridge_pogo_item_row.owned = 0;
                InterlockedExchange(&bridge_pogo_item_owned, 0);
            }
            Log("PogoStilt: remove refused because native slot %u still references the item (itemValid=%d)",
                slot, itemStillLive ? 1 : 0);
            return FALSE;
        }
    }
    InterlockedExchange(&bridge_pogo_item_owned, 0);
    bridge_pogo_item_row.owned = 0;
    bridge_pogo_was_selected = FALSE;
    Log("PogoStilt: removed from inventory");
    return TRUE;
}

static void BridgePogoProcessInventory(void) {
    if (!bridge_pogo) return;
    LONG command = InterlockedCompareExchange(&bridge_pogo->inventoryCommand, 0, 0);
    if ((command == 1 || command == 2) &&
        InterlockedCompareExchange(&bridge_pogo->inventoryCommand, 3, command) == command) {
        BOOL applied = BridgePogoChangeOwnership(command == 1);
        InterlockedExchange(&bridge_pogo->inventoryResult, applied ? 1 : -1);
        InterlockedExchange(&bridge_pogo->owned, bridge_pogo_item_owned);
        if (applied) BridgeMaybeUnlockItemSwitch((BYTE *)GetModuleHandleW(NULL));
        InterlockedExchange(&bridge_pogo->inventoryCommand, 0);
    } else {
        InterlockedExchange(&bridge_pogo->owned, bridge_pogo_item_owned);
    }
    LONG quickSlot = bridge_pogo_item_owned
        ? BridgePogoQuickSlotIndex((BYTE *)GetModuleHandleW(NULL)) : -1;
    InterlockedExchange(&bridge_pogo->quickSlot, quickSlot);
}

static BOOL BridgePogoBeginLossOfControl(void) {
    if (bridge_pogo_release_ms) return TRUE;
    /* A missing/invalid pair must not leave Harry trapped in the ride state:
     * the caller immediately restores the stock update path in that case. */
    if (!BridgePogoHasPair(POGO_RELEASE)) return FALSE;
    DWORD frames = bridge_pogo_rider_clips.frames[POGO_RELEASE];
    if (bridge_pogo_stick_clips.frames[POGO_RELEASE] > frames)
        frames = bridge_pogo_stick_clips.frames[POGO_RELEASE];
    if (frames < 2) return FALSE;
    bridge_pogo_release_start = GetTickCount();
    bridge_pogo_release_ms = (DWORD)((frames - 1) * (1000.0f / 30.0f));
    memcpy(bridge_pogo_release_offset, bridge_pogo_sample.riderOffset, sizeof(bridge_pogo_release_offset));
    bridge_pogo_sample.valid = FALSE;
    Log("PogoStilt: uncontrolled fall; playing the paired Release clips");
    return TRUE;
}

/* Both routines are called on the game thread. The stock jump initializer
 * derives per-actor height, acceleration and launch velocity together. */
static void __fastcall BridgePogoJump(BYTE *actor, void *unused, BYTE option) {
    (void)unused;
    BridgePogoJumpFn jump = (BridgePogoJumpFn)(uintptr_t)0x4d0fd0;
    if (actor != bridge_pogo_actor || !bridge_pogo->request || !bridge_pogo_tier || actor[0x3d9]) {
        jump(actor, option);
        return;
    }
    float *height = (float *)(uintptr_t)0x8edfa8;
    float original = *height;
    if (!isfinite(original) || original <= 0 || original > 16.0f) {
        jump(actor, option);
        return;
    }
    *height = original * (1.0f + 0.75f * bridge_pogo_tier);
    jump(actor, option);
    *height = original;
}

static BYTE __fastcall BridgePogoLedge(void *actor, void *unused, float reachAdjustment) {
    (void)unused;
    return ((BridgePogoLedgeFn)(uintptr_t)0x4b7d10)(actor, reachAdjustment);
}

/* The retail Harry constructor initializes the Power Gloves render object at
 * +0x19b4 with harrymodel_super only if that model is registered at the time.
 * Its native draw path already uses the player's transform. A later flag write
 * alone cannot populate the object. Reuse the native binding routine when the
 * exact stock Harry rig and registered resource are available. The game owns
 * the resulting reference and releases it with the object. */
typedef BYTE (__thiscall *BridgeSuperHarryRegisteredFn)(void *, DWORD);
typedef void (__thiscall *BridgeSuperHarryBindFn)(void *, DWORD);
static BYTE *bridge_super_harry_actor;
static DWORD bridge_super_harry_checked_at;
static int bridge_super_harry_last_result = -1;

static void BridgeEnsureSuperHarryOverlay(BYTE *actor) {
    const DWORD key = 0xc51db329;
    if (!BridgePogoPlayerValid(actor) || !BridgeRange(actor, 0x1a08, FALSE) ||
        actor[0x19b4] != 1) {
        bridge_super_harry_actor = NULL;
        bridge_super_harry_last_result = -1;
        return;
    }
    if (bridge_super_harry_actor != actor) {
        bridge_super_harry_actor = actor;
        bridge_super_harry_checked_at = 0;
        bridge_super_harry_last_result = -1;
    }
    const DWORD *rig = *(const DWORD *const *)(actor + 0xcc);
    BYTE *object = actor + 0x19b4;
    if (!BridgePogoIsHarryModel(*(const DWORD *const *)(actor + 0x1b4)) ||
        !BridgeRange(rig, 0x1c, FALSE) || rig[0] != 0x8a6258 ||
        rig[3] != 0x780bf795 || rig[6] != 76 ||
        *(BYTE **)(object + 0x14) != actor) return;

    DWORD *model = *(DWORD **)(object + 0x50);
    if (model) return; /* Preserve the game's existing binding. */

    DWORD now = GetTickCount();
    if (bridge_super_harry_last_result != -1 &&
        now - bridge_super_harry_checked_at < 2000) return;
    bridge_super_harry_checked_at = now;
    const BYTE *registered = (const BYTE *)(uintptr_t)0x6219b0;
    const BYTE *bind = (const BYTE *)(uintptr_t)0x4ebc00;
    if (!BridgeRange(registered, 5, FALSE) || !BridgeRange(bind, 5, FALSE) ||
        registered[0] != 0x55 || bind[0] != 0x55) return;

    int result = 0;
    if (((BridgeSuperHarryRegisteredFn)(uintptr_t)0x6219b0)((void *)(uintptr_t)0x91a9b8, key)) {
        BridgeSuperHarryBindFn bindModel = (BridgeSuperHarryBindFn)(uintptr_t)0x4ebc00;
        bindModel(object, key);
        model = *(DWORD **)(object + 0x50);
        if (BridgeRange(model, 0x10, FALSE) && model[0] == 0x8a5b4c && model[3] == key)
            result = 1;
        else if (model)
            bindModel(object, 0);
    }
    if (result != bridge_super_harry_last_result) {
        Log("Super Harry native overlay: %s", result ? "bound to stock Harry" :
            "model not registered or binding unavailable");
        bridge_super_harry_last_result = result;
    }
}

/* PC R00B Global opcode 3 resolves the typed key in the VM global tree.
 * The breath scripts use int key AF09E1B0 (the older exported listing
 * accidentally ORed the type byte into the key). Never create a global.
 * The native tree lookup at 6F3A50 uses root +8, key +18, value +1C,
 * and child links +0/+4. Bound traversal and validate every pointer. */
typedef struct { volatile LONG magic, requested, status; } BridgeBreathControl;
#define GZ_BREATH_MAGIC 0x47384231L
static BridgeBreathControl *bridge_breath;
static HANDLE bridge_breath_map;
static LONG *bridge_breath_changed;
static void *bridge_breath_world;
static BYTE *bridge_breath_actor;
static DWORD bridge_breath_last_idle_probe;
static BOOL bridge_breath_observed;
static DWORD bridge_breath_suppressions;
static DWORD bridge_breath_last_report;

#include "breath_global.h"

static void BridgeBreathStatus(LONG status) {
    if (InterlockedExchange(&bridge_breath->status, status) != status)
        Log("Infinite oxygen: requested=%ld status=%ld (0=waiting, 1=ready, 2=suppression observed, 3=awaiting breath flag)",
            (long)bridge_breath->requested, (long)status);
}

static void BridgeBreathUpdate(BYTE *actor) {
    if (!bridge_breath) return;
    if (!bridge_breath->requested && !bridge_breath_changed) {
        DWORD now = GetTickCount();
        if (now - bridge_breath_last_idle_probe < 250) return;
        bridge_breath_last_idle_probe = now;
    }
    LONG *value = BridgeFindBreathGlobal((const BYTE *)(uintptr_t)(0x91f918 + 0x514));
    BOOL valid = BridgePogoPlayerValid(actor);
    void *world = valid ? *(void **)(actor + 0xc) : NULL;
    if (bridge_breath_changed && (value != bridge_breath_changed ||
        actor != bridge_breath_actor || world != bridge_breath_world)) {
        /* A new world owns its own state. Never restore a stale pointer. */
        bridge_breath_changed = NULL;
        bridge_breath_actor = NULL;
        bridge_breath_world = NULL;
        bridge_breath_observed = FALSE;
        bridge_breath_suppressions = 0;
    }
    if (!bridge_breath->requested || !valid || !value) {
        if (bridge_breath_changed && value == bridge_breath_changed && *value == 0) {
            /* Restore an interrupted breath cycle only while still underwater. */
            short state = *(short *)(actor + 0x3dc);
            if (state == 54 || state == 89 || state == 92) *value = 1;
        }
        bridge_breath_changed = NULL;
        bridge_breath_actor = NULL;
        bridge_breath_world = NULL;
        bridge_breath_observed = FALSE;
        bridge_breath_suppressions = 0;
        BridgeBreathStatus(valid && value ? 1 : 0);
        return;
    }
    if (*value == 1) {
        bridge_breath_changed = value;
        bridge_breath_actor = actor;
        bridge_breath_world = world;
        *value = 0;
        bridge_breath_observed = TRUE;
        bridge_breath_suppressions++;
        DWORD now = GetTickCount();
        if (bridge_breath_suppressions == 1 || now - bridge_breath_last_report >= 5000) {
            Log("Infinite oxygen: breath flag suppressed; observed writes=%lu", (unsigned long)bridge_breath_suppressions);
            bridge_breath_last_report = now;
        }
    }
    BridgeBreathStatus(bridge_breath_observed ? 2 : 3);
}

static void BridgeInstallBreathControl(void) {
    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-Breath-v1-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0,
                                    sizeof(BridgeBreathControl), name);
    if (!map) return;
    if (GetLastError() == ERROR_ALREADY_EXISTS) { CloseHandle(map); return; }
    BridgeBreathControl *control = MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*control));
    if (!control) { CloseHandle(map); return; }
    bridge_breath_map = map;
    bridge_breath = control;
    InterlockedExchange(&control->magic, GZ_BREATH_MAGIC);
}

/* Runs even when Harry's gameplay tick has stopped during a world load. */
static void BridgePogoPoll(void) {
    if (!bridge_pogo || !bridge_pogo_actor) return;
    if (!BridgePogoPlayerValid(bridge_pogo_actor) ||
        *(void **)(bridge_pogo_actor + 0xc) != bridge_pogo_world)
        BridgePogoDismount(POGO_DISMOUNTED);
    else if (!bridge_pogo->request) {
        BridgePogoDismount(POGO_OFF);
    } else if (bridge_pogo_release_ms) {
        DWORD now = GetTickCount();
        if (now - bridge_pogo_release_start >= bridge_pogo_release_ms) {
            Log("PogoStilt: release animation finished; dismounting");
            BridgePogoDismount(POGO_DISMOUNTED);
        }
    }
}

static void __fastcall BridgePogoUpdate(BYTE *actor, void *unused) {
    (void)unused;
    BridgeTimingObservePlayerTick(actor);
    BridgeEnsureSuperHarryOverlay(actor);
    BridgeBreathUpdate(actor);
    BridgePogoActorFn update = (BridgePogoActorFn)(uintptr_t)0x4b2210;
    /* Sample the native Jump request on every player update, not only while
     * state 11 is active. This lets Infinite Jump see a release/re-press
     * during the game's other airborne states. */
    BridgeInfiniteJumpObserveInput(actor);
    if (!bridge_pogo || *(BYTE *const *)(uintptr_t)0x917034 != actor) {
        BridgeInfiniteJumpUpdate(actor, update);
        return;
    }
    BridgePogoPoll();
    void *pogoItem = BridgePogoLookupItem();
    void **items = BridgePogoInventory(actor, FALSE);
    BOOL selected = pogoItem && items && items[4] == pogoItem;
    if (selected && !bridge_pogo_was_selected) {
        InterlockedExchange(&bridge_pogo->request, 1);
        InterlockedExchange(&bridge_pogo->status, POGO_WAITING);
    } else if (!selected && bridge_pogo_was_selected) {
        BridgePogoDismount(POGO_OFF);
    }
    bridge_pogo_was_selected = selected;
    if (!bridge_pogo->request) {
        BridgeInfiniteJumpUpdate(actor, update);
        return;
    }
    int state = BridgePogoPlayerValid(actor) ? *(const short *)(actor + 0x3dc) : -1;
    BOOL canRide = (state >= 0 && state <= 12) || state == 26 || state == 27;
    if (bridge_pogo_actor && !canRide) BridgePogoDismount(POGO_DISMOUNTED);
    if (!bridge_pogo_actor && bridge_pogo->request) {
        if (state >= 0 && state <= 8 && actor[0x118] && selected) {
            BOOL loaded = BridgePogoLoad();
            if (loaded) BridgePogoLoadRider(actor);
            if (!loaded || !BridgePogoHasPair(POGO_IDLE_LOW) || !BridgePogoHasPair(POGO_IDLE_HIGH)) {
                Log("PogoStilt: mount requires matching low and high rider/stilt animation pairs");
                BridgePogoDismount(POGO_ASSET_UNAVAILABLE);
            } else {
                bridge_pogo_actor = actor;
                bridge_pogo_world = *(void **)(actor + 0xc);
                bridge_pogo_phase_start = GetTickCount();
                bridge_pogo_airtime = 350;
                bridge_pogo_airborne = bridge_pogo_has_landed = bridge_pogo_buffered = bridge_pogo_timed = FALSE;
                bridge_pogo_tier = 0;
                bridge_pogo_cycle = 0;
                bridge_pogo_advance_cycle = FALSE;
                InterlockedExchange(&bridge_pogo->status, POGO_RIDING);
                Log("PogoStilt: mounted; optional paired clips forward low=%d high=%d falling=%d release=%d",
                    BridgePogoHasPair(POGO_FORWARD_LOW), BridgePogoHasPair(POGO_FORWARD_HIGH),
                    BridgePogoHasPair(POGO_FALLING), BridgePogoHasPair(POGO_RELEASE));
            }
        } else {
            InterlockedExchange(&bridge_pogo->status, POGO_WAITING);
        }
    }

    if (bridge_pogo_actor != actor || !BridgeRange(actor + 0xbb4, 0x50, TRUE)) {
        BridgeInfiniteJumpUpdate(actor, update);
        return;
    }
    BridgePogoStartCamera();
    DWORD *jump = (DWORD *)(actor + 0xbb4);
    DWORD now = GetTickCount();
    BOOL airborne = !actor[0x118];
    if (bridge_pogo_airborne != airborne) {
        if (airborne && bridge_pogo_advance_cycle) {
            bridge_pogo_cycle = (bridge_pogo_cycle + 1) % 4;
            bridge_pogo_advance_cycle = FALSE;
        }
        if (!airborne) {
            DWORD duration = now - bridge_pogo_phase_start;
            if (duration >= 180 && duration <= 1000) bridge_pogo_airtime = duration;
            bridge_pogo_has_landed = TRUE;
            bridge_pogo_timed = bridge_pogo_buffered && now - bridge_pogo_pressed_at <= POGO_EARLY_MS;
            bridge_pogo_buffered = FALSE;
            bridge_pogo_bounce_flight = bridge_pogo_falling = FALSE;
        }
        bridge_pogo_airborne = airborne;
        bridge_pogo_phase_start = now;
    }
    if (!airborne && state != 10) bridge_pogo_forward = state == 8;
    BOOL falling = airborne && state == 11 && !bridge_pogo_bounce_flight;
    if (falling && !bridge_pogo_falling) {
        Log("PogoStilt: uncontrolled fall; returning control to the game");
        BridgePogoDismount(POGO_DISMOUNTED);
        BridgeInfiniteJumpUpdate(actor, update);
        return;
    }
    bridge_pogo_falling = falling;

    BOOL focused = !BridgeBackground(bridge_window);
    if (focused && *jump) {
        if (airborne) {
            bridge_pogo_buffered = TRUE;
            bridge_pogo_pressed_at = now;
        } else if (bridge_pogo_has_landed && now - bridge_pogo_phase_start <= POGO_COMPRESSION_MS) {
            bridge_pogo_timed = TRUE;
        }
    }
    if (!focused) bridge_pogo_buffered = bridge_pogo_timed = FALSE;

    BOOL bounce = focused && !airborne && ((state >= 0 && state <= 8) || state == 10) &&
        now - bridge_pogo_phase_start >= POGO_COMPRESSION_MS;
    unsigned previousTier = bridge_pogo_tier;
    if (bounce) {
        if (bridge_pogo_timed) {
            if (bridge_pogo_tier < POGO_MAX_TIER) ++bridge_pogo_tier;
        } else if (bridge_pogo_tier) {
            --bridge_pogo_tier;
        }
    }
    DWORD jumpBefore = *jump;
    /* Request a normal takeoff after compression. Leave the other input
     * latches and held state with the game. */
    if (bounce) *jump = 1;
    update(actor);
    if (bounce && *jump == 1) *jump = jumpBefore;
    if (bounce) {
        int next = *(const short *)(actor + 0x3dc);
        if (next == 26 || next == 9) {
            bridge_pogo_bounce_flight = TRUE;
            bridge_pogo_advance_cycle = TRUE;
            bridge_pogo_timed = bridge_pogo_has_landed = bridge_pogo_buffered = FALSE;
            InterlockedExchange(&bridge_pogo->tier, (LONG)bridge_pogo_tier);
        } else {
            bridge_pogo_tier = previousTier;
        }
    }
}

static void BridgePogoSeekBounce(void *controller, BridgePogoClips *clips) {
    DWORD frame = *(const DWORD *)(uintptr_t)0x91779c;
    if (!bridge_pogo_sample.valid || bridge_pogo_sample.frame != frame) {
        BOOL high = bridge_pogo_tier >= 2;
        float elapsed = (float)(GetTickCount() - bridge_pogo_phase_start);
        float contact = high ? 45.0f : 25.0f;
        float phase = bridge_pogo_airborne ? fminf(elapsed / bridge_pogo_airtime, 1.0f) * contact
                                          : contact + fminf(elapsed / POGO_COMPRESSION_MS, 1.0f) * 3.0f;
        bridge_pogo_sample.valid = TRUE;
        bridge_pogo_sample.contactsReady = bridge_pogo_sample.stockPoseReady = FALSE;
        bridge_pogo_sample.frame = frame;
        DWORD forward = high ? POGO_FORWARD_HIGH : POGO_FORWARD_LOW;
        bridge_pogo_sample.clip = bridge_pogo_forward && BridgePogoHasPair(forward) ? forward
            : high ? POGO_IDLE_HIGH : POGO_IDLE_LOW;
        /* The paired idle/forward clips contain four successive bounce cycles.
         * Advance through them instead of restarting at frame zero on each hop. */
        bridge_pogo_sample.progress = BridgePogoCycleFrame(bridge_pogo_cycle, high, phase);
        if (bridge_pogo_release_ms) {
            bridge_pogo_sample.clip = POGO_RELEASE;
            bridge_pogo_sample.progress = fminf((float)(GetTickCount() - bridge_pogo_release_start) /
                bridge_pogo_release_ms, 1.0f);
        } else if (bridge_pogo_falling && BridgePogoHasPair(POGO_FALLING)) {
            bridge_pogo_sample.clip = POGO_FALLING;
            // Use the elapsed fall clock and stop on the final pose if the drop continues.
            bridge_pogo_sample.progress = elapsed * (30.0f / 1000.0f);
        }
    }
    DWORD clip = bridge_pogo_sample.clip;
    if (clips->activeClip != clip) {
        BridgePogoBlendFn blend = (BridgePogoBlendFn)(uintptr_t)0x61cec0;
        if (clips->activeClip) blend(controller, clips->activeClip, 0.0f);
        blend(controller, clip, 1.0f);
        clips->activeClip = clip;
    }
    float progress = bridge_pogo_sample.progress;
    if (clip == POGO_FALLING)
        progress /= (float)(bridge_pogo_rider_clips.frames[clip] - 1);
    else if (clip != POGO_RELEASE)
        progress /= (float)(clips->frames[clip] - 1);
    ((BridgePogoSeekFn)(uintptr_t)0x61dbf0)(controller, clip, fminf(progress, 1.0f), 1);
}

static void BridgePogoContactMidpoint(void *controller, int left, int right, float *midpoint) {
    BridgePogoBoneMatrixFn boneMatrix = (BridgePogoBoneMatrixFn)(uintptr_t)0x61e410;
    __attribute__((aligned(16))) float a[16], b[16];
    boneMatrix(controller, left, a, 0);
    boneMatrix(controller, right, b, 0);
    for (unsigned i = 0; i < 3; ++i) midpoint[i] = (a[12 + i] + b[12 + i]) * 0.5f;
}

static void BridgePogoOffsetRider(float *matrix) {
    for (unsigned i = 0; i < 3; ++i) matrix[12 + i] += bridge_pogo_sample.riderOffset[i];
}

static void BridgePogoPrepareContacts(const float *matrix, DWORD frame) {
    if (bridge_pogo_sample.valid && bridge_pogo_sample.frame == frame && bridge_pogo_sample.contactsReady)
        return;
    BridgePogoSeekBounce(bridge_pogo_controller, &bridge_pogo_stick_clips);
    BridgePogoSeekBounce(bridge_pogo_rider, &bridge_pogo_rider_clips);
    BridgePogoPoseFn pose = (BridgePogoPoseFn)(uintptr_t)0x61a970;
    __attribute__((aligned(16))) float stick[16], rider[16];
    memcpy(stick, matrix, sizeof(stick));
    memcpy(rider, matrix, sizeof(rider));
    stick[14] += bridge_pogo_stick_lift;
    pose(bridge_pogo_controller, stick, frame);
    pose(bridge_pogo_rider, rider, frame);

    float toes[3], pads[3], palms[3], grips[3], offset[3];
    BridgePogoContactMidpoint(bridge_pogo_rider, 7, 12, toes);
    BridgePogoContactMidpoint(bridge_pogo_controller, 11, 12, pads);
    BridgePogoContactMidpoint(bridge_pogo_rider, 31, 65, palms);
    BridgePogoContactMidpoint(bridge_pogo_controller, 7, 8, grips);
    BOOL usable = TRUE;
    for (unsigned i = 0; i < 3; ++i) {
        /* Keep the boots closest to the pedals when the authored grips and
         * pedals imply slightly different shifts. */
        offset[i] = ((pads[i] - toes[i]) * 2.0f + grips[i] - palms[i]) / 3.0f;
        if (!isfinite(offset[i]) || fabsf(offset[i]) > 6.0f) usable = FALSE;
    }
    if (bridge_pogo_release_ms) {
        for (unsigned i = 0; i < 3; ++i)
            bridge_pogo_sample.riderOffset[i] = bridge_pogo_release_offset[i] * (1.0f - bridge_pogo_sample.progress);
    } else if (usable) memcpy(bridge_pogo_sample.riderOffset, offset, sizeof(offset));
    bridge_pogo_sample.contactsReady = TRUE;

    BridgePogoOffsetRider(rider);
    *(DWORD *)(bridge_pogo_rider + 0x24) = frame - 1;
    pose(bridge_pogo_rider, rider, frame);
    float torso[3];
    BridgePogoContactMidpoint(bridge_pogo_rider, 2, 20, torso);
    float center = torso[2] - matrix[14];
    if (isfinite(center) && fabsf(center) < 10.0f)
        bridge_pogo_rider_center_height = center;
}

static void __fastcall BridgePogoRenderRider(void *controller, void *unused, void *context,
                                             void *model, const float *matrix, DWORD flags) {
    (void)unused;
    BridgePogoModelRenderFn render = (BridgePogoModelRenderFn)(uintptr_t)0x61e150;
    BYTE *actor = bridge_pogo_actor;
    if (!actor || (!bridge_pogo->request && !bridge_pogo_release_ms) || actor + 0xb4 != controller ||
        !BridgePogoPlayerValid(actor) || *(void **)(actor + 0xc) != bridge_pogo_world) {
        render(controller, context, model, matrix, flags);
        return;
    }

    __attribute__((aligned(16))) float transform[16];
    memcpy(transform, matrix, sizeof(transform));
    if (bridge_pogo_rider_live && BridgePogoIsHarryModel(model)) {
        BridgePogoPrepareContacts(matrix, *(const DWORD *)(uintptr_t)0x91779c);
        BridgePogoOffsetRider(transform);
        controller = bridge_pogo_rider;
    }
    render(controller, context, model, transform, flags);
}

static void __fastcall BridgePogoPrepareRiderPose(void *controller, void *unused,
                                                 const float *matrix, DWORD frame) {
    (void)unused;
    BridgePogoPoseFn pose = (BridgePogoPoseFn)(uintptr_t)0x61a970;
    BYTE *actor = bridge_pogo_actor;
    if (!actor || (!bridge_pogo->request && !bridge_pogo_release_ms) || actor + 0xb4 != controller ||
        !BridgePogoPlayerValid(actor) || *(void **)(actor + 0xc) != bridge_pogo_world) {
        pose(controller, matrix, frame);
        return;
    }
    __attribute__((aligned(16))) float transform[16];
    memcpy(transform, matrix, sizeof(transform));
    BridgePogoPrepareContacts(matrix, frame);
    BridgePogoOffsetRider(transform);
    /* Harry's earlier bone update can also seed this frame's cache. Refresh
     * once here before the model and its attachments consume the render pose. */
    if (!bridge_pogo_sample.stockPoseReady) {
        DWORD *cachedFrame = (DWORD *)((BYTE *)controller + 0x24);
        if (*cachedFrame == frame) *cachedFrame = frame - 1;
        bridge_pogo_sample.stockPoseReady = TRUE;
    }
    pose(controller, transform, frame);
}

/* This callback replaces the retail call immediately following the native
 * Power Gloves draw. It establishes that the call site was reached, not that
 * pixels were visible. Report changes only, and never modify the render path. */
static void BridgeObserveSuperHarryDraw(void *inventory, void *context) {
    static BYTE *lastActor;
    static DWORD lastResult;
    BYTE *actor = *(BYTE *const *)(uintptr_t)0x917034;
    if (!context || !BridgePogoPlayerValid(actor) || !BridgeRange(actor, 0x1a08, FALSE) ||
        *(void **)(actor + 0x93c) != inventory || actor[0x19b4] != 1) {
        lastActor = NULL;
        lastResult = 0;
        return;
    }
    const DWORD *model = *(const DWORD *const *)(actor + 0x1a04);
    const DWORD *rig = *(const DWORD *const *)(actor + 0xcc);
    DWORD result = !model ? 1 :
        !BridgeRange(model, 0x10, FALSE) || model[0] != 0x8a5b4c || model[3] != 0xc51db329 ? 2 :
        !BridgeRange(rig, 0x1c, FALSE) || rig[0] != 0x8a6258 ? 3 : 4;
    if (actor != lastActor || result != lastResult) {
        Log("Super Harry native draw call site reached: %s",
            result == 1 ? "model unbound" : result == 2 ? "unexpected model" :
            result == 3 ? "rig unavailable" : "model and rig present; visibility unverified");
        lastActor = actor;
        lastResult = result;
    }
}

static void __fastcall BridgePogoRender(void *inventory, void *unused, void *context, DWORD flags) {
    (void)unused;
    BridgeObserveSuperHarryDraw(inventory, context);
    ((BridgePogoItemRenderFn)(uintptr_t)0x506900)(inventory, context, flags);
    BYTE *actor = bridge_pogo_actor;
    if (!actor || !bridge_pogo_model || (!bridge_pogo->request && !bridge_pogo_release_ms) ||
        !BridgePogoPlayerValid(actor) || *(void **)(actor + 0xc) != bridge_pogo_world ||
        *(void **)(actor + 0x93c) != inventory || !context) return;

    /* Render the stock skinned Pogo model at Harry's physical transform. The
     * item material routine uses only the owner field from its item argument. */
    __attribute__((aligned(16))) float transform[16];
    memcpy(transform, actor + 0x160, sizeof(transform));
    for (unsigned i = 0; i < 16; ++i) if (!isfinite(transform[i])) return;
    BridgePogoPrepareContacts(transform, *(const DWORD *)(uintptr_t)0x91779c);
    transform[14] += bridge_pogo_stick_lift;
    BYTE materialOwner[0x24] = {0};
    memcpy(materialOwner + 0x20, &actor, sizeof(actor));
    ((BridgePogoMaterialFn)(uintptr_t)0x507380)(materialOwner, context);
    ((BridgePogoModelRenderFn)(uintptr_t)0x61e150)(
        bridge_pogo_controller, context, bridge_pogo_model, transform, flags);
}

static void BridgeInstallPogo(void) {
    if (!bridge_crystal_native_registry_installed) return;
    static const struct { uintptr_t at; const char *bytes; } signatures[] = {
        {0x4b2d3d, "\xe8\xce\xf4\xff\xff"},
        {0x4b437b, "\xe8\x80\x25\x05\x00"},
        {0x60fc02, "\xe8\x49\xe5\x00\x00"},
        {0x60fd34, "\xe8\x17\xe4\x00\x00"},
        {0x60faa3, "\xe8\xc8\xae\x00\x00"},
        {0x45b060, "\x55\x8b\xec\x51\x89"},
        {0x45b30c, "\xe8\x4f\x32\x29\x00"},
        {0x4b2645, "\xd9\x81\xa4\x16\x00"},
        {0x61a970, "\x55\x8b\xec\x83\xec"},
        {0x61e410, "\x55\x8b\xec\x83\xe4"},
        {0x470060, "\x55\x8b\xec\x83\xec"},
        {0x470ec0, "\x55\x8b\xec\x83\xec"},
        {0x4d13fb, "\xe8\xd0\xfb\xff\xff"},
        {0x4cff0c, "\xe8\xff\x7d\xfe\xff"},
        {0x4d0819, "\xe8\xf2\x74\xfe\xff"},
        {0x4d17f1, "\xe8\x1a\x65\xfe\xff"},
        {0x4d6d55, "\xe8\xb6\x0f\xfe\xff"},
        {0x4d8d9e, "\xe8\x6d\xef\xfd\xff"},
        {0x4b27be, "\x83\xb9\xb4\x0b\x00"},
        {0x621120, "\x55\x8b\xec\x51\x89"},
        {0x618360, "\x55\x8b\xec\x6a\xff"},
        {0x618620, "\x55\x8b\xec\x83\xec"},
        {0x618480, "\x55\x8b\xec\x6a\xff"},
        {0x6180b0, "\x55\x8b\xec\x51\x89"},
        {0x507380, "\x55\x8b\xec\x83\xec"},
        {0x61cad0, "\x55\x8b\xec\x6a\xff"},
        {0x61cec0, "\x55\x8b\xec\x83\xec"},
        {0x61dbf0, "\x55\x8b\xec\x83\xec"},
        {0x61e150, "\x55\x8b\xec\x83\xec"}
    };
    if (bridge_pogo) return;
    uintptr_t *cameraTargetSlot = (uintptr_t *)(0x871840 + 0x184);
    if (!BridgeRange(cameraTargetSlot, sizeof(*cameraTargetSlot), FALSE) ||
        *cameraTargetSlot != 0x45b060) return;
    if (!BridgeRange((const void *)(uintptr_t)0x8edfa8, sizeof(float), TRUE)) return;
    for (unsigned i = 0; i < sizeof(signatures) / sizeof(signatures[0]); ++i) {
        const void *address = (const void *)signatures[i].at;
        if (!BridgeRange(address, 5, FALSE) || memcmp(address, signatures[i].bytes, 5)) {
            Log("PogoStilt prototype unavailable: retail signature mismatch at %p", address);
            return;
        }
    }

    WCHAR name[80];
    _snwprintf(name, 80, L"Local\\Gizmo86-Pogo-v4-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, sizeof(BridgePogoControl), name);
    if (!mapping) return;
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        CloseHandle(mapping);
        return;
    }
    BridgePogoControl *control = MapViewOfFile(mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*control));
    if (!control) {
        CloseHandle(mapping);
        return;
    }
    InterlockedExchange(&control->quickSlot, -2);
    struct { BYTE *call; uintptr_t callback; DWORD protection; } sites[] = {
        {(BYTE *)(uintptr_t)0x4b2d3d, (uintptr_t)BridgePogoUpdate, 0},
        {(BYTE *)(uintptr_t)0x4b437b, (uintptr_t)BridgePogoRender, 0},
        {(BYTE *)(uintptr_t)0x60fc02, (uintptr_t)BridgePogoRenderRider, 0},
        {(BYTE *)(uintptr_t)0x60fd34, (uintptr_t)BridgePogoRenderRider, 0},
        {(BYTE *)(uintptr_t)0x60faa3, (uintptr_t)BridgePogoPrepareRiderPose, 0},
        {(BYTE *)(uintptr_t)0x45b30c, (uintptr_t)BridgePogoCameraView, 0},
        {(BYTE *)(uintptr_t)0x4d13fb, (uintptr_t)BridgePogoJump, 0},
        {(BYTE *)(uintptr_t)0x4cff0c, (uintptr_t)BridgePogoLedge, 0},
        {(BYTE *)(uintptr_t)0x4d0819, (uintptr_t)BridgePogoLedge, 0},
        {(BYTE *)(uintptr_t)0x4d17f1, (uintptr_t)BridgePogoLedge, 0},
        {(BYTE *)(uintptr_t)0x4d6d55, (uintptr_t)BridgePogoLedge, 0},
        {(BYTE *)(uintptr_t)0x4d8d9e, (uintptr_t)BridgePogoLedge, 0}
    };
    unsigned count = sizeof(sites) / sizeof(sites[0]), writable = 0;
    DWORD unused, cameraProtection;
    while (writable < count && VirtualProtect(sites[writable].call, 5, PAGE_EXECUTE_READWRITE,
                                                &sites[writable].protection)) ++writable;
    if (writable != count || !VirtualProtect(cameraTargetSlot, sizeof(*cameraTargetSlot),
                                            PAGE_READWRITE, &cameraProtection)) {
        while (writable > 0) {
            --writable;
            VirtualProtect(sites[writable].call, 5, sites[writable].protection, &unused);
        }
        UnmapViewOfFile(control);
        CloseHandle(mapping);
        return;
    }
    bridge_pogo = control;
    *cameraTargetSlot = (uintptr_t)BridgePogoCameraTarget;
    VirtualProtect(cameraTargetSlot, sizeof(*cameraTargetSlot), cameraProtection, &unused);
    for (unsigned i = 0; i < count; ++i) {
        BYTE *call = sites[i].call;
        DWORD relative = (DWORD)(sites[i].callback - (uintptr_t)(call + 5));
        memcpy(call + 1, &relative, 4);
        FlushInstructionCache(GetCurrentProcess(), call, 5);
    }
    while (writable > 0) {
        --writable;
        VirtualProtect(sites[writable].call, 5, sites[writable].protection, &unused);
    }
    BridgeInstallBreathControl();
    InterlockedExchange(&control->magic, 0x47385034);
    Log("PogoStilt inventory and ride control ready");
}
