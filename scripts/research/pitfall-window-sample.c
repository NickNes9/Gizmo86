/* Local diagnostic for the disposable x86 Pitfall copy. Records the window
 * thread's instruction module/RVA; no memory dump, debugger, or input. */
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0603
#include <windows.h>
#include <processsnapshot.h>
#include <tlhelp32.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>

typedef struct { DWORD pid, tid; HWND window; } Target;

static BOOL CALLBACK find_window(HWND window, LPARAM arg) {
    Target *target = (Target *)arg;
    DWORD owner = 0;
    DWORD tid = GetWindowThreadProcessId(window, &owner);
    if (owner != target->pid || !tid) return TRUE;
    wchar_t title[64];
    if (!GetWindowTextW(window, title, 64) ||
        _wcsicmp(title, L"PitFall - The Lost Expedition")) return TRUE;
    target->tid = tid;
    target->window = window;
    return FALSE;
}

static void print_instruction(DWORD pid, DWORD eip) {
    HANDLE mods = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
    if (mods == INVALID_HANDLE_VALUE) {
        wprintf(L" module_snapshot_error=%lu\n", GetLastError());
        return;
    }
    MODULEENTRY32W mod = {0};
    mod.dwSize = sizeof(mod);
    if (Module32FirstW(mods, &mod)) do {
        ULONG_PTR base = (ULONG_PTR)mod.modBaseAddr;
        if ((ULONG_PTR)eip >= base && (ULONG_PTR)eip - base < mod.modBaseSize) {
            wprintf(L" module=%ls rva=0x%08lX\n", mod.szModule, (unsigned long)(eip - base));
            CloseHandle(mods);
            return;
        }
    } while (Module32NextW(mods, &mod));
    CloseHandle(mods);
    wprintf(L" module=unmapped\n");
}

/* Check only the expected local hook module. Snapshot/enumeration failures are
 * reported as unavailable, never conflated with a successful absent result. */
static void print_kbhook_presence(DWORD pid) {
    DWORD flags = TH32CS_SNAPMODULE;
#if defined(_WIN64)
    flags |= TH32CS_SNAPMODULE32;
#endif
    HANDLE modules = INVALID_HANDLE_VALUE;
    DWORD error = ERROR_SUCCESS;
    for (unsigned attempt = 0; attempt < 5; ++attempt) {
        modules = CreateToolhelp32Snapshot(flags, pid);
        if (modules != INVALID_HANDLE_VALUE) break;
        error = GetLastError();
        if (error != ERROR_BAD_LENGTH) break;
        Sleep(1);
    }
    if (modules == INVALID_HANDLE_VALUE) {
        wprintf(L"KBhook.dll observation=unavailable stage=snapshot error=%lu\n", error);
        return;
    }

    MODULEENTRY32W module = {0};
    module.dwSize = sizeof(module);
    if (!Module32FirstW(modules, &module)) {
        error = GetLastError();
        CloseHandle(modules);
        wprintf(L"KBhook.dll observation=unavailable stage=enumerate-first error=%lu\n", error);
        return;
    }

    do {
        if (_wcsicmp(module.szModule, L"KBhook.dll") == 0) {
            CloseHandle(modules);
            wprintf(L"KBhook.dll observation=present\n");
            return;
        }
    } while (Module32NextW(modules, &module));

    error = GetLastError();
    CloseHandle(modules);
    if (error == ERROR_NO_MORE_FILES)
        wprintf(L"KBhook.dll observation=absent\n");
    else
        wprintf(L"KBhook.dll observation=unavailable stage=enumerate-next error=%lu\n", error);
}

/* Diagnostic-only frame-pointer walk. Stop on an omitted, changed, or invalid
 * frame; this is not a complete or symbolized Windows stack. Don't write
 * stack contents or registers to disk. */
static void print_frames(HANDLE process, DWORD pid, const CONTEXT *context) {
    DWORD fp = context->Ebp;
    DWORD sp = context->Esp;
    for (unsigned i = 0; i < 6; i++) {
        if ((fp & 3) || fp < sp || fp - sp > 1024 * 1024) break;
        DWORD frame[2];
        SIZE_T read = 0;
        if (!ReadProcessMemory(process, (const void *)(ULONG_PTR)fp, frame, sizeof(frame), &read) ||
            read != sizeof(frame) || !frame[1]) break;
        wprintf(L" frame_pointer_candidate=%u", i);
        print_instruction(pid, frame[1]);
        if (frame[0] <= fp) break;
        fp = frame[0];
    }
}

int wmain(int argc, wchar_t **argv) {
    if (argc != 3) {
        fwprintf(stderr, L"usage: pitfall-window-sample <pid> <absolute-disposable-executable-path>\n");
        return 2;
    }
    wchar_t *end = NULL;
    DWORD pid = wcstoul(argv[1], &end, 10);
    if (!pid || *end || !wcsstr(argv[2], L"\\artifacts\\verification\\") ||
        !wcsstr(argv[2], L"\\PITFALL The Lost Expedition.exe")) return 2;
    HANDLE process = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ | SYNCHRONIZE, FALSE, pid);
    if (!process) {
        wprintf(L"KBhook.dll observation=unavailable stage=open-process error=%lu\n", GetLastError());
        return 1;
    }
    wchar_t actual[32768];
    DWORD length = sizeof(actual) / sizeof(actual[0]);
    Target target = {pid, 0, NULL};
    if (!QueryFullProcessImageNameW(process, 0, actual, &length)) {
        wprintf(L"KBhook.dll observation=unavailable stage=target-image error=%lu\n", GetLastError());
        CloseHandle(process);
        return 1;
    }
    if (_wcsicmp(actual, argv[2])) {
        wprintf(L"KBhook.dll observation=unavailable stage=target-validation reason=executable-path-mismatch\n");
        CloseHandle(process);
        return 1;
    }
    if (WaitForSingleObject(process, 0) != WAIT_TIMEOUT) {
        wprintf(L"KBhook.dll observation=unavailable stage=target-validation reason=process-exited\n");
        CloseHandle(process);
        return 1;
    }
    EnumWindows(find_window, (LPARAM)&target);
    if (!target.tid) {
        wprintf(L"KBhook.dll observation=unavailable stage=window-discovery reason=no-matching-game-window\n");
        CloseHandle(process);
        return 1;
    }

    print_kbhook_presence(pid);

    int result = 1;
    for (unsigned i = 0; i < 6; i++) {
        if (WaitForSingleObject(process, 0) != WAIT_TIMEOUT) break;
        HPSS snapshot;
        DWORD error = PssCaptureSnapshot(process, PSS_CAPTURE_THREADS | PSS_CAPTURE_THREAD_CONTEXT,
                                         CONTEXT_CONTROL, &snapshot);
        if (error) { wprintf(L"PssCaptureSnapshot error=%lu\n", error); break; }
        HPSSWALK walker;
        error = PssWalkMarkerCreate(NULL, &walker);
        if (!error) {
            PSS_THREAD_ENTRY entry;
            while (!(error = PssWalkSnapshot(snapshot, PSS_WALK_THREADS, walker, &entry, sizeof(entry)))) {
                if (entry.ProcessId != pid || entry.ThreadId != target.tid || !entry.ContextRecord ||
                    entry.SizeOfContextRecord < sizeof(CONTEXT)) continue;
                wprintf(L"sample=%u pid=%lu tid=%lu hung=%d", i, pid, target.tid, IsHungAppWindow(target.window));
                print_instruction(pid, entry.ContextRecord->Eip);
                print_frames(process, pid, entry.ContextRecord);
                result = 0;
                break;
            }
            PssWalkMarkerFree(walker);
        }
        PssFreeSnapshot(GetCurrentProcess(), snapshot);
        if (error) { wprintf(L"PssWalkSnapshot status=%lu\n", error); break; }
        if (i < 5) Sleep(375);
    }
    CloseHandle(process);
    return result;
}
