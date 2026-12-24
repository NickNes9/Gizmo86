/* Pure startup-movie gate. The caller validates and extracts the basename.
 * A surprising .smo ends the scope permanently; audio never advances it. */
#ifndef GIZMO_STARTUP_MOVIE_SKIP_H
#define GIZMO_STARTUP_MOVIE_SKIP_H

enum { BRIDGE_STARTUP_MOVIE_COUNT = 5, BRIDGE_STARTUP_MOVIES_CLOSED = 6 };

static int BridgeAsciiEqual(const char *a, const char *b) {
    if (!a || !b) return 0;
    while (*a && *b) {
        unsigned char x = (unsigned char)*a++, y = (unsigned char)*b++;
        if (x >= 'A' && x <= 'Z') x += 'a' - 'A';
        if (y >= 'A' && y <= 'Z') y += 'a' - 'A';
        if (x != y) return 0;
    }
    return *a == *b;
}

static int BridgeIsSmoName(const char *name) {
    const char *dot = 0;
    if (!name) return 0;
    for (const char *p = name; *p; ++p) if (*p == '.') dot = p;
    return dot && BridgeAsciiEqual(dot, ".smo");
}

/* Returns whether to use the existing null-open path. State is per process. */
static int BridgeStartupMovieDecision(int state, const char *name, int enabled, int *next) {
    static const char *const movies[BRIDGE_STARTUP_MOVIE_COUNT] = {
        "001b.smo", "001.smo", "001c.smo", "002.smo", "003.smo"
    };
    *next = state;
    if (state < 0 || state >= BRIDGE_STARTUP_MOVIE_COUNT) return 0;
    if (!BridgeIsSmoName(name)) return 0;
    if (!BridgeAsciiEqual(name, movies[state])) {
        *next = BRIDGE_STARTUP_MOVIES_CLOSED;
        return 0;
    }
    *next = state + 1;
    return enabled != 0;
}
#endif
