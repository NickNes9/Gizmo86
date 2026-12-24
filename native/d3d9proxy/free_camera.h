/*
 * Experimental free camera for one measured PC executable.
 *
 * This wraps the game's existing look-at matrix builder at its two adjacent
 * gameplay camera call sites. It does not replace the builder or write camera
 * manager/FOV/clip fields. The feature is disabled by default and never patches
 * the call sites unless both call signatures and the target routine match.
 */
#ifndef GIZMO86_FREE_CAMERA_H
#define GIZMO86_FREE_CAMERA_H

typedef struct BridgeFreeCameraVec3 {
    float x, y, z;
} BridgeFreeCameraVec3;

typedef void *(__attribute__((thiscall)) *BridgeFreeCameraMatrixFn)(
    void *, const BridgeFreeCameraVec3 *, const BridgeFreeCameraVec3 *, const BridgeFreeCameraVec3 *);

static BridgeFreeCameraMatrixFn bridge_free_camera_original;
static BOOL bridge_free_camera_active;
static BOOL bridge_mouse_look_enabled;
static BOOL bridge_mouse_look_cursor_captured;
static unsigned bridge_mouse_look_hide_adjustments;
static BOOL bridge_first_person_heading_ready;
static float bridge_first_person_heading;
static float bridge_first_person_head_yaw, bridge_first_person_head_pitch;
static DWORD bridge_first_person_actor, bridge_first_person_model_key;
static BOOL bridge_first_person_eye_offset_ready;
static float bridge_first_person_eye_offset;
static BOOL bridge_first_person_smoothing_ready;
static DWORD bridge_first_person_smoothing_actor, bridge_first_person_smoothing_model;
static BridgeFreeCameraVec3 bridge_first_person_smoothed_position;
static LARGE_INTEGER bridge_first_person_smoothing_frequency;
static LARGE_INTEGER bridge_first_person_smoothing_tick;
static void BridgeDebugCameraChanged(BOOL enabled);
static void BridgeDebugFirstPersonChanged(BOOL enabled);
static LONG BridgeLiveCameraSmoothing(void);
static BOOL bridge_free_camera_pose_ready;
static BOOL bridge_free_camera_toggle_was_down;
static DWORD bridge_free_camera_world;
static DWORD bridge_free_camera_level_crc;
static BridgeFreeCameraVec3 bridge_free_camera_position;
static BridgeFreeCameraVec3 bridge_free_camera_up = { 0.0f, 0.0f, 1.0f };
static float bridge_free_camera_yaw;
static float bridge_free_camera_pitch;
static LARGE_INTEGER bridge_free_camera_frequency;
static LARGE_INTEGER bridge_free_camera_last_tick;

static BOOL BridgeFreeCameraKeyDown(int key) {
    return (GetAsyncKeyState(key) & 0x8000) != 0;
}

static BOOL BridgeFreeCameraGameFocused(void) {
    HWND foreground = GetForegroundWindow();
    DWORD pid = 0;
    if (!foreground) return FALSE;
    GetWindowThreadProcessId(foreground, &pid);
    return pid == GetCurrentProcessId();
}

static float BridgeFreeCameraClamp(float value, float minimum, float maximum) {
    return value < minimum ? minimum : value > maximum ? maximum : value;
}

static void BridgeFirstPersonRestoreMouse(void) {
    while (bridge_mouse_look_hide_adjustments) {
        ShowCursor(TRUE);
        --bridge_mouse_look_hide_adjustments;
    }
    bridge_mouse_look_cursor_captured = FALSE;
}

static BOOL BridgeMouseLookReadDelta(float *deltaX, float *deltaY) {
    if (!deltaX || !deltaY || !bridge_mouse_look_enabled || !BridgeFreeCameraGameFocused()) {
        BridgeFirstPersonRestoreMouse();
        return FALSE;
    }
    HWND window = GetForegroundWindow();
    RECT client;
    POINT origin = {0, 0};
    DWORD pid = 0;
    if (!window || !GetWindowThreadProcessId(window, &pid) || pid != GetCurrentProcessId() ||
        !GetClientRect(window, &client) || client.right <= 0 || client.bottom <= 0 ||
        !ClientToScreen(window, &origin)) {
        BridgeFirstPersonRestoreMouse();
        return FALSE;
    }

    POINT center = { origin.x + (client.right - client.left) / 2,
                     origin.y + (client.bottom - client.top) / 2 };
    POINT cursor;
    if (!GetCursorPos(&cursor)) {
        BridgeFirstPersonRestoreMouse();
        return FALSE;
    }
    BOOL firstCapture = !bridge_mouse_look_cursor_captured;
    if (firstCapture) {
        *deltaX = *deltaY = 0.0f;
    } else {
        *deltaX = BridgeFreeCameraClamp((float)(cursor.x - center.x), -240.0f, 240.0f);
        *deltaY = BridgeFreeCameraClamp((float)(cursor.y - center.y), -240.0f, 240.0f);
    }
    if (!SetCursorPos(center.x, center.y)) {
        BridgeFirstPersonRestoreMouse();
        return FALSE;
    }
    bridge_mouse_look_cursor_captured = TRUE;
    if (bridge_mouse_look_hide_adjustments == 0) {
        for (unsigned attempt = 0; attempt < 16; ++attempt) {
            int visibility = ShowCursor(FALSE);
            ++bridge_mouse_look_hide_adjustments;
            if (visibility < 0) break;
        }
    }
    return TRUE;
}

static float BridgeFreeCameraDeltaSeconds(void) {
    LARGE_INTEGER now;
    if (!QueryPerformanceCounter(&now) || bridge_free_camera_frequency.QuadPart <= 0) return 1.0f / 60.0f;
    float delta = bridge_free_camera_last_tick.QuadPart > 0
        ? (float)(now.QuadPart - bridge_free_camera_last_tick.QuadPart) /
          (float)bridge_free_camera_frequency.QuadPart
        : 1.0f / 60.0f;
    bridge_free_camera_last_tick = now;
    return BridgeFreeCameraClamp(delta, 0.0f, 0.05f);
}

/* Read the same player/world link used by the instance bounds snapshot.
 * Limit these reads to active free camera or a new chord press. */
static BOOL BridgeFreeCameraReadLevel(DWORD *world, DWORD *levelCrc) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !BridgeLivePlayerReady(base)) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*(DWORD *)(base + 0x517034);
    if (!actor || !BridgeRange(actor, 0x10, FALSE) || *(DWORD *)actor != 0x87D300u) return FALSE;
    BYTE *level = (BYTE *)(uintptr_t)*(DWORD *)(actor + 0x0C);
    if (!level || !BridgeRange(level, 0x10, FALSE) ||
        *(DWORD *)level != (DWORD)(uintptr_t)(base + 0x4A5D08)) return FALSE;
    *world = (DWORD)(uintptr_t)level;
    *levelCrc = *(DWORD *)(level + 0x0C);
    return *levelCrc != 0;
}

static void BridgeFreeCameraDisable(const char *reason) {
    bridge_free_camera_active = FALSE;
    bridge_free_camera_pose_ready = FALSE;
    bridge_free_camera_last_tick.QuadPart = 0;
    bridge_mouse_look_enabled = bridge_first_person_active;
    BridgeFirstPersonRestoreMouse();
    Log("free camera experiment: disabled; %s; follow camera restored", reason);
    BridgeDebugCameraChanged(FALSE);
}

static void BridgeFirstPersonDisable(const char *reason) {
    if (!bridge_first_person_active) return;
    bridge_first_person_active = FALSE;
    bridge_first_person_heading_ready = FALSE;
    bridge_mouse_look_enabled = bridge_free_camera_active;
    bridge_first_person_head_yaw = 0.0f;
    bridge_first_person_head_pitch = 0.0f;
    bridge_free_camera_last_tick.QuadPart = 0;
    BridgeFirstPersonResetMouseLookInput();
    bridge_first_person_eye_offset_ready = FALSE;
    bridge_first_person_smoothing_ready = FALSE;
    bridge_first_person_smoothing_tick.QuadPart = 0;
    bridge_first_person_actor = bridge_first_person_model_key = 0;
    BridgeFirstPersonRestoreMouse();
    Log("first-person camera: disabled; %s; follow camera restored", reason);
    BridgeDebugFirstPersonChanged(FALSE);
    BridgeAnimationRetargetTrackPlayer();
}

static void BridgeFreeCameraCheckMode(void) {
    BOOL down = BridgeFreeCameraKeyDown(VK_CONTROL) && BridgeFreeCameraKeyDown(VK_F10);
    BOOL pressed = down && !bridge_free_camera_toggle_was_down;
    /* Latch physical key state even while unfocused, so alt-tab alone is not a new press. */
    bridge_free_camera_toggle_was_down = down;
    if (pressed && !BridgeFreeCameraGameFocused()) pressed = FALSE;

    if (bridge_first_person_active) {
        DWORD world = 0, levelCrc = 0;
        if (!BridgeFreeCameraReadLevel(&world, &levelCrc) ||
            world != bridge_free_camera_world || levelCrc != bridge_free_camera_level_crc)
            BridgeFirstPersonDisable("gameplay level changed or is no longer ready");
        return;
    }

    if (pressed && bridge_free_camera_active) {
        BridgeFreeCameraDisable("Ctrl+F10");
        return;
    }
    if (!bridge_free_camera_active && !pressed) return;

    DWORD world = 0, levelCrc = 0;
    BOOL ready = BridgeFreeCameraReadLevel(&world, &levelCrc);
    if (bridge_free_camera_active) {
        if (!ready || world != bridge_free_camera_world || levelCrc != bridge_free_camera_level_crc)
            BridgeFreeCameraDisable("gameplay level changed or is no longer ready");
    } else if (ready) {
        bridge_free_camera_world = world;
        bridge_free_camera_level_crc = levelCrc;
        bridge_free_camera_active = TRUE;
        bridge_mouse_look_enabled = TRUE;
        bridge_free_camera_pose_ready = FALSE;
        bridge_free_camera_last_tick.QuadPart = 0;
        Log("free camera experiment: enabled; level=0x%08lx", (unsigned long)levelCrc);
        BridgeDebugCameraChanged(TRUE);
    }
}

static BOOL BridgeFreeCameraVectorIsValid(const BridgeFreeCameraVec3 *vector) {
    return vector && BridgeRange(vector, sizeof(*vector), FALSE) &&
        isfinite(vector->x) && isfinite(vector->y) && isfinite(vector->z);
}

static BOOL BridgeFirstPersonReadPlayerTransform(float transform[16], DWORD *actorOut, DWORD *modelKeyOut) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !BridgeLivePlayerReady(base) ||
        !BridgeRange(base + 0x517034, sizeof(DWORD), FALSE)) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*(DWORD *)(base + 0x517034);
    if (!actor || !BridgeRange(actor, 0x1a0, FALSE) || *(DWORD *)actor != 0x87D300u ||
        !BridgeRange(actor + 0x160, sizeof(float) * 16, FALSE)) return FALSE;
    memcpy(transform, actor + 0x160, sizeof(float) * 16);
    for (unsigned i = 0; i < 16; ++i)
        if (!isfinite(transform[i]) || fabsf(transform[i]) > 100000.0f) return FALSE;
    if (transform[15] < 0.5f || transform[15] > 1.5f) return FALSE;
    if (actorOut) *actorOut = (DWORD)(uintptr_t)actor;
    if (modelKeyOut) *modelKeyOut = *(DWORD *)(actor + 0x130);
    return TRUE;
}

static BOOL BridgeFirstPersonReadAnimatedFaceFrame(DWORD actorAddress,
                                                    BridgeRetargetMatrix *faceFrame,
                                                    DWORD *rigKeyOut, DWORD *boneIndexOut) {
    if (!actorAddress || !faceFrame) return FALSE;
    BYTE *component = (BYTE *)(uintptr_t)actorAddress + BRIDGE_PLAYER_EIDY_OFFSET;
    if (!BridgeRange(component, 0x5C, FALSE)) return FALSE;
    DWORD rigAddress = *(DWORD *)(component + 0x18);
    DWORD paletteAddress = *(DWORD *)(component + 0x04);
    if (!BridgeRange((void *)(uintptr_t)rigAddress, 0x1C, FALSE)) return FALSE;
    BYTE *rig = (BYTE *)(uintptr_t)rigAddress;
    DWORD rigKey = *(DWORD *)(rig + 0x0C);
    DWORD boneCount = *(DWORD *)(rig + 0x18);
    DWORD bonesAddress = *(DWORD *)(rig + 0x14);
    if (!boneCount || boneCount > BRIDGE_RETARGET_MAX_BONES ||
        !BridgeRange((void *)(uintptr_t)paletteAddress, boneCount * 64u, FALSE) ||
        !BridgeRange((void *)(uintptr_t)bonesAddress, boneCount * 0xC0u, FALSE)) return FALSE;

    DWORD faceBoneIndex;
    if (bridge_retarget_profile.active && bridge_retarget_profile.faceBoneEnabled &&
        bridge_retarget_profile.sourceBoneCount == boneCount &&
        bridge_retarget_profile.sourceFaceBoneIndex < boneCount) {
        faceBoneIndex = bridge_retarget_profile.sourceFaceBoneIndex;
    } else if (boneCount == 76 &&
        (rigKey == BRIDGE_HARRY_RIG_KEY || rigKey == BRIDGE_NICOLE_RIG_KEY)) {
        /* Harry and the full Nicole rig have the verified shared 76-bone order;
           Bip01 Head is bone 38 even when no appearance-retarget profile is active. */
        faceBoneIndex = 38;
    } else {
        return FALSE;
    }

    if (rigKeyOut) *rigKeyOut = rigKey;
    if (boneIndexOut) *boneIndexOut = faceBoneIndex;
    bridge_get_bone_frame(component, faceBoneIndex, faceFrame, 1);
    for (int row = 0; row < 4; ++row)
        for (int col = 0; col < 4; ++col)
            if (!isfinite(faceFrame->value[row][col]) ||
                fabsf(faceFrame->value[row][col]) > 100000.0f) return FALSE;
    return TRUE;
}

static void BridgeFirstPersonResetMouseLookInput(void) {
    BridgeFirstPersonRestoreMouse();
}

/* First-person mouse input directly adjusts the active face-bone animation pose.
   It never presses Pitfall's Look key or injects a controller axis. */
static void BridgeFirstPersonTurnPlayer(float heading) {
    float transform[16];
    DWORD actor, model;
    if (!BridgeFirstPersonReadPlayerTransform(transform, &actor, &model)) return;
    /* Only use the Euler candidate when it agrees with the live transform
       and the actor is upright. Traversal poses can have their own heading. */
    if (hypotf(transform[4], transform[5]) < 0.9f || fabsf(transform[6]) > 0.05f ||
        transform[10] < 0.95f) return;
    float *rotation = (float *)(uintptr_t)(actor + 0x140u);
    if (!BridgeRange(rotation, sizeof(float) * 3, TRUE)) return;
    float yaw = rotation[2];
    if (!isfinite(yaw) || fabsf(yaw) > 12.566371f ||
        !isfinite(rotation[0]) || fabsf(rotation[0]) > 0.05f ||
        !isfinite(rotation[1]) || fabsf(rotation[1]) > 0.05f) return;
    float facing = atan2f(transform[5], transform[4]);
    const float fullTurn = 6.283185307f;
    if (fabsf(remainderf(facing - yaw - 1.570796327f, fullTurn)) > 0.08f) return;
    rotation[2] = remainderf(heading - 1.570796327f, fullTurn);
}

static void BridgeFirstPersonPollMouseLookInput(void) {
    if (!bridge_first_person_active || !bridge_mouse_look_enabled ||
        !BridgeFreeCameraGameFocused()) {
        BridgeFirstPersonResetMouseLookInput();
        return;
    }

    float deltaX = 0.0f, deltaY = 0.0f;
    if (!BridgeMouseLookReadDelta(&deltaX, &deltaY)) return;
    const float sensitivity = 0.0035f;
    /* Pitfall uses +Y as forward and +Z as up. Rightward motion turns the
       face toward +X. Moving the mouse up tilts the view up. */
    if (!bridge_first_person_heading_ready) {
        float transform[16];
        DWORD actor, model;
        if (!BridgeFirstPersonReadPlayerTransform(transform, &actor, &model)) return;
        if (hypotf(transform[4], transform[5]) < 0.0001f) return;
        bridge_first_person_heading = atan2f(transform[5], transform[4]);
        bridge_first_person_heading_ready = TRUE;
    }
    bridge_first_person_heading = remainderf(
        bridge_first_person_heading - deltaX * sensitivity, 6.283185307f);
    if (deltaX != 0.0f)
        BridgeFirstPersonTurnPlayer(bridge_first_person_heading);
    bridge_first_person_head_pitch = BridgeFreeCameraClamp(
        bridge_first_person_head_pitch - deltaY * sensitivity, -1.483529864f, 1.483529864f);
}

static BOOL BridgeFirstPersonBeginHeadPoseOverride(void *component, BYTE **slotOut,
                                                    BYTE *savedPose, SIZE_T savedBytes) {
    if (slotOut) *slotOut = NULL;
    if (!bridge_first_person_active || !component || !slotOut || !savedPose ||
        savedBytes < BRIDGE_POSE_STRIDE) return FALSE;
    if (fabsf(bridge_first_person_head_yaw) < 0.0001f &&
        fabsf(bridge_first_person_head_pitch) < 0.0001f) return FALSE;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !BridgeLivePlayerReady(base) ||
        !BridgeRange(base + BRIDGE_PLAYER_ACTOR_RVA, sizeof(DWORD), FALSE)) return FALSE;
    DWORD actorAddress = *(DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!actorAddress ||
        (BYTE *)(uintptr_t)actorAddress + BRIDGE_PLAYER_EIDY_OFFSET != (BYTE *)component ||
        !BridgeRange(component, 0x5C, FALSE)) return FALSE;

    DWORD rigAddress = *(DWORD *)((BYTE *)component + 0x18);
    if (!BridgeRange((void *)(uintptr_t)rigAddress, 0x1C, FALSE)) return FALSE;
    BYTE *rig = (BYTE *)(uintptr_t)rigAddress;
    DWORD rigKey = *(DWORD *)(rig + 0x0C);
    DWORD boneCount = *(DWORD *)(rig + 0x18);
    if (!boneCount || boneCount > BRIDGE_RETARGET_MAX_BONES) return FALSE;

    DWORD faceBone = 0xFFFFFFFFu;
    if (bridge_retarget_profile.active && bridge_retarget_profile.faceBoneEnabled &&
        bridge_retarget_profile.sourceBoneCount == boneCount &&
        bridge_retarget_profile.sourceFaceBoneIndex < boneCount) {
        faceBone = bridge_retarget_profile.sourceFaceBoneIndex;
    } else if (boneCount == 76u &&
        (rigKey == BRIDGE_HARRY_RIG_KEY || rigKey == BRIDGE_NICOLE_RIG_KEY)) {
        faceBone = 38u; /* Verified shared Bip01 Head index. */
    }
    if (faceBone >= boneCount) return FALSE;

    BYTE *pose = (BYTE *)(uintptr_t)BRIDGE_POSE_BUFFER;
    SIZE_T poseLength = (SIZE_T)boneCount * BRIDGE_POSE_STRIDE;
    if (!BridgeRange(pose, poseLength, TRUE)) return FALSE;
    BYTE *slot = pose + (SIZE_T)faceBone * BRIDGE_POSE_STRIDE;
    if (!BridgeRange(slot, BRIDGE_POSE_STRIDE, TRUE)) return FALSE;
    if (!(*(DWORD *)(slot + 0x1C) & 1u)) return FALSE; /* Never activate stale channels. */

    float rotation[4];
    memcpy(rotation, slot, sizeof(rotation));
    if (!BridgeRetargetQuaternionNormalize(rotation)) return FALSE;
    memcpy(savedPose, slot, BRIDGE_POSE_STRIDE);

    float yaw[4] = { 0.0f, 0.0f, sinf(bridge_first_person_head_yaw * 0.5f),
                     cosf(bridge_first_person_head_yaw * 0.5f) };
    /* The camera can look farther than the animated neck can bend. */
    float neckPitch = BridgeFreeCameraClamp(bridge_first_person_head_pitch, -0.45f, 0.45f);
    float pitch[4] = { sinf(neckPitch * 0.5f), 0.0f, 0.0f, cosf(neckPitch * 0.5f) };
    float delta[4], adjusted[4];
    BridgeRetargetQuaternionMultiply(yaw, pitch, delta);
    BridgeRetargetQuaternionMultiply(rotation, delta, adjusted);
    if (!BridgeRetargetQuaternionNormalize(adjusted)) return FALSE;
    memcpy(slot, adjusted, sizeof(adjusted));
    *slotOut = slot;
    return TRUE;
}

static void BridgeFirstPersonEndHeadPoseOverride(BYTE *slot, const BYTE *savedPose) {
    if (slot && savedPose && BridgeRange(slot, BRIDGE_POSE_STRIDE, TRUE))
        memcpy(slot, savedPose, BRIDGE_POSE_STRIDE);
}
static void BridgeFirstPersonSmoothPose(DWORD actorAddress, DWORD modelKey,
                                        BridgeFreeCameraVec3 *position,
                                        float *dx, float *dy, float *dz) {
    if (!position || !dx || !dy || !dz) return;
    LONG amount = BridgeLiveCameraSmoothing();
    LARGE_INTEGER now;
    if (bridge_first_person_smoothing_frequency.QuadPart <= 0)
        QueryPerformanceFrequency(&bridge_first_person_smoothing_frequency);
    BOOL hasClock = bridge_first_person_smoothing_frequency.QuadPart > 0 &&
        QueryPerformanceCounter(&now);
    float alpha = 1.0f;
    if (amount > 0 && hasClock && bridge_first_person_smoothing_ready &&
        bridge_first_person_smoothing_actor == actorAddress &&
        bridge_first_person_smoothing_model == modelKey &&
        bridge_first_person_smoothing_tick.QuadPart > 0) {
        float delta = (float)(now.QuadPart - bridge_first_person_smoothing_tick.QuadPart) /
            (float)bridge_first_person_smoothing_frequency.QuadPart;
        delta = BridgeFreeCameraClamp(delta, 0.0f, 0.1f);
        float timeConstant = 0.5f * (float)amount / 100.0f;
        alpha = timeConstant > 0.0f ? 1.0f - expf(-delta / timeConstant) : 1.0f;
    }

    if (amount > 0 && bridge_first_person_smoothing_ready &&
        bridge_first_person_smoothing_actor == actorAddress &&
        bridge_first_person_smoothing_model == modelKey) {
        position->z = bridge_first_person_smoothed_position.z +
            (position->z - bridge_first_person_smoothed_position.z) * alpha;
    }
    bridge_first_person_smoothed_position = *position;
    bridge_first_person_smoothing_actor = actorAddress;
    bridge_first_person_smoothing_model = modelKey;
    bridge_first_person_smoothing_ready = TRUE;
    bridge_first_person_smoothing_tick.QuadPart = hasClock ? now.QuadPart : 0;
}

static BOOL BridgeFirstPersonBuildPose(const BridgeFreeCameraVec3 *eye,
                                       const BridgeFreeCameraVec3 *target,
                                       float transform[16],
                                       BridgeFreeCameraVec3 *head,
                                       BridgeFreeCameraVec3 *lookTarget) {
    DWORD actorAddress = 0, modelKey = 0;
    if (!BridgeFirstPersonReadPlayerTransform(transform, &actorAddress, &modelKey)) return FALSE;
    /* The actor transform uses local +Y as forward. The stock follow-camera ray
       points from behind Harry toward him, so using target-eye put first person
       above and behind the face. Build the view from the player-facing axis. */
    float dx = transform[4], dy = transform[5], dz = 0.0f;
    float length = sqrtf(dx * dx + dy * dy);
    if (!isfinite(length) || length < 0.0001f) return FALSE;
    dx /= length; dy /= length;
    if (bridge_first_person_heading_ready) {
        bridge_first_person_head_yaw = BridgeFreeCameraClamp(
            remainderf(bridge_first_person_heading - atan2f(dy, dx), 6.283185307f),
            -0.70f, 0.70f);
    }

    __attribute__((aligned(16))) BridgeRetargetMatrix faceFrame;
    BOOL faceFrameValid = FALSE;
    DWORD faceRigKey = 0, faceBoneIndex = 0xFFFFFFFFu;
    if (BridgeFirstPersonReadAnimatedFaceFrame(actorAddress, &faceFrame,
                                                &faceRigKey, &faceBoneIndex)) {
        float fx = faceFrame.value[1][0], fy = faceFrame.value[1][1], fz = faceFrame.value[1][2];
        float faceLength = sqrtf(fx * fx + fy * fy + fz * fz);
        faceFrameValid = isfinite(faceLength) && faceLength > 0.0001f &&
            isfinite(faceFrame.value[3][0]) && isfinite(faceFrame.value[3][1]) &&
            isfinite(faceFrame.value[3][2]);
        if (faceFrameValid) {
            dx = fx / faceLength;
            dy = fy / faceLength;
            dz = fz / faceLength;
        }
    }

    float rootZ = transform[14];
    if (!bridge_first_person_eye_offset_ready || actorAddress != bridge_first_person_actor ||
        modelKey != bridge_first_person_model_key) {
        float focusHeight = target->z - rootZ;
        if (!isfinite(focusHeight) || focusHeight < 1.0f || focusHeight > 18.0f) focusHeight = 6.0f;
        /* Place the eye within the head, with a short forward offset beyond the face. */
        bridge_first_person_eye_offset = BridgeFreeCameraClamp(focusHeight * 0.68f, 1.2f, 9.0f);
        bridge_first_person_actor = actorAddress;
        bridge_first_person_model_key = modelKey;
        bridge_first_person_eye_offset_ready = TRUE;
    }
    if (faceFrameValid) {
        head->x = faceFrame.value[3][0];
        head->y = faceFrame.value[3][1];
        head->z = faceFrame.value[3][2];
    } else {
        head->x = transform[12];
        head->y = transform[13];
        head->z = rootZ + bridge_first_person_eye_offset;
    }
    BridgeFreeCameraVec3 rawHead = *head;
    BridgeFirstPersonSmoothPose(actorAddress, modelKey, head, &dx, &dy, &dz);

    /* Keep the eye beyond the moving face pivot. Only the vertical head motion
       is smoothed; horizontal movement and facing stay locked to the live pose. */
    float anchorDx = dx, anchorDy = dy;
    if (faceFrameValid) {
        head->x += anchorDx * 0.90f;
        head->y += anchorDy * 0.90f;
        head->z -= 0.06f;
    } else {
        head->x += anchorDx * 0.52f;
        head->y += anchorDy * 0.52f;
    }

    /* Keep animation and movement-driven body turns out of the view yaw.
       Otherwise camera-relative steering can feed its own output back every frame. */
    if (bridge_first_person_heading_ready) {
        /* Animation controls the eye position. Mouse input owns view pitch
           so individual running poses cannot nod the camera. */
        dz = sinf(bridge_first_person_head_pitch);
        float horizontal = cosf(bridge_first_person_head_pitch);
        dx = cosf(bridge_first_person_heading) * horizontal;
        dy = sinf(bridge_first_person_heading) * horizontal;
    }
    lookTarget->x = head->x + dx * 24.0f;
    lookTarget->y = head->y + dy * 24.0f;
    lookTarget->z = head->z + dz * 24.0f;

    /* A small trace lets the next traversal run distinguish a stale actor root
       from a stale skeletal pose without logging every rendered camera call. */
    static DWORD lastTrackingTraceTick;
    DWORD now = GetTickCount();
    if ((DWORD)(now - lastTrackingTraceTick) >= 500u) {
        Log("first-person tracking: actor=%08lx model=%08lx rig=%08lx bone=%lu boneValid=%u smoothing=%ld root=(%.3f,%.3f,%.3f) rawHead=(%.3f,%.3f,%.3f) cameraHead=(%.3f,%.3f,%.3f) stockEye=(%.3f,%.3f,%.3f) stockTarget=(%.3f,%.3f,%.3f)",
            (unsigned long)actorAddress, (unsigned long)modelKey,
            (unsigned long)faceRigKey, (unsigned long)faceBoneIndex,
            (unsigned)faceFrameValid, (long)BridgeLiveCameraSmoothing(),
            transform[12], transform[13], transform[14],
            rawHead.x, rawHead.y, rawHead.z, head->x, head->y, head->z,
            eye->x, eye->y, eye->z, target->x, target->y, target->z);
        lastTrackingTraceTick = now;
    }
    return BridgeFreeCameraVectorIsValid(head) && BridgeFreeCameraVectorIsValid(lookTarget);
}

static void BridgeFreeCameraInitialize(const BridgeFreeCameraVec3 *eye,
                                       const BridgeFreeCameraVec3 *target,
                                       const BridgeFreeCameraVec3 *up) {
    float dx = target->x - eye->x;
    float dy = target->y - eye->y;
    float dz = target->z - eye->z;
    float length = sqrtf(dx * dx + dy * dy + dz * dz);
    bridge_free_camera_position = *eye;
    if (length > 0.0001f) {
        bridge_free_camera_yaw = atan2f(dy, dx);
        bridge_free_camera_pitch = asinf(BridgeFreeCameraClamp(dz / length, -1.0f, 1.0f));
    } else {
        bridge_free_camera_yaw = 0.0f;
        bridge_free_camera_pitch = 0.0f;
    }
    if (up && BridgeFreeCameraVectorIsValid(up) &&
        (fabsf(up->x) + fabsf(up->y) + fabsf(up->z)) > 0.0001f)
        bridge_free_camera_up = *up;
    bridge_free_camera_pose_ready = TRUE;
}

static void BridgeFreeCameraUpdatePose(void) {
    BOOL focused = BridgeFreeCameraGameFocused();
    float delta = BridgeFreeCameraDeltaSeconds();
    if (!focused || delta <= 0.0f) { BridgeFirstPersonRestoreMouse(); return; }

    const float turnRate = 1.4f;
    /* Reverse the matrix yaw sign so the installed bindings turn toward the
     * named direction from the player's view: E = Look Left, Q = Look Right. */
    float turn = (BridgeFreeCameraKeyDown('Q') ? 1.0f : 0.0f) -
                 (BridgeFreeCameraKeyDown('E') ? 1.0f : 0.0f);
    float tilt = (BridgeFreeCameraKeyDown('R') ? 1.0f : 0.0f) -
                 (BridgeFreeCameraKeyDown('F') ? 1.0f : 0.0f);
    bridge_free_camera_yaw += turn * turnRate * delta;
    bridge_free_camera_pitch = BridgeFreeCameraClamp(
        bridge_free_camera_pitch + tilt * turnRate * delta, -1.45f, 1.45f);
    if (bridge_mouse_look_enabled) {
        float mouseX = 0.0f, mouseY = 0.0f;
        if (BridgeMouseLookReadDelta(&mouseX, &mouseY)) {
            bridge_free_camera_yaw -= mouseX * 0.0035f;
            bridge_free_camera_pitch = BridgeFreeCameraClamp(
                bridge_free_camera_pitch - mouseY * 0.0035f, -1.45f, 1.45f);
        }
    } else BridgeFirstPersonRestoreMouse();

    float forward = (BridgeFreeCameraKeyDown('I') ? 1.0f : 0.0f) -
                    (BridgeFreeCameraKeyDown('K') ? 1.0f : 0.0f);
    float strafe = (BridgeFreeCameraKeyDown('J') ? 1.0f : 0.0f) -
                   (BridgeFreeCameraKeyDown('L') ? 1.0f : 0.0f);
    float vertical = (BridgeFreeCameraKeyDown('O') ? 1.0f : 0.0f) -
                     (BridgeFreeCameraKeyDown('U') ? 1.0f : 0.0f);
    float moveLength = sqrtf(forward * forward + strafe * strafe + vertical * vertical);
    if (moveLength > 1.0f) {
        forward /= moveLength;
        strafe /= moveLength;
        vertical /= moveLength;
    }

    /* The previous default moved roughly ten times too quickly for inspection. */
    float speed = BridgeFreeCameraKeyDown(VK_SHIFT) ? 10.0f : 2.5f;
    float horizontal = cosf(bridge_free_camera_yaw);
    float lateral = sinf(bridge_free_camera_yaw);
    bridge_free_camera_position.x += (horizontal * forward - lateral * strafe) * speed * delta;
    bridge_free_camera_position.y += (lateral * forward + horizontal * strafe) * speed * delta;
    bridge_free_camera_position.z += vertical * speed * delta;
}

/* __fastcall preserves the original thiscall's ECX self and callee stack cleanup. */
static void *__attribute__((fastcall)) BridgeFreeCameraMatrixHook(
    void *self, void *unusedEdx,
    const BridgeFreeCameraVec3 *eye, const BridgeFreeCameraVec3 *target,
    const BridgeFreeCameraVec3 *up) {
    (void)unusedEdx;
    if (!bridge_free_camera_original)
        return self;

    BridgeFreeCameraCheckMode();
    if (!BridgeRange(self, 16 * sizeof(float), TRUE) ||
        !BridgeFreeCameraVectorIsValid(eye) || !BridgeFreeCameraVectorIsValid(target) ||
        !BridgeFreeCameraVectorIsValid(up))
        return bridge_free_camera_original(self, eye, target, up);

    if (bridge_first_person_active) {
        float transform[16];
        BridgeFreeCameraVec3 head, firstPersonTarget;
        if (BridgeFirstPersonBuildPose(eye, target, transform, &head, &firstPersonTarget))
            return bridge_free_camera_original(self, &head, &firstPersonTarget, up);
        return bridge_free_camera_original(self, eye, target, up);
    }
    if (!bridge_free_camera_active) return bridge_free_camera_original(self, eye, target, up);

    if (!bridge_free_camera_pose_ready) BridgeFreeCameraInitialize(eye, target, up);
    BridgeFreeCameraUpdatePose();

    BridgeFreeCameraVec3 freeTarget = {
        bridge_free_camera_position.x + cosf(bridge_free_camera_pitch) * cosf(bridge_free_camera_yaw),
        bridge_free_camera_position.y + cosf(bridge_free_camera_pitch) * sinf(bridge_free_camera_yaw),
        bridge_free_camera_position.z + sinf(bridge_free_camera_pitch)
    };
    return bridge_free_camera_original(self, &bridge_free_camera_position, &freeTarget,
                                       &bridge_free_camera_up);
}

static BOOL BridgeInstallFreeCameraExperiment(void) {
    if (bridge_free_camera_original) return TRUE;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    static const BYTE callA[] = { 0xE8, 0xC1, 0x49, 0x2A, 0x00 };
    static const BYTE callB[] = { 0xE8, 0x97, 0x49, 0x2A, 0x00 };
    static const BYTE matrixPrologue[] = {
        0x55, 0x8B, 0xEC, 0x81, 0xEC, 0xA4, 0x00, 0x00, 0x00, 0x89, 0x8D, 0x5C, 0xFF, 0xFF, 0xFF
    };
    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) {
        Log("free camera experiment: skipped; executable fingerprint does not match the measured PC game");
        return FALSE;
    }
    if (!BridgeRange(base + 0x49B9A, sizeof(callA), FALSE) ||
        memcmp(base + 0x49B9A, callA, sizeof(callA)) != 0 ||
        !BridgeRange(base + 0x49BC4, sizeof(callB), FALSE) ||
        memcmp(base + 0x49BC4, callB, sizeof(callB)) != 0 ||
        !BridgeRange(base + 0x2EE560, sizeof(matrixPrologue), FALSE) ||
        memcmp(base + 0x2EE560, matrixPrologue, sizeof(matrixPrologue)) != 0) {
        Log("free camera experiment: skipped; camera call sites or matrix routine signature changed");
        return FALSE;
    }

    HMODULE resident = NULL;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                            (LPCWSTR)(uintptr_t)BridgeFreeCameraMatrixHook, &resident)) {
        Log("free camera experiment: skipped; could not pin the helper callbacks");
        return FALSE;
    }

    BYTE *first = base + 0x49B9A;
    BYTE *second = base + 0x49BC4;
    DWORD firstProtection = 0, secondProtection = 0;
    if (!VirtualProtect(first, sizeof(callA), PAGE_EXECUTE_READWRITE, &firstProtection)) {
        Log("free camera experiment: skipped; could not make the first call site writable");
        return FALSE;
    }
    if (!VirtualProtect(second, sizeof(callB), PAGE_EXECUTE_READWRITE, &secondProtection)) {
        DWORD ignored;
        VirtualProtect(first, sizeof(callA), firstProtection, &ignored);
        Log("free camera experiment: skipped; could not make the second call site writable");
        return FALSE;
    }

    bridge_free_camera_original = (BridgeFreeCameraMatrixFn)(uintptr_t)0x6EE560;
    const uintptr_t hookAddress = (uintptr_t)BridgeFreeCameraMatrixHook;
    int32_t firstRelative = (int32_t)(hookAddress - ((uintptr_t)first + 5));
    int32_t secondRelative = (int32_t)(hookAddress - ((uintptr_t)second + 5));
    first[0] = second[0] = 0xE8;
    memcpy(first + 1, &firstRelative, sizeof(firstRelative));
    memcpy(second + 1, &secondRelative, sizeof(secondRelative));
    FlushInstructionCache(GetCurrentProcess(), first, sizeof(callA));
    FlushInstructionCache(GetCurrentProcess(), second, sizeof(callB));
    DWORD ignored;
    VirtualProtect(second, sizeof(callB), secondProtection, &ignored);
    VirtualProtect(first, sizeof(callA), firstProtection, &ignored);

    QueryPerformanceFrequency(&bridge_free_camera_frequency);
    Log("free camera experiment: installed on verified eye/target/up matrix calls; Ctrl+F10 toggles in-game");
    return TRUE;
}

#endif
