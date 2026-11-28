/* Seeded live core-item replacement, based on the archived PC CollectItem hooks.
 * Only the two verified PC award call sites are redirected; the game-owned item
 * routine still performs the actual unlock and persistence. */
#define BRIDGE_ITEM_RANDO_HEADER "GIZMO86RANDO1\n"

static DWORD bridge_item_rando_last_poll;
static volatile LONG bridge_item_rando_installed;
static volatile LONG bridge_item_rando_active;
static volatile LONG bridge_item_rando_no_items;
static volatile LONG bridge_item_rando_map[8];
static volatile LONG bridge_item_rando_native_village_shield_seen;
static volatile LONG bridge_item_rando_log_count;

typedef void (__thiscall *BridgeCollectItemFn)(void *, uint32_t);
static BridgeCollectItemFn bridge_collect_item_original;
static void __fastcall BridgeLiveCollectItem(void *inventory, void *unused, uint32_t itemHash);
static DWORD BridgeItemRandoCallTarget(const BYTE *call);

static void BridgeItemRandoRestoreCallIfOurs(BYTE *call, const BYTE *original) {
    if (!BridgeRange(call, 5, FALSE) || call[0] != 0xe8 ||
        BridgeItemRandoCallTarget(call) != (DWORD)(uintptr_t)BridgeLiveCollectItem) return;
    DWORD protection = 0, unused = 0;
    if (!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &protection)) return;
    memcpy(call, original, 5);
    FlushInstructionCache(GetCurrentProcess(), call, 5);
    VirtualProtect(call, 5, protection, &unused);
}

static DWORD BridgeItemRandoCallTarget(const BYTE *call) {
    LONG relative = 0;
    memcpy(&relative, call + 1, sizeof(relative));
    return (DWORD)(uintptr_t)(call + 5) + (DWORD)relative;
}

static BOOL BridgeItemRandoWriteCall(BYTE *call, const BYTE *expected, void *target) {
    if (!BridgeRange(call, 5, FALSE) || memcmp(call, expected, 5)) return FALSE;
    DWORD protection = 0, unused = 0;
    if (!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &protection)) return FALSE;
    BYTE replacement[5] = { 0xe8 };
    DWORD relative = (DWORD)((uintptr_t)target - ((uintptr_t)call + sizeof(replacement)));
    memcpy(replacement + 1, &relative, sizeof(relative));
    memcpy(call, replacement, sizeof(replacement));
    FlushInstructionCache(GetCurrentProcess(), call, sizeof(replacement));
    BOOL restored = VirtualProtect(call, 5, protection, &unused);
    return restored && !memcmp(call, replacement, sizeof(replacement));
}

static BOOL BridgeInstallLiveItemRandomizer(void) {
    if (InterlockedCompareExchange(&bridge_item_rando_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint() ||
        !BridgeInventoryCodeMatches(base)) return FALSE;

    /* DaveUltra's source patches these exact CollectItem calls:
     * 0x4E9E51: HarryAddInventoryItem script awards
     * 0x598036: EITreasureIdol pickup awards
     * The archived PC memory image has matching relative calls at both sites. */
    static const BYTE scriptCall[] = { 0xe8,0x1a,0xc3,0x01,0x00 };
    static const BYTE pickupCall[] = { 0xe8,0x35,0xe1,0xf6,0xff };
    BYTE *script = base + 0x0e9e51;
    BYTE *pickup = base + 0x198036;
    if (!BridgeRange(script, sizeof(scriptCall), FALSE) ||
        !BridgeRange(pickup, sizeof(pickupCall), FALSE) ||
        memcmp(script, scriptCall, sizeof(scriptCall)) ||
        memcmp(pickup, pickupCall, sizeof(pickupCall)) ||
        BridgeItemRandoCallTarget(script) != (DWORD)(uintptr_t)(base + 0x106170) ||
        BridgeItemRandoCallTarget(pickup) != (DWORD)(uintptr_t)(base + 0x106170)) {
        Log("item shuffle unavailable: supported CollectItem call sites did not match");
        return FALSE;
    }

    bridge_collect_item_original = (BridgeCollectItemFn)(base + 0x106170);
    BOOL scriptPatched = BridgeItemRandoWriteCall(script, scriptCall, (void *)BridgeLiveCollectItem);
    BOOL pickupPatched = scriptPatched &&
        BridgeItemRandoWriteCall(pickup, pickupCall, (void *)BridgeLiveCollectItem);
    if (!scriptPatched || !pickupPatched) {
        BridgeItemRandoRestoreCallIfOurs(script, scriptCall);
        BridgeItemRandoRestoreCallIfOurs(pickup, pickupCall);
        /* Keep the original target available if a protection failure prevented
         * rollback; a residual wrapper then safely forwards vanilla awards. */
        Log("item shuffle unavailable: CollectItem call-site patch was not completed");
        return FALSE;
    }
    InterlockedExchange(&bridge_item_rando_installed, 1);
    Log("item shuffle ready: guarded script and treasure CollectItem call sites installed");
    return TRUE;
}

static DWORD BridgeItemRandoCurrentLevelCrc(BYTE *base) {
    if (!BridgeLivePlayerReady(base) || !BridgeRange(base + 0x517034, 4, FALSE)) return 0;
    DWORD player = *(DWORD *)(base + 0x517034);
    if (!player || !BridgeRange((void *)(uintptr_t)player, 0x10, FALSE)) return 0;
    DWORD world = *(DWORD *)(uintptr_t)(player + 0x0c);
    if (!world || !BridgeRange((void *)(uintptr_t)world, 0x10, FALSE) ||
        *(DWORD *)(uintptr_t)world != 0x008A5D08UL) return 0;
    return *(DWORD *)(uintptr_t)(world + 0x0c);
}

static void __fastcall BridgeLiveCollectItem(void *inventory, void *unused, uint32_t itemHash) {
    (void)unused;
    BridgeCollectItemFn original = bridge_collect_item_original;
    if (!original) return;
    if (!InterlockedCompareExchange(&bridge_item_rando_active, 0, 0)) {
        original(inventory, itemHash);
        return;
    }

    if (InterlockedCompareExchange(&bridge_item_rando_no_items, 0, 0)) {
        int itemIndex = BridgeInventoryIndex(itemHash);
        if (itemIndex >= 0) {
            LONG logged = InterlockedIncrement(&bridge_item_rando_log_count);
            if (logged <= 64)
                Log("item policy: suppressed known inventory reward=%08lx", (unsigned long)itemHash);
            return;
        }
        original(inventory, itemHash);
        return;
    }

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    DWORD level = BridgeItemRandoCurrentLevelCrc(base);
    /* Preserve Gizmod's documented exceptions. St. Claire's onboarding grants
     * stay vanilla; the Gates sling cutscene grant is suppressed as in PTLE Mods;
     * Native Village's duplicate Shield award is suppressed after its first. */
    if (level == 0xBA9370DFUL || level == 0x72AD42FAUL) {
        original(inventory, itemHash);
        return;
    }
    if (level == 0x93F89D45UL && itemHash == 0x915AA574UL) return;
    if (level == 0x05AA726CUL && itemHash == 0xEE6B156EUL) {
        if (InterlockedExchange(&bridge_item_rando_native_village_shield_seen, 1) != 0) return;
    }

    int itemIndex = BridgeInventoryIndex(itemHash);
    if (itemIndex < 0 || itemIndex >= 8) {
        original(inventory, itemHash);
        return;
    }
    uint32_t replacement = (uint32_t)InterlockedCompareExchange(
        &bridge_item_rando_map[itemIndex], 0, 0);
    if (BridgeInventoryIndex(replacement) < 0 || BridgeInventoryIndex(replacement) >= 8) {
        original(inventory, itemHash);
        return;
    }
    LONG logged = InterlockedIncrement(&bridge_item_rando_log_count);
    if (logged <= 64)
        Log("item shuffle: level=%08lx source=%08lx replacement=%08lx",
            (unsigned long)level, (unsigned long)itemHash, (unsigned long)replacement);
    original(inventory, replacement);
}

static BOOL BridgeItemRandoParseHex(const char *text, unsigned digits, uint64_t *value) {
    if (!text || !value || !digits || digits > 16) return FALSE;
    *value = 0;
    for (unsigned i = 0; i < digits; ++i) {
        int digit = BridgeLiveHexDigit(text[i]);
        if (digit < 0) return FALSE;
        *value = (*value << 4) | (unsigned)digit;
    }
    return TRUE;
}

static BOOL BridgeItemRandoWriteResult(const WCHAR *directory, DWORD processId,
    const WCHAR *id, const char *status, BOOL enabled) {
    WCHAR leaf[MAX_PATH], path[MAX_PATH], temporary[MAX_PATH];
    int n = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-itemshuffle-%lu-%ls.result",
        (unsigned long)processId, id);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, path, MAX_PATH)) return FALSE;
    n = _snwprintf(leaf, MAX_PATH, L"gizmo86-live-itemshuffle-%lu-%ls.result.tmp",
        (unsigned long)processId, id);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, leaf, temporary, MAX_PATH)) return FALSE;
    char body[192];
    n = _snprintf(body, sizeof(body), BRIDGE_ITEM_RANDO_HEADER "%ls\n%s\n%d\nEND\n",
        id, status, enabled ? 1 : 0);
    if (n < 0 || n >= (int)sizeof(body)) return FALSE;
    HANDLE file = CreateFileW(temporary, GENERIC_WRITE, 0, NULL, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    DWORD written = 0;
    BOOL ok = WriteFile(file, body, (DWORD)n, &written, NULL) &&
        written == (DWORD)n && FlushFileBuffers(file);
    CloseHandle(file);
    if (ok) ok = MoveFileExW(temporary, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    if (!ok) DeleteFileW(temporary);
    return ok;
}

static void BridgeProcessLiveItemRandomizerRequest(void) {
    DWORD now = GetTickCount();
    if ((DWORD)(now - bridge_item_rando_last_poll) < 250) return;
    bridge_item_rando_last_poll = now;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL) return;

    WCHAR directory[MAX_PATH], prefix[96], wildcard[MAX_PATH], pattern[MAX_PATH];
    if (!BridgeLiveGameDirectory(directory, MAX_PATH)) return;
    int n = _snwprintf(prefix, 96, L"gizmo86-live-itemshuffle-%lu-",
        (unsigned long)GetCurrentProcessId());
    if (n < 0 || n >= 96) return;
    n = _snwprintf(wildcard, MAX_PATH, L"%ls*.request", prefix);
    if (n < 0 || n >= MAX_PATH || !BridgeLiveJoinPath(directory, wildcard, pattern, MAX_PATH)) return;
    WIN32_FIND_DATAW found;
    HANDLE search = FindFirstFileW(pattern, &found);
    if (search == INVALID_HANDLE_VALUE) return;
    FindClose(search);
    SIZE_T prefixLength = wcslen(prefix);
    if (wcslen(found.cFileName) != prefixLength + 40 ||
        wcsncmp(found.cFileName, prefix, prefixLength) ||
        (found.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT))) return;
    WCHAR id[33];
    memcpy(id, found.cFileName + prefixLength, 32 * sizeof(WCHAR));
    id[32] = L'\0';
    if (!BridgeLiveIdIsHex(id) || wcscmp(found.cFileName + prefixLength + 32, L".request")) return;

    WCHAR workingLeaf[MAX_PATH], pending[MAX_PATH], working[MAX_PATH];
    n = _snwprintf(workingLeaf, MAX_PATH,
        L"gizmo86-live-itemshuffle-%lu-%ls.processing", (unsigned long)GetCurrentProcessId(), id);
    if (n < 0 || n >= MAX_PATH ||
        !BridgeLiveJoinPath(directory, found.cFileName, pending, MAX_PATH) ||
        !BridgeLiveJoinPath(directory, workingLeaf, working, MAX_PATH) ||
        !MoveFileW(pending, working)) return;

    char body[149] = {0};
    HANDLE file = CreateFileW(working, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    DWORD bytesRead = 0;
    BY_HANDLE_FILE_INFORMATION info;
    BOOL readOk = file != INVALID_HANDLE_VALUE &&
        GetFileInformationByHandle(file, &info) &&
        !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
        info.nFileSizeHigh == 0 && info.nFileSizeLow == 148 &&
        ReadFile(file, body, sizeof(body) - 1, &bytesRead, NULL) && bytesRead == 148;
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);

    BOOL valid = readOk && !memcmp(body, BRIDGE_ITEM_RANDO_HEADER, 14) &&
        body[46] == '\n' && body[63] == '\n' && body[80] == '\n' &&
        body[82] == '\n' && body[147] == '\n';
    for (unsigned i = 0; valid && i < 32; ++i) {
        int actual = BridgeLiveHexDigit(body[14 + i]);
        int expected = BridgeLiveHexDigit((char)id[i]);
        if (actual < 0 || actual != expected) valid = FALSE;
    }
    uint64_t created = 0, expires = 0;
    if (valid)
        valid = BridgeItemRandoParseHex(body + 47, 16, &created) &&
            BridgeItemRandoParseHex(body + 64, 16, &expires) &&
            (body[81] == 'A' || body[81] == 'N' || body[81] == 'D');
    uint32_t mapping[8] = {0};
    DWORD seen = 0;
    for (unsigned i = 0; valid && body[81] == 'A' && i < 8; ++i) {
        uint64_t value = 0;
        if (!BridgeItemRandoParseHex(body + 83 + i * 8, 8, &value)) {
            valid = FALSE;
            break;
        }
        int index = BridgeInventoryIndex((uint32_t)value);
        if (index < 0 || index >= 8 || (seen & (1u << index))) {
            valid = FALSE;
            break;
        }
        seen |= 1u << index;
        mapping[i] = (uint32_t)value;
    }
    if (valid && body[81] == 'A' && seen != 0xffu) valid = FALSE;
    if (valid && body[81] != 'A') {
        for (unsigned i = 0; i < 64; ++i)
            if (body[83 + i] != '0') { valid = FALSE; break; }
    }
    const char *status = "REJECTED";
    FILETIME creation, exitTime, kernel, user, current;
    GetSystemTimeAsFileTime(&current);
    if (valid) {
        uint64_t currentTime = ((uint64_t)current.dwHighDateTime << 32) | current.dwLowDateTime;
        if (!GetProcessTimes(GetCurrentProcess(), &creation, &exitTime, &kernel, &user) ||
            created != (((uint64_t)creation.dwHighDateTime << 32) | creation.dwLowDateTime))
            status = "PROCESS_MISMATCH";
        else if (expires <= currentTime || expires - currentTime > 80000000ULL)
            status = "EXPIRED";
        else if (!BridgeInstallLiveItemRandomizer()) status = "HOOK_UNAVAILABLE";
        else if (!BridgeInventoryCodeMatches(base) || (body[81] != 'D' && !BridgeLivePlayerReady(base)))
            status = "PLAYER_NOT_READY";
        else if (body[81] == 'D') {
            InterlockedExchange(&bridge_item_rando_active, 0);
            InterlockedExchange(&bridge_item_rando_no_items, 0);
            status = "APPLIED";
        } else {
            InterlockedExchange(&bridge_item_rando_active, 0);
            InterlockedExchange(&bridge_item_rando_no_items, body[81] == 'N' ? 1 : 0);
            for (unsigned i = 0; i < 8; ++i)
                InterlockedExchange(&bridge_item_rando_map[i], (LONG)mapping[i]);
            InterlockedExchange(&bridge_item_rando_native_village_shield_seen, 0);
            InterlockedExchange(&bridge_item_rando_log_count, 0);
            InterlockedExchange(&bridge_item_rando_active, 1);
            status = "APPLIED";
        }
    }
    BOOL enabled = InterlockedCompareExchange(&bridge_item_rando_active, 0, 0) != 0;
    BridgeItemRandoWriteResult(directory, GetCurrentProcessId(), id, status, enabled);
    Log("live item policy request: mode=%c result=%s active=%d noItems=%d",
        valid ? body[81] : '?', status, enabled ? 1 : 0,
        InterlockedCompareExchange(&bridge_item_rando_no_items, 0, 0));
    DeleteFileW(working);
}
