/*
 * Control for the slot sweep: call CreateDevice through the header's own declared
 * vtable, compiled with CINTERFACE so the struct uses the real COM lpVtbl layout.
 *
 * This separates two possibilities that the sweep cannot distinguish:
 *   - MinGW's declared order is wrong (so its CreateDevice is not the real one), or
 *   - the arguments were wrong / no D3D9 device is creatable in this session at all.
 *
 * Built with -DCINTERFACE. Uses d3d9->lpVtbl directly.
 */

#include <windows.h>
#include <stdio.h>
#include <d3d9.h>

int main(void) {
    HMODULE d3d = LoadLibraryA("C:\\Windows\\SysWOW64\\d3d9.dll");
    if (!d3d) { printf("LoadLibrary failed %lu\n", GetLastError()); return 2; }

    typedef IDirect3D9 *(WINAPI *PFN)(UINT);
    PFN create = (PFN)GetProcAddress(d3d, "Direct3DCreate9");
    IDirect3D9 *d3d9 = create(D3D_SDK_VERSION);
    if (!d3d9) { printf("Direct3DCreate9 returned NULL\n"); return 2; }

    printf("d3d9 object      = %p\n", (void *)d3d9);
    printf("lpVtbl           = %p\n", (void *)d3d9->lpVtbl);

    /* Try several parameter shapes; report which one is accepted. This tells us
     * whether device creation works here at all. */
    struct { const char *name; D3DPRESENT_PARAMETERS pp; } tries[4];
    for (int i = 0; i < 4; i++) ZeroMemory(&tries[i].pp, sizeof(D3DPRESENT_PARAMETERS));

    tries[0].name = "windowed, format A8R8G8B8, DISCARD, count 0";
    tries[0].pp.Windowed = TRUE; tries[0].pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    tries[0].pp.BackBufferFormat = D3DFMT_A8R8G8B8; tries[0].pp.BackBufferCount = 0;

    tries[1].name = "windowed, 800x600, A8R8G8B8, DISCARD, count 0";
    tries[1].pp.Windowed = TRUE; tries[1].pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    tries[1].pp.BackBufferFormat = D3DFMT_A8R8G8B8; tries[1].pp.BackBufferCount = 0;
    tries[1].pp.BackBufferWidth = 800; tries[1].pp.BackBufferHeight = 600;

    tries[2].name = "windowed, format UNKNOWN, DISCARD, count 0";
    tries[2].pp.Windowed = TRUE; tries[2].pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    tries[2].pp.BackBufferFormat = D3DFMT_UNKNOWN; tries[2].pp.BackBufferCount = 0;

    tries[3].name = "windowed, format A8R8G8B8, DISCARD, count 1 (invalid combo)";
    tries[3].pp.Windowed = TRUE; tries[3].pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    tries[3].pp.BackBufferFormat = D3DFMT_A8R8G8B8; tries[3].pp.BackBufferCount = 1;

    for (int i = 0; i < 4; i++) {
        IDirect3DDevice9 *dev = NULL;
        HRESULT hr = d3d9->lpVtbl->CreateDevice(d3d9, 0, D3DDEVTYPE_HAL, NULL,
                                                 D3DCREATE_SOFTWARE_VERTEXPROCESSING,
                                                 &tries[i].pp, &dev);
        printf("  [%d] %-46s hr=0x%08lx dev=%p\n", i, tries[i].name,
               (unsigned long)hr, (void *)dev);
        if (dev) dev->lpVtbl->Release(dev);
    }

    return 0;
}