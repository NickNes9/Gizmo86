/* Player-only animation pose retargeting for the verified PC executable.
 * Gizmo sends a compact, per-resource profile next to each live-character request.
 * The hook is installed by cloning the player's embedded EIDYModel two-entry table;
 * NPCs and other EIDYModel instances keep the game's original table. */
#include <stdint.h>
#include <string.h>

#define BRIDGE_RETARGET_MAGIC "GZRT"
#define BRIDGE_RETARGET_VERSION 1
#define BRIDGE_RETARGET_HEADER_BYTES 20
#define BRIDGE_RETARGET_MAX_BONES 128
#define BRIDGE_RETARGET_MAX_MAPPINGS 128
#define BRIDGE_PLAYER_ACTOR_RVA 0x517034u
#define BRIDGE_PLAYER_ACTOR_VTABLE 0x0087D300u
#define BRIDGE_PLAYER_EIDY_OFFSET 0x0B4u
#define BRIDGE_EIDY_TYPE_TABLE 0x008A5884u
#define BRIDGE_EIDY_MATRIX_BUILD 0x0061B860u
#define BRIDGE_EIDY_BUILD_SIGNATURE_BYTES 12
#define BRIDGE_POSE_BUFFER 0x00917940u
#define BRIDGE_POSE_STRIDE 0x30u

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
#pragma pack(pop)

typedef struct BridgeRetargetProfile {
    BOOL active;
    uint32_t targetResourceKey;
    uint16_t sourceBoneCount;
    uint16_t targetBoneCount;
    uint16_t mappingCount;
    BridgeRetargetEntry entries[BRIDGE_RETARGET_MAX_MAPPINGS];
} BridgeRetargetProfile;

static BridgeRetargetProfile bridge_retarget_profile;
static DWORD bridge_retarget_last_poll;
static DWORD bridge_retarget_actor;
static DWORD bridge_retarget_last_mismatch_key;
static DWORD bridge_retarget_last_applied_key;
static DWORD bridge_eidy_table_clone[2];
static BOOL bridge_eidy_table_clone_ready;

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
                    BRIDGE_RETARGET_MAX_MAPPINGS * (LONGLONG)sizeof(BridgeRetargetEntry);
    BYTE bytes[BRIDGE_RETARGET_HEADER_BYTES + BRIDGE_RETARGET_MAX_MAPPINGS * sizeof(BridgeRetargetEntry)];
    DWORD bytesRead = 0;
    BOOL read = sized && ReadFile(file, bytes, (DWORD)length.QuadPart, &bytesRead, NULL) &&
                bytesRead == (DWORD)length.QuadPart;
    CloseHandle(file);
    if (!read) return FALSE;

    BridgeRetargetHeader header;
    memcpy(&header, bytes, sizeof(header));
    if (memcmp(header.magic, BRIDGE_RETARGET_MAGIC, 4) != 0 ||
        header.version != BRIDGE_RETARGET_VERSION ||
        header.headerBytes != BRIDGE_RETARGET_HEADER_BYTES ||
        header.targetResourceKey != requestedKey || header.reserved != 0 ||
        header.mappingCount > BRIDGE_RETARGET_MAX_MAPPINGS ||
        length.QuadPart != BRIDGE_RETARGET_HEADER_BYTES +
            (LONGLONG)header.mappingCount * sizeof(BridgeRetargetEntry)) return FALSE;

    BridgeRetargetProfile next;
    ZeroMemory(&next, sizeof(next));
    next.targetResourceKey = requestedKey;
    next.sourceBoneCount = header.sourceBoneCount;
    next.targetBoneCount = header.targetBoneCount;
    next.mappingCount = header.mappingCount;

    if (header.mappingCount == 0) {
        if (header.sourceBoneCount != 0 || header.targetBoneCount != 0) return FALSE;
        bridge_retarget_profile = next;
        return TRUE;
    }
    if (header.sourceBoneCount == 0 || header.sourceBoneCount > BRIDGE_RETARGET_MAX_BONES ||
        header.targetBoneCount == 0 || header.targetBoneCount > BRIDGE_RETARGET_MAX_BONES ||
        header.mappingCount > header.targetBoneCount) return FALSE;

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
    }
    next.active = TRUE;
    bridge_retarget_profile = next;
    bridge_retarget_last_mismatch_key = 0;
    bridge_retarget_last_applied_key = 0;
    Log("animation retarget profile loaded: key=%08lx source=%u target=%u mapped=%u",
        (unsigned long)requestedKey, (unsigned)next.sourceBoneCount,
        (unsigned)next.targetBoneCount, (unsigned)next.mappingCount);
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
    /* Reindexed character models keep the player's animation rig resource key. The actor's
       resource key above identifies the selected model; bone count validates the live pose layout. */
    return boneCount == bridge_retarget_profile.targetBoneCount;
}

static BOOL BridgeAnimationRetargetTrackPlayer(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_retarget_last_poll) < 250) {
        BYTE *base = (BYTE *)GetModuleHandleW(NULL);
        if ((uintptr_t)base != 0x400000 || !bridge_retarget_profile.active) return FALSE;
        DWORD *actorPointer = (DWORD *)(base + BRIDGE_PLAYER_ACTOR_RVA);
        if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) ||
            *actorPointer != bridge_retarget_actor || !*actorPointer) return FALSE;
        BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
        if (!BridgeRange(actor, 0x134, FALSE) ||
            *(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey) return FALSE;
        BYTE *component = actor + BRIDGE_PLAYER_EIDY_OFFSET;
        return BridgeRange(component, sizeof(DWORD), FALSE) &&
               *(DWORD *)component == (DWORD)(uintptr_t)bridge_eidy_table_clone;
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
        if (bridge_retarget_actor == *actorPointer &&
            *(DWORD *)component == (DWORD)(uintptr_t)bridge_eidy_table_clone)
            *(DWORD *)component = BRIDGE_EIDY_TYPE_TABLE;
        bridge_retarget_actor = 0;
        return TRUE;
    }
    if (*(DWORD *)(actor + 0x130) != bridge_retarget_profile.targetResourceKey) return FALSE;

    DWORD currentTable = *(DWORD *)component;
    if (currentTable != BRIDGE_EIDY_TYPE_TABLE &&
        currentTable != (DWORD)(uintptr_t)bridge_eidy_table_clone) return FALSE;
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!BridgeAnimationRetargetProfileMatches(component, &actualRigKey, &actualBoneCount)) {
        if (bridge_retarget_last_mismatch_key != bridge_retarget_profile.targetResourceKey) {
            Log("animation retarget waiting for player pose layout: model=%08lx runtimeRig=%08lx bones=%lu wanted=%u",
                (unsigned long)bridge_retarget_profile.targetResourceKey,
                (unsigned long)actualRigKey, (unsigned long)actualBoneCount,
                (unsigned)bridge_retarget_profile.targetBoneCount);
            bridge_retarget_last_mismatch_key = bridge_retarget_profile.targetResourceKey;
        }
        return FALSE;
    }

    if (!bridge_eidy_table_clone_ready) {
        BYTE *table = (BYTE *)(uintptr_t)BRIDGE_EIDY_TYPE_TABLE;
        static const BYTE expectedBuilder[BRIDGE_EIDY_BUILD_SIGNATURE_BYTES] =
            {0x55,0x8b,0xec,0x83,0xe4,0xf0,0x81,0xec,0x00,0x03,0x00,0x00};
        BYTE *builder = (BYTE *)(uintptr_t)BRIDGE_EIDY_MATRIX_BUILD;
        if (!BridgeRange(table, 2 * sizeof(DWORD), FALSE) ||
            !BridgeRange(builder, sizeof(expectedBuilder), FALSE) ||
            table[0] != 0x50 || table[1] != 0xe7 || table[2] != 0x61 || table[3] != 0x00 ||
            table[4] != 0x60 || table[5] != 0xb8 || table[6] != 0x61 || table[7] != 0x00 ||
            memcmp(builder, expectedBuilder, sizeof(expectedBuilder)) != 0) {
            Log("animation retarget hook refused: EIDYModel callback signature mismatch");
            return FALSE;
        }
        bridge_eidy_table_clone[0] = *(DWORD *)table;
        bridge_eidy_table_clone[1] = (DWORD)(uintptr_t)BridgeEidyMatrixBuildHook;
        bridge_eidy_table_clone_ready = TRUE;
    }

    if (*(DWORD *)component != (DWORD)(uintptr_t)bridge_eidy_table_clone) {
        DWORD protection;
        if (!VirtualProtect(component, sizeof(DWORD), PAGE_READWRITE, &protection)) return FALSE;
        *(DWORD *)component = (DWORD)(uintptr_t)bridge_eidy_table_clone;
        DWORD ignored;
        VirtualProtect(component, sizeof(DWORD), protection, &ignored);
        FlushInstructionCache(GetCurrentProcess(), component, sizeof(DWORD));
    }
    if (bridge_retarget_actor != *actorPointer || bridge_retarget_last_applied_key != bridge_retarget_profile.targetResourceKey) {
        Log("animation retarget attached to player: actor=%08lx model=%08lx rig=%08lx bones=%lu",
            (unsigned long)*actorPointer, (unsigned long)bridge_retarget_profile.targetResourceKey,
            (unsigned long)actualRigKey, (unsigned long)actualBoneCount);
        bridge_retarget_actor = *actorPointer;
        bridge_retarget_last_applied_key = bridge_retarget_profile.targetResourceKey;
    }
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

static void BridgeAnimationRetargetApplyPose(void *self, BYTE *pose) {
    DWORD actualRigKey = 0, actualBoneCount = 0;
    if (!BridgeAnimationRetargetProfileMatches(self, &actualRigKey, &actualBoneCount)) return;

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
}

static void __fastcall BridgeEidyMatrixBuildHook(void *self, void *edx, uint32_t argument) {
    (void)edx;
    BYTE *pose = NULL;
    SIZE_T poseLength = 0;
    BOOL restorePose = bridge_retarget_profile.active &&
                       BridgeAnimationRetargetPoseBuffer(self, &pose, &poseLength);
    BYTE originalPose[BRIDGE_RETARGET_MAX_BONES * BRIDGE_POSE_STRIDE];
    if (restorePose) {
        memcpy(originalPose, pose, poseLength);
        BridgeAnimationRetargetApplyPose(self, pose);
    }
    bridge_eidy_matrix_build(self, argument);
    if (restorePose) memcpy(pose, originalPose, poseLength);
}
