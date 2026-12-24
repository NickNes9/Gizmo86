#include <assert.h>
#include <stdio.h>
#include <string.h>
#include <windows.h>
#include "../window_observation_state.h"

static BridgeWindowObservation snapshot(void) {
    return (BridgeWindowObservation){
        .available = TRUE, .foreground = BRIDGE_WINDOW_FOCUSED,
        .client = { TRUE, 1280, 720 }, .outer = { TRUE, 1296, 759 },
        .clientPixels = { TRUE, 1280, 720 }, .outerPixels = { TRUE, 1296, 759 },
        .windowDpi = 96, .dpiAwareness = 0, .ownerThread = 200
    };
}

static void independent_focus_and_render_stalls(void) {
    BridgeWindowWatchState state = {0};
    BridgeWindowObservation current = snapshot();
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_FIRST);
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == 0);
    current.foreground = BRIDGE_WINDOW_BACKGROUNDED;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_FOCUS);
    current.presentStale = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_RENDER_PROGRESS);
    current.hung = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_HUNG);
    current.presentPhase = 2;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_RENDER_PROGRESS);
    current.presentStale = FALSE; /* rendering recovered; Win32 may still be blocked */
    current.foreground = BRIDGE_WINDOW_FOCUSED;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == (BRIDGE_WINDOW_FOCUS | BRIDGE_WINDOW_RENDER_PROGRESS));
    current.hung = FALSE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_HUNG);
}

static void separates_outer_logical_and_physical_client_sizes(void) {
    BridgeWindowWatchState state = {0};
    BridgeWindowObservation current = snapshot();
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_FIRST);
    current.clientPixels.width = 1600;
    current.clientPixels.height = 900;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_GEOMETRY);
    current.outerPixels.width = 1620;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_GEOMETRY);
    current.zoomed = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_GEOMETRY);
    current.windowDpi = 120;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_GEOMETRY);
}

static void bounded_window_status_and_missing_owner(void) {
    BridgeWindowWatchState state = {0};
    BridgeWindowObservation current = snapshot();
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_FIRST);
    current.available = FALSE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_AVAILABILITY);
    current.client.width++;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == 0);
    current.available = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_AVAILABILITY);
    for (unsigned i = state.records; i < BRIDGE_WINDOW_MAX_RECORDS; ++i) {
        current.hung = !current.hung;
        assert(BridgeWindowWatchChangeAt(&state, &current, 0) == BRIDGE_WINDOW_HUNG);
    }
    current.hung = !current.hung;
    assert(BridgeWindowWatchChangeAt(&state, &current, 0) == 0);
    assert(state.records == BRIDGE_WINDOW_MAX_RECORDS);
}

static void logs_hresult_changes_and_one_hung_followup(void) {
    BridgeWindowWatchState state = {0};
    BridgeWindowObservation current = snapshot();
    assert(BridgeWindowWatchChangeAt(&state, &current, 100) == BRIDGE_WINDOW_FIRST);
    current.presentResult = 0x88760868u;
    assert(BridgeWindowWatchChangeAt(&state, &current, 200) == BRIDGE_WINDOW_PRESENT_RESULT);
    current.hung = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 300) == BRIDGE_WINDOW_HUNG);
    assert(BridgeWindowWatchChangeAt(&state, &current, 2299) == 0);
    assert(BridgeWindowWatchChangeAt(&state, &current, 2300) == BRIDGE_WINDOW_HUNG_FOLLOWUP);
    assert(BridgeWindowWatchChangeAt(&state, &current, 4000) == 0);
    current.hung = FALSE;
    current.presentResult = 0;
    assert(BridgeWindowWatchChangeAt(&state, &current, 4010) ==
        (BRIDGE_WINDOW_HUNG | BRIDGE_WINDOW_PRESENT_RESULT));
    current.hung = TRUE;
    assert(BridgeWindowWatchChangeAt(&state, &current, 4020) == BRIDGE_WINDOW_HUNG);
    assert(BridgeWindowWatchChangeAt(&state, &current, 6020) == BRIDGE_WINDOW_HUNG_FOLLOWUP);
}

int main(void) {
    independent_focus_and_render_stalls();
    separates_outer_logical_and_physical_client_sizes();
    bounded_window_status_and_missing_owner();
    logs_hresult_changes_and_one_hung_followup();
    puts("native focus/window observation: 4 fixture checks passed");
    return 0;
}
