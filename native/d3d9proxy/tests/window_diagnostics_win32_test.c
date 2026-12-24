/* A hidden synthetic HWND owned by this fixture proves the Win32 snapshot path,
 * not live game/driver/focus behavior. Never show or activate the window. */
#define CINTERFACE
#include <assert.h>
#include <stdio.h>
#include <windows.h>
#include <d3d9.h>

static struct { int log; } g_cfg;
static CRITICAL_SECTION g_lock;
static volatile LONG bridge_keyboard_focus_diagnostic_stage;
static void Log(const char *format, ...) { (void)format; }

#include "../window_diagnostics.h"

int main(void) {
    DWORD style = WS_OVERLAPPEDWINDOW;
    DWORD extended = WS_EX_NOACTIVATE;
    RECT extent = {0, 0, 1280, 720};
    assert(AdjustWindowRectEx(&extent, style, FALSE, extended));
    HWND test = CreateWindowExW(extended, L"STATIC", L"", style,
        0, 0, extent.right - extent.left, extent.bottom - extent.top,
        NULL, NULL, GetModuleHandleW(NULL), NULL);
    if (!test) {
        printf("hidden HWND fixture unavailable (error=%lu)\n", (unsigned long)GetLastError());
        return 77;
    }

    assert(InitOnceExecuteOnce(&bridge_window_observation_apis, BridgeResolveObservationApis, NULL, NULL));
    BridgeWindowObservation observed = BridgeReadWindowObservation(test);
    assert(observed.available && observed.ownerThread == GetCurrentThreadId());
    assert(observed.client.known && observed.client.width == 1280 && observed.client.height == 720);
    assert(observed.outer.known && observed.outer.width == extent.right - extent.left);
    assert(observed.outer.height == extent.bottom - extent.top);
    assert(!IsWindowVisible(test) && GetForegroundWindow() != test);
    printf("hidden Win32 fixture: client=%ldx%ld outer=%ldx%ld DPI=%u awareness=%d physicalClient=%s\n",
        observed.client.width, observed.client.height, observed.outer.width, observed.outer.height,
        observed.windowDpi, observed.dpiAwareness, observed.clientPixels.known ? "measured" : "unavailable");
    assert(DestroyWindow(test));
    assert(!BridgeReadWindowObservation(test).available);
    return 0;
}
