/* One-shot Local Map teleport to a live Explorer/Shaman or a placed Idol pin.
 * Runs on the existing verified engine keyboard-poll thread and accepts only a process,
 * level, stable entity ID, instance pointer and NPC class that are revalidated at execution.
 * The transform layout and 8-unit vertical offset follow the archived DaveUltra CheatLab.
 */
#include <math.h>
#define BRIDGE_MAP_TELEPORT_HEADER "GIZMO86MAPTP1\n"
#define BRIDGE_MAP_TELEPORT_COORD_HEADER "GIZMO86MAPTP2\n"
static DWORD bridge_map_teleport_last_poll;

static BOOL BridgeMapTeleportHex(const char *text, unsigned count, uint64_t *value) {
    if (!text || !value || count == 0 || count > 16) return FALSE;
    *value = 0;
    for (unsigned i = 0; i < count; ++i) {
        char c = text[i];
        unsigned digit;
        if (c >= '0' && c <= '9') digit = (unsigned)(c - '0');
        else if (c >= 'a' && c <= 'f') digit = (unsigned)(c - 'a' + 10);
        else if (c >= 'A' && c <= 'F') digit = (unsigned)(c - 'A' + 10);
        else return FALSE;
        *value = (*value << 4) | digit;
    }
    return TRUE;
}

static BOOL BridgeMapTeleportJoinPath(const WCHAR *directory, const WCHAR *leaf,
                                      WCHAR *output, SIZE_T capacity) {
    SIZE_T a = wcslen(directory), b = wcslen(leaf);
    if (!a || a + 1 + b >= capacity) return FALSE;
    memcpy(output, directory, a * sizeof(WCHAR));
    output[a] = L'\\';
    memcpy(output + a + 1, leaf, (b + 1) * sizeof(WCHAR));
    return TRUE;
}

static BOOL BridgeMapTeleportWriteResult(const WCHAR *directory, DWORD processId,
                                         const WCHAR *id, DWORD levelCrc, DWORD entityId,
                                         const char *status) {
    WCHAR leaf[MAX_PATH], path[MAX_PATH], temporary[MAX_PATH];
    int n = _snwprintf(leaf, MAX_PATH, L"gizmo86-map-teleport-%lu-%ls.result",
        (unsigned long)processId, id);
    if (n < 0 || n >= MAX_PATH || !BridgeMapTeleportJoinPath(directory, leaf, path, MAX_PATH)) return FALSE;
    n = _snwprintf(leaf, MAX_PATH, L"gizmo86-map-teleport-%lu-%ls.result.tmp",
        (unsigned long)processId, id);
    if (n < 0 || n >= MAX_PATH || !BridgeMapTeleportJoinPath(directory, leaf, temporary, MAX_PATH)) return FALSE;
    char body[192];
    n = _snprintf(body, sizeof(body), BRIDGE_MAP_TELEPORT_HEADER "%ls\n%s\n%08lx\n%08lx\n",
        id, status, (unsigned long)levelCrc, (unsigned long)entityId);
    if (n < 0 || n >= (int)sizeof(body)) return FALSE;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)n, &written, NULL) &&
        written == (DWORD)n && FlushFileBuffers(file);
    CloseHandle(file);
    if (ok) ok = MoveFileExW(temporary, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    if (!ok) DeleteFileW(temporary);
    return ok;
}

/* The archived PC module resolves EIHarry::Teleport at RVA 0x000B55F0. */
static const BYTE bridge_map_teleport_code[] = {
    0x55,0x8b,0xec,0x83,0xec,0x38,0x89,0x4d,0xcc,0xc7,0x45,0xf4,0x00,0x00,0x00,0x00,
    0xc7,0x45,0xf0,0x00,0x00,0x00,0x00,0xc7,0x45,0xec,0x00,0x00,0x00,0x00,0x8b,0x45,
    0xcc,0x05,0x30,0x03,0x00,0x00,0x8b,0x4d,0xec,0x89,0x08,0x8b,0x55,0xf0,0x89,0x50,
    0x04,0x8b,0x4d,0xf4,0x89,0x48,0x08,0x81,0x7d,0x10,0x00,0x00,0x80,0x3f
};

static BOOL BridgeMapTeleportFindTarget(void *world, DWORD id, DWORD instanceAddress,
    DWORD expectedVtable, BYTE **targetOut, float matrixOut[16]) {
    if (!world || !targetOut || !matrixOut ||
        !BridgeRange((BYTE *)world, 0x59c + 20, FALSE) ||
        *(DWORD *)world != 0x008A5D08u) return FALSE;
    BYTE *map = (BYTE *)world + 0x59c;
    BYTE header[20];
    memcpy(header, map, sizeof(header));
    DWORD count = *(DWORD *)(map + 16);
    DWORD node = *(DWORD *)(map + 4);
    if (count > 4096 || (count == 0 && node != 0) || (count != 0 && node == 0)) return FALSE;
    BYTE *found = NULL;
    for (DWORD index = 0; index < count; ++index) {
        if (!node || !BridgeRange((const void *)(uintptr_t)node, 20, FALSE)) return FALSE;
        DWORD next = *(DWORD *)(uintptr_t)node;
        DWORD candidateId = *(DWORD *)(uintptr_t)(node + 12);
        DWORD instance = *(DWORD *)(uintptr_t)(node + 16);
        /* Unidentified rows are common in the live engine index. They are not
         * target candidates, but they must not prevent an exact-ID lookup. */
        if (!candidateId) { node = next; continue; }
        if (candidateId == id) {
            DWORD vtable = instance && BridgeRange((const void *)(uintptr_t)instance, 4, FALSE)
                ? *(DWORD *)(uintptr_t)instance : 0;
            if (found || !instance || instance != instanceAddress ||
                !BridgeRange((const void *)(uintptr_t)instance, 0x1a0, FALSE) ||
                *(DWORD *)(uintptr_t)(instance + 4) != id ||
                *(DWORD *)(uintptr_t)(instance + 0x0c) != (DWORD)(uintptr_t)world ||
                !vtable || (expectedVtable && vtable != expectedVtable) ||
                (!expectedVtable && (vtable < 0x00800000u || vtable >= 0x00a00000u))) return FALSE;
            found = (BYTE *)(uintptr_t)instance;
            if (expectedVtable) memcpy(matrixOut, found + 0x160, 16 * sizeof(float));
        }
        node = next;
    }
    if (node || memcmp(header, map, sizeof(header)) != 0 ||
        *(DWORD *)((BYTE *)world + 0x0c) == 0) return FALSE;
    if (!found) return FALSE;
    if (expectedVtable) {
        for (unsigned i = 0; i < 16; ++i)
            if (!isfinite(matrixOut[i]) || fabsf(matrixOut[i]) > 100000.0f) return FALSE;
        /* World coordinates and the orientation basis must be initialized and bounded. */
        float x = matrixOut[12], y = matrixOut[13], z = matrixOut[14];
        if (fabsf(x) > 100000.0f || fabsf(y) > 100000.0f || fabsf(z) > 99992.0f) return FALSE;
        if (matrixOut[15] < 0.5f || matrixOut[15] > 1.5f) return FALSE;
    }
    *targetOut = found;
    return TRUE;
}

static void BridgeProcessMapTeleportRequest(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_map_teleport_last_poll) < 100) return;
    bridge_map_teleport_last_poll = now;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000u) return;

    WCHAR executable[MAX_PATH], directory[MAX_PATH], prefix[96], wildcard[MAX_PATH];
    DWORD pathLength = GetModuleFileNameW(NULL, executable, MAX_PATH);
    if (!pathLength || pathLength >= MAX_PATH) return;
    WCHAR *separator = wcsrchr(executable, L'\\');
    if (!separator || separator == executable) return;
    *separator = L'\0';
    if (wcslen(executable) >= MAX_PATH) return;
    wcscpy(directory, executable);
    int n = _snwprintf(prefix, 96, L"gizmo86-map-teleport-%lu-",
        (unsigned long)GetCurrentProcessId());
    if (n < 0 || n >= 96) return;
    n = _snwprintf(wildcard, MAX_PATH, L"%ls*.request", prefix);
    if (n < 0 || n >= MAX_PATH) return;
    WCHAR pattern[MAX_PATH];
    if (!BridgeMapTeleportJoinPath(directory, wildcard, pattern, MAX_PATH)) return;
    WIN32_FIND_DATAW foundFile;
    HANDLE search = FindFirstFileW(pattern, &foundFile);
    if (search == INVALID_HANDLE_VALUE) return;
    FindClose(search);
    if (foundFile.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT)) return;
    SIZE_T prefixLength = wcslen(prefix), fileLength = wcslen(foundFile.cFileName);
    if (fileLength != prefixLength + 32 + 8 ||
        wcsncmp(foundFile.cFileName, prefix, prefixLength) != 0) return;
    WCHAR id[33];
    memcpy(id, foundFile.cFileName + prefixLength, 32 * sizeof(WCHAR));
    id[32] = L'\0';
    for (unsigned i = 0; i < 32; ++i)
        if (!((id[i] >= L'0' && id[i] <= L'9') || (id[i] >= L'a' && id[i] <= L'f') ||
              (id[i] >= L'A' && id[i] <= L'F'))) return;
    if (wcscmp(foundFile.cFileName + prefixLength + 32, L".request") != 0) return;

    WCHAR workingLeaf[MAX_PATH], pending[MAX_PATH], working[MAX_PATH];
    n = _snwprintf(workingLeaf, MAX_PATH, L"gizmo86-map-teleport-%lu-%ls.processing",
        (unsigned long)GetCurrentProcessId(), id);
    if (n < 0 || n >= MAX_PATH ||
        !BridgeMapTeleportJoinPath(directory, foundFile.cFileName, pending, MAX_PATH) ||
        !BridgeMapTeleportJoinPath(directory, workingLeaf, working, MAX_PATH) ||
        !MoveFileW(pending, working)) return;

    char body[138] = {0};
    HANDLE file = CreateFileW(working, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    DWORD bytesRead = 0;
    BY_HANDLE_FILE_INFORMATION info;
    BOOL readOk = file != INVALID_HANDLE_VALUE &&
        GetFileInformationByHandle(file, &info) &&
        !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
        info.nFileSizeHigh == 0 && (info.nFileSizeLow == 110 || info.nFileSizeLow == 137) &&
        ReadFile(file, body, sizeof(body) - 1, &bytesRead, NULL) &&
        (bytesRead == 110 || bytesRead == 137) && bytesRead == info.nFileSizeLow;
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);

    DWORD entityId = 0, levelCrc = 0, instanceAddress = 0;
    uint64_t created = 0, expires = 0;
    BOOL coordinateRequest = readOk && bytesRead == 137;
    BOOL kindOk = readOk && (body[108] == 'E' || body[108] == 'S' ||
        (coordinateRequest && (body[108] == 'I' || body[108] == 'G')));
    BOOL valid = kindOk && (coordinateRequest
            ? !memcmp(body, BRIDGE_MAP_TELEPORT_COORD_HEADER, 14)
            : !memcmp(body, BRIDGE_MAP_TELEPORT_HEADER, 14)) &&
        body[46] == '\n' && body[63] == '\n' && body[80] == '\n' &&
        body[89] == '\n' && body[98] == '\n' && body[107] == '\n' &&
        body[109] == '\n' && (coordinateRequest
            ? body[118] == '\n' && body[127] == '\n' && body[136] == '\n' && body[137] == '\0'
            : body[110] == '\0');
    for (unsigned i = 0; valid && i < 32; ++i) {
        char c = body[14 + i];
        if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) valid = FALSE;
    }
    if (valid) {
        for (unsigned i = 0; valid && i < 32; ++i) {
            char expected = (char)id[i], actual = body[14 + i];
            if (expected >= 'A' && expected <= 'F') expected = (char)(expected - 'A' + 'a');
            if (actual >= 'A' && actual <= 'F') actual = (char)(actual - 'A' + 'a');
            if (expected != actual) valid = FALSE;
        }
        uint64_t value = 0;
        if (valid && BridgeMapTeleportHex(body + 47, 16, &value)) created = value; else valid = FALSE;
        if (valid && BridgeMapTeleportHex(body + 64, 16, &value)) expires = value; else valid = FALSE;
        if (valid && BridgeMapTeleportHex(body + 81, 8, &value)) levelCrc = (DWORD)value; else valid = FALSE;
        if (valid && BridgeMapTeleportHex(body + 90, 8, &value)) entityId = (DWORD)value; else valid = FALSE;
        if (valid && BridgeMapTeleportHex(body + 99, 8, &value)) instanceAddress = (DWORD)value; else valid = FALSE;
    }
    float mapPosition[3] = {0.0f, 0.0f, 0.0f};
    if (valid && coordinateRequest) {
        for (unsigned axis = 0; valid && axis < 3; ++axis) {
            uint64_t bits = 0;
            if (!BridgeMapTeleportHex(body + 110 + axis * 9, 8, &bits)) { valid = FALSE; break; }
            uint32_t raw = (uint32_t)bits;
            memcpy(&mapPosition[axis], &raw, sizeof(raw));
            if (!isfinite(mapPosition[axis]) || fabsf(mapPosition[axis]) > 100000.0f ||
                (axis == 2 && fabsf(mapPosition[axis]) > 99992.0f)) valid = FALSE;
        }
        if (body[108] != 'I' && body[108] != 'G') valid = FALSE;
    }

    const char *status = "INVALID_REQUEST";
    FILETIME creation, exitTime, kernel, user, current;
    GetSystemTimeAsFileTime(&current);
    if (valid) {
        uint64_t currentTime = ((uint64_t)current.dwHighDateTime << 32) | current.dwLowDateTime;
        if (!GetProcessTimes(GetCurrentProcess(), &creation, &exitTime, &kernel, &user) ||
            created != (((uint64_t)creation.dwHighDateTime << 32) | creation.dwLowDateTime))
            status = "PROCESS_MISMATCH";
        else if (expires <= currentTime || expires - currentTime > 80000000ULL)
            status = "EXPIRED";
        else if ((coordinateRequest && body[108] != 'I' && body[108] != 'G') ||
                 (!coordinateRequest && body[108] != 'E' && body[108] != 'S'))
            status = "INVALID_REQUEST";
        else if (!BridgeRange(base + 0x51062c, 8, FALSE) ||
                 *(DWORD *)(base + 0x51062c) != 0x2c || *(DWORD *)(base + 0x510630) != 0x2c)
            status = "PLAYER_NOT_READY";
        else if (!BridgeRange(base + 0x517034, 4, FALSE) || !*(DWORD *)(base + 0x517034))
            status = "PLAYER_NOT_READY";
        else {
            BYTE *player = (BYTE *)(uintptr_t)*(DWORD *)(base + 0x517034);
            if (!BridgeRange(player, 0x1a0, TRUE) || *(DWORD *)player != 0x0087D300u)
                status = "PLAYER_NOT_READY";
            else {
                DWORD world = *(DWORD *)(player + 0x0c);
                if (!world || !BridgeRange((void *)(uintptr_t)world, 0x59c + 20, FALSE) ||
                    *(DWORD *)(uintptr_t)world != 0x008A5D08u ||
                    *(DWORD *)(uintptr_t)(world + 0x0c) != levelCrc)
                    status = "LEVEL_CHANGED";
                else if (!BridgeRange(base + 0xB55F0, sizeof(bridge_map_teleport_code), FALSE) ||
                    memcmp(base + 0xB55F0, bridge_map_teleport_code, sizeof(bridge_map_teleport_code)))
                    status = "TELEPORT_SIGNATURE_MISMATCH";
                else {
                    DWORD expectedVtable = body[108] == 'E' ? 0x00876400u :
                        body[108] == 'S' ? 0x00896C10u : 0;
                    BYTE *target = NULL;
                    float matrix[16] __attribute__((aligned(16)));
                    if (!BridgeMapTeleportFindTarget((void *)(uintptr_t)world, entityId,
                        instanceAddress, expectedVtable, &target, matrix))
                        status = "TARGET_CHANGED";
                    else {
                        if (coordinateRequest) {
                            if (!BridgeRange(player + 0x160, 16 * sizeof(float), FALSE)) {
                                status = "PLAYER_NOT_READY";
                            } else {
                                memcpy(matrix, player + 0x160, 16 * sizeof(float));
                                for (unsigned i = 0; i < 16; ++i)
                                    if (!isfinite(matrix[i]) || fabsf(matrix[i]) > 100000.0f) status = "PLAYER_NOT_READY";
                                if (!strcmp(status, "INVALID_REQUEST")) {
                                    matrix[12] = mapPosition[0];
                                    matrix[13] = mapPosition[1];
                                    matrix[14] = mapPosition[2];
                                }
                            }
                        }
                        if (!strcmp(status, "INVALID_REQUEST")) {
                            matrix[14] += 8.0f;
                            typedef void (__thiscall *TeleportFn)(void *, const float *, int, float);
                            TeleportFn teleport = (TeleportFn)(base + 0xB55F0);
                            teleport(player, matrix, 0, 1.0f);
                            float *actual = (float *)(player + 0x160);
                            BOOL moved = BridgeRange(actual, 16 * sizeof(float), FALSE);
                            for (unsigned i = 0; moved && i < 16; ++i)
                                if (!isfinite(actual[i]) || fabsf(actual[i] - matrix[i]) > 0.01f) moved = FALSE;
                            status = moved && *(DWORD *)(base + 0x517034) == (DWORD)(uintptr_t)player &&
                                *(DWORD *)(player + 0x0c) == world &&
                                *(DWORD *)(world + 0x0c) == levelCrc ? "TELEPORTED" : "READBACK_MISMATCH";
                            Log("map pin teleport: id=%08lx kind=%c level=%08lx result=%s",
                                (unsigned long)entityId, body[108], (unsigned long)levelCrc, status);
                        }
                    }
                }
            }
        }
    }
    BridgeMapTeleportWriteResult(directory, GetCurrentProcessId(), id, levelCrc, entityId, status);
    DeleteFileW(working);
}
