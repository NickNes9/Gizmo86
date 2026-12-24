/* Opt-in research correction for one fingerprinted PC build. Process-local only. */
#include <wincrypt.h>
#include <stdint.h>

static HWND bridge_window;
static BOOL (WINAPI *bridge_foreground_original)(HWND);
static HWND (WINAPI *bridge_focus_original)(HWND);
static BOOL (WINAPI *bridge_position_original)(HWND, HWND, int, int, int, int, UINT);
static volatile LONG bridge_refusals;
static LONG bridge_input_active = -1;
/* Read by the window watchdog: 0 foreground/never, 1 entering the
 * background suppression path, 2 keys cleared, 3 path about to return. */
static volatile LONG bridge_keyboard_focus_diagnostic_stage;
static volatile LONG bridge_startup_window_demotions;
static BOOL (WINAPI *bridge_enable_window_original)(HWND, BOOL);
static volatile LONG bridge_taskbar_disable_refusals;

static void BridgeRefreshCamera(void);
static void BridgeRefreshVideoCrop(void);
static void BridgeProcessLiveHudDiagnosticRequest(void);
static BOOL BridgeRange(const void *pointer, SIZE_T length, BOOL writable);
static BOOL BridgeBackground(HWND target);
static BOOL BridgeFingerprint(void);
static BOOL BridgeAnimationRetargetReadProfile(const WCHAR *directory, DWORD processId,
                                               const WCHAR *id, uint32_t requestedKey);
static BOOL BridgeLiveMaintainCharacterSelection(void);
static BOOL BridgeAnimationRetargetTrackPlayer(void);
static BOOL BridgeAnimationRetargetIsActive(void);
static void BridgeLiveGhostPoll(void);
static BOOL bridge_first_person_active;
static void BridgeFirstPersonPollMouseLookInput(void);
static void BridgeFirstPersonResetMouseLookInput(void);
static BOOL BridgeFirstPersonBeginHeadPoseOverride(void *component, BYTE **slotOut,
                                                   BYTE *savedPose, SIZE_T savedBytes);
static void BridgeFirstPersonEndHeadPoseOverride(BYTE *slot, const BYTE *savedPose);

#include "live_character.h"
#include "live_map_teleport.h"
#include "animation_retarget.h"
static BOOL BridgeCrystalOwnsInventoryLookup(const BYTE *lookup);
static unsigned BridgeExtraInventoryOwnedCount(void);
static int BridgeExtraInventoryUnslottedState(BYTE *base);
#include "live_inventory.h"
#include "live_crystal_inventory.h"

#include "live_item_randomizer.h"
#include "live_invincibility.h"
#include "live_crystal_model.h"
#include "live_crystal_projectile.h"
#include "crystal_native_registry.h"
#include "crystal_native_control.h"
#include "pusca_native_inventory.h"

static unsigned BridgeExtraInventoryOwnedCount(void) {
    return (BridgePogoLookupItem() ? 1u : 0u) +
        (bridge_crystal_inventory_state && bridge_crystal_inventory_state->owned ? 1u : 0u) +
        BridgePuscaOwnedCount();
}

static int BridgeExtraInventoryUnslottedState(BYTE *base) {
    if ((uintptr_t)base != 0x00400000UL) return -1;
    void **hotbar = NULL;
    if (!BridgeCrystalNativeContext(&hotbar)) return -1;
    BOOL unslotted = FALSE;
    void *pogo = BridgePogoLookupItem();
    if (pogo && !BridgeCrystalNativeQuickSlotContains(hotbar, pogo)) unslotted = TRUE;
    BridgeCrystalInventoryState *crystal = bridge_crystal_inventory_state;
    if (crystal && InterlockedCompareExchange(&crystal->owned, 0, 0)) {
        void *item = (void *)(uintptr_t)bridge_crystal_extra_row.object;
        if (!item || !BridgeCrystalNativeQuickSlotContains(hotbar, item)) unslotted = TRUE;
    }
    if (BridgePuscaHasUnslotted(hotbar)) unslotted = TRUE;
    return unslotted ? 1 : 0;
}
static BOOL BridgeCrystalOwnsInventoryLookup(const BYTE *lookup) {
    if (!InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0) ||
        lookup != (const BYTE *)(uintptr_t)BRIDGE_CRYSTAL_NATIVE_LOOKUP_OBJECT ||
        !BridgeRange(lookup, sizeof(bridge_inventory_lookup_code), FALSE) ||
        lookup[0] != 0xe9 || lookup[5] != 0x90 ||
        memcmp(lookup + 6, bridge_inventory_lookup_code + 6, sizeof(bridge_inventory_lookup_code) - 6))
        return FALSE;
    return BridgeCrystalProjectileCallTarget(lookup) == (DWORD)(uintptr_t)BridgeCrystalLookupObject;
}
#include "speedrun_boundaries.h"
#include "live_motion_rules.h"
#include "live_pogo.h"
#include "live_infinite_jump.h"
#include "level_load_observation.h"
#include "enemy_death_observation.h"
#ifdef GIZMO_PLAYER_STATE_TRACE
#include "player_state_observation.h"
#endif

static void BridgeReleaseWindowPriority(void) {
    /* A windowed research game must participate in normal desktop stacking. */
    if (bridge_window && (GetWindowLongPtrW(bridge_window, GWL_EXSTYLE) & WS_EX_TOPMOST)) {
        if (SetWindowPos(bridge_window, HWND_NOTOPMOST, 0, 0, 0, 0,
                         SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE))
            Log("engine bridge: removed window topmost state");
        else Log("engine bridge: could not remove topmost state error=%lu", (unsigned long)GetLastError());
    }
}

static BOOL CALLBACK BridgeDemoteStartupTopmost(HWND window, LPARAM owner_pid) {
    DWORD window_pid = 0;
    GetWindowThreadProcessId(window, &window_pid);
    if (window_pid != (DWORD)owner_pid ||
        !(GetWindowLongPtrW(window, GWL_EXSTYLE) & WS_EX_TOPMOST)) return TRUE;

    if (SetWindowPos(window, HWND_NOTOPMOST, 0, 0, 0, 0,
                     SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER)) {
        LONG count = InterlockedIncrement(&bridge_startup_window_demotions);
        if (count <= 8)
            Log("startup window guard: removed topmost state from game window=%p", (void *)window);
    } else {
        Log("startup window guard: could not remove topmost state from game window=%p error=%lu",
            (void *)window, (unsigned long)GetLastError());
    }
    return TRUE;
}

static DWORD WINAPI BridgeStartupWindowPriorityGuard(void *unused) {
    (void)unused;
    DWORD process_id = GetCurrentProcessId();
    const unsigned passes = 125;
    for (unsigned pass = 0; pass < passes; ++pass) {
        EnumWindows(BridgeDemoteStartupTopmost, (LPARAM)process_id);
        Sleep(16);
    }
    Log("startup window guard: finished after %u passes, demotions=%ld",
        passes, (long)bridge_startup_window_demotions);
    return 0;
}

static void BridgeStartStartupWindowPriorityGuard(void) {
    if (!g_cfg.configured || g_cfg.performance_baseline) return;
    HANDLE thread = CreateThread(NULL, 0, BridgeStartupWindowPriorityGuard, NULL, 0, NULL);
    if (thread) CloseHandle(thread);
    else Log("startup window guard: thread creation failed error=%lu", (unsigned long)GetLastError());
}

static BOOL BridgeBackground(HWND target) {
    DWORD targetPid = 0, foregroundPid = 0;
    if (!target || !bridge_window) return FALSE;
    GetWindowThreadProcessId(target, &targetPid);
    if (targetPid != GetCurrentProcessId()) return FALSE;
    HWND foreground = GetForegroundWindow();
    if (foreground) GetWindowThreadProcessId(foreground, &foregroundPid);
    return foregroundPid != GetCurrentProcessId();
}
static BOOL WINAPI BridgeForeground(HWND target) {
    if (BridgeBackground(target)) {
        BridgeReleaseWindowPriority();
        if (InterlockedIncrement(&bridge_refusals) <= 12) Log("engine bridge: refused background foreground acquisition");
        return FALSE;
    }
    return bridge_foreground_original(target);
}
static HWND WINAPI BridgeFocus(HWND target) {
    if (BridgeBackground(target)) {
        BridgeReleaseWindowPriority();
        if (InterlockedIncrement(&bridge_refusals) <= 12) Log("engine bridge: refused background keyboard focus acquisition");
        return NULL;
    }
    return bridge_focus_original(target);
}

static BOOL WINAPI BridgePosition(HWND target, HWND after, int x, int y, int cx, int cy, UINT flags) {
    if (target == bridge_window && after == HWND_TOPMOST && !(flags & SWP_NOZORDER)) {
        after = HWND_NOTOPMOST;
        /* Preserve normal intentional activation, but refuse background activation. */
        if (BridgeBackground(target)) flags |= SWP_NOACTIVATE;
        Log("engine bridge: converted game topmost request to normal window stacking");
    }
    return bridge_position_original(target, after, x, y, cx, cy, flags);
}

static BOOL WINAPI BridgeEnableWindow(HWND target, BOOL enable) {
    char class_name[128] = {0};
    if (target) GetClassNameA(target, class_name, (int)sizeof(class_name));
    if (_stricmp(class_name, "Shell_TrayWnd") == 0) {
        BOOL forwarded_enable = enable;
        if (!enable && g_cfg.windowed && !g_cfg.fullscreen) {
            forwarded_enable = TRUE;
            LONG count = InterlockedIncrement(&bridge_taskbar_disable_refusals);
            if (count <= 12)
                Log("taskbar guard: refused game EnableWindow(FALSE) for Shell_TrayWnd; forwarded TRUE");
        } else {
            LONG count = InterlockedIncrement(&bridge_taskbar_disable_refusals);
            if (count <= 12)
                Log("taskbar guard: forwarded game EnableWindow(%s) for Shell_TrayWnd",
                    enable ? "TRUE" : "FALSE");
        }
        return bridge_enable_window_original(target, forwarded_enable);
    }
    return bridge_enable_window_original(target, enable);
}

/* PC build-specific API table, corroborated from the unpacked image:
 * FindWindowA at RVA 0x469240, EnableWindow at 0x469244,
 * SetWindowPos at 0x46923c. Verify all three before patching. */
static BOOL BridgeTryInstallTaskbarGuard(void) {
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    HMODULE user32 = GetModuleHandleW(L"user32.dll");
    if (!base || !user32) return FALSE;
    void **find_slot = (void **)(base + 0x469240);
    void **enable_slot = (void **)(base + 0x469244);
    void **position_slot = (void **)(base + 0x46923c);
    if (!BridgeRange(find_slot, sizeof(void *), FALSE) ||
        !BridgeRange(enable_slot, sizeof(void *), FALSE) ||
        !BridgeRange(position_slot, sizeof(void *), FALSE)) return FALSE;

    void *find_window = (void *)GetProcAddress(user32, "FindWindowA");
    void *enable_window = (void *)GetProcAddress(user32, "EnableWindow");
    void *set_window_pos = (void *)GetProcAddress(user32, "SetWindowPos");
    if (!find_window || !enable_window || !set_window_pos) return FALSE;
    if (*enable_slot == (void *)BridgeEnableWindow) return TRUE;
    if (*find_slot != find_window || *enable_slot != enable_window ||
        *position_slot != set_window_pos) return FALSE;

    HMODULE resident = NULL;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                            (LPCWSTR)(uintptr_t)BridgeEnableWindow, &resident)) return FALSE;
    DWORD protection = 0;
    if (!VirtualProtect(enable_slot, sizeof(void *), PAGE_READWRITE, &protection)) return FALSE;
    bridge_enable_window_original = (BOOL (WINAPI *)(HWND, BOOL))enable_window;
    InterlockedExchangePointer(enable_slot, (void *)BridgeEnableWindow);
    DWORD ignored = 0;
    VirtualProtect(enable_slot, sizeof(void *), protection, &ignored);
    FlushInstructionCache(GetCurrentProcess(), enable_slot, sizeof(void *));
    Log("taskbar guard: installed on verified EnableWindow API slot");
    return TRUE;
}

static DWORD WINAPI BridgeTaskbarGuardThread(void *unused) {
    (void)unused;
    for (unsigned attempt = 0; attempt < 2000; ++attempt) {
        if (BridgeTryInstallTaskbarGuard()) return 0;
        Sleep(1);
    }
    Log("taskbar guard: verified EnableWindow API slot was not ready within 2000 ms");
    return 0;
}

static void BridgeStartTaskbarGuard(void) {
    if (!g_cfg.configured || !g_cfg.windowed || g_cfg.fullscreen) return;
    HANDLE thread = CreateThread(NULL, 0, BridgeTaskbarGuardThread, NULL, 0, NULL);
    if (thread) CloseHandle(thread);
    else Log("taskbar guard: worker thread creation failed error=%lu", (unsigned long)GetLastError());
}
static void BridgeClearKeyboard(void) {
    /* The same current/previous 256-key buffers cleared by the engine's failure path. */
    ZeroMemory((void *)(uintptr_t)0x940ec0, 256);
    ZeroMemory((void *)(uintptr_t)0x940c90, 256);
}

static volatile LONG bridge_game_input_ticks;
static volatile LONG bridge_helper_update_us;
static volatile LONG bridge_world_update_us;

static void BridgeAddFrameTiming(volatile LONG *total, LARGE_INTEGER before) {
    static LARGE_INTEGER frequency;
    LARGE_INTEGER after;
    if (!before.QuadPart || (!frequency.QuadPart && !QueryPerformanceFrequency(&frequency)) ||
        !QueryPerformanceCounter(&after)) return;
    LONGLONG ticks = after.QuadPart - before.QuadPart;
    if (ticks >= 0 && ticks <= frequency.QuadPart)
        InterlockedExchangeAdd(total, (LONG)(ticks * 1000000 / frequency.QuadPart));
}


/* Bounded startup diagnostics. Measures wall time on the game thread, not
 * input-to-photon latency. No input values are recorded. */
typedef struct {
    LONGLONG frequency;
    DWORD started, window;
    LONG samples, blocked, helperSlow, keyboardSlow;
    LONGLONG helperMax, keyboardMax;
    BOOL finished;
} BridgeStartupInputTiming;
static BridgeStartupInputTiming bridge_startup_input_timing;

static BOOL BridgeStartupInputTimingBegin(LARGE_INTEGER *begin) {
    BridgeStartupInputTiming *timing = &bridge_startup_input_timing;
    if (timing->finished) return FALSE;
    if (!timing->frequency) {
        LARGE_INTEGER frequency;
        if (!QueryPerformanceFrequency(&frequency) || frequency.QuadPart <= 0) {
            timing->finished = TRUE;
            return FALSE;
        }
        timing->frequency = frequency.QuadPart;
        timing->started = timing->window = GetTickCount();
    }
    if ((DWORD)(GetTickCount() - timing->started) >= 30000) {
        timing->finished = TRUE;
        return FALSE;
    }
    return QueryPerformanceCounter(begin);
}

static void BridgeStartupInputTimingEnd(LARGE_INTEGER begin, LARGE_INTEGER helperEnd,
    LARGE_INTEGER keyboardBegin, LARGE_INTEGER keyboardEnd, BOOL blocked) {
    BridgeStartupInputTiming *timing = &bridge_startup_input_timing;
    if (!begin.QuadPart || !helperEnd.QuadPart || timing->frequency <= 0) return;
    LONGLONG helper = helperEnd.QuadPart - begin.QuadPart;
    LONGLONG keyboard = blocked ? 0 : keyboardEnd.QuadPart - keyboardBegin.QuadPart;
    if (helper < 0 || keyboard < 0) return;
    ++timing->samples;
    if (blocked) ++timing->blocked;
    if (helper > timing->helperMax) timing->helperMax = helper;
    if (keyboard > timing->keyboardMax) timing->keyboardMax = keyboard;
    if (helper * 1000 >= timing->frequency * 8) ++timing->helperSlow;
    if (keyboard * 1000 >= timing->frequency * 8) ++timing->keyboardSlow;
    DWORD now = GetTickCount();
    if ((DWORD)(now - timing->window) < 5000) return;
    Log("startup input timing: elapsed=%lu ms samples=%ld background=%ld helper max=%.2f ms slow=%ld keyboard max=%.2f ms slow=%ld (threshold 8 ms)",
        (unsigned long)(now - timing->started), (long)timing->samples, (long)timing->blocked,
        1000.0 * timing->helperMax / timing->frequency, (long)timing->helperSlow,
        1000.0 * timing->keyboardMax / timing->frequency, (long)timing->keyboardSlow);
    timing->window = now;
    timing->samples = timing->blocked = timing->helperSlow = timing->keyboardSlow = 0;
    timing->helperMax = timing->keyboardMax = 0;
}

static void __cdecl BridgeKeyboardPoll(void) {
    LARGE_INTEGER inputBegin = {0}, helperEnd = {0}, keyboardBegin = {0}, keyboardEnd = {0};
    BOOL measureStartup = BridgeStartupInputTimingBegin(&inputBegin);
    LARGE_INTEGER helperStart = {0};
    if (g_cfg.frame_limit_fps > 60) {
        InterlockedIncrement(&bridge_game_input_ticks);
        QueryPerformanceCounter(&helperStart);
    }
    BridgeLiveGhostPoll();
    BridgeProcessLiveCharacterRequest();
    BridgeProcessMapTeleportRequest();
    BridgeLiveMaintainCharacterSelection();
    BridgeAnimationRetargetTrackPlayer();
    BridgeProcessLiveHudDiagnosticRequest();
    BridgeProcessLiveInventoryRequest();
    if (bridge_crystal_inventory_state) {
        BridgeProcessCrystalInventoryRequest();
        if (InterlockedCompareExchange(&bridge_crystal_native_registry_installed, 0, 0))
            BridgeCrystalSyncNativeItem((DWORD *)&bridge_crystal_extra_row);
        BridgeCrystalExpireProjectiles();
        BridgeCrystalExpirePendingThrow();
    }
    BridgeProcessPuscaInventoryRequest();
    BridgeProcessLiveItemRandomizerRequest();
    BridgePogoProcessInventory();
    BridgePogoPoll();
    BridgeProcessManualLevelRequest(FALSE);
    BridgeRefreshCamera();
    BridgeRefreshVideoCrop();
    BridgeAddFrameTiming(&bridge_helper_update_us, helperStart);
    if (measureStartup) QueryPerformanceCounter(&helperEnd);
    BOOL active = !BridgeBackground(bridge_window);
    BOOL focusChanged = InterlockedExchange(&bridge_input_active, active) != active;
    if (focusChanged) {
        InterlockedExchange(&bridge_keyboard_focus_diagnostic_stage, active ? 0 : 1);
        Log("engine bridge: keyboard input %s", active ? "enabled (foreground)" : "blocked (background); clearing current/previous state");
    }
    if (!active) {
        BridgeClearKeyboard();
        if (focusChanged) InterlockedExchange(&bridge_keyboard_focus_diagnostic_stage, 2);
        BridgeFirstPersonResetMouseLookInput();
        if (focusChanged) InterlockedExchange(&bridge_keyboard_focus_diagnostic_stage, 3);
        if (measureStartup) BridgeStartupInputTimingEnd(inputBegin, helperEnd, keyboardBegin, keyboardEnd, TRUE);
        return;
    }
    if (measureStartup) QueryPerformanceCounter(&keyboardBegin);
    ((void (__cdecl *)(void))(uintptr_t)0x6e8a80)();
    if (measureStartup) {
        QueryPerformanceCounter(&keyboardEnd);
        BridgeStartupInputTimingEnd(inputBegin, helperEnd, keyboardBegin, keyboardEnd, FALSE);
    }
    /* Focus can change while DirectInput is reading the device. */
    if (BridgeBackground(bridge_window)) {
        BridgeClearKeyboard();
        BridgeFirstPersonResetMouseLookInput();
    } else if (bridge_first_person_active) BridgeFirstPersonPollMouseLookInput();
}

static void *__cdecl BridgeControllerPoll(int index) {
    if (BridgeBackground(bridge_window)) return NULL;
    void *state = ((void *(__cdecl *)(int))(uintptr_t)0x6e8660)(index);
    if (BridgeBackground(bridge_window)) return NULL;
    return state;
}

static BOOL BridgeRange(const void *pointer, SIZE_T length, BOOL writable) {
    MEMORY_BASIC_INFORMATION info;
    if (!VirtualQuery(pointer, &info, sizeof(info)) || info.State != MEM_COMMIT ||
        (info.Protect & (PAGE_GUARD | PAGE_NOACCESS))) return FALSE;
    uintptr_t at = (uintptr_t)pointer, start = (uintptr_t)info.BaseAddress;
    if (at < start || length > info.RegionSize || at - start > info.RegionSize - length) return FALSE;
    DWORD access = info.Protect & 0xff;
    if (writable) return access == PAGE_READWRITE || access == PAGE_EXECUTE_READWRITE;
    return access == PAGE_READONLY || access == PAGE_READWRITE || access == PAGE_WRITECOPY ||
           access == PAGE_EXECUTE_READ || access == PAGE_EXECUTE_READWRITE || access == PAGE_EXECUTE_WRITECOPY;
}

/* The 4 GB RAM patch, offset and values.
 *
 * LargeAddressAwarePatch.Apply in Gizmo86.Core sets IMAGE_FILE_LARGEADDRESSAWARE (0x20) in
 * the COFF Characteristics field, which is at file offset 318 for this build: the PE header is
 * at 0x128 and the field is at pe+22. The measured original is 0x010F, so the patched byte is
 * 0x2F. Confirmed 2026-10-07: the installed executable differs from the original at exactly
 * one byte, offset 318, 0x0F -> 0x2F, and its SHA-256 differs while its length does not.
 *
 * It lives in the COFF header, which ends before the first section's raw data at 0x400, so the
 * packer never touched it and one OR of one bit is enough to change the hash of the whole file.
 */
#define BRIDGE_LAA_FLAG 0x0020
#define BRIDGE_LAA_OFFSET 318
#define BRIDGE_LAA_EXPECTED 0x010F
#define BRIDGE_LAA_PATCHED 0x012F

/* Whether the executable carries the 4 GB RAM flag, recorded so the log can say so. Set by
 * BridgeFingerprint; the bridge's other behaviour does not depend on it, because raising the
 * address ceiling changes no game logic. */
static int bridge_ram_patched;

static BOOL BridgeFingerprint(void) {
    static const BYTE expected[32] = {
        0x0c,0xd0,0x31,0x52,0xb1,0x9d,0x72,0xa9,0xd6,0x84,0x30,0xe7,0xbe,0x40,0xd5,0x01,
        0xdc,0x51,0x1a,0x29,0xb1,0x42,0x32,0x88,0xa5,0xc7,0x72,0x9b,0xcf,0xa0,0xea,0xf7 };
    WCHAR path[MAX_PATH];
    HCRYPTPROV provider = 0; HCRYPTHASH hash = 0;
    HANDLE file = INVALID_HANDLE_VALUE;
    BOOL valid = FALSE;
    DWORD pathLength = GetModuleFileNameW(NULL, path, MAX_PATH);
    if (!pathLength || pathLength >= MAX_PATH) return FALSE;
    file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                       NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) return FALSE;
    LARGE_INTEGER size;
    if (!GetFileSizeEx(file, &size) || size.QuadPart != 1850880) goto done;
    if (!CryptAcquireContextW(&provider, NULL, NULL, PROV_RSA_AES, CRYPT_VERIFYCONTEXT) ||
        !CryptCreateHash(provider, CALG_SHA_256, 0, 0, &hash)) goto done;

    BYTE buffer[65536], digest[32]; DWORD count = 0, digestSize = sizeof(digest);
    LONGLONG total = 0;
    BOOL normalised = FALSE;
    for (;;) {
        if (!ReadFile(file, buffer, sizeof(buffer), &count, NULL)) goto done;
        if (!count) break;
        /* The Characteristics field is at offset 318, comfortably inside the first 64 KB read,
         * so it is always wholly within one buffer. Normalise it before hashing: the RAM flag is
         * an address-ceiling change, not a code change, and folding it into the fingerprint made
         * a Gizmo-applied 4 GB patch look like a different program - which silently disabled
         * every engine-side helper on the installed copy for as long as the patch was on.
         *
         * The guard is on the whole field, not the single bit: after clearing the flag it must
         * equal the measured 0x010F exactly, so a build differing in any other Characteristics
         * bit is still refused. One digest to maintain, and both RAM states hash identically. */
        if (!normalised && (LONGLONG)count > BRIDGE_LAA_OFFSET + 1) {
            unsigned field = (unsigned)buffer[BRIDGE_LAA_OFFSET] |
                             ((unsigned)buffer[BRIDGE_LAA_OFFSET + 1] << 8);
            bridge_ram_patched = (field & (unsigned)BRIDGE_LAA_FLAG) ? 1 : 0;
            if ((field & ~(unsigned)BRIDGE_LAA_FLAG) != (unsigned)BRIDGE_LAA_EXPECTED) {
                Log("engine bridge: characteristics 0x%04x, expected 0x%04x or 0x%04x",
                    field, (unsigned)BRIDGE_LAA_EXPECTED, (unsigned)BRIDGE_LAA_PATCHED);
                goto done;
            }
            buffer[BRIDGE_LAA_OFFSET] = (BYTE)(BRIDGE_LAA_EXPECTED & 0xff);
            buffer[BRIDGE_LAA_OFFSET + 1] = (BYTE)((BRIDGE_LAA_EXPECTED >> 8) & 0xff);
            normalised = TRUE;
        }
        if (!CryptHashData(hash, buffer, count, 0)) goto done;
        total += count;
    }
    if (!normalised) goto done;
    if (total == size.QuadPart && CryptGetHashParam(hash, HP_HASHVAL, digest, &digestSize, 0) &&
        digestSize == sizeof(expected) && !memcmp(digest, expected, sizeof(expected))) valid = TRUE;
done:
    if (hash) CryptDestroyHash(hash);
    if (provider) CryptReleaseContext(provider, 0);
    CloseHandle(file);
    return valid;
}

#include "camera_aspect.h"
#ifdef GIZMO_DRAW_TRACE
#include "draw_trace.h"
#endif
#ifdef GIZMO_RENDER_TRACE
#include "render_trace.h"
#include "command_trace.h"
#endif
#ifdef GIZMO_UI_TRACE
#include "ui_trace.h"
#include "ui_graphics_trace.h"
#endif
#ifdef GIZMO_STARTUP_TRACE
#include "startup_trace.h"
#endif
#include "viewport_aspect.h"
#include "aspect_crop.h"
#include "video_crop.h"
#include "ui_hud_position.h"
#ifdef GIZMO_HUD_CACHE_TRACE
#include "hud_cache_trace.h"
#endif
#include "ui_scale.h"
#include "ui_book_scale.h"
#include "ui_hud_scale.h"

static BOOL bridge_dimensions_only_applied;

/* Diagnostic control: synchronize the game and backbuffer dimensions, but skip the
 * optional focus, input, camera, UI, HUD, and video hooks used by the full helper. */
static BOOL ApplyEngineDisplayDimensionsOnly(HWND window, IDirect3DDevice9 *device,
                                              const D3DPRESENT_PARAMETERS *original,
                                              const D3DPRESENT_PARAMETERS *actual) {
    if (!actual->Windowed || !window || !device || bridge_dimensions_only_applied) return FALSE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) {
        Log("performance baseline: executable fingerprint mismatch; no engine changes");
        return FALSE;
    }
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew < 0 || dos->e_lfanew > 4096) return FALSE;
    IMAGE_NT_HEADERS32 *pe = (IMAGE_NT_HEADERS32 *)(base + dos->e_lfanew);
    if (pe->Signature != IMAGE_NT_SIGNATURE || pe->FileHeader.Machine != IMAGE_FILE_MACHINE_I386 ||
        pe->FileHeader.TimeDateStamp != 0x413f1015 || pe->OptionalHeader.SizeOfImage != 5672960) return FALSE;

    DWORD *width = (DWORD *)(base + 0x540d98), *height = (DWORD *)(base + 0x540d9c);
    DWORD *mode = (DWORD *)(base + 0x526790 + 0x28);
    DWORD *display = (DWORD *)(base + 0x520e00);
    if (!BridgeRange(width, 8, TRUE) || !BridgeRange(mode, 8, TRUE) ||
        !BridgeRange(base + 0x53ed60, sizeof(HWND), FALSE) ||
        !BridgeRange(base + 0x526790 + 0x74, sizeof(void *), FALSE) ||
        !BridgeRange(display, 0xe0, FALSE) || display[0] != 0x8a9710 ||
        *(HWND *)(base + 0x53ed60) != window ||
        *(IDirect3DDevice9 **)(base + 0x526790 + 0x74) != device) {
        Log("performance baseline: live display ownership check failed; no engine changes");
        return FALSE;
    }

    DWORD descriptorCount = display[0xd8 / 4], descriptorIndex = display[0xdc / 4];
    uintptr_t descriptorBase = display[0xd4 / 4];
    if (!descriptorBase || !descriptorCount || descriptorCount > 4096 ||
        descriptorIndex >= descriptorCount ||
        descriptorBase > UINTPTR_MAX - (SIZE_T)descriptorCount * 16) return FALSE;
    DWORD *descriptor = (DWORD *)(descriptorBase + (SIZE_T)descriptorIndex * 16);
    if (!BridgeRange(descriptor, 16, TRUE) ||
        *width != original->BackBufferWidth || *height != original->BackBufferHeight ||
        mode[0] != original->BackBufferWidth || mode[1] != original->BackBufferHeight ||
        descriptor[0] != original->BackBufferWidth || descriptor[1] != original->BackBufferHeight) {
        Log("performance baseline: display dimensions changed or descriptor mismatched; no engine changes");
        return FALSE;
    }

    *width = mode[0] = descriptor[0] = actual->BackBufferWidth;
    *height = mode[1] = descriptor[1] = actual->BackBufferHeight;
    bridge_dimensions_only_applied = TRUE;
    Log("performance baseline: synchronized game and backbuffer dimensions to %lux%lu; optional runtime hooks skipped",
        (unsigned long)actual->BackBufferWidth, (unsigned long)actual->BackBufferHeight);
    return TRUE;
}

static void (WINAPI *bridge_original_frame_sleep)(DWORD);
static volatile LONG bridge_native_frame_sleeps;
static volatile LONG bridge_native_frame_sleep_requested_ms;
static volatile LONG bridge_native_frame_sleep_elapsed_us;
static LONGLONG bridge_native_frame_sleep_frequency;

static void WINAPI BridgeMeasureNativeFrameSleep(DWORD milliseconds) {
    LARGE_INTEGER before, after;
    BOOL timed = QueryPerformanceCounter(&before);
    /* The pre-Present limiter owns pacing during the high refresh experiment.
       Keep native yielding for background operation and unusually long waits. */
    if (milliseconds == 0 || milliseconds > 10 ||
        BridgeBackground(bridge_window))
        bridge_original_frame_sleep(milliseconds);
    if (!timed || !QueryPerformanceCounter(&after)) return;
    LONGLONG elapsed = after.QuadPart - before.QuadPart;
    if (elapsed < 0 || elapsed > bridge_native_frame_sleep_frequency * 5 || milliseconds > 5000) return;
    InterlockedIncrement(&bridge_native_frame_sleeps);
    InterlockedExchangeAdd(&bridge_native_frame_sleep_requested_ms, (LONG)milliseconds);
    InterlockedExchangeAdd(&bridge_native_frame_sleep_elapsed_us,
        (LONG)(elapsed * 1000000 / bridge_native_frame_sleep_frequency));
}

static void BridgeInstallFrameSleepMeasurement(BYTE *base) {
    static const BYTE expectedCall[] = { 0xFF, 0x15, 0x58, 0x90, 0x86, 0x00 };
    BYTE *call = base + 0x215B32;
    const void *slot = base + 0x469058;
    LARGE_INTEGER frequency;
    if (!BridgeRange(call, sizeof(expectedCall), FALSE) ||
        memcmp(call, expectedCall, sizeof(expectedCall)) != 0 ||
        !BridgeRange(slot, sizeof(bridge_original_frame_sleep), FALSE) ||
        !QueryPerformanceFrequency(&frequency) || frequency.QuadPart <= 0) return;
    memcpy(&bridge_original_frame_sleep, slot, sizeof(bridge_original_frame_sleep));
    if (!bridge_original_frame_sleep) return;
    DWORD protection, unused;
    if (!VirtualProtect(call, sizeof(expectedCall), PAGE_EXECUTE_READWRITE, &protection)) return;
    bridge_native_frame_sleep_frequency = frequency.QuadPart;
    DWORD displacement = (DWORD)((uintptr_t)BridgeMeasureNativeFrameSleep - (uintptr_t)(call + 5));
    call[0] = 0xE8;
    memcpy(call + 1, &displacement, sizeof(displacement));
    call[5] = 0x90;
    FlushInstructionCache(GetCurrentProcess(), call, sizeof(expectedCall));
    VirtualProtect(call, sizeof(expectedCall), protection, &unused);
    Log("frame deadline experiment: native foreground frame wait bypass installed; Present limiter owns pacing");
}

static volatile LONG bridge_world_updates;
static volatile LONG bridge_world_delta_adjusted;
static LONGLONG bridge_world_clock_frequency;

static void __attribute__((fastcall)) BridgePaceWorldUpdate(void *world, void *unusedEdx) {
    (void)unusedEdx;
    static void *previousWorld;
    static LONGLONG previousTick;
    LARGE_INTEGER now;
    float *delta = (float *)(uintptr_t)0x008FB968;
    float originalDelta = 0.0f;
    BOOL adjusted = FALSE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if (BridgeBackground(bridge_window) || !BridgeLivePlayerReady(base) ||
        !QueryPerformanceCounter(&now)) {
        previousTick = 0;
    } else {
        double elapsed = previousTick && previousWorld == world
            ? (double)(now.QuadPart - previousTick) / bridge_world_clock_frequency : 0.0;
        previousWorld = world;
        previousTick = now.QuadPart;
        if (elapsed >= 1.0 / 300.0 && elapsed <= 0.1 &&
            (g_cfg.engine_tick_rate || elapsed < 1.0 / 60.0) &&
            BridgeRange(delta, sizeof(*delta), TRUE)) {
            originalDelta = *delta;
            if (isfinite(originalDelta) && originalDelta > 0.0f && originalDelta <= 0.25f) {
                *delta = originalDelta * (float)(elapsed * (g_cfg.engine_tick_rate ? g_cfg.engine_tick_rate : 60));
                adjusted = TRUE;
                InterlockedIncrement(&bridge_world_delta_adjusted);
            }
        }
    }
    InterlockedIncrement(&bridge_world_updates);
    LARGE_INTEGER worldStart = {0};
    if (g_cfg.frame_limit_fps > 60) QueryPerformanceCounter(&worldStart);
    ((void (__attribute__((thiscall)) *)(void *))(uintptr_t)0x627EB0)(world);
    BridgeAddFrameTiming(&bridge_world_update_us, worldStart);
    if (adjusted) *delta = originalDelta;
}

static void BridgeInstallWorldUpdatePacing(BYTE *base) {
    static const BYTE expectedCall[] = { 0xE8, 0x8D, 0xE6, 0x11, 0x00 };
    static const BYTE expectedEntry[] = { 0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x64, 0x89, 0x4D, 0xA0 };
    BYTE *call = base + 0x10981E;
    const BYTE *entry = base + 0x227EB0;
    LARGE_INTEGER frequency;
    if (!BridgeRange(call, sizeof(expectedCall), FALSE) ||
        memcmp(call, expectedCall, sizeof(expectedCall)) != 0 ||
        !BridgeRange(entry, sizeof(expectedEntry), FALSE) ||
        memcmp(entry, expectedEntry, sizeof(expectedEntry)) != 0 ||
        !QueryPerformanceFrequency(&frequency) || frequency.QuadPart <= 0) {
        Log("world pacing experiment: skipped; dispatcher signature or clock unavailable");
        return;
    }
    DWORD protection, unused;
    if (!VirtualProtect(call, sizeof(expectedCall), PAGE_EXECUTE_READWRITE, &protection)) {
        Log("world pacing experiment: skipped; call site could not be updated");
        return;
    }
    bridge_world_clock_frequency = frequency.QuadPart;
    DWORD displacement = (DWORD)((uintptr_t)BridgePaceWorldUpdate - (uintptr_t)(call + 5));
    memcpy(call + 1, &displacement, sizeof(displacement));
    FlushInstructionCache(GetCurrentProcess(), call, sizeof(expectedCall));
    VirtualProtect(call, sizeof(expectedCall), protection, &unused);
    Log("world pacing experiment: scoped world delta correction enabled; all dispatches forwarded");
}

static void BridgeApplyExperimentalFrameDeadline(BYTE *base) {
    if (g_cfg.frame_limit_fps <= 60 || g_cfg.frame_limit_fps > 240) return;
    static const BYTE expectedWait[] = {
        0xD8, 0x1D, 0xA0, 0x56, 0x8A, 0x00, /* fcomp [deadline] */
        0xDF, 0xE0, 0xF6, 0xC4, 0x05, 0x7A, 0x1B,
        0xD9, 0x05, 0xA0, 0x56, 0x8A, 0x00  /* fld [deadline] */
    };
    const BYTE *wait = base + 0x215B10;
    float *deadline = (float *)(base + 0x4A56A0);
    if (!BridgeRange(wait, sizeof(expectedWait), FALSE) ||
        memcmp(wait, expectedWait, sizeof(expectedWait)) != 0 ||
        !BridgeRange(deadline, sizeof(*deadline), FALSE) || *deadline != 0.01657f) {
        Log("frame deadline experiment: skipped; stock frame wait did not match");
        return;
    }
    DWORD originalProtection;
    if (!VirtualProtect(deadline, sizeof(*deadline), PAGE_READWRITE, &originalProtection)) {
        Log("frame deadline experiment: could not make the deadline writable");
        return;
    }
    *deadline = 1.0f / (float)g_cfg.frame_limit_fps;
    DWORD unused;
    if (!VirtualProtect(deadline, sizeof(*deadline), originalProtection, &unused))
        Log("frame deadline experiment: could not restore page protection");
    Log("frame deadline experiment: changed native wait threshold from 16.57 ms to %.2f ms for %d FPS",
        (double)*deadline * 1000.0, g_cfg.frame_limit_fps);
    BridgeInstallFrameSleepMeasurement(base);

}

static BOOL ApplyEngineDisplay(HWND window, IDirect3DDevice9 *device,
                               const D3DPRESENT_PARAMETERS *original,
                               const D3DPRESENT_PARAMETERS *actual) {
    if (!actual->Windowed || !window || !device || bridge_window) return FALSE;
    if (g_cfg.performance_baseline)
        return ApplyEngineDisplayDimensionsOnly(window, device, original, actual);
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) {
        Log("engine bridge: executable fingerprint mismatch; no engine changes"); return FALSE;
    }
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew < 0 || dos->e_lfanew > 4096) return FALSE;
    IMAGE_NT_HEADERS32 *pe = (IMAGE_NT_HEADERS32 *)(base + dos->e_lfanew);
    if (pe->Signature != IMAGE_NT_SIGNATURE || pe->FileHeader.Machine != IMAGE_FILE_MACHINE_I386 ||
        pe->FileHeader.TimeDateStamp != 0x413f1015 || pe->OptionalHeader.SizeOfImage != 5672960) return FALSE;
    static const BYTE focusCode[] = {0xa1,0x60,0xed,0x93,0x00,0x50,0xff,0x15,0x6c,0x92,0x86,0x00,
        0x8b,0x0d,0x60,0xed,0x93,0x00,0x51,0xff,0x15,0x30,0x92,0x86,0x00};
    static const BYTE modeCode[] = {0x83,0xc0,0x28,0x8b,0x4d,0x08,0x8b,0x11,0x89,0x10};
    static const BYTE positionCode[] = {0x6a,0xff,0x8b,0x0d,0x60,0xed,0x93,0x00,
        0x51,0xff,0x15,0x3c,0x92,0x86,0x00};
    static const BYTE keyboardCallCode[] = {0xe8,0xbd,0x4e,0x08,0x00};
    static const BYTE controllerCallCode[] = {0xe8,0xae,0x4a,0x08,0x00};
    static const BYTE controllerPollCode[] = {0x53,0x8b,0x5c,0x24,0x08,0x8b,0x04,0x9d,
        0x88,0x0c,0x94,0x00,0x85,0xc0,0x74,0x6f};
    static const BYTE keyboardPollCode[] = {0xa1,0x74,0x10,0x94,0x00,0x56,0x57,
        0x68,0xc0,0x0e,0x94,0x00,0xb9,0x40,0x00,0x00,0x00,0xbe,0xc0,0x0e,0x94,0x00,
        0xbf,0x90,0x0c,0x94,0x00};
    BYTE *keyboardCall = base + 0x263bbe;
    BYTE *controllerCall = base + 0x263bad;
    SIZE_T inputCodeSize = (SIZE_T)(keyboardCall + 5 - controllerCall);
    if (!BridgeRange(base + 0x28f245, sizeof(focusCode), FALSE) ||
        memcmp(base + 0x28f245, focusCode, sizeof(focusCode)) ||
        !BridgeRange(base + 0x2983fa, sizeof(modeCode), FALSE) ||
        memcmp(base + 0x2983fa, modeCode, sizeof(modeCode)) ||
        !BridgeRange(base + 0x20d686, sizeof(positionCode), FALSE) ||
        memcmp(base + 0x20d686, positionCode, sizeof(positionCode)) ||
        !BridgeRange(keyboardCall, sizeof(keyboardCallCode), FALSE) ||
        memcmp(keyboardCall, keyboardCallCode, sizeof(keyboardCallCode)) ||
        !BridgeRange(base + 0x2e8a80, sizeof(keyboardPollCode), FALSE) ||
        memcmp(base + 0x2e8a80, keyboardPollCode, sizeof(keyboardPollCode)) ||
        !BridgeRange(controllerCall, sizeof(controllerCallCode), FALSE) ||
        memcmp(controllerCall, controllerCallCode, sizeof(controllerCallCode)) ||
        !BridgeRange(base + 0x2e8660, sizeof(controllerPollCode), FALSE) ||
        memcmp(base + 0x2e8660, controllerPollCode, sizeof(controllerPollCode))) {
        Log("engine bridge: code signatures mismatch; no engine changes"); return FALSE;
    }
    DWORD *width = (DWORD *)(base + 0x540d98), *height = (DWORD *)(base + 0x540d9c);
    DWORD *mode = (DWORD *)(base + 0x526790 + 0x28);
    /* Viewport and screen-space code read the selected display descriptor,
     * not the renderer's copied mode. Keep the logical 640x480 UI space intact. */
    DWORD *display = (DWORD *)(base + 0x520e00);
    void **foregroundSlot = (void **)(base + 0x469230), **focusSlot = (void **)(base + 0x46926c);
    void **positionSlot = (void **)(base + 0x46923c);
    if (!BridgeRange(base + 0x540ec0, 256, TRUE) || !BridgeRange(base + 0x540c90, 256, TRUE) ||
        !BridgeRange(display, 0xe0, FALSE) || display[0] != 0x8a9710 ||
        !BridgeRange(width, 8, TRUE) ||
        !BridgeRange(mode, 8, TRUE) || !BridgeRange(base + 0x53ed60, sizeof(HWND), FALSE) ||
        !BridgeRange(base + 0x526790 + 0x74, sizeof(void *), FALSE) ||
        !BridgeRange(foregroundSlot, sizeof(void *), FALSE) || !BridgeRange(focusSlot, sizeof(void *), FALSE) ||
        !BridgeRange(positionSlot, sizeof(void *), FALSE)) return FALSE;
    DWORD descriptorCount = display[0xd8 / 4], descriptorIndex = display[0xdc / 4];
    uintptr_t descriptorBase = display[0xd4 / 4];
    if (!descriptorBase || !descriptorCount || descriptorCount > 4096 || descriptorIndex >= descriptorCount ||
        descriptorBase > UINTPTR_MAX - (SIZE_T)descriptorCount * 16) return FALSE;
    DWORD *descriptor = (DWORD *)(descriptorBase + (SIZE_T)descriptorIndex * 16);
    if (!BridgeRange(descriptor, 16, TRUE) || descriptor[0] != original->BackBufferWidth ||
        descriptor[1] != original->BackBufferHeight) {
        Log("engine bridge: display descriptor mismatch; no engine changes"); return FALSE;
    }
    HMODULE user32 = GetModuleHandleW(L"user32.dll");
    void *foreground = (void *)GetProcAddress(user32, "SetForegroundWindow");
    void *focus = (void *)GetProcAddress(user32, "SetFocus");
    void *position = (void *)GetProcAddress(user32, "SetWindowPos");
    if (*(HWND *)(base + 0x53ed60) != window || *(IDirect3DDevice9 **)(base + 0x526790 + 0x74) != device ||
        *width != original->BackBufferWidth || *height != original->BackBufferHeight ||
        mode[0] != original->BackBufferWidth || mode[1] != original->BackBufferHeight ||
        !foreground || !focus || !position || *foregroundSlot != foreground || *focusSlot != focus ||
        *positionSlot != position) {
        Log("engine bridge: live ownership/dimensions/API check failed; no engine changes"); return FALSE;
    }
    DWORD firstProtection, secondProtection, thirdProtection, codeProtection;
    /* API slots outlive device release; keep their callbacks resident until process exit. */
    HMODULE resident;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                           (LPCWSTR)(uintptr_t)BridgeFocus, &resident)) return FALSE;
    if (!VirtualProtect(foregroundSlot, sizeof(void *), PAGE_READWRITE, &firstProtection)) return FALSE;
    if (!VirtualProtect(focusSlot, sizeof(void *), PAGE_READWRITE, &secondProtection)) {
        DWORD unused; VirtualProtect(foregroundSlot, sizeof(void *), firstProtection, &unused); return FALSE;
    }
    if (!VirtualProtect(positionSlot, sizeof(void *), PAGE_READWRITE, &thirdProtection)) {
        DWORD unused;
        VirtualProtect(focusSlot, sizeof(void *), secondProtection, &unused);
        VirtualProtect(foregroundSlot, sizeof(void *), firstProtection, &unused);
        return FALSE;
    }
    if (!VirtualProtect(controllerCall, inputCodeSize, PAGE_EXECUTE_READWRITE, &codeProtection)) {
        DWORD unused;
        VirtualProtect(positionSlot, sizeof(void *), thirdProtection, &unused);
        VirtualProtect(focusSlot, sizeof(void *), secondProtection, &unused);
        VirtualProtect(foregroundSlot, sizeof(void *), firstProtection, &unused);
        return FALSE;
    }
    bridge_window = window;
    BridgeReleaseWindowPriority();
    bridge_foreground_original = (BOOL (WINAPI *)(HWND))foreground;
    bridge_focus_original = (HWND (WINAPI *)(HWND))focus;
    bridge_position_original = (BOOL (WINAPI *)(HWND, HWND, int, int, int, int, UINT))position;
    InterlockedExchangePointer(foregroundSlot, (void *)BridgeForeground);
    InterlockedExchangePointer(focusSlot, (void *)BridgeFocus);
    InterlockedExchangePointer(positionSlot, (void *)BridgePosition);
    DWORD keyboardRelative = (DWORD)((uintptr_t)BridgeKeyboardPoll - ((uintptr_t)keyboardCall + 5));
    DWORD controllerRelative = (DWORD)((uintptr_t)BridgeControllerPoll - ((uintptr_t)controllerCall + 5));
    memcpy(keyboardCall + 1, &keyboardRelative, sizeof(keyboardRelative));
    memcpy(controllerCall + 1, &controllerRelative, sizeof(controllerRelative));
    FlushInstructionCache(GetCurrentProcess(), controllerCall, inputCodeSize);
    DWORD unused;
    VirtualProtect(controllerCall, inputCodeSize, codeProtection, &unused);
    VirtualProtect(positionSlot, sizeof(void *), thirdProtection, &unused);
    VirtualProtect(focusSlot, sizeof(void *), secondProtection, &unused);
    VirtualProtect(foregroundSlot, sizeof(void *), firstProtection, &unused);
    *width = mode[0] = descriptor[0] = actual->BackBufferWidth;
    *height = mode[1] = descriptor[1] = actual->BackBufferHeight;
    Log("engine bridge: synchronized selected display descriptor %lu from %lux%lu to %lux%lu",
        (unsigned long)descriptorIndex, (unsigned long)original->BackBufferWidth,
        (unsigned long)original->BackBufferHeight, (unsigned long)descriptor[0], (unsigned long)descriptor[1]);
    Log("engine bridge: applied %lux%lu engine dimensions and background focus guards",
        (unsigned long)*width, (unsigned long)*height);

    /* Only the game's proven low-level keyboard hook; no other process is touched. */
    HHOOK *hook = (HHOOK *)(base + 0x517668);
    HMODULE keyboard = GetModuleHandleW(L"KBhook.dll");
    if (keyboard && BridgeRange(hook, sizeof(*hook), TRUE) &&
        BridgeRange(base + 0x517670, sizeof(void *), FALSE) &&
        *(void **)(base + 0x517670) == (void *)GetProcAddress(keyboard, "MyKeyboardProc") && *hook) {
        if (UnhookWindowsHookEx(*hook)) {
            *hook = NULL;
            typedef void (__cdecl *SetHookFn)(HHOOK);
            SetHookFn setHook = (SetHookFn)GetProcAddress(keyboard, "SetCurrentHook");
            if (setHook) setHook(NULL);
            Log("engine bridge: released game global shortcut-blocking keyboard hook");
        } else Log("engine bridge: keyboard hook release failed error=%lu", (unsigned long)GetLastError());
    }
#ifdef GIZMO_PLAYER_STATE_TRACE
    BridgeInstallPlayerStateObservation();
#endif
    BridgeInstallCameraAspect(actual);
#ifdef GIZMO_RENDER_TRACE
    BridgeInstallRenderTrace();
    BridgeInstallCommandTrace();
#endif
#ifdef GIZMO_UI_TRACE
    BridgeInstallUiTrace();
    BridgeInstallUiGraphicsTrace();
#endif
#ifdef GIZMO_STARTUP_TRACE
    BridgeInstallStartupTrace();
#endif
    BridgeInstallViewportAspect(actual);
    BridgeInstallUiScale(actual);
    BridgeInstallBookScale(actual);
    BridgeInstallHudScale(actual);
    BridgeInstallHudPosition(actual);
#ifdef GIZMO_HUD_CACHE_TRACE
    BridgeInstallHudCacheTrace();
#endif
    BridgeInstallVideoCrop();
    BridgeApplyExperimentalFrameDeadline(base);
    if (bridge_native_frame_sleep_frequency || g_cfg.engine_tick_rate) BridgeInstallWorldUpdatePacing(base);
    return TRUE;
}
