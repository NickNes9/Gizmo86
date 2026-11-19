# LifeMeter render-group evidence - 2026-11-16

Source: artifacts/research/runtime-r00b-20261005/module.bin; SHA-256 5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909; flat base 0x400000. Read-only Capstone disassembly. Historical capture, not an independently verified current loaded image.

LifeMeter vtable +0x110 resolves to 0x5D1E80. Its render path iterates child pointers at owner+0x364 with count +0x130; another child-pointer group at +0x540 with count +0x4D4; and embedded draw records using count +0x6B4. Group purposes remain unconfirmed. Existing diagnostics sampled only +0x4D4.

HudInventory render at 0x5C7880 either enqueues cache +0x490 when byte +0x494 is set, or dispatches slot +0xF0 (0x5C78D0) to render its four icon children. This identifies a cached/uncached render choice, not a verified item-list rebuild API. No dirty flags or child fields are written by this change.

Added diagnostic: exact live vtable target and RenderItems prologue checks, three raw counts, bounded identity fingerprints for the two pointer groups (at most 10 children each). Runs on existing 500ms sampling or an explicit diagnostic request. No guessed function call or health mutation. Signatures only establish compatibility of the observed prefix; group semantics and redraw behavior still require runtime correlation.

Next run: max-only 5 to 6, current-health decrement, then max-only 6 to 3; preserve HUD diagnostic and render-group log lines. See which count/identity changes and whether the holder/pips follow.

## Disassembly
```text
Function 005C7880
005C7880: push ebp
005C7881: mov ebp, esp
005C7883: push ecx
005C7884: mov dword ptr [ebp - 4], ecx
005C7887: mov eax, dword ptr [ebp - 4]
005C788A: movzx ecx, byte ptr [eax + 0x494]
005C7891: test ecx, ecx
005C7893: je 0x5c78ac
005C7895: mov edx, dword ptr [ebp - 4]
005C7898: mov eax, dword ptr [edx + 0x490]
005C789E: push eax
005C789F: mov ecx, dword ptr [ebp + 8]
005C78A2: mov edx, dword ptr [ecx]
005C78A4: mov ecx, dword ptr [ebp + 8]
005C78A7: call dword ptr [edx + 0x4c]
005C78AA: jmp 0x5c78be
005C78AC: mov eax, dword ptr [ebp + 8]
005C78AF: push eax
005C78B0: mov ecx, dword ptr [ebp - 4]
005C78B3: mov edx, dword ptr [ecx]
005C78B5: mov ecx, dword ptr [ebp - 4]
005C78B8: call dword ptr [edx + 0xf0]
005C78BE: mov esp, ebp
005C78C0: pop ebp
Function 005C78D0
005C78D0: push ebp
005C78D1: mov ebp, esp
005C78D3: sub esp, 8
005C78D6: mov dword ptr [ebp - 8], ecx
005C78D9: mov eax, dword ptr [ebp - 8]
005C78DC: cmp dword ptr [eax + 0xb4], 0
005C78E3: je 0x5c794c
005C78E5: push 6
005C78E7: mov ecx, dword ptr [ebp - 8]
005C78EA: add ecx, 0x130
005C78F0: push ecx
005C78F1: mov edx, dword ptr [ebp - 8]
005C78F4: mov eax, dword ptr [edx + 0xc4]
005C78FA: push eax
005C78FB: mov ecx, dword ptr [ebp + 8]
005C78FE: push ecx
005C78FF: mov ecx, dword ptr [ebp - 8]
005C7902: add ecx, 0xc8
005C7908: call 0x61e150
005C790D: mov dword ptr [ebp - 4], 0
005C7914: jmp 0x5c791f
005C7916: mov edx, dword ptr [ebp - 4]
005C7919: add edx, 1
005C791C: mov dword ptr [ebp - 4], edx
005C791F: cmp dword ptr [ebp - 4], 4
005C7923: jae 0x5c794c
005C7925: push 5
005C7927: mov eax, dword ptr [ebp + 8]
005C792A: push eax
005C792B: mov ecx, dword ptr [ebp - 4]
005C792E: mov edx, dword ptr [ebp - 8]
005C7931: mov eax, dword ptr [edx + ecx*4 + 0x188]
005C7938: mov ecx, dword ptr [ebp - 4]
005C793B: mov edx, dword ptr [ebp - 8]
005C793E: mov ecx, dword ptr [edx + ecx*4 + 0x188]
005C7945: mov eax, dword ptr [eax]
005C7947: call dword ptr [eax + 0x34]
005C794A: jmp 0x5c7916
005C794C: mov esp, ebp
005C794E: pop ebp
Function 005D1E80
005D1E80: push ebp
005D1E81: mov ebp, esp
005D1E83: sub esp, 8
005D1E86: mov dword ptr [ebp - 8], ecx
005D1E89: mov eax, dword ptr [ebp - 8]
005D1E8C: cmp dword ptr [eax + 0x124], 0
005D1E93: je 0x5d1f9c
005D1E99: push 6
005D1E9B: mov ecx, dword ptr [ebp - 8]
005D1E9E: add ecx, 0x140
005D1EA4: push ecx
005D1EA5: mov edx, dword ptr [ebp - 8]
005D1EA8: mov eax, dword ptr [edx + 0xb4]
005D1EAE: push eax
005D1EAF: mov ecx, dword ptr [ebp + 8]
005D1EB2: push ecx
005D1EB3: mov ecx, dword ptr [ebp - 8]
005D1EB6: add ecx, 0xb8
005D1EBC: call 0x61e150
005D1EC1: mov dword ptr [ebp - 4], 0
005D1EC8: jmp 0x5d1ed3
005D1ECA: mov edx, dword ptr [ebp - 4]
005D1ECD: add edx, 1
005D1ED0: mov dword ptr [ebp - 4], edx
005D1ED3: mov eax, dword ptr [ebp - 8]
005D1ED6: mov ecx, dword ptr [ebp - 4]
005D1ED9: cmp ecx, dword ptr [eax + 0x130]
005D1EDF: jae 0x5d1f08
005D1EE1: push 5
005D1EE3: mov edx, dword ptr [ebp + 8]
005D1EE6: push edx
005D1EE7: mov eax, dword ptr [ebp - 4]
005D1EEA: mov ecx, dword ptr [ebp - 8]
005D1EED: mov edx, dword ptr [ecx + eax*4 + 0x364]
005D1EF4: mov eax, dword ptr [ebp - 4]
005D1EF7: mov ecx, dword ptr [ebp - 8]
005D1EFA: mov ecx, dword ptr [ecx + eax*4 + 0x364]
005D1F01: mov edx, dword ptr [edx]
005D1F03: call dword ptr [edx + 0x34]
005D1F06: jmp 0x5d1eca
005D1F08: mov eax, dword ptr [ebp - 8]
005D1F0B: cmp dword ptr [eax + 0x638], 0
005D1F12: je 0x5d1f9c
005D1F18: push 6
005D1F1A: mov ecx, dword ptr [ebp - 8]
005D1F1D: add ecx, 0x6c0
005D1F23: push ecx
005D1F24: mov edx, dword ptr [ebp - 8]
005D1F27: mov eax, dword ptr [edx + 0x63c]
005D1F2D: push eax
005D1F2E: mov ecx, dword ptr [ebp + 8]
005D1F31: push ecx
005D1F32: mov ecx, dword ptr [ebp - 8]
005D1F35: add ecx, 0x640
005D1F3B: call 0x61e150
005D1F40: mov dword ptr [ebp - 4], 0
005D1F47: jmp 0x5d1f52
005D1F49: mov edx, dword ptr [ebp - 4]
005D1F4C: add edx, 1
005D1F4F: mov dword ptr [ebp - 4], edx
005D1F52: mov eax, dword ptr [ebp - 8]
005D1F55: mov ecx, dword ptr [ebp - 4]
005D1F58: cmp ecx, dword ptr [eax + 0x6b4]
005D1F5E: jae 0x5d1f9c
005D1F60: push 6
005D1F62: mov edx, dword ptr [ebp - 4]
005D1F65: shl edx, 6
005D1F68: mov eax, dword ptr [ebp - 8]
005D1F6B: lea ecx, [eax + edx + 0xbe0]
005D1F72: push ecx
005D1F73: mov edx, dword ptr [ebp - 4]
005D1F76: mov eax, dword ptr [ebp - 8]
005D1F79: mov ecx, dword ptr [eax + edx*4 + 0x720]
005D1F80: push ecx
005D1F81: mov edx, dword ptr [ebp + 8]
005D1F84: push edx
005D1F85: mov eax, dword ptr [ebp - 4]
005D1F88: imul eax, eax, 0x64
005D1F8B: mov ecx, dword ptr [ebp - 8]
005D1F8E: lea ecx, [ecx + eax + 0x7c0]
005D1F95: call 0x61e150
005D1F9A: jmp 0x5d1f49
005D1F9C: mov edx, dword ptr [ebp - 8]
005D1F9F: cmp dword ptr [edx + 0x4c8], 0
005D1FA6: je 0x5d2018
005D1FA8: push 6
005D1FAA: mov eax, dword ptr [ebp - 8]
005D1FAD: add eax, 0x4e0
005D1FB2: push eax
005D1FB3: mov ecx, dword ptr [ebp - 8]
005D1FB6: mov edx, dword ptr [ecx + 0x458]
005D1FBC: push edx
005D1FBD: mov eax, dword ptr [ebp + 8]
005D1FC0: push eax
005D1FC1: mov ecx, dword ptr [ebp - 8]
005D1FC4: add ecx, 0x45c
005D1FCA: call 0x61e150
005D1FCF: mov dword ptr [ebp - 4], 0
005D1FD6: jmp 0x5d1fe1
005D1FD8: mov ecx, dword ptr [ebp - 4]
005D1FDB: add ecx, 1
005D1FDE: mov dword ptr [ebp - 4], ecx
005D1FE1: mov edx, dword ptr [ebp - 8]
005D1FE4: mov eax, dword ptr [ebp - 4]
005D1FE7: cmp eax, dword ptr [edx + 0x4d4]
005D1FED: jae 0x5d2018
005D1FEF: push 5
005D1FF1: mov ecx, dword ptr [ebp + 8]
005D1FF4: push ecx
005D1FF5: mov edx, dword ptr [ebp - 4]
005D1FF8: mov eax, dword ptr [ebp - 8]
005D1FFB: mov ecx, dword ptr [eax + edx*4 + 0x540]
005D2002: mov edx, dword ptr [ebp - 4]
005D2005: mov eax, dword ptr [ebp - 8]
005D2008: mov edx, dword ptr [eax + edx*4 + 0x540]
005D200F: mov eax, dword ptr [ecx]
005D2011: mov ecx, edx
005D2013: call dword ptr [eax + 0x34]
005D2016: jmp 0x5d1fd8
005D2018: mov esp, ebp
005D201A: pop ebp
```
## Native maximum-only invalidation candidate

Further disassembly of the same hash identified LifeMeter tick slot +2C at 0x5CE940. It reads actor virtual getters +1D8 and +1E0, clamping current to 0..10 and maximum to 1..10; writes owner+12C and owner+130. The verified actor getter +1E0 targets 0x4C1AA0, whose complete body reads actor+634. At 0x5CEA12..0x5CEA3E the native tick compares current health against its previous/cached current and writes byte owner+198=1 on a change, but does not compare maximum against its old value. Later it invokes slot +F0 (0x5CED50, player group layout), then +F4, then +10C, clears +198, updates children and regenerates its cached draw list. The player layout routine reads +130 and +198. This matches the reported max-only staleness; it is a static causal hypothesis, not runtime proof.

Implemented candidate: wrap the existing native tick, detect an old owner+130 versus actor+634 maximum difference (both 1..10), and mark the existing dirty byte before forwarding to the original native tick. The game retains control of layout, children and cached commands. No direct child positioning, boss-update invocation, or manual rendering. Installation requires exact live tick vtable target, the complete captured current/max read and dirty-decision block, and exact actor maximum-getter target/body. Writes additionally require the ready player, expected actor/owner vtables, writable owner span and boolean dirty byte. This is independent of widescreen placement.

The candidate and expanded diagnostics compile together with the two inventory corrections: i386 helper, 447488 bytes, required exports present. No game launched; no assertion that center-screen pips or holder shrink are fixed yet. Next acceptance: max-only increase, max-only decrease, current health unchanged, native holder contraction, 1/1 display, transitions and stable FPS. The patch does not override native minimums or promise 1 HP support.
Review refinement: compare against the same signed 1..10 clamp that the native tick applies, so raw out-of-range maximums do not bypass an effective maximum change. The wrapper still requires the previous displayed count in 1..10. This follows native behavior and does not unlock unsupported HUD sizes.
