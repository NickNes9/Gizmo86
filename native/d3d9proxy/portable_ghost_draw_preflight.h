/* Compiled only by the opt-in native preflight check. No shipping setting,
 * command, transport or live writer binds the context. Use this seam only after
 * identifying and testing the world-placement source for this exact draw. */
#include "portable_ghost_capture.h"

typedef struct BridgeGhostVerifiedWorldFrame {
    uint32_t engineFrame, levelCrc, visitOrdinal;
    int64_t runTicks, visitStartTicks;
    BOOL available;
    float worldRoot[BRIDGE_GHOST_MATRIX_FLOATS];
} BridgeGhostVerifiedWorldFrame;

typedef struct BridgeGhostNativeCapture {
    BridgeGhostPoseQueue *queue;
    DWORD producerThreadId;
    /* Must be populated for this draw by the owning game thread. It is not
     * sourced from a recording, a setting, a pointer in IPC or disk input. */
    BridgeGhostVerifiedWorldFrame worldFrame;
} BridgeGhostNativeCapture;

/* Deliberately null until the independent root/clock/lifecycle producer is
 * proven and the bounded handoff is connected. Lifetime must span the draw. */
static BridgeGhostNativeCapture *bridge_ghost_native_capture;

static BOOL BridgeGhostNativeCaptureReady(void) {
    return bridge_ghost_native_capture && bridge_ghost_native_capture->queue &&
        BridgeGhostPoseFailure(bridge_ghost_native_capture->queue) == BRIDGE_GHOST_ACCEPTED &&
        bridge_ghost_native_capture->producerThreadId == GetCurrentThreadId();
}

static void BridgeGhostNativeObserveFinalDraw(BYTE *base, DWORD actorAddress,
    DWORD actorModel, DWORD actorKey, DWORD componentRig, DWORD componentRigKey,
    DWORD componentRigBones, DWORD engineFrame, BOOL nativeRetargetActive,
    BOOL paletteRouted, const void *model, const void *matrices, DWORD boneCount) {
    if (!BridgeGhostNativeCaptureReady()) return;
    BridgeGhostNativeCapture *capture = bridge_ghost_native_capture;
    const BridgeGhostVerifiedWorldFrame *frame = &capture->worldFrame;
    DWORD levelCrc = BridgeLiveGhostReadLevelCrc(base, actorAddress);

    /* Actor appearance and final render resource must independently agree.
     * Don't reuse the model key read before substituting the cinematic model. */
    if (!frame->available || frame->engineFrame != engineFrame ||
        !levelCrc || frame->levelCrc != levelCrc || !model ||
        (uintptr_t)model != (uintptr_t)actorModel || !BridgeRange(model, 0x10, FALSE) ||
        *(const DWORD *)model != 0x8A5B4Cu || !actorKey) {
        BridgeGhostPoseAbort(capture->queue, BRIDGE_GHOST_UNSUPPORTED);
        return;
    }
    const DWORD finalModelKey = *(const DWORD *)((const BYTE *)model + 0x0C);

    /* A routed palette describes the target rig, not the animation component's
     * source rig. Recheck the effective resource on the actual render path. */
    const DWORD rigAddress = nativeRetargetActive ? bridge_stclair_render_rig : componentRig;
    const DWORD rigKey = nativeRetargetActive ? bridge_retarget_profile.renderRigKey : componentRigKey;
    const DWORD rigBones = nativeRetargetActive ? bridge_retarget_profile.targetBoneCount : componentRigBones;
    if (actorKey != finalModelKey || (nativeRetargetActive && !paletteRouted) ||
        !rigKey || !boneCount || boneCount > BRIDGE_GHOST_MAX_BONES || rigBones != boneCount ||
        !BridgeAnimationRetargetIsRig(rigAddress, rigKey, rigBones) ||
        !matrices || !BridgeRange(matrices, (SIZE_T)boneCount * BRIDGE_LIVE_GHOST_MATRIX_BYTES, FALSE)) {
        BridgeGhostPoseAbort(capture->queue, BRIDGE_GHOST_UNSUPPORTED);
        return;
    }

    const BridgeGhostFinalDraw finalDraw = {
        .runTicks = frame->runTicks,
        .visitStartTicks = frame->visitStartTicks,
        .engineFrame = engineFrame,
        .levelCrc = levelCrc,
        .visitOrdinal = frame->visitOrdinal,
        .actorCharacterKey = actorKey,
        .finalModelKey = finalModelKey,
        .componentRigKey = componentRigKey,
        .componentBoneCount = componentRigBones,
        .effectiveRigKey = rigKey,
        .effectiveBoneCount = rigBones,
        .finalBoneCount = boneCount,
        .verified = BRIDGE_GHOST_PROOF_ALL,
        .poseWasRetargeted = nativeRetargetActive != FALSE,
        .worldRoot = frame->worldRoot,
        .skinPalette = (const float *)matrices
    };
    (void)BridgeGhostPosePublish(capture->queue, &finalDraw);
}
