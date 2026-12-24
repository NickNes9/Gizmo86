# DirectInput8 in the existing DaveUltra Ghidra base

Updated 2026-11-23. The user supplied a decompiler screenshot of `PTLE_DestroyGlobals` and asked us to investigate DirectInput8 for Gizmo's input research.

## What the screenshot shows

The decompiled cleanup function performs four separate teardown actions:

1. If the global gamepad device exists, call `Unacquire`, call `Release`, then null the pointer.
2. Call vtable slot `+0x08` on `PTR_00940eb8`, then continue. The object behind this pointer is not identified by the screenshot; it is deliberately left unnamed.
3. If the global keyboard device exists, call `Unacquire`, call `Release`, then null the pointer.
4. If the global `IDirectInput8` interface exists, call `Release`, then null it.

This is cleanup, not activation. It does not enable input or prove how the gamepad maps to gameplay actions.

## Findings in the supplied Ghidra base

The read-only report identifies `PTLE_InitializeDirectInput` at `0x006E9F10`, calling `DirectInput8Create` at `0x00797C50` and then `EnumDevices` with `FUN_006E88C0`. `FUN_006E8660` is an indexed poll routine that checks an indexed device, polls it, attempts acquisition, and requests `0x110` bytes of device state. `FUN_006E8A80` is the keyboard state path. In `PTLE_DestroyGlobals`, the Ghidra database uses generic pointer symbols: `PTR_00940C88` is unacquired/released, `PTR_00941074` is unacquired/released, `PTR_00941070` is released, and `PTR_00940EB8` only receives a `+0x08` vtable call and is not identified. The screenshot has more descriptive pointer names for some of these objects; keep `PTR_00940EB8` unresolved.

The European PC executable trace in [RUNTIME-INPUT-TRACE.md](RUNTIME-INPUT-TRACE.md) identifies the same functional chain in the supported PC build: initialization, enumeration callback, indexed-device polling, keyboard polling, and teardown. The checked-in [read-only Ghidra script](../scripts/research/ghidra/ExportDaveUltraDirectInput8Research.java) emits the existing base's decompilation, direct callees, and references to [this function report](../artifacts/research/ghidra/daveultra-ptle-pc/analysis/directinput8-function-reference.md). It reads the current project and does not alter labels, comments, bytes, or the Ghidra database.

## Evidence boundary

The supplied GZF embeds executable SHA-256 `9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea`. The supported European PC executable has a different hash. Therefore, the DirectInput call chain and numeric addresses are useful navigation leads, not authorization to copy a patch, address, vtable call, or ABI into Gizmo's live helper. A byte-level crosswalk against the exact supported PC executable is required before runtime changes.

The original downloaded GZF and its staged source copy remain the Ghidra databases used for this research; no new Ghidra database is retained. The function report is an export for our research notes, not a new Ghidra base or game build.

## Reference

- National Security Agency, [headless analyzer documentation](https://github.com/NationalSecurityAgency/ghidra/blob/master/Ghidra/RuntimeScripts/support/analyzeHeadlessREADME.md).
