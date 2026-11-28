/* Guarded PC infinite-jump extension. Extends the retail falling-to-double-jump
 * transition only for the current player and only when the native Jump request is nonzero.
 * The prior prototype forced a grounded byte and is intentionally retired. */
#define GZ_INFINITE_JUMP_MAGIC 0x47384a32L
#define GZ_INFINITE_JUMP_FALLING_STATE 11
#define GZ_INFINITE_JUMP_DOUBLE_STATE 27
#define GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE 9

typedef struct {
    volatile LONG magic;
    volatile LONG enabled;
    volatile LONG hookReady;
    volatile LONG extraJumps;
} BridgeInfiniteJumpState;

typedef void (__thiscall *BridgeInfiniteJumpFallingFn)(void *);
static BridgeInfiniteJumpFallingFn bridge_infinite_jump_falling_original;
static BridgeInfiniteJumpState *bridge_infinite_jump_state;
static HANDLE bridge_infinite_jump_map;
static volatile LONG bridge_infinite_jump_installed;
static volatile LONG bridge_infinite_jump_logs;
static DWORD bridge_infinite_jump_player_address;
static BOOL bridge_infinite_jump_request_was_down;
static volatile LONG bridge_infinite_jump_input_sampler_ready;
static BOOL bridge_infinite_jump_pending_request;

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
        bridge_infinite_jump_pending_request = FALSE;
    }
    BOOL jumpRequestDown = *(DWORD *)(player + 0xbb4) != 0;
    short currentState = *(short *)(player + 0x3dc);
    BOOL supportedAirState = currentState == GZ_INFINITE_JUMP_FALLING_STATE ||
        currentState == GZ_INFINITE_JUMP_DOUBLE_STATE;
    BridgeInfiniteJumpState *control = bridge_infinite_jump_state;
    BOOL enabled = control &&
        InterlockedCompareExchange(&control->magic, 0, 0) == GZ_INFINITE_JUMP_MAGIC &&
        InterlockedCompareExchange(&control->enabled, 0, 0) != 0;
    if (!supportedAirState || !enabled || player == bridge_pogo_actor)
        bridge_infinite_jump_pending_request = FALSE;
    else if (!newPlayer && jumpRequestDown && !bridge_infinite_jump_request_was_down)
        bridge_infinite_jump_pending_request = TRUE;
    bridge_infinite_jump_request_was_down = jumpRequestDown;
    InterlockedExchange(&bridge_infinite_jump_input_sampler_ready, 1);
    if (control) InterlockedExchange(&control->hookReady, 1);
}

static void __fastcall BridgeInfiniteJumpFalling(void *player, void *unused) {
    (void)unused;
    BridgeInfiniteJumpState *control = bridge_infinite_jump_state;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    BOOL currentPlayer = base && BridgeRange(base + 0x517034, sizeof(DWORD), FALSE) &&
        *(DWORD *)(base + 0x517034) == (DWORD)(uintptr_t)player;
    BOOL validPlayer = currentPlayer && player && BridgeRange(player, 0xbb8 + sizeof(DWORD), TRUE) &&
        *(DWORD *)player == 0x87d300;
    BOOL pendingJumpRequest = FALSE;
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
    BOOL extend = enabled && validPlayer && player != bridge_pogo_actor &&
        *(short *)((BYTE *)player + 0x3dc) == GZ_INFINITE_JUMP_FALLING_STATE &&
        *(short *)((BYTE *)player + 0x3de) == GZ_INFINITE_JUMP_DOUBLE_STATE &&
        pendingJumpRequest && *(DWORD *)((BYTE *)player + 0xbb4) != 0;
    /* Consume at the next eligible falling callback even if Jump has already
     * been released. That prevents one old press from leaking into a later fall. */
    if (validPlayer && *(short *)((BYTE *)player + 0x3dc) == GZ_INFINITE_JUMP_FALLING_STATE &&
        *(short *)((BYTE *)player + 0x3de) == GZ_INFINITE_JUMP_DOUBLE_STATE)
        bridge_infinite_jump_pending_request = FALSE;
    short previousBefore = extend ? *(short *)((BYTE *)player + 0x3de) : 0;

    /* State 11 normally accepts this press only after state 9. Temporarily
     * present that expected predecessor; the game's state setter records the
     * real current state (11) when it accepts state 27. */
    if (extend) *(short *)((BYTE *)player + 0x3de) = GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE;
    bridge_infinite_jump_falling_original(player);

    if (extend && BridgeRange(player, 0x3e0, TRUE) && *(DWORD *)player == 0x87d300) {
        short afterState = *(short *)((BYTE *)player + 0x3dc);
        short afterPrevious = *(short *)((BYTE *)player + 0x3de);
        if (afterState == GZ_INFINITE_JUMP_DOUBLE_STATE) {
            LONG jumps = InterlockedIncrement(&control->extraJumps);
            if (InterlockedIncrement(&bridge_infinite_jump_logs) <= 64)
                Log("infinite jump: native falling transition accepted extra jump=%ld previous=%d current=%d",
                    (long)jumps, (int)afterPrevious, (int)afterState);
        } else if (afterState == GZ_INFINITE_JUMP_FALLING_STATE &&
                   afterPrevious == GZ_INFINITE_JUMP_NORMAL_PREVIOUS_STATE) {
            /* No transition occurred. Restore only the field we changed. */
            *(short *)((BYTE *)player + 0x3de) = previousBefore;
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
        L"Local\\Gizmo86-InfiniteJump-v2-%lu", (unsigned long)GetCurrentProcessId());
    HANDLE map = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE,
        0, sizeof(BridgeInfiniteJumpState), name);
    if (!map || GetLastError() == ERROR_ALREADY_EXISTS) {
        if (map) CloseHandle(map);
        Log("infinite jumps unavailable: v2 control channel could not be created");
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
    state->magic = 0;

    DWORD protection, unused;
    if (!VirtualProtect(callback, sizeof(*callback), PAGE_READWRITE, &protection)) {
        UnmapViewOfFile(state);
        CloseHandle(map);
        Log("infinite jumps unavailable: state callback could not be protected");
        return FALSE;
    }
    bridge_infinite_jump_falling_original = (BridgeInfiniteJumpFallingFn)*callback;
    bridge_infinite_jump_state = state;
    bridge_infinite_jump_map = map;
    InterlockedExchangePointer((PVOID volatile *)callback, (PVOID)BridgeInfiniteJumpFalling);
    BOOL restored = VirtualProtect(callback, sizeof(*callback), protection, &unused);
    InterlockedExchange(&state->magic, GZ_INFINITE_JUMP_MAGIC);
    InterlockedExchange(&bridge_infinite_jump_installed, 1);
    Log("infinite jumps armed: waiting for the per-frame player input observer; default=off; protectionRestored=%d",
        restored ? 1 : 0);
    return TRUE;
}
