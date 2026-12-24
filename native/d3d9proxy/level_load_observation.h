/* Bounded PC load-request observation and opt-in manual Map requests.
 * Source: R00B flat image, base 0x400000; see docs/PC-LOAD-REQUEST-TRACE-2026-11-16.md. */
typedef void (__thiscall *BridgeLevelLoadRequestFn)(void *, DWORD, BYTE);
static BridgeLevelLoadRequestFn bridge_level_load_request_original;
static volatile LONG bridge_level_load_request_sequence;

/* Retail code queues the requested resource through 0x5ED5D0. Observe each
 * direct call site so a load can be attributed to its actual native/VM caller,
 * then forward through the original function without changing its arguments. */
typedef void (__thiscall *BridgeLevelLoadEnqueueFn)(void *, DWORD, BYTE);
static BridgeLevelLoadEnqueueFn bridge_level_load_enqueue_original;
static volatile LONG bridge_level_load_enqueue_sequence;
static BOOL BridgeReadLevelArrivalSelector(DWORD *selector);

static void __attribute__((noinline)) __fastcall BridgeObserveLevelLoadEnqueue(
    void *owner, void *unused, DWORD destination, BYTE transitionFlag) {
    (void)unused;
    LONG sequence = InterlockedIncrement(&bridge_level_load_enqueue_sequence);
    if (sequence <= 128) {
        uintptr_t returnAddress = (uintptr_t)__builtin_return_address(0);
        DWORD caller = returnAddress >= 5 ? (DWORD)(returnAddress - 5) : 0;
        DWORD source = 0, selector = 0;
        BOOL haveSource = owner && BridgeRange((BYTE *)owner + 0x60, sizeof(DWORD), FALSE);
        if (haveSource) source = *(const DWORD *)((const BYTE *)owner + 0x60);
        BOOL haveSelector = BridgeReadLevelArrivalSelector(&selector);
        Log("PC level load enqueue: sequence=%ld tickMs=%llu caller=%08lX callerRva=%08lX source=%08lX destination=%08lX transitionFlag=%u owner=%p selector=%s%08lX; arguments forwarded unchanged",
            (long)sequence, (unsigned long long)GetTickCount64(), (unsigned long)caller,
            caller >= 0x400000 ? (unsigned long)(caller - 0x400000) : 0,
            (unsigned long)source, (unsigned long)destination, (unsigned)transitionFlag, owner,
            haveSelector ? "" : "unavailable/", haveSelector ? (unsigned long)selector : 0);
    }
    bridge_level_load_enqueue_original(owner, destination, transitionFlag);
}

static BOOL BridgePatchLevelLoadCall(BYTE *call, uintptr_t target) {
    DWORD protection, unused;
    if (!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &protection)) return FALSE;
    DWORD relative = (DWORD)(target - ((uintptr_t)call + 5));
    memcpy(call + 1, &relative, sizeof(relative));
    FlushInstructionCache(GetCurrentProcess(), call, 5);
    if (!VirtualProtect(call, 5, protection, &unused))
        Log("PC level load enqueue warning: caller page protection restore failed error=%lu", (unsigned long)GetLastError());
    return TRUE;
}

static void BridgeInstallLevelLoadEnqueueObservation(void) {
    if (bridge_level_load_enqueue_original || (uintptr_t)GetModuleHandleW(NULL) != 0x400000) return;
    static const BYTE enqueueCode[] = {
        0x55,0x8b,0xec,0x51,0x89,0x4d,0xfc,0x8b,0x45,0xfc,0xc6,0x80,0xa0,0x00,0x00,0x00,
        0x01,0x8b,0x4d,0xfc,0x8b,0x55,0x08,0x89,0x91,0xa4,0x00,0x00,0x00,0x8b,0x45,0xfc,
        0x8a,0x4d,0x0c,0x88,0x88,0xa8,0x00,0x00,0x00,0x8b,0xe5,0x5d,0xc2,0x08,0x00
    };
    static const DWORD callSites[] = {
        0x4a09ba,0x4a0a9f,0x4a0b40,0x4a2411,0x4a24f7,0x4a2597,
        0x4a438a,0x4a446f,0x4a4510,0x4a5a5b,0x4a5b41,0x4a5be1,
        0x4a7f14,0x4a7ff9,0x4a8099,0x517e22,0x53e114
    };
    if (!BridgeRange((void *)(uintptr_t)0x5ed5d0, sizeof(enqueueCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5ed5d0, enqueueCode, sizeof(enqueueCode))) {
        Log("PC level load enqueue observation skipped: queue-function signature differs");
        return;
    }
    for (unsigned i = 0; i < sizeof(callSites) / sizeof(callSites[0]); ++i) {
        BYTE *call = (BYTE *)(uintptr_t)callSites[i];
        if (!BridgeRange(call, 5, FALSE) || call[0] != 0xe8) {
            Log("PC level load enqueue observation skipped: caller site %08lX is unreadable or changed",
                (unsigned long)callSites[i]);
            return;
        }
        DWORD relative;
        memcpy(&relative, call + 1, sizeof(relative));
        if ((uintptr_t)(call + 5) + (intptr_t)(int32_t)relative != 0x5ed5d0) {
            Log("PC level load enqueue observation skipped: caller site %08lX no longer calls queue function",
                (unsigned long)callSites[i]);
            return;
        }
    }

    bridge_level_load_enqueue_original = (BridgeLevelLoadEnqueueFn)(uintptr_t)0x5ed5d0;
    unsigned patched = 0;
    for (; patched < sizeof(callSites) / sizeof(callSites[0]); ++patched) {
        BYTE *call = (BYTE *)(uintptr_t)callSites[patched];
        if (!BridgePatchLevelLoadCall(call, (uintptr_t)BridgeObserveLevelLoadEnqueue)) break;
    }
    if (patched != sizeof(callSites) / sizeof(callSites[0])) {
        while (patched > 0) {
            --patched;
            BridgePatchLevelLoadCall((BYTE *)(uintptr_t)callSites[patched], (uintptr_t)0x5ed5d0);
        }
        bridge_level_load_enqueue_original = NULL;
        Log("PC level load enqueue observation skipped: could not patch all validated callers");
        return;
    }
    Log("PC level load enqueue observation installed: %u direct callers, 128-log cap; queue arguments forwarded unchanged",
        (unsigned)(sizeof(callSites) / sizeof(callSites[0])));
}

/* The observer is installed only by the fingerprinted PC bridge. The list
 * layout comes from the preserved PC ModLoader. Accept only ESDResource,
 * confirmed by its constructor in the corresponding R00B image. */
static DWORD *BridgeFindLevelArrivalSelector(void) {
    const DWORD *map = (const DWORD *)(uintptr_t)0x91fe2c;
    if (!BridgeRange(map, sizeof(DWORD), FALSE)) return NULL;
    const DWORD *node = (const DWORD *)(uintptr_t)map[0];
    for (unsigned i = 0; node && i < 4096; ++i) {
        if (!BridgeRange(node, 8 * sizeof(DWORD), FALSE)) return NULL;
        if (node[6] == 0x174cd628) {
            DWORD *value = (DWORD *)(uintptr_t)node[7];
            if (!BridgeRange(value, 3 * sizeof(DWORD), FALSE) || value[0] != 0x8a8ca8)
                return NULL;
            return &value[2];
        }
        const DWORD *next = (const DWORD *)(uintptr_t)node[4];
        if (next == node) return NULL;
        node = next;
    }
    return NULL;
}

static BOOL BridgeReadLevelArrivalSelector(DWORD *selector) {
    const DWORD *value = BridgeFindLevelArrivalSelector();
    if (!value) return FALSE;
    *selector = *value;
    return TRUE;
}

static BOOL BridgeManualLevelRouteKnown(DWORD source, DWORD destination, DWORD selector) {
    if (!destination || source == destination || destination == 0x050bf177 || destination == 0xe0f109cc)
        return FALSE;
    static const struct { DWORD source, destination, selector; } routes[] = {
#define LEVEL_ROUTE(source, destination, selector, experimental, label) {source, destination, selector},
#include "pc_manual_level_routes.inc"
#undef LEVEL_ROUTE
    };
    for (unsigned i = 0; i < sizeof(routes) / sizeof(routes[0]); ++i)
        if ((!routes[i].source || routes[i].source == source) &&
            routes[i].destination == destination && routes[i].selector == selector)
            return TRUE;
    return FALSE;
}

static const BYTE *BridgeManualLevelPlayer(BYTE *base) {
    const DWORD *lifecycle = (const DWORD *)(base + 0x51062c);
    const DWORD *slot = (const DWORD *)(base + 0x517034);
    if (!BridgeRange(lifecycle, 8, FALSE) || lifecycle[0] != 0x2c || lifecycle[1] != 0x2c ||
        !BridgeRange(slot, sizeof(*slot), FALSE) || !*slot) return NULL;
    const DWORD *actor = (const DWORD *)(uintptr_t)*slot;
    if (!BridgeRange(actor, 0x10, FALSE)) return NULL;
    // The spirit constructors in the matching PC image install these vtables.
    switch (actor[0]) {
        case 0x87d300: // Harry
        case 0x891358: // Monkey
        case 0x8916d8: // Penguin
        case 0x891a78: // Scorpion
            return (const BYTE *)actor;
        default: return NULL;
    }
}

/* One-shot request published by the Map page. Called from the same
 * game-thread keyboard poll used for live inventory operations. */
typedef struct {
    uint64_t creation, expiry;
    DWORD source, destination, selector, version;
} BridgeLevelCommand;

static BOOL BridgeReadLevelCommand(BridgeLevelCommand *request, BOOL startup) {
    WCHAR directory[MAX_PATH], leaf[80], path[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return FALSE;
    int length = _snwprintf(leaf, 80, L"gizmo86-live-level-%lu.%ls", (unsigned long)GetCurrentProcessId(),
        startup ? L"new-game" : L"request");
    if (length < 0 || length >= 80 || !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) return FALSE;
    HANDLE file = CreateFileW(path, GENERIC_READ | DELETE, 0, NULL, OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_DELETE_ON_CLOSE, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD count = 0;
    BY_HANDLE_FILE_INFORMATION info;
    BOOL valid = GetFileInformationByHandle(file, &info) &&
        !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
        info.nFileSizeHigh == 0 && info.nFileSizeLow == sizeof(*request) &&
        ReadFile(file, request, sizeof(*request), &count, NULL) && count == sizeof(*request);
    CloseHandle(file);
    if (!valid) return FALSE;

    FILETIME creation, exit, kernel, user, clock;
    GetSystemTimeAsFileTime(&clock);
    uint64_t current = BridgeInventoryFileTime(clock);
    return GetProcessTimes(GetCurrentProcess(), &creation, &exit, &kernel, &user) &&
        request->creation == BridgeInventoryFileTime(creation) &&
        request->expiry > current && request->expiry - current <= (startup ? 600000000ULL : 100000000ULL);
}

static BOOL bridge_supai_world_poll_installed;
static void BridgeProcessManualLevelRequest(BOOL worldPoll) {
    static DWORD lastPoll;
    DWORD now = GetTickCount();
    BYTE *owner = (BYTE *)(uintptr_t)0x917028;
    if (!bridge_level_load_enqueue_original || !bridge_level_load_request_original ||
        (DWORD)(now - lastPoll) < 250 || !BridgeRange(owner, 0xa9, TRUE)) return;
    DWORD active = *(DWORD *)(owner + 0x60);
    BOOL supai = active == 0x99885996;
    if (worldPoll != (supai && bridge_supai_world_poll_installed)) return;
    if (owner[0xa0] || owner[0x5c] || (supai && (owner[0x30] || owner[0xaa]))) return;
    lastPoll = now;
    BridgeLevelCommand request;
    if (!BridgeReadLevelCommand(&request, FALSE)) return;

    DWORD source = request.source, destination = request.destination;
    BOOL known = source && request.version == 2 && BridgeManualLevelRouteKnown(source, destination, request.selector);
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    const BYTE *actor = (uintptr_t)base == 0x400000 ? BridgeManualLevelPlayer(base) : NULL;
    const DWORD *levelController = *(const DWORD **)(owner + 4);
    const DWORD *world = actor ? *(const DWORD **)(actor + 0x0c) : NULL;
    if (supai && BridgeRange(levelController, sizeof(*levelController), FALSE))
        world = (const DWORD *)(uintptr_t)levelController[0]; // Global_GetWorld at 0x5eb5f0
    if (!known || active != source || (!actor && !supai)) {
        Log("PC manual level request rejected: route, gameplay or load queue changed");
        return;
    }
    DWORD *selector = BridgeFindLevelArrivalSelector();
    if (!BridgeRange(world, 0x10, FALSE) || world[0] != 0x8a5d08 || world[3] != source ||
        !selector || !BridgeRange(selector, sizeof(*selector), TRUE)) {
        Log("PC manual level request rejected: active world or arrival selector unavailable");
        return;
    }
    *selector = request.selector;
    bridge_level_load_enqueue_original(owner, destination, 1);
    Log("PC manual level request queued: source=%08lX destination=%08lX selector=%08lX",
        (unsigned long)source, (unsigned long)destination, (unsigned long)request.selector);
}

static void __fastcall BridgeManualNewGame(void *owner, void *unused, DWORD destination, BYTE transitionFlag) {
    (void)unused;
    BridgeLevelCommand request;
    BOOL stockStart = (uintptr_t)owner == 0x917028 && destination == 0x99885996 &&
        transitionFlag == 0;
    if (stockStart)
        Log("PC New Game start entered: tick=%lu stockDestination=%08lX",
            (unsigned long)GetTickCount(), (unsigned long)destination);
    if (stockStart && BridgeReadLevelCommand(&request, TRUE) && request.version == 2 && !request.source &&
        BridgeManualLevelRouteKnown(0, request.destination, request.selector)) {
        DWORD *selector = BridgeFindLevelArrivalSelector();
        BOOL selectorSet = selector && BridgeRange(selector, sizeof(*selector), TRUE);
        if (selectorSet) *selector = request.selector;
        destination = request.destination;
        Log("PC New Game start selected: destination=%08lX selector=%08lX written=%d",
            (unsigned long)destination, (unsigned long)request.selector, selectorSet);
    }
    BridgeTimingObserveLoad(owner, destination);
    bridge_level_load_request_original(owner, destination, transitionFlag);
}

static void __fastcall BridgeManualWorldPoll(void *owner, void *unused) {
    (void)unused;
    if ((uintptr_t)owner == 0x917028) BridgeProcessManualLevelRequest(TRUE);
    ((void (__thiscall *)(void *))(uintptr_t)0x5ecb30)(owner);
    BridgeTimingObserveWorld(owner);
}

typedef void (__thiscall *BridgeFrontEndMessageFn)(void *, DWORD, DWORD);
static BridgeFrontEndMessageFn bridge_front_end_message_original;
static volatile LONG bridge_front_end_message_samples;

static void __fastcall BridgeObserveFrontEndMessage(void *owner, void *unused, DWORD message, DWORD argument) {
    (void)unused;
    if (message <= 2 && InterlockedIncrement(&bridge_front_end_message_samples) <= 32 &&
        BridgeRange(owner, 0x1c, FALSE)) {
        const BYTE *state = (const BYTE *)owner;
        Log("PC front-end message: tick=%lu message=%lu argument=%08lX phase=%lu type=%lu",
            (unsigned long)GetTickCount(), (unsigned long)message, (unsigned long)argument,
            (unsigned long)*(const DWORD *)(state + 0x10), (unsigned long)*(const DWORD *)(state + 0x18));
    }
    bridge_front_end_message_original(owner, message, argument);
}

static void BridgeInstallFrontEndMessages(void) {
    static const BYTE code[] = {
        0x55,0x8b,0xec,0x83,0xec,0x08,0x89,0x4d,0xfc,0x8b,0x45,0x08,0x89,0x45,0xf8,
        0x83,0x7d,0xf8,0x00,0x74,0x0e,0x83,0x7d,0xf8,0x01,0x74,0x14,0x83,0x7d,0xf8,0x02,0x74,0x20
    };
    void **slot = (void **)(uintptr_t)0x877458;
    void *target = (void *)(uintptr_t)0x48b060;
    if (bridge_front_end_message_original || !BridgeRange(slot, sizeof(*slot), FALSE) ||
        *slot != target || !BridgeRange(target, sizeof(code), FALSE) ||
        memcmp(target, code, sizeof(code))) return;
    DWORD protection, unused;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) return;
    bridge_front_end_message_original = (BridgeFrontEndMessageFn)target;
    InterlockedExchangePointer((PVOID volatile *)slot, (PVOID)BridgeObserveFrontEndMessage);
    BOOL restored = VirtualProtect(slot, sizeof(*slot), protection, &unused);
    Log("PC front-end message observer installed: protectionRestored=%d", restored ? 1 : 0);
}

static void BridgeInstallManualLevelSites(void) {
    BridgeInstallFrontEndMessages();
    static const BYTE newGame[] = {
        0x6a,0x00,0x68,0x96,0x59,0x88,0x99,0x8b,0x4d,0xdc,0xe8,0x9e,0x00,0x00,0x00,
    };
    BYTE *startup = (BYTE *)(uintptr_t)0x5eb9ed;
    if (BridgeRange(startup - 10, sizeof(newGame), FALSE) && !memcmp(startup - 10, newGame, sizeof(newGame)) &&
        BridgePatchLevelLoadCall(startup, (uintptr_t)BridgeManualNewGame))
        Log("PC New Game start selector installed at the stock Supai startup call");

    static const DWORD sites[] = {0x517a5c,0x517a6d,0x517ba1,0x5180d8,0x519b5e,0x519b71};
    static const BYTE owner[] = {0xb9,0x28,0x70,0x91,0x00,0xe8};
    static const BYTE update[] = {0x55,0x8b,0xec,0x83,0xec,0x34,0x89,0x4d,0xd4,0x8b,0x45,0xd4};
    const BYTE *original = (const BYTE *)(uintptr_t)0x5ecb30;
    if (!BridgeRange(original, sizeof(update), FALSE) || memcmp(original, update, sizeof(update))) return;
    for (unsigned i = 0; i < sizeof(sites) / sizeof(sites[0]); ++i) {
        BYTE *call = (BYTE *)(uintptr_t)sites[i];
        if (!BridgeRange(call - 5, 10, FALSE) || memcmp(call - 5, owner, sizeof(owner))) continue;
        DWORD relative;
        memcpy(&relative, call + 1, sizeof(relative));
        if ((uintptr_t)(call + 5) + (intptr_t)(int32_t)relative == (uintptr_t)original &&
            BridgePatchLevelLoadCall(call, (uintptr_t)BridgeManualWorldPoll))
            bridge_supai_world_poll_installed = TRUE;
    }
    if (bridge_supai_world_poll_installed) Log("PC opening Supai load polling installed on the world-update path");
}

static void __fastcall BridgeObserveLevelLoadRequest(void *owner, void *unused, DWORD destination, BYTE transitionFlag) {
    (void)unused;
    BridgeTimingObserveLoad(owner, destination);
    LONG sequence = InterlockedIncrement(&bridge_level_load_request_sequence);
    if (sequence <= 128) {
        LARGE_INTEGER stamp, frequency;
        QueryPerformanceCounter(&stamp);
        QueryPerformanceFrequency(&frequency);
        Log("PC level load request: sequence=%ld qpc=%lld frequency=%lld tickMs=%llu destination=%08lX transitionFlag=%u owner=%p; arguments forwarded unchanged",
            (long)sequence, (long long)stamp.QuadPart, (long long)frequency.QuadPart,
            (unsigned long long)GetTickCount64(), (unsigned long)destination,
            (unsigned)transitionFlag, owner);
        const DWORD *source = (const DWORD *)((const BYTE *)owner + 0x60);
        DWORD selector = 0;
        if (owner && BridgeRange(source, sizeof(DWORD), FALSE)) {
            if (BridgeReadLevelArrivalSelector(&selector))
                Log("PC level arrival candidate: sequence=%ld source=%08lX destination=%08lX selector=%08lX",
                    (long)sequence, (unsigned long)*source, (unsigned long)destination, (unsigned long)selector);
            else
                Log("PC level arrival candidate: sequence=%ld source=%08lX destination=%08lX selector=unavailable",
                    (long)sequence, (unsigned long)*source, (unsigned long)destination);
        }
    }
    bridge_level_load_request_original(owner, destination, transitionFlag);
}
static void BridgeInstallLevelLoadRequestObservation(void) {
    if ((uintptr_t)GetModuleHandleW(NULL) != 0x400000) return;
    BridgeInstallLevelLoadEnqueueObservation();
    if (bridge_level_load_request_original) return;
    static const BYTE callBlock[] = {
        0x8b,0x45,0xd4,0x8a,0x88,0xa8,0x00,0x00,0x00,0x51,0x8b,0x55,0xd4,0x8b,0x82,0xa4,
        0x00,0x00,0x00,0x50,0x8b,0x4d,0xd4,0xe8,0x1b,0xee,0xff,0xff,0x8b,0x4d,0xd4,0xc6,
        0x81,0xa0,0x00,0x00,0x00,0x00,
    };
    static const BYTE loaderCode[] = {
        0x55,0x8b,0xec,0x83,0xec,0x0c,0x89,0x4d,0xf4,0x8b,0x45,0xf4,0x83,0x78,0x78,0x00,
        0x74,0x39,0x8b,0x4d,0xf4,0x8b,0x51,0x78,0x8b,0x82,0x3c,0x09,0x00,0x00,0x89,0x45,
        0xfc,0x83,0x7d,0xfc,0x00,0x74,0x24,0x8b,0x4d,0xf4,0x0f,0xb6,0x51,0x31,0x85,0xd2,
        0x74,0x19,0x8b,0x45,0xf4,0x8b,0x48,0x78,0x8b,0x91,0x3c,0x09,0x00,0x00,0x89,0x55,
        0xf8,0x6a,0x00,0x8b,0x4d,0xf8,0xe8,0xb5,0xab,0xf1,0xff,0x8b,0x45,0xf4,0x8b,0x4d,
        0x08,0x89,0x48,0x60,0x8b,0x55,0xf4,0xc6,0x42,0x5c,0x01,0x8b,0x45,0xf4,0xc7,0x40,
        0x58,0x00,0x00,0x00,0x00,0x8b,0x4d,0xf4,0xc7,0x41,0x4c,0x01,0x00,0x00,0x00,0x8b,
        0x55,0xf4,0xc6,0x42,0x50,0x00,0x8b,0x45,0xf4,0xc7,0x40,0x68,0x00,0x00,0x00,0x00,
        0x6a,0x00,0x6a,0x00,0x68,0x3e,0xb5,0x54,0xf2,0x68,0xfa,0x6d,0x3a,0x26,0xb9,0x40,
        0xa9,0x91,0x00,0xe8,0xd8,0x31,0x03,0x00,0x0f,0xb6,0x4d,0x0c,0x85,0xc9,0x74,0x3e,
        0x6a,0x00,0x68,0x00,0x00,0x80,0x3f,0x68,0x78,0x1c,0x14,0x2f,0x6a,0x00,0x8b,0x15,
        0xac,0xf0,0x90,0x00,0x8b,0x02,0x8b,0x0d,0xac,0xf0,0x90,0x00,0xff,0x50,0x28,0x50,
        0x8b,0x0d,0xac,0xf0,0x90,0x00,0x8b,0x11,0x8b,0x0d,0xac,0xf0,0x90,0x00,0xff,0x52,
        0x2c,0x6a,0x01,0x8b,0x0d,0xc4,0xf0,0x90,0x00,0xe8,0x52,0x96,0xe8,0xff,0x33,0xc0,
        0x74,0x18,0xb9,0x01,0x00,0x00,0x00,0x85,0xc9,0x74,0x02,0xeb,0x0d,0x68,0x2c,0x27,
        0x8a,0x00,0xe8,0xd9,0x61,0xe1,0xff,0x83,0xc4,0x04,0xe8,0xb1,0x7e,0xff,0xff,0x33,
        0xd2,0x74,0x0a,0xb9,0x48,0x78,0x91,0x00,0xe8,0x43,0xbf,0x02,0x00,0x8b,0xe5,0x5d,
        0xc2,0x08,0x00,
    };
    BYTE *call = (BYTE *)(uintptr_t)0x5ecc70;
    if (!BridgeRange((void *)(uintptr_t)0x5ecc59, sizeof(callBlock), FALSE) ||
        memcmp((void *)(uintptr_t)0x5ecc59, callBlock, sizeof(callBlock)) ||
        !BridgeRange((void *)(uintptr_t)0x5eba90, sizeof(loaderCode), FALSE) ||
        memcmp((void *)(uintptr_t)0x5eba90, loaderCode, sizeof(loaderCode))) {
        Log("PC level load observation skipped: call/loader signatures differ");
        return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &protection)) return;
    bridge_level_load_request_original = (BridgeLevelLoadRequestFn)(uintptr_t)0x5eba90;
    DWORD relative = (DWORD)((uintptr_t)BridgeObserveLevelLoadRequest - ((uintptr_t)call + 5));
    memcpy(call + 1, &relative, sizeof(relative));
    FlushInstructionCache(GetCurrentProcess(), call, 5);
    BOOL restored = VirtualProtect(call, 5, protection, &unused);
    Log("PC level load request observation installed: unchanged destination/flag, 128-log cap; protectionRestored=%d",
        restored ? 1 : 0);
    BridgeInstallManualLevelSites();
}
