/* Guarded PC infinite-jump extension. Extends the retail falling-to-double-jump
 * transition only for the current player after a fresh native Jump request.
 * The prior prototype forced a grounded byte and is intentionally retired. */
#define GZ_INFINITE_JUMP_MAGIC 0x47384a33L
#define GZ_INFINITE_JUMP_FALLING_STATE 11
#define GZ_INFINITE_JUMP_DOUBLE_STATE 27
#define GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE 9

typedef struct {
    volatile LONG magic;
    volatile LONG enabled;
    volatile LONG hookReady;
    volatile LONG extraJumps;
    volatile LONG observedAirPresses;
    volatile LONG transitionAttempts;
    volatile LONG rejectedTransitions;
} BridgeInfiniteJumpState;

typedef void (__thiscall *BridgeInfiniteJumpFallingFn)(void *);
static BridgeInfiniteJumpState *bridge_infinite_jump_state;
static HANDLE bridge_infinite_jump_map;
static volatile LONG bridge_infinite_jump_installed;
static volatile LONG bridge_infinite_jump_logs;
static DWORD bridge_infinite_jump_player_address;
static BOOL bridge_infinite_jump_request_was_down;
static BOOL bridge_infinite_jump_double_seen;
static volatile LONG bridge_infinite_jump_input_sampler_ready;
static DWORD bridge_infinite_jump_pending_request;
static DWORD bridge_infinite_jump_pending_at;
static volatile LONG bridge_infinite_jump_press_logs;
static volatile LONG bridge_infinite_jump_falling_logs;

/* Called by Gizmo's guarded per-frame EIHarry update hook before the native
 * state update. Keep a single fresh press pending from the double-jump/fall
 * states until the next falling callback can consume it. */
static void BridgeInfiniteJumpObserveInput(BYTE *player) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (!base || !player || !BridgeRange(base + 0x517034, sizeof(DWORD), FALSE) ||
        *(DWORD *)(base + 0x517034) != (DWORD)(uintptr_t)player ||
        !BridgeRange(player, 0xbb8, FALSE) || *(DWORD *)player != 0x87d300) return;

    DWORD playerAddress = (DWORD)(uintptr_t)player;
    BOOL newPlayer = bridge_infinite_jump_player_address != playerAddress;
    if (newPlayer) {
        bridge_infinite_jump_player_address = playerAddress;
        bridge_infinite_jump_request_was_down = FALSE;
        bridge_infinite_jump_double_seen = FALSE;
        bridge_infinite_jump_pending_request = FALSE;
    }
    DWORD jumpRequest = *(DWORD *)(player + 0xbb4);
    BOOL jumpRequestDown = jumpRequest != 0;
    short currentState = *(short *)(player + 0x3dc);
    /* A falling state's previous field can change during native transitions.
     * Remember the observed double jump until the player leaves these air states,
     * rather than requiring the previous field to stay at 27 on every frame. */
    bridge_infinite_jump_double_seen = BridgeJumpTrackDouble(currentState, bridge_infinite_jump_double_seen);
    BOOL supportedAirState = currentState == GZ_INFINITE_JUMP_DOUBLE_STATE ||
        (currentState == GZ_INFINITE_JUMP_FALLING_STATE && bridge_infinite_jump_double_seen);
    BridgeInfiniteJumpState *control = bridge_infinite_jump_state;
    BOOL enabled = control &&
        InterlockedCompareExchange(&control->magic, 0, 0) == GZ_INFINITE_JUMP_MAGIC &&
        InterlockedCompareExchange(&control->enabled, 0, 0) != 0;
    if (!supportedAirState || !enabled || player == bridge_pogo_actor)
        bridge_infinite_jump_pending_request = FALSE;
    else if (!newPlayer && jumpRequestDown && !bridge_infinite_jump_request_was_down) {
        bridge_infinite_jump_pending_request = jumpRequest;
        bridge_infinite_jump_pending_at = GetTickCount();
        if (InterlockedIncrement(&bridge_infinite_jump_press_logs) <= 64)
            Log("infinite jump: input edge current=%d previous=%d request=%lu",
                (int)currentState, (int)*(short *)(player + 0x3de), (unsigned long)jumpRequest);
        if (control) InterlockedIncrement(&control->observedAirPresses);
    }
    bridge_infinite_jump_request_was_down = jumpRequestDown;
    InterlockedExchange(&bridge_infinite_jump_input_sampler_ready, 1);
    if (control) InterlockedExchange(&control->hookReady, 1);
}

static void BridgeInfiniteJumpUpdate(BYTE *player, void (__thiscall *update)(void *)) {
    BridgeInfiniteJumpState *control = bridge_infinite_jump_state;
    if (!control || InterlockedCompareExchange(&control->enabled, 0, 0) == 0) {
        update(player);
        return;
    }
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    BOOL currentPlayer = base && BridgeRange(base + 0x517034, sizeof(DWORD), FALSE) &&
        *(DWORD *)(base + 0x517034) == (DWORD)(uintptr_t)player;
    BOOL validPlayer = currentPlayer && player && BridgeRange(player, 0xbb8 + sizeof(DWORD), TRUE) &&
        *(DWORD *)player == 0x87d300;
    DWORD pendingJumpRequest = 0;
    if (validPlayer) {
        DWORD playerAddress = (DWORD)(uintptr_t)player;
        if (InterlockedCompareExchange(&bridge_infinite_jump_input_sampler_ready, 0, 0) &&
            bridge_infinite_jump_player_address == playerAddress) {
            pendingJumpRequest = bridge_infinite_jump_pending_request;
        }
    }
    BOOL enabled = control &&
        InterlockedCompareExchange(&control->magic, 0, 0) == GZ_INFINITE_JUMP_MAGIC &&
        InterlockedCompareExchange(&control->enabled, 0, 0) != 0;
    BYTE *actor = (BYTE *)player;
    if (pendingJumpRequest && (DWORD)(GetTickCount() - bridge_infinite_jump_pending_at) > 500) {
        bridge_infinite_jump_pending_request = pendingJumpRequest = 0;
    }
    BOOL eligible = validPlayer && bridge_infinite_jump_double_seen &&
        *(short *)(actor + 0x3dc) == GZ_INFINITE_JUMP_FALLING_STATE;
    BOOL extend = enabled && eligible && player != bridge_pogo_actor && pendingJumpRequest != 0;
    if (enabled && validPlayer && pendingJumpRequest &&
        InterlockedIncrement(&bridge_infinite_jump_falling_logs) <= 64)
        Log("infinite jump: player update current=%d previous=%d request=%lu pending=%lu eligible=%d",
            (int)*(short *)(actor + 0x3dc), (int)*(short *)(actor + 0x3de),
            (unsigned long)*(DWORD *)(actor + 0xbb4), (unsigned long)pendingJumpRequest, eligible);

    /* Consume the edge at the first eligible falling callback. Input may
     * already have been released when the double jump animation ends. Replay
     * the exact sampled native request for this callback only in that case. */
    if (eligible) bridge_infinite_jump_pending_request = 0;
    short previousBefore = extend ? *(short *)(actor + 0x3de) : 0;
    BOOL replay = extend && *(DWORD *)(actor + 0xbb4) == 0;
    if (extend) {
        InterlockedIncrement(&control->transitionAttempts);
        *(short *)(actor + 0x3de) = GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE;
        if (replay) *(DWORD *)(actor + 0xbb4) = pendingJumpRequest;
    }
    /* Let the normal player update dispatch the falling state once. The
     * predecessor and request are scoped to this update, even when the
     * callback table is not consulted by this particular state update. */
    update(player);

    if (extend && base && BridgeRange(base + 0x517034, sizeof(DWORD), FALSE) &&
        *(DWORD *)(base + 0x517034) == (DWORD)(uintptr_t)player &&
        BridgeRange(player, 0xbb8 + sizeof(DWORD), TRUE) && *(DWORD *)player == 0x87d300) {
        if (replay && *(DWORD *)(actor + 0xbb4) == pendingJumpRequest)
            *(DWORD *)(actor + 0xbb4) = 0;
        short afterState = *(short *)((BYTE *)player + 0x3dc);
        short afterPrevious = *(short *)((BYTE *)player + 0x3de);
        if (afterState == GZ_INFINITE_JUMP_DOUBLE_STATE) {
            LONG jumps = InterlockedIncrement(&control->extraJumps);
            if (InterlockedIncrement(&bridge_infinite_jump_logs) <= 64)
                Log("infinite jump: native falling transition accepted extra jump=%ld previous=%d current=%d",
                    (long)jumps, (int)afterPrevious, (int)afterState);
        } else {
            if (afterState == GZ_INFINITE_JUMP_FALLING_STATE &&
                afterPrevious == GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE) {
                /* No transition occurred. Restore only the field we changed. */
                *(short *)((BYTE *)player + 0x3de) = previousBefore;
            }
            InterlockedIncrement(&control->rejectedTransitions);
        }
    }
}

static BOOL BridgeInstallLiveInfiniteJump(void) {
    if (InterlockedCompareExchange(&bridge_infinite_jump_installed, 0, 0)) return TRUE;
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x00400000UL || !BridgeFingerprint()) return FALSE;
    if (!bridge_pogo) {
        Log("infinite jumps unavailable: guarded per-frame player input observer is unavailable");
        return FALSE;
    }

    /* The state-11 callback is a retail PC table entry. The branch signature
     * verifies the normal predecessor check in that exact callback. */
    void **callback = (void **)(uintptr_t)0x008EAD58UL;
    static const BYTE predecessorBranch[] = { 0x83, 0xfa, 0x09, 0x75, 0x17 };
    if (!BridgeRange(callback, sizeof(*callback), FALSE) ||
        *callback != (void *)(uintptr_t)0x004CFDD0UL ||
        !BridgeRange((void *)(uintptr_t)0x004CFE59UL, sizeof(predecessorBranch), FALSE) ||
        memcmp((void *)(uintptr_t)0x004CFE59UL, predecessorBranch, sizeof(predecessorBranch))) {
        Log("infinite jumps unavailable: supported falling-state callback did not match");
        return FALSE;
    }

    WCHAR name[80];
    _snwprintf(name, sizeof(name) / sizeof(name[0]),
        L"Local\\Gizmo86-InfiniteJump-v3-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeInfiniteJumpState), name);
    if (!map || GetLastError() == ERROR_ALREADY_EXISTS) {
        if (map) CloseHandle(map);
        Log("infinite jumps unavailable: v3 control channel could not be created");
        return FALSE;
    }
    BridgeInfiniteJumpState *state = (BridgeInfiniteJumpState *)MapViewOfFile(
        map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(*state));
    if (!state) {
        CloseHandle(map);
        Log("infinite jumps unavailable: control channel could not be mapped");
        return FALSE;
    }
    state->enabled = 0;
    state->hookReady = 0;
    state->extraJumps = 0;
    state->observedAirPresses = 0;
    state->transitionAttempts = 0;
    state->rejectedTransitions = 0;
    state->magic = 0;

    bridge_infinite_jump_state = state;
    bridge_infinite_jump_map = map;
    InterlockedExchange(&state->magic, GZ_INFINITE_JUMP_MAGIC);
    InterlockedExchange(&bridge_infinite_jump_installed, 1);
    Log("infinite jumps armed: guarded player update observer; default=off");
    return TRUE;
}
