# R00C — PC projection consumer and Wii comparison

2026-10-05. Offline analysis continues from R00B. No game/emulator launch, runtime patch, registry write, build or tests. Existing asset source/UI code untouched. Wii binaries are research evidence, not instructions.

## PC projection consumer resolved statically

Use R00B's preserved module/hash and VA base 0x400000. New extracts in `artifacts/research/runtime-r00b-20261005/`: camera-defaults.asm, embedded-camera-constructor.asm, projection-consumer.asm, perspective-builder.asm.

1. Outer object's constructor at 0x646a80 calls 0x6345f0 with `this+0x10` (call at 0x646aad).
2. Embedded constructor assigns vtable 0x8a61f8 at 0x634605.
3. That table's slot +0x24 contains 0x634aa0, resolving the indirect call previously found in 0x647280 for this constructed type.
4. 0x634aa0 stores four float arguments into associated object (`embeddedThis+0x220`) fields +0x38/+0x3c/+0x40/+0x44. A flag at 0x91768d selects two matrix-construction paths.
5. One path calls 0x710e9c after multiplying first argument by pi/180. That builder computes cot(FOV/2), writes its aspect-divided value into the first diagonal entry and the unscaled value into the second. Near/far determine depth entries. Thus the second input is **aspect**, not a second FOV.

The default initializer 0x646c30 writes outer offsets:

| Offset | Default float | Static interpretation |
| --- | ---: | --- |
| +0x5d58 | 50.0 | FOV degrees, supported by ChangeFOV and pi/180 conversion |
| +0x5d5c | 1.33333337 | Aspect (4:3), supported by perspective division |
| +0x5d60 | 1.0 | Near argument |
| +0x5d64 | 300.0 | Far argument |

Update 0x647280 adds transient fields +0x5df0/+0x5df8 to FOV/aspect before submission. Projection consumer also scales the far input by a field at associatedObject+0x48. Preserve these effects when designing overrides. The alternative flag path (0x6ee990) is not yet characterized and may need different handling.

This is static proof of a constructed projection path, not a live trace of every camera/world/UI pass. A default of 4:3 does not establish that every frame leaves it unchanged. Do not replace every 4:3 float in the EXE; constants may belong to other systems. Potential precise control: recognized camera aspect state or the identified perspective consumer, after verifying lifecycle, other callers and submitted world matrices. UI must not be forced through that same correction.

## User-specified Wii reference

Root: `C:/Users/Nick/Downloads/Sort/PITFALL/_PITFALL/_ISO/wii/`. Gameplay partition: **DATA/sys/main.dol**, not UPDATE/sys/main.dol (system-update content).

- Boot disc ID: RPFP52.
- Gameplay DOL: 4,461,248 bytes, SHA-256 `bf3923e6ebcc94263047fdc028c5c0efab678c6bed5eb42d11916a811ef32f79`.
- PowerPC, big endian, two populated text sections and eight data sections identified from the DOL header.
- Reproducible inventory: `scripts/research/wii_runtime_inventory.py`; ignored outputs in `artifacts/research/runtime-wii-20261005/` and `runtime-wii-traced-20261005/`.
- Installed LLVM-MinGW objdump does not include a PowerPC decoder. An isolated Capstone package was added only to `C:/Users/Nick/Documents/ChatGPT/Personal Projects/gizmo-runtime-tools`, not to the app dependencies. Decoder/version/mode are recorded in the traced manifest. Paired-single mode is needed for Gekko-style instructions; any unsupported words remain explicit .byte.

The user reports Wii widescreen support. This session did not launch/emulate it or verify visual behavior.

### Cross-platform camera correspondence

Wii ChangeFOV name: VA0x803ee195; pointer record at file0x3ebe08 identifies wrapper0x800d8808. Wrapper calls0x8018b310, which normalizes using +180/−180 constants, stores object+0x5b98, then branches to0x8018972c. That update combines FOV/aspect-like fields (+0x5b98/+0x5b9c) with transient fields and invokes a subobject vtable slot. The structure corresponds closely to the PC camera chain, with different object layout; addresses/offsets cannot be transplanted.

### Widescreen-name caveat

CameraStartWideScreen has two wrapper records (0x800da1c8, 0x800da1f8); CameraEndWideScreen maps to0x800da234. Their callees modify state around object+0x6111/+0x6114/+0x6118 and another object's +0x63c/+0x63d flags. The parameter path uses constants0.0 and1.0. This looks like a separately controlled cinematic/presentation state; it does **not** prove system 16:9 camera-aspect selection. No assertion that letterboxing is fully decoded yet.

The DOL contains four aligned 16:9 float constants and nine 4:3 constants. Counts alone establish no use. A function at0x800543b8 returns the 4:3 constant0x803c83c4, adjacent to16:9 at0x803c83c0. This is a useful comparison lead, not proof that the getter selects widescreen. Still needed: trace actual Wii display/system-aspect consumer and HUD policy, or obtain trustworthy reference frames in both modes.

## Next precise work

User explicitly requested an FOV control. Plan: optional gameplay override in degrees, numeric/slider entry, reset and reliable requested/effective status. Constructor default50 is not necessarily the current value. Live binding/range/cinematic interaction must be established before advertising a working setting; aspect and UI correction remain independent.

R02 diagnostic: capture this PC camera object's actual type, FOV/aspect values and projection output in a disposable run at 4:3 and widescreen; identify other writers/callers and the alternative branch. Record exact process/build/capture identity using corrected enumeration. Do not invoke or patch candidate addresses before verifying runtime state.

R03 diagnostic: classify screen-space HUD/menu/text/input paths independently. Wii may provide reference behavior once its real display-aspect consumer is traced; cinematic widescreen names are insufficient.

R00C static consumer resolution is complete; live world/UI evidence remains pending. No aspect/HUD fix is shipped by this research.
