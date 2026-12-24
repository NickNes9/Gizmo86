/* Read-only window/focus evidence; no subclassing, window messages, focus or
 * device operations on the watchdog. The device query runs once at creation. */
#include "window_observation_state.h"
#include <limits.h>

typedef UINT (WINAPI *BridgeGetDpiForWindowFn)(HWND);
typedef DPI_AWARENESS_CONTEXT (WINAPI *BridgeGetWindowDpiContextFn)(HWND);
typedef DPI_AWARENESS_CONTEXT (WINAPI *BridgeGetThreadDpiContextFn)(void);
typedef DPI_AWARENESS (WINAPI *BridgeDpiAwarenessFn)(DPI_AWARENESS_CONTEXT);
typedef BOOL (WINAPI *BridgeEqualDpiContextFn)(DPI_AWARENESS_CONTEXT, DPI_AWARENESS_CONTEXT);
typedef BOOL (WINAPI *BridgePhysicalPointFn)(HWND, LPPOINT);

static BridgeGetDpiForWindowFn bridge_window_dpi;
static BridgeGetWindowDpiContextFn bridge_window_context;
static BridgeGetThreadDpiContextFn bridge_thread_context;
static BridgeDpiAwarenessFn bridge_context_awareness;
static BridgeEqualDpiContextFn bridge_equal_context;
static BridgePhysicalPointFn bridge_physical_point;
static INIT_ONCE bridge_window_observation_apis = INIT_ONCE_STATIC_INIT;
static HWND volatile bridge_observation_window;
static const char *const bridge_focus_label[] = {"unknown", "foreground", "background"};

static BOOL CALLBACK BridgeResolveObservationApis(PINIT_ONCE once, PVOID parameter, PVOID *context) {
    (void)once;
    (void)parameter;
    (void)context;
    /* Initialized on the creation path before starting the watchdog. */
    HMODULE user32 = GetModuleHandleW(L"user32.dll");
    if (!user32) return TRUE;
    bridge_window_dpi = (BridgeGetDpiForWindowFn)GetProcAddress(user32, "GetDpiForWindow");
    bridge_window_context = (BridgeGetWindowDpiContextFn)GetProcAddress(user32, "GetWindowDpiAwarenessContext");
    bridge_thread_context = (BridgeGetThreadDpiContextFn)GetProcAddress(user32, "GetThreadDpiAwarenessContext");
    bridge_context_awareness = (BridgeDpiAwarenessFn)GetProcAddress(user32, "GetAwarenessFromDpiAwarenessContext");
    bridge_equal_context = (BridgeEqualDpiContextFn)GetProcAddress(user32, "AreDpiAwarenessContextsEqual");
    bridge_physical_point = (BridgePhysicalPointFn)GetProcAddress(user32, "LogicalToPhysicalPointForPerMonitorDPI");
    return TRUE;
}

static BridgeObservedSize BridgeObservedExtent(LONG left, LONG top, LONG right, LONG bottom) {
    LONGLONG width = (LONGLONG)right - left, height = (LONGLONG)bottom - top;
    if (width < 0 || height < 0 || width > LONG_MAX || height > LONG_MAX)
        return (BridgeObservedSize){0};
    return (BridgeObservedSize){TRUE, (LONG)width, (LONG)height};
}

static BridgeObservedSize BridgeObservePhysicalExtent(HWND target, RECT logical, BOOL isClient) {
    POINT first = {logical.left, logical.top}, last = {logical.right, logical.bottom};
    if (isClient && (!ClientToScreen(target, &first) || !ClientToScreen(target, &last)))
        return (BridgeObservedSize){0};
    if (!bridge_physical_point(target, &first) || !bridge_physical_point(target, &last))
        return (BridgeObservedSize){0};
    return BridgeObservedExtent(first.x, first.y, last.x, last.y);
}

static BridgeWindowObservation BridgeReadWindowObservation(HWND target) {
    BridgeWindowObservation result = {0};
    result.dpiAwareness = -1;
    DWORD owner = 0;
    if (!target) return result;
    result.ownerThread = GetWindowThreadProcessId(target, &owner);
    if (!result.ownerThread || owner != GetCurrentProcessId()) return result;
    result.available = TRUE;

    HWND foreground = GetForegroundWindow();
    DWORD foregroundProcess = 0;
    if (foreground && GetWindowThreadProcessId(foreground, &foregroundProcess) && foregroundProcess)
        result.foreground = foregroundProcess == owner ? BRIDGE_WINDOW_FOCUSED : BRIDGE_WINDOW_BACKGROUNDED;
    result.iconic = IsIconic(target);
    result.zoomed = IsZoomed(target);
    result.hung = IsHungAppWindow(target);
    if (bridge_window_dpi) result.windowDpi = bridge_window_dpi(target);
    DPI_AWARENESS_CONTEXT context = bridge_window_context ? bridge_window_context(target) : NULL;
    if (context && bridge_context_awareness) result.dpiAwareness = bridge_context_awareness(context);

    /* Only transform coordinates known to be in the target window's awareness
     * context; avoid guessing a scaling factor from GetDpiForWindow (which can
     * report 96 for a DPI-unaware window on a scaled display). */
    BOOL physical = context && bridge_thread_context && bridge_equal_context && bridge_physical_point &&
        bridge_equal_context(context, bridge_thread_context());
    RECT rect;
    if (GetClientRect(target, &rect)) {
        result.client = BridgeObservedExtent(rect.left, rect.top, rect.right, rect.bottom);
        if (physical) result.clientPixels = BridgeObservePhysicalExtent(target, rect, TRUE);
    }
    if (GetWindowRect(target, &rect)) {
        result.outer = BridgeObservedExtent(rect.left, rect.top, rect.right, rect.bottom);
        if (physical) result.outerPixels = BridgeObservePhysicalExtent(target, rect, FALSE);
    }
    return result;
}

static void BridgeDescribeObservedSize(BridgeObservedSize size, char text[32]) {
    if (!size.known) strcpy_s(text, 32, "unavailable");
    else _snprintf_s(text, 32, _TRUNCATE, "%ldx%ld", (long)size.width, (long)size.height);
}

static void BridgeLogWindowObservation(const char *stage, unsigned reason, const BridgeWindowObservation *s,
    DWORD now, DWORD renderThread, DWORD sincePresent, DWORD completedPresents, DWORD presentResult) {
    char client[32], outer[32], clientPixels[32], outerPixels[32];
    BridgeDescribeObservedSize(s->client, client);
    BridgeDescribeObservedSize(s->outer, outer);
    BridgeDescribeObservedSize(s->clientPixels, clientPixels);
    BridgeDescribeObservedSize(s->outerPixels, outerPixels);
    Log("window observation: stage=%s changes=0x%02x tick=%lu ownWindow=%d focus=%s hung=%d minimized=%d maximized=%d clientLogical=%s outerLogical=%s clientPhysical=%s outerPhysical=%s windowDpi=%u windowAwareness=%d uiThread=%lu presentThread=%lu presentPhase=%ld lastPresentAgeMs=%lu successfulPresents=%lu lastPresentHr=0x%08lX keyboardFocusStage=%ld",
        stage, reason, (unsigned long)now, s->available != FALSE, bridge_focus_label[s->foreground],
        s->hung != FALSE, s->iconic != FALSE, s->zoomed != FALSE, client, outer, clientPixels, outerPixels,
        s->windowDpi, s->dpiAwareness, (unsigned long)s->ownerThread, (unsigned long)renderThread,
        (long)s->presentPhase, (unsigned long)sincePresent, (unsigned long)completedPresents,
        (unsigned long)presentResult, (long)s->keyboardStage);
}

static void BridgeObserveCreatedWindow(IDirect3DDevice9 *device,
    const D3DPRESENT_PARAMETERS *parameters, HWND focusWindow, UINT requestedWidth, UINT requestedHeight) {
    if (!g_cfg.log || !device) return;
    HWND target = parameters->hDeviceWindow ? parameters->hDeviceWindow : focusWindow;
    InitOnceExecuteOnce(&bridge_window_observation_apis, BridgeResolveObservationApis, NULL, NULL);
    D3DSURFACE_DESC desc = {0};
    IDirect3DSurface9 *buffer = NULL;
    HRESULT hr = device->lpVtbl->GetBackBuffer(device, 0, 0, D3DBACKBUFFER_TYPE_MONO, &buffer);
    if (SUCCEEDED(hr)) {
        if (buffer) {
            hr = buffer->lpVtbl->GetDesc(buffer, &desc);
            buffer->lpVtbl->Release(buffer);
        } else hr = E_FAIL;
    }
    Log("window/D3D dimensions: requested=%ux%u presentParameters=%ux%u backbufferKnown=%d actualBackbufferPixels=%ux%u descHr=0x%08lX deviceWindowDiffersFromFocus=%d",
        requestedWidth, requestedHeight, parameters->BackBufferWidth, parameters->BackBufferHeight,
        SUCCEEDED(hr), desc.Width, desc.Height, (unsigned long)hr, target != focusWindow);
    BridgeWindowObservation s = BridgeReadWindowObservation(target);
    BridgeLogWindowObservation("device-created", 0, &s, GetTickCount(), 0, 0, 0, 0);
    InterlockedExchangePointer((PVOID volatile *)&bridge_observation_window, s.available ? target : NULL);
}

static void BridgePollWindowObservation(BridgeWindowWatchState *state, DWORD now, LONG presentPhase,
    DWORD sincePresent, DWORD renderThread, DWORD completed, DWORD presentResult) {
    if (state->records >= BRIDGE_WINDOW_MAX_RECORDS) return;
    HWND target = (HWND)InterlockedCompareExchangePointer((PVOID volatile *)&bridge_observation_window, NULL, NULL);
    BridgeWindowObservation s = BridgeReadWindowObservation(target);
    s.presentPhase = presentPhase;
    s.presentStale = sincePresent >= 1000u;
    s.presentResult = presentResult;
    s.keyboardStage = InterlockedCompareExchange(&bridge_keyboard_focus_diagnostic_stage, 0, 0);
    /* A blocked logger cannot prevent the next window sample. Only commit a
     * classified change once the existing log lock can be taken immediately. */
    BridgeWindowWatchState proposed = *state;
    unsigned reason = BridgeWindowWatchChangeAt(&proposed, &s, now);
    if (!reason) return;
    if (TryEnterCriticalSection(&g_lock)) {
        *state = proposed;
        BridgeLogWindowObservation("watchdog", reason, &s, now, renderThread, sincePresent, completed, presentResult);
        LeaveCriticalSection(&g_lock);
    }
}
