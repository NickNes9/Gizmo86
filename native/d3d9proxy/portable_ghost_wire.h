#ifndef GIZMO86_PORTABLE_GHOST_WIRE_H
#define GIZMO86_PORTABLE_GHOST_WIRE_H

/* Bounded non-render consumer for the native capture queue. This is a wire
 * serializer, not a game hook, pipe opener, file writer, or live capture toggle.
 * The caller supplies a synchronous all-or-fail sink on its consumer thread. */
#include "portable_ghost_capture.h"

#define BRIDGE_GHOST_WIRE_MAX_PACKET (16u * 1024u)
#define BRIDGE_GHOST_WIRE_HEADER_BYTES 24u
#define BRIDGE_GHOST_WIRE_TICKS_PER_SECOND INT64_C(10000000)
#define BRIDGE_GHOST_WIRE_MAX_FRAME_BODY \
    (108u + BRIDGE_GHOST_MAX_BONES * BRIDGE_GHOST_MATRIX_FLOATS * sizeof(float))

_Static_assert(BRIDGE_GHOST_WIRE_HEADER_BYTES + BRIDGE_GHOST_WIRE_MAX_FRAME_BODY <=
    BRIDGE_GHOST_WIRE_MAX_PACKET, "maximum ghost frame fits one bounded packet");

typedef int (*BridgeGhostWireWriteFn)(void *context, const uint8_t *bytes, unsigned count);

typedef struct BridgeGhostWireSender {
    BridgeGhostWireWriteFn write;
    void *context;
    uint8_t sessionId[16]; /* canonical GUID text order, not Windows GUID memory order */
    uint8_t buildDigest[BRIDGE_GHOST_DIGEST_SIZE];
    uint32_t sentFrames;
    int active;
} BridgeGhostWireSender;

enum {
    BRIDGE_GHOST_WIRE_START = 1,
    BRIDGE_GHOST_WIRE_FRAME = 2,
    BRIDGE_GHOST_WIRE_FINISH = 3,
    BRIDGE_GHOST_WIRE_ABORT = 4,
    BRIDGE_GHOST_WIRE_ABORT_UNSUPPORTED = 0,
    BRIDGE_GHOST_WIRE_ABORT_DISCONTINUITY = 1,
    BRIDGE_GHOST_WIRE_ABORT_OVERFLOW = 2,
    BRIDGE_GHOST_WIRE_ABORT_RUN_LIMIT = 3,
    BRIDGE_GHOST_WIRE_ABORT_TRANSPORT = 4
};

static inline void BridgeGhostWirePut16(uint8_t *out, uint16_t value) {
    out[0] = (uint8_t)value; out[1] = (uint8_t)(value >> 8);
}

static inline void BridgeGhostWirePut32(uint8_t *out, uint32_t value) {
    out[0] = (uint8_t)value; out[1] = (uint8_t)(value >> 8);
    out[2] = (uint8_t)(value >> 16); out[3] = (uint8_t)(value >> 24);
}

static inline void BridgeGhostWirePut64(uint8_t *out, uint64_t value) {
    BridgeGhostWirePut32(out, (uint32_t)value);
    BridgeGhostWirePut32(out + 4, (uint32_t)(value >> 32));
}

static inline void BridgeGhostWirePutFloats(uint8_t *out, const float *values, unsigned count) {
    for (unsigned i = 0; i < count; ++i) {
        uint32_t bits;
        memcpy(&bits, values + i, sizeof(bits));
        BridgeGhostWirePut32(out + i * sizeof(bits), bits);
    }
}

static inline int BridgeGhostWireEmit(BridgeGhostWireSender *sender, uint8_t type,
    const uint8_t *body, unsigned bodyBytes) {
    if (!sender || !sender->active || !sender->write ||
        bodyBytes > BRIDGE_GHOST_WIRE_MAX_PACKET - BRIDGE_GHOST_WIRE_HEADER_BYTES ||
        (bodyBytes && !body)) return 0;
    const unsigned packetBytes = BRIDGE_GHOST_WIRE_HEADER_BYTES + bodyBytes;
    uint8_t packet[BRIDGE_GHOST_WIRE_MAX_PACKET];
    uint8_t prefix[4];
    BridgeGhostWirePut32(prefix, packetBytes);
    BridgeGhostWirePut32(packet, UINT32_C(0x43475A47)); /* GZGC */
    BridgeGhostWirePut16(packet + 4, 1);
    packet[6] = type;
    packet[7] = 0;
    memcpy(packet + 8, sender->sessionId, sizeof(sender->sessionId));
    if (bodyBytes) memcpy(packet + BRIDGE_GHOST_WIRE_HEADER_BYTES, body, bodyBytes);
    if (!sender->write(sender->context, prefix, sizeof(prefix)) ||
        !sender->write(sender->context, packet, packetBytes)) {
        /* Do not append an Abort after a possibly partial packet. EOF without a
         * Finish is intentionally rejected by the managed receiver. */
        sender->active = 0;
        return 0;
    }
    return 1;
}

static inline int BridgeGhostWireSessionIsValid(const uint8_t sessionId[16]) {
    if (!sessionId) return 0;
    uint8_t any = 0;
    for (unsigned i = 0; i < 16; ++i) any |= sessionId[i];
    return any != 0;
}

static inline int BridgeGhostWireSenderBegin(BridgeGhostWireSender *sender,
    const BridgeGhostPoseQueue *queue, const uint8_t sessionId[16],
    BridgeGhostWireWriteFn write, void *context) {
    if (!sender || !queue || !write || !BridgeGhostWireSessionIsValid(sessionId) ||
        BridgeGhostPoseFailure(queue) != BRIDGE_GHOST_ACCEPTED) return 0;
    memset(sender, 0, sizeof(*sender));
    sender->write = write;
    sender->context = context;
    memcpy(sender->sessionId, sessionId, sizeof(sender->sessionId));
    memcpy(sender->buildDigest, queue->buildDigest, sizeof(sender->buildDigest));
    sender->active = 1;
    uint8_t body[48];
    BridgeGhostWirePut64(body, (uint64_t)BRIDGE_GHOST_WIRE_TICKS_PER_SECOND);
    BridgeGhostWirePut64(body + 8, 0); /* capture timestamps already share a relative 100 ns epoch */
    memcpy(body + 16, sender->buildDigest, sizeof(sender->buildDigest));
    return BridgeGhostWireEmit(sender, BRIDGE_GHOST_WIRE_START, body, sizeof(body));
}

static inline int BridgeGhostWireSendFrame(BridgeGhostWireSender *sender,
    const BridgeGhostPoseSample *sample) {
    if (!sender || !sender->active || !sample || sample->sequence != sender->sentFrames + 1u ||
        !sample->boneCount || sample->boneCount > BRIDGE_GHOST_MAX_BONES) return 0;
    uint8_t body[BRIDGE_GHOST_WIRE_MAX_FRAME_BODY];
    unsigned cursor = 0;
    BridgeGhostWirePut32(body + cursor, sample->sequence); cursor += 4;
    BridgeGhostWirePut32(body + cursor, sample->levelCrc); cursor += 4;
    BridgeGhostWirePut32(body + cursor, sample->visitOrdinal); cursor += 4;
    BridgeGhostWirePut64(body + cursor, (uint64_t)sample->visitStartTicks); cursor += 8;
    BridgeGhostWirePut64(body + cursor, (uint64_t)sample->runTicks); cursor += 8;
    BridgeGhostWirePut32(body + cursor, sample->actorCharacterKey); cursor += 4;
    BridgeGhostWirePut32(body + cursor, sample->modelKey); cursor += 4;
    BridgeGhostWirePut32(body + cursor, sample->rigKey); cursor += 4;
    BridgeGhostWirePut32(body + cursor, sample->boneCount); cursor += 4;
    BridgeGhostWirePutFloats(body + cursor, sample->worldRoot, BRIDGE_GHOST_MATRIX_FLOATS);
    cursor += BRIDGE_GHOST_MATRIX_FLOATS * sizeof(float);
    BridgeGhostWirePutFloats(body + cursor, sample->skinPalette,
        sample->boneCount * BRIDGE_GHOST_MATRIX_FLOATS);
    cursor += sample->boneCount * BRIDGE_GHOST_MATRIX_FLOATS * sizeof(float);
    if (!BridgeGhostWireEmit(sender, BRIDGE_GHOST_WIRE_FRAME, body, cursor)) return 0;
    sender->sentFrames++;
    return 1;
}

/* May run periodically on the non-render consumer while the draw producer is active. */
static inline int BridgeGhostWireSenderDrain(BridgeGhostWireSender *sender,
    BridgeGhostPoseQueue *queue) {
    if (!sender || !queue || !sender->active) return 0;
    const int state = BridgeGhostPoseFailure(queue);
    if (state != BRIDGE_GHOST_ACCEPTED && state != BRIDGE_GHOST_FINISHED &&
        state != BRIDGE_GHOST_UNSUPPORTED && state != BRIDGE_GHOST_DISCONTINUITY &&
        state != BRIDGE_GHOST_OVERFLOW && state != BRIDGE_GHOST_RUN_LIMIT &&
        state != BRIDGE_GHOST_TRANSPORT_ABORTED) return 0;
    BridgeGhostPoseSample sample;
    while (BridgeGhostPoseTryRead(queue, &sample))
        if (!BridgeGhostWireSendFrame(sender, &sample)) return 0;
    return sender->active;
}

static inline uint8_t BridgeGhostWireAbortReason(int queueState) {
    switch (queueState) {
        case BRIDGE_GHOST_UNSUPPORTED: return BRIDGE_GHOST_WIRE_ABORT_UNSUPPORTED;
        case BRIDGE_GHOST_DISCONTINUITY: return BRIDGE_GHOST_WIRE_ABORT_DISCONTINUITY;
        case BRIDGE_GHOST_OVERFLOW: return BRIDGE_GHOST_WIRE_ABORT_OVERFLOW;
        case BRIDGE_GHOST_RUN_LIMIT: return BRIDGE_GHOST_WIRE_ABORT_RUN_LIMIT;
        default: return BRIDGE_GHOST_WIRE_ABORT_TRANSPORT;
    }
}

/* A failed queue emits Start + Abort and can never be mistaken for a run. The
 * caller must first stop/join the draw producer and pass producerQuiesced=true. */
static inline int BridgeGhostWireSenderAbort(BridgeGhostWireSender *sender,
    BridgeGhostPoseQueue *queue, int producerQuiesced) {
    if (!sender || !queue || !sender->active || !producerQuiesced) return 0;
    const int state = BridgeGhostPoseFailure(queue);
    if (state != BRIDGE_GHOST_UNSUPPORTED && state != BRIDGE_GHOST_DISCONTINUITY &&
        state != BRIDGE_GHOST_OVERFLOW && state != BRIDGE_GHOST_RUN_LIMIT &&
        state != BRIDGE_GHOST_TRANSPORT_ABORTED) return 0;
    if (!BridgeGhostWireSenderDrain(sender, queue)) return 0;
    const uint8_t reason = BridgeGhostWireAbortReason(state);
    const int sent = BridgeGhostWireEmit(sender, BRIDGE_GHOST_WIRE_ABORT, &reason, 1);
    sender->active = 0;
    return sent;
}

/* Send Finish only after the owner confirms producer quiescence and the exact
 * count/digest match. All accepted frames must have been drained in sequence. */
static inline int BridgeGhostWireSenderFinish(BridgeGhostWireSender *sender,
    BridgeGhostPoseQueue *queue, const BridgeGhostPoseCompletion *completion,
    int producerQuiesced) {
    if (!sender || !queue || !completion || !sender->active || !producerQuiesced ||
        BridgeGhostPoseFailure(queue) != BRIDGE_GHOST_FINISHED) return 0;
    if (!BridgeGhostWireSenderDrain(sender, queue)) return 0;
    const unsigned head = atomic_load_explicit(&queue->head, memory_order_acquire);
    const unsigned tail = atomic_load_explicit(&queue->tail, memory_order_acquire);
    if (head != tail || head != completion->producedFrames ||
        sender->sentFrames != completion->producedFrames ||
        memcmp(sender->buildDigest, completion->buildDigest, sizeof(sender->buildDigest)) ||
        completion->stopTicks <= queue->lastTicks || completion->stopTicks > BRIDGE_GHOST_MAX_RUN_TICKS) {
        const uint8_t reason = BRIDGE_GHOST_WIRE_ABORT_DISCONTINUITY;
        (void)BridgeGhostWireEmit(sender, BRIDGE_GHOST_WIRE_ABORT, &reason, 1);
        sender->active = 0;
        return 0;
    }
    uint8_t body[44];
    BridgeGhostWirePut64(body, (uint64_t)completion->stopTicks);
    BridgeGhostWirePut32(body + 8, completion->producedFrames);
    memcpy(body + 12, completion->buildDigest, sizeof(completion->buildDigest));
    if (!BridgeGhostWireEmit(sender, BRIDGE_GHOST_WIRE_FINISH, body, sizeof(body))) return 0;
    sender->active = 0;
    return 1;
}

#endif
