/* Runtime-only trace for Bink display mode requests. It forwards requests unchanged. */
#ifndef GIZMO_BINK_DISPLAY_MODE_TRACE_H
#define GIZMO_BINK_DISPLAY_MODE_TRACE_H

static LONG (WINAPI *bridge_bink_change_display_settings_a)(DEVMODEA *, DWORD);

typedef BOOL (WINAPI *BridgeEnumDisplaySettingsAFn)(LPCSTR, DWORD, LPDEVMODEA);

static void BridgeReadPrimaryDisplayMode(DWORD *width, DWORD *height, DWORD *bits) {
    *width = *height = *bits = 0;
    HMODULE user32 = GetModuleHandleA("user32.dll");
    BridgeEnumDisplaySettingsAFn enum_settings = user32
        ? (BridgeEnumDisplaySettingsAFn)GetProcAddress(user32, "EnumDisplaySettingsA") : NULL;
    if (!enum_settings) return;
    DEVMODEA mode;
    ZeroMemory(&mode, sizeof(mode));
    mode.dmSize = sizeof(mode);
    if (enum_settings(NULL, ENUM_CURRENT_SETTINGS, &mode)) {
        *width = mode.dmPelsWidth;
        *height = mode.dmPelsHeight;
        *bits = mode.dmBitsPerPel;
    }
}

static LONG WINAPI BridgeBinkChangeDisplaySettingsA(DEVMODEA *requested, DWORD flags) {
    DWORD before_w, before_h, before_bits, after_w, after_h, after_bits;
    BridgeReadPrimaryDisplayMode(&before_w, &before_h, &before_bits);
    DWORD request_w = requested ? requested->dmPelsWidth : 0;
    DWORD request_h = requested ? requested->dmPelsHeight : 0;
    DWORD request_bits = requested ? requested->dmBitsPerPel : 0;
    DWORD request_fields = requested ? requested->dmFields : 0;
    LONG result = bridge_bink_change_display_settings_a
        ? bridge_bink_change_display_settings_a(requested, flags) : DISP_CHANGE_FAILED;
    BridgeReadPrimaryDisplayMode(&after_w, &after_h, &after_bits);
    Log("Bink ChangeDisplaySettingsA tick=%lu request=%s %lux%lu %lu-bit fields=0x%08lx flags=0x%08lx result=%ld desktop=%lux%lu %lu-bit -> %lux%lu %lu-bit",
        (unsigned long)GetTickCount(), requested ? "mode" : "restore",
        (unsigned long)request_w, (unsigned long)request_h, (unsigned long)request_bits,
        (unsigned long)request_fields, (unsigned long)flags, (long)result,
        (unsigned long)before_w, (unsigned long)before_h, (unsigned long)before_bits,
        (unsigned long)after_w, (unsigned long)after_h, (unsigned long)after_bits);
    return result;
}

static BOOL BridgeTryInstallBinkDisplayModeTrace(void) {
    HMODULE module = GetModuleHandleA("binkw32.dll");
    if (!module) return FALSE;
    BYTE *base = (BYTE *)module;
    PIMAGE_DOS_HEADER dos = (PIMAGE_DOS_HEADER)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return FALSE;
    PIMAGE_NT_HEADERS32 nt = (PIMAGE_NT_HEADERS32)(base + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE ||
        nt->OptionalHeader.Magic != IMAGE_NT_OPTIONAL_HDR32_MAGIC) return FALSE;
    DWORD import_rva = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT].VirtualAddress;
    if (!import_rva) return FALSE;

    PIMAGE_IMPORT_DESCRIPTOR descriptor = (PIMAGE_IMPORT_DESCRIPTOR)(base + import_rva);
    for (; descriptor->Name; ++descriptor) {
        const char *library = (const char *)(base + descriptor->Name);
        if (_stricmp(library, "USER32.dll") != 0 || !descriptor->FirstThunk) continue;
        DWORD names_rva = descriptor->OriginalFirstThunk
            ? descriptor->OriginalFirstThunk : descriptor->FirstThunk;
        PIMAGE_THUNK_DATA32 names = (PIMAGE_THUNK_DATA32)(base + names_rva);
        PIMAGE_THUNK_DATA32 slots = (PIMAGE_THUNK_DATA32)(base + descriptor->FirstThunk);
        for (; names->u1.AddressOfData; ++names, ++slots) {
            if (IMAGE_SNAP_BY_ORDINAL32(names->u1.Ordinal)) continue;
            PIMAGE_IMPORT_BY_NAME imported = (PIMAGE_IMPORT_BY_NAME)(base + names->u1.AddressOfData);
            if (strcmp((const char *)imported->Name, "ChangeDisplaySettingsA") != 0) continue;
            if (slots->u1.Function == (DWORD)(uintptr_t)BridgeBinkChangeDisplaySettingsA) return TRUE;

            bridge_bink_change_display_settings_a =
                (LONG (WINAPI *)(DEVMODEA *, DWORD))(uintptr_t)slots->u1.Function;
            DWORD old_protect = 0;
            if (!VirtualProtect(&slots->u1.Function, sizeof(slots->u1.Function),
                                PAGE_READWRITE, &old_protect)) {
                Log("Bink display trace: IAT protection change failed error=%lu",
                    (unsigned long)GetLastError());
                bridge_bink_change_display_settings_a = NULL;
                return FALSE;
            }
            InterlockedExchange((volatile LONG *)&slots->u1.Function,
                (LONG)(uintptr_t)BridgeBinkChangeDisplaySettingsA);
            DWORD ignored = 0;
            VirtualProtect(&slots->u1.Function, sizeof(slots->u1.Function), old_protect, &ignored);
            FlushInstructionCache(GetCurrentProcess(), &slots->u1.Function, sizeof(slots->u1.Function));
            Log("Bink display trace: patched USER32!ChangeDisplaySettingsA in binkw32.dll");
            return TRUE;
        }
    }
    return FALSE;
}

static DWORD WINAPI BridgeBinkDisplayModeTraceThread(void *unused) {
    (void)unused;
    for (unsigned attempt = 0; attempt < 100; ++attempt) {
        if (BridgeTryInstallBinkDisplayModeTrace()) return 0;
        Sleep(25);
    }
    Log("Bink display trace: binkw32.dll import not found within 2500 ms");
    return 0;
}

static void BridgeStartBinkDisplayModeTrace(void) {
    if (!g_cfg.configured || !g_cfg.log) return;
    HANDLE thread = CreateThread(NULL, 0, BridgeBinkDisplayModeTraceThread, NULL, 0, NULL);
    if (thread) CloseHandle(thread);
    else Log("Bink display trace: worker thread creation failed error=%lu",
        (unsigned long)GetLastError());
}

#endif