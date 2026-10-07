"""Bounded, read-only camera sampling. No injected code or target writes."""
import argparse, ctypes as c, ctypes.wintypes as w, hashlib, json, pathlib, struct, time

p = argparse.ArgumentParser()
p.add_argument('pid', type=int)
p.add_argument('exe', type=pathlib.Path)
p.add_argument('output', type=pathlib.Path)
p.add_argument('--seconds', type=int, default=30)
a = p.parse_args()
if not 1 <= a.seconds <= 60 or a.output.exists():
    raise SystemExit('Require 1..60 seconds and a new output path')
k = c.WinDLL('kernel32', use_last_error=True)
k.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
k.OpenProcess.restype = w.HANDLE
k.ReadProcessMemory.argtypes = [w.HANDLE, c.c_void_p, c.c_void_p, c.c_size_t, c.POINTER(c.c_size_t)]
k.ReadProcessMemory.restype = w.BOOL
k.QueryFullProcessImageNameW.argtypes = [w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD)]
k.CloseHandle.argtypes = [w.HANDLE]
h = k.OpenProcess(0x410, False, a.pid)
if not h: raise c.WinError(c.get_last_error())

def read(addr, size):
    buf = c.create_string_buffer(size)
    got = c.c_size_t()
    if not k.ReadProcessMemory(h, addr, buf, size, c.byref(got)) or got.value != size:
        raise OSError(f'Read failed {addr:#x}, size {size}, got {got.value}, error {c.get_last_error()}')
    return buf.raw

def u32(addr): return struct.unpack('<I', read(addr, 4))[0]
def floats(addr, count): return list(struct.unpack('<' + 'f'*count, read(addr, 4*count)))

try:
    pathbuf = c.create_unicode_buffer(32768)
    pathlen = w.DWORD(len(pathbuf))
    if not k.QueryFullProcessImageNameW(h, 0, pathbuf, c.byref(pathlen)):
        raise c.WinError(c.get_last_error())
    if pathlib.Path(pathbuf.value).resolve() != a.exe.resolve():
        raise SystemExit('Target path mismatch')
    # This specific build uses preferred base 0x400000. Reject other layouts.
    if read(0x400000, 2) != b'MZ': raise SystemExit('Unexpected module base')
    result = {'pid': a.pid, 'exe': pathbuf.value,
              'sha256': hashlib.sha256(a.exe.read_bytes()).hexdigest(),
              'base': '0x400000', 'atomic': False, 'samples': []}
    started = time.monotonic()
    while time.monotonic() - started < a.seconds:
        s = {'elapsed': round(time.monotonic()-started, 3), 'utc': time.time()}
        try:
            obj = u32(0x90f0ac)
            s['camera'] = hex(obj)
            if obj:
                s['outer_vtable'] = hex(u32(obj))
                vtable = u32(obj+0x10)
                s['embedded_vtable'] = hex(vtable)
                if vtable != 0x8a61f8: raise OSError('Unrecognized embedded camera type')
                s['consumer'] = hex(u32(vtable+0x24))
                if u32(vtable+0x24) != 0x634aa0: raise OSError('Unexpected consumer')
                s['projection_matrix'] = floats(obj+0x180, 16)
                s['fov_aspect_near_far'] = floats(obj+0x5d58, 4)
                s['transient_fov'] = floats(obj+0x5df0, 1)[0]
                s['transient_aspect'] = floats(obj+0x5df8, 1)[0]
                associated = u32(obj+0x230)
                s['associated'] = hex(associated)
                if associated:
                    s['submitted_fov_aspect_near_far_scale'] = floats(associated+0x38, 5)
                s['alternate_projection'] = read(0x91768d, 1)[0]
        except OSError as e: s['error'] = str(e)
        result['samples'].append(s)
        time.sleep(.5)
    a.output.write_text(json.dumps(result, indent=2, allow_nan=False)+'\n', encoding='utf-8')
    print(json.dumps({'samples': len(result['samples']), 'last': result['samples'][-1]}))
finally:
    k.CloseHandle(h)
