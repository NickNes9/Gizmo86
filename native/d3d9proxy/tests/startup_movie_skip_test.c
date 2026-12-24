#include <assert.h>
#include <stdio.h>
#include "../startup_movie_skip.h"

int main(void) {
    const char *sequence[] = {"001b.smo", "001.smo", "001c.smo", "002.smo", "003.smo"};
    int state = 0, next = 0;
    for (int i = 0; i < BRIDGE_STARTUP_MOVIE_COUNT; ++i) {
        assert(!BridgeStartupMovieDecision(state, "music.dee", 1, &next) && next == state);
        assert(BridgeStartupMovieDecision(state, sequence[i], 1, &next));
        state = next;
    }
    assert(!BridgeStartupMovieDecision(state, "004.smo", 1, &next));
    assert(!BridgeStartupMovieDecision(state, "003.smo", 1, &next));
    state = 0;
    for (int i = 0; i < BRIDGE_STARTUP_MOVIE_COUNT; ++i) {
        assert(!BridgeStartupMovieDecision(state, sequence[i], 0, &next));
        state = next;
    }
    assert(BridgeStartupMovieDecision(0, "001B.SMO", 1, &next) && next == 1);
    assert(!BridgeStartupMovieDecision(0, "003.smo", 1, &next));
    assert(next == BRIDGE_STARTUP_MOVIES_CLOSED);
    assert(!BridgeStartupMovieDecision(next, "001b.smo", 1, &state));
    assert(!BridgeStartupMovieDecision(1, "004.smo", 1, &next));
    assert(next == BRIDGE_STARTUP_MOVIES_CLOSED);
    assert(!BridgeStartupMovieDecision(0, "001b.smo.bak", 1, &next) && next == 0);
    assert(!BridgeStartupMovieDecision(0, 0, 1, &next) && next == 0);
    puts("startup movie gate: passed");
    return 0;
}
