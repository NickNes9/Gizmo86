# R00 — executable and runtime control map

> Follow-up: [RUNTIME-R00B.md](RUNTIME-R00B.md) recovers the captures, identifies invalid legacy region metadata and traces ChangeFOV code. The initial provenance-gap discussion below is superseded. Historical private-executable-region claims are unproven because the collector queried itself.

2026-10-05. Initial read-only map. Original EXEs inspected as files; existing documentation and native/Core sources reviewed. No game launch, live memory access, patch, registry write, source-code change, build or test suite this session. Luna performed the routine evidence extraction; integration and contradictions were reviewed here.

## Current executable fingerprints

SHA-256 and PE headers measured directly from installed files using a read-only Python header reader:

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `D:/Games/Pitfall - TLE/Game/PITFALL The Lost Expedition.exe` | 1,850,880 | `0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7` |
| `D:/Games/Pitfall - TLE/Start.exe` | 487,424 | `d978306323691c9c0f05f2c32613ab9b97ac8478b1f88bdbda731b128188d75c` |

Both are x86 (`Machine=0x014c`), PE32 (`0x010b`), preferred image base `0x400000`. Game entry RVA `0x1000`; Start.exe entry RVA `0x7ba4`. Game `.text`: virtual size 5,611,520, raw size 1,795,072, RVA 0x1000, file offset 1024. Game `.rsrc`: virtual size 57,344, raw size 54,784, RVA 0x55b000. This agrees with the documented packed layout; size disparity alone is not a packer algorithm identification.

These identify the files inspected today, not a universally supported release. Future patch descriptors must match exact build/bytes, not just the filename. PE preferred base is not a live process base.

## What is established

The following functioning settings are documented as measured earlier through launcher control changes and registry comparisons in GAME-RUNTIME section16. Current `GameSettingsVocabulary.cs` agrees. This session confirmed source consistency, not new in-game effects.

| Control | options mask | Launcher control ID |
| --- | --- | ---: |
| Fog | 0x01 | 1013 |
| Detailed shadows | 0x02 | 1140 |
| Particles | 0x04 | 1007 |
| High quality models | 0x08 | 1008 |
| Hi-res water | 0x10 | 1012 |
| Full-screen anti-aliasing | 0x20 | 1006 |
| Distance clipping | 0x100 | 1142 |

Launcher IDs are Win32 controls, not engine action IDs. Particles was documented on a non-default/invisible control path; a stored toggle does not establish every current rendering effect.

The original resolution setting indexes five sizes: 640x480, 800x600, 1024x768, 1280x1024, 1600x1200. `AspyrGameSettingsWriter` already exists. Keyboard/gamepad have 20 raw binding slots each (`k0_*`, `gp0_*`); full label/slot/keycode/action mapping remains unresolved. `LargeAddressAwarePatch` exists as a PE-flag feature; its source presence is not proof of safe compatibility for every build, nor an aspect/UI fix.

## Existing wrapper: precise behavior and gaps

Source: `native/d3d9proxy/proxy.c`; installation/configuration: `Core/GameSettings/DisplayShim.cs`.

- A 32-bit D3D9 proxy intercepts Direct3DCreate9/CreateDevice. Existing docs report eight launch-time modes created and rendered, but no correct widescreen projection/HUD acceptance.
- Config: `gizmo86-d3d9.ini`, keys windowed/width/height/log. No config means pass-through; an existing config defaults windowed to true. Failed override attempts retry original presentation parameters.
- Zero width/height resolves through `GetAdapterDisplayMode`. This means **adapter current mode**, not physical panel preferred/native mode, monitor selection, or an arbitrary refresh mode. The fallback uses GetSystemMetrics and is documented as potentially DPI-virtualized.
- `windowed=0` preserves the engine's choice; it does not explicitly force exclusive fullscreen. No borderless/monitor selector is decoded by this configuration.
- After CreateDevice, the client-size correction only compares width. It passes desired client width/height directly to SetWindowPos, which sizes the outer window. For a decorated window this cannot reliably yield the requested client area. This is a source-level defect/candidate fix, not a newly observed runtime result. R01 should derive outer bounds from desired client bounds and account for style/DPI; compare both dimensions.
- Native config uses atoi without robust range/trailing-data validation, then casts sizes to UINT. Negative/malformed sizes should be rejected before device creation; fallback alone is not a validated setting policy.
- Current proxy returns the real device; no device-level world/UI pass capture, projection override, postprocessing or HUD remap is implemented. CreateDevice interception alone cannot identify or fix those passes.

GAME-RUNTIME section9 reports an externally initiated Reset returning D3DERR_INVALIDCALL with held resources. This supports retaining launch-time choices for now. It does not establish a universal impossibility of engine-aware reset/resizing.

## Engine names and addresses: confidence limits

GAME-RUNTIME section14 explicitly withdraws section12's action IDs 76–135, including `SKIP_ALL_INTRO_SCREENS=134` and `ENABLE_CHEAT=120`. The apparent boundary strings are 28 bytes apart in a string pool, not a 60-record action array. Current vocabulary correctly uses null action ordinals.

| Candidate | Evidence | Current limitation |
| --- | --- | --- |
| ENABLE_CHEAT | Historical unpacked/private-memory string references; vocabulary entry | ID, dispatcher, enable/disable semantics unproven |
| DEBUG_MENU / DEBUG_PHYSICS / DEBUG_SCREEN_SHOT | Same name/reference evidence | Working handlers and runtime accessibility unproven |
| SKIP_ALL_INTRO_SCREENS / SKIP_THIS_INTRO_SCREEN / SKIP_CINEMATIC | Names exist in documented investigation | No validated trigger/binding/action ID |
| `_slingCameraPitch`, `_slingCameraRadius`, `_slingCameraTilt` | Developer tweak-string context | Not evidence of main-camera FOV/aspect control |
| `_maxSneakSpeed`, `_maxGroundSpeed` | Developer tweak-string context | Storage/function/activation unknown |
| fog/dist/res/quality/shadows/fsaa/rt | Engine setting vocabulary | Names alone do not unlock new settings or confirm their consumers |

Historical reference anchors, not patch-ready signatures:

- Settings string RVAs 0x4A4E48 / 0x4A4EC4; documented code reference sites 0x60D4B4 / 0x60DFDA, and helper calls 0xAE99E0 / 0xAE9F10. A global at 0x93ED60 was hypothesized as a cached handle.
- config.cfg vocabulary RVA 0x4B0C8C; tweak-string context around RVA 0x47F05B.

The historical analysis mixes module RVAs, reconstructed-image offsets and live addresses. They must be reconciled to a same-session map before use. No projection, HUD, cheat handler or timing-hook address/signature is validated by this pass.

## Unpacked-image provenance gap

Existing tools: `scripts/research/dump_engine.cs`, `dump-all.cs`, `fix-pe.cs`, `xref.cs`. They take output paths; docs do not identify a retained matching blob/map pair. Targeted listing of project artifacts and matching filenames in the shared workspace did not locate those captures. This does not prove they are absent elsewhere.

Historical analysis found important code/pointers outside the module in private allocations. A module-only dump is insufficient. Fresh or recovered captures need module image, committed-region blob and address map from **one process session**, with original EXE hash, runtime base, capture time and tool provenance. A relocated module/region address is not a reusable patch signature. Reconstructed PE wrappers are analysis artifacts, not replacement executables.

## Recommended next task: R00B / projection and UI diagnostic capture

1. Locate a matching existing capture if retained. Otherwise prepare a disposable game copy and a narrowly scoped capture run; do not modify the installed baseline. Account for shared registry/save effects even when launch directory is disposable.
2. Record real client/backbuffer dimensions and a baseline 4:3 vs widescreen comparison. Capture a bounded set of device calls/matrices/viewport/vertex layouts from the **actual submitted render path**. World geometry may use shader constants, fixed transforms or pretransformed vertices; do not assume SetTransform is sufficient.
3. Identify repeatable world-projection and UI/text signatures. Use known geometry proportions, HUD anchors and menu input hitboxes to distinguish the passes. Only then select R02/R03 hook locations and expected-byte signatures.

The diagnostic should be opt-in, bounded (single/few frames, not unbounded draw logs), read-only with respect to game memory, and report addresses as observations. No experimental projection edits or cheat invocation are needed to establish the map. GPU/device instrumentation is a complex implementation step; a build or event log alone will not establish aspect/UI correctness.

Routine R01 fixes (size validation/client sizing/explicit monitor contract) can be delegated once chosen. R02/R03 and cheat dispatcher discovery stay here until evidence supports precise contracts. R00 is **partially complete**: fingerprints, implemented controls, wrapper behavior and candidate map are recorded; function tracing and same-session capture provenance remain open. Do not advance the whole runtime stage as complete.
