/*
 * Which vtable slot is IDirect3D9::CreateDevice?
 *
 * MinGW's d3d9.h declares IDirect3D9 with a different method order than the
 * Windows SDK, and only one can match the real d3d9.dll. Building the proxy
 * against the wrong order means every forwarding stub calls the wrong function.
 *
 * So we measure it. Each candidate slot is called with a full, valid
 * CreateDevice argument list. The real slot returns S_OK and a non-null device;
 * every other slot cannot, because none of them take those arguments.
 *
 * Run one slot per process: a mismatched stdcall leaves the stack unbalanced and
 * would crash, and a crash must not take the whole sweep with it.
 *
 * Deliberately uses a raw function-pointer array, NOT the header's vtable struct,
 * so the answer cannot be influenced by the declaration we are testing.
 */

#include <windows.h>
#include <stdio.h>
#include <d3d9.h>

int main(int argc, char **argv) {
    if (argc < 2) { printf("usage: slotscan <slotIndex>\n"); return 2; }
    int slot = atoi(argv[1]);

    HMODULE d3d = LoadLibraryA("C:\\Windows\\SysWOW64\\d3d9.dll");
    if (!d3d) { printf("slot %2d : LoadLibrary failed %lu\n", slot, GetLastError()); return 1; }

    typedef IDirect3D9 *(WINAPI *PFN)(UINT);
    PFN create = (PFN)GetProcAddress(d3d, "Direct3DCreate9");
    if (!create) { printf("no Direct3DCreate9\n"); return 1; }

    IDirect3D9 *d3d9 = create(D3D_SDK_VERSION);
    if (!d3d9) { printf("slot %2d : Direct3DCreate9 returned NULL\n", slot); return 1; }

    void **vt = *(void ***)d3d9;
    if (!vt) { printf("slot %2d : no vtable\n", slot); return 1; }

    /* Sanity: how many adapters does this machine report? */
    printf("slot %2d : ", slot);

    D3DPRESENT_PARAMETERS pp;
    ZeroMemory(&pp, sizeof(pp));
    pp.Windowed = TRUE;
    pp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    /* Validated by control.c: UNKNOWN format and 0x0 size both yield
     * D3DERR_INVALIDCALL for a windowed device with an explicit format. */
    pp.BackBufferFormat = D3DFMT_A8R8G8B8;
    pp.BackBufferCount = 0;
    pp.BackBufferWidth = 800;
    pp.BackBufferHeight = 600;

    IDirect3DDevice9 *dev = NULL;
    HRESULT hr;

    /* One uniform 6-argument stdcall, which is CreateDevice's exact shape. */
    typedef HRESULT (STDMETHODCALLTYPE *PFN6)(void *, UINT, D3DDEVTYPE, HWND, DWORD,
                                               D3DPRESENT_PARAMETERS *, void **);
    PFN6 f = (PFN6)vt[slot];

    hr = f(d3d9, 0, D3DDEVTYPE_HAL, NULL, D3DCREATE_SOFTWARE_VERTEXPROCESSING, &pp, (void **)&dev);

    printf("hr=0x%08lx ", (unsigned long)hr);
    if (SUCCEEDED(hr) && dev) {
        printf("DEVICE CREATED  <-- this is CreateDevice\n");
        printf("CREATED_AT_SLOT=%d\n", slot);
        dev->lpVtbl->Release(dev);
        return 0;
    } else {
        printf("no device (not CreateDevice)\n");
        return 1;
    }
}