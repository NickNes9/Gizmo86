/* One-shot, game-thread character refresh requests from Gizmo. The outer
 * engine bridge calls this only after its exact executable fingerprint and
 * keyboard-poll signatures have been accepted. */
#include <stdint.h>
#include <wchar.h>

#define BRIDGE_LIVE_REQUEST_HEADER "GIZMO86LIVE1\n"

static DWORD bridge_live_character_last_poll;
static DWORD bridge_live_character_maintain_last_poll;
static uint32_t bridge_live_character_target_key;

static BOOL BridgeLiveJoinPath(const WCHAR *directory, const WCHAR *leaf,
                               WCHAR *output, SIZE_T capacity) {
    SIZE_T directoryLength = wcslen(directory), leafLength = wcslen(leaf);
    if (!directoryLength || directoryLength + 1 + leafLength >= capacity) return FALSE;
    memcpy(output, directory, directoryLength * sizeof(WCHAR));
    output[directoryLength] = L'\\';
    memcpy(output + directoryLength + 1, leaf, (leafLength + 1) * sizeof(WCHAR));
    return TRUE;
}

static BOOL BridgeLiveGameDirectory(WCHAR *directory, SIZE_T capacity) {
    WCHAR executable[MAX_PATH];
    DWORD length = GetModuleFileNameW(NULL, executable, MAX_PATH);
    if (!length || length >= MAX_PATH) return FALSE;
    WCHAR *separator = wcsrchr(executable, L'\\');
    if (!separator || separator == executable) return FALSE;
    *separator = L'\0';
    SIZE_T directoryLength = wcslen(executable);
    if (!directoryLength || directoryLength >= capacity) return FALSE;
    memcpy(directory, executable, (directoryLength + 1) * sizeof(WCHAR));
    return TRUE;
}

static int BridgeLiveHexDigit(char value) {
    if (value >= '0' && value <= '9') return value - '0';
    if (value >= 'a' && value <= 'f') return value - 'a' + 10;
    if (value >= 'A' && value <= 'F') return value - 'A' + 10;
    return -1;
}

static BOOL BridgeLiveIdIsHex(const WCHAR *id) {
    for (unsigned index = 0; index < 32; ++index) {
        WCHAR c = id[index];
        if (!((c >= L'0' && c <= L'9') || (c >= L'a' && c <= L'f') ||
              (c >= L'A' && c <= L'F'))) return FALSE;
    }
    return id[32] == L'\0';
}

static BOOL BridgeLiveWriteResult(const WCHAR *directory, DWORD processId,
                                  const WCHAR *id, const char *status) {
    WCHAR leaf[MAX_PATH], temporary[MAX_PATH], result[MAX_PATH];
    int count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-character-%lu-%ls.result",
                           (unsigned long)processId, id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, result, MAX_PATH))
        return FALSE;
    count = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-character-%lu-%ls.result.tmp",
                       (unsigned long)processId, id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH))
        return FALSE;

    char body[96];
    int bodyLength = _snprintf(body, sizeof(body), BRIDGE_LIVE_REQUEST_HEADER "%ls\n%s\n", id, status);
    if (bodyLength < 0 || (SIZE_T)bodyLength >= sizeof(body)) return FALSE;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)bodyLength, &written, NULL) &&
              written == (DWORD)bodyLength && FlushFileBuffers(file);
    CloseHandle(file);
    if (!ok || !MoveFileExW(temporary, result,
                            MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(temporary);
        return FALSE;
    }
    return TRUE;
}

static BOOL BridgeLiveUsesNicoleCharacter(uint32_t key) {
    return key == 0x7BBEDDE3u || key == 0xC140A75Eu || key == 0xFD2D7939u ||
           key == 0x8A2A49AFu || key == 0x83C118D3u || key == 0xFA40BD20u ||
           key == 0x68706640u || key == 0x0954D8DFu;
}

/* Nicole variants and Micah use the Nicole-as-Harry rig as their source layout.
   Some live appearance swaps retain Harry's 76-channel pose component; the
   retarget matcher allows that compatible carrier while keeping Nicole's rig
   as the profile's source/rest layout. */
static BOOL BridgeLiveUsesNicoleRig(uint32_t key) {
    return BridgeLiveUsesNicoleCharacter(key);
}

static BOOL BridgeLiveSetCharacterFlags(BYTE *base, uint32_t key) {
    BYTE *nicole = base + 0x50DA18;
    BYTE *nativeOutfit = base + 0x50DA19;
    BYTE *oldSchool = base + 0x50DA1F;
    if (!BridgeRange(nicole, 1, TRUE) || !BridgeRange(nativeOutfit, 1, TRUE) ||
        !BridgeRange(oldSchool, 1, TRUE)) return FALSE;
    *nicole = BridgeLiveUsesNicoleCharacter(key) ? 1 : 0;
    *nativeOutfit = key == 0x182A7689u ? 1 : 0;
    *oldSchool = key == 0xBF8D2C68u ? 1 : 0;
    return TRUE;
}

static BOOL BridgeLiveRefreshCharacter(BYTE *base, uint32_t key) {
    DWORD *actorPointer = (DWORD *)(base + 0x517034);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE)) return FALSE;
    DWORD actorAddress = *actorPointer;
    if (!actorAddress) return BridgeLiveSetCharacterFlags(base, key);

    BYTE *actor = (BYTE *)(uintptr_t)actorAddress;
    if (!BridgeRange(actor, 0x2F8, TRUE) || *(DWORD *)actor != 0x87D300u) return FALSE;
    DWORD oldKey = *(DWORD *)(actor + 0x130);
    DWORD resourceAddress = *(DWORD *)(actor + 0x1B4);
    if (resourceAddress) {
        BYTE *resource = (BYTE *)(uintptr_t)resourceAddress;
        if (!BridgeRange(resource, 0x68, FALSE) || *(DWORD *)resource != 0x8A5B4Cu ||
            *(DWORD *)(resource + 0x0C) != oldKey) return FALSE;
    }

    if (oldKey != key || !resourceAddress) {
        /* These are the same actor fields and refresh method used by all three
         * verified character-choice blocks during normal player construction. */
        *(DWORD *)(actor + 0x2F4) = key;
        *(DWORD *)(actor + 0x12C) = key;
        typedef void (__thiscall *RefreshCharacterFn)(void *, uint32_t);
        RefreshCharacterFn refresh = (RefreshCharacterFn)(uintptr_t)(base + 0x20F770);
        refresh(actor, key);
    }

    DWORD actualKey = *(DWORD *)(actor + 0x130);
    DWORD actualResourceAddress = *(DWORD *)(actor + 0x1B4);
    if (actualKey != key || !actualResourceAddress) return FALSE;
    BYTE *actualResource = (BYTE *)(uintptr_t)actualResourceAddress;
    if (!BridgeRange(actualResource, 0x68, FALSE) || *(DWORD *)actualResource != 0x8A5B4Cu ||
        *(DWORD *)(actualResource + 0x0C) != key) return FALSE;
    return BridgeLiveSetCharacterFlags(base, key);
}

/* Retain experimental character choices across area transitions. Refresh only after
 * the current actor resource is self-consistent, so half-built actors are ignored. */
static BOOL BridgeLiveMaintainCharacterSelection(void) {
    DWORD now = GetTickCount();
    if (!bridge_live_character_target_key ||
        (DWORD)(now - bridge_live_character_maintain_last_poll) < 250) return FALSE;
    bridge_live_character_maintain_last_poll = now;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000) return FALSE;
    DWORD *actorPointer = (DWORD *)(base + 0x517034);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) || !*actorPointer) return FALSE;
    DWORD actorAddress = *actorPointer;
    BYTE *actor = (BYTE *)(uintptr_t)actorAddress;
    if (!BridgeRange(actor, 0x2F8, TRUE) || *(DWORD *)actor != 0x87D300u) return FALSE;

    DWORD oldKey = *(DWORD *)(actor + 0x130);
    DWORD resourceAddress = *(DWORD *)(actor + 0x1B4);
    if (!resourceAddress) return FALSE;
    BYTE *resource = (BYTE *)(uintptr_t)resourceAddress;
    if (!BridgeRange(resource, 0x68, FALSE) || *(DWORD *)resource != 0x8A5B4Cu ||
        *(DWORD *)(resource + 0x0C) != oldKey) return FALSE;
    if (oldKey == bridge_live_character_target_key) return TRUE;

    if (!BridgeLiveRefreshCharacter(base, bridge_live_character_target_key)) return FALSE;
    Log("live character selection restored after actor recreation: old=%08lx new=%08lx actor=%08lx",
        (unsigned long)oldKey, (unsigned long)bridge_live_character_target_key,
        (unsigned long)actorAddress);
    return TRUE;
}

static BOOL BridgeLivePlayerReady(BYTE *base) {
    BYTE *lifecycle = base + 0x51062C;
    if (!BridgeRange(lifecycle, 8, FALSE) ||
        *(DWORD *)lifecycle != 0x2C || *(DWORD *)(lifecycle + 4) != 0x2C) return FALSE;

    DWORD *actorPointer = (DWORD *)(base + 0x517034);
    if (!BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) || !*actorPointer) return FALSE;
    BYTE *actor = (BYTE *)(uintptr_t)*actorPointer;
    return BridgeRange(actor, 0x2F8, TRUE) && *(DWORD *)actor == 0x87D300u;
}

static void BridgeProcessLiveCharacterRequest(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_live_character_last_poll) < 250) return;
    bridge_live_character_last_poll = now;

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !BridgeLivePlayerReady(base)) return;
    WCHAR directory[MAX_PATH], pattern[MAX_PATH], prefix[80];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int count = _snwprintf(prefix, 80, L"gizmo86-live-character-%lu-",
                           (unsigned long)GetCurrentProcessId());
    if (count < 0 || count >= 80) return;
    WCHAR wildcard[MAX_PATH];
    count = _snwprintf(wildcard, MAX_PATH, L"%ls*.request", prefix);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, wildcard, pattern, MAX_PATH)) return;

    WIN32_FIND_DATAW found;
    HANDLE search = FindFirstFileW(pattern, &found);
    if (search == INVALID_HANDLE_VALUE) return;
    FindClose(search);
    SIZE_T prefixLength = wcslen(prefix);
    SIZE_T nameLength = wcslen(found.cFileName);
    if (nameLength != prefixLength + 32 + 8 ||
        wcsncmp(found.cFileName, prefix, prefixLength) != 0) return;
    WCHAR id[33];
    memcpy(id, found.cFileName + prefixLength, 32 * sizeof(WCHAR));
    id[32] = L'\0';
    if (!BridgeLiveIdIsHex(id) || wcscmp(found.cFileName + prefixLength + 32, L".request") != 0) return;

    WCHAR pending[MAX_PATH], workingLeaf[MAX_PATH], working[MAX_PATH];
    if (!BridgeLiveJoinPath(directory, found.cFileName, pending, MAX_PATH)) return;
    count = _snwprintf(workingLeaf, MAX_PATH, L"gizmo86-live-character-%lu-%ls.processing",
                       (unsigned long)GetCurrentProcessId(), id);
    if (count < 0 || count >= MAX_PATH || !BridgeLiveJoinPath(directory, workingLeaf, working, MAX_PATH) ||
        !MoveFileW(pending, working)) return;

    char body[96]; DWORD bytesRead = 0;
    HANDLE file = CreateFileW(working, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    BOOL readOk = file != INVALID_HANDLE_VALUE && ReadFile(file, body, sizeof(body) - 1, &bytesRead, NULL);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
    if (readOk) body[bytesRead] = '\0';

    const char *status = "REJECTED";
    uint32_t key = 0;
    BOOL valid = readOk && bytesRead == 13 + 32 + 1 + 8 + 1 &&
                 !memcmp(body, BRIDGE_LIVE_REQUEST_HEADER, 13) && body[45] == '\n' &&
                 body[54] == '\n' && body[55] == '\0';
    if (valid) {
        char requestId[33];
        memcpy(requestId, body + 13, 32); requestId[32] = '\0';
        for (unsigned index = 0; valid && index < 32; ++index) {
            if (BridgeLiveHexDigit(requestId[index]) < 0) valid = FALSE;
        }
        for (unsigned index = 0; valid && index < 32; ++index) {
            char expected = (char)id[index];
            char actual = requestId[index];
            if (expected >= 'A' && expected <= 'F') expected = (char)(expected - 'A' + 'a');
            if (actual >= 'A' && actual <= 'F') actual = (char)(actual - 'A' + 'a');
            if (expected != actual) valid = FALSE;
        }
        for (unsigned index = 0; valid && index < 8; ++index) {
            int digit = BridgeLiveHexDigit(body[46 + index]);
            if (digit < 0) valid = FALSE;
            else key = (key << 4) | (uint32_t)digit;
        }
    }

    if (valid && !(key == 0xC9252A08u || key == 0x7BBEDDE3u ||
                   key == 0x182A7689u || key == 0xBF8D2C68u ||
                   key == 0x94DB2F98u ||
                   key == 0xC140A75Eu || key == 0xFD2D7939u ||
                   key == 0x8A2A49AFu || key == 0x83C118D3u ||
                   key == 0xFA40BD20u || key == 0x68706640u ||
                   key == 0xE27FA508u || key == 0x712CB2E9u ||
                   key == 0xEA2B4CFCu || key == 0xB6973A6Fu ||
                   key == 0x46E863CAu || key == 0x4D0ADF40u ||
                   key == 0xBF755D88u || key == 0x57966E68u ||
                   key == 0xCE27FEF9u || key == 0x7DA47CF2u ||
                   key == 0x0AA34C64u || key == 0x8A0B3E7Au ||
                   key == 0xF849ACBAu || key == 0x035980CAu ||
                   key == 0x05C04BDCu || key == 0x8874E1AEu ||
                   key == 0x0954D8DFu || key == 0x7A4A9DE2u)) valid = FALSE;
    if (valid && (!BridgeRange(base + 0x51062C, 8, FALSE) ||
                  *(DWORD *)(base + 0x51062C) != 0x2C ||
                  *(DWORD *)(base + 0x510630) != 0x2C)) valid = FALSE;

    if (valid && !BridgeAnimationRetargetReadProfile(directory, GetCurrentProcessId(), id, key)) {
        status = "PROFILE_REJECTED";
        Log("live character request rejected: missing or invalid retarget profile for key=%08lx",
            (unsigned long)key);
    } else if (valid) {
        bridge_live_character_target_key = BridgeAnimationRetargetIsActive() ? key : 0;
        DWORD *actorPointer = (DWORD *)(base + 0x517034);
        DWORD actorBefore = BridgeRange(actorPointer, sizeof(*actorPointer), FALSE) ? *actorPointer : 0;
        BYTE *actor = (BYTE *)(uintptr_t)actorBefore;
        BOOL alreadySelected = actorBefore && BridgeRange(actor, 0x134, FALSE) &&
                               *(DWORD *)(actor + 0x130) == key;
        if (alreadySelected) {
            BOOL attached = BridgeAnimationRetargetTrackPlayer();
            status = BridgeAnimationRetargetIsActive() && !attached ? "PROFILE_PENDING" : "APPLIED";
            Log("live character request: key=%08lx already active; profile=%s",
                (unsigned long)key, status);
        } else if (BridgeLiveRefreshCharacter(base, key)) {
            BOOL attached = actorBefore && BridgeAnimationRetargetTrackPlayer();
            status = !actorBefore ? "DEFERRED" :
                BridgeAnimationRetargetIsActive() && !attached ? "PROFILE_PENDING" : "APPLIED";
            Log("live character request: key=%08lx result=%s", (unsigned long)key, status);
        } else {
            Log("live character request: key=%08lx rejected after actor/resource validation", (unsigned long)key);
        }
    } else {
        Log("live character request rejected: malformed, unsupported, or uninitialized request");
    }
    BridgeLiveWriteResult(directory, GetCurrentProcessId(), id, status);
    DeleteFileW(working);
}
