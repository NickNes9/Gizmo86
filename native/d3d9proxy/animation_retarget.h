/* Player-only animation pose retargeting for the verified PC executable.
 * StClair keeps the player's gameplay rig and receives a separate render palette.
 * The hook is installed by cloning the player's embedded EIDYModel two-entry table;
 * NPCs and other EIDYModel instances keep the game's original table. */
#include <stdint.h>
#include <string.h>
#include <math.h>
#include <float.h>

#define BRIDGE_RETARGET_MAGIC "GZRT"
#define BRIDGE_RETARGET_VERSION 1
#define BRIDGE_RETARGET_HEADER_BYTES 20
#define BRIDGE_RETARGET_NATIVE_RIG_VERSION 2
#define BRIDGE_RETARGET_ROOT_MOTION_VERSION 3
#define BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES 28
#define BRIDGE_RETARGET_GROUND_CONTACT_VERSION 4
#define BRIDGE_RETARGET_GROUND_CONTACT_OFFSET_BYTES 4
#define BRIDGE_RETARGET_DYNAMIC_CONTACT_VERSION 5
#define BRIDGE_RETARGET_ROSTER_RIG_VERSION 6
#define BRIDGE_RETARGET_ROSTER_GROUND_VERSION 7
#define BRIDGE_RETARGET_ROSTER_SOLE_VERSION 8
#define BRIDGE_RETARGET_ROSTER_FACE_VERSION 9
#define BRIDGE_RETARGET_ROSTER_FACING_CORRECTION_RADIANS (-1.57079632679489661923f)
#define BRIDGE_RETARGET_CONTACT_POINT_COUNT 4
#define BRIDGE_RETARGET_CONTACT_POINT_BYTES 24
#define BRIDGE_RETARGET_DYNAMIC_CONTACT_BYTES 100
#define BRIDGE_RETARGET_MAX_BONES 128
#define BRIDGE_RETARGET_MAX_MAPPINGS 128
#define BRIDGE_RETARGET_BONE_BYTES 32
#define BRIDGE_RETARGET_BONE_FIXED_ROOT 0x0001u
#define BRIDGE_RETARGET_BONE_DIRECT_CHANNEL 0x0002u
#define BRIDGE_RETARGET_BONE_IGNORE_ANIMATION 0x0004u
#define BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_ROOT 0x0008u
#define BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END 0x0010u
#define BRIDGE_RETARGET_BONE_CONTACT 0x0020u
#define BRIDGE_RETARGET_BONE_PLACEMENT_ROOT 0x0040u
#define BRIDGE_RETARGET_BONE_ROOT_MOTION 0x0080u
#define BRIDGE_RETARGET_BONE_CENTER_PIVOT 0x0100u
#define BRIDGE_RETARGET_BONE_FACING_TOE_LEFT 0x0200u
#define BRIDGE_RETARGET_BONE_FACING_TOE_RIGHT 0x0400u
#define BRIDGE_RETARGET_BONE_FACING_CLAVICLE_LEFT 0x0800u
#define BRIDGE_RETARGET_BONE_FACING_CLAVICLE_RIGHT 0x1000u
#define BRIDGE_RETARGET_BONE_FACING_THIGH_LEFT 0x2000u
#define BRIDGE_RETARGET_BONE_FACING_THIGH_RIGHT 0x4000u

#define BRIDGE_PLAYER_ACTOR_RVA 0x517034u
#define BRIDGE_PLAYER_ACTOR_VTABLE 0x0087D300u
#define BRIDGE_PLAYER_EIDY_OFFSET 0x0B4u
#define BRIDGE_EIDY_TYPE_TABLE 0x008A5884u
#define BRIDGE_EIDY_MATRIX_BUILD 0x0061B860u
#define BRIDGE_EIDY_MODEL_DRAW 0x00622630u
#define BRIDGE_EIDY_MODEL_DRAW_CALL 0x0061E193u
#define BRIDGE_EIDY_PIECE_DRAW 0x0060FC40u
#define BRIDGE_EIDY_BUILD_SIGNATURE_BYTES 12
#define BRIDGE_POSE_BUFFER 0x00917940u
#define BRIDGE_POSE_STRIDE 0x30u
#define BRIDGE_STCLAIR_RIG_KEY 0x035980CAu
#define BRIDGE_STCLAIR_RIG_BONES 64u
#define BRIDGE_STCLAIR_RENDER_ROOT_BONE 1u /* ?Bip01; bone 0 is only ?_Scene Root */
#define BRIDGE_STCLAIR_RENDER_ROOT_YAW_Z -0.7071067812f
#define BRIDGE_STCLAIR_RENDER_ROOT_YAW_W 0.7071067812f
#define BRIDGE_STCLAIR_RIG_VTABLE 0x008A6258u
#define BRIDGE_STCLAIR_MANAGER 0x0091EB78u
#define BRIDGE_STCLAIR_MANAGER_VTABLE 0x008A6240u
#define BRIDGE_STCLAIR_MANAGER_REGISTRATION 0x0091EBF0u
#define BRIDGE_CHARACTER_GET_RESOURCE 0x00621120u
#define BRIDGE_CHARACTER_RELEASE 0x006180B0u
#define BRIDGE_STCLAIR_MODEL_KEY BRIDGE_STCLAIR_RIG_KEY
#define BRIDGE_HARRY_RIG_KEY 0x780BF795u
#define BRIDGE_NICOLE_RIG_KEY 0x7BBEDDE3u

#pragma pack(push, 1)
typedef struct BridgeRetargetHeader {
    char magic[4];
    uint16_t version;
    uint16_t headerBytes;
    uint32_t targetResourceKey;
    uint16_t sourceBoneCount;
    uint16_t targetBoneCount;
    uint16_t mappingCount;
    uint16_t reserved;
} BridgeRetargetHeader;

typedef struct BridgeRetargetEntry {
    uint16_t sourceIndex;
    uint16_t targetIndex;
    float translationScale;
} BridgeRetargetEntry;

typedef struct BridgeRetargetBone {
    int16_t parentIndex;
    uint16_t flags;
    float position[3];
    float rotation[4];
} BridgeRetargetBone;

typedef struct BridgeRetargetContactPoint {
    float position[3];
    uint16_t boneIndices[4];
    uint8_t weights[4];
} BridgeRetargetContactPoint;
#pragma pack(pop)

typedef struct BridgeRetargetProfile {
    BOOL active;
    uint32_t targetResourceKey;
    uint16_t sourceBoneCount;
    uint16_t targetBoneCount;
    uint16_t mappingCount;
    uint16_t version;
    float motionStrength;
    uint32_t renderRigKey;
    float renderYawZ;
    float renderYawW;
    BOOL rootMotionEnabled;
    BOOL groundContactOffsetEnabled;
    BOOL dynamicGroundContactEnabled;
    BOOL faceBoneEnabled;
    uint16_t sourceFaceBoneIndex;
    float groundContactOffsetZ;
    float sourceGroundPlaneOffsetZ;
    float sourceRootNeutralRotation[4];
    float sourceRootNeutralTranslation[3];
    BridgeRetargetEntry entries[BRIDGE_RETARGET_MAX_MAPPINGS];
    float sourceRotationRatios[BRIDGE_RETARGET_MAX_BONES];
    BridgeRetargetBone sourceBones[BRIDGE_RETARGET_MAX_BONES];
    BridgeRetargetBone targetBones[BRIDGE_RETARGET_MAX_BONES];
    BridgeRetargetContactPoint contactPoints[BRIDGE_RETARGET_CONTACT_POINT_COUNT];
} BridgeRetargetProfile;

static BridgeRetargetProfile bridge_retarget_profile;

static void BridgeRetargetQuaternionMultiply(const float left[4], const float right[4],
                                             float output[4]) {
    float result[4];
    result[0] = left[3] * right[0] + left[0] * right[3] + left[1] * right[2] - left[2] * right[1];
    result[1] = left[3] * right[1] - left[0] * right[2] + left[1] * right[3] + left[2] * right[0];
    result[2] = left[3] * right[2] + left[0] * right[1] - left[1] * right[0] + left[2] * right[3];
    result[3] = left[3] * right[3] - left[0] * right[0] - left[1] * right[1] - left[2] * right[2];
    memcpy(output, result, sizeof(result));
}

static BOOL BridgeRetargetQuaternionNormalize(float quaternion[4]) {
    float length = sqrtf(quaternion[0] * quaternion[0] + quaternion[1] * quaternion[1] +
                         quaternion[2] * quaternion[2] + quaternion[3] * quaternion[3]);
    if (!(length > 1e-8f) || !isfinite(length)) return FALSE;
    for (int axis = 0; axis < 4; ++axis) quaternion[axis] /= length;
    if (quaternion[3] < 0.0f)
        for (int axis = 0; axis < 4; ++axis) quaternion[axis] = -quaternion[axis];
    return TRUE;
}

static int BridgeRetargetAncestorDepth(const BridgeRetargetBone *bones, uint16_t count,
                                       int ancestor, int child) {
    if (ancestor < 0 || ancestor >= count || child < 0 || child >= count) return -1;
    int depth = 0;
    int current = child;
    while (current >= 0 && current < count && depth <= count) {
        if (current == ancestor) return depth;
        current = bones[current].parentIndex;
        ++depth;
    }
    return -1;
}

static int BridgeRetargetCollapsedSegmentRootIndex(const BridgeRetargetProfile *profile,
                                                    uint16_t endIndex) {
    if (endIndex >= profile->sourceBoneCount) return -1;
    int current = profile->sourceBones[endIndex].parentIndex;
    while (current >= 0 && current < profile->sourceBoneCount) {
        if (profile->sourceBones[current].flags & BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_ROOT)
            return current;
        current = profile->sourceBones[current].parentIndex;
    }
    return -1;
}

/* Returns the end-to-root path, including both endpoints. */
static int BridgeRetargetCollapsedSegmentPath(const BridgeRetargetProfile *profile,
                                               int rootIndex, uint16_t endIndex,
                                               uint16_t path[BRIDGE_RETARGET_MAX_BONES]) {
    if (rootIndex < 0 || rootIndex >= profile->sourceBoneCount ||
        endIndex >= profile->sourceBoneCount) return -1;
    int count = 0;
    int current = (int)endIndex;
    while (current >= 0 && current < profile->sourceBoneCount &&
           count < BRIDGE_RETARGET_MAX_BONES) {
        path[count++] = (uint16_t)current;
        if (current == rootIndex) return count;
        current = profile->sourceBones[current].parentIndex;
    }
    return -1;
}

static int BridgeRetargetSourceForTarget(uint16_t targetIndex, float *translationScale) {
    for (uint16_t index = 0; index < bridge_retarget_profile.mappingCount; ++index) {
        BridgeRetargetEntry *entry = &bridge_retarget_profile.entries[index];
        if (entry->targetIndex == targetIndex) {
            if (translationScale) *translationScale = entry->translationScale;
            return entry->sourceIndex;
        }
    }
    return -1;
}

/* The game uses model-space pivot deformation deltas, not bind-local rotations.
   Hamilton products reverse row-matrix products: R(p*q) = R(q)*R(p).
   Therefore source global q = parentGlobal * local, and target local q =
   inverse(targetParentGlobal) * desiredGlobal. Never transfer source affine
   translations: they contain source pivot offsets and dislocate the target. */
static void BridgeRetargetInverseQuaternion(const float q[4], float inverse[4]) {
    inverse[0] = -q[0]; inverse[1] = -q[1]; inverse[2] = -q[2]; inverse[3] = q[3];
}

static void BridgeRetargetRotatePoint(const float q[4], const float point[3], float out[3]) {
    float v[4] = { point[0], point[1], point[2], 0.0f }, inverse[4], first[4], result[4];
    BridgeRetargetInverseQuaternion(q, inverse);
    BridgeRetargetQuaternionMultiply(q, v, first);
    BridgeRetargetQuaternionMultiply(first, inverse, result);
    memcpy(out, result, 3 * sizeof(float));
}

static BOOL BridgeRetargetMeasureFacingPair(const BridgeRetargetProfile *profile,
    uint16_t sourceLeftFlag, uint16_t sourceRightFlag,
    uint16_t targetLeftFlag, uint16_t targetRightFlag,
    float *sine, float *cosine) {
    int sourceLeft = -1, sourceRight = -1, targetLeft = -1, targetRight = -1;
    for (uint16_t i = 0; i < profile->mappingCount; ++i) {
        const BridgeRetargetEntry *entry = &profile->entries[i];
        uint16_t sourceFlags = profile->sourceBones[entry->sourceIndex].flags;
        uint16_t targetFlags = profile->targetBones[entry->targetIndex].flags;
        if (sourceFlags & sourceLeftFlag) {
            if (!(targetFlags & targetLeftFlag) || sourceLeft >= 0) return FALSE;
            sourceLeft = entry->sourceIndex; targetLeft = entry->targetIndex;
        }
        if (sourceFlags & sourceRightFlag) {
            if (!(targetFlags & targetRightFlag) || sourceRight >= 0) return FALSE;
            sourceRight = entry->sourceIndex; targetRight = entry->targetIndex;
        }
        if ((targetFlags & targetLeftFlag) && !(sourceFlags & sourceLeftFlag)) return FALSE;
        if ((targetFlags & targetRightFlag) && !(sourceFlags & sourceRightFlag)) return FALSE;
    }
    if (sourceLeft < 0 || sourceRight < 0 || targetLeft < 0 || targetRight < 0) return FALSE;
    const float *sl = profile->sourceBones[sourceLeft].position;
    const float *sr = profile->sourceBones[sourceRight].position;
    const float *tl = profile->targetBones[targetLeft].position;
    const float *tr = profile->targetBones[targetRight].position;
    float sx = sr[0] - sl[0], sy = sr[1] - sl[1];
    float tx = tr[0] - tl[0], ty = tr[1] - tl[1];
    float lengths = hypotf(sx, sy) * hypotf(tx, ty);
    if (!(lengths > 1e-8f) || !isfinite(lengths)) return FALSE;
    *sine = (tx * sy - ty * sx) / lengths;
    *cosine = (tx * sx + ty * sy) / lengths;
    return isfinite(*sine) && isfinite(*cosine);
}

/* V6 preserves the established toe-axis estimate. V7 averages the measured
   lateral axes of toes, thighs, and clavicles so a single unusual foot layout
   cannot flip the native mesh's facing. */
static BOOL BridgeRetargetMeasureRosterYaw(BridgeRetargetProfile *profile) {
    float sineSum = 0.0f, cosineSum = 0.0f;
    unsigned axisCount = 0;
    if (profile->version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION) {
        static const uint16_t axes[][4] = {
            {BRIDGE_RETARGET_BONE_FACING_TOE_LEFT, BRIDGE_RETARGET_BONE_FACING_TOE_RIGHT,
             BRIDGE_RETARGET_BONE_FACING_TOE_LEFT, BRIDGE_RETARGET_BONE_FACING_TOE_RIGHT},
            {BRIDGE_RETARGET_BONE_FACING_CLAVICLE_LEFT, BRIDGE_RETARGET_BONE_FACING_CLAVICLE_RIGHT,
             BRIDGE_RETARGET_BONE_FACING_CLAVICLE_LEFT, BRIDGE_RETARGET_BONE_FACING_CLAVICLE_RIGHT},
            {BRIDGE_RETARGET_BONE_FACING_THIGH_LEFT, BRIDGE_RETARGET_BONE_FACING_THIGH_RIGHT,
             BRIDGE_RETARGET_BONE_FACING_THIGH_LEFT, BRIDGE_RETARGET_BONE_FACING_THIGH_RIGHT}
        };
        for (unsigned i = 0; i < ARRAYSIZE(axes); ++i) {
            float sine = 0.0f, cosine = 0.0f;
            if (!BridgeRetargetMeasureFacingPair(profile, axes[i][0], axes[i][1],
                                                 axes[i][2], axes[i][3], &sine, &cosine))
                continue;
            sineSum += sine;
            cosineSum += cosine;
            ++axisCount;
        }
        if (!axisCount || hypotf(sineSum, cosineSum) < 1e-5f) return FALSE;
    } else {
        const BridgeRetargetEntry *pair[2];
        unsigned count = 0;
        for (uint16_t i = 0; i < profile->mappingCount; ++i) {
            const BridgeRetargetEntry *entry = &profile->entries[i];
            if (!(profile->sourceBones[entry->sourceIndex].flags & BRIDGE_RETARGET_BONE_CONTACT) ||
                !(profile->targetBones[entry->targetIndex].flags & BRIDGE_RETARGET_BONE_CONTACT))
                continue;
            if (count == ARRAYSIZE(pair)) return FALSE;
            pair[count++] = entry;
        }
        if (count != ARRAYSIZE(pair)) return FALSE;
        const float *s0 = profile->sourceBones[pair[0]->sourceIndex].position;
        const float *s1 = profile->sourceBones[pair[1]->sourceIndex].position;
        const float *t0 = profile->targetBones[pair[0]->targetIndex].position;
        const float *t1 = profile->targetBones[pair[1]->targetIndex].position;
        float sx = s1[0] - s0[0], sy = s1[1] - s0[1];
        float tx = t1[0] - t0[0], ty = t1[1] - t0[1];
        float lengths = hypotf(sx, sy) * hypotf(tx, ty);
        if (!(lengths > 1e-8f) || !isfinite(lengths)) return FALSE;
        sineSum = (tx * sy - ty * sx) / lengths;
        cosineSum = (tx * sx + ty * sy) / lengths;
    }
    /* The roster meshes share a quarter-turn offset from Harry's forward axis.
       Keep the rig-derived lateral alignment, then rotate the rendered character
       clockwise so forward input and visible facing agree. */
    float yaw = atan2f(sineSum, cosineSum) +
        BRIDGE_RETARGET_ROSTER_FACING_CORRECTION_RADIANS;
    if (!isfinite(yaw)) return FALSE;
    profile->renderYawZ = sinf(yaw * 0.5f);
    profile->renderYawW = cosf(yaw * 0.5f);
    return TRUE;
}

static void BridgeRetargetAlignment(float alignment[4]) {
    memset(alignment, 0, 4 * sizeof(float));
    alignment[3] = 1.0f;
    if (bridge_retarget_profile.targetResourceKey == BRIDGE_STCLAIR_MODEL_KEY) {
        /* Independently verified model-facing alignment; geometry does not change it. */
        alignment[2] = BRIDGE_STCLAIR_RENDER_ROOT_YAW_Z;
        alignment[3] = BRIDGE_STCLAIR_RENDER_ROOT_YAW_W;
    } else if (bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_RIG_VERSION) {
        alignment[2] = bridge_retarget_profile.renderYawZ;
        alignment[3] = bridge_retarget_profile.renderYawW;
    }
}

static BOOL BridgeRetargetSourceOrientation(uint16_t index, const BYTE *pose,
                                            float global[][4], BYTE *state) {
    if (index >= bridge_retarget_profile.sourceBoneCount || state[index] == 1) return FALSE;
    if (state[index] == 2) return TRUE;
    state[index] = 1;
    const BridgeRetargetBone *bone = &bridge_retarget_profile.sourceBones[index];
    float local[4] = {0, 0, 0, 1};
    const BYTE *channels = pose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
    uint32_t components = *(const uint32_t *)(channels + 0x1C);
    BOOL animatedRoot = bridge_retarget_profile.rootMotionEnabled &&
        (bone->flags & BRIDGE_RETARGET_BONE_ROOT_MOTION);
    BOOL fixedRoot = (bone->flags & BRIDGE_RETARGET_BONE_FIXED_ROOT) && !animatedRoot;
    if (!fixedRoot && !(bone->flags & BRIDGE_RETARGET_BONE_IGNORE_ANIMATION) && (components & 1u)) {
        memcpy(local, channels, sizeof(local));
        if (animatedRoot) {
            float inverseNeutral[4], delta[4];
            BridgeRetargetInverseQuaternion(bridge_retarget_profile.sourceRootNeutralRotation,
                                            inverseNeutral);
            BridgeRetargetQuaternionMultiply(inverseNeutral, local, delta);
            memcpy(local, delta, sizeof(local));
        }
        if (!BridgeRetargetQuaternionNormalize(local)) return FALSE;
    }
    if (bone->parentIndex >= 0) {
        if (!BridgeRetargetSourceOrientation((uint16_t)bone->parentIndex, pose, global, state)) return FALSE;
        BridgeRetargetQuaternionMultiply(global[bone->parentIndex], local, global[index]);
    } else memcpy(global[index], local, sizeof(local));
    if (!BridgeRetargetQuaternionNormalize(global[index])) return FALSE;
    state[index] = 2;
    return TRUE;
}

static BOOL BridgeRetargetTargetOrientation(uint16_t index, const BYTE *sourcePose,
                                            const float sourceGlobal[][4], BYTE *targetPose,
                                            float targetGlobal[][4], BYTE *state) {
    if (index >= bridge_retarget_profile.targetBoneCount || state[index] == 1) return FALSE;
    if (state[index] == 2) return TRUE;
    state[index] = 1;
    const BridgeRetargetBone *bone = &bridge_retarget_profile.targetBones[index];
    float parent[4] = {0, 0, 0, 1};
    if (bone->parentIndex >= 0) {
        if (!BridgeRetargetTargetOrientation((uint16_t)bone->parentIndex, sourcePose, sourceGlobal,
                                             targetPose, targetGlobal, state)) return FALSE;
        memcpy(parent, targetGlobal[bone->parentIndex], sizeof(parent));
    }
    BYTE *slot = targetPose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
    memset(slot, 0, BRIDGE_POSE_STRIDE);
    *(float *)(slot + 0x0C) = 1.0f;
    *(float *)(slot + 0x20) = *(float *)(slot + 0x24) = *(float *)(slot + 0x28) = 1.0f;
    float translationScale = 1.0f;
    int sourceIndex = BridgeRetargetSourceForTarget(index, &translationScale);
    if (sourceIndex < 0) memcpy(targetGlobal[index], parent, sizeof(parent));
    else {
        if (sourceIndex >= bridge_retarget_profile.sourceBoneCount ||
            !isfinite(translationScale) || translationScale <= 0.0f || translationScale > 10.0f) return FALSE;
        float desired[4], inverseParent[4], local[4];
        /* Keep animated joint rotations in model space. The facing correction belongs
           to the placement root and must not rotate every joint's local rotation axis. */
        memcpy(desired, sourceGlobal[sourceIndex], sizeof(desired));
        BridgeRetargetInverseQuaternion(parent, inverseParent);
        BridgeRetargetQuaternionMultiply(inverseParent, desired, local);
        if (!BridgeRetargetQuaternionNormalize(local)) return FALSE;
        const BYTE *source = sourcePose + (SIZE_T)sourceIndex * BRIDGE_POSE_STRIDE;
        const BridgeRetargetBone *sourceBone = &bridge_retarget_profile.sourceBones[sourceIndex];
        BOOL animatedRoot = bridge_retarget_profile.rootMotionEnabled &&
            (sourceBone->flags & BRIDGE_RETARGET_BONE_ROOT_MOTION);
        BOOL animated = !(sourceBone->flags & BRIDGE_RETARGET_BONE_IGNORE_ANIMATION) &&
            (!(sourceBone->flags & BRIDGE_RETARGET_BONE_FIXED_ROOT) || animatedRoot);
        uint32_t components = animated ? *(const uint32_t *)(source + 0x1C) : 0u;
        // Inactive source channels are not animation values: the game ignores them.
        // Keep the neutral defaults rather than promoting stale bytes with mask 7.
        /* Runtime 0x61BEF4: bit 0 gates the complete transform. Bit 1
           enables scale; translation is always consumed for an active transform. */
        if ((components & 3u) == 3u) memcpy(slot + 0x20, source + 0x20, 3 * sizeof(float));
        memcpy(slot, local, sizeof(local));
        float translation[3] = {0}, converted[3];
        if (components & 1u) {
            memcpy(translation, source + 0x10, sizeof(translation));
            if (animatedRoot)
                for (int axis = 0; axis < 3; ++axis)
                    translation[axis] -= bridge_retarget_profile.sourceRootNeutralTranslation[axis];
        }
        // Translation channels are applied before the parent's deformation.
        // Transport their displacement through the actual source parent and back
        // through the actual target parent; these need not be mapped counterparts.
        int sourceParent = bridge_retarget_profile.sourceBones[sourceIndex].parentIndex;
        float sourceWorld[3], targetWorld[3];
        if (sourceParent >= 0)
            BridgeRetargetRotatePoint(sourceGlobal[sourceParent], translation, sourceWorld);
        else memcpy(sourceWorld, translation, sizeof(sourceWorld));
        /* Like joint rotation, local translation stays in the model basis; the root
           facing transform rotates the completed pose once. */
        memcpy(targetWorld, sourceWorld, sizeof(targetWorld));
        BridgeRetargetRotatePoint(inverseParent, targetWorld, converted);
        for (int axis = 0; axis < 3; ++axis) {
            converted[axis] *= translationScale;
            if (!isfinite(converted[axis])) return FALSE;
        }
        memcpy(slot + 0x10, converted, sizeof(converted));
        *(uint32_t *)(slot + 0x1C) = 7u;
        memcpy(targetGlobal[index], desired, sizeof(desired));
    }
    state[index] = 2;
    return TRUE;
}

/* Match paired rest-contact centroids after rotation around the ACTUAL root pivot:
   offset = sourceContact - ((targetContact - pivot)*A + pivot).
   This is static rest placement, not dynamic foot locking or a terrain solver.
   Require two distinct paired landmarks; missing/degenerate data adds no offset. */
static BOOL BridgeRetargetContactOffset(const float alignment[4], uint16_t rootIndex,
                                         float offset[3]) {
    memset(offset, 0, 3 * sizeof(float));
    if (rootIndex >= bridge_retarget_profile.targetBoneCount) return FALSE;
    float sourceSum[3] = {0}, targetSum[3] = {0}, firstSource[3] = {0}, firstTarget[3] = {0};
    float sourceSpread = 0.0f, targetSpread = 0.0f;
    unsigned count = 0;
    for (uint16_t i = 0; i < bridge_retarget_profile.mappingCount; ++i) {
        const BridgeRetargetEntry *entry = &bridge_retarget_profile.entries[i];
        const BridgeRetargetBone *source = &bridge_retarget_profile.sourceBones[entry->sourceIndex];
        const BridgeRetargetBone *target = &bridge_retarget_profile.targetBones[entry->targetIndex];
        if (!(source->flags & BRIDGE_RETARGET_BONE_CONTACT) ||
            !(target->flags & BRIDGE_RETARGET_BONE_CONTACT) ||
            BridgeRetargetAncestorDepth(bridge_retarget_profile.targetBones,
                bridge_retarget_profile.targetBoneCount, rootIndex, entry->targetIndex) < 0) continue;
        for (int axis = 0; axis < 3; ++axis) {
            if (!isfinite(source->position[axis]) || !isfinite(target->position[axis])) return FALSE;
            if (!count) { firstSource[axis] = source->position[axis]; firstTarget[axis] = target->position[axis]; }
            float ds = source->position[axis] - firstSource[axis];
            float dt = target->position[axis] - firstTarget[axis];
            sourceSpread += ds * ds; targetSpread += dt * dt;
            sourceSum[axis] += source->position[axis]; targetSum[axis] += target->position[axis];
        }
        ++count;
    }
    if (count < 2 || sourceSpread < 1e-12f || targetSpread < 1e-12f) return FALSE;
    const float *pivot = bridge_retarget_profile.targetBones[rootIndex].position;
    float relative[3], rotated[3];
    for (int axis = 0; axis < 3; ++axis) relative[axis] = targetSum[axis] / count - pivot[axis];
    BridgeRetargetRotatePoint(alignment, relative, rotated);
    for (int axis = 0; axis < 3; ++axis) {
        offset[axis] = sourceSum[axis] / count - rotated[axis] - pivot[axis];
        if (!isfinite(offset[axis])) { memset(offset, 0, 3 * sizeof(float)); return FALSE; }
    }
    /* Toe pivots are not the soles. V4 carries the measured difference between
       source and target skinned foot vertices, relative to each rig's root. */
    if (bridge_retarget_profile.groundContactOffsetEnabled) {
        /* V7 replaces toe-pivot height with the mesh-derived sole correction,
           which is applied after center-pivot compensation in PlaceRoot. */
        offset[2] = bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION
            ? 0.0f : bridge_retarget_profile.groundContactOffsetZ;
    }
    return TRUE;
}

static BOOL BridgeRetargetBuildNativeTargetPose(const BYTE *sourcePose, BYTE *targetPose) {
    float sourceGlobal[BRIDGE_RETARGET_MAX_BONES][4], targetGlobal[BRIDGE_RETARGET_MAX_BONES][4];
    BYTE sourceState[BRIDGE_RETARGET_MAX_BONES] = {0}, targetState[BRIDGE_RETARGET_MAX_BONES] = {0};
    float alignment[4];
    BridgeRetargetAlignment(alignment);
    for (uint16_t i = 0; i < bridge_retarget_profile.sourceBoneCount; ++i)
        if (!BridgeRetargetSourceOrientation(i, sourcePose, sourceGlobal, sourceState)) return FALSE;
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i)
        if (!BridgeRetargetTargetOrientation(i, sourcePose, sourceGlobal,
                                             targetPose, targetGlobal, targetState)) return FALSE;
    return TRUE;
}

#ifdef GIZMO_RETARGET_TRACE
static DWORD bridge_retarget_trace_tick;

static void BridgeRetargetTraceNativePose(const BYTE *sourcePose, const BYTE *targetPose) {
    DWORD now = GetTickCount();
    if (bridge_retarget_trace_tick && (DWORD)(now - bridge_retarget_trace_tick) < 200u) return;
    bridge_retarget_trace_tick = now;
    int sourceRoot = -1, targetRoot = -1, targetPelvis = -1, sourcePelvis = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.sourceBoneCount; ++i)
        if (bridge_retarget_profile.sourceBones[i].flags & BRIDGE_RETARGET_BONE_ROOT_MOTION)
            sourceRoot = sourceRoot < 0 ? (int)i : -2;
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i) {
        if (bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_PLACEMENT_ROOT)
            targetRoot = targetRoot < 0 ? (int)i : -2;
        if (bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_CENTER_PIVOT)
            targetPelvis = targetPelvis < 0 ? (int)i : -2;
    }
    if (targetPelvis >= 0) sourcePelvis = BridgeRetargetSourceForTarget((uint16_t)targetPelvis, NULL);
    if (sourceRoot < 0 || targetRoot < 0) return;
    const BYTE *source = sourcePose + (SIZE_T)sourceRoot * BRIDGE_POSE_STRIDE;
    const BYTE *target = targetPose + (SIZE_T)targetRoot * BRIDGE_POSE_STRIDE;
    const BYTE *sourceHip = sourcePelvis >= 0
        ? sourcePose + (SIZE_T)sourcePelvis * BRIDGE_POSE_STRIDE : NULL;
    const BYTE *targetHip = targetPelvis >= 0
        ? targetPose + (SIZE_T)targetPelvis * BRIDGE_POSE_STRIDE : NULL;
    uint32_t sourceRotationMask[3] = {0}, sourceTranslationMask[3] = {0}, sourceScaleMask[3] = {0};
    for (uint16_t i = 0; i < bridge_retarget_profile.sourceBoneCount && i < 96; ++i) {
        uint32_t components = *(const uint32_t *)(sourcePose + (SIZE_T)i * BRIDGE_POSE_STRIDE + 0x1C);
        uint32_t bit = 1u << (i & 31u);
        uint16_t word = (uint16_t)(i >> 5);
        if (components & 1u) sourceRotationMask[word] |= bit;
        if (components & 1u) sourceTranslationMask[word] |= bit;
        if ((components & 3u) == 3u) sourceScaleMask[word] |= bit;
    }
    Log("StClair root trace: ms=%lu srcMask=%08lx srcT=(%.4f,%.4f,%.4f) neutralT=(%.4f,%.4f,%.4f) srcQ=(%.4f,%.4f,%.4f,%.4f) dstMask=%08lx dstT=(%.4f,%.4f,%.4f) dstQ=(%.4f,%.4f,%.4f,%.4f) hip=%d/%d srcHipT=(%.4f,%.4f,%.4f) dstHipT=(%.4f,%.4f,%.4f) dstHipQ=(%.4f,%.4f,%.4f,%.4f)",
        (unsigned long)now, (unsigned long)*(const uint32_t *)(source + 0x1C),
        *(const float *)(source + 0x10), *(const float *)(source + 0x14), *(const float *)(source + 0x18),
        bridge_retarget_profile.sourceRootNeutralTranslation[0],
        bridge_retarget_profile.sourceRootNeutralTranslation[1],
        bridge_retarget_profile.sourceRootNeutralTranslation[2],
        *(const float *)(source + 0x00), *(const float *)(source + 0x04),
        *(const float *)(source + 0x08), *(const float *)(source + 0x0C),
        (unsigned long)*(const uint32_t *)(target + 0x1C),
        *(const float *)(target + 0x10), *(const float *)(target + 0x14), *(const float *)(target + 0x18),
        *(const float *)(target + 0x00), *(const float *)(target + 0x04),
        *(const float *)(target + 0x08), *(const float *)(target + 0x0C),
        sourcePelvis, targetPelvis,
        sourceHip ? *(const float *)(sourceHip + 0x10) : 0.0f,
        sourceHip ? *(const float *)(sourceHip + 0x14) : 0.0f,
        sourceHip ? *(const float *)(sourceHip + 0x18) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x10) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x14) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x18) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x00) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x04) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x08) : 0.0f,
        targetHip ? *(const float *)(targetHip + 0x0C) : 1.0f);
    Log("StClair root channels: srcRoot=%d dstRoot=%d srcPelvis=%d dstPelvis=%d srcPelvisMask=%08lx srcPelvisQ=(%.4f,%.4f,%.4f,%.4f) dstPelvisMask=%08lx srcR=%08lx:%08lx:%08lx srcT=%08lx:%08lx:%08lx srcS=%08lx:%08lx:%08lx",
        sourceRoot, targetRoot, sourcePelvis, targetPelvis,
        sourceHip ? (unsigned long)*(const uint32_t *)(sourceHip + 0x1C) : 0ul,
        sourceHip ? *(const float *)(sourceHip + 0x00) : 0.0f,
        sourceHip ? *(const float *)(sourceHip + 0x04) : 0.0f,
        sourceHip ? *(const float *)(sourceHip + 0x08) : 0.0f,
        sourceHip ? *(const float *)(sourceHip + 0x0C) : 1.0f,
        targetHip ? (unsigned long)*(const uint32_t *)(targetHip + 0x1C) : 0ul,
        (unsigned long)sourceRotationMask[2], (unsigned long)sourceRotationMask[1],
        (unsigned long)sourceRotationMask[0],
        (unsigned long)sourceTranslationMask[2], (unsigned long)sourceTranslationMask[1],
        (unsigned long)sourceTranslationMask[0],
        (unsigned long)sourceScaleMask[2], (unsigned long)sourceScaleMask[1],
        (unsigned long)sourceScaleMask[0]);
}
#endif

static void BridgeRetargetPlaceRoot(BYTE *targetPose) {
    float alignment[4];
    BridgeRetargetAlignment(alignment);
    int rootIndex = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i) {
        if (!(bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_PLACEMENT_ROOT)) continue;
        if (rootIndex >= 0) return; /* Ambiguous metadata: do not guess. */
        rootIndex = i;
    }
    if (rootIndex < 0) return;
    BYTE *root = targetPose + (SIZE_T)rootIndex * BRIDGE_POSE_STRIDE;
    float rotation[4], placed[4], translation[3], rotatedOffset[3], offset[3];
    memcpy(rotation, root, sizeof(rotation));
    /* Keep the previously better facing and travel order: apply the fixed target
       alignment to both the source root delta and its displacement. */
    BridgeRetargetQuaternionMultiply(alignment, rotation, placed);
    if (!BridgeRetargetQuaternionNormalize(placed)) return;
    memcpy(root, placed, sizeof(placed));
    memcpy(translation, root + 0x10, sizeof(translation));
    BridgeRetargetRotatePoint(alignment, translation, rotatedOffset);
    BridgeRetargetContactOffset(alignment, (uint16_t)rootIndex, offset);
    for (int axis = 0; axis < 3; ++axis) rotatedOffset[axis] += offset[axis];
    /* Harry's active root translation already contains its center-pivot motion.
       Correct only the difference between the two rig centers, never the full
       target pelvis offset: t += A*deltaP - (A*D)*deltaP, where
       deltaP = (targetPelvis-targetRoot) - (sourcePelvis-sourceRoot).
       Identical rigs therefore retain the original complete root trajectory. */
    int centerPivotIndex = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i) {
        if (!(bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_CENTER_PIVOT)) continue;
        if (centerPivotIndex >= 0) { centerPivotIndex = -2; break; }
        centerPivotIndex = (int)i;
    }
    int sourceRootIndex = BridgeRetargetSourceForTarget((uint16_t)rootIndex, NULL);
    int sourceCenterIndex = centerPivotIndex >= 0
        ? BridgeRetargetSourceForTarget((uint16_t)centerPivotIndex, NULL) : -1;
    if (centerPivotIndex >= 0 && sourceRootIndex >= 0 && sourceCenterIndex >= 0) {
        float pivot[3], alignedPivot[3], rotatedPivot[3];
        const float *rootPosition = bridge_retarget_profile.targetBones[rootIndex].position;
        const float *pivotPosition = bridge_retarget_profile.targetBones[centerPivotIndex].position;
        const float *sourceRootPosition = bridge_retarget_profile.sourceBones[sourceRootIndex].position;
        const float *sourcePivotPosition = bridge_retarget_profile.sourceBones[sourceCenterIndex].position;
        for (int axis = 0; axis < 3; ++axis)
            pivot[axis] = (pivotPosition[axis] - rootPosition[axis]) -
                          (sourcePivotPosition[axis] - sourceRootPosition[axis]);
        BridgeRetargetRotatePoint(alignment, pivot, alignedPivot);
        BridgeRetargetRotatePoint(placed, pivot, rotatedPivot);
        for (int axis = 0; axis < 3; ++axis)
            rotatedOffset[axis] += alignedPivot[axis] - rotatedPivot[axis];
    }
    /* Apply the v7 roster's static sole-height correction after pivot
       compensation, while preserving the live root's vertical movement. */
    if (bridge_retarget_profile.groundContactOffsetEnabled &&
        bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION)
        rotatedOffset[2] += bridge_retarget_profile.groundContactOffsetZ;
    memcpy(root + 0x10, rotatedOffset, sizeof(rotatedOffset));
    *(uint32_t *)(root + 0x1C) |= 3u;
}

static DWORD bridge_retarget_last_poll;
static DWORD bridge_retarget_actor;
static DWORD bridge_retarget_last_mismatch_key;
static DWORD bridge_retarget_last_applied_key;
static DWORD bridge_stclair_render_rig;
static DWORD bridge_stclair_matrix_palette;
static DWORD bridge_stclair_matrix_actor;
static DWORD bridge_stclair_matrix_frame;
static DWORD bridge_stclair_matrix_attempt_actor;
static DWORD bridge_stclair_matrix_attempt_frame;
static DWORD bridge_stclair_matrix_build_argument;
static DWORD bridge_stclair_last_draw_log_actor;
static DWORD bridge_stclair_last_piece_route_actor;
static DWORD bridge_stclair_last_palette_build_log_actor;
static LONG bridge_stclair_palette_probe_count;
static LONG bridge_stclair_root_adjust_logged;
static LONG bridge_stclair_model_draw_probe_count;
static LONG bridge_stclair_piece_draw_probe_count;
static DWORD bridge_stclair_last_wait_log_tick;
static DWORD bridge_stclair_last_wait_log_key;
static DWORD bridge_eidy_table_clone[2];
static BOOL bridge_eidy_table_clone_ready;
static DWORD bridge_first_person_hook_actor;
static BYTE *bridge_eidy_piece_draw_trampoline;
static BOOL bridge_eidy_piece_draw_hook_ready;
static BOOL bridge_eidy_model_draw_hook_ready;
/* A live delayed ghost is a second render of the player's own model with a
 * bounded copy of an earlier skin palette. It is deliberately not an actor:
 * no input, collision, AI, or ownership is added to the game world. */
#define BRIDGE_LIVE_GHOST_HISTORY_CAPACITY 2048u
#define BRIDGE_LIVE_GHOST_MATRIX_BYTES 64u
#define BRIDGE_LIVE_GHOST_MAX_DELAY_MS 8000u
#define BRIDGE_LIVE_GHOST_CONTROL_MAGIC "GIZMO86GHOST2\n"
typedef struct BridgeLiveGhostSample {
    ULONGLONG tickMs;
    DWORD frame;
    DWORD levelCrc;
    DWORD actorKey;
    DWORD modelKey;
    DWORD boneCount;
    DWORD reserved;
    BYTE matrices[BRIDGE_RETARGET_MAX_BONES * BRIDGE_LIVE_GHOST_MATRIX_BYTES];
} BridgeLiveGhostSample;
static BridgeLiveGhostSample *bridge_live_ghost_history;
static DWORD bridge_live_ghost_next;
static DWORD bridge_live_ghost_count;
static DWORD bridge_live_ghost_last_poll;
static volatile LONG bridge_live_ghost_last_player_draw;
static DWORD bridge_live_ghost_delay_ms = 5000u;
static volatile LONG bridge_live_ghost_transparency_percent = 40;
static DWORD bridge_live_ghost_level_crc;
static BOOL bridge_live_ghost_enabled;
static volatile LONG bridge_live_ghost_render_pass;
static volatile LONG bridge_live_ghost_primitive_count;
static IDirect3DDevice9 *bridge_live_ghost_d3d_device;
static void **bridge_live_ghost_d3d_vtable;
static BOOL bridge_live_ghost_hook_refused;
static char bridge_live_ghost_status[32] = "OFF";
static LONG bridge_live_ghost_first_draw_logged;
static void BridgeLiveGhostPoll(void);
static DWORD BridgeLiveGhostReadLevelCrc(BYTE *base, DWORD actorAddress);
static BOOL BridgeLiveGhostInstallDrawHooks(IDirect3DDevice9 *device);

static BOOL BridgeAnimationRetargetIsRig(DWORD address, DWORD expectedKey,
                                         DWORD expectedBoneCount);
static BOOL BridgeAnimationRetargetEnsureRenderRig(DWORD key, DWORD boneCount, DWORD *output);
static BOOL BridgeAnimationRetargetInstallRenderHooks(void);
static BOOL BridgeAnimationRetargetGetStClairePalette(BYTE *component, DWORD argument,
                                                       DWORD *matrixOutput);
static BOOL BridgeAnimationRetargetCurrentStClairePalette(void *component,
                                                            DWORD *matrixOutput,
                                                            DWORD *rejectReason);
#ifdef GIZMO_RETARGET_HANDOFF_TRACE
static void BridgeRetargetTraceHandoff(BYTE *component, DWORD actorMatrixAddress,
                                       DWORD palette, DWORD frame);
#endif
static void __fastcall BridgeEidyModelDrawHook(void *model, void *edx, void *renderContext,
                                               void *matrices, DWORD boneCount, DWORD flags);
static void __cdecl BridgeEidyPieceDrawHook(void *renderContext, void *piece,
                                           void *component);

static BOOL BridgeAnimationRetargetIsActive(void) {
    return bridge_retarget_profile.active;
}

typedef void (__thiscall *BridgeEidyMatrixBuildFn)(void *self, uint32_t argument);
static BridgeEidyMatrixBuildFn bridge_eidy_matrix_build =
    (BridgeEidyMatrixBuildFn)(uintptr_t)BRIDGE_EIDY_MATRIX_BUILD;
static void __fastcall BridgeEidyMatrixBuildHook(void *self, void *edx, uint32_t argument);

static BOOL BridgeAnimationRetargetReadProfile(const WCHAR *directory, DWORD processId,
                                               const WCHAR *id, uint32_t requestedKey) {
    WCHAR leaf[MAX_PATH], path[MAX_PATH];
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-character-%lu-%ls.profile",
                           (unsigned long)processId, id);
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) return FALSE;

    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    LARGE_INTEGER length;
    BOOL sized = GetFileSizeEx(file, &length) && length.QuadPart >= BRIDGE_RETARGET_HEADER_BYTES &&
                 length.QuadPart <= BRIDGE_RETARGET_HEADER_BYTES +
                    BRIDGE_RETARGET_MAX_MAPPINGS * (LONGLONG)sizeof(BridgeRetargetEntry) +
                    2 * BRIDGE_RETARGET_MAX_BONES * (LONGLONG)BRIDGE_RETARGET_BONE_BYTES +
                BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES +
                BRIDGE_RETARGET_GROUND_CONTACT_OFFSET_BYTES +
                BRIDGE_RETARGET_DYNAMIC_CONTACT_BYTES;
    BYTE bytes[BRIDGE_RETARGET_HEADER_BYTES + BRIDGE_RETARGET_MAX_MAPPINGS * sizeof(BridgeRetargetEntry) +
               2 * BRIDGE_RETARGET_MAX_BONES * BRIDGE_RETARGET_BONE_BYTES +
                BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES +
                BRIDGE_RETARGET_GROUND_CONTACT_OFFSET_BYTES +
                BRIDGE_RETARGET_DYNAMIC_CONTACT_BYTES];
    DWORD bytesRead = 0;
    BOOL read = sized && ReadFile(file, bytes, (DWORD)length.QuadPart, &bytesRead, NULL) &&
                bytesRead == (DWORD)length.QuadPart;
    CloseHandle(file);
    if (!read) return FALSE;

    BridgeRetargetHeader header;
    memcpy(&header, bytes, sizeof(header));
    if (memcmp(header.magic, BRIDGE_RETARGET_MAGIC, 4) != 0 ||
        (header.version != BRIDGE_RETARGET_VERSION &&
         header.version != BRIDGE_RETARGET_NATIVE_RIG_VERSION &&
         header.version != BRIDGE_RETARGET_ROOT_MOTION_VERSION &&
         header.version != BRIDGE_RETARGET_GROUND_CONTACT_VERSION &&
         header.version != BRIDGE_RETARGET_DYNAMIC_CONTACT_VERSION &&
         header.version != BRIDGE_RETARGET_ROSTER_RIG_VERSION &&
         header.version != BRIDGE_RETARGET_ROSTER_GROUND_VERSION &&
         header.version != BRIDGE_RETARGET_ROSTER_SOLE_VERSION &&
         header.version != BRIDGE_RETARGET_ROSTER_FACE_VERSION) ||
        header.headerBytes != BRIDGE_RETARGET_HEADER_BYTES ||
        header.targetResourceKey != requestedKey ||
        (header.version == BRIDGE_RETARGET_VERSION && header.reserved != 0) ||
        (header.version >= BRIDGE_RETARGET_NATIVE_RIG_VERSION &&
         header.reserved > 101) ||
        header.mappingCount > BRIDGE_RETARGET_MAX_MAPPINGS ||
        length.QuadPart < BRIDGE_RETARGET_HEADER_BYTES +
            (LONGLONG)header.mappingCount * sizeof(BridgeRetargetEntry)) return FALSE;

    BridgeRetargetProfile next;
    ZeroMemory(&next, sizeof(next));
    next.targetResourceKey = requestedKey;
    next.sourceBoneCount = header.sourceBoneCount;
    next.targetBoneCount = header.targetBoneCount;
    next.mappingCount = header.mappingCount;
    next.version = header.version;
    BOOL rosterRig = header.version == BRIDGE_RETARGET_ROSTER_RIG_VERSION ||
        header.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION;
    BOOL hasRootMotion = !rosterRig && header.version >= BRIDGE_RETARGET_ROOT_MOTION_VERSION;
    BOOL hasGroundContact = header.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION ||
        (!rosterRig && header.version >= BRIDGE_RETARGET_GROUND_CONTACT_VERSION);
    BOOL hasDynamicContact = header.version == BRIDGE_RETARGET_DYNAMIC_CONTACT_VERSION ||
        header.version == BRIDGE_RETARGET_ROSTER_SOLE_VERSION ||
        header.version == BRIDGE_RETARGET_ROSTER_FACE_VERSION;
    BOOL hasFaceBone = header.version == BRIDGE_RETARGET_ROSTER_FACE_VERSION;
    /* In v2+, zero preserves compatibility with old 100% profiles; 1..101 encode 0..100%. */
    next.motionStrength = header.version >= BRIDGE_RETARGET_NATIVE_RIG_VERSION && header.reserved != 0
        ? (float)(header.reserved - 1) / 100.0f : 1.0f;

    if (header.mappingCount == 0) {
        if (rosterRig || header.sourceBoneCount != 0 || header.targetBoneCount != 0) return FALSE;
        bridge_retarget_profile = next;
        bridge_stclair_matrix_palette = 0;
        bridge_stclair_matrix_actor = 0;
        bridge_stclair_matrix_frame = 0;
        bridge_stclair_matrix_attempt_actor = 0;
        bridge_stclair_matrix_attempt_frame = 0;
        bridge_retarget_last_mismatch_key = 0;
        bridge_retarget_last_applied_key = 0;
        bridge_retarget_last_poll = 0;
        return TRUE;
    }
    if (header.sourceBoneCount == 0 || header.sourceBoneCount > BRIDGE_RETARGET_MAX_BONES ||
        header.targetBoneCount == 0 || header.targetBoneCount > BRIDGE_RETARGET_MAX_BONES ||
        header.mappingCount > header.targetBoneCount) return FALSE;

    for (uint16_t index = 0; index < header.sourceBoneCount; ++index)
        next.sourceRotationRatios[index] = 1.0f;

    BOOL usedSource[BRIDGE_RETARGET_MAX_BONES] = { FALSE };
    BOOL usedTarget[BRIDGE_RETARGET_MAX_BONES] = { FALSE };
    const BridgeRetargetEntry *entries =
        (const BridgeRetargetEntry *)(bytes + BRIDGE_RETARGET_HEADER_BYTES);
    for (uint16_t index = 0; index < header.mappingCount; ++index) {
        BridgeRetargetEntry entry;
        memcpy(&entry, &entries[index], sizeof(entry));
        if (entry.sourceIndex >= header.sourceBoneCount ||
            entry.targetIndex >= header.targetBoneCount ||
            usedSource[entry.sourceIndex] || usedTarget[entry.targetIndex] ||
            !(entry.translationScale > 0.0f) || entry.translationScale > 10.0f) return FALSE;
        usedSource[entry.sourceIndex] = TRUE;
        usedTarget[entry.targetIndex] = TRUE;
        next.entries[index] = entry;
        /* translationScale is target/source segment length. Use its reciprocal
           for rotation so longer target bones get proportionally smaller angles. */
        float rotationRatio = 1.0f / entry.translationScale;
        next.sourceRotationRatios[entry.sourceIndex] = isfinite(rotationRatio) && rotationRatio < 1.0f
            ? rotationRatio : 1.0f;
    }
    LONGLONG expectedLength = BRIDGE_RETARGET_HEADER_BYTES +
        (LONGLONG)header.mappingCount * sizeof(BridgeRetargetEntry);
    if (header.version >= BRIDGE_RETARGET_NATIVE_RIG_VERSION) {
        if (header.sourceBoneCount != 76 ||
            (rosterRig ? (requestedKey == BRIDGE_STCLAIR_MODEL_KEY || header.targetBoneCount > 76) :
                (requestedKey != BRIDGE_STCLAIR_MODEL_KEY ||
                 header.targetBoneCount != BRIDGE_STCLAIR_RIG_BONES))) return FALSE;
        if (!rosterRig) next.renderRigKey = BRIDGE_STCLAIR_RIG_KEY;
        expectedLength += (LONGLONG)(header.sourceBoneCount + header.targetBoneCount) *
            BRIDGE_RETARGET_BONE_BYTES;
        if (hasRootMotion)
            expectedLength += BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES;
        if (hasGroundContact)
            expectedLength += BRIDGE_RETARGET_GROUND_CONTACT_OFFSET_BYTES;
        if (hasDynamicContact)
            expectedLength += BRIDGE_RETARGET_DYNAMIC_CONTACT_BYTES;
        if (rosterRig) expectedLength += sizeof(next.renderRigKey);
        if (hasFaceBone) expectedLength += sizeof(next.sourceFaceBoneIndex);
        if (length.QuadPart != expectedLength) return FALSE;
        if (rosterRig) {
            SIZE_T faceBytes = hasFaceBone ? sizeof(next.sourceFaceBoneIndex) : 0;
            memcpy(&next.renderRigKey, bytes + expectedLength - faceBytes - sizeof(next.renderRigKey),
                   sizeof(next.renderRigKey));
            if (!next.renderRigKey) return FALSE;
        }
        if (hasFaceBone) {
            memcpy(&next.sourceFaceBoneIndex, bytes + expectedLength - sizeof(next.sourceFaceBoneIndex),
                   sizeof(next.sourceFaceBoneIndex));
            if (next.sourceFaceBoneIndex >= next.sourceBoneCount) return FALSE;
            next.faceBoneEnabled = TRUE;
        }
        const BYTE *metadata = bytes + BRIDGE_RETARGET_HEADER_BYTES +
            (SIZE_T)header.mappingCount * sizeof(BridgeRetargetEntry);
        uint16_t metadataCount = (uint16_t)(header.sourceBoneCount + header.targetBoneCount);
        for (uint16_t index = 0; index < metadataCount; ++index) {
            BridgeRetargetBone bone;
            memcpy(&bone, metadata + (SIZE_T)index * BRIDGE_RETARGET_BONE_BYTES, sizeof(bone));
            uint16_t localIndex = index < header.sourceBoneCount
                ? index : (uint16_t)(index - header.sourceBoneCount);
            uint16_t count = index < header.sourceBoneCount
                ? header.sourceBoneCount : header.targetBoneCount;
            uint16_t allowedFlags = index < header.sourceBoneCount
                ? (BRIDGE_RETARGET_BONE_FIXED_ROOT | BRIDGE_RETARGET_BONE_IGNORE_ANIMATION |
                   BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_ROOT |
                   BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END | BRIDGE_RETARGET_BONE_CONTACT |
                   (header.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION
                        ? (BRIDGE_RETARGET_BONE_FACING_TOE_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_TOE_RIGHT |
                           BRIDGE_RETARGET_BONE_FACING_CLAVICLE_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_CLAVICLE_RIGHT |
                           BRIDGE_RETARGET_BONE_FACING_THIGH_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_THIGH_RIGHT) : 0u) |
                   (hasRootMotion
                        ? BRIDGE_RETARGET_BONE_ROOT_MOTION : 0u))
                : (BRIDGE_RETARGET_BONE_DIRECT_CHANNEL | BRIDGE_RETARGET_BONE_CONTACT |
                   BRIDGE_RETARGET_BONE_PLACEMENT_ROOT | BRIDGE_RETARGET_BONE_CENTER_PIVOT |
                   (header.version >= BRIDGE_RETARGET_ROSTER_GROUND_VERSION
                        ? (BRIDGE_RETARGET_BONE_FACING_TOE_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_TOE_RIGHT |
                           BRIDGE_RETARGET_BONE_FACING_CLAVICLE_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_CLAVICLE_RIGHT |
                           BRIDGE_RETARGET_BONE_FACING_THIGH_LEFT |
                           BRIDGE_RETARGET_BONE_FACING_THIGH_RIGHT) : 0u));
            if ((bone.flags & (uint16_t)~allowedFlags) != 0 ||
                ((bone.flags & BRIDGE_RETARGET_BONE_FIXED_ROOT) &&
                 (index >= header.sourceBoneCount || bone.parentIndex >= 0)) ||
                ((bone.flags & BRIDGE_RETARGET_BONE_ROOT_MOTION) &&
                 (!hasRootMotion ||
                  index >= header.sourceBoneCount || bone.parentIndex >= 0)) ||
                ((bone.flags & (BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_ROOT |
                                BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END)) &&
                 (index >= header.sourceBoneCount ||
                  (bone.flags & BRIDGE_RETARGET_BONE_IGNORE_ANIMATION))) ||
                bone.parentIndex < -1 || bone.parentIndex >= count ||
                bone.parentIndex == (int16_t)localIndex) return FALSE;
            for (int axis = 0; axis < 3; ++axis)
                if (!isfinite(bone.position[axis])) return FALSE;
            float rotationLength = 0.0f;
            for (int axis = 0; axis < 4; ++axis) {
                if (!isfinite(bone.rotation[axis])) return FALSE;
                rotationLength += bone.rotation[axis] * bone.rotation[axis];
            }
            if (!(rotationLength > 1e-12f) || !isfinite(rotationLength)) return FALSE;
            if (index < header.sourceBoneCount) next.sourceBones[index] = bone;
            else next.targetBones[localIndex] = bone;
        }
        if (hasRootMotion) {
            unsigned rootMotionBones = 0;
            for (uint16_t i = 0; i < next.sourceBoneCount; ++i)
                if (next.sourceBones[i].flags & BRIDGE_RETARGET_BONE_ROOT_MOTION) ++rootMotionBones;
            if (rootMotionBones != 1) return FALSE;
            const BYTE *reference = metadata + (SIZE_T)metadataCount * BRIDGE_RETARGET_BONE_BYTES;
            memcpy(next.sourceRootNeutralRotation, reference, sizeof(next.sourceRootNeutralRotation));
            memcpy(next.sourceRootNeutralTranslation,
                   reference + sizeof(next.sourceRootNeutralRotation),
                   sizeof(next.sourceRootNeutralTranslation));
            float rotationLength = 0.0f;
            for (int axis = 0; axis < 4; ++axis) {
                if (!isfinite(next.sourceRootNeutralRotation[axis])) return FALSE;
                rotationLength += next.sourceRootNeutralRotation[axis] * next.sourceRootNeutralRotation[axis];
            }
            if (!(rotationLength > 1e-12f) || !isfinite(rotationLength)) return FALSE;
            for (int axis = 0; axis < 3; ++axis)
                if (!isfinite(next.sourceRootNeutralTranslation[axis])) return FALSE;
            next.rootMotionEnabled = TRUE;
        }
        if (hasGroundContact) {
            const BYTE *contact = metadata +
                (SIZE_T)metadataCount * BRIDGE_RETARGET_BONE_BYTES +
                (hasRootMotion ? BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES : 0u);
            memcpy(&next.groundContactOffsetZ, contact, sizeof(next.groundContactOffsetZ));
            if (!isfinite(next.groundContactOffsetZ)) return FALSE;
            next.groundContactOffsetEnabled = TRUE;
        }
        if (hasDynamicContact) {
            const BYTE *dynamicContact = metadata +
                (SIZE_T)metadataCount * BRIDGE_RETARGET_BONE_BYTES +
                (hasRootMotion ? BRIDGE_RETARGET_ROOT_MOTION_REFERENCE_BYTES : 0u) +
                BRIDGE_RETARGET_GROUND_CONTACT_OFFSET_BYTES;
            memcpy(&next.sourceGroundPlaneOffsetZ, dynamicContact,
                   sizeof(next.sourceGroundPlaneOffsetZ));
            if (!isfinite(next.sourceGroundPlaneOffsetZ)) return FALSE;
            const BYTE *contactBytes = dynamicContact + sizeof(next.sourceGroundPlaneOffsetZ);
            for (uint16_t index = 0; index < BRIDGE_RETARGET_CONTACT_POINT_COUNT; ++index) {
                BridgeRetargetContactPoint point;
                memcpy(&point, contactBytes + (SIZE_T)index * BRIDGE_RETARGET_CONTACT_POINT_BYTES,
                       sizeof(point));
                uint16_t rigCount = index < 2 ? next.sourceBoneCount : next.targetBoneCount;
                unsigned weightSum = 0;
                for (int axis = 0; axis < 3; ++axis)
                    if (!isfinite(point.position[axis])) return FALSE;
                for (int influence = 0; influence < 4; ++influence) {
                    if (point.weights[influence] != 0 && point.boneIndices[influence] >= rigCount)
                        return FALSE;
                    weightSum += point.weights[influence];
                }
                if (weightSum == 0 || weightSum > 1020) return FALSE;
                next.contactPoints[index] = point;
            }
            next.dynamicGroundContactEnabled = TRUE;
        }
        unsigned placementRoots = 0;
        for (uint16_t i = 0; i < next.targetBoneCount; ++i)
            if (next.targetBones[i].flags & BRIDGE_RETARGET_BONE_PLACEMENT_ROOT) ++placementRoots;
        if (placementRoots != 1) return FALSE; /* Requires matching candidate packet builder. */
        /* V2 is rendered on the target rig. All mapped bones must stay in target-local
           channels; parent-matrix reconstruction has produced unstable source-space offsets. */
        for (uint16_t entryIndex = 0; entryIndex < header.mappingCount; ++entryIndex) {
            uint16_t targetIndex = next.entries[entryIndex].targetIndex;
            if (!(next.targetBones[targetIndex].flags & BRIDGE_RETARGET_BONE_DIRECT_CHANNEL))
                return FALSE;
        }
        for (uint16_t sourceIndex = 0; sourceIndex < header.sourceBoneCount; ++sourceIndex) {
            if (next.sourceBones[sourceIndex].flags & BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END) {
                if (BridgeRetargetCollapsedSegmentRootIndex(&next, sourceIndex) < 0)
                    return FALSE;
                BOOL hasMappedSegmentEnd = FALSE;
                for (uint16_t entryIndex = 0; entryIndex < header.mappingCount; ++entryIndex)
                    if (next.entries[entryIndex].sourceIndex == sourceIndex) {
                        hasMappedSegmentEnd = TRUE;
                        break;
                    }
                if (!hasMappedSegmentEnd) return FALSE;
            }
            if (!(next.sourceBones[sourceIndex].flags & BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_ROOT))
                continue;
            BOOL hasMappedSegmentEnd = FALSE;
            for (uint16_t entryIndex = 0; entryIndex < header.mappingCount; ++entryIndex) {
                uint16_t endIndex = next.entries[entryIndex].sourceIndex;
                if ((next.sourceBones[endIndex].flags & BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END) &&
                    BridgeRetargetCollapsedSegmentRootIndex(&next, endIndex) == sourceIndex) {
                    hasMappedSegmentEnd = TRUE;
                    break;
                }
            }
            if (!hasMappedSegmentEnd) return FALSE;
        }
    } else if (length.QuadPart != expectedLength) {
        return FALSE;
    }
    if (rosterRig) {
        if (!BridgeRetargetMeasureRosterYaw(&next)) return FALSE;
        DWORD renderRig = 0;
        if (!BridgeAnimationRetargetEnsureRenderRig(next.renderRigKey, next.targetBoneCount, &renderRig) ||
            !BridgeAnimationRetargetInstallRenderHooks()) return FALSE;
    }
    next.active = TRUE;
    bridge_retarget_profile = next;
    bridge_stclair_matrix_palette = 0;
    bridge_stclair_matrix_actor = 0;
    bridge_stclair_matrix_frame = 0;
    bridge_stclair_matrix_attempt_actor = 0;
    bridge_stclair_matrix_attempt_frame = 0;
    bridge_retarget_last_mismatch_key = 0;
    bridge_retarget_last_applied_key = 0;
    bridge_retarget_last_poll = 0;
    Log("animation retarget profile loaded: key=%08lx version=%u source=%u target=%u mapped=%u motion=%u%% groundContactZ=%.4f mode=%s",
        (unsigned long)requestedKey, (unsigned)next.version,
        (unsigned)next.sourceBoneCount, (unsigned)next.targetBoneCount,
        (unsigned)next.mappingCount, (unsigned)(next.motionStrength * 100.0f + 0.5f),
        next.groundContactOffsetEnabled ? next.groundContactOffsetZ : 0.0f,
        next.version >= BRIDGE_RETARGET_NATIVE_RIG_VERSION ? "target-local" : "legacy");
    return TRUE;
}

static void BridgeAnimationRetargetRestoreCurrent(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !bridge_retarget_actor) return;
    DWORD *actorPointer = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) ||
        *actorPointer != bridge_retarget_actor) return;
    BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
    BYTE *component = actor + BRIDGE_PLAYER_EIDY_OFFSET;
    if (BridgeRange(component, sizeof(DWORD), TRUE) &&
        *(DWORD *)component == (DWORD)(uintptr_t)bridge_eidy_table_clone)
        *(DWORD *)component = BRIDGE_EIDY_TYPE_TABLE;
}

static BOOL BridgeAnimationRetargetProfileMatches(void *self, DWORD *actualRigKey,
                                                   DWORD *actualBoneCount) {
    if (!bridge_retarget_profile.active || !self) return FALSE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return FALSE;
    DWORD *actorPointer = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) || !*actorPointer) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
    if (!BridgeRange(actor, 0x1B8, FALSE) || *(DWORD *)actor != BRIDGE_PLAYER_ACTOR_VTABLE ||
        *(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey ||
        (uintptr_t)self != (uintptr_t)actor + BRIDGE_PLAYER_EIDY_OFFSET) return FALSE;

    BYTE *rig = *(BYTE **)((BYTE *)self + 0x18);
    if (!rig || !BridgeRange(rig, 0x1C, FALSE)) return FALSE;
    DWORD rigKey = *(DWORD *)(rig + 0x0C);
    DWORD boneCount = *(DWORD *)(rig + 0x18);
    if (actualRigKey) *actualRigKey = rigKey;
    if (actualBoneCount) *actualBoneCount = boneCount;
    if (bridge_retarget_profile.renderRigKey) {
        BOOL nicoleSource = bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_RIG_VERSION &&
            BridgeLiveUsesNicoleRig(bridge_retarget_profile.targetResourceKey);
        BOOL expectedRig = rigKey == (nicoleSource ? BRIDGE_NICOLE_RIG_KEY : BRIDGE_HARRY_RIG_KEY);
        /* Nicole-as-Harry is the source/rest rig for these profiles. The live actor
           can still expose Harry's 76-channel pose component during a model-only swap. */
        BOOL compatibleHarryCarrier = nicoleSource && rigKey == BRIDGE_HARRY_RIG_KEY &&
            bridge_retarget_profile.sourceBoneCount == 76;
        return (expectedRig || compatibleHarryCarrier) &&
            boneCount == bridge_retarget_profile.sourceBoneCount;
    }
    /* Reindexed character models keep the player's animation rig resource key. The actor's
       resource key above identifies the selected model; bone count validates the live pose layout. */
    return boneCount == bridge_retarget_profile.targetBoneCount;
}

static BOOL BridgeAnimationRetargetIsRig(DWORD address, DWORD expectedKey, DWORD expectedBoneCount) {
    BYTE *rig = (BYTE *)(uintptr_t)address;
    if (address < 0x10000 || !BridgeRange(rig, 0x1C, FALSE) ||
        *(DWORD *)rig != BRIDGE_STCLAIR_RIG_VTABLE || *(DWORD *)(rig + 0x0C) != expectedKey)
        return FALSE;
    DWORD boneCount = *(DWORD *)(rig + 0x18);
    return boneCount > 0 && boneCount <= BRIDGE_RETARGET_MAX_BONES &&
        (!expectedBoneCount || boneCount == expectedBoneCount);
}

static void BridgeAnimationRetargetLogStClaireWait(DWORD key, const char *reason) {
    DWORD now = GetTickCount();
    if (key != bridge_stclair_last_wait_log_key ||
        (DWORD)(now - bridge_stclair_last_wait_log_tick) >= 3000) {
        Log("Native render rig waiting: key=%08lx reason=%s",
            (unsigned long)key, reason);
        bridge_stclair_last_wait_log_key = key;
        bridge_stclair_last_wait_log_tick = now;
    }
}

/* Retain one reference per distinct rig. Multiple model variants can share it. */
static BOOL BridgeAnimationRetargetEnsureRenderRig(DWORD key, DWORD boneCount, DWORD *output) {
    static DWORD retainedRigs[32];
    if (BridgeAnimationRetargetIsRig(*output, key, boneCount)) return TRUE;
    unsigned freeSlot = 0;
    for (; freeSlot < ARRAYSIZE(retainedRigs) && retainedRigs[freeSlot]; ++freeSlot) {
        if (BridgeAnimationRetargetIsRig(retainedRigs[freeSlot], key, boneCount)) {
            *output = retainedRigs[freeSlot];
            return TRUE;
        }
    }
    if (freeSlot == ARRAYSIZE(retainedRigs)) return FALSE;

    BYTE *manager = (BYTE *)(uintptr_t)BRIDGE_STCLAIR_MANAGER;
    DWORD *registration = (DWORD *)(uintptr_t)BRIDGE_STCLAIR_MANAGER_REGISTRATION;
    if (!BridgeRange(manager, sizeof(DWORD), FALSE) ||
        *(DWORD *)manager != BRIDGE_STCLAIR_MANAGER_VTABLE ||
        !BridgeRange(registration, sizeof(*registration), FALSE) || !*registration) {
        BridgeAnimationRetargetLogStClaireWait(key,
                                                "ERCharacter manager is not registered");
        return FALSE;
    }

    typedef void *(__thiscall *GetCharacterResourceFn)(void *, uint32_t, uint32_t, uint32_t);
    typedef void (__thiscall *ReleaseCharacterResourceFn)(void *);
    GetCharacterResourceFn getResource =
        (GetCharacterResourceFn)(uintptr_t)BRIDGE_CHARACTER_GET_RESOURCE;
    ReleaseCharacterResourceFn releaseResource =
        (ReleaseCharacterResourceFn)(uintptr_t)BRIDGE_CHARACTER_RELEASE;

    void *resource = getResource(manager, key, 0, 0);
    if (!resource || !BridgeRange(resource, 0x1C, FALSE)) {
        BridgeAnimationRetargetLogStClaireWait(key,
                                                "resource manager returned no readable rig");
        return FALSE;
    }
    BOOL validResource = BridgeAnimationRetargetIsRig((DWORD)(uintptr_t)resource,
                                                       key,
                                                       boneCount);
    DWORD actualBoneCount = *(DWORD *)((BYTE *)resource + 0x18);
    if (!validResource) {
        if (*(DWORD *)resource == BRIDGE_STCLAIR_RIG_VTABLE) releaseResource(resource);
        Log("Native render rig rejected: resource=%08lx key=%08lx bones=%lu expected=%u",
            (unsigned long)(uintptr_t)resource,
            (unsigned long)*(DWORD *)((BYTE *)resource + 0x0C),
            (unsigned long)actualBoneCount, (unsigned)boneCount);
        return FALSE;
    }

    retainedRigs[freeSlot] = (DWORD)(uintptr_t)resource;
    *output = retainedRigs[freeSlot];
    Log("Native render rig retained: rig=%08lx key=%08lx bones=%u",
        (unsigned long)*output, (unsigned long)key,
        (unsigned)boneCount);
    return TRUE;
}

static BOOL BridgeAnimationRetargetEnsureMatrixHook(void) {
    if (bridge_eidy_table_clone_ready) return TRUE;
    BYTE *table = (BYTE *)(uintptr_t)BRIDGE_EIDY_TYPE_TABLE;
    static const BYTE expectedBuilder[BRIDGE_EIDY_BUILD_SIGNATURE_BYTES] =
        {0x55,0x8b,0xec,0x83,0xe4,0xf0,0x81,0xec,0x00,0x03,0x00,0x00};
    BYTE *builder = (BYTE *)(uintptr_t)BRIDGE_EIDY_MATRIX_BUILD;
    if (!BridgeRange(table, 2 * sizeof(DWORD), FALSE) ||
        !BridgeRange(builder, sizeof(expectedBuilder), FALSE) ||
        table[0] != 0x50 || table[1] != 0xe7 || table[2] != 0x61 || table[3] != 0x00 ||
        table[4] != 0x60 || table[5] != 0xb8 || table[6] != 0x61 || table[7] != 0x00 ||
        memcmp(builder, expectedBuilder, sizeof(expectedBuilder)) != 0) {
        Log("player matrix hook refused: EIDYModel callback signature mismatch");
        return FALSE;
    }
    bridge_eidy_table_clone[0] = *(DWORD *)table;
    bridge_eidy_table_clone[1] = (DWORD)(uintptr_t)BridgeEidyMatrixBuildHook;
    bridge_eidy_table_clone_ready = TRUE;
    return TRUE;
}

static BOOL BridgeAnimationRetargetSetPlayerTable(BYTE *component, DWORD table) {
    if (!component || !BridgeRange(component, sizeof(DWORD), TRUE)) return FALSE;
    DWORD protection;
    if (!VirtualProtect(component, sizeof(DWORD), PAGE_READWRITE, &protection)) return FALSE;
    *(DWORD *)component = table;
    DWORD ignored;
    VirtualProtect(component, sizeof(DWORD), protection, &ignored);
    FlushInstructionCache(GetCurrentProcess(), component, sizeof(DWORD));
    return TRUE;
}
static BOOL BridgeAnimationRetargetTrackPlayer(void) {
    DWORD now = GetTickCount();
    BOOL pendingDetach = !bridge_retarget_profile.active &&
        (bridge_retarget_actor != 0 || (!bridge_first_person_active && bridge_first_person_hook_actor != 0));
    if ((DWORD)(now - bridge_retarget_last_poll) < 250 && !pendingDetach) {
        BYTE *base = (BYTE *)GetModuleHandleW(NULL);
        if ((uintptr_t)base != 0x400000 || !bridge_retarget_profile.active) return FALSE;
        DWORD *actorPointer = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
        if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) || !*actorPointer) return FALSE;
        BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
        if (*actorPointer == bridge_retarget_actor) {
            if (!BridgeRange(actor, 0x134, FALSE) ||
                *(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey)
                return FALSE;
            BYTE *component = actor + BRIDGE_PLAYER_EIDY_OFFSET;
            if (BridgeRange(component, sizeof(DWORD), FALSE) &&
                *(DWORD *)component == (DWORD)(uintptr_t)bridge_eidy_table_clone)
                return TRUE;
            /* A model swap can replace the EIDY table after the previous poll.
               Once the actor key matches, reinstall immediately instead of
               waiting out the 250 ms idle poll interval. */
        }
        /* A newly allocated player actor also falls through for immediate
           validation and hook installation. */
    }
    bridge_retarget_last_poll = now;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return FALSE;
    DWORD *actorPointer = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) || !*actorPointer) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
    if (!BridgeRange(actor, 0x1B8, TRUE) || *(DWORD *)actor != BRIDGE_PLAYER_ACTOR_VTABLE) return FALSE;
    BYTE *component = actor + BRIDGE_PLAYER_EIDY_OFFSET;
    if (!BridgeRange(component, 0x5C, TRUE)) return FALSE;

    if (!bridge_retarget_profile.active) {
        DWORD currentTable = *(DWORD *)component;
        if (bridge_first_person_active) {
            if (currentTable != BRIDGE_EIDY_TYPE_TABLE &&
                currentTable != (DWORD)(uintptr_t)bridge_eidy_table_clone) return FALSE;
            if (!BridgeAnimationRetargetEnsureMatrixHook()) return FALSE;
            if (*(DWORD *)component != (DWORD)(uintptr_t)bridge_eidy_table_clone &&
                !BridgeAnimationRetargetSetPlayerTable(component,
                    (DWORD)(uintptr_t)bridge_eidy_table_clone)) return FALSE;
            bridge_first_person_hook_actor = *actorPointer;
            bridge_retarget_actor = 0;
            bridge_stclair_matrix_palette = 0;
            bridge_stclair_matrix_actor = 0;
            bridge_stclair_matrix_frame = 0;
            return TRUE;
        }
        if ((bridge_retarget_actor == *actorPointer ||
             bridge_first_person_hook_actor == *actorPointer) &&
            currentTable == (DWORD)(uintptr_t)bridge_eidy_table_clone)
            BridgeAnimationRetargetSetPlayerTable(component, BRIDGE_EIDY_TYPE_TABLE);
        bridge_first_person_hook_actor = 0;
        bridge_retarget_actor = 0;
        bridge_stclair_matrix_palette = 0;
        bridge_stclair_matrix_actor = 0;
        bridge_stclair_matrix_frame = 0;
        return TRUE;
    }
    if (*(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey) return FALSE;

    BOOL nativeRenderRig = bridge_retarget_profile.renderRigKey != 0;
    if (nativeRenderRig) {
        if (!BridgeAnimationRetargetEnsureRenderRig(bridge_retarget_profile.renderRigKey,
                bridge_retarget_profile.targetBoneCount, &bridge_stclair_render_rig) ||
            !BridgeAnimationRetargetInstallRenderHooks()) return FALSE;
    } else {
        bridge_stclair_matrix_palette = 0;
        bridge_stclair_matrix_actor = 0;
        bridge_stclair_matrix_frame = 0;
    }

    DWORD currentTable = *(DWORD *)component;
    if (currentTable != BRIDGE_EIDY_TYPE_TABLE &&
        currentTable != (DWORD)(uintptr_t)bridge_eidy_table_clone) return FALSE;
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!BridgeAnimationRetargetProfileMatches(component, &actualRigKey, &actualBoneCount)) {
        if (bridge_retarget_last_mismatch_key != bridge_retarget_profile.targetResourceKey) {
            DWORD expectedSourceRig = BridgeLiveUsesNicoleRig(bridge_retarget_profile.targetResourceKey)
                ? BRIDGE_NICOLE_RIG_KEY : BRIDGE_HARRY_RIG_KEY;
            Log("animation retarget waiting for player pose layout: model=%08lx runtimeRig=%08lx bones=%lu wantedSourceRig=%08lx/%u",
                (unsigned long)bridge_retarget_profile.targetResourceKey,
                (unsigned long)actualRigKey, (unsigned long)actualBoneCount,
                (unsigned long)expectedSourceRig,
                (unsigned)bridge_retarget_profile.sourceBoneCount);
            bridge_retarget_last_mismatch_key = bridge_retarget_profile.targetResourceKey;
        }
        return FALSE;
    }

    if (!nativeRenderRig && !BridgeAnimationRetargetInstallRenderHooks()) return FALSE;

    if (!BridgeAnimationRetargetEnsureMatrixHook()) return FALSE;

    if (*(DWORD *)component != (DWORD)(uintptr_t)bridge_eidy_table_clone) {
        DWORD protection;
        if (!VirtualProtect(component, sizeof(DWORD), PAGE_READWRITE, &protection)) return FALSE;
        *(DWORD *)component = (DWORD)(uintptr_t)bridge_eidy_table_clone;
        DWORD ignored;
        VirtualProtect(component, sizeof(DWORD), protection, &ignored);
        FlushInstructionCache(GetCurrentProcess(), component, sizeof(DWORD));
    }
    if (bridge_retarget_actor != *actorPointer ||
        bridge_retarget_last_applied_key != bridge_retarget_profile.targetResourceKey) {
        bridge_stclair_matrix_palette = 0;
        bridge_stclair_matrix_actor = 0;
        bridge_stclair_matrix_frame = 0;
        bridge_stclair_matrix_attempt_actor = 0;
        bridge_stclair_matrix_attempt_frame = 0;
        if (nativeRenderRig) {
            Log("animation retarget attached to player: actor=%08lx model=%08lx runtimeRig=%08lx/%lu renderRig=%08lx/%u",
                (unsigned long)*actorPointer,
                (unsigned long)bridge_retarget_profile.targetResourceKey,
                (unsigned long)actualRigKey, (unsigned long)actualBoneCount,
                (unsigned long)bridge_retarget_profile.renderRigKey,
                (unsigned)bridge_retarget_profile.targetBoneCount);
        } else {
            Log("animation retarget attached to player: actor=%08lx model=%08lx rig=%08lx bones=%lu",
                (unsigned long)*actorPointer,
                (unsigned long)bridge_retarget_profile.targetResourceKey,
                (unsigned long)actualRigKey, (unsigned long)actualBoneCount);
        }
        bridge_retarget_actor = *actorPointer;
        bridge_retarget_last_applied_key = bridge_retarget_profile.targetResourceKey;
    }
    return TRUE;
}

typedef struct BridgeRetargetMatrix {
    float value[4][4];
} BridgeRetargetMatrix;
static BOOL BridgeRetargetApplyCenterPivotRebase(BYTE *component, DWORD palette, DWORD frame);

static void BridgeRetargetMatrixIdentity(BridgeRetargetMatrix *matrix) {
    ZeroMemory(matrix, sizeof(*matrix));
    matrix->value[0][0] = 1.0f;
    matrix->value[1][1] = 1.0f;
    matrix->value[2][2] = 1.0f;
    matrix->value[3][3] = 1.0f;
}

static void BridgeRetargetMatrixMultiply(const BridgeRetargetMatrix *left,
                                          const BridgeRetargetMatrix *right,
                                          BridgeRetargetMatrix *output) {
    BridgeRetargetMatrix result;
    for (int row = 0; row < 4; ++row) {
        for (int column = 0; column < 4; ++column) {
            float value = 0.0f;
            for (int index = 0; index < 4; ++index)
                value += left->value[row][index] * right->value[index][column];
            result.value[row][column] = value;
        }
    }
    *output = result;
}

/* Apply a world-space translation to a complete skinning palette without
 * touching rotation or scale channels. Validate the full operation first so a
 * bad frame cannot leave a partially shifted palette. */
static BOOL BridgeRetargetApplyPaletteTranslation(BridgeRetargetMatrix *palette,
                                                   uint16_t boneCount,
                                                   const float delta[3]) {
    if (!palette || !delta || !boneCount || boneCount > BRIDGE_RETARGET_MAX_BONES ||
        !BridgeRange(palette, (SIZE_T)boneCount * sizeof(*palette), TRUE)) return FALSE;
    for (int axis = 0; axis < 3; ++axis)
        if (!isfinite(delta[axis])) return FALSE;
    for (uint16_t bone = 0; bone < boneCount; ++bone)
        for (int axis = 0; axis < 3; ++axis)
            if (!isfinite(palette[bone].value[3][axis]) ||
                !isfinite(palette[bone].value[3][axis] + delta[axis])) return FALSE;
    for (uint16_t bone = 0; bone < boneCount; ++bone)
        for (int axis = 0; axis < 3; ++axis)
            palette[bone].value[3][axis] += delta[axis];
    return TRUE;
}
static BOOL BridgeRetargetSkinnedContactPoint(DWORD paletteAddress, uint16_t boneCount,
                                              const BridgeRetargetContactPoint *point,
                                              float output[3]) {
    if (!point || !BridgeRange((void *)(uintptr_t)paletteAddress,
                               (SIZE_T)boneCount * 64u, FALSE)) return FALSE;
    float total = 0.0f;
    memset(output, 0, 3 * sizeof(float));
    for (int influence = 0; influence < 4; ++influence) {
        float weight = (float)point->weights[influence];
        if (weight <= 0.0f) continue;
        uint16_t bone = point->boneIndices[influence];
        if (bone >= boneCount) return FALSE;
        const float *m = (const float *)(uintptr_t)(paletteAddress + (DWORD)bone * 64u);
        for (int axis = 0; axis < 3; ++axis) {
            float transformed = point->position[0] * m[axis] +
                point->position[1] * m[4 + axis] +
                point->position[2] * m[8 + axis] + m[12 + axis];
            if (!isfinite(transformed)) return FALSE;
            output[axis] += transformed * weight;
        }
        total += weight;
    }
    if (!(total > 0.0f) || !isfinite(total)) return FALSE;
    for (int axis = 0; axis < 3; ++axis) output[axis] /= total;
    return TRUE;
}

static void BridgeRetargetTransformPoint(const BridgeRetargetMatrix *matrix,
                                         const float point[3], float output[3]) {
    for (int axis = 0; axis < 3; ++axis)
        output[axis] = point[0] * matrix->value[0][axis] +
                       point[1] * matrix->value[1][axis] +
                       point[2] * matrix->value[2][axis] +
                       matrix->value[3][axis];
}

/* Match the lowest posed sole against the live source animation, in the
 * same space in which the renderer consumes the skin matrices. This carries
 * the source's jump height through without changing actor physics. */
static void BridgeRetargetMatchRosterSoles(DWORD sourcePalette, DWORD targetPalette) {
    if (sourcePalette == targetPalette) return;
    float sourceZ = FLT_MAX, targetZ = FLT_MAX;
    for (int side = 0; side < 2; ++side) {
        float source[3], target[3];
        if (!BridgeRetargetSkinnedContactPoint(sourcePalette, bridge_retarget_profile.sourceBoneCount,
                &bridge_retarget_profile.contactPoints[side], source) ||
            !BridgeRetargetSkinnedContactPoint(targetPalette, bridge_retarget_profile.targetBoneCount,
                &bridge_retarget_profile.contactPoints[side + 2], target)) return;
        sourceZ = fminf(sourceZ, source[2]);
        targetZ = fminf(targetZ, target[2]);
    }
    float delta[3] = {0.0f, 0.0f, sourceZ - targetZ};
    if (fabsf(delta[2]) > 20.0f) return;
    if (BridgeRetargetApplyPaletteTranslation((BridgeRetargetMatrix *)(uintptr_t)targetPalette,
            bridge_retarget_profile.targetBoneCount, delta)) {
        static DWORD lastModelKey;
        if (lastModelKey != bridge_retarget_profile.targetResourceKey) {
            lastModelKey = bridge_retarget_profile.targetResourceKey;
            Log("roster soles aligned: key=%08lx sourceZ=%.3f targetZ=%.3f deltaZ=%+.3f",
                (unsigned long)lastModelKey, sourceZ, targetZ, delta[2]);
        }
    }
}

typedef struct BridgeGroundContactHistory {
    DWORD actor;
    DWORD frame;
    DWORD tick;
    float previousSourcePoints[2][3];
    float lastContactDelta[2][3];
    float supportBlend[2];
    float groundZ;
    BOOL pointValid[2];
    BOOL groundValid;
    DWORD traceTick;
} BridgeGroundContactHistory;

static BridgeGroundContactHistory bridge_ground_contact_history;

static BOOL BridgeRetargetApplyDynamicGroundContact(DWORD actor, DWORD frame,
                                                     DWORD sourcePalette, DWORD targetPalette,
                                                     DWORD actorMatrixAddress) {
    if (!bridge_retarget_profile.dynamicGroundContactEnabled || !actor ||
        !BridgeRange((void *)(uintptr_t)actorMatrixAddress, sizeof(BridgeRetargetMatrix), FALSE))
        return FALSE;
    if (bridge_ground_contact_history.actor == actor &&
        bridge_ground_contact_history.frame == frame) return FALSE;
    if (bridge_ground_contact_history.actor != actor) {
        ZeroMemory(&bridge_ground_contact_history, sizeof(bridge_ground_contact_history));
        bridge_ground_contact_history.actor = actor;
    }

    const BridgeRetargetMatrix *actorMatrix =
        (const BridgeRetargetMatrix *)(uintptr_t)actorMatrixAddress;
    int sourceRoot = -1;
    for (uint16_t index = 0; index < bridge_retarget_profile.sourceBoneCount; ++index)
        if (bridge_retarget_profile.sourceBones[index].flags & BRIDGE_RETARGET_BONE_ROOT_MOTION) {
            if (sourceRoot >= 0) return FALSE;
            sourceRoot = index;
        }
    if (sourceRoot < 0) return FALSE;

    float sourceRootGround[3];
    memcpy(sourceRootGround, bridge_retarget_profile.sourceBones[sourceRoot].position,
           sizeof(sourceRootGround));
    sourceRootGround[2] += bridge_retarget_profile.sourceGroundPlaneOffsetZ;
    float groundPoint[3];
    BridgeRetargetTransformPoint(actorMatrix, sourceRootGround, groundPoint);
    if (!isfinite(groundPoint[2])) return FALSE;
    if (!bridge_ground_contact_history.groundValid) {
        bridge_ground_contact_history.groundZ = groundPoint[2];
        bridge_ground_contact_history.groundValid = TRUE;
    }

    DWORD now = GetTickCount();
    DWORD elapsed = bridge_ground_contact_history.tick
        ? (DWORD)(now - bridge_ground_contact_history.tick) : 0;
    BOOL continuousFrame = bridge_ground_contact_history.frame != 0 &&
        elapsed > 0 && elapsed <= 250u;
    float height = 0.0f, minimumZ = FLT_MAX, maximumZ = -FLT_MAX;
    for (uint16_t index = 0; index < bridge_retarget_profile.sourceBoneCount; ++index) {
        float z = bridge_retarget_profile.sourceBones[index].position[2];
        if (!isfinite(z)) return FALSE;
        if (z < minimumZ) minimumZ = z;
        if (z > maximumZ) maximumZ = z;
    }
    height = maximumZ - minimumZ;
    if (!(height > 0.1f) || !isfinite(height)) height = 1.0f;
    float speedLimit = height * 0.05f;
    float groundTolerance = fmaxf(0.025f, height * 0.015f);
    float totalBlend = 0.0f, correction[3] = {0,0,0};
    float sourcePoints[2][3], targetPoints[2][3];
    float sourceSpeeds[2] = {-1.0f, -1.0f};
    BOOL sourceNearGround[2] = {FALSE, FALSE};
    BOOL sourceSlow[2] = {FALSE, FALSE};
    for (int side = 0; side < 2; ++side) {
        if (!BridgeRetargetSkinnedContactPoint(sourcePalette,
                bridge_retarget_profile.sourceBoneCount,
                &bridge_retarget_profile.contactPoints[side], sourcePoints[side]) ||
            !BridgeRetargetSkinnedContactPoint(targetPalette,
                bridge_retarget_profile.targetBoneCount,
                &bridge_retarget_profile.contactPoints[side + 2], targetPoints[side])) return FALSE;

        float wanted = 0.0f;
        if (continuousFrame && bridge_ground_contact_history.pointValid[side]) {
            float dx = sourcePoints[side][0] - bridge_ground_contact_history.previousSourcePoints[side][0];
            float dy = sourcePoints[side][1] - bridge_ground_contact_history.previousSourcePoints[side][1];
            float dz = sourcePoints[side][2] - bridge_ground_contact_history.previousSourcePoints[side][2];
            float speed = sqrtf(dx * dx + dy * dy + dz * dz) * 1000.0f / (float)elapsed;
            sourceSpeeds[side] = speed;
            sourceSlow[side] = isfinite(speed) && speed <= speedLimit;
            sourceNearGround[side] =
                fabsf(sourcePoints[side][2] - bridge_ground_contact_history.groundZ) <= groundTolerance;
            if (sourceSlow[side] && sourceNearGround[side])
                wanted = 1.0f;
        }
        float blendStep = continuousFrame ? fminf(1.0f, (float)elapsed / 60.0f) : 0.0f;
        if (wanted > bridge_ground_contact_history.supportBlend[side])
            bridge_ground_contact_history.supportBlend[side] = fminf(wanted,
                bridge_ground_contact_history.supportBlend[side] + blendStep);
        else
            bridge_ground_contact_history.supportBlend[side] = fmaxf(wanted,
                bridge_ground_contact_history.supportBlend[side] - blendStep);
        if (wanted > 0.0f)
            bridge_ground_contact_history.lastContactDelta[side][2] =
                sourcePoints[side][2] - targetPoints[side][2];
        if (bridge_ground_contact_history.supportBlend[side] > 0.001f) {
            float weight = bridge_ground_contact_history.supportBlend[side];
            /* Sole contact constrains height. The source/target foot paths can
               differ horizontally because their proportions and pivots differ;
               translating the whole render palette sideways makes a false
               planted-foot match visible as a ledge/animation snap. */
            correction[2] += bridge_ground_contact_history.lastContactDelta[side][2] * weight;
            totalBlend += weight;
        }
        memcpy(bridge_ground_contact_history.previousSourcePoints[side], sourcePoints[side],
               sizeof(sourcePoints[side]));
        bridge_ground_contact_history.pointValid[side] = TRUE;
    }
    bridge_ground_contact_history.frame = frame;
    bridge_ground_contact_history.tick = now;
    if (!(totalBlend > 0.0f)) {
#ifdef GIZMO_RETARGET_TRACE
        DWORD traceNow = GetTickCount();
        if (!bridge_ground_contact_history.traceTick ||
            (DWORD)(traceNow - bridge_ground_contact_history.traceTick) >= 200u) {
            bridge_ground_contact_history.traceTick = traceNow;
            Log("StClair sole rejected: frame=%08lx actorZ=%.4f ground=%.4f tolerance=%.4f speedLimit=%.4f left=(z=%.4f dz=%.4f v=%.4f near=%u slow=%u) right=(z=%.4f dz=%.4f v=%.4f near=%u slow=%u)",
                (unsigned long)frame, actorMatrix->value[3][2],
                bridge_ground_contact_history.groundZ, groundTolerance, speedLimit,
                sourcePoints[0][2], sourcePoints[0][2] - bridge_ground_contact_history.groundZ,
                sourceSpeeds[0], (unsigned)sourceNearGround[0], (unsigned)sourceSlow[0],
                sourcePoints[1][2], sourcePoints[1][2] - bridge_ground_contact_history.groundZ,
                sourceSpeeds[1], (unsigned)sourceNearGround[1], (unsigned)sourceSlow[1]);
        }
#endif
        return FALSE;
    }
    float correctionStrength = fmaxf(bridge_ground_contact_history.supportBlend[0],
                                         bridge_ground_contact_history.supportBlend[1]);
    for (int axis = 0; axis < 3; ++axis)
        correction[axis] = (correction[axis] / totalBlend) * correctionStrength;

    if (!BridgeRange((void *)(uintptr_t)targetPalette,
                     (SIZE_T)bridge_retarget_profile.targetBoneCount * 64u, TRUE)) return FALSE;
    for (uint16_t bone = 0; bone < bridge_retarget_profile.targetBoneCount; ++bone) {
        float *matrix = (float *)(uintptr_t)(targetPalette + (DWORD)bone * 64u);
        for (int axis = 0; axis < 3; ++axis) {
            matrix[12 + axis] += correction[axis];
            if (!isfinite(matrix[12 + axis])) return FALSE;
        }
    }
#ifdef GIZMO_RETARGET_TRACE
    DWORD traceNow = GetTickCount();
    if (!bridge_ground_contact_history.traceTick ||
        (DWORD)(traceNow - bridge_ground_contact_history.traceTick) >= 200u) {
        bridge_ground_contact_history.traceTick = traceNow;
        Log("StClair posed sole correction: frame=%08lx blend=%.3f,%.3f ground=%.4f srcZ=%.4f,%.4f dstZ=%.4f,%.4f delta=(%.5f,%.5f,%.5f)",
            (unsigned long)frame, bridge_ground_contact_history.supportBlend[0],
            bridge_ground_contact_history.supportBlend[1], bridge_ground_contact_history.groundZ,
            sourcePoints[0][2], sourcePoints[1][2], targetPoints[0][2], targetPoints[1][2],
            correction[0], correction[1], correction[2]);
    }
#endif
    return TRUE;
}

static BOOL BridgeRetargetMatrixFromPose(const BYTE *pose, const float pivot[3],
                                         float translationScale,
                                         BridgeRetargetMatrix *output) {
    float x = *(const float *)(pose + 0x00);
    float y = *(const float *)(pose + 0x04);
    float z = *(const float *)(pose + 0x08);
    float w = *(const float *)(pose + 0x0C);
    float length = sqrtf(x * x + y * y + z * z + w * w);
    if (!(length > 1e-8f) || !isfinite(length)) return FALSE;
    x /= length; y /= length; z /= length; w /= length;

    float sx = *(const float *)(pose + 0x20);
    float sy = *(const float *)(pose + 0x24);
    float sz = *(const float *)(pose + 0x28);
    float tx = *(const float *)(pose + 0x10) * translationScale;
    float ty = *(const float *)(pose + 0x14) * translationScale;
    float tz = *(const float *)(pose + 0x18) * translationScale;
    if (!isfinite(sx) || !isfinite(sy) || !isfinite(sz) ||
        !isfinite(tx) || !isfinite(ty) || !isfinite(tz)) return FALSE;

    BridgeRetargetMatrixIdentity(output);
    float (*m)[4] = output->value;
    m[0][0] = sx * (1.0f - 2.0f * (y * y + z * z));
    m[0][1] = sx * (2.0f * (x * y + z * w));
    m[0][2] = sx * (2.0f * (x * z - y * w));
    m[1][0] = sy * (2.0f * (x * y - z * w));
    m[1][1] = sy * (1.0f - 2.0f * (x * x + z * z));
    m[1][2] = sy * (2.0f * (y * z + x * w));
    m[2][0] = sz * (2.0f * (x * z + y * w));
    m[2][1] = sz * (2.0f * (y * z - x * w));
    m[2][2] = sz * (1.0f - 2.0f * (x * x + y * y));

    m[3][0] = -pivot[0] * m[0][0] - pivot[1] * m[1][0] - pivot[2] * m[2][0] + pivot[0] + tx;
    m[3][1] = -pivot[0] * m[0][1] - pivot[1] * m[1][1] - pivot[2] * m[2][1] + pivot[1] + ty;
    m[3][2] = -pivot[0] * m[0][2] - pivot[1] * m[1][2] - pivot[2] * m[2][2] + pivot[2] + tz;
    return TRUE;
}

static BOOL BridgeRetargetMatrixInvertAffine(const BridgeRetargetMatrix *matrix,
                                             BridgeRetargetMatrix *output) {
    const float (*m)[4] = matrix->value;
    float determinant = m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) -
                        m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) +
                        m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]);
    if (!isfinite(determinant) || fabsf(determinant) < 1e-9f) return FALSE;
    float inverse = 1.0f / determinant;
    BridgeRetargetMatrixIdentity(output);
    float (*r)[4] = output->value;
    r[0][0] =  (m[1][1] * m[2][2] - m[1][2] * m[2][1]) * inverse;
    r[0][1] =  (m[0][2] * m[2][1] - m[0][1] * m[2][2]) * inverse;
    r[0][2] =  (m[0][1] * m[1][2] - m[0][2] * m[1][1]) * inverse;
    r[1][0] =  (m[1][2] * m[2][0] - m[1][0] * m[2][2]) * inverse;
    r[1][1] =  (m[0][0] * m[2][2] - m[0][2] * m[2][0]) * inverse;
    r[1][2] =  (m[0][2] * m[1][0] - m[0][0] * m[1][2]) * inverse;
    r[2][0] =  (m[1][0] * m[2][1] - m[1][1] * m[2][0]) * inverse;
    r[2][1] =  (m[0][1] * m[2][0] - m[0][0] * m[2][1]) * inverse;
    r[2][2] =  (m[0][0] * m[1][1] - m[0][1] * m[1][0]) * inverse;
    for (int column = 0; column < 3; ++column)
        r[3][column] = -(m[3][0] * r[0][column] + m[3][1] * r[1][column] + m[3][2] * r[2][column]);
    return TRUE;
}

static BOOL BridgeRetargetPoseFromMatrix(const BridgeRetargetMatrix *matrix,
                                          const float pivot[3], BYTE *pose) {
    const float (*m)[4] = matrix->value;
    float scale[3];
    for (int row = 0; row < 3; ++row) {
        scale[row] = sqrtf(m[row][0] * m[row][0] + m[row][1] * m[row][1] + m[row][2] * m[row][2]);
        if (!(scale[row] > 1e-8f) || !isfinite(scale[row])) return FALSE;
    }
    float determinant = m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) -
                        m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) +
                        m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]);
    if (determinant < 0.0f) scale[0] = -scale[0];

    float r[3][3];
    for (int row = 0; row < 3; ++row)
        for (int column = 0; column < 3; ++column)
            r[row][column] = m[row][column] / scale[row];
    float qx, qy, qz, qw;
    float trace = r[0][0] + r[1][1] + r[2][2];
    if (trace > 0.0f) {
        float s = sqrtf(trace + 1.0f) * 2.0f;
        qw = 0.25f * s;
        qx = (r[1][2] - r[2][1]) / s;
        qy = (r[2][0] - r[0][2]) / s;
        qz = (r[0][1] - r[1][0]) / s;
    } else if (r[0][0] > r[1][1] && r[0][0] > r[2][2]) {
        float s = sqrtf(1.0f + r[0][0] - r[1][1] - r[2][2]) * 2.0f;
        qw = (r[1][2] - r[2][1]) / s;
        qx = 0.25f * s;
        qy = (r[0][1] + r[1][0]) / s;
        qz = (r[0][2] + r[2][0]) / s;
    } else if (r[1][1] > r[2][2]) {
        float s = sqrtf(1.0f + r[1][1] - r[0][0] - r[2][2]) * 2.0f;
        qw = (r[2][0] - r[0][2]) / s;
        qx = (r[0][1] + r[1][0]) / s;
        qy = 0.25f * s;
        qz = (r[1][2] + r[2][1]) / s;
    } else {
        float s = sqrtf(1.0f + r[2][2] - r[0][0] - r[1][1]) * 2.0f;
        qw = (r[0][1] - r[1][0]) / s;
        qx = (r[0][2] + r[2][0]) / s;
        qy = (r[1][2] + r[2][1]) / s;
        qz = 0.25f * s;
    }
    float qLength = sqrtf(qx * qx + qy * qy + qz * qz + qw * qw);
    if (!(qLength > 1e-8f) || !isfinite(qLength)) return FALSE;
    qx /= qLength; qy /= qLength; qz /= qLength; qw /= qLength;

    float tx = m[3][0] + pivot[0] * m[0][0] + pivot[1] * m[1][0] + pivot[2] * m[2][0] - pivot[0];
    float ty = m[3][1] + pivot[0] * m[0][1] + pivot[1] * m[1][1] + pivot[2] * m[2][1] - pivot[1];
    float tz = m[3][2] + pivot[0] * m[0][2] + pivot[1] * m[1][2] + pivot[2] * m[2][2] - pivot[2];
    if (!isfinite(tx) || !isfinite(ty) || !isfinite(tz)) return FALSE;

    ZeroMemory(pose, BRIDGE_POSE_STRIDE);
    *(float *)(pose + 0x00) = qx;
    *(float *)(pose + 0x04) = qy;
    *(float *)(pose + 0x08) = qz;
    *(float *)(pose + 0x0C) = qw;
    *(float *)(pose + 0x10) = tx;
    *(float *)(pose + 0x14) = ty;
    *(float *)(pose + 0x18) = tz;
    *(float *)(pose + 0x20) = scale[0];
    *(float *)(pose + 0x24) = scale[1];
    *(float *)(pose + 0x28) = scale[2];
    /* The game matrix builder gates rotation/translation/scale on this 3-bit mask. */
    *(uint32_t *)(pose + 0x1C) = 7u;
    return TRUE;
}

static BOOL BridgeRetargetResolveSource(uint16_t index, const BYTE *sourcePose,
                                        const float *translationScales,
                                        BridgeRetargetMatrix *matrices, BYTE *state) {
    if (state[index] == 2) return TRUE;
    if (state[index] == 1) return FALSE;
    state[index] = 1;
    BridgeRetargetBone *bone = &bridge_retarget_profile.sourceBones[index];
    if (bone->flags & BRIDGE_RETARGET_BONE_FIXED_ROOT) {
        BridgeRetargetMatrixIdentity(&matrices[index]);
        state[index] = 2;
        return TRUE;
    }
    BridgeRetargetMatrix parent, local;
    BridgeRetargetMatrixIdentity(&parent);
    if (bone->parentIndex >= 0 &&
        !BridgeRetargetResolveSource((uint16_t)bone->parentIndex, sourcePose,
                                     translationScales, matrices, state)) return FALSE;
    if (bone->parentIndex >= 0) parent = matrices[bone->parentIndex];
    const BYTE *sourceChannels = sourcePose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
    BYTE neutralPose[BRIDGE_POSE_STRIDE];
    if (bone->flags & BRIDGE_RETARGET_BONE_IGNORE_ANIMATION) {
        ZeroMemory(neutralPose, sizeof(neutralPose));
        *(float *)(neutralPose + 0x0C) = 1.0f;
        *(float *)(neutralPose + 0x20) = 1.0f;
        *(float *)(neutralPose + 0x24) = 1.0f;
        *(float *)(neutralPose + 0x28) = 1.0f;
        sourceChannels = neutralPose;
    }
    if (!BridgeRetargetMatrixFromPose(sourceChannels, bone->position,
                                      translationScales[index], &local)) return FALSE;
    BridgeRetargetMatrixMultiply(&local, &parent, &matrices[index]);
    state[index] = 2;
    return TRUE;
}

/* Blend local rotation deltas from identity toward the live Harry pose. Keep
   translations and scale intact: positional channels can contain crouch or other
   placement motion. The fixed root stays under the existing placement policy.
   This is rotation amplitude, not a foot-contact solver: changing leg angles can
   still change foot height even when all positional channels are preserved. */
static void BridgeRetargetScaleSourceMotion(BYTE *sourcePose, uint16_t sourceCount,
                                             float strength) {
    if (!isfinite(strength) || strength >= 1.0f) return;
    if (strength < 0.0f) strength = 0.0f;
    for (uint16_t index = 0; index < sourceCount; ++index) {
        if (bridge_retarget_profile.sourceBones[index].flags & BRIDGE_RETARGET_BONE_FIXED_ROOT)
            continue;
        BYTE *channels = sourcePose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
        float x = *(float *)(channels + 0x00);
        float y = *(float *)(channels + 0x04);
        float z = *(float *)(channels + 0x08);
        float w = *(float *)(channels + 0x0C);
        float length = sqrtf(x * x + y * y + z * z + w * w);
        /* Fade proportional correction out as strength approaches 100%, so the
           legacy endpoint is continuous. At zero the rotation remains neutral.
           For ratio in [0,1], s*(ratio+s*(1-ratio)) is monotonic on [0,1]. */
        float rotationRatio = bridge_retarget_profile.sourceRotationRatios[index];
        float rotationStrength = strength * (rotationRatio + strength * (1.0f - rotationRatio));
        if (rotationStrength > 1.0f) rotationStrength = 1.0f;
        if (rotationStrength < 0.0f) rotationStrength = 0.0f;
        if (length > 1e-8f && isfinite(length)) {
            x /= length; y /= length; z /= length; w /= length;
            if (w < 0.0f) { x = -x; y = -y; z = -z; w = -w; }
            if (rotationStrength <= 0.000001f) {
                x = 0.0f; y = 0.0f; z = 0.0f; w = 1.0f;
            } else {
                float angle = acosf(fmaxf(-1.0f, fminf(1.0f, w)));
                float sine = sinf(angle);
                if (fabsf(sine) > 1e-6f) {
                    float ratio = sinf(angle * rotationStrength) / sine;
                    x *= ratio; y *= ratio; z *= ratio;
                    w = cosf(angle * rotationStrength);
                } else {
                    x *= rotationStrength; y *= rotationStrength; z *= rotationStrength;
                    w = 1.0f + (w - 1.0f) * rotationStrength;
                    float blendedLength = sqrtf(x * x + y * y + z * z + w * w);
                    if (blendedLength > 1e-8f && isfinite(blendedLength)) {
                        x /= blendedLength; y /= blendedLength; z /= blendedLength; w /= blendedLength;
                    }
                }
            }
            *(float *)(channels + 0x00) = x;
            *(float *)(channels + 0x04) = y;
            *(float *)(channels + 0x08) = z;
            *(float *)(channels + 0x0C) = w;
        }
    }
}

static BOOL BridgeRetargetResolveTarget(uint16_t index, const BYTE *sourcePose,
                                        const BridgeRetargetMatrix *sourceMatrices,
                                        BYTE *targetPose, BridgeRetargetMatrix *targetMatrices,
                                        BYTE *state) {
    if (state[index] == 2) return TRUE;
    if (state[index] == 1) return FALSE;
    state[index] = 1;
    BridgeRetargetBone *bone = &bridge_retarget_profile.targetBones[index];
    BridgeRetargetMatrix parent, local, inverseParent;
    BridgeRetargetMatrixIdentity(&parent);
    if (bone->parentIndex >= 0 &&
        !BridgeRetargetResolveTarget((uint16_t)bone->parentIndex, sourcePose, sourceMatrices,
                                     targetPose, targetMatrices, state)) return FALSE;
    if (bone->parentIndex >= 0) parent = targetMatrices[bone->parentIndex];

    int sourceIndex = BridgeRetargetSourceForTarget(index, NULL);
    BYTE *slot = targetPose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
    if (sourceIndex < 0) {
        ZeroMemory(slot, BRIDGE_POSE_STRIDE);
        *(float *)(slot + 0x0C) = 1.0f;
        *(float *)(slot + 0x20) = 1.0f;
        *(float *)(slot + 0x24) = 1.0f;
        *(float *)(slot + 0x28) = 1.0f;
        targetMatrices[index] = parent;
    } else if (bone->flags & BRIDGE_RETARGET_BONE_DIRECT_CHANNEL) {
        float translationScale = 1.0f;
        if (BridgeRetargetSourceForTarget(index, &translationScale) != sourceIndex) return FALSE;
        memcpy(slot, sourcePose + (SIZE_T)sourceIndex * BRIDGE_POSE_STRIDE,
               BRIDGE_POSE_STRIDE);
        for (int axis = 0; axis < 3; ++axis)
            *(float *)(slot + 0x10 + axis * sizeof(float)) *= translationScale;
        *(uint32_t *)(slot + 0x1C) = 7u;
        BridgeRetargetMatrix rebuilt;
        if (!BridgeRetargetMatrixFromPose(slot, bone->position, 1.0f, &rebuilt)) return FALSE;
        BridgeRetargetMatrixMultiply(&rebuilt, &parent, &targetMatrices[index]);
    } else {
        if (!BridgeRetargetMatrixInvertAffine(&parent, &inverseParent)) return FALSE;
        BridgeRetargetMatrix mappedSource = sourceMatrices[sourceIndex];
        const BridgeRetargetBone *sourceBone = &bridge_retarget_profile.sourceBones[sourceIndex];
        if (sourceBone->flags & BRIDGE_RETARGET_BONE_COLLAPSED_SEGMENT_END) {
            int rootIndex = BridgeRetargetCollapsedSegmentRootIndex(
                &bridge_retarget_profile, (uint16_t)sourceIndex);
            if (rootIndex < 0) return FALSE;
            /* Put the combined source orientation at the first joint's origin. The
               endpoint distance used for its rotation ratio was measured separately.
               The root can be several source joints above this mapped segment end. */
            for (int axis = 0; axis < 3; ++axis)
                mappedSource.value[3][axis] = sourceMatrices[rootIndex].value[3][axis];
        }
        BridgeRetargetMatrixMultiply(&mappedSource, &inverseParent, &local);
        if (!BridgeRetargetPoseFromMatrix(&local, bone->position, slot)) return FALSE;
        BridgeRetargetMatrix rebuilt;
        if (!BridgeRetargetMatrixFromPose(slot, bone->position, 1.0f, &rebuilt)) return FALSE;
        BridgeRetargetMatrixMultiply(&rebuilt, &parent, &targetMatrices[index]);
    }
    state[index] = 2;
    return TRUE;
}

static BOOL BridgeAnimationRetargetApplyNativePose(BYTE *pose) {
    uint16_t sourceCount = bridge_retarget_profile.sourceBoneCount;
    BYTE sourcePose[BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE];
    if (sourceCount == 0 || sourceCount > BRIDGE_RETARGET_MAX_BONES ||
        bridge_retarget_profile.targetBoneCount == 0 ||
        bridge_retarget_profile.targetBoneCount > BRIDGE_RETARGET_MAX_BONES) return FALSE;

    memcpy(sourcePose, pose, (SIZE_T)sourceCount * BRIDGE_POSE_STRIDE);
    BridgeRetargetScaleSourceMotion(sourcePose, sourceCount,
                                    bridge_retarget_profile.motionStrength);
    if (!BridgeRetargetBuildNativeTargetPose(sourcePose, pose)) return FALSE;

    BridgeRetargetPlaceRoot(pose);
#ifdef GIZMO_RETARGET_TRACE
    BridgeRetargetTraceNativePose(sourcePose, pose);
#endif
    return TRUE;
}
static BOOL BridgeAnimationRetargetPoseBuffer(void *self, BYTE **poseOutput, SIZE_T *lengthOutput) {
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!BridgeAnimationRetargetProfileMatches(self, &actualRigKey, &actualBoneCount)) return FALSE;

    uint32_t poseCount = bridge_retarget_profile.sourceBoneCount > bridge_retarget_profile.targetBoneCount
        ? bridge_retarget_profile.sourceBoneCount : bridge_retarget_profile.targetBoneCount;
    BYTE *pose = (BYTE *)(uintptr_t)BRIDGE_POSE_BUFFER;
    SIZE_T length = (SIZE_T)poseCount * BRIDGE_POSE_STRIDE;
    if (!BridgeRange(pose, length, TRUE)) return FALSE;
    *poseOutput = pose;
    *lengthOutput = length;
    return TRUE;
}

static BOOL BridgeAnimationRetargetApplyPose(void *self, BYTE *pose) {
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!BridgeAnimationRetargetProfileMatches(self, &actualRigKey, &actualBoneCount)) return FALSE;
    if (bridge_retarget_profile.version >= BRIDGE_RETARGET_NATIVE_RIG_VERSION)
        return BridgeAnimationRetargetApplyNativePose(pose);

    BYTE sourcePose[BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE];
    memcpy(sourcePose, pose, (SIZE_T)bridge_retarget_profile.sourceBoneCount * BRIDGE_POSE_STRIDE);
    for (uint16_t target = 0; target < bridge_retarget_profile.targetBoneCount; ++target) {
        BYTE *slot = pose + (SIZE_T)target * BRIDGE_POSE_STRIDE;
        ZeroMemory(slot, BRIDGE_POSE_STRIDE);
        *(float *)(slot + 0x0C) = 1.0f;
        *(float *)(slot + 0x20) = 1.0f;
        *(float *)(slot + 0x24) = 1.0f;
        *(float *)(slot + 0x28) = 1.0f;
    }
    for (uint16_t index = 0; index < bridge_retarget_profile.mappingCount; ++index) {
        BridgeRetargetEntry *entry = &bridge_retarget_profile.entries[index];
        const BYTE *source = sourcePose + (SIZE_T)entry->sourceIndex * BRIDGE_POSE_STRIDE;
        BYTE *target = pose + (SIZE_T)entry->targetIndex * BRIDGE_POSE_STRIDE;
        memcpy(target, source, BRIDGE_POSE_STRIDE);
        *(float *)(target + 0x10) *= entry->translationScale;
        *(float *)(target + 0x14) *= entry->translationScale;
        *(float *)(target + 0x18) *= entry->translationScale;
    }
    return TRUE;
}

static BOOL BridgeAnimationRetargetCurrentStClairePalette(void *component,
                                                            DWORD *matrixOutput,
                                                            DWORD *rejectReason) {
    if (rejectReason) *rejectReason = 0;
    if (!matrixOutput) { if (rejectReason) *rejectReason = 1; return FALSE; }
    if (!bridge_retarget_profile.active ||
        !bridge_retarget_profile.renderRigKey ||
        !bridge_stclair_render_rig) { if (rejectReason) *rejectReason = 2; return FALSE; }
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) { if (rejectReason) *rejectReason = 3; return FALSE; }
    DWORD *actorCell = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!BridgeRange(actorCell, sizeof(*actorCell), FALSE)) {
        if (rejectReason) *rejectReason = 4; return FALSE;
    }
    if (!*actorCell) { if (rejectReason) *rejectReason = 5; return FALSE; }
    DWORD actorAddress = *actorCell;
    BYTE *actor = (BYTE *)(uintptr_t)actorAddress;
    if (!BridgeRange(actor, 0x1B8, FALSE)) { if (rejectReason) *rejectReason = 6; return FALSE; }
    if (*(DWORD *)actor != BRIDGE_PLAYER_ACTOR_VTABLE) {
        if (rejectReason) *rejectReason = 7; return FALSE;
    }
    if (*(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey) {
        if (rejectReason) *rejectReason = 8; return FALSE;
    }
    if ((uintptr_t)component != (uintptr_t)actor + BRIDGE_PLAYER_EIDY_OFFSET) {
        if (rejectReason) *rejectReason = 9; return FALSE;
    }
    DWORD *frameCell = (DWORD *)(uintptr_t)0x0091779Cu;
    if (!BridgeRange(frameCell, sizeof(*frameCell), FALSE)) {
        if (rejectReason) *rejectReason = 10; return FALSE;
    }
    if (bridge_stclair_matrix_actor != actorAddress) {
        if (rejectReason) *rejectReason = 11; return FALSE;
    }
    if (bridge_stclair_matrix_frame != *frameCell) {
        if (rejectReason) *rejectReason = 12; return FALSE;
    }
    if (!BridgeRange((void *)(uintptr_t)bridge_stclair_matrix_palette,
                     bridge_retarget_profile.targetBoneCount * 64u, FALSE)) {
        if (rejectReason) *rejectReason = 13; return FALSE;
    }
    *matrixOutput = bridge_stclair_matrix_palette;
    return TRUE;
}

#ifdef GIZMO_RETARGET_TRACE
static void BridgeRetargetTraceContacts(BYTE *component, DWORD argument, DWORD palette, DWORD frame);
#endif

static BOOL BridgeAnimationRetargetGetStClairePalette(BYTE *component, DWORD argument,
                                                       DWORD *matrixOutput) {
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!matrixOutput || !BridgeAnimationRetargetProfileMatches(component, &actualRigKey,
                                                                  &actualBoneCount) ||
        !BridgeAnimationRetargetEnsureRenderRig(bridge_retarget_profile.renderRigKey,
                bridge_retarget_profile.targetBoneCount, &bridge_stclair_render_rig)) return FALSE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return FALSE;
    DWORD *actorCell = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    DWORD *frameCell = (DWORD *)(uintptr_t)0x0091779Cu;
    if (!BridgeRange(actorCell, sizeof(*actorCell), FALSE) || !*actorCell ||
        !BridgeRange(frameCell, sizeof(*frameCell), FALSE)) return FALSE;
    DWORD actorAddress = *actorCell;
    DWORD frameToken = *frameCell;
    if (bridge_stclair_matrix_actor == actorAddress &&
        bridge_stclair_matrix_frame == frameToken &&
        BridgeRange((void *)(uintptr_t)bridge_stclair_matrix_palette,
                    bridge_retarget_profile.targetBoneCount * 64u, FALSE)) {
        *matrixOutput = bridge_stclair_matrix_palette;
        return TRUE;
    }
    /* Some traversal animations reach piece drawing before the engine has
       built this frame's player palette. Rebuild lazily once for this actor
       and frame so a transient ordering difference cannot hide the character. */
    if (bridge_stclair_matrix_attempt_actor == actorAddress &&
        bridge_stclair_matrix_attempt_frame == frameToken) return FALSE;
    bridge_stclair_matrix_attempt_actor = actorAddress;
    bridge_stclair_matrix_attempt_frame = frameToken;

    BYTE *pose = NULL;
    SIZE_T poseLength = 0;
    if (!BridgeAnimationRetargetPoseBuffer(component, &pose, &poseLength) ||
        poseLength > BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE) return FALSE;
    BYTE originalPose[BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE];
    memcpy(originalPose, pose, poseLength);
    if (!BridgeAnimationRetargetApplyPose(component, pose)) {
        memcpy(pose, originalPose, poseLength);
        BridgeAnimationRetargetLogStClaireWait(bridge_retarget_profile.renderRigKey,
                                                "native pose conversion rejected a transform");
        return FALSE;
    }
    DWORD sourceRotations = 0, sourceTranslations = 0;
    DWORD targetRotations = 0, targetTranslations = 0;
    for (uint16_t index = 0; index < bridge_retarget_profile.sourceBoneCount; ++index) {
        BYTE *slot = originalPose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
        if (fabsf(*(float *)(slot + 0x00)) + fabsf(*(float *)(slot + 0x04)) +
            fabsf(*(float *)(slot + 0x08)) + fabsf(*(float *)(slot + 0x0C) - 1.0f) > 0.001f)
            ++sourceRotations;
        if (fabsf(*(float *)(slot + 0x10)) + fabsf(*(float *)(slot + 0x14)) +
            fabsf(*(float *)(slot + 0x18)) > 0.001f) ++sourceTranslations;
    }
    for (uint16_t index = 0; index < bridge_retarget_profile.targetBoneCount; ++index) {
        BYTE *slot = pose + (SIZE_T)index * BRIDGE_POSE_STRIDE;
        if (fabsf(*(float *)(slot + 0x00)) + fabsf(*(float *)(slot + 0x04)) +
            fabsf(*(float *)(slot + 0x08)) + fabsf(*(float *)(slot + 0x0C) - 1.0f) > 0.001f)
            ++targetRotations;
        if (fabsf(*(float *)(slot + 0x10)) + fabsf(*(float *)(slot + 0x14)) +
            fabsf(*(float *)(slot + 0x18)) > 0.001f) ++targetTranslations;
    }
    LONG poseSample = InterlockedIncrement(&bridge_stclair_palette_probe_count);
    if (poseSample <= 4) {
        Log("StClaire retarget pose sample: frame=%08lx argument=%08lx sourceRot=%lu/%u sourcePos=%lu/%u targetRot=%lu/%u targetPos=%lu/%u mapped=%u",
            (unsigned long)frameToken, (unsigned long)argument,
            (unsigned long)sourceRotations, (unsigned)bridge_retarget_profile.sourceBoneCount,
            (unsigned long)sourceTranslations, (unsigned)bridge_retarget_profile.sourceBoneCount,
            (unsigned long)targetRotations, (unsigned)bridge_retarget_profile.targetBoneCount,
            (unsigned long)targetTranslations, (unsigned)bridge_retarget_profile.targetBoneCount,
            (unsigned)bridge_retarget_profile.mappingCount);
    }

    BYTE shadow[0x5C];
    memcpy(shadow, component, sizeof(shadow));
    *(DWORD *)(shadow + 0x04) = 0;
    *(DWORD *)(shadow + 0x10) = 0;
    *(DWORD *)(shadow + 0x14) = 0;
    *(DWORD *)(shadow + 0x18) = bridge_stclair_render_rig;
    *(DWORD *)(shadow + 0x20) = frameToken ^ 0xFFFFFFFFu;
    bridge_eidy_matrix_build(shadow, argument);
    memcpy(pose, originalPose, poseLength);

    DWORD palette = *(DWORD *)(shadow + 0x04);
    LONG paletteSample = InterlockedIncrement(&bridge_stclair_palette_probe_count);
    if (paletteSample <= 8) {
        DWORD palette10 = *(DWORD *)(shadow + 0x10);
        DWORD palette14 = *(DWORD *)(shadow + 0x14);
        float p4[4] = {0}, p10[4] = {0}, p14[4] = {0};
        if (BridgeRange((void *)(uintptr_t)palette, sizeof(p4), FALSE))
            memcpy(p4, (void *)(uintptr_t)palette, sizeof(p4));
        if (BridgeRange((void *)(uintptr_t)palette10, sizeof(p10), FALSE))
            memcpy(p10, (void *)(uintptr_t)palette10, sizeof(p10));
        if (BridgeRange((void *)(uintptr_t)palette14, sizeof(p14), FALSE))
            memcpy(p14, (void *)(uintptr_t)palette14, sizeof(p14));
        Log("StClaire matrix output sample: frame=%08lx arg=%08lx out4=%08lx first4=%+.4f,%+.4f,%+.4f,%+.4f out10=%08lx first10=%+.4f,%+.4f,%+.4f,%+.4f out14=%08lx first14=%+.4f,%+.4f,%+.4f,%+.4f",
            (unsigned long)frameToken, (unsigned long)argument, (unsigned long)palette,
            p4[0], p4[1], p4[2], p4[3], (unsigned long)palette10,
            p10[0], p10[1], p10[2], p10[3], (unsigned long)palette14,
            p14[0], p14[1], p14[2], p14[3]);
    }
    if (!BridgeRange((void *)(uintptr_t)palette, bridge_retarget_profile.targetBoneCount * 64u, TRUE)) {
        BridgeAnimationRetargetLogStClaireWait(bridge_retarget_profile.renderRigKey,
                                                "native matrix builder returned no palette");
        return FALSE;
    }
    BridgeRetargetApplyCenterPivotRebase(component, palette, frameToken);
#ifdef GIZMO_RETARGET_HANDOFF_TRACE
    BridgeRetargetTraceHandoff(component, argument, palette, frameToken);
 #else
    if ((bridge_retarget_profile.version == BRIDGE_RETARGET_ROSTER_SOLE_VERSION ||
         bridge_retarget_profile.version == BRIDGE_RETARGET_ROSTER_FACE_VERSION) &&
        bridge_retarget_profile.dynamicGroundContactEnabled &&
        *(DWORD *)(component + 0x20) == frameToken)
        BridgeRetargetMatchRosterSoles(*(DWORD *)(component + 0x04), palette);
    else if (bridge_retarget_profile.version == BRIDGE_RETARGET_DYNAMIC_CONTACT_VERSION &&
        bridge_retarget_profile.dynamicGroundContactEnabled &&
        bridge_retarget_profile.targetResourceKey != BRIDGE_STCLAIR_MODEL_KEY)
        BridgeRetargetApplyDynamicGroundContact(actorAddress, frameToken,
            *(DWORD *)(component + 0x04), palette, argument);
 #endif
    bridge_stclair_matrix_palette = palette;
    bridge_stclair_matrix_actor = actorAddress;
    bridge_stclair_matrix_frame = frameToken;
#ifdef GIZMO_RETARGET_TRACE
    BridgeRetargetTraceContacts(component, argument, palette, frameToken);
#endif
    if (bridge_stclair_last_palette_build_log_actor != actorAddress) {
        Log("Native pose palette built: actor=%08lx frame=%08lx palette=%08lx source=%u target=%u mapped=%u",
            (unsigned long)actorAddress, (unsigned long)frameToken, (unsigned long)palette,
            (unsigned)bridge_retarget_profile.sourceBoneCount,
            (unsigned)bridge_retarget_profile.targetBoneCount,
            (unsigned)bridge_retarget_profile.mappingCount);
        bridge_stclair_last_palette_build_log_actor = actorAddress;
    }
    *matrixOutput = palette;
    return TRUE;
}

static BOOL BridgeAnimationRetargetResolveCurrentStClairePalette(void *component,
                                                                  DWORD *matrixOutput,
                                                                  DWORD *rejectReason) {
    DWORD reason = 0;
    if (BridgeAnimationRetargetCurrentStClairePalette(component, matrixOutput, &reason)) {
        if (rejectReason) *rejectReason = 0;
        return TRUE;
    }
    if (rejectReason) *rejectReason = reason;
    if (reason != 11 && reason != 12 && reason != 13) return FALSE;

    DWORD refreshedPalette = 0;
    if (!BridgeAnimationRetargetGetStClairePalette((BYTE *)component,
            bridge_stclair_matrix_build_argument, &refreshedPalette)) return FALSE;
    if (matrixOutput) *matrixOutput = refreshedPalette;
    static LONG lazyPaletteRefreshLogs;
    LONG sample = InterlockedIncrement(&lazyPaletteRefreshLogs);
    if (sample <= 8)
        Log("Native pose palette refreshed at draw: sample=%ld actor=%08lx frame=%08lx previousReject=%lu palette=%08lx",
            sample, (unsigned long)bridge_stclair_matrix_actor,
            (unsigned long)bridge_stclair_matrix_frame, (unsigned long)reason,
            (unsigned long)refreshedPalette);
    if (rejectReason) *rejectReason = 0;
    return TRUE;
}

/* Held-item socket transport is render-only: retain the authored hand-local
 * grip while exchanging Harry's hand frame for the native target hand frame. */
static BOOL BridgeRetargetTransportAttachment(const BridgeRetargetMatrix *item,
    const BridgeRetargetMatrix *sourceHand, const BridgeRetargetMatrix *targetHand,
    BridgeRetargetMatrix *output) {
    BridgeRetargetMatrix inverse, local;
    if (!BridgeRetargetMatrixInvertAffine(sourceHand, &inverse)) return FALSE;
    BridgeRetargetMatrixMultiply(item, &inverse, &local);
    BridgeRetargetMatrixMultiply(&local, targetHand, output);
    for (int row = 0; row < 4; ++row)
        for (int col = 0; col < 4; ++col)
            if (!isfinite(output->value[row][col])) return FALSE;
    return TRUE;
}

typedef void (__thiscall *BridgeGetBoneFrameFn)(void *, DWORD, void *, BYTE);
static BridgeGetBoneFrameFn bridge_get_bone_frame =
    (BridgeGetBoneFrameFn)(uintptr_t)0x0061E410u;

static BOOL BridgeRetargetReadBoneFrames(BYTE *component, DWORD targetPalette,
    int sourceIndex, int targetIndex, BridgeRetargetMatrix *source,
    BridgeRetargetMatrix *target) {
    if (sourceIndex < 0 || sourceIndex >= bridge_retarget_profile.sourceBoneCount ||
        targetIndex < 0 || targetIndex >= bridge_retarget_profile.targetBoneCount ||
        !BridgeRange(component, 0x5C, FALSE)) return FALSE;
    DWORD sourcePalette = *(DWORD *)(component + 0x04);
    DWORD sourceRig = *(DWORD *)(component + 0x18);
    if (!BridgeRange((void *)(uintptr_t)sourcePalette,
                      bridge_retarget_profile.sourceBoneCount * 64u, FALSE) ||
        !BridgeRange((void *)(uintptr_t)targetPalette,
                      bridge_retarget_profile.targetBoneCount * 64u, FALSE) ||
        !BridgeRange((void *)(uintptr_t)sourceRig, 0x1C, FALSE) ||
        !BridgeRange((void *)(uintptr_t)bridge_stclair_render_rig, 0x1C, FALSE)) return FALSE;
    BYTE *sr = (BYTE *)(uintptr_t)sourceRig;
    BYTE *tr = (BYTE *)(uintptr_t)bridge_stclair_render_rig;
    if (*(DWORD *)(sr + 0x18) != bridge_retarget_profile.sourceBoneCount ||
        *(DWORD *)(tr + 0x18) != bridge_retarget_profile.targetBoneCount ||
        !BridgeRange((void *)(uintptr_t)*(DWORD *)(sr + 0x14),
                      bridge_retarget_profile.sourceBoneCount * 0xC0u, FALSE) ||
        !BridgeRange((void *)(uintptr_t)*(DWORD *)(tr + 0x14),
                      bridge_retarget_profile.targetBoneCount * 0xC0u, FALSE)) return FALSE;
    __attribute__((aligned(16))) BYTE shadow[0x60];
    memcpy(shadow, component, 0x5C);
    *(DWORD *)(shadow + 0x04) = targetPalette;
    *(DWORD *)(shadow + 0x18) = bridge_stclair_render_rig;
    bridge_get_bone_frame(component, (DWORD)sourceIndex, source, 1);
    bridge_get_bone_frame(shadow, (DWORD)targetIndex, target, 1);
    return TRUE;
}
static BOOL BridgeRetargetApplyCenterPivotRebase(BYTE *component, DWORD paletteAddress,
                                                  DWORD frame) {
    if (bridge_retarget_profile.targetResourceKey != BRIDGE_STCLAIR_MODEL_KEY) return FALSE;
    int targetPivot = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i) {
        if (!(bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_CENTER_PIVOT))
            continue;
        if (targetPivot >= 0) return FALSE;
        targetPivot = (int)i;
    }
    if (targetPivot < 0) return FALSE;
    int sourcePivot = BridgeRetargetSourceForTarget((uint16_t)targetPivot, NULL);
    if (sourcePivot < 0) return FALSE;

    __attribute__((aligned(16))) BridgeRetargetMatrix sourceFrame, targetFrame;
    if (!BridgeRetargetReadBoneFrames(component, paletteAddress, sourcePivot, targetPivot,
                                      &sourceFrame, &targetFrame)) return FALSE;
    float delta[3];
    for (int axis = 0; axis < 3; ++axis)
        delta[axis] = sourceFrame.value[3][axis] - targetFrame.value[3][axis];
    if (!BridgeRetargetApplyPaletteTranslation(
            (BridgeRetargetMatrix *)(uintptr_t)paletteAddress,
            bridge_retarget_profile.targetBoneCount, delta)) return FALSE;
#ifdef GIZMO_RETARGET_TRACE
    static DWORD lastTraceActor;
    static DWORD lastTraceTick;
    static float lastTraceDelta[3];
    static BOOL traceInitialized;
    DWORD actor = (DWORD)(uintptr_t)(component - BRIDGE_PLAYER_EIDY_OFFSET);
    DWORD now = GetTickCount();
    float change = traceInitialized && actor == lastTraceActor
        ? fmaxf(fabsf(delta[0] - lastTraceDelta[0]),
                fmaxf(fabsf(delta[1] - lastTraceDelta[1]),
                      fabsf(delta[2] - lastTraceDelta[2]))) : FLT_MAX;
    if (!traceInitialized || actor != lastTraceActor || change > 0.15f ||
        (DWORD)(now - lastTraceTick) >= 500u) {
        Log("StClair pelvis anchor rebase: frame=%08lx delta=(%+.4f,%+.4f,%+.4f) source=(%+.4f,%+.4f,%+.4f) targetBefore=(%+.4f,%+.4f,%+.4f)",
            (unsigned long)frame, delta[0], delta[1], delta[2],
            sourceFrame.value[3][0], sourceFrame.value[3][1], sourceFrame.value[3][2],
            targetFrame.value[3][0], targetFrame.value[3][1], targetFrame.value[3][2]);
        lastTraceActor = actor;
        lastTraceTick = now;
        memcpy(lastTraceDelta, delta, sizeof(lastTraceDelta));
        traceInitialized = TRUE;
    }
#else
    (void)frame;
#endif
    return TRUE;
}

#ifdef GIZMO_RETARGET_HANDOFF_TRACE
typedef struct BridgeRetargetHandoffHistory {
    DWORD actor;
    DWORD frame;
    DWORD tick;
    DWORD tailFrames;
    BOOL valid;
    float actorPosition[3];
    float rootGap[3];
    float pelvisGap[3];
    float pelvisRelativeGap[3];
} BridgeRetargetHandoffHistory;

static BridgeRetargetHandoffHistory bridge_retarget_handoff_history;

static float BridgeRetargetTraceDistance(const float a[3], const float b[3]) {
    float x = a[0] - b[0], y = a[1] - b[1], z = a[2] - b[2];
    return sqrtf(x * x + y * y + z * z);
}

static void BridgeRetargetTraceHandoff(BYTE *component, DWORD actorMatrixAddress,
                                       DWORD palette, DWORD frame) {
    if (!component || !BridgeRange((void *)(uintptr_t)actorMatrixAddress,
                                   sizeof(BridgeRetargetMatrix), FALSE)) return;
    BYTE *actor = component - BRIDGE_PLAYER_EIDY_OFFSET;
    if (bridge_retarget_handoff_history.actor != (DWORD)(uintptr_t)actor) {
        ZeroMemory(&bridge_retarget_handoff_history, sizeof(bridge_retarget_handoff_history));
        bridge_retarget_handoff_history.actor = (DWORD)(uintptr_t)actor;
        Log("StClair handoff probe: dynamic sole correction bypassed; tracking actor/root/pelvis discontinuities");
    }
    if (bridge_retarget_handoff_history.frame == frame) return;

    int sourceRoot = -1, targetRoot = -1, targetPelvis = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.sourceBoneCount; ++i) {
        if (!(bridge_retarget_profile.sourceBones[i].flags & BRIDGE_RETARGET_BONE_ROOT_MOTION)) continue;
        if (sourceRoot >= 0) return;
        sourceRoot = (int)i;
    }
    for (uint16_t i = 0; i < bridge_retarget_profile.targetBoneCount; ++i) {
        if (bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_PLACEMENT_ROOT) {
            if (targetRoot >= 0) return;
            targetRoot = (int)i;
        }
        if (bridge_retarget_profile.targetBones[i].flags & BRIDGE_RETARGET_BONE_CENTER_PIVOT) {
            if (targetPelvis >= 0) return;
            targetPelvis = (int)i;
        }
    }
    int sourcePelvis = targetPelvis >= 0
        ? BridgeRetargetSourceForTarget((uint16_t)targetPelvis, NULL) : -1;
    if (sourceRoot < 0 || targetRoot < 0 || sourcePelvis < 0 || targetPelvis < 0) return;

    __attribute__((aligned(16))) BridgeRetargetMatrix sourceRootFrame, targetRootFrame;
    __attribute__((aligned(16))) BridgeRetargetMatrix sourcePelvisFrame, targetPelvisFrame;
    if (!BridgeRetargetReadBoneFrames(component, palette, sourceRoot, targetRoot,
                                      &sourceRootFrame, &targetRootFrame) ||
        !BridgeRetargetReadBoneFrames(component, palette, sourcePelvis, targetPelvis,
                                      &sourcePelvisFrame, &targetPelvisFrame)) return;

    const BridgeRetargetMatrix *actorMatrix =
        (const BridgeRetargetMatrix *)(uintptr_t)actorMatrixAddress;
    float actorPosition[3], rootGap[3], pelvisGap[3], pelvisRelativeGap[3];
    for (int axis = 0; axis < 3; ++axis) {
        actorPosition[axis] = actorMatrix->value[3][axis];
        rootGap[axis] = targetRootFrame.value[3][axis] - sourceRootFrame.value[3][axis];
        pelvisGap[axis] = targetPelvisFrame.value[3][axis] - sourcePelvisFrame.value[3][axis];
        pelvisRelativeGap[axis] =
            (targetPelvisFrame.value[3][axis] - targetRootFrame.value[3][axis]) -
            (sourcePelvisFrame.value[3][axis] - sourceRootFrame.value[3][axis]);
    }

    DWORD now = GetTickCount();
    DWORD elapsed = bridge_retarget_handoff_history.tick
        ? (DWORD)(now - bridge_retarget_handoff_history.tick) : 0;
    BOOL comparable = bridge_retarget_handoff_history.valid && elapsed > 0 && elapsed <= 250u;
    float actorStep = comparable
        ? BridgeRetargetTraceDistance(actorPosition, bridge_retarget_handoff_history.actorPosition) : 0.0f;
    float rootStep = comparable
        ? BridgeRetargetTraceDistance(rootGap, bridge_retarget_handoff_history.rootGap) : 0.0f;
    float pelvisStep = comparable
        ? BridgeRetargetTraceDistance(pelvisGap, bridge_retarget_handoff_history.pelvisGap) : 0.0f;
    float relativeStep = comparable
        ? BridgeRetargetTraceDistance(pelvisRelativeGap,
                                      bridge_retarget_handoff_history.pelvisRelativeGap) : 0.0f;
    BOOL discontinuity = comparable &&
        (actorStep > 0.75f || rootStep > 0.15f || pelvisStep > 0.15f || relativeStep > 0.15f);
    if (discontinuity) {
        bridge_retarget_handoff_history.tailFrames = 8;
        Log("StClair handoff discontinuity: frame=%08lx dt=%lu actorStep=%.4f rootGapStep=%.4f pelvisGapStep=%.4f pelvisRelativeStep=%.4f actor=(%.4f,%.4f,%.4f) sourceRoot=(%.4f,%.4f,%.4f) targetRoot=(%.4f,%.4f,%.4f) sourcePelvis=(%.4f,%.4f,%.4f) targetPelvis=(%.4f,%.4f,%.4f)",
            (unsigned long)frame, (unsigned long)elapsed, actorStep, rootStep, pelvisStep,
            relativeStep, actorPosition[0], actorPosition[1], actorPosition[2],
            sourceRootFrame.value[3][0], sourceRootFrame.value[3][1], sourceRootFrame.value[3][2],
            targetRootFrame.value[3][0], targetRootFrame.value[3][1], targetRootFrame.value[3][2],
            sourcePelvisFrame.value[3][0], sourcePelvisFrame.value[3][1], sourcePelvisFrame.value[3][2],
            targetPelvisFrame.value[3][0], targetPelvisFrame.value[3][1], targetPelvisFrame.value[3][2]);
    }
    if (discontinuity || bridge_retarget_handoff_history.tailFrames) {
        Log("StClair handoff frame: frame=%08lx dt=%lu actor=(%.4f,%.4f,%.4f) rootGap=(%.4f,%.4f,%.4f) pelvisGap=(%.4f,%.4f,%.4f) pelvisRelativeGap=(%.4f,%.4f,%.4f) sourceRoot=(%.4f,%.4f,%.4f) targetRoot=(%.4f,%.4f,%.4f) sourcePelvis=(%.4f,%.4f,%.4f) targetPelvis=(%.4f,%.4f,%.4f)",
            (unsigned long)frame, (unsigned long)elapsed,
            actorPosition[0], actorPosition[1], actorPosition[2],
            rootGap[0], rootGap[1], rootGap[2], pelvisGap[0], pelvisGap[1], pelvisGap[2],
            pelvisRelativeGap[0], pelvisRelativeGap[1], pelvisRelativeGap[2],
            sourceRootFrame.value[3][0], sourceRootFrame.value[3][1], sourceRootFrame.value[3][2],
            targetRootFrame.value[3][0], targetRootFrame.value[3][1], targetRootFrame.value[3][2],
            sourcePelvisFrame.value[3][0], sourcePelvisFrame.value[3][1], sourcePelvisFrame.value[3][2],
            targetPelvisFrame.value[3][0], targetPelvisFrame.value[3][1], targetPelvisFrame.value[3][2]);
        if (!discontinuity && bridge_retarget_handoff_history.tailFrames)
            --bridge_retarget_handoff_history.tailFrames;
    }
    memcpy(bridge_retarget_handoff_history.actorPosition, actorPosition, sizeof(actorPosition));
    memcpy(bridge_retarget_handoff_history.rootGap, rootGap, sizeof(rootGap));
    memcpy(bridge_retarget_handoff_history.pelvisGap, pelvisGap, sizeof(pelvisGap));
    memcpy(bridge_retarget_handoff_history.pelvisRelativeGap, pelvisRelativeGap,
           sizeof(pelvisRelativeGap));
    bridge_retarget_handoff_history.frame = frame;
    bridge_retarget_handoff_history.tick = now;
    bridge_retarget_handoff_history.valid = TRUE;
}
#endif

#ifdef GIZMO_RETARGET_TRACE
static void BridgeRetargetTraceMatrix(DWORD sample, DWORD frame, const char *kind,
                                      int bone, const BridgeRetargetMatrix *matrix) {
    const float *m = &matrix->value[0][0];
    Log("StClair contact matrix: sample=%lu frame=%08lx kind=%s bone=%d m=%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g",
        (unsigned long)sample, (unsigned long)frame, kind, bone,
        m[0],m[1],m[2],m[3],m[4],m[5],m[6],m[7],
        m[8],m[9],m[10],m[11],m[12],m[13],m[14],m[15]);
}

static void BridgeRetargetTraceContacts(BYTE *component, DWORD argument,
                                        DWORD palette, DWORD frame) {
    static DWORD lastTick, count;
    DWORD now = GetTickCount();
    if (count >= 300u || (lastTick && (DWORD)(now - lastTick) < 200u)) return;
    lastTick = now;
    DWORD sample = ++count;
    BYTE selected[BRIDGE_RETARGET_MAX_BONES] = {0};
    for (uint16_t i = 0; i < bridge_retarget_profile.mappingCount; ++i) {
        BridgeRetargetEntry *entry = &bridge_retarget_profile.entries[i];
        uint16_t flags = bridge_retarget_profile.targetBones[entry->targetIndex].flags;
        if (!(flags & (BRIDGE_RETARGET_BONE_CONTACT | BRIDGE_RETARGET_BONE_CENTER_PIVOT))) continue;
        selected[entry->sourceIndex] = 1;
        if (flags & BRIDGE_RETARGET_BONE_CONTACT) {
            int parent = bridge_retarget_profile.sourceBones[entry->sourceIndex].parentIndex;
            if (parent >= 0 && parent < bridge_retarget_profile.sourceBoneCount) selected[parent] = 1;
        }
    }
    BYTE *actor = component - BRIDGE_PLAYER_EIDY_OFFSET;
    if (BridgeRange(actor, 0xCD8, FALSE)) {
        DWORD left = *(DWORD *)(actor + 0xCD0), right = *(DWORD *)(actor + 0xCD4);
        if (left < bridge_retarget_profile.sourceBoneCount) selected[left] = 1;
        if (right < bridge_retarget_profile.sourceBoneCount) selected[right] = 1;
    }
    if (BridgeRange((void *)(uintptr_t)argument, 64, FALSE))
        BridgeRetargetTraceMatrix(sample, frame, "actor", -1,
            (const BridgeRetargetMatrix *)(uintptr_t)argument);
    Log("StClair contact scale: sample=%lu frame=%08lx scale=%.7g",
        (unsigned long)sample, (unsigned long)frame, *(float *)(component + 0x50));
    for (uint16_t i = 0; i < bridge_retarget_profile.mappingCount; ++i) {
        BridgeRetargetEntry *entry = &bridge_retarget_profile.entries[i];
        if (!selected[entry->sourceIndex]) continue;
        __attribute__((aligned(16))) BridgeRetargetMatrix source, target;
        if (!BridgeRetargetReadBoneFrames(component, palette, entry->sourceIndex,
                                          entry->targetIndex, &source, &target)) continue;
        BridgeRetargetTraceMatrix(sample, frame, "source", entry->sourceIndex, &source);
        BridgeRetargetTraceMatrix(sample, frame, "target", entry->targetIndex, &target);
    }
    if (sample == 300u) Log("StClair contact capture complete: 300 samples");
}
#endif

static int BridgeRetargetMappedTarget(int sourceIndex) {
    int found = -1;
    for (uint16_t i = 0; i < bridge_retarget_profile.mappingCount; ++i) {
        if (bridge_retarget_profile.entries[i].sourceIndex != sourceIndex) continue;
        if (found >= 0) return -1;
        found = bridge_retarget_profile.entries[i].targetIndex;
    }
    return found;
}

static BOOL BridgeRetargetCanteenFrame(BYTE *item, BridgeRetargetMatrix *output) {
    if (!bridge_retarget_profile.active ||
        bridge_retarget_profile.targetResourceKey != BRIDGE_STCLAIR_MODEL_KEY ||
        !BridgeRange(item, 0xB0, FALSE) || *(DWORD *)item != 0x0086DCB0u ||
        !item[0x91] || !*(DWORD *)(item + 0x70)) return FALSE;
    DWORD *actorCell = (DWORD *)(uintptr_t)0x00917034u;
    if (!BridgeRange(actorCell, 4, FALSE) || !*actorCell ||
        *(DWORD *)(item + 0x20) != *actorCell) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*actorCell;
    if (!BridgeRange(actor, 0xCD0, FALSE) ||
        *(DWORD *)actor != BRIDGE_PLAYER_ACTOR_VTABLE) return FALSE;
    BYTE *model = (BYTE *)(uintptr_t)*(DWORD *)(item + 0x14);
    if (!BridgeRange(model, 0x68, FALSE) || *(DWORD *)(model + 0x0C) != 0xE51C8F72u)
        return FALSE;
    DWORD hold = *(DWORD *)(actor + 0xCCC);
    if (hold >= bridge_retarget_profile.sourceBoneCount) return FALSE;
    int sourceHand = bridge_retarget_profile.sourceBones[hold].parentIndex;
    int targetHand = BridgeRetargetMappedTarget(sourceHand);
    DWORD palette = 0, reason = 0;
    BYTE *component = actor + BRIDGE_PLAYER_EIDY_OFFSET;
    if (!BridgeAnimationRetargetResolveCurrentStClairePalette(component, &palette, &reason))
        return FALSE;
    __attribute__((aligned(16))) BridgeRetargetMatrix source, target, current;
    if (!BridgeRetargetReadBoneFrames(component, palette, sourceHand, targetHand,
                                     &source, &target)) return FALSE;
    memcpy(&current, item + 0x30, sizeof(current));
    if (!BridgeRetargetTransportAttachment(&current, &source, &target, output)) return FALSE;
    static DWORD lastActor;
    if (lastActor != *actorCell) {
        Log("StClaire canteen hand transport: actor=%08lx hold=%lu hands=%d/%d",
            (unsigned long)*actorCell, (unsigned long)hold, sourceHand, targetHand);
        lastActor = *actorCell;
    }
    return TRUE;
}

static void __fastcall BridgeRetargetCanteenDraw(void *self, void *edx,
                                                void *context, DWORD flags) {
    typedef void (__thiscall *DrawFn)(void *, void *, DWORD);
    DrawFn draw = (DrawFn)(uintptr_t)0x00507120u;
    (void)edx;
    __attribute__((aligned(16))) BridgeRetargetMatrix corrected;
    if (!BridgeRetargetCanteenFrame((BYTE *)self, &corrected)) {
        draw(self, context, flags);
        return;
    }
    /* The original draw copies the matrix into render-owned storage and reads
     * only the base item fields. Never modify the gameplay socket or item. */
    __attribute__((aligned(16))) BYTE shadow[0xB0];
    memcpy(shadow, self, sizeof(shadow));
    memcpy(shadow + 0x30, &corrected, sizeof(corrected));
    draw(shadow, context, flags);
}

static BOOL BridgeRetargetInstallCanteenDraw(void) {
    DWORD *slot = (DWORD *)(uintptr_t)0x0086DCC0u;
    if (!BridgeRange(slot, 4, FALSE)) return FALSE;
    DWORD hook = (DWORD)(uintptr_t)BridgeRetargetCanteenDraw;
    if (*slot == hook) return TRUE;
    if (*slot != 0x00507120u) {
        Log("StClaire canteen hook refused: draw slot mismatch");
        return FALSE;
    }
    DWORD protection, ignored;
    if (!VirtualProtect(slot, 4, PAGE_READWRITE, &protection)) return FALSE;
    InterlockedExchange((volatile LONG *)slot, (LONG)hook);
    BOOL restored = VirtualProtect(slot, 4, protection, &ignored);
    Log("StClaire canteen draw hook installed");
    return restored;
}

static BOOL BridgeAnimationRetargetInstallModelDrawHook(void) {
    BYTE *call = (BYTE *)(uintptr_t)BRIDGE_EIDY_MODEL_DRAW_CALL;
    static const BYTE expected[5] = {0xE8, 0x98, 0x44, 0x00, 0x00};
    DWORD hookOffset = (DWORD)((uintptr_t)BridgeEidyModelDrawHook -
                               (uintptr_t)(call + sizeof(expected)));
    if (!BridgeRange(call, sizeof(expected), FALSE)) return FALSE;
    if (call[0] == 0xE8 && *(DWORD *)(call + 1) == hookOffset) {
        bridge_eidy_model_draw_hook_ready = TRUE;
        return TRUE;
    }
    static const BYTE sourceDrawCaller[] = {
        0x55,0x8b,0xec,0x83,0xec,0x0c,0x89,0x4d,0xf4,0xa1,0x9c,0x77,0x91,0x00,0x50,0x8b,
        0x4d,0x10,0x51,0x8b,0x4d,0xf4,0xe8,0x05,0xc8,0xff,0xff,0x8b,0x55,0xf4,0x8b,0x42,
        0x18,0x89,0x45,0xfc,0x8b,0x4d,0xfc,0x8b,0x51,0x18,0x89,0x55,0xf8,0x8b,0x45,0x14,
        0x50,0x8b,0x4d,0xf8,0x51,0x8b,0x55,0xf4,0x8b,0x42,0x04,0x50,0x8b,0x4d,0x08,0x51,
        0x8b,0x4d,0x0c,
    };
    static const BYTE callerReturn[] = {0x8b,0xe5,0x5d,0xc2,0x10,0x00};
    if (!BridgeRange((void *)(uintptr_t)0x61e150, sizeof(sourceDrawCaller), FALSE) ||
        memcmp((void *)(uintptr_t)0x61e150, sourceDrawCaller, sizeof(sourceDrawCaller)) ||
        !BridgeRange((void *)(uintptr_t)0x61e198, sizeof(callerReturn), FALSE) ||
        memcmp((void *)(uintptr_t)0x61e198, callerReturn, sizeof(callerReturn)) ||
        memcmp(call, expected, sizeof(expected)) != 0) {
        Log("player model-draw hook refused: source palette caller/callsite signature mismatch");
        return FALSE;
    }
    DWORD protection;
    if (!VirtualProtect(call, sizeof(expected), PAGE_EXECUTE_READWRITE, &protection)) return FALSE;
    call[0] = 0xE8;
    *(DWORD *)(call + 1) = hookOffset;
    FlushInstructionCache(GetCurrentProcess(), call, sizeof(expected));
    DWORD ignored;
    BOOL restored = VirtualProtect(call, sizeof(expected), protection, &ignored);
    bridge_eidy_model_draw_hook_ready = TRUE;
    Log("player model-draw hook installed at %08lx", (unsigned long)BRIDGE_EIDY_MODEL_DRAW_CALL);
    return restored;
}

#ifdef GIZMO_SHADOW_TRACE
#define BRIDGE_SHADOW_TRACE_MAX_MODELS 128u
static volatile LONG bridge_shadow_trace_lock;
static DWORD bridge_shadow_trace_keys[BRIDGE_SHADOW_TRACE_MAX_MODELS];
static DWORD bridge_shadow_trace_flags[BRIDGE_SHADOW_TRACE_MAX_MODELS];
static DWORD bridge_shadow_trace_bones[BRIDGE_SHADOW_TRACE_MAX_MODELS];
static DWORD bridge_shadow_trace_vtables[BRIDGE_SHADOW_TRACE_MAX_MODELS];
static DWORD bridge_shadow_trace_count;
static BOOL bridge_shadow_trace_limit_logged;

static BOOL BridgeShadowTraceClaim(DWORD key, DWORD flags, DWORD bones, DWORD vtable,
                                  DWORD *sample) {
    while (InterlockedCompareExchange(&bridge_shadow_trace_lock, 1, 0) != 0) Sleep(0);
    for (DWORD i = 0; i < bridge_shadow_trace_count; ++i) {
        if (bridge_shadow_trace_keys[i] == key && bridge_shadow_trace_flags[i] == flags &&
            bridge_shadow_trace_bones[i] == bones && bridge_shadow_trace_vtables[i] == vtable) {
            InterlockedExchange(&bridge_shadow_trace_lock, 0);
            return FALSE;
        }
    }
    if (bridge_shadow_trace_count >= BRIDGE_SHADOW_TRACE_MAX_MODELS) {
        BOOL logLimit = !bridge_shadow_trace_limit_logged;
        bridge_shadow_trace_limit_logged = TRUE;
        InterlockedExchange(&bridge_shadow_trace_lock, 0);
        if (logLimit)
            Log("shadow trace: unique model sample limit reached (%u); further model draws omitted",
                (unsigned)BRIDGE_SHADOW_TRACE_MAX_MODELS);
        return FALSE;
    }
    *sample = ++bridge_shadow_trace_count;
    DWORD slot = *sample - 1;
    bridge_shadow_trace_keys[slot] = key;
    bridge_shadow_trace_flags[slot] = flags;
    bridge_shadow_trace_bones[slot] = bones;
    bridge_shadow_trace_vtables[slot] = vtable;
    InterlockedExchange(&bridge_shadow_trace_lock, 0);
    return TRUE;
}
#endif

static BOOL BridgeAnimationRetargetInstallPieceDrawHook(void) {
    BYTE *entry = (BYTE *)(uintptr_t)BRIDGE_EIDY_PIECE_DRAW;
    static const BYTE expected[6] = {0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x1C};
    DWORD hookOffset = (DWORD)((uintptr_t)BridgeEidyPieceDrawHook -
                               (uintptr_t)(entry + 5));
    if (!BridgeRange(entry, sizeof(expected), FALSE)) return FALSE;
    if (entry[0] == 0xE9 && *(DWORD *)(entry + 1) == hookOffset &&
        bridge_eidy_piece_draw_trampoline) {
        bridge_eidy_piece_draw_hook_ready = TRUE;
        return TRUE;
    }
    if (memcmp(entry, expected, sizeof(expected)) != 0) {
        Log("StClaire piece-draw hook refused: function signature mismatch");
        return FALSE;
    }
    BYTE *trampoline = (BYTE *)VirtualAlloc(NULL, 11, MEM_COMMIT | MEM_RESERVE,
                                            PAGE_EXECUTE_READWRITE);
    if (!trampoline) return FALSE;
    memcpy(trampoline, entry, sizeof(expected));
    trampoline[6] = 0xE9;
    *(DWORD *)(trampoline + 7) = (DWORD)((uintptr_t)(entry + sizeof(expected)) -
                                         (uintptr_t)(trampoline + 11));
    DWORD protection;
    if (!VirtualProtect(entry, sizeof(expected), PAGE_EXECUTE_READWRITE, &protection)) {
        VirtualFree(trampoline, 0, MEM_RELEASE);
        return FALSE;
    }
    entry[0] = 0xE9;
    *(DWORD *)(entry + 1) = hookOffset;
    entry[5] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), entry, sizeof(expected));
    DWORD ignored;
    BOOL restored = VirtualProtect(entry, sizeof(expected), protection, &ignored);
    bridge_eidy_piece_draw_trampoline = trampoline;
    bridge_eidy_piece_draw_hook_ready = TRUE;
    Log("StClaire piece-draw hook installed at %08lx", (unsigned long)BRIDGE_EIDY_PIECE_DRAW);
    return restored;
}

static BOOL BridgeAnimationRetargetInstallRenderHooks(void) {
    BOOL modelDraw = BridgeAnimationRetargetInstallModelDrawHook();
    BOOL pieceDraw = BridgeAnimationRetargetInstallPieceDrawHook();
    BridgeRetargetInstallCanteenDraw();
    return modelDraw && pieceDraw;
}

static void BridgeLiveGhostWriteStatus(const char *status) {
    if (!status || !strcmp(bridge_live_ghost_status, status)) return;
    size_t length = strlen(status);
    if (!length || length >= sizeof(bridge_live_ghost_status)) return;
    memcpy(bridge_live_ghost_status, status, length + 1);

    WCHAR directory[MAX_PATH], leaf[MAX_PATH], temporary[MAX_PATH], result[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-ghost-%lu.status",
                           (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, result, MAX_PATH)) return;
    count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-ghost-%lu.status.tmp",
                       (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH)) return;

    char body[96];
    int bodyLength = _snprintf(body, sizeof(body), BRIDGE_LIVE_GHOST_CONTROL_MAGIC "%s\n",
                               status);
    if (bodyLength < 0 || (SIZE_T)bodyLength >= sizeof(body)) return;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)bodyLength, &written, NULL) &&
              written == (DWORD)bodyLength && FlushFileBuffers(file);
    CloseHandle(file);
    if (!ok || !MoveFileExW(temporary, result,
                            MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
        DeleteFileW(temporary);
}

static void BridgeLiveGhostClearPoses(void) {
    bridge_live_ghost_next = 0;
    bridge_live_ghost_count = 0;
    bridge_live_ghost_level_crc = 0;
}

static void BridgeLiveGhostReleaseHistory(void) {
    if (bridge_live_ghost_history) {
        VirtualFree(bridge_live_ghost_history, 0, MEM_RELEASE);
        bridge_live_ghost_history = NULL;
    }
    BridgeLiveGhostClearPoses();
}

static void BridgeLiveGhostDisable(const char *status) {
    BOOL wasEnabled = bridge_live_ghost_enabled;
    bridge_live_ghost_enabled = FALSE;
    BridgeLiveGhostReleaseHistory();
    BridgeLiveGhostWriteStatus(status ? status : "OFF");
    if (wasEnabled)
        Log("live delayed ghost: disabled (%s); gameplay render continues unchanged",
            status ? status : "OFF");
}

static BOOL BridgeLiveGhostEnsureHistory(void) {
    if (bridge_live_ghost_history) return TRUE;
    SIZE_T bytes = (SIZE_T)BRIDGE_LIVE_GHOST_HISTORY_CAPACITY *
                   sizeof(BridgeLiveGhostSample);
    bridge_live_ghost_history = (BridgeLiveGhostSample *)VirtualAlloc(
        NULL, bytes, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (!bridge_live_ghost_history) {
        Log("live delayed ghost: bounded pose history allocation failed (%lu bytes)",
            (unsigned long)bytes);
        return FALSE;
    }
    bridge_live_ghost_next = 0;
    bridge_live_ghost_count = 0;
    return TRUE;
}

static void BridgeLiveGhostPoll(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_live_ghost_last_poll) < 100u) return;
    bridge_live_ghost_last_poll = now;

    WCHAR directory[MAX_PATH], leaf[MAX_PATH], path[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) {
        BridgeLiveGhostDisable("OFF");
        return;
    }
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-ghost-%lu.control",
                           (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) {
        BridgeLiveGhostDisable("OFF");
        return;
    }
    HANDLE file = CreateFileW(path, GENERIC_READ,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING,
        FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        bridge_live_ghost_hook_refused = FALSE;
        BridgeLiveGhostDisable("OFF");
        return;
    }
    LARGE_INTEGER length;
    char body[128];
    DWORD bytesRead = 0;
    BOOL readOk = GetFileSizeEx(file, &length) && length.QuadPart > 0 &&
        length.QuadPart < (LONGLONG)sizeof(body) &&
        ReadFile(file, body, (DWORD)length.QuadPart, &bytesRead, NULL) &&
        bytesRead == (DWORD)length.QuadPart;
    CloseHandle(file);
    if (!readOk) {
        BridgeLiveGhostDisable("INVALID_CONTROL");
        return;
    }
    body[bytesRead] = '\0';

    int enabledValue = 0;
    unsigned long delayValue = 0;
    int transparencyValue = 40;
    unsigned long long updatedFileTime = 0;
    if (sscanf(body, BRIDGE_LIVE_GHOST_CONTROL_MAGIC "%d\n%lu\n%d\n%llu",
               &enabledValue, &delayValue, &transparencyValue, &updatedFileTime) != 4 ||
        (enabledValue != 0 && enabledValue != 1) ||
        (enabledValue && (delayValue < 500u || delayValue > BRIDGE_LIVE_GHOST_MAX_DELAY_MS)) ||
        transparencyValue < 0 || transparencyValue > 100) {
        BridgeLiveGhostDisable("INVALID_CONTROL");
        return;
    }
    InterlockedExchange(&bridge_live_ghost_transparency_percent, transparencyValue);

    FILETIME currentFileTime;
    ULARGE_INTEGER currentTicks;
    GetSystemTimeAsFileTime(&currentFileTime);
    currentTicks.LowPart = currentFileTime.dwLowDateTime;
    currentTicks.HighPart = currentFileTime.dwHighDateTime;
    const unsigned long long maximumAge = 30000000ull; /* three seconds, FILETIME units */
    if (updatedFileTime > currentTicks.QuadPart ||
        currentTicks.QuadPart - updatedFileTime > maximumAge) {
        BridgeLiveGhostDisable("OFF");
        return;
    }
    if (!enabledValue) {
        bridge_live_ghost_hook_refused = FALSE;
        BridgeLiveGhostDisable("OFF");
        return;
    }
    if (bridge_live_ghost_hook_refused) return;
    if (!bridge_eidy_model_draw_hook_ready &&
        !BridgeAnimationRetargetInstallModelDrawHook()) {
        bridge_live_ghost_hook_refused = TRUE;
        BridgeLiveGhostDisable("HOOK_REFUSED");
        return;
    }
    if (!BridgeLiveGhostEnsureHistory()) {
        BridgeLiveGhostDisable("MEMORY_LIMIT");
        return;
    }
    bridge_live_ghost_delay_ms = (DWORD)delayValue;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !BridgeLivePlayerReady(base)) {
        BridgeLiveGhostClearPoses();
        BridgeLiveGhostWriteStatus("WAITING");
        return;
    }
    IDirect3DDevice9 **deviceCell = (IDirect3DDevice9 **)(base + 0x526790 + 0x74);
    IDirect3DDevice9 *device = BridgeRange(deviceCell, sizeof(*deviceCell), FALSE)
        ? *deviceCell : NULL;
    if (!device || !BridgeLiveGhostInstallDrawHooks(device)) {
        BridgeLiveGhostWriteStatus("BLEND_HOOK_REFUSED");
        return;
    }
    DWORD actorAddress = *(DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    DWORD levelCrc = BridgeLiveGhostReadLevelCrc(base, actorAddress);
    if (!levelCrc) {
        BridgeLiveGhostClearPoses();
        BridgeLiveGhostWriteStatus("WAITING");
        return;
    }
    if (bridge_live_ghost_level_crc && bridge_live_ghost_level_crc != levelCrc)
        BridgeLiveGhostClearPoses();
    bridge_live_ghost_level_crc = levelCrc;
    if (!bridge_live_ghost_enabled) {
        bridge_live_ghost_enabled = TRUE;
        InterlockedExchange(&bridge_live_ghost_last_player_draw, (LONG)now);
        InterlockedExchange(&bridge_live_ghost_first_draw_logged, 0);
        BridgeLiveGhostWriteStatus("WAITING_DRAW");
        Log("live delayed ghost: enabled; delay=%lu ms; render-only; collision and control are unchanged",
            (unsigned long)bridge_live_ghost_delay_ms);
    }
    else if ((DWORD)(now - (DWORD)InterlockedCompareExchange(&bridge_live_ghost_last_player_draw, 0, 0)) > 1500u)
        BridgeLiveGhostWriteStatus("WAITING_DRAW");
}

static DWORD BridgeLiveGhostReadLevelCrc(BYTE *base, DWORD actorAddress) {
    BYTE *actor = (BYTE *)(uintptr_t)actorAddress;
    if (!BridgeRange(actor, 0x10, FALSE) || *(DWORD *)actor != BRIDGE_PLAYER_ACTOR_VTABLE)
        return 0;
    BYTE *level = (BYTE *)(uintptr_t)*(DWORD *)(actor + 0x0C);
    if (!level || !BridgeRange(level, 0x10, FALSE) ||
        *(DWORD *)level != (DWORD)(uintptr_t)(base + 0x4A5D08)) return 0;
    return *(DWORD *)(level + 0x0C);
}

static BOOL BridgeLiveGhostCapture(void *matrices, DWORD boneCount, DWORD frame,
                                   DWORD levelCrc, DWORD actorKey, DWORD modelKey) {
    if (!bridge_live_ghost_enabled || !matrices || !levelCrc || !actorKey || !modelKey ||
        boneCount == 0 || boneCount > BRIDGE_RETARGET_MAX_BONES ||
        !BridgeRange(matrices, (SIZE_T)boneCount * BRIDGE_LIVE_GHOST_MATRIX_BYTES, FALSE) ||
        !BridgeLiveGhostEnsureHistory()) return FALSE;

    BridgeLiveGhostSample *latest = NULL;
    if (bridge_live_ghost_count) {
        DWORD latestIndex = (bridge_live_ghost_next + BRIDGE_LIVE_GHOST_HISTORY_CAPACITY - 1u) %
                            BRIDGE_LIVE_GHOST_HISTORY_CAPACITY;
        latest = &bridge_live_ghost_history[latestIndex];
        if (latest->levelCrc != levelCrc || latest->actorKey != actorKey ||
            latest->modelKey != modelKey || latest->boneCount != boneCount) {
            bridge_live_ghost_next = 0;
            bridge_live_ghost_count = 0;
            latest = NULL;
        }
    }

    ULONGLONG tickMs = GetTickCount64();
    // Preserve the full eight-second delay even when rendering above 256 FPS.
    // Skip excess frames without moving the timestamp of the last stored pose.
    const DWORD minimumInterval = (BRIDGE_LIVE_GHOST_MAX_DELAY_MS +
        BRIDGE_LIVE_GHOST_HISTORY_CAPACITY - 2u) / (BRIDGE_LIVE_GHOST_HISTORY_CAPACITY - 1u);
    if (latest && (!frame || latest->frame != frame) &&
        tickMs - latest->tickMs < minimumInterval) return TRUE;
    BridgeLiveGhostSample *sample = latest && frame != 0 && latest->frame == frame
        ? latest : &bridge_live_ghost_history[bridge_live_ghost_next];
    if (sample != latest) {
        bridge_live_ghost_next = (bridge_live_ghost_next + 1u) % BRIDGE_LIVE_GHOST_HISTORY_CAPACITY;
        if (bridge_live_ghost_count < BRIDGE_LIVE_GHOST_HISTORY_CAPACITY)
            ++bridge_live_ghost_count;
    }
    sample->tickMs = tickMs;
    sample->frame = frame;
    sample->levelCrc = levelCrc;
    sample->actorKey = actorKey;
    sample->modelKey = modelKey;
    sample->boneCount = boneCount;
    sample->reserved = 0;
    memcpy(sample->matrices, matrices, (SIZE_T)boneCount * BRIDGE_LIVE_GHOST_MATRIX_BYTES);
    return TRUE;
}

static BridgeLiveGhostSample *BridgeLiveGhostFindDelayed(ULONGLONG targetTickMs,
    DWORD levelCrc, DWORD actorKey, DWORD modelKey, DWORD boneCount) {
    if (!bridge_live_ghost_history || !bridge_live_ghost_count) return NULL;
    DWORD oldest = (bridge_live_ghost_next + BRIDGE_LIVE_GHOST_HISTORY_CAPACITY -
                    bridge_live_ghost_count) % BRIDGE_LIVE_GHOST_HISTORY_CAPACITY;
    BridgeLiveGhostSample *selected = NULL;
    for (DWORD offset = 0; offset < bridge_live_ghost_count; ++offset) {
        DWORD index = (oldest + offset) % BRIDGE_LIVE_GHOST_HISTORY_CAPACITY;
        BridgeLiveGhostSample *candidate = &bridge_live_ghost_history[index];
        if (candidate->tickMs > targetTickMs) break;
        if (candidate->levelCrc == levelCrc && candidate->actorKey == actorKey &&
            candidate->modelKey == modelKey && candidate->boneCount == boneCount)
            selected = candidate;
    }
    return selected;
}

typedef HRESULT (STDMETHODCALLTYPE *BridgeLiveGhostDrawPrimitiveFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeLiveGhostDrawIndexedPrimitiveFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE, INT, UINT, UINT, UINT, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeLiveGhostDrawPrimitiveUPFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE, UINT, const void *, UINT);
typedef HRESULT (STDMETHODCALLTYPE *BridgeLiveGhostDrawIndexedPrimitiveUPFn)(IDirect3DDevice9 *, D3DPRIMITIVETYPE, UINT, UINT, UINT, const void *, D3DFORMAT, const void *, UINT);

static BridgeLiveGhostDrawPrimitiveFn bridge_live_ghost_draw_primitive;
static BridgeLiveGhostDrawIndexedPrimitiveFn bridge_live_ghost_draw_indexed_primitive;
static BridgeLiveGhostDrawPrimitiveUPFn bridge_live_ghost_draw_primitive_up;
static BridgeLiveGhostDrawIndexedPrimitiveUPFn bridge_live_ghost_draw_indexed_primitive_up;

typedef struct BridgeLiveGhostDrawState {
    DWORD alphaBlend, sourceBlend, destinationBlend, blendOperation, blendFactor, zWrite, separateAlpha;
} BridgeLiveGhostDrawState;

static void BridgeLiveGhostAlphaEnd(IDirect3DDevice9 *device, const BridgeLiveGhostDrawState *state) {
    IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, state->alphaBlend);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SRCBLEND, state->sourceBlend);
    IDirect3DDevice9_SetRenderState(device, D3DRS_DESTBLEND, state->destinationBlend);
    IDirect3DDevice9_SetRenderState(device, D3DRS_BLENDOP, state->blendOperation);
    IDirect3DDevice9_SetRenderState(device, D3DRS_BLENDFACTOR, state->blendFactor);
    IDirect3DDevice9_SetRenderState(device, D3DRS_ZWRITEENABLE, state->zWrite);
    IDirect3DDevice9_SetRenderState(device, D3DRS_SEPARATEALPHABLENDENABLE, state->separateAlpha);
}

static BOOL BridgeLiveGhostAlphaBegin(IDirect3DDevice9 *device, BridgeLiveGhostDrawState *state) {
    LONG transparency = InterlockedCompareExchange(&bridge_live_ghost_transparency_percent, 0, 0);
    if (!InterlockedCompareExchange(&bridge_live_ghost_render_pass, 0, 0) ||
        device != bridge_live_ghost_d3d_device) return FALSE;
    InterlockedIncrement(&bridge_live_ghost_primitive_count);
    if (transparency <= 0 || transparency >= 100 ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_ALPHABLENDENABLE, &state->alphaBlend)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_SRCBLEND, &state->sourceBlend)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_DESTBLEND, &state->destinationBlend)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_BLENDOP, &state->blendOperation)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_BLENDFACTOR, &state->blendFactor)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_ZWRITEENABLE, &state->zWrite)) ||
        FAILED(IDirect3DDevice9_GetRenderState(device, D3DRS_SEPARATEALPHABLENDENABLE, &state->separateAlpha)))
        return FALSE;

    // Blend the submitted color with the framebuffer using a device constant.
    // This works independently of material alpha and the pixel pipeline.
    DWORD opacity = (DWORD)(100 - transparency) * 255u / 100u;
    DWORD factor = D3DCOLOR_ARGB(opacity, opacity, opacity, opacity);
    if (FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_ALPHABLENDENABLE, TRUE)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_SRCBLEND, D3DBLEND_BLENDFACTOR)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_DESTBLEND, D3DBLEND_INVBLENDFACTOR)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_BLENDOP, D3DBLENDOP_ADD)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_BLENDFACTOR, factor)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_ZWRITEENABLE, FALSE)) ||
        FAILED(IDirect3DDevice9_SetRenderState(device, D3DRS_SEPARATEALPHABLENDENABLE, FALSE))) {
        BridgeLiveGhostAlphaEnd(device, state);
        return FALSE;
    }
    return TRUE;
}

static HRESULT STDMETHODCALLTYPE BridgeLiveGhostDrawPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type, UINT startVertex, UINT primitiveCount) {
    BridgeLiveGhostDrawState state; BOOL changed = BridgeLiveGhostAlphaBegin(device, &state);
    HRESULT result = bridge_live_ghost_draw_primitive(device, type, startVertex, primitiveCount);
    if (changed) BridgeLiveGhostAlphaEnd(device, &state);
    return result;
}
static HRESULT STDMETHODCALLTYPE BridgeLiveGhostDrawIndexedPrimitive(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type, INT baseVertexIndex, UINT minVertexIndex, UINT numVertices, UINT startIndex, UINT primitiveCount) {
    BridgeLiveGhostDrawState state; BOOL changed = BridgeLiveGhostAlphaBegin(device, &state);
    HRESULT result = bridge_live_ghost_draw_indexed_primitive(device, type, baseVertexIndex, minVertexIndex, numVertices, startIndex, primitiveCount);
    if (changed) BridgeLiveGhostAlphaEnd(device, &state);
    return result;
}
static HRESULT STDMETHODCALLTYPE BridgeLiveGhostDrawPrimitiveUP(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type, UINT primitiveCount, const void *vertexData, UINT stride) {
    BridgeLiveGhostDrawState state; BOOL changed = BridgeLiveGhostAlphaBegin(device, &state);
    HRESULT result = bridge_live_ghost_draw_primitive_up(device, type, primitiveCount, vertexData, stride);
    if (changed) BridgeLiveGhostAlphaEnd(device, &state);
    return result;
}
static HRESULT STDMETHODCALLTYPE BridgeLiveGhostDrawIndexedPrimitiveUP(IDirect3DDevice9 *device, D3DPRIMITIVETYPE type, UINT minVertexIndex, UINT numVertices, UINT primitiveCount, const void *indexData, D3DFORMAT indexDataFormat, const void *vertexData, UINT stride) {
    BridgeLiveGhostDrawState state; BOOL changed = BridgeLiveGhostAlphaBegin(device, &state);
    HRESULT result = bridge_live_ghost_draw_indexed_primitive_up(device, type, minVertexIndex, numVertices, primitiveCount, indexData, indexDataFormat, vertexData, stride);
    if (changed) BridgeLiveGhostAlphaEnd(device, &state);
    return result;
}

static BOOL BridgeLiveGhostInstallDrawHooks(IDirect3DDevice9 *device) {
    if (!device || !device->lpVtbl) return FALSE;
    void **vtable = (void **)device->lpVtbl;
    const size_t bytes = sizeof(struct IDirect3DDevice9Vtbl);
    if (!BridgeRange(vtable, bytes, FALSE) || bytes / sizeof(void *) != 119) return FALSE;
    if (bridge_live_ghost_d3d_vtable == vtable &&
        vtable[81] == (void *)BridgeLiveGhostDrawPrimitive &&
        vtable[82] == (void *)BridgeLiveGhostDrawIndexedPrimitive &&
        vtable[83] == (void *)BridgeLiveGhostDrawPrimitiveUP &&
        vtable[84] == (void *)BridgeLiveGhostDrawIndexedPrimitiveUP) {
        bridge_live_ghost_d3d_device = device;
        return TRUE;
    }
    if (vtable[81] == (void *)BridgeLiveGhostDrawPrimitive ||
        vtable[82] == (void *)BridgeLiveGhostDrawIndexedPrimitive ||
        vtable[83] == (void *)BridgeLiveGhostDrawPrimitiveUP ||
        vtable[84] == (void *)BridgeLiveGhostDrawIndexedPrimitiveUP) return FALSE;
    BridgeLiveGhostDrawPrimitiveFn drawPrimitive = (BridgeLiveGhostDrawPrimitiveFn)vtable[81];
    BridgeLiveGhostDrawIndexedPrimitiveFn drawIndexedPrimitive = (BridgeLiveGhostDrawIndexedPrimitiveFn)vtable[82];
    BridgeLiveGhostDrawPrimitiveUPFn drawPrimitiveUP = (BridgeLiveGhostDrawPrimitiveUPFn)vtable[83];
    BridgeLiveGhostDrawIndexedPrimitiveUPFn drawIndexedPrimitiveUP = (BridgeLiveGhostDrawIndexedPrimitiveUPFn)vtable[84];
    if (!drawPrimitive || !drawIndexedPrimitive || !drawPrimitiveUP || !drawIndexedPrimitiveUP) return FALSE;
    DWORD oldProtection = 0, ignored = 0;
    if (!VirtualProtect(vtable, bytes, PAGE_EXECUTE_READWRITE, &oldProtection)) return FALSE;
    bridge_live_ghost_draw_primitive = drawPrimitive;
    bridge_live_ghost_draw_indexed_primitive = drawIndexedPrimitive;
    bridge_live_ghost_draw_primitive_up = drawPrimitiveUP;
    bridge_live_ghost_draw_indexed_primitive_up = drawIndexedPrimitiveUP;
    bridge_live_ghost_d3d_vtable = vtable;
    bridge_live_ghost_d3d_device = device;
    vtable[81] = (void *)BridgeLiveGhostDrawPrimitive;
    vtable[82] = (void *)BridgeLiveGhostDrawIndexedPrimitive;
    vtable[83] = (void *)BridgeLiveGhostDrawPrimitiveUP;
    vtable[84] = (void *)BridgeLiveGhostDrawIndexedPrimitiveUP;
    BOOL restored = VirtualProtect(vtable, bytes, oldProtection, &ignored);
    FlushInstructionCache(GetCurrentProcess(), vtable, bytes);
    if (!restored) Log("live delayed ghost: D3D draw-hook page protection restore failed");
    else Log("live delayed ghost: installed alpha draw hooks for ghost-only D3D submissions");
    return TRUE;
}

#ifdef GIZMO_PORTABLE_GHOST_CAPTURE_PREFLIGHT
#include "portable_ghost_draw_preflight.h"
#endif

#ifdef GIZMO_GHOST_CAPTURE_TRACE
/* Diagnostic-only evidence for the future portable ghost provider. This probe
 * records raw values at the existing post-substitution player draw seam; it
 * does not publish poses, install hooks, or change the draw. */
#define BRIDGE_GHOST_CAPTURE_TRACE_MAX_SAMPLES 120u
static DWORD bridge_ghost_trace_matrix_actor;
static DWORD bridge_ghost_trace_matrix_frame;
static DWORD bridge_ghost_trace_matrix_argument;
static DWORD bridge_ghost_trace_last_sample_tick;
static DWORD bridge_ghost_trace_last_sample_frame;
static DWORD bridge_ghost_trace_sample_count;

static BOOL BridgeGhostCaptureTracePotentialPlayerModel(const void *model) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u || !model) return FALSE;
    DWORD *actorCell = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    if (!BridgeRange(actorCell, sizeof(*actorCell), FALSE) || !*actorCell) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*actorCell;
    DWORD actorModel = 0;
    if (!BridgeRange(actor + 0x1B4, sizeof(actorModel), FALSE)) return FALSE;
    actorModel = *(DWORD *)(actor + 0x1B4);
    if ((uintptr_t)model == (uintptr_t)actorModel) return TRUE;

    /* Preserve the supported cutscene case where Harry's scene mesh is drawn
     * with the selected player's retargeted palette. */
    if (!bridge_retarget_profile.active ||
        !BridgeRange((BYTE *)model, 0x10, FALSE) ||
        !BridgeRange((void *)(uintptr_t)actorModel, 0x10, FALSE) ||
        !BridgeRange(actor + 0x130, sizeof(DWORD), FALSE)) return FALSE;
    DWORD modelVtable = *(const DWORD *)model;
    DWORD playerVtable = *(DWORD *)(uintptr_t)actorModel;
    DWORD modelKey = *(const DWORD *)((const BYTE *)model + 0x0C);
    DWORD playerResourceKey = *(DWORD *)(uintptr_t)(actorModel + 0x0C);
    return modelVtable == playerVtable &&
        (modelKey == BRIDGE_HARRY_RIG_KEY || modelKey == 0xC9252A08u) &&
        playerResourceKey == bridge_retarget_profile.targetResourceKey;
}

static void BridgeGhostCaptureTraceRememberMatrixBuild(void *component, DWORD argument) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000u) return;
    DWORD *actorCell = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
    DWORD *frameCell = (DWORD *)(uintptr_t)0x0091779Cu;
    if (!BridgeRange(actorCell, sizeof(*actorCell), FALSE) || !*actorCell ||
        !BridgeRange(frameCell, sizeof(*frameCell), FALSE) ||
        (uintptr_t)component != (uintptr_t)*actorCell + BRIDGE_PLAYER_EIDY_OFFSET ||
        !BridgeRange((void *)(uintptr_t)argument, sizeof(BridgeRetargetMatrix), FALSE)) return;
    bridge_ghost_trace_matrix_actor = *actorCell;
    bridge_ghost_trace_matrix_frame = *frameCell;
    bridge_ghost_trace_matrix_argument = argument;
}

static void BridgeGhostCaptureTraceMatrix(DWORD sample, const char *name,
                                          const float *matrix) {
    Log("ghost transform trace: sample=%lu matrix=%s values=%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g,%.7g",
        (unsigned long)sample, name,
        matrix[0],matrix[1],matrix[2],matrix[3],matrix[4],matrix[5],matrix[6],matrix[7],
        matrix[8],matrix[9],matrix[10],matrix[11],matrix[12],matrix[13],matrix[14],matrix[15]);
}

static void BridgeGhostCaptureTraceObserveFinalDraw(BYTE *base, DWORD actorAddress,
    DWORD actorModel, DWORD actorKey, DWORD componentRigKey, DWORD componentRigBones,
    DWORD engineFrame, BOOL nativeRetargetActive, BOOL paletteRouted,
    const void *model, const void *matrices, DWORD boneCount) {
    if (!actorAddress || !model || !matrices || !boneCount ||
        engineFrame == bridge_ghost_trace_last_sample_frame ||
        bridge_ghost_trace_sample_count >= BRIDGE_GHOST_CAPTURE_TRACE_MAX_SAMPLES) return;
    DWORD now = GetTickCount();
    if (bridge_ghost_trace_last_sample_tick &&
        (DWORD)(now - bridge_ghost_trace_last_sample_tick) < 100u) return;

    LARGE_INTEGER qpc, frequency;
    if (!QueryPerformanceCounter(&qpc) || !QueryPerformanceFrequency(&frequency) ||
        qpc.QuadPart <= 0 || frequency.QuadPart <= 0) return;
    DWORD levelCrc = BridgeLiveGhostReadLevelCrc(base, actorAddress);
    DWORD finalModelKey = 0;
    if (BridgeRange((BYTE *)model + 0x0C, sizeof(finalModelKey), FALSE))
        finalModelKey = *(const DWORD *)((const BYTE *)model + 0x0C);

    const BYTE *actor = (const BYTE *)(uintptr_t)actorAddress;
    float rawActorPosition[3] = {0.0f, 0.0f, 0.0f};
    BOOL haveActorPosition = BridgeRange((void *)(actor + 0x320), sizeof(rawActorPosition), FALSE);
    if (haveActorPosition) memcpy(rawActorPosition, actor + 0x320, sizeof(rawActorPosition));
    BOOL haveActorMatrix = bridge_ghost_trace_matrix_actor == actorAddress &&
        bridge_ghost_trace_matrix_frame == engineFrame &&
        BridgeRange((void *)(uintptr_t)bridge_ghost_trace_matrix_argument,
                    sizeof(BridgeRetargetMatrix), FALSE);

    DWORD sample = ++bridge_ghost_trace_sample_count;
    bridge_ghost_trace_last_sample_tick = now;
    bridge_ghost_trace_last_sample_frame = engineFrame;
    Log("ghost transform trace: sample=%lu qpc=%lld frequency=%lld frame=%08lx level=%08lx actor=%08lx actorModel=%08lx actorKey=%08lx finalModelKey=%08lx sourceRig=%08lx/%lu effectiveRig=%08lx/%lu retarget=%u routed=%u actorPos0320Valid=%u actorPos0320Raw=(%.7g,%.7g,%.7g) actorMatrixValid=%u actorMatrixFrame=%08lx",
        (unsigned long)sample, (long long)qpc.QuadPart, (long long)frequency.QuadPart,
        (unsigned long)engineFrame, (unsigned long)levelCrc, (unsigned long)actorAddress,
        (unsigned long)actorModel, (unsigned long)actorKey, (unsigned long)finalModelKey,
        (unsigned long)componentRigKey, (unsigned long)componentRigBones,
        (unsigned long)(nativeRetargetActive ? bridge_retarget_profile.renderRigKey : componentRigKey),
        (unsigned long)(nativeRetargetActive ? bridge_retarget_profile.targetBoneCount : componentRigBones),
        (unsigned)nativeRetargetActive, (unsigned)paletteRouted, (unsigned)haveActorPosition,
        rawActorPosition[0], rawActorPosition[1], rawActorPosition[2], (unsigned)haveActorMatrix,
        (unsigned long)bridge_ghost_trace_matrix_frame);
    if (haveActorMatrix)
        BridgeGhostCaptureTraceMatrix(sample, "matrix-build-argument-raw",
            (const float *)(uintptr_t)bridge_ghost_trace_matrix_argument);
    if (BridgeRange((void *)matrices, BRIDGE_LIVE_GHOST_MATRIX_BYTES, FALSE))
        BridgeGhostCaptureTraceMatrix(sample, "final-palette-bone-0-raw", (const float *)matrices);
    if (sample == BRIDGE_GHOST_CAPTURE_TRACE_MAX_SAMPLES)
        Log("ghost transform trace: bounded capture complete; %u samples",
            (unsigned)BRIDGE_GHOST_CAPTURE_TRACE_MAX_SAMPLES);
}
#endif

static void __fastcall BridgeEidyModelDrawHook(void *model, void *edx, void *renderContext,
                                               void *matrices, DWORD boneCount, DWORD flags) {
    (void)edx;
#ifndef GIZMO_SHADOW_TRACE
    /* Keep the original fast pass-through unless either experimental feature
     * needs this verified player draw path. */
    BOOL nativeRetargetActive = bridge_retarget_profile.active &&
        bridge_retarget_profile.renderRigKey != 0;
    if (!bridge_retarget_profile.active && !bridge_live_ghost_enabled
#ifdef GIZMO_PORTABLE_GHOST_CAPTURE_PREFLIGHT
        && !BridgeGhostNativeCaptureReady()
#endif
#ifdef GIZMO_GHOST_CAPTURE_TRACE
        && !BridgeGhostCaptureTracePotentialPlayerModel(model)
#endif
    ) {
        typedef void (__thiscall *OriginalDrawFn)(void *, void *, void *, DWORD, DWORD);
        ((OriginalDrawFn)(uintptr_t)BRIDGE_EIDY_MODEL_DRAW)(
            model, renderContext, matrices, boneCount, flags);
        return;
    }
#else
    BOOL nativeRetargetActive = bridge_retarget_profile.active &&
        bridge_retarget_profile.renderRigKey != 0;
#endif

    DWORD palette = 0;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    DWORD actorAddress = 0;
    DWORD actorModel = 0;
    DWORD actorComponent = 0;
    DWORD actorModelField = 0;
    DWORD modelVtable = 0;
    DWORD drawModelResourceKey = 0;
    BOOL drawModelResourceKeyValid = FALSE;
    DWORD modelResourceKey = 0;
    DWORD componentRig = 0;
    DWORD componentRigKey = 0;
    DWORD componentRigBones = 0;
    DWORD currentFrame = 0;
    DWORD *frameCell = (DWORD *)(uintptr_t)0x0091779Cu;
    if (BridgeRange(frameCell, sizeof(*frameCell), FALSE)) currentFrame = *frameCell;
    BOOL isPlayerModel = FALSE;
    BOOL isPlayerSourceDraw = FALSE;
    BOOL paletteRouted = FALSE;
    DWORD routeRejectReason = 0;
    if (BridgeRange(model, sizeof(modelVtable), FALSE)) modelVtable = *(DWORD *)model;
    if (BridgeRange((BYTE *)model + 0x0C, sizeof(drawModelResourceKey), FALSE)) {
        drawModelResourceKey = *(DWORD *)((BYTE *)model + 0x0C);
        drawModelResourceKeyValid = TRUE;
    }
    if ((uintptr_t)base == 0x400000) {
        DWORD *actorCell = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
        if (BridgeRange(actorCell, sizeof(*actorCell), FALSE) && *actorCell) {
            BYTE *actor = (BYTE *)(uintptr_t)*actorCell;
            actorAddress = *actorCell;
            if (BridgeRange(actor + 0x1B4, sizeof(actorModel), FALSE))
                actorModel = *(DWORD *)(actor + 0x1B4);
            if (BridgeRange(actor + 0x130, sizeof(actorModelField), FALSE))
                actorModelField = *(DWORD *)(actor + 0x130);
            if (BridgeRange(actor + BRIDGE_PLAYER_EIDY_OFFSET, sizeof(actorComponent), FALSE))
                actorComponent = (DWORD)(uintptr_t)(actor + BRIDGE_PLAYER_EIDY_OFFSET);
            if (BridgeRange((void *)(uintptr_t)actorModel + 0x0C, sizeof(modelResourceKey), FALSE))
                modelResourceKey = *(DWORD *)(uintptr_t)(actorModel + 0x0C);
            if (BridgeRange((void *)(uintptr_t)actorComponent + 0x18, sizeof(componentRig), FALSE))
                componentRig = *(DWORD *)(uintptr_t)(actorComponent + 0x18);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x0C, sizeof(componentRigKey), FALSE))
                componentRigKey = *(DWORD *)(uintptr_t)(componentRig + 0x0C);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x18, sizeof(componentRigBones), FALSE))
                componentRigBones = *(DWORD *)(uintptr_t)(componentRig + 0x18);
            isPlayerModel = (uintptr_t)model == (uintptr_t)actorModel;
            /* ERModel resources can be shared by the player and scene actors.
             * The verified caller at 0x61E150 supplies component+4 as matrices;
             * identify the owning animation palette, not just its shared model.
             * Piece draws already using the target palette pass through intact. */
            /* Cinematic draws can submit Harry's mesh with the active player's
             * palette even while the player retains the selected model. */
            BOOL canUseSelectedModel = bridge_retarget_profile.active &&
                drawModelResourceKeyValid &&
                (drawModelResourceKey == BRIDGE_HARRY_RIG_KEY ||
                 drawModelResourceKey == 0xC9252A08u) &&
                actorModel && modelVtable &&
                BridgeRange((void *)(uintptr_t)actorModel, 0x10, FALSE) &&
                *(DWORD *)(uintptr_t)actorModel == modelVtable &&
                modelResourceKey == bridge_retarget_profile.targetResourceKey;
            if ((isPlayerModel || canUseSelectedModel) && matrices && actorComponent &&
                BridgeRange((void *)(uintptr_t)actorComponent, 0x1c, FALSE)) {
                DWORD sourcePalette = *(DWORD *)(uintptr_t)(actorComponent + 0x04);
                DWORD expectedSourceBones = componentRigBones;
                if (nativeRetargetActive && bridge_retarget_profile.sourceBoneCount)
                    expectedSourceBones = bridge_retarget_profile.sourceBoneCount;
                isPlayerSourceDraw = sourcePalette != 0 && expectedSourceBones != 0 &&
                    (uintptr_t)matrices == (uintptr_t)sourcePalette &&
                    boneCount == expectedSourceBones;
            }
            if (nativeRetargetActive && isPlayerModel && !isPlayerSourceDraw) {
                static volatile LONG preservedSharedDrawLogs;
                if (preservedSharedDrawLogs < 8 && InterlockedIncrement(&preservedSharedDrawLogs) <= 8)
                    Log("player shared-model draw preserved: model=%08lx incomingPalette=%08lx incomingBones=%lu playerComponent=%08lx; not the player source palette",
                        (unsigned long)(uintptr_t)model, (unsigned long)(uintptr_t)matrices,
                        (unsigned long)boneCount, (unsigned long)actorComponent);
            }
            if (isPlayerSourceDraw && nativeRetargetActive)
                paletteRouted = BridgeAnimationRetargetResolveCurrentStClairePalette(
                    actor + BRIDGE_PLAYER_EIDY_OFFSET, &palette, &routeRejectReason);
            if (bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_RIG_VERSION &&
                isPlayerModel && isPlayerSourceDraw && !paletteRouted)
                return; /* Never skin the selected rig with a stale Harry palette during a swap. */
            if (nativeRetargetActive) {
                LONG sample = InterlockedIncrement(&bridge_stclair_model_draw_probe_count);
                if (sample <= 8) {
                    Log("StClaire model draw probe: sample=%ld route=%u reject=%lu playerResource=%u sourceDraw=%u profile=%u target=%08lx model=%08lx modelVtable=%08lx actor=%08lx actorModel=%08lx modelKey=%08lx actorKeyField=%08lx component=%08lx rig=%08lx rigKey=%08lx rigBones=%lu frame=%08lx cachedActor=%08lx cachedFrame=%08lx cachedPalette=%08lx context=%08lx matrices=%08lx bones=%lu flags=%08lx",
                        sample, (unsigned)paletteRouted, (unsigned long)routeRejectReason,
                        (unsigned)isPlayerModel, (unsigned)isPlayerSourceDraw, (unsigned)bridge_retarget_profile.active,
                        (unsigned long)bridge_retarget_profile.targetResourceKey,
                        (unsigned long)(uintptr_t)model, (unsigned long)modelVtable,
                        (unsigned long)actorAddress, (unsigned long)actorModel,
                        (unsigned long)modelResourceKey, (unsigned long)actorModelField,
                        (unsigned long)actorComponent,
                        (unsigned long)componentRig, (unsigned long)componentRigKey,
                        (unsigned long)componentRigBones, (unsigned long)currentFrame,
                        (unsigned long)bridge_stclair_matrix_actor,
                        (unsigned long)bridge_stclair_matrix_frame,
                        (unsigned long)bridge_stclair_matrix_palette,
                        (unsigned long)(uintptr_t)renderContext,
                        (unsigned long)(uintptr_t)matrices, (unsigned long)boneCount,
                        (unsigned long)flags);
                }
            }
            if (canUseSelectedModel && isPlayerSourceDraw && !nativeRetargetActive &&
                BridgeAnimationRetargetProfileMatches((void *)(uintptr_t)actorComponent, NULL, NULL)) {
                model = (void *)(uintptr_t)actorModel;
                static volatile LONG compatibleMeshSwapLogged;
                if (InterlockedCompareExchange(&compatibleMeshSwapLogged, 1, 0) == 0)
                    Log("selected model: replaced Harry mesh on active player draw (compatible palette)");
            }
            if (isPlayerSourceDraw && paletteRouted) {
                if (canUseSelectedModel) {
                    model = (void *)(uintptr_t)actorModel;
                    static volatile LONG cinematicSwapLogged;
                    if (InterlockedCompareExchange(&cinematicSwapLogged, 1, 0) == 0)
                        Log("selected model: replaced Harry mesh on active player draw (retargeted palette)");
                }
                matrices = (void *)(uintptr_t)palette;
                boneCount = bridge_retarget_profile.targetBoneCount;
                if (bridge_stclair_last_draw_log_actor != *actorCell) {
                    Log("Native render palette routed: actor=%08lx palette=%08lx bones=%u",
                        (unsigned long)*actorCell, (unsigned long)palette,
                        (unsigned)bridge_retarget_profile.targetBoneCount);
                    bridge_stclair_last_draw_log_actor = *actorCell;
                }
            }
        }
    }
#ifdef GIZMO_SHADOW_TRACE
    DWORD shadowSample = 0;
    if (BridgeShadowTraceClaim(drawModelResourceKey, flags, boneCount, modelVtable, &shadowSample)) {
        Log("shadow trace model draw: sample=%lu keyValid=%u resourceKey=%08lx model=%08lx vtable=%08lx playerActor=%08lx playerModel=%08lx playerKey=%08lx actorKeyField=%08lx rigKey=%08lx rigBones=%lu isPlayerModel=%u frame=%08lx context=%08lx matrices=%08lx bones=%lu flags=%08lx",
            (unsigned long)shadowSample, (unsigned)drawModelResourceKeyValid,
            (unsigned long)drawModelResourceKey, (unsigned long)(uintptr_t)model,
            (unsigned long)modelVtable, (unsigned long)actorAddress,
            (unsigned long)actorModel, (unsigned long)modelResourceKey,
            (unsigned long)actorModelField, (unsigned long)componentRigKey,
            (unsigned long)componentRigBones, (unsigned)isPlayerModel,
            (unsigned long)currentFrame, (unsigned long)(uintptr_t)renderContext,
            (unsigned long)(uintptr_t)matrices, (unsigned long)boneCount,
            (unsigned long)flags);
    }
#endif
#ifdef GIZMO_PORTABLE_GHOST_CAPTURE_PREFLIGHT
    if (isPlayerSourceDraw)
        BridgeGhostNativeObserveFinalDraw(base, actorAddress, actorModel, actorModelField,
            componentRig, componentRigKey, componentRigBones, currentFrame, nativeRetargetActive,
            paletteRouted, model, matrices, boneCount);
#endif
#ifdef GIZMO_GHOST_CAPTURE_TRACE
    if (isPlayerSourceDraw)
        BridgeGhostCaptureTraceObserveFinalDraw(base, actorAddress, actorModel,
            actorModelField, componentRigKey, componentRigBones, currentFrame,
            nativeRetargetActive, paletteRouted, model, matrices, boneCount);
#endif
    BYTE *ghostMatrices = NULL;
    DWORD ghostBoneCount = 0;
    if (bridge_live_ghost_enabled && isPlayerSourceDraw &&
        (!nativeRetargetActive || paletteRouted) && actorAddress &&
        (uintptr_t)base == 0x400000) {
        InterlockedExchange(&bridge_live_ghost_last_player_draw, (LONG)GetTickCount());
        DWORD levelCrc = BridgeLiveGhostReadLevelCrc(base, actorAddress);
        DWORD actorKey = actorModelField ? actorModelField : modelResourceKey;
        DWORD modelKey = drawModelResourceKeyValid ? drawModelResourceKey : modelResourceKey;
        if (BridgeLiveGhostCapture(matrices, boneCount, currentFrame, levelCrc,
                                   actorKey, modelKey)) {
            ULONGLONG nowMs = GetTickCount64();
            ULONGLONG delayMs = bridge_live_ghost_delay_ms;
            BridgeLiveGhostSample *delayed = nowMs > delayMs
                ? BridgeLiveGhostFindDelayed(nowMs - delayMs, levelCrc, actorKey,
                                             modelKey, boneCount)
                : NULL;
            if (delayed) {
                ghostMatrices = delayed->matrices;
                ghostBoneCount = delayed->boneCount;
            } else BridgeLiveGhostWriteStatus("BUFFERING");
        } else BridgeLiveGhostWriteStatus("WAITING_POSE");
    }

    typedef void (__thiscall *DrawModelFn)(void *, void *, void *, DWORD, DWORD);
    DrawModelFn drawModel = (DrawModelFn)(uintptr_t)BRIDGE_EIDY_MODEL_DRAW;
    drawModel(model, renderContext, matrices, boneCount, flags);
    if (ghostMatrices && ghostBoneCount == boneCount && ghostMatrices != matrices &&
        InterlockedCompareExchange(&bridge_live_ghost_transparency_percent, 0, 0) < 100) {
        InterlockedExchange(&bridge_live_ghost_primitive_count, 0);
        InterlockedExchange(&bridge_live_ghost_render_pass, 1);
        drawModel(model, renderContext, ghostMatrices, ghostBoneCount, flags);
        InterlockedExchange(&bridge_live_ghost_render_pass, 0);
        BridgeLiveGhostWriteStatus(InterlockedCompareExchange(&bridge_live_ghost_primitive_count, 0, 0)
            ? "PRIMITIVES" : "MODEL_ONLY");
        if (InterlockedCompareExchange(&bridge_live_ghost_first_draw_logged, 1, 0) == 0)
            Log("live delayed ghost: second player model draw called; delay=%lu ms bones=%lu; visibility not confirmed",
                (unsigned long)bridge_live_ghost_delay_ms, (unsigned long)ghostBoneCount);
    }
    else if (ghostMatrices && InterlockedCompareExchange(&bridge_live_ghost_transparency_percent, 0, 0) >= 100)
        BridgeLiveGhostWriteStatus("TRANSPARENT");
}

static void __cdecl BridgeEidyPieceDrawHook(void *renderContext, void *piece,
                                           void *component) {
    if (!bridge_eidy_piece_draw_trampoline) return;
    typedef void (__cdecl *DrawPieceFn)(void *, void *, void *);
    DrawPieceFn drawPiece = (DrawPieceFn)(uintptr_t)bridge_eidy_piece_draw_trampoline;
    DWORD palette = 0;
    DWORD routeRejectReason = 0;
    BOOL currentActorPalette = component && BridgeAnimationRetargetResolveCurrentStClairePalette(
        component, &palette, &routeRejectReason);
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    DWORD *actorCell = (uintptr_t)base == 0x400000
        ? (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA) : NULL;
    BOOL isPlayerComponent = actorCell && BridgeRange(actorCell, sizeof(*actorCell), FALSE) &&
        *actorCell && (uintptr_t)component == (uintptr_t)*actorCell + BRIDGE_PLAYER_EIDY_OFFSET;
    if (!currentActorPalette && isPlayerComponent && bridge_retarget_profile.active &&
        bridge_retarget_profile.version >= BRIDGE_RETARGET_ROSTER_RIG_VERSION)
        return; /* Do not feed Harry's source palette to a target-rig player mesh. */
    if (bridge_retarget_profile.active &&
        (bridge_retarget_profile.renderRigKey != 0 ||
         bridge_retarget_profile.targetResourceKey == BRIDGE_STCLAIR_MODEL_KEY)) {
        LONG sample = InterlockedIncrement(&bridge_stclair_piece_draw_probe_count);
        if (sample <= 8) {
            BYTE *base = (BYTE *)GetModuleHandleW(NULL);
            DWORD actorAddress = 0;
            DWORD actorComponent = 0;
            DWORD componentVtable = 0;
            DWORD componentRig = 0;
            DWORD componentRigKey = 0;
            DWORD componentRigBones = 0;
            DWORD pieceVtable = 0;
            DWORD *actorCell = (uintptr_t)base == 0x400000
                ? (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA) : NULL;
            if (actorCell && BridgeRange(actorCell, sizeof(*actorCell), FALSE) && *actorCell) {
                actorAddress = *actorCell;
                actorComponent = actorAddress + BRIDGE_PLAYER_EIDY_OFFSET;
            }
            if (BridgeRange(component, sizeof(componentVtable), FALSE))
                componentVtable = *(DWORD *)component;
            if (BridgeRange((BYTE *)component + 0x18, sizeof(componentRig), FALSE))
                componentRig = *(DWORD *)((BYTE *)component + 0x18);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x0C, sizeof(componentRigKey), FALSE))
                componentRigKey = *(DWORD *)(uintptr_t)(componentRig + 0x0C);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x18, sizeof(componentRigBones), FALSE))
                componentRigBones = *(DWORD *)(uintptr_t)(componentRig + 0x18);
            if (BridgeRange(piece, sizeof(pieceVtable), FALSE)) pieceVtable = *(DWORD *)piece;
            Log("retarget piece draw probe: sample=%ld route=%u reject=%lu component=%08lx componentVtable=%08lx playerActor=%08lx playerComponent=%08lx rig=%08lx rigKey=%08lx rigBones=%lu piece=%08lx pieceVtable=%08lx context=%08lx palette=%08lx targetModel=%08lx targetRig=%08lx",
                sample, (unsigned)currentActorPalette, (unsigned long)routeRejectReason,
                (unsigned long)(uintptr_t)component,
                (unsigned long)componentVtable, (unsigned long)actorAddress,
                (unsigned long)actorComponent, (unsigned long)componentRig,
                (unsigned long)componentRigKey, (unsigned long)componentRigBones,
                (unsigned long)(uintptr_t)piece, (unsigned long)pieceVtable,
                (unsigned long)(uintptr_t)renderContext, (unsigned long)palette,
                (unsigned long)bridge_retarget_profile.targetResourceKey,
                (unsigned long)bridge_retarget_profile.renderRigKey);
        }
#ifdef GIZMO_STCLAIR_SCENE_TRACE
        /* The first-eight sampler above is useful for a quick smoke trace, but
         * it can be consumed by the normal player before a cutscene starts.
         * This separate bounded path records scene components regardless of
         * their rig/resource key, so a cutscene actor using an unexpected rig
         * is still visible in the trace. */
        if (component) {
            DWORD componentRig = 0;
            DWORD componentRigKey = 0;
            DWORD componentRigBones = 0;
            DWORD componentPaletteCandidate = 0;
            DWORD componentKeyCandidate = 0;
            DWORD actorComponent = 0;
            DWORD frame = 0;
            DWORD *frameCell = (DWORD *)(uintptr_t)0x0091779Cu;
            BYTE *base = (BYTE *)GetModuleHandleW(NULL);
            DWORD *actorCell = (uintptr_t)base == 0x400000
                ? (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA) : NULL;
            if (BridgeRange((BYTE *)component + 0x18, sizeof(componentRig), FALSE))
                componentRig = *(DWORD *)((BYTE *)component + 0x18);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x0C, sizeof(componentRigKey), FALSE))
                componentRigKey = *(DWORD *)(uintptr_t)(componentRig + 0x0C);
            if (BridgeRange((void *)(uintptr_t)componentRig + 0x18, sizeof(componentRigBones), FALSE))
                componentRigBones = *(DWORD *)(uintptr_t)(componentRig + 0x18);
            /* +0x04 is the verified player EIDY palette slot. For other scene
             * components, keep this explicitly as a candidate until the trace
             * correlates it with the model-draw matrices pointer. */
            if (BridgeRange((BYTE *)component + 0x04, sizeof(componentPaletteCandidate), FALSE))
                componentPaletteCandidate = *(DWORD *)((BYTE *)component + 0x04);
            /* On the verified player layout, actor+0x130 equals EIDY+0x7C.
             * This is deliberately logged as an untyped candidate for other actors. */
            if (BridgeRange((BYTE *)component + 0x7C, sizeof(componentKeyCandidate), FALSE))
                componentKeyCandidate = *(DWORD *)((BYTE *)component + 0x7C);
            if (actorCell && BridgeRange(actorCell, sizeof(*actorCell), FALSE) && *actorCell)
                actorComponent = *actorCell + BRIDGE_PLAYER_EIDY_OFFSET;
            if (BridgeRange(frameCell, sizeof(*frameCell), FALSE)) frame = *frameCell;
            {
                static DWORD tracedComponents[128];
                static DWORD tracedRigKeys[128];
                static volatile LONG traceLock;
                static LONG traceCount;
                static BOOL traceLimitLogged;
                static DWORD lastTracedComponent;
                static DWORD lastTracedRigKey;
                DWORD sample = 0;
                DWORD componentAddress = (DWORD)(uintptr_t)component;
                if (componentAddress != lastTracedComponent ||
                    componentRigKey != lastTracedRigKey) {
                    if (InterlockedCompareExchange(&traceLock, 1, 0) == 0) {
                        LONG i;
                        for (i = 0; i < traceCount; ++i) {
                            if (tracedComponents[i] == componentAddress &&
                                tracedRigKeys[i] == componentRigKey) break;
                        }
                        if (i == traceCount && traceCount < 128) {
                            tracedComponents[traceCount] = componentAddress;
                            tracedRigKeys[traceCount] = componentRigKey;
                            sample = (DWORD)++traceCount;
                        }
                        lastTracedComponent = componentAddress;
                        lastTracedRigKey = componentRigKey;
                        BOOL logLimit = traceCount >= 128 && !traceLimitLogged;
                        if (logLimit) traceLimitLogged = TRUE;
                        InterlockedExchange(&traceLock, 0);
                        if (logLimit)
                            Log("retarget scene EIDY trace: unique component limit reached (128)");
                    }
                }
                if (sample) {
                    DWORD pieceVtable = 0;
                    if (BridgeRange(piece, sizeof(pieceVtable), FALSE)) pieceVtable = *(DWORD *)piece;
                    Log("retarget scene EIDY trace: sample=%lu component=%08lx componentPaletteCandidate=%08lx componentKeyCandidate=%08lx rig=%08lx rigKey=%08lx rigBones=%lu targetRig=%u targetModelCandidate=%u playerComponent=%08lx isPlayerComponent=%u piece=%08lx pieceVtable=%08lx frame=%08lx profile=%u targetModel=%08lx targetRigKey=%08lx",
                        (unsigned long)sample,
                        (unsigned long)(uintptr_t)component,
                        (unsigned long)componentPaletteCandidate,
                        (unsigned long)componentKeyCandidate,
                        (unsigned long)componentRig,
                        (unsigned long)componentRigKey,
                        (unsigned long)componentRigBones,
                        (unsigned)(componentRigKey == bridge_retarget_profile.renderRigKey),
                        (unsigned)(componentKeyCandidate == bridge_retarget_profile.targetResourceKey),
                        (unsigned long)actorComponent,
                        (unsigned)((uintptr_t)component == (uintptr_t)actorComponent),
                        (unsigned long)(uintptr_t)piece,
                        (unsigned long)pieceVtable,
                        (unsigned long)frame,
                        (unsigned)bridge_retarget_profile.active,
                        (unsigned long)bridge_retarget_profile.targetResourceKey,
                        (unsigned long)bridge_retarget_profile.renderRigKey);
                }
            }
        }
#endif
    }
    if (currentActorPalette) {
        BYTE shadow[0x5C];
        memcpy(shadow, component, sizeof(shadow));
        *(DWORD *)(shadow + 0x04) = palette;
        *(DWORD *)(shadow + 0x18) = bridge_stclair_render_rig;
        BYTE *base = (BYTE *)GetModuleHandleW(NULL);
        DWORD *actorCell = (uintptr_t)base == 0x400000
            ? (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA) : NULL;
        if (actorCell && BridgeRange(actorCell, sizeof(*actorCell), FALSE) && *actorCell &&
            bridge_stclair_last_piece_route_actor != *actorCell) {
            Log("Native render palette routed through piece callback: actor=%08lx palette=%08lx",
                (unsigned long)*actorCell, (unsigned long)palette);
            bridge_stclair_last_piece_route_actor = *actorCell;
        }
        drawPiece(renderContext, piece, shadow);
        return;
    }
    drawPiece(renderContext, piece, component);
}

static void __fastcall BridgeEidyMatrixBuildHook(void *self, void *edx, uint32_t argument) {
    (void)edx;
#ifdef GIZMO_GHOST_CAPTURE_TRACE
    BridgeGhostCaptureTraceRememberMatrixBuild(self, argument);
#endif
    BYTE savedHeadPose[BRIDGE_POSE_STRIDE];
    BYTE *headPoseSlot = NULL;
    BOOL restoreHeadPose = BridgeFirstPersonBeginHeadPoseOverride(
        self, &headPoseSlot, savedHeadPose, sizeof(savedHeadPose));
    if (bridge_retarget_profile.active && bridge_retarget_profile.renderRigKey) {
        /* Preserve the animation component and build the selected mesh palette separately. */
        bridge_stclair_matrix_build_argument = argument;
        bridge_eidy_matrix_build(self, argument);
        DWORD palette = 0;
        if (!BridgeAnimationRetargetGetStClairePalette((BYTE *)self, argument, &palette)) {
            bridge_stclair_matrix_palette = 0;
            bridge_stclair_matrix_actor = 0;
            bridge_stclair_matrix_frame = 0;
        }
        if (restoreHeadPose) BridgeFirstPersonEndHeadPoseOverride(headPoseSlot, savedHeadPose);
        return;
    }
    BYTE *pose = NULL;
    SIZE_T poseLength = 0;
    BOOL restorePose = bridge_retarget_profile.active &&
                       BridgeAnimationRetargetPoseBuffer(self, &pose, &poseLength);
    BYTE originalPose[BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE];
    if (restorePose) {
        memcpy(originalPose, pose, poseLength);
        if (!BridgeAnimationRetargetApplyPose(self, pose)) {
            memcpy(pose, originalPose, poseLength);
            restorePose = FALSE;
        }
    }
    bridge_eidy_matrix_build(self, argument);
    if (restorePose) memcpy(pose, originalPose, poseLength);
    if (restoreHeadPose) BridgeFirstPersonEndHeadPoseOverride(headPoseSlot, savedHeadPose);
}
