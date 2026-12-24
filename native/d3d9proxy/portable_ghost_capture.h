#ifndef GIZMO86_PORTABLE_GHOST_CAPTURE_H
#define GIZMO86_PORTABLE_GHOST_CAPTURE_H

/* Capture-side staging only. This is not a file representation and never reads
 * an imported recording. Exactly one draw producer and one non-render consumer. */
#include <math.h>
#include <stddef.h>
#include <stdatomic.h>
#include <stdint.h>
#include <string.h>

#define BRIDGE_GHOST_DIGEST_SIZE 32u
#define BRIDGE_GHOST_MATRIX_FLOATS 16u
#define BRIDGE_GHOST_MAX_BONES 128u
#define BRIDGE_GHOST_QUEUE_CAPACITY 32u
#define BRIDGE_GHOST_MAX_VISITS 8192u
#define BRIDGE_GHOST_MAX_FRAMES 250000u
#define BRIDGE_GHOST_MAX_BYTES (256u * 1024u * 1024u)
#define BRIDGE_GHOST_MAX_RUN_TICKS INT64_C(864000000000)

_Static_assert(sizeof(float) == 4, "portable ghost float size");
_Static_assert(ATOMIC_INT_LOCK_FREE == 2, "draw-path queue counters must be lock-free");

enum {
    BRIDGE_GHOST_PROOF_PLAYER_DRAW = 1u << 0,
    BRIDGE_GHOST_PROOF_MODEL = 1u << 1,
    BRIDGE_GHOST_PROOF_RIG = 1u << 2,
    BRIDGE_GHOST_PROOF_WORLD_ROOT = 1u << 3,
    BRIDGE_GHOST_PROOF_VISIT_CLOCK = 1u << 4,
    BRIDGE_GHOST_PROOF_ALL = (1u << 5) - 1u
};

typedef enum BridgeGhostPoseResult {
    BRIDGE_GHOST_DISABLED = 0,
    BRIDGE_GHOST_ACCEPTED,
    BRIDGE_GHOST_DUPLICATE,
    BRIDGE_GHOST_UNSUPPORTED,
    BRIDGE_GHOST_DISCONTINUITY,
    BRIDGE_GHOST_OVERFLOW,
    BRIDGE_GHOST_RUN_LIMIT,
    BRIDGE_GHOST_FINISHED,
    BRIDGE_GHOST_TRANSPORT_ABORTED
} BridgeGhostPoseResult;

/* Pointers here are process-local borrows from the proven draw call. They are
 * never retained nor copied into the sample, nor read unless proof is complete. */
typedef struct BridgeGhostFinalDraw {
    int64_t runTicks; /* session-relative, 100 ns */
    int64_t visitStartTicks; /* naturally observed arrival, same epoch */
    uint32_t engineFrame, levelCrc, visitOrdinal;
    uint32_t actorCharacterKey, finalModelKey;
    uint32_t componentRigKey, componentBoneCount;
    uint32_t effectiveRigKey, effectiveBoneCount;
    uint32_t finalBoneCount, verified;
    int poseWasRetargeted;
    const float *worldRoot;
    const float *skinPalette;
} BridgeGhostFinalDraw;

typedef struct BridgeGhostPoseSample {
    int64_t runTicks, visitStartTicks;
    uint32_t sequence, levelCrc, visitOrdinal;
    uint32_t actorCharacterKey, modelKey, rigKey, boneCount;
    float worldRoot[BRIDGE_GHOST_MATRIX_FLOATS];
    float skinPalette[BRIDGE_GHOST_MAX_BONES * BRIDGE_GHOST_MATRIX_FLOATS];
} BridgeGhostPoseSample;

typedef struct BridgeGhostPoseCompletion {
    int64_t stopTicks;
    uint32_t producedFrames;
    uint8_t buildDigest[BRIDGE_GHOST_DIGEST_SIZE];
} BridgeGhostPoseCompletion;

typedef struct BridgeGhostPoseQueue {
    _Atomic unsigned head, tail;
    _Atomic int state;
    uint8_t buildDigest[BRIDGE_GHOST_DIGEST_SIZE];
    unsigned wireBytes; /* includes only accepted frames; bounds eventual GZGP */
    int64_t lastTicks, lastVisitStart;
    uint32_t lastEngineFrame, lastVisit, lastLevel;
    BridgeGhostPoseSample samples[BRIDGE_GHOST_QUEUE_CAPACITY];
} BridgeGhostPoseQueue;

/* A trusted non-render owner may re-use the queue only when both sides have
 * quiesced. The exact digest check complements the executable/call-site check;
 * it does not replace it. No game/network/file path is accepted here. */
static inline int BridgeGhostPoseBegin(BridgeGhostPoseQueue *queue, int exactBuildVerified,
    const uint8_t expectedDigest[BRIDGE_GHOST_DIGEST_SIZE],
    const uint8_t actualDigest[BRIDGE_GHOST_DIGEST_SIZE]) {
    atomic_init(&queue->head, 0);
    atomic_init(&queue->tail, 0);
    atomic_init(&queue->state, BRIDGE_GHOST_DISABLED);
    memset(queue->buildDigest, 0, sizeof(queue->buildDigest));
    queue->wireBytes = 44u; /* GZGP v1 fixed file header */
    queue->lastTicks = queue->lastVisitStart = -1;
    queue->lastEngineFrame = queue->lastVisit = queue->lastLevel = 0;
    if (!exactBuildVerified || !expectedDigest || !actualDigest ||
        memcmp(expectedDigest, actualDigest, BRIDGE_GHOST_DIGEST_SIZE)) return 0;
    unsigned nonzero = 0;
    for (unsigned i = 0; i < BRIDGE_GHOST_DIGEST_SIZE; i++) nonzero |= actualDigest[i];
    if (!nonzero) return 0;
    memcpy(queue->buildDigest, actualDigest, BRIDGE_GHOST_DIGEST_SIZE);
    atomic_store_explicit(&queue->state, BRIDGE_GHOST_ACCEPTED, memory_order_release);
    return 1;
}

static inline BridgeGhostPoseResult BridgeGhostPoseFailure(const BridgeGhostPoseQueue *queue) {
    return (BridgeGhostPoseResult)atomic_load_explicit(&queue->state, memory_order_acquire);
}

static inline BridgeGhostPoseResult BridgeGhostPoseAbort(BridgeGhostPoseQueue *queue,
    BridgeGhostPoseResult error) {
    atomic_store_explicit(&queue->state, error, memory_order_release);
    return error;
}

static inline int BridgeGhostMatricesAreFinite(const float *components, unsigned count) {
    for (unsigned i = 0; i < count; i++)
        if (!isfinite(components[i])) return 0;
    return 1;
}

static inline BridgeGhostPoseResult BridgeGhostPosePublish(BridgeGhostPoseQueue *queue,
    const BridgeGhostFinalDraw *draw) {
    BridgeGhostPoseResult state = BridgeGhostPoseFailure(queue);
    if (state != BRIDGE_GHOST_ACCEPTED) return state;
    if (!draw || draw->verified != BRIDGE_GHOST_PROOF_ALL || !draw->worldRoot ||
        !draw->skinPalette || !draw->actorCharacterKey ||
        draw->actorCharacterKey != draw->finalModelKey || !draw->finalBoneCount ||
        draw->finalBoneCount > BRIDGE_GHOST_MAX_BONES)
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_UNSUPPORTED);

    const uint32_t rig = draw->poseWasRetargeted ? draw->effectiveRigKey : draw->componentRigKey;
    const uint32_t rigBones = draw->poseWasRetargeted ? draw->effectiveBoneCount : draw->componentBoneCount;
    if (!rig || rigBones != draw->finalBoneCount)
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_UNSUPPORTED);

    const unsigned head = atomic_load_explicit(&queue->head, memory_order_relaxed);
    if (!draw->levelCrc || !draw->visitOrdinal ||
        draw->visitStartTicks < 0 || draw->visitStartTicks > draw->runTicks ||
        draw->visitOrdinal < queue->lastVisit || draw->visitOrdinal > queue->lastVisit + 1u ||
        (draw->visitOrdinal == queue->lastVisit &&
            (draw->levelCrc != queue->lastLevel || draw->visitStartTicks != queue->lastVisitStart)) ||
        (draw->visitOrdinal != queue->lastVisit &&
            (draw->visitStartTicks < queue->lastTicks || draw->visitStartTicks <= queue->lastVisitStart)))
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_DISCONTINUITY);
    if (head && draw->visitOrdinal == queue->lastVisit && draw->engineFrame == queue->lastEngineFrame)
        return BRIDGE_GHOST_DUPLICATE;
    if (draw->runTicks <= queue->lastTicks)
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_DISCONTINUITY);

    const unsigned components = rigBones * BRIDGE_GHOST_MATRIX_FLOATS;
    const unsigned nextBytes = queue->wireBytes + (queue->lastVisit != draw->visitOrdinal ? 28u : 0u) +
        88u + components * sizeof(float); /* v1 visit and frame headers + matrix palette */
    /* Leave at least one tick for the exclusive, bounded clean stop. */
    if (draw->runTicks >= BRIDGE_GHOST_MAX_RUN_TICKS || head >= BRIDGE_GHOST_MAX_FRAMES ||
        draw->visitOrdinal > BRIDGE_GHOST_MAX_VISITS || nextBytes > BRIDGE_GHOST_MAX_BYTES)
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_RUN_LIMIT);

    const unsigned tail = atomic_load_explicit(&queue->tail, memory_order_acquire);
    if (head - tail >= BRIDGE_GHOST_QUEUE_CAPACITY)
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_OVERFLOW);

    if (!BridgeGhostMatricesAreFinite(draw->worldRoot, BRIDGE_GHOST_MATRIX_FLOATS) ||
        !BridgeGhostMatricesAreFinite(draw->skinPalette, components))
        return BridgeGhostPoseAbort(queue, BRIDGE_GHOST_UNSUPPORTED);

    BridgeGhostPoseSample *slot = &queue->samples[head % BRIDGE_GHOST_QUEUE_CAPACITY];
    slot->runTicks = draw->runTicks;
    slot->visitStartTicks = draw->visitStartTicks;
    slot->sequence = head + 1u;
    slot->levelCrc = draw->levelCrc;
    slot->visitOrdinal = draw->visitOrdinal;
    slot->actorCharacterKey = draw->actorCharacterKey;
    slot->modelKey = draw->finalModelKey;
    slot->rigKey = rig;
    slot->boneCount = rigBones;
    memcpy(slot->worldRoot, draw->worldRoot, sizeof(slot->worldRoot));
    memcpy(slot->skinPalette, draw->skinPalette, components * sizeof(float));
    queue->lastTicks = draw->runTicks;
    queue->lastVisitStart = draw->visitStartTicks;
    queue->lastEngineFrame = draw->engineFrame;
    queue->lastVisit = draw->visitOrdinal;
    queue->lastLevel = draw->levelCrc;
    queue->wireBytes = nextBytes;
    atomic_store_explicit(&queue->head, head + 1u, memory_order_release);
    return BRIDGE_GHOST_ACCEPTED;
}

static inline int BridgeGhostPoseTryRead(BridgeGhostPoseQueue *queue, BridgeGhostPoseSample *sample) {
    const unsigned tail = atomic_load_explicit(&queue->tail, memory_order_relaxed);
    if (!sample || tail == atomic_load_explicit(&queue->head, memory_order_acquire))
        return 0;
    const BridgeGhostPoseSample *slot = &queue->samples[tail % BRIDGE_GHOST_QUEUE_CAPACITY];
    /* Copy only the matrices this frame owns. The consumer must serialize named
     * fields and exactly boneCount matrices, never this C struct or unused slots. */
    memcpy(sample, slot, offsetof(BridgeGhostPoseSample, skinPalette) +
        slot->boneCount * BRIDGE_GHOST_MATRIX_FLOATS * sizeof(float));
    atomic_store_explicit(&queue->tail, tail + 1u, memory_order_release);
    return 1;
}

/* Trusted producer owner only, after draw publication is quiescent. A clean
 * terminal record authorizes assembly only when all named sample records were
 * drained and their sequence matches producedFrames. A failure never completes. */
static inline int BridgeGhostPoseFinish(BridgeGhostPoseQueue *queue, int64_t stopTicks,
    BridgeGhostPoseCompletion *completion) {
    if (!completion || BridgeGhostPoseFailure(queue) != BRIDGE_GHOST_ACCEPTED) return 0;
    const unsigned head = atomic_load_explicit(&queue->head, memory_order_acquire);
    if (!head || stopTicks <= queue->lastTicks || stopTicks > BRIDGE_GHOST_MAX_RUN_TICKS) {
        BridgeGhostPoseAbort(queue, BRIDGE_GHOST_DISCONTINUITY);
        return 0;
    }
    completion->stopTicks = stopTicks;
    completion->producedFrames = head;
    memcpy(completion->buildDigest, queue->buildDigest, sizeof(completion->buildDigest));
    atomic_store_explicit(&queue->state, BRIDGE_GHOST_FINISHED, memory_order_release);
    return 1;
}

#endif
