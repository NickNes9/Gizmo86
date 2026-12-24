#include <assert.h>
#include <math.h>
#include <stdio.h>
#include <windows.h>
#include "../portable_ghost_capture.h"
#include "../portable_ghost_wire.h"
#include "../portable_ghost_pipe_worker.h"

static BridgeGhostPoseQueue queue;
static BridgeGhostPoseSample sample;
static uint8_t digest[BRIDGE_GHOST_DIGEST_SIZE] = { 1 };
static uint8_t mismatch[BRIDGE_GHOST_DIGEST_SIZE] = { 2 };
static uint8_t zero[BRIDGE_GHOST_DIGEST_SIZE];
static float root[BRIDGE_GHOST_MATRIX_FLOATS] = {
    1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 8, 9, 10, 1
};
static float palette[BRIDGE_GHOST_MAX_BONES * BRIDGE_GHOST_MATRIX_FLOATS];
static uint8_t wireBytes[1024u * 1024u];
static unsigned wireLength;

static void ghost_pipe_fixture_request_stop(void *opaque);

static int collect_wire(void *context, const uint8_t *bytes, unsigned count) {
    (void)context;
    if (!bytes || count > sizeof(wireBytes) - wireLength) return 0;
    memcpy(wireBytes + wireLength, bytes, count);
    wireLength += count;
    return 1;
}

static int write_wire_file(void *context, const uint8_t *bytes, unsigned count) {
    return fwrite(bytes, 1, count, (FILE *)context) == count;
}

/* Only fixture-owned stand-ins are readable here; test the actual adapter
 * without a game image, process memory, installed helper, or real hooks. */
#define BRIDGE_LIVE_GHOST_MATRIX_BYTES 64u
static DWORD modelResource[4] = { 0x8A5B4Cu, 0, 0, 52 };
static DWORD componentRigResource[4];
static DWORD effectiveRigResource[4];
static DWORD bridge_stclair_render_rig;
static struct { DWORD renderRigKey, targetBoneCount; } bridge_retarget_profile = { 97, 3 };
static BOOL BridgeRange(const void *p, SIZE_T count, BOOL write) {
    return !write && ((p == modelResource && count <= sizeof(modelResource)) ||
        (p == palette && count <= sizeof(palette)));
}
static DWORD BridgeLiveGhostReadLevelCrc(BYTE *base, DWORD actor) {
    return !base && actor == 1u ? 8u : 0;
}
static BOOL BridgeAnimationRetargetIsRig(DWORD address, DWORD key, DWORD bones) {
    return (address == (DWORD)(uintptr_t)effectiveRigResource && key == 97 && bones == 3) ||
        (address == (DWORD)(uintptr_t)componentRigResource && key == 90 && bones == 2);
}
#include "../portable_ghost_draw_preflight.h"

static BridgeGhostFinalDraw draw(void) {
    return (BridgeGhostFinalDraw){
        .runTicks = 400,
        .visitStartTicks = 100,
        .engineFrame = 1,
        .levelCrc = 8,
        .visitOrdinal = 1,
        .actorCharacterKey = 20,
        .finalModelKey = 20,
        .componentRigKey = 25,
        .componentBoneCount = 2,
        .finalBoneCount = 2,
        .verified = BRIDGE_GHOST_PROOF_ALL,
        .worldRoot = root,
        .skinPalette = palette
    };
}

static void begin(void) {
    assert(BridgeGhostPoseBegin(&queue, 1, digest, digest));
}

static void verified_build_and_root_gates(void) {
    BridgeGhostFinalDraw input = draw();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_DISABLED);
    assert(!BridgeGhostPoseBegin(&queue, 0, digest, digest));
    assert(!BridgeGhostPoseBegin(&queue, 1, digest, mismatch));
    assert(!BridgeGhostPoseBegin(&queue, 1, zero, zero));
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_DISABLED);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
    begin();
    input.verified &= ~BRIDGE_GHOST_PROOF_WORLD_ROOT;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_UNSUPPORTED);
    assert(BridgeGhostPoseFailure(&queue) == BRIDGE_GHOST_UNSUPPORTED);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
}

static void final_rig_and_root_are_copied(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    input.poseWasRetargeted = 1;
    input.effectiveRigKey = 77;
    input.effectiveBoneCount = 3;
    input.finalBoneCount = 3;
    palette[(3 * BRIDGE_GHOST_MATRIX_FLOATS) - 1] = 4.5f;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    root[12] = 123.0f;
    palette[(3 * BRIDGE_GHOST_MATRIX_FLOATS) - 1] = 0;
    assert(BridgeGhostPoseTryRead(&queue, &sample));
    assert(sample.sequence == 1 && sample.runTicks == 400 && sample.visitOrdinal == 1);
    assert(sample.actorCharacterKey == 20 && sample.modelKey == 20);
    assert(sample.rigKey == 77 && sample.boneCount == 3);
    assert(sample.worldRoot[12] == 8.0f && sample.skinPalette[47] == 4.5f);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
    root[12] = 8.0f;
}

static void rejects_mismatched_final_model_rig_and_float_payload(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    input.finalModelKey++;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_UNSUPPORTED);
    begin();
    input = draw();
    input.poseWasRetargeted = 1;
    input.effectiveRigKey = 77;
    input.effectiveBoneCount = 3;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_UNSUPPORTED);
    begin();
    input = draw();
    palette[2] = NAN;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_UNSUPPORTED);
    palette[2] = 0;
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
}

static void character_swaps_repeated_visits_and_same_frame_draws(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_DUPLICATE);
    input.engineFrame++;
    input.runTicks++;
    input.actorCharacterKey = input.finalModelKey = 900;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    input.visitOrdinal++;
    input.runTicks++;
    input.visitStartTicks = input.runTicks - 1;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == 1);
    assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == 2);
    assert(sample.visitOrdinal == 1 && sample.actorCharacterKey == 900);
    assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == 3);
    assert(sample.visitOrdinal == 2 && sample.levelCrc == 8 && sample.visitStartTicks == 401);
    input.levelCrc++;
    input.engineFrame++;
    input.runTicks++;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_DISCONTINUITY);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
}

static void saturation_does_not_overwrite_or_resume_silently(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    for (unsigned i = 0; i < BRIDGE_GHOST_QUEUE_CAPACITY; i++) {
        assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
        input.engineFrame++;
        input.runTicks++;
    }
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_OVERFLOW);
    assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == 1);
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_OVERFLOW);
    for (unsigned i = 2; i <= BRIDGE_GHOST_QUEUE_CAPACITY; i++)
        assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == i);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
    assert(BridgeGhostPoseFailure(&queue) == BRIDGE_GHOST_OVERFLOW);
    BridgeGhostPoseCompletion completion;
    assert(!BridgeGhostPoseFinish(&queue, input.runTicks + 1, &completion));
}

static void completion_requires_clean_quiesced_run_and_true_stop_time(void) {
    BridgeGhostFinalDraw input = draw();
    BridgeGhostPoseCompletion completion;
    begin();
    assert(!BridgeGhostPoseFinish(&queue, 1000, &completion)); /* no frames */
    begin();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    assert(!BridgeGhostPoseFinish(&queue, input.runTicks, &completion));
    assert(!BridgeGhostPoseFinish(&queue, input.runTicks + 1, &completion));
    begin();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    assert(BridgeGhostPoseFinish(&queue, input.runTicks + 1, &completion));
    assert(completion.stopTicks == 401 && completion.producedFrames == 1);
    assert(memcmp(completion.buildDigest, digest, sizeof(digest)) == 0);
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_FINISHED);
    assert(BridgeGhostPoseTryRead(&queue, &sample) && sample.sequence == 1);
    assert(!BridgeGhostPoseFinish(&queue, input.runTicks + 2, &completion)); /* exactly once */
}

static void no_pose_without_positive_stop_budget_or_valid_visit_timing(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    input.runTicks = BRIDGE_GHOST_MAX_RUN_TICKS;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_RUN_LIMIT);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));

    begin();
    input = draw();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    input.engineFrame++;
    input.runTicks++;
    input.visitStartTicks++;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_DISCONTINUITY);
}

static void wire_fixture_queue_add_frame(BridgeGhostPoseQueue *captureQueue,
    uint32_t frameNumber, uint32_t level, uint32_t visit, int64_t visitStart,
    int64_t runTicks) {
    BridgeGhostFinalDraw input = draw();
    input.engineFrame = frameNumber;
    input.levelCrc = level;
    input.visitOrdinal = visit;
    input.visitStartTicks = visitStart;
    input.runTicks = runTicks;
    input.actorCharacterKey = input.finalModelKey = 12; /* Nicole, deliberately not Harry */
    input.componentRigKey = input.effectiveRigKey = 22;
    input.componentBoneCount = input.effectiveBoneCount = input.finalBoneCount = 2;
    input.skinPalette = palette;
    assert(BridgeGhostPosePublish(captureQueue, &input) == BRIDGE_GHOST_ACCEPTED);
}

static const uint8_t wireSession[16] = {
    0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07,
    0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F
};

static void verify_wire_packets(unsigned expectedFrames, int expectedFinish, int expectedAbort) {
    unsigned cursor = 0, packetIndex = 0, seenFrames = 0;
    while (cursor < wireLength) {
        assert(wireLength - cursor >= 4);
        uint32_t packetBytes = (uint32_t)wireBytes[cursor] |
            ((uint32_t)wireBytes[cursor + 1] << 8) |
            ((uint32_t)wireBytes[cursor + 2] << 16) |
            ((uint32_t)wireBytes[cursor + 3] << 24);
        cursor += 4;
        assert(packetBytes >= BRIDGE_GHOST_WIRE_HEADER_BYTES);
        assert(packetBytes <= BRIDGE_GHOST_WIRE_MAX_PACKET);
        assert(packetBytes <= wireLength - cursor);
        const uint8_t *packet = wireBytes + cursor;
        assert(packet[0] == 'G' && packet[1] == 'Z' && packet[2] == 'G' && packet[3] == 'C');
        assert(packet[4] == 1 && packet[5] == 0 && packet[7] == 0);
        assert(memcmp(packet + 8, wireSession, sizeof(wireSession)) == 0);
        const uint8_t type = packet[6];
        if (packetIndex == 0) assert(type == BRIDGE_GHOST_WIRE_START);
        else if (type == BRIDGE_GHOST_WIRE_FRAME) {
            const uint8_t *body = packet + BRIDGE_GHOST_WIRE_HEADER_BYTES;
            const uint32_t sequence = (uint32_t)body[0] | ((uint32_t)body[1] << 8) |
                ((uint32_t)body[2] << 16) | ((uint32_t)body[3] << 24);
            assert(sequence == seenFrames + 1);
            assert(packetBytes == BRIDGE_GHOST_WIRE_HEADER_BYTES + 108 + 2 * 64);
            seenFrames++;
        } else if (type == BRIDGE_GHOST_WIRE_FINISH) assert(expectedFinish);
        else if (type == BRIDGE_GHOST_WIRE_ABORT) assert(expectedAbort);
        else assert(0 && "unsupported native ghost wire packet");
        cursor += packetBytes;
        packetIndex++;
    }
    assert(cursor == wireLength);
    assert(seenFrames == expectedFrames);
    assert(packetIndex == 1 + expectedFrames + (expectedFinish ? 1 : 0) + (expectedAbort ? 1 : 0));
}

static void bounded_wire_sender_drains_and_finishes_in_sequence(void) {
    BridgeGhostPoseQueue captureQueue;
    BridgeGhostPoseCompletion completion;
    BridgeGhostWireSender sender;
    uint8_t wireDigest[BRIDGE_GHOST_DIGEST_SIZE];
    memset(wireDigest, 0xA5, sizeof(wireDigest));
    wireLength = 0;
    assert(BridgeGhostPoseBegin(&captureQueue, 1, wireDigest, wireDigest));
    assert(BridgeGhostWireSenderBegin(&sender, &captureQueue, wireSession, collect_wire, NULL));

    wire_fixture_queue_add_frame(&captureQueue, 1, 0xAA, 1, 10, 100);
    assert(BridgeGhostWireSenderDrain(&sender, &captureQueue));
    wire_fixture_queue_add_frame(&captureQueue, 2, 0xBB, 2, 150, 200);
    assert(BridgeGhostWireSenderDrain(&sender, &captureQueue));
    wire_fixture_queue_add_frame(&captureQueue, 3, 0xAA, 3, 250, 300);
    assert(BridgeGhostPoseFinish(&captureQueue, 400, &completion));
    assert(BridgeGhostWireSenderFinish(&sender, &captureQueue, &completion, 1));
    assert(!sender.active && atomic_load(&captureQueue.tail) == atomic_load(&captureQueue.head));
    verify_wire_packets(3, 1, 0);
}

static void failed_native_capture_is_sent_as_abort_without_finish(void) {
    BridgeGhostWireSender sender;
    wireLength = 0;
    begin();
    assert(BridgeGhostWireSenderBegin(&sender, &queue, wireSession, collect_wire, NULL));
    wire_fixture_queue_add_frame(&queue, 1, 0xAA, 1, 10, 100);
    assert(BridgeGhostWireSenderDrain(&sender, &queue));
    BridgeGhostPoseAbort(&queue, BRIDGE_GHOST_OVERFLOW);
    assert(BridgeGhostWireSenderAbort(&sender, &queue, 1));
    assert(!sender.active);
    verify_wire_packets(1, 0, 1);

    /* Abort cannot certify a run and must map to the managed QueueOverflow value. */
    unsigned abortOffset = wireLength - (4 + BRIDGE_GHOST_WIRE_HEADER_BYTES + 1);
    assert(wireBytes[abortOffset + 4 + BRIDGE_GHOST_WIRE_HEADER_BYTES] ==
        BRIDGE_GHOST_WIRE_ABORT_OVERFLOW);
}

static void pipe_endpoint_requires_one_explicit_session_and_rejects_render_thread_wait(void) {
    const char *session = "00112233445566778899aabbccddeeff";
    uint8_t sessionId[16];
    WCHAR path[BRIDGE_GHOST_PIPE_NAME_CAPACITY];
    assert(BridgeGhostPipeSelectSessionEndpoint(session, sessionId, path));
    assert(wcscmp(path, L"\\\\.\\pipe\\gizmo86-ghost-00112233445566778899aabbccddeeff") == 0);
    for (unsigned i = 0; i < 16; ++i)
        assert(sessionId[i] == (uint8_t)(i * 0x11u));
    assert(!BridgeGhostPipeSelectSessionEndpoint(NULL, sessionId, path));
    assert(!BridgeGhostPipeSelectSessionEndpoint("00000000000000000000000000000000", sessionId, path));
    assert(!BridgeGhostPipeSelectSessionEndpoint("00112233445566778899aabbccddeefg", sessionId, path));
    assert(!BridgeGhostPipeSelectSessionEndpoint(session, NULL, path));

    begin();
    BridgeGhostPipeWorker worker;
    memset(&worker, 0xCD, sizeof(worker));
    BridgeGhostPipeWorker unchanged;
    memcpy(&unchanged, &worker, sizeof(worker));
    assert(!BridgeGhostPipeWorkerStart(&worker, &queue, session, GetCurrentProcessId(),
        GetCurrentThreadId(), 1000, 1000, 1000, ghost_pipe_fixture_request_stop, NULL));
    assert(memcmp(&worker, &unchanged, sizeof(worker)) == 0);
}

static void a_previously_drained_queue_cannot_emit_a_truncated_success(void) {
    BridgeGhostPoseCompletion completion;
    BridgeGhostWireSender sender;
    uint8_t wireDigest[BRIDGE_GHOST_DIGEST_SIZE];
    memset(wireDigest, 0xA5, sizeof(wireDigest));
    wireLength = 0;
    assert(BridgeGhostPoseBegin(&queue, 1, wireDigest, wireDigest));
    assert(BridgeGhostWireSenderBegin(&sender, &queue, wireSession, collect_wire, NULL));
    wire_fixture_queue_add_frame(&queue, 1, 0xAA, 1, 10, 100);
    assert(BridgeGhostPoseTryRead(&queue, &sample)); /* wrong consumer consumed sequence 1 */
    assert(BridgeGhostPoseFinish(&queue, 200, &completion));
    assert(!BridgeGhostWireSenderFinish(&sender, &queue, &completion, 1));
    verify_wire_packets(0, 0, 1); /* The lost sequence is an explicit abort, never a partial success. */
}

static void emit_wire_fixture(const char *path) {
    BridgeGhostPoseQueue captureQueue;
    BridgeGhostPoseCompletion completion;
    BridgeGhostWireSender sender;
    uint8_t wireDigest[BRIDGE_GHOST_DIGEST_SIZE];
    memset(wireDigest, 0xA5, sizeof(wireDigest));
    FILE *file = fopen(path, "wb");
    assert(file);
    assert(BridgeGhostPoseBegin(&captureQueue, 1, wireDigest, wireDigest));
    assert(BridgeGhostWireSenderBegin(&sender, &captureQueue, wireSession, write_wire_file, file));
    wire_fixture_queue_add_frame(&captureQueue, 1, 0xAA, 1, 10, 100);
    assert(BridgeGhostWireSenderDrain(&sender, &captureQueue));
    wire_fixture_queue_add_frame(&captureQueue, 2, 0xBB, 2, 150, 200);
    assert(BridgeGhostWireSenderDrain(&sender, &captureQueue));
    wire_fixture_queue_add_frame(&captureQueue, 3, 0xAA, 3, 250, 300);
    assert(BridgeGhostPoseFinish(&captureQueue, 400, &completion));
    assert(BridgeGhostWireSenderFinish(&sender, &captureQueue, &completion, 1));
    assert(fclose(file) == 0);
}

typedef struct GhostPipeFixtureProducer {
    BridgeGhostPipeWorker *worker;
    BridgeGhostPoseQueue *queue;
    HANDLE stopEvent;
    int cancelMode;
} GhostPipeFixtureProducer;

static void ghost_pipe_fixture_request_stop(void *opaque) {
    GhostPipeFixtureProducer *producer = (GhostPipeFixtureProducer *)opaque;
    if (producer && producer->stopEvent) SetEvent(producer->stopEvent);
}

static DWORD WINAPI ghost_pipe_fixture_producer(void *opaque) {
    GhostPipeFixtureProducer *producer = (GhostPipeFixtureProducer *)opaque;
    HANDLE waits[2] = { producer->worker->connectedEvent, producer->stopEvent };
    DWORD ready = WaitForMultipleObjects(2, waits, FALSE, 10000);
    if (ready == WAIT_OBJECT_0 && producer->cancelMode) {
        if (WaitForSingleObject(producer->stopEvent, 10000) == WAIT_OBJECT_0)
            SetEvent(producer->worker->producerQuiescedEvent);
        return 0;
    }
    if (ready != WAIT_OBJECT_0) {
        if (ready == WAIT_OBJECT_0 + 1) SetEvent(producer->worker->producerQuiescedEvent);
        return 1;
    }
    wire_fixture_queue_add_frame(producer->queue, 1, 0xAA, 1, 0, 10);
    wire_fixture_queue_add_frame(producer->queue, 2, 0xBB, 2, 15, 20);
    wire_fixture_queue_add_frame(producer->queue, 3, 0xAA, 3, 25, 30);
    return 0;
}

static int send_pipe_fixture(const char *sessionN, const char *serverPidText, int cancelMode) {
    char *end = NULL;
    unsigned long parsedPid = strtoul(serverPidText, &end, 10);
    if (!end || *end || !parsedPid || parsedPid > UINT32_MAX) return 20;
    uint8_t wireDigest[BRIDGE_GHOST_DIGEST_SIZE];
    memset(wireDigest, 0xA5, sizeof(wireDigest));
    BridgeGhostPoseQueue captureQueue;
    BridgeGhostPipeWorker worker;
    if (!BridgeGhostPoseBegin(&captureQueue, 1, wireDigest, wireDigest)) return 21;

    GhostPipeFixtureProducer producer = {
        &worker, &captureQueue, CreateEventW(NULL, TRUE, FALSE, NULL), cancelMode
    };
    if (!producer.stopEvent) return 22;
    DWORD producerThreadId = 0;
    HANDLE producerThread = CreateThread(NULL, 0, ghost_pipe_fixture_producer,
        &producer, CREATE_SUSPENDED, &producerThreadId);
    if (!producerThread) { CloseHandle(producer.stopEvent); return 23; }
    if (!BridgeGhostPipeWorkerStart(&worker, &captureQueue, sessionN, (DWORD)parsedPid,
            producerThreadId, 5000, 1000, 1500, ghost_pipe_fixture_request_stop, &producer)) {
        ResumeThread(producerThread);
        SetEvent(producer.stopEvent);
        WaitForSingleObject(producerThread, 2000);
        CloseHandle(producerThread);
        CloseHandle(producer.stopEvent);
        return 24;
    }
    ResumeThread(producerThread);

    if (BridgeGhostPipeWorkerWaitConnected(&worker, 8000)) {
        if (cancelMode) {
            BridgeGhostPipeWorkerCancel(&worker);
            if (WaitForSingleObject(producerThread, 8000) == WAIT_OBJECT_0) {
                BridgeGhostPipeWorkerStatus status = BRIDGE_GHOST_PIPE_IDLE;
                if (BridgeGhostPipeWorkerWait(&worker, 8000, &status) &&
                    status == BRIDGE_GHOST_PIPE_CANCELLED &&
                    BridgeGhostPipeWorkerProducerIsQuiesced(&worker)) {
                    BridgeGhostPipeWorkerClose(&worker, 1000);
                    CloseHandle(producerThread);
                    CloseHandle(producer.stopEvent);
                    return 0;
                }
            }
        } else if (WaitForSingleObject(producerThread, 8000) == WAIT_OBJECT_0 &&
            BridgeGhostPipeWorkerMarkProducerQuiesced(&worker) &&
            BridgeGhostPipeWorkerFinish(&worker, 40)) {
            BridgeGhostPipeWorkerStatus status = BRIDGE_GHOST_PIPE_IDLE;
            if (BridgeGhostPipeWorkerWait(&worker, 8000, &status) &&
                status == BRIDGE_GHOST_PIPE_COMPLETE) {
                BridgeGhostPipeWorkerClose(&worker, 1000);
                CloseHandle(producerThread);
                CloseHandle(producer.stopEvent);
                return 0;
            }
        }
        BridgeGhostPipeWorkerCancel(&worker);
    }

    WaitForSingleObject(producerThread, 10000);
    if (!BridgeGhostPipeWorkerProducerIsQuiesced(&worker))
        BridgeGhostPipeWorkerMarkProducerQuiesced(&worker);
    BridgeGhostPipeWorkerStatus failedStatus = BRIDGE_GHOST_PIPE_IDLE;
    BridgeGhostPipeWorkerWait(&worker, 8000, &failedStatus);
    DWORD connectError = worker.connectError;
    fprintf(stderr, "native-pipe-status=%d connect-error=%lu\n", (int)failedStatus,
        (unsigned long)connectError);
    if (!BridgeGhostPipeWorkerClose(&worker, 1000)) return 27;
    CloseHandle(producerThread);
    CloseHandle(producer.stopEvent);
    return connectError == ERROR_ACCESS_DENIED ? 25 : 26;
}

static void i686_final_draw_adapter_requires_local_current_root_and_uses_final_rig(void) {
    begin();
    assert(!BridgeGhostNativeCaptureReady());
    bridge_stclair_render_rig = (DWORD)(uintptr_t)effectiveRigResource;
    BridgeGhostNativeCapture context = {
        .queue = &queue,
        .producerThreadId = GetCurrentThreadId(),
        .worldFrame = { .engineFrame = 10, .levelCrc = 8, .visitOrdinal = 1,
            .runTicks = 500, .visitStartTicks = 200 }
    };
    memcpy(context.worldFrame.worldRoot, root, sizeof(root));
    bridge_ghost_native_capture = &context;
    assert(BridgeGhostNativeCaptureReady());
    DWORD model = (DWORD)(uintptr_t)modelResource;
    DWORD component = (DWORD)(uintptr_t)componentRigResource;
    BridgeGhostNativeObserveFinalDraw(NULL, 1, model, 52, component, 90, 2, 10,
        TRUE, TRUE, modelResource, palette, 3);
    assert(BridgeGhostPoseFailure(&queue) == BRIDGE_GHOST_UNSUPPORTED);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));

    begin();
    context.worldFrame.available = TRUE;
    BridgeGhostNativeObserveFinalDraw(NULL, 1, model, 52, component, 90, 2, 10,
        TRUE, TRUE, modelResource, palette, 3);
    assert(BridgeGhostPoseTryRead(&queue, &sample));
    assert(sample.rigKey == 97 && sample.boneCount == 3 && sample.modelKey == 52);
    assert(sample.worldRoot[12] == 8.0f && sample.runTicks == 500 && sample.visitStartTicks == 200);

    begin();
    BridgeGhostNativeObserveFinalDraw(NULL, 1, model, 52, component, 90, 2, 11,
        TRUE, TRUE, modelResource, palette, 3);
    assert(BridgeGhostPoseFailure(&queue) == BRIDGE_GHOST_UNSUPPORTED);
    assert(!BridgeGhostPoseTryRead(&queue, &sample));
    bridge_ghost_native_capture = NULL;
}

static void print_float_array(const float *values, unsigned count) {
    putchar('[');
    for (unsigned i = 0; i < count; i++) {
        if (i) putchar(',');
        printf("%.9g", (double)values[i]);
    }
    putchar(']');
}

/* Standalone test fixture, not a production transport or disk writer. */
static void emit_fixture(void) {
    begin();
    BridgeGhostFinalDraw input = draw();
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    input.levelCrc = 9;
    input.visitOrdinal = 2;
    input.engineFrame = 2;
    input.visitStartTicks = 1000;
    input.runTicks = 1200;
    input.actorCharacterKey = input.finalModelKey = 21;
    input.poseWasRetargeted = 1;
    input.effectiveRigKey = 27;
    input.effectiveBoneCount = input.finalBoneCount = 3;
    palette[47] = 4.5f;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    input = draw();
    input.engineFrame = 3;
    input.visitOrdinal = 3;
    input.visitStartTicks = 2000;
    input.runTicks = 2200;
    assert(BridgeGhostPosePublish(&queue, &input) == BRIDGE_GHOST_ACCEPTED);
    BridgeGhostPoseCompletion completion;
    assert(BridgeGhostPoseFinish(&queue, 2500, &completion));

    fputs("{\"samples\":[", stdout);
    unsigned written = 0;
    while (BridgeGhostPoseTryRead(&queue, &sample)) {
        if (written++) putchar(',');
        printf("{\"sequence\":%u,\"runTicks\":%lld,\"visitStartTicks\":%lld,"
            "\"levelCrc\":%u,\"visitOrdinal\":%u,\"actorCharacterKey\":%u,\"modelKey\":%u,"
            "\"rigKey\":%u,\"boneCount\":%u,\"worldRoot\":",
            sample.sequence, (long long)sample.runTicks, (long long)sample.visitStartTicks,
            sample.levelCrc, sample.visitOrdinal, sample.actorCharacterKey, sample.modelKey,
            sample.rigKey, sample.boneCount);
        print_float_array(sample.worldRoot, BRIDGE_GHOST_MATRIX_FLOATS);
        fputs(",\"skinPalette\":", stdout);
        print_float_array(sample.skinPalette, sample.boneCount * BRIDGE_GHOST_MATRIX_FLOATS);
        putchar('}');
    }
    assert(written == completion.producedFrames);
    printf("],\"completion\":{\"stopTicks\":%lld,\"producedFrames\":%u,\"buildDigest\":\"",
        (long long)completion.stopTicks, completion.producedFrames);
    for (unsigned i = 0; i < BRIDGE_GHOST_DIGEST_SIZE; i++) printf("%02x", completion.buildDigest[i]);
    puts("\"}}");
}

int main(int argc, char **argv) {
    if (argc == 2 && strcmp(argv[1], "--emit-fixture") == 0) {
        emit_fixture();
        return 0;
    }
    if (argc == 3 && strcmp(argv[1], "--emit-wire") == 0) {
        emit_wire_fixture(argv[2]);
        return 0;
    }
    if (argc == 4 && (strcmp(argv[1], "--send-pipe") == 0 ||
            strcmp(argv[1], "--cancel-pipe") == 0))
        return send_pipe_fixture(argv[2], argv[3], strcmp(argv[1], "--cancel-pipe") == 0);
    verified_build_and_root_gates();
    final_rig_and_root_are_copied();
    rejects_mismatched_final_model_rig_and_float_payload();
    character_swaps_repeated_visits_and_same_frame_draws();
    saturation_does_not_overwrite_or_resume_silently();
    i686_final_draw_adapter_requires_local_current_root_and_uses_final_rig();
    completion_requires_clean_quiesced_run_and_true_stop_time();
    no_pose_without_positive_stop_budget_or_valid_visit_timing();
    bounded_wire_sender_drains_and_finishes_in_sequence();
    failed_native_capture_is_sent_as_abort_without_finish();
    a_previously_drained_queue_cannot_emit_a_truncated_success();
    pipe_endpoint_requires_one_explicit_session_and_rejects_render_thread_wait();
    puts("portable ghost native capture, bounded wire sender, and pipe preflight: 12 checks passed");
    return 0;
}
