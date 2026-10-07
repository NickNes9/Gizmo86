# DaveUltra/ptle: PC camera, aspect, HUD, and rendering research

## Source and local-copy check

- Repository: [DaveUltra/ptle](https://github.com/DaveUltra/ptle), public, `master` branch.
- The organized PITFALL collection was checked per `D:\AI\Projects\Gizmo86\docs\COLLECTION-LAYOUT.md`. It has no DaveUltra checkout, Ghidra project, or `PTLE_Mods/src` copy; prior PC research notes cite the repo as a reverse-engineering/mod-SDK reference only.
- The public Git tree lists a Ghidra project blob at `Memory Research/PC/Ghidra/PITFALL The Lost Expedition.exe.gzf`, 36,060,485 bytes. It was not downloaded.

## Confirmed camera and HUD structures

- `Memory Research/PC/Virtual tables.txt` identifies PC camera vtables: base `EICamera` `0x8AA7D8`, `EICameraPit` `0x871220`, `EICameraFollow` `0x8715F0`, plus boss, path, sling-aim, special, tethered and other camera classes. It identifies `EUIHud` as `0x89EEB8`.
- `Mods/PTLE_Mods/src/shared/ptle/EICamera.h` derives `EICamera` from `EIGameInstance`; fields are three `Vector3f`, 8 bytes padding, a `Matrix4f`, 8 bytes padding, `uint32_t`, and four booleans. Camera fields are unnamed (`unknown0`…`unknown8`); there is no declared FOV or aspect member.
- `EICameraPit.h` adds four booleans and 12 bytes padding.
- `EICameraFollow.h` adds six floats named target yaw, target distance, target pitch, distance, pitch, and yaw, followed by `0x678` bytes padding. These are camera motion parameters, not explicit lens/aspect settings.
- `EUIHud.h` exposes `m_state` (commented as hidden/entering/visible/leaving) and `m_hidden`; `EUIObjectNode.h` has seven unnamed floats and `SetPosition(float*)` / `GetPosition(float*)` virtuals. No scaling or resolution adaptation logic is included in these declarations.
- `Memory Research/PC/Virtual tables.txt` documents entity vtable slot `+0x2C` as update/tick with `ECX=entity`, and `+0x6C` as initialization with `ECX=entity`, stack args `(input stream, 0)`. `EInstance.h` declares the base entity virtual interface, including `Render(void*,void*)`; `EUIObjectNode.h` adds UI virtuals. The project files specify Win32, so these are 32-bit MSVC-facing structures. Do not infer exact slot numbers for later virtuals from the source names alone.

## Confirmed display/render path

`Mods/PTLE_Mods/src/WindowedMode/main.cpp` is the strongest PC rendering lead. It:

- Reads HWND global `0x93ED60`.
- Reads and adjusts client width/height globals `0x940D98` and `0x940D9C`.
- Patches D3D9 present parameters at `0x697EF4` / `0x697EF8` to enable windowed mode.
- Hooks resolution/window setup around `0x60D4CD` and `0x6E859C`.

This is evidence that game dimensions and D3D9 presentation are modifiable. The file contains no aspect ratio correction, FOV adjustment, viewport matrix patch, or HUD scaling code. The repo's `Memory Research/PC/Functions.txt` does not name camera/render routines in the inspected content.

## Separate leads from Gizmo86

These addresses were supplied by the parent investigation and are **not confirmed by the DaveUltra files inspected here**:

- Camera global `0x90F0AC`.
- Embedded vtable `0x8A61F8`; slot 24 -> `0x634AA0`.
- Outer camera fields `0x5D58` (FOV), `0x5D5C` (aspect).

The checked repository source does not validate these addresses, name those fields, or establish the target function's signature/calling convention. Its 36 MB Ghidra database is the obvious next source to inspect if access/use is authorized by the parent task.

## Source links

- [Repository README and stated folder purpose](https://github.com/DaveUltra/ptle)
- [PC reverse-engineering notes](https://github.com/DaveUltra/ptle/tree/master/Memory%20Research/PC)
- [Virtual table notes](https://github.com/DaveUltra/ptle/blob/master/Memory%20Research/PC/Virtual%20tables.txt)
- [Camera base header](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EICamera.h)
- [Camera follow header](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EICameraFollow.h)
- [HUD header](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EUIHud.h)
- [UI node header](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EUIObjectNode.h)
- [Windowed mode source](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/WindowedMode/main.cpp)
- [Base entity header](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/ptle/EInstance.h)
- [Win32 project configuration](https://github.com/DaveUltra/ptle/blob/master/Mods/PTLE_Mods/src/shared/shared.vcxproj)
