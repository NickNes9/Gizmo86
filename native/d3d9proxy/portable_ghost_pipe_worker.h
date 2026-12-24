#ifndef GIZMO86_PORTABLE_GHOST_PIPE_WORKER_H
#define GIZMO86_PORTABLE_GHOST_PIPE_WORKER_H

/*
 * Windows-only GZGC named-pipe client. This worker is deliberately separate
 * from the D3D/render hook: callers pass a live queue plus one explicit session
 * GUID, and only this thread performs pipe connection and writes. The endpoint
 * is derived from that GUID; there is no process-wide/default pipe name.
 *
 * The managed side owns a PipeOptions.CurrentUserOnly server and its PID is
 * supplied explicitly. The client rejects a same-name pipe owned by a
 * different process. A writer failure or cancellation closes without Finish,
 * which makes the managed receiver discard the incomplete session.
 */
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0600
#endif
#include <windows.h>
#include <stdint.h>
#include <string.h>
#include "portable_ghost_wire.h"

#define BRIDGE_GHOST_PIPE_NAME_CAPACITY 64u
#define BRIDGE_GHOST_PIPE_MAX_CONNECT_MS 30000u
#define BRIDGE_GHOST_PIPE_MAX_WRITE_MS 5000u
#define BRIDGE_GHOST_PIPE_MAX_QUIESCE_MS 5000u

typedef enum BridgeGhostPipeWorkerStatus {
    BRIDGE_GHOST_PIPE_IDLE = 0,
    BRIDGE_GHOST_PIPE_CONNECTING,
    BRIDGE_GHOST_PIPE_STREAMING,
    BRIDGE_GHOST_PIPE_COMPLETE,
    BRIDGE_GHOST_PIPE_CANCELLED,
    BRIDGE_GHOST_PIPE_TIMED_OUT,
    BRIDGE_GHOST_PIPE_FAILED
} BridgeGhostPipeWorkerStatus;

/* Must only request capture shutdown; it must return promptly. The capture
 * owner signals producerQuiesced only after its draw callback is disabled and
 * no publication is still in flight. */
typedef void (*BridgeGhostPipeRequestStopFn)(void *context);

typedef struct BridgeGhostPipeWorker {
    BridgeGhostPoseQueue *queue;
    uint8_t sessionId[16];
    WCHAR pipePath[BRIDGE_GHOST_PIPE_NAME_CAPACITY];
    DWORD expectedServerPid;
    DWORD connectError;
    DWORD producerThreadId;
    DWORD connectTimeoutMs, writeTimeoutMs, quiesceTimeoutMs;
    BridgeGhostPipeRequestStopFn requestStop;
    void *requestStopContext;
    HANDLE thread, cancelEvent, producerQuiescedEvent, connectedEvent;
    BridgeGhostPoseCompletion completion;
    volatile LONG status;
    volatile LONG stopRequested;
    volatile LONG writeTimedOut, workerThreadId; /* blocking API rejects both producer and worker */
} BridgeGhostPipeWorker;

typedef struct BridgeGhostPipeWriteContext {
    HANDLE pipe;
    HANDLE cancelEvent;
    DWORD timeoutMs;
    BridgeGhostPipeWorker *worker;
} BridgeGhostPipeWriteContext;

static int BridgeGhostPipeDecodeSessionN(const char *sessionN, uint8_t bytes[16]) {
    if (!sessionN || !bytes || strlen(sessionN) != 32) return 0;
    unsigned any = 0;
    for (unsigned i = 0; i < 16; ++i) {
        unsigned value = 0;
        for (unsigned j = 0; j < 2; ++j) {
            const char c = sessionN[i * 2 + j];
            unsigned nibble;
            if (c >= '0' && c <= '9') nibble = (unsigned)(c - '0');
            else if (c >= 'a' && c <= 'f') nibble = (unsigned)(c - 'a') + 10u;
            else if (c >= 'A' && c <= 'F') nibble = (unsigned)(c - 'A') + 10u;
            else return 0;
            value = (value << 4) | nibble;
        }
        bytes[i] = (uint8_t)value;
        any |= value;
    }
    return any != 0;
}

static int BridgeGhostPipeSelectSessionEndpoint(const char *sessionN,
    uint8_t sessionId[16], WCHAR path[BRIDGE_GHOST_PIPE_NAME_CAPACITY]) {
    static const WCHAR prefix[] = L"\\\\.\\pipe\\gizmo86-ghost-";
    const unsigned prefixChars = (unsigned)(sizeof(prefix) / sizeof(prefix[0]) - 1u);
    if (!path || !BridgeGhostPipeDecodeSessionN(sessionN, sessionId) ||
        prefixChars + 32u + 1u > BRIDGE_GHOST_PIPE_NAME_CAPACITY) return 0;
    memcpy(path, prefix, sizeof(prefix));
    for (unsigned i = 0; i < 32; ++i)
        path[prefixChars + i] = (WCHAR)sessionN[i];
    path[prefixChars + 32] = L'\0';
    return 1;
}

static int BridgeGhostPipeWriteAll(void *opaque, const uint8_t *bytes, unsigned count) {
    BridgeGhostPipeWriteContext *context = (BridgeGhostPipeWriteContext *)opaque;
    if (!context || !context->pipe || !bytes || !count || !context->timeoutMs) return 0;
    const ULONGLONG deadline = GetTickCount64() + context->timeoutMs;
    unsigned offset = 0;
    while (offset < count) {
        if (WaitForSingleObject(context->cancelEvent, 0) == WAIT_OBJECT_0) return 0;
        DWORD written = 0;
        BOOL ok = WriteFile(context->pipe, bytes + offset, count - offset, &written, NULL);
        if (written > 0) {
            offset += written;
            continue;
        }
        if (ok) return 0;
        const DWORD error = GetLastError();
        /* PIPE_NOWAIT makes a full server buffer return immediately. Retry on
         * the worker only, with cancellation and a strict wall-clock bound. */
        if (error != ERROR_NO_DATA && error != ERROR_PIPE_LISTENING &&
            error != ERROR_PIPE_BUSY && error != ERROR_SEM_TIMEOUT) return 0;
        const ULONGLONG now = GetTickCount64();
        if (now >= deadline) {
            if (context->worker) InterlockedExchange(&context->worker->writeTimedOut, 1);
            return 0;
        }
        const DWORD waitMs = (DWORD)((deadline - now) > 4u ? 4u : deadline - now);
        if (WaitForSingleObject(context->cancelEvent, waitMs) == WAIT_OBJECT_0) return 0;
    }
    return 1;
}

static HANDLE BridgeGhostPipeConnect(BridgeGhostPipeWorker *worker) {
    const ULONGLONG deadline = GetTickCount64() + worker->connectTimeoutMs;
    for (;;) {
        if (WaitForSingleObject(worker->cancelEvent, 0) == WAIT_OBJECT_0) {
            worker->connectError = ERROR_CANCELLED;
            return INVALID_HANDLE_VALUE;
        }
        if (WaitNamedPipeW(worker->pipePath, 25)) {
            HANDLE pipe = CreateFileW(worker->pipePath, GENERIC_WRITE, 0, NULL,
                OPEN_EXISTING, 0, NULL);
            if (pipe != INVALID_HANDLE_VALUE) {
                DWORD serverPid = 0;
                DWORD mode = PIPE_READMODE_BYTE | PIPE_NOWAIT;
                if (!GetNamedPipeServerProcessId(pipe, &serverPid) ||
                    serverPid != worker->expectedServerPid ||
                    !SetNamedPipeHandleState(pipe, &mode, NULL, NULL)) {
                    worker->connectError = GetLastError();
                    if (worker->connectError == ERROR_SUCCESS) worker->connectError = ERROR_ACCESS_DENIED;
                    CloseHandle(pipe);
                    return INVALID_HANDLE_VALUE;
                }
                return pipe;
            } else {
                DWORD error = GetLastError();
                if (error != ERROR_PIPE_BUSY && error != ERROR_NO_DATA && error != ERROR_SEM_TIMEOUT) {
                    worker->connectError = error;
                    return INVALID_HANDLE_VALUE;
                }
            }
        } else {
            DWORD error = GetLastError();
            if (error != ERROR_FILE_NOT_FOUND && error != ERROR_PIPE_BUSY &&
                error != ERROR_SEM_TIMEOUT && error != ERROR_PIPE_LISTENING) {
                worker->connectError = error;
                return INVALID_HANDLE_VALUE;
            }
        }
        const ULONGLONG now = GetTickCount64();
        if (now >= deadline) {
            worker->connectError = ERROR_SEM_TIMEOUT;
            return INVALID_HANDLE_VALUE;
        }
        DWORD waitMs = (DWORD)((deadline - now) > 25u ? 25u : deadline - now);
        if (WaitForSingleObject(worker->cancelEvent, waitMs) == WAIT_OBJECT_0)
            return INVALID_HANDLE_VALUE;
    }
}

static int BridgeGhostPipeWaitForProducerQuiescence(BridgeGhostPipeWorker *worker) {
    if (WaitForSingleObject(worker->producerQuiescedEvent, 0) == WAIT_OBJECT_0) return 1;
    if (BridgeGhostPoseFailure(worker->queue) == BRIDGE_GHOST_ACCEPTED)
        BridgeGhostPoseAbort(worker->queue, BRIDGE_GHOST_TRANSPORT_ABORTED);
    if (InterlockedCompareExchange(&worker->stopRequested, 1, 0) == 0 && worker->requestStop)
        worker->requestStop(worker->requestStopContext);
    return WaitForSingleObject(worker->producerQuiescedEvent,
        worker->quiesceTimeoutMs) == WAIT_OBJECT_0;
}

static DWORD WINAPI BridgeGhostPipeWorkerMain(void *opaque) {
    BridgeGhostPipeWorker *worker = (BridgeGhostPipeWorker *)opaque;
    InterlockedExchange(&worker->workerThreadId, (LONG)GetCurrentThreadId());
    InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_CONNECTING);
    HANDLE pipe = BridgeGhostPipeConnect(worker);
    if (pipe == INVALID_HANDLE_VALUE) {
        const int cancelled = worker->connectError == ERROR_CANCELLED ||
            WaitForSingleObject(worker->cancelEvent, 0) == WAIT_OBJECT_0;
        InterlockedExchange(&worker->status, cancelled ? BRIDGE_GHOST_PIPE_CANCELLED :
            worker->connectError == ERROR_SEM_TIMEOUT ? BRIDGE_GHOST_PIPE_TIMED_OUT : BRIDGE_GHOST_PIPE_FAILED);
        (void)BridgeGhostPipeWaitForProducerQuiescence(worker);
        return 0;
    }

    BridgeGhostPipeWriteContext writeContext = {
        pipe, worker->cancelEvent, worker->writeTimeoutMs, worker
    };
    BridgeGhostWireSender sender;
    if (!BridgeGhostWireSenderBegin(&sender, worker->queue, worker->sessionId,
            BridgeGhostPipeWriteAll, &writeContext)) {
        CloseHandle(pipe);
        InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_FAILED);
        (void)BridgeGhostPipeWaitForProducerQuiescence(worker);
        return 0;
    }
    InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_STREAMING);
    SetEvent(worker->connectedEvent);

    for (;;) {
        if (WaitForSingleObject(worker->cancelEvent, 0) == WAIT_OBJECT_0) {
            if (BridgeGhostPoseFailure(worker->queue) == BRIDGE_GHOST_ACCEPTED)
                BridgeGhostPoseAbort(worker->queue, BRIDGE_GHOST_TRANSPORT_ABORTED);
            if (BridgeGhostPipeWaitForProducerQuiescence(worker)) {
                (void)BridgeGhostWireSenderAbort(&sender, worker->queue, 1);
                InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_CANCELLED);
            } else {
                InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_TIMED_OUT);
            }
            break;
        }

        const BridgeGhostPoseResult queueState = BridgeGhostPoseFailure(worker->queue);
        if (queueState == BRIDGE_GHOST_FINISHED) {
            if (!BridgeGhostWireSenderFinish(&sender, worker->queue, &worker->completion,
                    WaitForSingleObject(worker->producerQuiescedEvent, 0) == WAIT_OBJECT_0)) {
                InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_FAILED);
                break;
            }
            InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_COMPLETE);
            break;
        }
        if (queueState != BRIDGE_GHOST_ACCEPTED) {
            if (BridgeGhostPipeWaitForProducerQuiescence(worker))
                (void)BridgeGhostWireSenderAbort(&sender, worker->queue, 1);
            InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_FAILED);
            break;
        }
        if (!BridgeGhostWireSenderDrain(&sender, worker->queue)) {
            if (WaitForSingleObject(worker->cancelEvent, 0) == WAIT_OBJECT_0) {
                if (BridgeGhostPoseFailure(worker->queue) == BRIDGE_GHOST_ACCEPTED)
                    BridgeGhostPoseAbort(worker->queue, BRIDGE_GHOST_TRANSPORT_ABORTED);
                if (BridgeGhostPipeWaitForProducerQuiescence(worker))
                    InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_CANCELLED);
                else
                    InterlockedExchange(&worker->status, BRIDGE_GHOST_PIPE_TIMED_OUT);
            } else {
                (void)BridgeGhostPipeWaitForProducerQuiescence(worker);
                const LONG status = InterlockedCompareExchange(&worker->writeTimedOut, 0, 0)
                    ? BRIDGE_GHOST_PIPE_TIMED_OUT : BRIDGE_GHOST_PIPE_FAILED;
                InterlockedExchange(&worker->status, status);
            }
            break;
        }
        if (WaitForSingleObject(worker->cancelEvent, 8) == WAIT_OBJECT_0) continue;
    }
    CloseHandle(pipe);
    return 0;
}

static int BridgeGhostPipeIsWorkerThread(const BridgeGhostPipeWorker *worker) {
    return worker && (DWORD)InterlockedCompareExchange(
        (volatile LONG *)&worker->workerThreadId, 0, 0) == GetCurrentThreadId();
}

/* This API is control/worker-side only. producerThreadId is the exact thread
 * that may call the final-draw observer; all potentially waiting operations
 * reject that thread. sessionN is 32 canonical GUID hex digits. */
static int BridgeGhostPipeWorkerStart(BridgeGhostPipeWorker *worker,
    BridgeGhostPoseQueue *queue, const char *sessionN, DWORD expectedServerPid,
    DWORD producerThreadId, DWORD connectTimeoutMs, DWORD writeTimeoutMs,
    DWORD quiesceTimeoutMs, BridgeGhostPipeRequestStopFn requestStop,
    void *requestStopContext) {
    if (!worker || !queue || !expectedServerPid || !producerThreadId ||
        GetCurrentThreadId() == producerThreadId || !requestStop ||
        BridgeGhostPoseFailure(queue) != BRIDGE_GHOST_ACCEPTED ||
        connectTimeoutMs == 0 || connectTimeoutMs > BRIDGE_GHOST_PIPE_MAX_CONNECT_MS ||
        writeTimeoutMs == 0 || writeTimeoutMs > BRIDGE_GHOST_PIPE_MAX_WRITE_MS ||
        quiesceTimeoutMs == 0 || quiesceTimeoutMs > BRIDGE_GHOST_PIPE_MAX_QUIESCE_MS)
        return 0;
    memset(worker, 0, sizeof(*worker));
    if (!BridgeGhostPipeSelectSessionEndpoint(sessionN, worker->sessionId, worker->pipePath))
        return 0;
    worker->queue = queue;
    worker->expectedServerPid = expectedServerPid;
    worker->producerThreadId = producerThreadId;
    worker->connectTimeoutMs = connectTimeoutMs;
    worker->writeTimeoutMs = writeTimeoutMs;
    worker->quiesceTimeoutMs = quiesceTimeoutMs;
    worker->requestStop = requestStop;
    worker->requestStopContext = requestStopContext;
    worker->cancelEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    worker->producerQuiescedEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    worker->connectedEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!worker->cancelEvent || !worker->producerQuiescedEvent || !worker->connectedEvent) {
        if (worker->cancelEvent) CloseHandle(worker->cancelEvent);
        if (worker->producerQuiescedEvent) CloseHandle(worker->producerQuiescedEvent);
        if (worker->connectedEvent) CloseHandle(worker->connectedEvent);
        memset(worker, 0, sizeof(*worker));
        return 0;
    }
    worker->thread = CreateThread(NULL, 0, BridgeGhostPipeWorkerMain, worker, 0, NULL);
    if (!worker->thread) {
        CloseHandle(worker->cancelEvent);
        CloseHandle(worker->producerQuiescedEvent);
        CloseHandle(worker->connectedEvent);
        memset(worker, 0, sizeof(*worker));
        return 0;
    }
    return 1;
}

static int BridgeGhostPipeWorkerWaitConnected(BridgeGhostPipeWorker *worker, DWORD timeoutMs) {
    return worker && worker->thread && timeoutMs <= BRIDGE_GHOST_PIPE_MAX_CONNECT_MS &&
        GetCurrentThreadId() != worker->producerThreadId &&
        !BridgeGhostPipeIsWorkerThread(worker) &&
        WaitForSingleObject(worker->connectedEvent, timeoutMs) == WAIT_OBJECT_0;
}

/* Call only after disabling the draw callback and waiting for its in-flight
 * publication to finish. This is an assertion supplied by the capture owner,
 * never inferred from a level event or a renderer idle gap. */
static int BridgeGhostPipeWorkerMarkProducerQuiesced(BridgeGhostPipeWorker *worker) {
    if (!worker || !worker->thread || GetCurrentThreadId() == worker->producerThreadId ||
        BridgeGhostPipeIsWorkerThread(worker)) return 0;
    SetEvent(worker->producerQuiescedEvent);
    return 1;
}

/* stopTicks must come from the same already-normalized 100 ns session clock as
 * queued frames. This function does no QPC conversion and invents no timestamp. */
static int BridgeGhostPipeWorkerFinish(BridgeGhostPipeWorker *worker, int64_t stopTicks) {
    if (!worker || !worker->thread || GetCurrentThreadId() == worker->producerThreadId ||
        BridgeGhostPipeIsWorkerThread(worker) ||
        WaitForSingleObject(worker->producerQuiescedEvent, 0) != WAIT_OBJECT_0 ||
        BridgeGhostPoseFailure(worker->queue) != BRIDGE_GHOST_ACCEPTED) return 0;
    return BridgeGhostPoseFinish(worker->queue, stopTicks, &worker->completion);
}

static int BridgeGhostPipeWorkerCancel(BridgeGhostPipeWorker *worker) {
    if (!worker || !worker->thread || GetCurrentThreadId() == worker->producerThreadId ||
        BridgeGhostPipeIsWorkerThread(worker)) return 0;
    SetEvent(worker->cancelEvent);
    return 1;
}

static int BridgeGhostPipeWorkerWait(BridgeGhostPipeWorker *worker, DWORD timeoutMs,
    BridgeGhostPipeWorkerStatus *status) {
    if (!worker || !worker->thread || timeoutMs > BRIDGE_GHOST_PIPE_MAX_CONNECT_MS ||
        GetCurrentThreadId() == worker->producerThreadId || BridgeGhostPipeIsWorkerThread(worker) ||
        WaitForSingleObject(worker->thread, timeoutMs) != WAIT_OBJECT_0) return 0;
    if (status) *status = (BridgeGhostPipeWorkerStatus)InterlockedCompareExchange(&worker->status, 0, 0);
    return 1;
}

/* Close handles only after the worker has stopped; a timeout leaves the object
 * intact so its thread and callback context remain valid. */
static int BridgeGhostPipeWorkerClose(BridgeGhostPipeWorker *worker, DWORD timeoutMs) {
    if (!worker || !worker->thread || timeoutMs > BRIDGE_GHOST_PIPE_MAX_CONNECT_MS ||
        GetCurrentThreadId() == worker->producerThreadId || BridgeGhostPipeIsWorkerThread(worker) ||
        WaitForSingleObject(worker->thread, timeoutMs) != WAIT_OBJECT_0 ||
        WaitForSingleObject(worker->producerQuiescedEvent, 0) != WAIT_OBJECT_0) return 0;
    CloseHandle(worker->thread);
    CloseHandle(worker->cancelEvent);
    CloseHandle(worker->producerQuiescedEvent);
    CloseHandle(worker->connectedEvent);
    memset(worker, 0, sizeof(*worker));
    return 1;
}

static int BridgeGhostPipeWorkerProducerIsQuiesced(const BridgeGhostPipeWorker *worker) {
    return worker && worker->producerQuiescedEvent &&
        WaitForSingleObject(worker->producerQuiescedEvent, 0) == WAIT_OBJECT_0;
}

#endif
