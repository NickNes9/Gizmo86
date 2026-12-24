#ifndef GIZMO86_WINDOW_OBSERVATION_STATE_H
#define GIZMO86_WINDOW_OBSERVATION_STATE_H

#define BRIDGE_WINDOW_MAX_RECORDS 24u

enum {
    BRIDGE_WINDOW_FOCUS_UNKNOWN = 0,
    BRIDGE_WINDOW_FOCUSED = 1,
    BRIDGE_WINDOW_BACKGROUNDED = 2
};

enum {
    BRIDGE_WINDOW_FIRST = 1u << 0,
    BRIDGE_WINDOW_AVAILABILITY = 1u << 1,
    BRIDGE_WINDOW_FOCUS = 1u << 2,
    BRIDGE_WINDOW_HUNG = 1u << 3,
    BRIDGE_WINDOW_GEOMETRY = 1u << 4,
    BRIDGE_WINDOW_RENDER_PROGRESS = 1u << 5,
    BRIDGE_WINDOW_KEYBOARD_PROGRESS = 1u << 6,
    BRIDGE_WINDOW_PRESENT_RESULT = 1u << 7,
    BRIDGE_WINDOW_HUNG_FOLLOWUP = 1u << 8
};

typedef struct {
    BOOL known;
    LONG width, height;
} BridgeObservedSize;

typedef struct {
    BOOL available, hung, iconic, zoomed;
    int foreground, dpiAwareness;
    UINT windowDpi;
    DWORD ownerThread, presentResult;
    BridgeObservedSize client, outer, clientPixels, outerPixels;
    BOOL presentStale;
    LONG presentPhase, keyboardStage;
} BridgeWindowObservation;

typedef struct {
    unsigned records;
    DWORD hungSince;
    BOOL hungFollowupWritten;
    BridgeWindowObservation previous;
} BridgeWindowWatchState;

static inline BOOL BridgeObservedSizeChanged(BridgeObservedSize a, BridgeObservedSize b) {
    return a.known != b.known || (a.known && (a.width != b.width || a.height != b.height));
}

/* Change-only classification: render phases oscillate during healthy rendering,
 * so only report their changes while Present is stale. Ignore invalid HWNDs. */
static inline unsigned BridgeWindowWatchChangeAt(BridgeWindowWatchState *watch,
    const BridgeWindowObservation *current, DWORD now) {
    if (watch->records >= BRIDGE_WINDOW_MAX_RECORDS) return 0;
    const BridgeWindowObservation *old = &watch->previous;
    unsigned reason = !watch->records && current->available ? BRIDGE_WINDOW_FIRST : 0;
    if (watch->records && old->available != current->available) {
        reason |= BRIDGE_WINDOW_AVAILABILITY;
    } else if (watch->records && current->available) {
        if (old->foreground != current->foreground) reason |= BRIDGE_WINDOW_FOCUS;
        if (old->hung != current->hung) reason |= BRIDGE_WINDOW_HUNG;
        if (old->iconic != current->iconic || old->zoomed != current->zoomed ||
            old->windowDpi != current->windowDpi || old->dpiAwareness != current->dpiAwareness ||
            old->ownerThread != current->ownerThread ||
            BridgeObservedSizeChanged(old->client, current->client) ||
            BridgeObservedSizeChanged(old->outer, current->outer) ||
            BridgeObservedSizeChanged(old->clientPixels, current->clientPixels) ||
            BridgeObservedSizeChanged(old->outerPixels, current->outerPixels))
            reason |= BRIDGE_WINDOW_GEOMETRY;
        if (old->presentStale != current->presentStale ||
            (current->presentStale && old->presentPhase != current->presentPhase))
            reason |= BRIDGE_WINDOW_RENDER_PROGRESS;
        if (old->keyboardStage != current->keyboardStage)
            reason |= BRIDGE_WINDOW_KEYBOARD_PROGRESS;
        if (old->presentResult != current->presentResult)
            reason |= BRIDGE_WINDOW_PRESENT_RESULT;
    }
    if (current->available && current->hung) {
        if (!old->available || !old->hung) {
            watch->hungSince = now;
            watch->hungFollowupWritten = FALSE;
        } else if (!watch->hungFollowupWritten && now - watch->hungSince >= 2000u) {
            /* One delayed pair to determine whether successful Presents
             * progressed while the owner window remained marked hung. */
            reason |= BRIDGE_WINDOW_HUNG_FOLLOWUP;
            watch->hungFollowupWritten = TRUE;
        }
    }
    watch->previous = *current;
    if (reason) ++watch->records;
    return reason;
}
#endif
