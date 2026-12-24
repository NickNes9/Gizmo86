/* Read-only wait-chain probe for a verified disposable test process.
 * No debug privilege, window messages, COM traversal, or process memory reads. */
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0600
#include <windows.h>
#include <wct.h>
#ifndef WCT_MAX_NODE_COUNT
#define WCT_MAX_NODE_COUNT 16
#endif
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>

int wmain(int argc, wchar_t **argv) {
    if (argc != 3) {
        fwprintf(stderr, L"usage: pitfall-window-wait <pid> <absolute-executable-path>\n");
        return 2;
    }
    wchar_t *end = NULL;
    unsigned long pid = wcstoul(argv[1], &end, 10);
    if (!pid || *end) return 2;
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, pid);
    if (!process) {
        printf("OpenProcess error=%lu\n", GetLastError());
        return 1;
    }
    wchar_t actual[32768];
    DWORD length = (DWORD)(sizeof(actual) / sizeof(actual[0]));
    if (!QueryFullProcessImageNameW(process, 0, actual, &length) ||
        _wcsicmp(actual, argv[2]) || WaitForSingleObject(process, 0) != WAIT_TIMEOUT) {
        CloseHandle(process);
        puts("Executable did not match or process exited; no observation.");
        return 1;
    }
    HWND window = FindWindowExW(NULL, NULL, NULL, L"PitFall - The Lost Expedition");
    DWORD owner = 0;
    DWORD tid = window ? GetWindowThreadProcessId(window, &owner) : 0;
    if (!tid || owner != pid) {
        CloseHandle(process);
        puts("Expected owned Pitfall window not found; no observation.");
        return 1;
    }
    printf("pid=%lu window_thread=%lu hung=%d\n", pid, tid, (int)IsHungAppWindow(window));
    HWCT session = OpenThreadWaitChainSession(0, NULL);
    if (!session) {
        printf("OpenThreadWaitChainSession error=%lu\n", GetLastError());
        CloseHandle(process);
        return 1;
    }
    WAITCHAIN_NODE_INFO nodes[WCT_MAX_NODE_COUNT] = {0};
    DWORD count = WCT_MAX_NODE_COUNT;
    BOOL cycle = FALSE;
    BOOL inspected = GetThreadWaitChain(session, 0, 0, tid, &count, nodes, &cycle);
    if (!inspected) printf("GetThreadWaitChain error=%lu reported_nodes=%lu\n", GetLastError(), count);
    else {
        printf("nodes=%lu cycle=%d\n", count, (int)cycle);
        for (DWORD i = 0; i < count; i++) {
            WCT_OBJECT_TYPE type = nodes[i].ObjectType;
            printf("node=%lu type=%d status=%d", i, (int)type, (int)nodes[i].ObjectStatus);
            if (type == WctThreadType && nodes[i].ThreadObject.ProcessId == pid)
                printf(" same_process_thread=%lu wait_ms=%lu switches=%lu",
                    nodes[i].ThreadObject.ThreadId, nodes[i].ThreadObject.WaitTime, nodes[i].ThreadObject.ContextSwitches);
            putchar('\n');
        }
    }
    CloseThreadWaitChainSession(session);
    CloseHandle(process);
    return inspected ? 0 : 1;
}
